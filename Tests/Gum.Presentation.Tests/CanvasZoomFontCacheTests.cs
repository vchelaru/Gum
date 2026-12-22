using Gum.DataTypes;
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
    // Every letter is 10x10 pixels.
    private static readonly string Fnt =
        "info face=\"Stub\" size=-10 bold=0 italic=0 charset=\"\" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0\n" +
        "common lineHeight=10 base=8 scaleW=64 scaleH=64 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4\n" +
        "page id=0 file=\"Stub.png\"\n" +
        "chars count=28\n" +
        "char id=32 x=0 y=0 width=0 height=0 xoffset=0 yoffset=0 xadvance=7 page=0 chnl=15\n" +
        string.Concat("?abcdefghijklmnopqrstuvwxyz".Select(letter =>
            $"char id={(int)letter} x=0 y=0 width=10 height=10 xoffset=0 yoffset=0 xadvance=10 page=0 chnl=15\n"));

    // The atlas of up to 8 letters at size 10, 2 at 20 and none at 30.
    private const long SmallestPage = 32 * 32 * 4;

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

        public readonly List<long> Copies = new();

        public int AbandonedUploads;

        public string? FailingStep;

        public Task<RasterizedCanvasFont> Rasterize(BmfcSave font, int maxPageSize)
        {
            TaskCompletionSource<RasterizedCanvasFont> work = new TaskCompletionSource<RasterizedCanvasFont>();
            Started.Add((font, work));
            return work.Task;
        }

        public ICanvasFontUpload BeginUpload(RasterizedCanvasFont font)
        {
            FailIf(nameof(BeginUpload));
            return new Upload(this, font.Pages.Sum(page => page.Pixels.LongLength));
        }

        private void FailIf(string step)
        {
            if (FailingStep == step)
            {
                throw new InvalidOperationException("device failure");
            }
        }

        public void Finish(float size, long bytes = SmallestPage)
        {
            Started.Last(item => System.Math.Abs(item.Font.FontSize - size) < 0.01f).Work.SetResult(new RasterizedCanvasFont(
                new[] { new RasterizedCanvasFontPage(1, 1, new byte[bytes]) }, Fnt, null));
        }

        public float[] StartedSizes => Started.Select(item => item.Font.FontSize).ToArray();

        // The letters of the font started last.
        public string LastLetters => string.Concat(BmfcSave.ParseCharRanges(Started[^1].Font.Ranges).Select(code => (char)code)).Trim();

        private sealed class Upload : ICanvasFontUpload
        {
            private readonly FakeFontMaker _maker;
            private long _bytesLeft;
            private bool _isFinished;

            public Upload(FakeFontMaker maker, long bytes)
            {
                _maker = maker;
                _bytesLeft = bytes;
            }

            public bool IsDone => _bytesLeft == 0;

            public long Copy(long maxBytes)
            {
                _maker.FailIf(nameof(Copy));
                long copied = System.Math.Min(maxBytes, _bytesLeft);
                _bytesLeft -= copied;
                _maker.Copies.Add(copied);
                return copied;
            }

            public BitmapFont Finish()
            {
                _maker.FailIf(nameof(Finish));
                _isFinished = true;
                BitmapFont uploaded = CreateFont();
                _maker.Uploaded.Add(uploaded);
                return uploaded;
            }

            public void Dispose()
            {
                if (!_isFinished)
                {
                    _maker.AbandonedUploads++;
                }
            }
        }
    }

    private readonly FakeFontMaker _maker = new FakeFontMaker();
    private readonly ManualTimeProvider _time = new ManualTimeProvider();
    private readonly List<string> _errors = new List<string>();

    private static BitmapFont CreateFont() => new BitmapFont(new Texture2D?[] { null }, Fnt);

    private CanvasZoomFontCache CreateSut(long maxBytes = 100 * SmallestPage, int maxWorkers = 4,
        Func<BitmapFont, IReadOnlyList<string>>? describeTextsOf = null)
    {
        CanvasZoomFontCache sut = new CanvasZoomFontCache(_maker, _time, _errors.Add, maxBytes, maxWorkers, describeTextsOf);
        sut.IsEnabled = true;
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
            ratio = Draw(sut, zoom, font, "a");
        }
        return ratio;
    }

    private static float Draw(CanvasZoomFontCache sut, float zoom, BitmapFont font, string text)
    {
        sut.GetGlyphFont(font, new List<string> { text }, 0, 1, zoom, out float ratio);
        return ratio;
    }

    // One canvas frame of a single text.
    private static float Frame(CanvasZoomFontCache sut, float zoom, BitmapFont font, string text)
    {
        sut.Update(zoom);
        return Draw(sut, zoom, font, text);
    }

    private void Settle(CanvasZoomFontCache sut, float zoom, BitmapFont font, string text)
    {
        Frame(sut, zoom, font, text);
        _time.Advance(CanvasZoomFontCache.SettleDelay);
        Frame(sut, zoom, font, text);
        Frame(sut, zoom, font, text);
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

    private static GumProjectSave CreateProject(bool useFontOversampling, FontGeneratorType generator = FontGeneratorType.KernSmith) =>
        new GumProjectSave { UseFontOversampling = useFontOversampling, FontGenerator = generator };

    [Fact]
    public void TheLog_SaysWhenZoomFontsTurnOnAndOff_AndWhyOff()
    {
        using CapturedToolLog log = new CapturedToolLog();
        CanvasZoomFontCache sut = CreateSut();

        foreach (GumProjectSave project in new[]
        {
            CreateProject(useFontOversampling: false),
            CreateProject(useFontOversampling: true),
            CreateProject(useFontOversampling: true, FontGeneratorType.BmFont),
            CreateProject(useFontOversampling: false, FontGeneratorType.BmFont),
        })
        {
            for (int i = 0; i < 100; i++)
            {
                sut.Follow(project);
                Frame(sut, 1);
            }
        }

        log.Lines("zoomfont.o").ShouldBe(new[]
        {
            "zoomfont.off the project setting UseFontOversampling is off",
            "zoomfont.on",
            "zoomfont.off the font generator is BmFont, not KernSmith",
            "zoomfont.off the project setting UseFontOversampling is off, and the font generator is BmFont, not KernSmith",
        });
    }

    [Fact]
    public void TheLog_HasOneLineForEachSettledZoom_AndNoneForUnchangedFrames()
    {
        using CapturedToolLog log = new CapturedToolLog();
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont small = AddTextFont(sut, 10);
        BitmapFont large = AddTextFont(sut, 100, file: "C:/Fonts/Big.ttf");
        Settle(sut, 2, small, large);
        _time.Advance(TimeSpan.FromMilliseconds(40));
        _maker.Finish(20);
        _maker.Finish(192);

        for (int i = 0; i < 500; i++)
        {
            Frame(sut, 2, small, large);
        }
        log.Lines("zoomfont").ShouldBe(new[]
        {
            "zoomfont.zoom 200%: made Arial 20 px, Big.ttf 192 px in 40 ms, reused none, 1 of 2 text fonts on screen stay enlarged: "
                + "Big.ttf 100 drawn from 192 px (192 px size limit)",
        });

        Settle(sut, 1, small, large);
        Settle(sut, 2, small);
        Frame(sut, 2, small);
        log.Lines("zoomfont").Skip(1).ShouldBe(new[]
        {
            "zoomfont.zoom 100%: text uses its own fonts",
            "zoomfont.zoom 200%: made none, reused Arial 20 px, 0 of 1 text fonts on screen stay enlarged",
        });
    }

    [Fact]
    public void TheLog_NamesEachTextWhoseFontHasNoKnownSource_Once()
    {
        using CapturedToolLog log = new CapturedToolLog();
        BitmapFont unknown = CreateFont();
        List<string> texts = new List<string> { "\"Title\" wants the font file C:/Game/Missing.ttf, which does not exist" };
        CanvasZoomFontCache sut = CreateSut(describeTextsOf: font => font == unknown ? texts : new List<string>());

        Settle(sut, 2, unknown, "Resolution");
        Settle(sut, 3, unknown, "Resolution");
        texts.Add("\"Score\" wants the font file C:/Game/Other.ttf, which does not exist");
        Settle(sut, 2, unknown, "Resolution");
        Frame(sut, 2, unknown, "Resolution");

        log.Lines("zoomfont.nosource").ShouldBe(texts.Select(text => $"zoomfont.nosource {text}; a font with no known source cannot be made larger"));
        log.Lines("zoomfont.zoom").ShouldAllBe(line => line.Contains("1 of 1 text fonts on screen stay enlarged") && line.Contains("(no known source)"));
        log.Lines("zoomfont.zoom").Length.ShouldBe(3);
    }

    [Fact]
    public void TheLog_HasTheWholeTimeAFontTook_WhenTheZoomChangedAndCameBackMeanwhile()
    {
        using CapturedToolLog log = new CapturedToolLog();
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2, font);
        _time.Advance(TimeSpan.FromMilliseconds(100));
        Frame(sut, 3, font);
        Frame(sut, 2, font);
        _time.Advance(TimeSpan.FromMilliseconds(300));
        _maker.Finish(20);

        Frame(sut, 2, font);
        Frame(sut, 2, font);
        Frame(sut, 2, font);

        log.Lines("zoomfont.zoom").ShouldBe(new[] { "zoomfont.zoom 200%: made Arial 20 px in 400 ms, reused none, 0 of 1 text fonts on screen stay enlarged" });
    }

    [Fact]
    public void TheLog_HasAFailureOnce_WithItsException()
    {
        using CapturedToolLog log = new CapturedToolLog();
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2, font);

        _maker.Started.Single().Work.SetException(new InvalidOperationException("no such font"));
        for (int i = 0; i < 100; i++)
        {
            Frame(sut, 2, font);
        }

        string failed = log.Lines("zoomfont.failed").Single();
        failed.ShouldStartWith("zoomfont.failed Arial 20 px: ");
        failed.ShouldContain("no such font");
        log.Lines("zoomfont.zoom").Single().ShouldContain("Arial 10 drawn from 10 px (could not be made)");
    }

    [Fact]
    public void TheLog_HasASizeCutDownForMemory_Once()
    {
        using CapturedToolLog log = new CapturedToolLog();
        CanvasZoomFontCache sut = CreateSut(maxBytes: 2 * SmallestPage);
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 4, font);
        Frame(sut, 4, font);
        _maker.Finish(25.6f);

        for (int i = 0; i < 100; i++)
        {
            Frame(sut, 4, font);
        }

        log.Lines("zoomfont.memory").Single().ShouldEndWith("using 25.6 px instead");
        log.Lines("zoomfont.zoom").Single().ShouldContain("Arial 10 drawn from 25.6 px (memory limit)");
    }

    // The canvas only draws while something asks it to, and the line describes the frame before.
    [Fact]
    public void TheLog_AsksForOneMoreFrame_ToDescribeASettledZoom()
    {
        using CapturedToolLog log = new CapturedToolLog();
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2, font);
        _maker.Finish(20);

        Frame(sut, 2, font);
        sut.IsBusy.ShouldBeFalse();
        sut.HasPendingLog.ShouldBeTrue();
        Frame(sut, 2, font);
        sut.HasPendingLog.ShouldBeFalse();
        log.Lines("zoomfont.zoom").Length.ShouldBe(1);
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

    // Texts of different sizes share fonts, but each font holds only the characters shown at its size.
    [Fact]
    public void AChangingZoom_PassesOverALargerFontThatLacksTheLetters()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont small = AddTextFont(sut, 10);
        BitmapFont large = AddTextFont(sut, 15);
        for (int i = 0; i < 3; i++)
        {
            sut.Update(2);
            Draw(sut, 2, small, "abcd");
            Draw(sut, 2, large, "a");
            _time.Advance(CanvasZoomFontCache.SettleDelay);
        }
        _maker.Finish(20);
        _maker.Finish(30);
        Frame(sut, 2, small, "abcd").ShouldBe(2);

        sut.Update(4);

        Draw(sut, 4, small, "abcd").ShouldBe(2, "the font for 30 has only one of the letters");
        Draw(sut, 4, small, "a").ShouldBe(3);
        Draw(sut, 4, large, "a").ShouldBe(2);
    }

    // The shortest text a letter can be typed into, with a slightly smaller font at hand that has both letters.
    [Fact]
    public void ANewLetterInSharpText_LeavesTheOtherLettersSharp()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2.5f, font, "ab");
        _maker.Finish(25);
        Settle(sut, 3, font, "a");
        _maker.Finish(30);
        Frame(sut, 3, font, "a").ShouldBe(3);

        for (int i = 0; i < 3; i++)
        {
            Frame(sut, 3, font, "ab").ShouldBe(3);
        }
        _maker.LastLetters.ShouldBe("ab");
        sut.IsBusy.ShouldBeTrue();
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

        sut.GetGlyphFont(font, new List<string> { "a" }, 0, 1, 1, out _).ShouldBeNull();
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
    public void OnlyTheCharactersInUse_AreMade()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);

        // The font has no Z, so the text shows a question mark for it.
        Settle(sut, 2, font, "cab a\nZ");

        _maker.StartedSizes.ShouldBe(new[] { 20f });
        _maker.LastLetters.ShouldBe("?abc");
        _maker.Started.Single().Font.Ranges.ShouldStartWith("32,");
    }

    [Fact]
    public void AWideProjectRange_AddsNoCharacters()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = CreateFont();
        sut.Sources.Add(font, new BmfcSave { FontName = "Arial", FontSize = 10, Ranges = "32-126,19968-40959" });

        Settle(sut, 2, font, "ab");

        _maker.LastLetters.ShouldBe("ab");
        sut.KeptBytes.ShouldBe(SmallestPage, "the memory set aside follows the characters too");
    }

    [Fact]
    public void AZoomLeftWhileItsFontIsMade_IsSharpOnTheWayBack()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2, font);

        Frame(sut, 3, font).ShouldBe(1);
        _maker.Finish(20);
        Frame(sut, 3, font).ShouldBe(2, "the best font there is while zooming");

        Frame(sut, 2, font).ShouldBe(2);
        _time.Advance(CanvasZoomFontCache.SettleDelay);
        Frame(sut, 2, font);
        Frame(sut, 2, font);
        _maker.StartedSizes.ShouldBe(new[] { 20f });
    }

    [Fact]
    public void AFontFinishedForAZoomAlreadyLeft_MakesRoomForTheOneNeededNow()
    {
        CanvasZoomFontCache sut = CreateSut(maxBytes: 4 * SmallestPage);
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2, font);

        // At 30 the letter needs the whole limit, and the font for 20 still holds a part of it.
        Settle(sut, 3, font);
        _maker.StartedSizes.ShouldBe(new[] { 20f });
        sut.IsBusy.ShouldBeTrue();

        _maker.Finish(20);
        Frame(sut, 3, font);
        _maker.StartedSizes.ShouldBe(new[] { 20f, 30f }, "not a smaller size");
        _maker.Uploaded.Single().IsDisposed.ShouldBeTrue();
        _maker.Finish(30, 4 * SmallestPage);
        Frame(sut, 3, font).ShouldBe(3);
    }

    [Fact]
    public void TurnedOffWhileAFontIsMade_TheFontIsDropped()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2, font);

        sut.IsEnabled = false;
        sut.IsBusy.ShouldBeFalse();
        sut.KeptBytes.ShouldBe(0);
        _maker.Finish(20);
        Frame(sut, 2, font).ShouldBe(1);

        sut.IsEnabled = true;
        Frame(sut, 2, font).ShouldBe(1);
        Frame(sut, 2, font);
        _maker.Uploaded.ShouldBeEmpty();
        _maker.StartedSizes.ShouldBe(new[] { 20f, 20f }, "made again");
    }

    [Fact]
    public void AProjectLoadedWhileAFontIsMade_GetsItsOwnFont()
    {
        CanvasZoomFontCache sut = CreateSut();
        Settle(sut, 2, AddTextFont(sut, 10));

        // What the canvas does on a project load.
        sut.Clear();
        BitmapFont font = AddTextFont(sut, 10);
        _maker.Finish(20);
        Frame(sut, 2, font);
        Frame(sut, 2, font).ShouldBe(1);
        _maker.Uploaded.ShouldBeEmpty("it belongs to the project that was closed");
        _maker.Started.Count.ShouldBe(2);

        _maker.Finish(20);
        Frame(sut, 2, font).ShouldBe(2);
        sut.IsBusy.ShouldBeFalse();
    }

    [Fact]
    public void ANewCharacter_IsAdded_WhileTheTextKeepsItsFont()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2, font, "ab");
        _maker.Finish(20);
        Frame(sut, 2, font, "ab").ShouldBe(2);

        for (int i = 0; i < 3; i++)
        {
            Frame(sut, 2, font, "bc").ShouldBe(2, "the letters it has stay sharp");
        }
        _maker.Started.Count.ShouldBe(2);
        _maker.LastLetters.ShouldBe("abc", "a text going back to its old letters finds them");
        Frame(sut, 2, font, "bcd");
        Frame(sut, 2, font, "bcd");
        _maker.Started.Count.ShouldBe(2, "one font at a time per size");

        _maker.Finish(20);
        Frame(sut, 2, font, "bcd").ShouldBe(2);
        _maker.Uploaded.Select(made => made.IsDisposed).ShouldBe(new[] { true, false });
        Frame(sut, 2, font, "bcd");
        _maker.LastLetters.ShouldBe("abcd");
        _maker.Finish(20);
        Frame(sut, 2, font, "bcd");
        sut.IsBusy.ShouldBeFalse();
        Frame(sut, 2, font, "a");
        _maker.Started.Count.ShouldBe(3);
    }

    [Fact]
    public void OverTheMemoryLimit_TheLeastRecentlyDrawnFontGoes()
    {
        CanvasZoomFontCache sut = CreateSut(maxBytes: 9 * SmallestPage);
        BitmapFont font = AddTextFont(sut, 10);
        Keep(sut, font, 10, 2, 1.5f, 2.5f);
        Settle(sut, 2, font);

        // From 30 on the letter needs a page four times the smallest.
        Keep(sut, font, 10, 4);
        sut.KeptBytes.ShouldBe(4 * SmallestPage);
        Settle(sut, 4.5f, font);

        _maker.StartedSizes.ShouldBe(new[] { 20f, 15f, 25f, 40f, 45f });
        sut.KeptBytes.ShouldBeLessThanOrEqualTo(9 * SmallestPage);
        _maker.Uploaded.ShouldAllBe(kept => !kept.IsDisposed);

        _maker.Finish(45, 4 * SmallestPage);
        Frame(sut, 4.5f, font);
        Settle(sut, 5, font);

        _maker.Uploaded.Select(kept => kept.IsDisposed).ShouldBe(new[] { true, true, true, false, false },
            "50 takes as much as the three drawn longest ago");
    }

    [Fact]
    public void FontsOnScreen_NeverGoOverTheLimit_AndGetASmallerSizeInstead()
    {
        CanvasZoomFontCache sut = CreateSut(maxBytes: 2 * SmallestPage);
        BitmapFont font = AddTextFont(sut, 10);

        // At 40 the letter needs a 64x64 page, which is over the limit; at 25.6 a 32x32 one does.
        Settle(sut, 4, font);
        Frame(sut, 4, font);
        _maker.StartedSizes.Single().ShouldBe(25.6f, 0.01f);
        _maker.Finish(25.6f);
        for (int i = 0; i < 4; i++)
        {
            Frame(sut, 4, font).ShouldBe(2.56f, 0.001f);
            sut.KeptBytes.ShouldBe(SmallestPage);
        }

        _maker.Started.Count.ShouldBe(1);
        sut.IsBusy.ShouldBeFalse();
    }

    [Fact]
    public void WithNoRoomForABetterFont_TheTextStaysEnlarged()
    {
        CanvasZoomFontCache sut = CreateSut(maxBytes: SmallestPage - 1);
        BitmapFont font = AddTextFont(sut, 10);

        Settle(sut, 4, font);
        for (int i = 0; i < 4; i++)
        {
            Frame(sut, 4, font).ShouldBe(1);
        }

        _maker.Started.ShouldBeEmpty();
        sut.IsBusy.ShouldBeFalse();
    }

    [Fact]
    public void AFontTooBigForItsNewCharacters_IsMadeAgainWithOnlyThoseInUse()
    {
        CanvasZoomFontCache sut = CreateSut(maxBytes: 2 * SmallestPage);
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2, font, "ab");
        _maker.Finish(20);
        Frame(sut, 2, font, "ab");

        // Three letters need a larger page, two do not.
        for (int i = 0; i < 4; i++)
        {
            Frame(sut, 2, font, "cd").ShouldBe(2);
        }

        _maker.StartedSizes.ShouldBe(new[] { 20f, 20f });
        _maker.LastLetters.ShouldBe("cd");
        sut.KeptBytes.ShouldBe(2 * SmallestPage, "the old font until the new one is there");
        _maker.Finish(20);
        Frame(sut, 2, font, "cd").ShouldBe(2);
        sut.KeptBytes.ShouldBe(SmallestPage);
    }

    [Fact]
    public void AFontThatTurnsOutTooBig_IsNotUploaded()
    {
        CanvasZoomFontCache sut = CreateSut(maxBytes: 4 * SmallestPage);
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2.5f, font);

        _maker.Finish(25, 5 * SmallestPage);
        for (int i = 0; i < 4; i++)
        {
            Frame(sut, 2.5f, font);
            sut.KeptBytes.ShouldBeLessThanOrEqualTo(4 * SmallestPage);
        }

        _maker.Copies.ShouldBeEmpty();
        _maker.Uploaded.ShouldBeEmpty();
    }

    [Fact]
    public void ALargeFont_IsCopiedOverSeveralFrames()
    {
        CanvasZoomFontCache sut = CreateSut(maxBytes: long.MaxValue / 2);
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2, font);
        _maker.Finish(20, CanvasZoomFontCache.UploadBytesPerFrame * 5 / 2);

        Frame(sut, 2, font).ShouldBe(1);
        Frame(sut, 2, font).ShouldBe(1);
        sut.IsBusy.ShouldBeTrue();
        Frame(sut, 2, font).ShouldBe(2);

        _maker.Copies.ShouldBe(new[]
        {
            CanvasZoomFontCache.UploadBytesPerFrame, CanvasZoomFontCache.UploadBytesPerFrame, CanvasZoomFontCache.UploadBytesPerFrame / 2,
        });
    }

    [Fact]
    public void TurnedOffDuringAnUpload_ItGivesUpTheTextures()
    {
        CanvasZoomFontCache sut = CreateSut(maxBytes: long.MaxValue / 2);
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2, font);
        _maker.Finish(20, CanvasZoomFontCache.UploadBytesPerFrame * 2);
        Frame(sut, 2, font);

        sut.IsEnabled = false;

        _maker.AbandonedUploads.ShouldBe(1);
    }

    [Fact]
    public void Uploads_AreSpreadOverFrames()
    {
        CanvasZoomFontCache sut = CreateSut(maxBytes: long.MaxValue / 2);
        BitmapFont[] fonts = { AddTextFont(sut, 10), AddTextFont(sut, 11), AddTextFont(sut, 12) };
        Settle(sut, 2, fonts);
        foreach (float size in new[] { 20f, 22f, 24f })
        {
            _maker.Finish(size, CanvasZoomFontCache.UploadBytesPerFrame);
        }

        for (int frame = 1; frame <= fonts.Length; frame++)
        {
            sut.IsBusy.ShouldBeTrue();
            Frame(sut, 2, fonts);
            _maker.Uploaded.Count.ShouldBe(frame);
        }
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
            work.SetResult(new RasterizedCanvasFont(new[] { new RasterizedCanvasFontPage(1, 1, new byte[SmallestPage]) }, Fnt, null));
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

    [Theory]
    [InlineData("BeginUpload", 0)]
    [InlineData("Copy", 1)]
    [InlineData("Finish", 1)]
    public void AnUploadThatFails_IsReportedOnce_AndGivesUpItsTextures(string step, int expectedAbandoned)
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2, font);
        _maker.FailingStep = step;
        _maker.Finish(20);

        for (int i = 0; i < 4; i++)
        {
            Frame(sut, 2, font).ShouldBe(1);
        }

        _errors.Single().ShouldContain("device failure");
        _maker.AbandonedUploads.ShouldBe(expectedAbandoned);
        _maker.Started.Count.ShouldBe(1);
        sut.IsBusy.ShouldBeFalse();
        sut.KeptBytes.ShouldBe(0);
    }

    [Fact]
    public void AfterAFailure_OnlyANewCharacter_AsksForTheSizeAgain()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2, font, "a");
        _maker.Finish(20);
        Frame(sut, 2, font, "ab");
        Frame(sut, 2, font, "ab");
        _maker.Started[^1].Work.SetException(new InvalidOperationException("out of memory"));

        for (int i = 0; i < 4; i++)
        {
            Frame(sut, 2, font, "ab").ShouldBe(2, "the font it has stays");
        }
        _maker.Started.Count.ShouldBe(2, "the same letters would fail the same way");

        Frame(sut, 2, font, "abc");
        Frame(sut, 2, font, "abc");
        _maker.Started.Count.ShouldBe(3);
        _maker.LastLetters.ShouldBe("abc");
        _maker.Started[^1].Work.SetException(new InvalidOperationException("out of memory"));
        for (int i = 0; i < 4; i++)
        {
            Frame(sut, 2, font, "abc");
        }
        _maker.Started.Count.ShouldBe(3);
        _errors.Count.ShouldBe(1, "once for the size, not for each letter typed");

        Frame(sut, 2, font, "abcd");
        Frame(sut, 2, font, "abcd");
        _maker.Finish(20);
        Frame(sut, 2, font, "abcd").ShouldBe(2);
        sut.IsBusy.ShouldBeFalse();
    }

    [Fact]
    public void ACharacterMadeAfterItFailed_IsAskedForAgain_WhenItsFontIsGone()
    {
        CanvasZoomFontCache sut = CreateSut(maxBytes: 4 * SmallestPage);
        BitmapFont font = AddTextFont(sut, 10);
        Settle(sut, 2, font, "a");
        _maker.Started[^1].Work.SetException(new InvalidOperationException("out of memory"));
        Frame(sut, 2, font, "a");
        Frame(sut, 2, font, "ab");
        Frame(sut, 2, font, "ab");
        _maker.Finish(20);
        Frame(sut, 2, font, "ab").ShouldBe(2);
        // A larger font takes its room.
        Settle(sut, 3, font, "a");
        _maker.Finish(30, 4 * SmallestPage);
        Frame(sut, 3, font, "a").ShouldBe(3);
        _maker.Uploaded[0].IsDisposed.ShouldBeTrue();
        int startedBefore = _maker.Started.Count;

        Settle(sut, 2, font, "a");

        _maker.Started.Count.ShouldBe(startedBefore + 1);
        _maker.LastLetters.ShouldBe("a");
    }

    [Fact]
    public void TurnedOff_ItFreesItsFonts_AndTheTextUsesItsOwn()
    {
        CanvasZoomFontCache sut = CreateSut();
        BitmapFont font = AddTextFont(sut, 10);
        Keep(sut, font, 10, 2);

        sut.IsEnabled = false;

        Frame(sut, 2, font).ShouldBe(1);
        _maker.Uploaded.Single().IsDisposed.ShouldBeTrue();
        sut.IsBusy.ShouldBeFalse();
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
