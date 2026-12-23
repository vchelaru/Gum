using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// Issue #9525: which larger fonts an oversampled text asks for, and how long it holds them.
public class TextRuntimeOversampledRunFontTests : BaseTestClass
{
    private readonly bool _savedUseFontOversampling = TextRuntime.UseFontOversampling;
    private readonly IInMemoryFontCreator? _savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
    private readonly RecordingFontCreator _creator = new();

    public TextRuntimeOversampledRunFontTests()
    {
        TextRuntime.UseFontOversampling = true;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _creator;
    }

    public override void Dispose()
    {
        TextRuntime.UseFontOversampling = _savedUseFontOversampling;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _savedCreator;
        base.Dispose();
    }

    [Fact]
    public void RegenerateOversampledFont_FontRun_DrawsFromItsOwnLargerFont()
    {
        TextRuntime sut = CreateText("A[FontSize=30]B[/FontSize]A");

        sut.RegenerateOversampledFont(2f).ShouldBeTrue();

        InlineVariable[] runs = GetFontRuns(sut);
        runs[0].OversampledFont.ShouldNotBeNull();
        runs[0].OversampledFont.ShouldNotBeSameAs(GetText(sut).BitmapFont);
        runs[0].OversampledFontScale.ShouldBe(0.5f);
        _creator.CountRequestsAt(60f).ShouldBe(1);
        runs[1].OversampledFont.ShouldBeSameAs(GetText(sut).BitmapFont, "because the text after the closing tag is in the base font");
    }

    [Fact]
    public void RegenerateOversampledFont_SameRunInTwoTexts_SharesTheFontUntilNeitherUsesIt()
    {
        TextRuntime first = CreateText("A[FontSize=30]B[/FontSize]");
        TextRuntime second = CreateText("B[FontSize=30]A[/FontSize]");
        first.RegenerateOversampledFont(2f);
        second.RegenerateOversampledFont(2f);

        _creator.CountRequestsAt(60f).ShouldBe(1);

        first.RegenerateOversampledFont(3.5f);
        CreateText("[FontSize=30]A[/FontSize]").RegenerateOversampledFont(2f);

        _creator.CountRequestsAt(60f).ShouldBe(1, "because the second text still uses it");
    }

    [Fact]
    public void FontChange_ReleasesTheRunFonts()
    {
        TextRuntime first = CreateText("A[FontSize=30]B[/FontSize]");
        first.RegenerateOversampledFont(2f);

        first.FontSize = 22;
        CreateText("[FontSize=30]A[/FontSize]").RegenerateOversampledFont(2f);

        _creator.CountRequestsAt(60f).ShouldBe(2);
    }

