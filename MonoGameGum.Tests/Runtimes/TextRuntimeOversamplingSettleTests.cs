using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// Automatic oversampling never rebuilds a font while the zoom is changing. A gradual zoom, in or out,
// keeps the current font and rebuilds once to the settled size.
public class TextRuntimeOversamplingSettleTests : BaseTestClass
{
    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(16);
    private static readonly TimeSpan PastSettleDelay = TimeSpan.FromSeconds(2);

    private readonly bool _savedUseFontOversampling = TextRuntime.UseFontOversampling;
    private readonly IInMemoryFontCreator? _savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
    private readonly Func<DateTime> _savedClock = TextRuntime.OversamplingClock;
    private readonly CountingFontCreator _creator = new();
    private readonly TextRuntime _textRuntime;
    private DateTime _now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public TextRuntimeOversamplingSettleTests()
    {
        TextRuntime.UseFontOversampling = true;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _creator;
        TextRuntime.OversamplingClock = () => _now;

        _textRuntime = new TextRuntime();
        _textRuntime.FontSize = 20;
        // The creator also built the native fonts above; only oversampled builds count from here.
        _creator.RequestedSizes.Clear();
        _creator.CreatedFonts.Clear();
    }

    public override void Dispose()
    {
        // Shared oversampled fonts are static; putting the text back on its native font releases its one.
        TextRuntime.UseFontOversampling = false;
        _textRuntime.UpdateAutomaticFontOversampling(1f);

        TextRuntime.UseFontOversampling = _savedUseFontOversampling;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _savedCreator;
        TextRuntime.OversamplingClock = _savedClock;
        base.Dispose();
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_FirstFrame_RebuildsImmediately()
    {
        _textRuntime.UpdateAutomaticFontOversampling(2f).ShouldBeTrue();

        _creator.RequestedSizes.ShouldBe(new[] { 40f });
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_SettledZoomChange_RebuildsOnceAtNewSize()
    {
        RenderFrame(1f);

        RenderFrame(2f);
        _now += PastSettleDelay;
        RenderFrame(2f);
        RenderFrame(2f);

        _creator.RequestedSizes.ShouldBe(new[] { 40f });
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_WhileZoomingIn_DoesNotRebuild()
    {
        RenderFrame(1f);

        for (float zoom = 1.1f; zoom <= 3f; zoom += 0.1f)
        {
            RenderFrame(zoom).ShouldBeFalse();
        }

        _creator.RequestedSizes.ShouldBeEmpty();
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_WhileZoomingOut_KeepsTheLargerFont()
    {
        RenderFrame(3f); // first frame builds 60px
        Text text = (Text)_textRuntime.RenderableComponent!;
        BitmapFont largeFont = _creator.CreatedFonts[0];

        for (float zoom = 2.9f; zoom >= 1f; zoom -= 0.1f)
        {
            RenderFrame(zoom).ShouldBeFalse();
        }

        _creator.RequestedSizes.ShouldBe(new[] { 60f });
        text.BitmapFont.ShouldBeSameAs(largeFont);
        text.OversampleCompensationScale.ShouldBe(20f / 60f);
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_ZoomOutMidZoomIn_KeepsTheLargerFont()
    {
        RenderFrame(2f); // first frame builds 40px

        RenderFrame(2.5f);
        RenderFrame(3f);
        RenderFrame(2.5f);
        RenderFrame(1.5f);

        _creator.RequestedSizes.ShouldBe(new[] { 40f });
        ((Text)_textRuntime.RenderableComponent!).OversampleCompensationScale.ShouldBe(20f / 40f);
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_AfterZoomInSettles_RebuildsExactlyOnce()
    {
        RenderFrame(1f);
        for (float zoom = 1.25f; zoom <= 2f; zoom += 0.25f)
        {
            RenderFrame(zoom);
        }

        // Held for a few frames, still inside the settle delay.
        RenderFrame(2f).ShouldBeFalse();
        RenderFrame(2f).ShouldBeFalse();
        _creator.RequestedSizes.ShouldBeEmpty();

        _now += PastSettleDelay;
        RenderFrame(2f).ShouldBeTrue();
        RenderFrame(2f).ShouldBeFalse();
        RenderFrame(2f).ShouldBeFalse();

        _creator.RequestedSizes.ShouldBe(new[] { 40f });
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_AfterZoomOutSettles_RebuildsDownOnce()
    {
        RenderFrame(3f); // first frame builds 60px
        for (float zoom = 2.5f; zoom >= 1.5f; zoom -= 0.5f)
        {
            RenderFrame(zoom);
        }

        _now += PastSettleDelay;
        RenderFrame(1.5f).ShouldBeTrue();
        RenderFrame(1.5f).ShouldBeFalse();

        _creator.RequestedSizes.ShouldBe(new[] { 60f, 30f });
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_EndSizeBuiltBeforeZoomIn_DoesNotRebuildAfterSettling()
    {
        RenderFrame(1f);
        _textRuntime.RegenerateOversampledFont(2f).ShouldBeTrue();

        for (float zoom = 1.25f; zoom <= 2f; zoom += 0.25f)
        {
            RenderFrame(zoom);
        }
        _now += PastSettleDelay;
        RenderFrame(2f).ShouldBeFalse();

        _creator.RequestedSizes.ShouldBe(new[] { 40f });
    }

    [Fact]
    public void UpdateAutomaticFontOversampling_FontSizeChangedMidZoom_RebuildsOnceAtCurrentZoom()
    {
        RenderFrame(2f); // first frame builds 40px
        RenderFrame(2.5f);

        _textRuntime.FontSize = 30;
        // The creator also built the new native font; only oversampled builds count from here.
        _creator.RequestedSizes.Clear();

        RenderFrame(2.5f).ShouldBeTrue();
        RenderFrame(3f).ShouldBeFalse();
        RenderFrame(3.5f).ShouldBeFalse();

        _creator.RequestedSizes.ShouldBe(new[] { 75f });
    }

    private bool RenderFrame(float zoom)
    {
        _now += Frame;
        return _textRuntime.UpdateAutomaticFontOversampling(zoom);
    }

    private const string StubFontData =
@"info face=""Arial"" size=-18 bold=0 italic=0 charset="""" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0
common lineHeight=18 base=18 scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4
page id=0 file=""x.png""
chars count=1
char id=32 x=0 y=0 width=9 height=13 xoffset=0 yoffset=4 xadvance=9 page=0 chnl=15
";

    private sealed class CountingFontCreator : IInMemoryFontCreator
    {
        public List<float> RequestedSizes { get; } = new();
        public List<BitmapFont> CreatedFonts { get; } = new();

        public BitmapFont? TryCreateFont(BmfcSave bmfcSave)
        {
            RequestedSizes.Add(bmfcSave.FontSize);
            BitmapFont font = new BitmapFont((Texture2D)null!, StubFontData);
            font.SetFontPattern(256, 256);
            CreatedFonts.Add(font);
            return font;
        }
    }
}
