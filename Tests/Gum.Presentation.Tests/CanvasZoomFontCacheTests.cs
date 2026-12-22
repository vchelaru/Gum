using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using ToolsUtilities;

namespace Gum.Presentation.Tests;

/// <summary>The fonts the canvas keeps to draw zoomed text sharp (#9456), with a fake clock and a fake font maker.</summary>
public class CanvasZoomFontCacheTests
{
    private const string Fnt =
        "info face=\"Stub\" size=-10 bold=0 italic=0 charset=\"\" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0\n" +
        "common lineHeight=10 base=8 scaleW=64 scaleH=64 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4\n" +
        "page id=0 file=\"Stub.png\"\n" +
        "chars count=1\n" +
        "char id=32 x=0 y=0 width=0 height=0 xoffset=0 yoffset=0 xadvance=7 page=0 chnl=15\n";

    private sealed class ManualTimeProvider : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        public void Advance(TimeSpan by) => _ticks += by.Ticks;
    }

    private sealed class FakeFontMaker : ICanvasFontMaker
    {
        public readonly List<(BmfcSave Font, TaskCompletionSource<RasterizedCanvasFont> Work)> Started = new();

        public readonly List<BitmapFont> Uploaded = new();

        public Task<RasterizedCanvasFont> Rasterize(BmfcSave font)
        {
            TaskCompletionSource<RasterizedCanvasFont> work = new TaskCompletionSource<RasterizedCanvasFont>();
            Started.Add((font, work));
            return work.Task;
        }

        public BitmapFont Upload(RasterizedCanvasFont font)
        {
            BitmapFont uploaded = CreateFont();
            Uploaded.Add(uploaded);
            return uploaded;
        }

        public void Finish(float size, long bytes = 100)
        {
            Started.Last(item => item.Font.FontSize == size).Work.SetResult(new RasterizedCanvasFont(
                new[] { new RasterizedCanvasFontPage(1, 1, new byte[bytes]) }, Fnt, null));
        }

        public float[] StartedSizes => Started.Select(item => item.Font.FontSize).ToArray();
    }

    private readonly FakeFontMaker _maker = new FakeFontMaker();
    private readonly ManualTimeProvider _time = new ManualTimeProvider();
    private readonly List<string> _errors = new List<string>();

    private static BitmapFont CreateFont() => new BitmapFont(new Texture2D?[] { null }, Fnt);

    private CanvasZoomFontCache CreateSut(long maxBytes = 10_000, int maxWorkers = 4)
    {
        CanvasZoomFontCache sut = new CanvasZoomFontCache(_maker, _time, _errors.Add, maxBytes, maxWorkers);
        sut.Configure(isEnabled: true, usesWholeFontSizes: false);
        return sut;
    }

    private static BitmapFont AddTextFont(CanvasZoomFontCache sut, float size, string? file = null, string name = "Arial")
    {
        BitmapFont font = CreateFont();
        sut.Sources.Add(font, new BmfcSave { FontName = name, FontFile = file, FontSize = size });
        return font;
    }

    // One canvas frame that draws text in each font. Returns the ratio the last one is drawn at.
    private static float Frame(CanvasZoomFontCache sut, float zoom, params BitmapFont[] fonts)
    {
        sut.Update(zoom);
        float ratio = 1;
        foreach (BitmapFont font in fonts)
        {
            sut.GetGlyphFont(font, zoom, out ratio);
        }
        return ratio;
    }

    private void Settle(CanvasZoomFontCache sut, float zoom, params BitmapFont[] fonts)
    {
        Frame(sut, zoom, fonts);
        _time.Advance(CanvasZoomFontCache.SettleDelay);
        Frame(sut, zoom, fonts);
        Frame(sut, zoom, fonts);
    }

    // Settles at each zoom and finishes its font, so all are kept.
    private void Keep(CanvasZoomFontCache sut, BitmapFont font, float size, params float[] zooms)
    {
        foreach (float zoom in zooms)
        {
            Settle(sut, zoom, font);
            _maker.Finish(size * zoom);
            Frame(sut, zoom, font).ShouldBe(zoom, 0.001f);
        }
    }

    [Fact]
    public void AZoom_MakesItsFontOnce_AfterHoldingStill()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Frame(sut, 1, font);

        Frame(sut, 2, font);
        _time.Advance(CanvasZoomFontCache.SettleDelay - TimeSpan.FromMilliseconds(1));
        Frame(sut, 2, font);
        Frame(sut, 2, font);
        _maker.Started.ShouldBeEmpty("the zoom may still be changing");
        sut.IsBusy.ShouldBeTrue("the canvas has to keep drawing until the zoom settles");

        _time.Advance(TimeSpan.FromMilliseconds(1));
        Frame(sut, 2, font);
        Frame(sut, 2, font);
        Frame(sut, 2, font);
        _maker.StartedSizes.ShouldBe(new[] { 20f });

        _maker.Finish(20);
        Frame(sut, 2, font).ShouldBe(2);
        sut.IsBusy.ShouldBeFalse();
    }

    [Fact]
    public void AZoomWithAKeptFont_IsSharpInItsFirstFrame()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Keep(sut, font, 10, 2, 3);

        Frame(sut, 2, font).ShouldBe(2);

        _time.Advance(CanvasZoomFontCache.SettleDelay);
        Frame(sut, 2, font);
        Frame(sut, 2, font);
        _maker.StartedSizes.ShouldBe(new[] { 20f, 30f }, "a kept font is not made again");
    }

    [Theory]
    [InlineData(1.5f, 2f)]
    [InlineData(2.5f, 3f)]
    [InlineData(4f, 3f)]
    [InlineData(0.5f, 1f)]
    public void AChangingZoom_UsesTheSmallestFontThatIsBigEnough_ElseTheLargest(float zoom, float expectedRatio)
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Keep(sut, font, 10, 3, 2);

        Frame(sut, zoom, font).ShouldBe(expectedRatio);
    }

    [Fact]
    public void AZoomBelowOneHundredPercent_GetsItsOwnFont()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 20);

        Keep(sut, font, 20, 0.5f);

        _maker.StartedSizes.ShouldBe(new[] { 10f });
    }

    [Fact]
    public void OneHundredPercent_UsesTheTextsOwnFont()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Keep(sut, font, 10, 2);

        sut.Update(1);

        sut.GetGlyphFont(font, 1, out _).ShouldBeNull();
    }

    [Fact]
    public void AZoomChange_DropsTheWorkThatHasNotStarted()
    {
        CanvasZoomFontCache sut = CreateSut(maxWorkers: 2);
        BitmapFont[] fonts = { AddTextFont(sut, 10), AddTextFont(sut, 11), AddTextFont(sut, 12), AddTextFont(sut, 13) };
        Settle(sut, 2, fonts);
        _maker.StartedSizes.ShouldBe(new[] { 20f, 22f }, "only two workers");

        Frame(sut, 3, fonts);
        _maker.Finish(20);
        _maker.Finish(22);
        Frame(sut, 3, fonts);

        _maker.StartedSizes.ShouldBe(new[] { 20f, 22f });
        Settle(sut, 3, fonts);
        _maker.StartedSizes.ShouldBe(new[] { 20f, 22f, 30f, 33f });
    }

    [Fact]
    public void TextNoLongerDrawn_DropsItsWaitingWork()
    {
        CanvasZoomFontCache sut = CreateSut(maxWorkers: 1);
        BitmapFont shown = AddTextFont(sut, 10);
        BitmapFont hidden = AddTextFont(sut, 11);
        Settle(sut, 2, shown, hidden);

        Frame(sut, 2, shown);
        _maker.Finish(20);
        Frame(sut, 2, shown);
        Frame(sut, 2, shown);

        _maker.StartedSizes.ShouldBe(new[] { 20f });
        sut.IsBusy.ShouldBeFalse();
    }

    [Fact]
    public void OverTheMemoryLimit_TheLeastRecentlyDrawnFontGoes()
    {
        CanvasZoomFontCache sut = CreateSut(maxBytes: 250);
        BitmapFont font = AddTextFont(sut, 10);
        Keep(sut, font, 10, 2, 3);
        Settle(sut, 2, font);

        Keep(sut, font, 10, 4);
        Frame(sut, 4, font);

        sut.KeptBytes.ShouldBe(200);
        _maker.Uploaded.Select(kept => kept.IsDisposed).ShouldBe(new[] { true, false, false },
            "3 stood in while the zoom went to 4, so 2 was drawn longest ago");
        Frame(sut, 2, font).ShouldBe(3, "the font for 3 stands in for the dropped one");
    }

    [Fact]
    public void FontsDrawnInTheLastFrame_StayOverTheLimit()
    {
        CanvasZoomFontCache sut = CreateSut(maxBytes: 50);
        BitmapFont font = AddTextFont(sut, 10);

        Keep(sut, font, 10, 2);
        for (int i = 0; i < 5; i++)
        {
            Frame(sut, 2, font).ShouldBe(2);
        }

        _maker.StartedSizes.ShouldBe(new[] { 20f });
    }

    [Fact]
    public void Uploads_AreSpreadOverFrames()
    {
        CanvasZoomFontCache sut = CreateSut(maxBytes: long.MaxValue);
        BitmapFont[] fonts = { AddTextFont(sut, 10), AddTextFont(sut, 11), AddTextFont(sut, 12) };
        Settle(sut, 2, fonts);
        foreach (float size in new[] { 20f, 22f, 24f })
        {
            _maker.Finish(size, CanvasZoomFontCache.UploadBytesPerFrame / 2 + 1);
        }

        Frame(sut, 2, fonts);
        _maker.Uploaded.Count.ShouldBe(1);
        Frame(sut, 2, fonts);
        _maker.Uploaded.Count.ShouldBe(2);
        sut.IsBusy.ShouldBeTrue();
        Frame(sut, 2, fonts);
        _maker.Uploaded.Count.ShouldBe(3);
    }

    [Theory]
    [InlineData(40, 192f)]
    [InlineData(300, 300f)]
    public void FontSize_IsCapped_ButNeverBelowTheTextsOwn(float size, float expected)
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, size);

        Settle(sut, 8, font);

        _maker.StartedSizes.ShouldBe(expected == size ? Array.Empty<float>() : new[] { expected });
    }

    [Fact]
    public void AChangedFontFile_DropsItsFontsOnly_AndMakesThemAgain()
    {
        CanvasZoomFontCache sut = CreateSut();
        string file = Path.Combine(Path.GetTempPath(), "Changed.ttf");
        BitmapFont changed = AddTextFont(sut, 10, file, "Changed");
        BitmapFont other = AddTextFont(sut, 10);
        Settle(sut, 2, changed, other);
        foreach ((BmfcSave _, TaskCompletionSource<RasterizedCanvasFont> work) in _maker.Started.ToArray())
        {
            work.SetResult(new RasterizedCanvasFont(new[] { new RasterizedCanvasFontPage(1, 1, new byte[100]) }, Fnt, null));
        }
        Frame(sut, 2, changed, other);

        sut.ForgetFontFile(new FilePath(file));
        Frame(sut, 2, changed).ShouldBe(1);
        Frame(sut, 2, other).ShouldBe(2);
        Frame(sut, 2, changed);
        Frame(sut, 2, changed);

        _maker.Started.Select(item => item.Font.FontName).ShouldBe(new[] { "Changed", "Arial", "Changed" });
    }

    [Fact]
    public void AFontThatCannotBeMade_IsReportedOnce_AndTheTextKeepsItsOwn()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2, font);

        _maker.Started.Single().Work.SetException(new InvalidOperationException("no such font"));
        for (int i = 0; i < 4; i++)
        {
            Frame(sut, 2, font).ShouldBe(1);
        }

        _errors.Single().ShouldContain("no such font");
        _maker.Started.Count.ShouldBe(1);
        sut.IsBusy.ShouldBeFalse();
    }

    [Fact]
    public void TurnedOff_ItFreesItsFonts_AndTheTextUsesItsOwn()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Keep(sut, font, 10, 2);

        sut.Configure(isEnabled: false, usesWholeFontSizes: false);

        Frame(sut, 2, font).ShouldBe(1);
        _maker.Uploaded.Single().IsDisposed.ShouldBeTrue();
        sut.IsBusy.ShouldBeFalse();
    }

    // bmfont.exe makes a size 12.5 font at a whole size, so its text is that size too.
    [Fact]
    public void WithBmFont_TheSizeFollowsTheRoundedOne()
    {
        CanvasZoomFontCache sut = CreateSut();
        sut.Configure(isEnabled: true, usesWholeFontSizes: true);
        BitmapFont font = AddTextFont(sut, 12.4f);

        Settle(sut, 2, font);

        _maker.StartedSizes.ShouldBe(new[] { 24f });
    }

    [Fact]
    public void OutlineAndBlur_GrowWithTheZoom()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = CreateFont();
        sut.Sources.Add(font, new BmfcSave { FontName = "Arial", FontSize = 10, OutlineThickness = 2, HasDropshadow = true, DropshadowBlur = 1.5f });

        Settle(sut, 3, font);

        BmfcSave made = _maker.Started.Single().Font;
        made.OutlineThickness.ShouldBe(6);
        made.DropshadowBlur.ShouldBe(4.5f);
    }
}