    [Fact]
    public void Text_ChangedToPlain_ReleasesTheRunFontsOnTheNextFrame()
    {
        TextRuntime first = CreateText("A[FontSize=30]B[/FontSize]");
        first.UpdateAutomaticFontOversampling(2f).ShouldBeTrue();

        first.Text = "AB";
        first.UpdateAutomaticFontOversampling(2f);
        CreateText("[FontSize=30]A[/FontSize]").RegenerateOversampledFont(2f);

        _creator.CountRequestsAt(60f).ShouldBe(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FontScale_PulsingAroundOne_AsksForNoFont(bool isCustomFont)
    {
        Func<DateTime> savedClock = TextRuntime.OversamplingClock;
        DateTime now = new(2026, 1, 1);
        try
        {
            TextRuntime.OversamplingClock = () => now;
            TextRuntime sut = CreateText("A[FontSize=30]B[/FontSize]");
            sut.OutlineThickness = 2;
            sut.HasDropshadow = true;
            sut.DropshadowBlur = 3;
            sut.UseCustomFont = isCustomFont;
            sut.CustomFontFile = isCustomFont ? "Missing.fnt" : null;
            sut.UpdateAutomaticFontOversampling(3f);
            _creator.Requests.Clear();

            for (int pulse = 0; pulse < 10; pulse++)
            {
                foreach (float fontScale in new[] { 0.9f, 1.1f })
                {
                    sut.FontScale = fontScale;
                    sut.UpdateAutomaticFontOversampling(3f);
                    // Holding still at each end gives a rebuild its chance.
                    now = now.AddSeconds(1);
                    sut.UpdateAutomaticFontOversampling(3f);
                }
            }

            _creator.Requests.ShouldBeEmpty();
        }
        finally
        {
            TextRuntime.OversamplingClock = savedClock;
        }
    }

    [Fact]
    public void Text_NewMarkupWhileOversampled_DrawsFromItsLargerFontOnTheNextFrame()
    {
        TextRuntime sut = CreateText("A");
        sut.UpdateAutomaticFontOversampling(2f).ShouldBeTrue();

        sut.Text = "A[FontSize=30]B[/FontSize]";
        sut.UpdateAutomaticFontOversampling(2f);

        GetFontRuns(sut)[0].OversampledFont.ShouldNotBeNull();
        int requests = _creator.Requests.Count;
        sut.UpdateAutomaticFontOversampling(2f);
        _creator.Requests.Count.ShouldBe(requests, "because an unchanged text looks nothing up again");
    }

    [Fact]
    public void RegenerateOversampledFont_OutlineAndShadowBlur_GrowWithTheFont()
    {
        TextRuntime sut = CreateText("A");
        sut.OutlineThickness = 2;
        sut.HasDropshadow = true;
        sut.DropshadowBlur = 3;

        sut.RegenerateOversampledFont(2f).ShouldBeTrue();

        BmfcSave oversampled = _creator.Requests.Last(save => save.FontSize == 40f);
        oversampled.OutlineThickness.ShouldBe(4);
        oversampled.DropshadowBlur.ShouldBe(6);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UpdateAutomaticFontOversampling_FontNotMadeFromTheTextsFont_KeepsIt(bool isCustomFont)
    {
        BitmapFont custom = new((Texture2D)null!, StubFontData);
        TextRuntime sut = new();
        sut.FontSize = 20;
        sut.Font = isCustomFont ? "StubFont" : null;
        sut.UseCustomFont = isCustomFont;
        sut.CustomFontFile = isCustomFont ? "Missing.fnt" : null;
        GetText(sut).BitmapFont = custom;
        _creator.Requests.Clear();

        sut.UpdateAutomaticFontOversampling(2f).ShouldBeFalse();

        GetText(sut).BitmapFont.ShouldBeSameAs(custom);
        _creator.Requests.ShouldBeEmpty();
    }

    private static Text GetText(TextRuntime textRuntime) => (Text)textRuntime.RenderableComponent!;

    private static InlineVariable[] GetFontRuns(TextRuntime textRuntime) =>
        GetText(textRuntime).InlineVariables.Where(variable => variable.VariableName == "BitmapFont").ToArray();

    private static TextRuntime CreateText(string text)
    {
        TextRuntime textRuntime = new();
        textRuntime.Font = "StubFont";
        textRuntime.FontSize = 20;
        textRuntime.Text = text;
        return textRuntime;
    }

    private const string StubFontData =
@"info face=""Arial"" size=-18 bold=0 italic=0 charset="""" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0
common lineHeight=21 base=17 scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4
page id=0 file=""StubFont_0.png""
chars count=3
char id=32   x=0   y=0   width=3     height=1     xoffset=-1    yoffset=20    xadvance=5     page=0  chnl=15
char id=65   x=0   y=0   width=10    height=10    xoffset=0     yoffset=0     xadvance=10    page=0  chnl=15
char id=66   x=10  y=0   width=10    height=10    xoffset=0     yoffset=0     xadvance=10    page=0  chnl=15
";

    private sealed class RecordingFontCreator : IInMemoryFontCreator
    {
        public List<BmfcSave> Requests { get; } = new();

        public int CountRequestsAt(float fontSize) => Requests.Count(request => request.FontSize == fontSize);

        public BitmapFont? TryCreateFont(BmfcSave bmfcSave)
        {
            Requests.Add(bmfcSave);
            BitmapFont font = new((Texture2D)null!, StubFontData);
            font.SetFontPattern(256, 256);
            return font;
        }
    }
}
