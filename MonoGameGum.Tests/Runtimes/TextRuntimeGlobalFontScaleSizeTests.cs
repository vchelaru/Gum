using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Wireframe;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Issue #9431: a text with FontSize S and GlobalFontScale G is the same as a text with FontSize S*G and GlobalFontScale 1.
/// </summary>
public class TextRuntimeGlobalFontScaleSizeTests : BaseTestClass
{
    private const string Words = "A BA AAB B ABBA BA A AB BAAB A";

    private readonly bool _savedUseFontOversampling = TextRuntime.UseFontOversampling;
    private readonly IInMemoryFontCreator? _savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
    private readonly float _savedGlobalFontScale = SystemManagers.GlobalFontScale;

    public override void Dispose()
    {
        TextRuntime.UseFontOversampling = _savedUseFontOversampling;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = _savedCreator;
        SystemManagers.GlobalFontScale = _savedGlobalFontScale;
        base.Dispose();
    }

    // Advances and line heights that no single factor turns into those of another size, as hinted fonts have.
    private sealed class NonlinearFontCreator : IInMemoryFontCreator
    {
        public List<float> RequestedSizes { get; } = new List<float>();
        public Func<float, bool> CanMake { get; init; } = _ => true;
        public bool Throws { get; init; }

        public BitmapFont? TryCreateFont(BmfcSave bmfcSave)
        {
            RequestedSizes.Add(bmfcSave.FontSize);
            if (!CanMake(bmfcSave.FontSize))
            {
                return Throws ? throw new InvalidOperationException("boom") : null;
            }
            int size = (int)MathF.Round(bmfcSave.FontSize);
            int wide = size / 2 + size % 5 + bmfcSave.OutlineThickness + (bmfcSave.IsBold ? 1 : 0);
            int narrow = size / 3 + size % 3 + bmfcSave.OutlineThickness;
            int lineHeight = size + size / 7 + size % 4;
            string exactSize = bmfcSave.FontSize.ToString(CultureInfo.InvariantCulture);
            string fontData =
$@"info face=""Arial"" size=-{exactSize} bold=0 italic=0 charset="""" unicode=1 stretchH=100 smooth=1 aa=1 padding=0,0,0,0 spacing=1,1 outline=0
common lineHeight={lineHeight} base={size} scaleW=256 scaleH=256 pages=1 packed=0 alphaChnl=0 redChnl=4 greenChnl=4 blueChnl=4
page id=0 file=""x.png""
chars count=3
char id=32 x=0 y=0 width=0 height=0 xoffset=0 yoffset=4 xadvance={narrow} page=0 chnl=15
char id=65 x=0 y=0 width={wide} height=13 xoffset=0 yoffset=4 xadvance={wide} page=0 chnl=15
char id=66 x=0 y=0 width={narrow} height=13 xoffset=0 yoffset=4 xadvance={narrow} page=0 chnl=15
";
            BitmapFont font = new((Texture2D)null!, fontData);
            font.SetFontPattern(256, 256);
            return font;
        }
    }

    private static TextRuntime CreateText(float fontSize, float fontScale, string text, float letterSpacing = 0)
    {
        TextRuntime textRuntime = new();
        textRuntime.Width = 130;
        textRuntime.WidthUnits = DimensionUnitType.Absolute;
        textRuntime.HeightUnits = DimensionUnitType.RelativeToChildren;
        textRuntime.Height = 0;
        textRuntime.FontSize = fontSize;
        textRuntime.FontScale = fontScale;
        textRuntime.LetterSpacing = letterSpacing;
        textRuntime.Text = text;
        return textRuntime;
    }

    private static string Describe(TextRuntime textRuntime)
    {
        Text text = (Text)textRuntime.RenderableComponent!;
        IEnumerable<string> runs = text.InlineVariables.Select(run => run.Value is BitmapFont runFont
            ? $"{run.StartIndex}+{run.CharacterCount} lh{runFont.LineHeightInPixels} drawn lh{(run.OversampledFont as BitmapFont)?.LineHeightInPixels} x{run.OversampledFontScale:0.###}"
            : $"{run.StartIndex}+{run.CharacterCount} {run.VariableName} {run.Value}");
        return string.Join("|", text.WrappedText)
            + FormattableString.Invariant($" size {textRuntime.AbsoluteWidth:0.##}x{textRuntime.AbsoluteHeight:0.##}")
            + FormattableString.Invariant($" text {text.WrappedTextWidth:0.##}x{text.WrappedTextHeight:0.##}")
            + FormattableString.Invariant($" font lh{text.BitmapFont!.LineHeightInPixels} x{((IText)text).FontScale:0.###}")
            + " runs " + string.Join(";", runs);
    }

    [Theory]
    [InlineData(20, 0.5f)]
    [InlineData(20, 1.5f)]
    [InlineData(12, 2f)]
    [InlineData(18, 1.25f)]
    public void TextAtGlobalFontScale_MatchesTheTextOfThatFontSize(float fontSize, float globalFontScale)
    {
        string[] formats =
        {
            Words,
            "A BA [FontSize={0}]AAB B[/FontSize] ABBA BA A",
            "A BA [FontScale=1.5]AAB B[/FontScale] ABBA BA A",
            "A BA [IsBold=true]AAB B[/IsBold] ABBA BA A",
        };
        List<string> differences = new List<string>();
        foreach (bool isOversampling in new[] { false, true })
        foreach (float zoom in new[] { 0.5f, 1f, 1.5f, 3f })
        foreach (float fontScale in new[] { 1f, 1.5f })
        foreach (float letterSpacing in new[] { 0f, 2f })
        foreach (string format in formats)
        {
            TextRuntime.UseFontOversampling = isOversampling;
            CustomSetPropertyOnRenderable.InMemoryFontCreator = new NonlinearFontCreator();

            string GetResult(float size, float runSize, float spacing, float scale)
            {
                SystemManagers.GlobalFontScale = scale;
                TextRuntime text = CreateText(size, fontScale, string.Format(CultureInfo.InvariantCulture, format, runSize), spacing);
                string before = $"{text.AbsoluteWidth}x{text.AbsoluteHeight}";
                text.UpdateAutomaticFontOversampling(zoom);
                $"{text.AbsoluteWidth}x{text.AbsoluteHeight}".ShouldBe(before, "because zoom must not change layout");
                return Describe(text);
            }

            string expected = GetResult(fontSize * globalFontScale, 24 * globalFontScale, letterSpacing * globalFontScale, 1);
            string actual = GetResult(fontSize, 24, letterSpacing, globalFontScale);
            if (actual != expected)
            {
                differences.Add($"oversampling {isOversampling} zoom {zoom} FontScale {fontScale} spacing {letterSpacing} '{format}':\n  {expected}\n  {actual}");
            }
        }

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    [Theory]
    [InlineData(false, 1f)]
    [InlineData(false, 2f)]
    [InlineData(true, 1f)]
    [InlineData(true, 2f)]
    public void NoFontOfTheScaledSize_StretchesTheNormalFont_AndDrawsWhatItMeasures(bool throws, float zoom)
    {
        TextRuntime.UseFontOversampling = true;
        NonlinearFontCreator creator = new() { CanMake = size => size is 20 or 40, Throws = throws };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime atOne = CreateText(20, 1, "ABBA");
        float widthAtOne = ((Text)atOne.RenderableComponent!).WrappedTextWidth;
        float heightAtOne = atOne.AbsoluteHeight;
        SystemManagers.GlobalFontScale = 1.5f;

        TextRuntime text = CreateText(20, 1, "ABBA");
        text.UpdateAutomaticFontOversampling(zoom);

        Text renderable = (Text)text.RenderableComponent!;
        renderable.WrappedTextWidth.ShouldBe(widthAtOne * 1.5f, tolerance: 0.01f);
        text.AbsoluteHeight.ShouldBe(heightAtOne * 1.5f, tolerance: 0.01f);
        // A creator that throws is not asked for that family again, so its text keeps the normal font at any zoom.
        ((IText)renderable).FontScale.ShouldBe(throws ? 1.5f : 1.5f / zoom, tolerance: 0.0001f,
            "because the drawn font leaves the scale out too");
        creator.RequestedSizes.ShouldNotContain(60, "because the zoomed font must match the font that was measured");

        creator.RequestedSizes.Clear();
        text.UpdateLayout();
        text.UpdateLayout();
        text.UpdateAutomaticFontOversampling(zoom);
        creator.RequestedSizes.ShouldBeEmpty("because a size that failed is not tried again every layout");
    }

    [Fact]
    public void RunFontOfTheScaledSizeMissing_StretchesOnlyTheRun()
    {
        NonlinearFontCreator creator = new() { CanMake = size => size is 20 or 30 or 24 };
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime runOnly = CreateText(24, 1, "AAB");
        SystemManagers.GlobalFontScale = 1.5f;

        TextRuntime text = CreateText(20, 1, "[FontSize=24]AAB[/FontSize]");

        ((Text)text.RenderableComponent!).BitmapFont!.LineHeightInPixels.ShouldBe(30 + 4 + 2);
        ((Text)text.RenderableComponent!).WrappedTextWidth.ShouldBe(
            ((Text)runOnly.RenderableComponent!).WrappedTextWidth, tolerance: 0.01f, "because both are the size 24 font at 1.5");
    }

    [Fact]
    public void FontAssignedDirectly_IsKeptAndStretched()
    {
        NonlinearFontCreator creator = new();
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime text = CreateText(20, 1, "ABBA");
        BitmapFont custom = new NonlinearFontCreator().TryCreateFont(new BmfcSave { FontSize = 17 })!;
        text.Typeface = custom;
        float widthAtOne = ((Text)text.RenderableComponent!).WrappedTextWidth;
        creator.RequestedSizes.Clear();

        SystemManagers.GlobalFontScale = 2;
        text.UpdateLayout();

        ((Text)text.RenderableComponent!).BitmapFont.ShouldBeSameAs(custom);
        ((Text)text.RenderableComponent!).WrappedTextWidth.ShouldBe(widthAtOne * 2);
        creator.RequestedSizes.ShouldBeEmpty();
    }

    [Fact]
    public void GlobalFontScaleChangesAndReturns_NextLayoutUsesTheMatchingFont()
    {
        TextRuntime.UseFontOversampling = false;
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new NonlinearFontCreator();
        string markup = "A BA [FontSize=24]AAB B[/FontSize] ABBA BA A";
        TextRuntime text = CreateText(20, 1, markup);
        string atOne = Describe(text);

        SystemManagers.GlobalFontScale = 1.5f;
        string expected = Describe(CreateText(20, 1, markup));
        text.UpdateLayout();
        Describe(text).ShouldBe(expected);
        expected.ShouldNotBe(atOne);

        SystemManagers.GlobalFontScale = 1;
        text.UpdateLayout();
        Describe(text).ShouldBe(atOne);
    }

    [Fact]
    public void ChildOfALaidOutParent_PicksUpTheNewScale()
    {
        CustomSetPropertyOnRenderable.InMemoryFontCreator = new NonlinearFontCreator();
        ContainerRuntime parent = new();
        parent.HeightUnits = DimensionUnitType.RelativeToChildren;
        parent.Height = 0;
        TextRuntime text = CreateText(20, 1, Words);
        parent.AddChild(text);

        SystemManagers.GlobalFontScale = 1.5f;
        parent.UpdateLayout();

        Describe(text).ShouldBe(Describe(CreateText(20, 1, Words)));
        parent.AbsoluteHeight.ShouldBe(text.AbsoluteHeight);
    }

    [Fact]
    public void FontScaleAnimates_AtAnotherGlobalFontScale_BuildsNoFont()
    {
        NonlinearFontCreator creator = new();
        CustomSetPropertyOnRenderable.InMemoryFontCreator = creator;
        TextRuntime.UseFontOversampling = true;
        SystemManagers.GlobalFontScale = 1.5f;
        TextRuntime text = CreateText(20, 0.1f, Words);
        text.UpdateAutomaticFontOversampling(2);
        creator.RequestedSizes.ShouldContain(60);
        creator.RequestedSizes.Clear();

        for (float fontScale = 0.1f; fontScale < 2; fontScale += 0.1f)
        {
            text.FontScale = fontScale;
            text.UpdateLayout();
            text.UpdateAutomaticFontOversampling(2);
        }

        creator.RequestedSizes.ShouldBeEmpty();
    }
}
