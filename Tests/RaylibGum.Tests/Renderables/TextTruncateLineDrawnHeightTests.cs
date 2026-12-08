using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Renderables;
using RenderingLibrary.Graphics;
using Shouldly;

namespace RaylibGum.Tests.Renderables;

/// <summary>
/// #8338: TruncateLine keeps only the lines whose drawn heights fit the box, so a line a size run makes taller
/// counts as more than one base line, as on MonoGame and Skia.
/// </summary>
public class TextTruncateLineDrawnHeightTests : BaseTestClass
{
    private static float PlainLineAdvance()
    {
        TextRuntime plain = new();
        plain.Text = "a\nb";
        float advance = ((Text)plain.RenderableComponent!).GetLineTopOffsets()[1];
        advance.ShouldBeGreaterThan(0);
        return advance;
    }

    [Theory]
    [InlineData("a\nb\nc\nd", 2, 2)]
    [InlineData("[FontScale=0.5]a\nb\nc\nd[/FontScale]", 2, 2)]
    [InlineData("[FontScale=2]a\nb\nc\nd[/FontScale]", 2, 1)]
    [InlineData("a\n[FontScale=2]b[/FontScale]\nc\nd", 3, 2)]
    [InlineData("a\n[FontScale=2]b[/FontScale]\nc\nd", 4, 3)]
    public void TruncateLine_KeepsTheLinesWhoseDrawnHeightFits(string markup, float baseLines, int expectedLines)
    {
        float h = PlainLineAdvance();

        TextRuntime runtime = new();
        runtime.HeightUnits = DimensionUnitType.Absolute;
        runtime.Height = h * baseLines;
        runtime.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
        runtime.Text = markup;
        runtime.UpdateLayout();

        ((Text)runtime.RenderableComponent!).WrappedText.Count.ShouldBe(expectedLines);
    }

    // #8997: a line's height includes LineHeightMultiplier and FontScale, so that is what has to fit the box.
    [Theory]
    [InlineData("a\nb\nc\nd\ne\nf", 1f, 1f, 2, 2)]
    [InlineData("a\nb\nc\nd\ne\nf", 1.9f, 1f, 2, 1)]
    [InlineData("a\nb\nc\nd\ne\nf", 1.9f, 1f, 4, 2)]
    [InlineData("a\nb\nc\nd\ne\nf", 0.5f, 1f, 2, 4)]
    [InlineData("a\nb\nc\nd\ne\nf", 1f, 2f, 4, 2)]
    [InlineData("a\n[FontScale=2]b[/FontScale]\nc\nd", 1.5f, 1f, 4, 2)]
    [InlineData("a\nb\nc\nd\ne\nf", 0.6f, 1f, 2, 3)]
    [InlineData("a\nb\nc\nd\ne\nf", 0.6f, 1f, 4, 6)]
    [InlineData("a\nb\nc\nd\ne\nf", 1f, 1.5f, 4, 2)]
    [InlineData("a\nb\nc\nd\ne\nf", 1.9f, 0.5f, 4, 4)]
    // A size run is never multiplied, so its line advances 2 base lines at any multiplier (TextLineHeight.Compute).
    [InlineData("a\n[FontScale=2]b[/FontScale]\nc\nd\ne\nf", 0.6f, 1f, 4, 4)]
    [InlineData("a\n[FontScale=2]b[/FontScale]\nc\nd\ne\nf", 1.9f, 1f, 4, 2)]
    [InlineData("a\nb\nc\nd\ne\nf", 1.9f, 1f, 4, 2, true)]
    public void TruncateLine_LineHeightMultiplierAndFontScale_KeepTheLinesThatFit(string markup, float multiplier, float fontScale, float unscaledLines, int expectedLines, bool centered = false)
    {
        float h = PlainLineAdvance();

        TextRuntime runtime = new();
        runtime.HeightUnits = DimensionUnitType.Absolute;
        runtime.Height = h * unscaledLines;
        if (centered)
        {
            runtime.VerticalAlignment = VerticalAlignment.Center;
        }
        runtime.LineHeightMultiplier = multiplier;
        runtime.FontScale = fontScale;
        runtime.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
        runtime.Text = markup;
        runtime.UpdateLayout();

        ((Text)runtime.RenderableComponent!).WrappedText.Count.ShouldBe(expectedLines);
    }

    [Fact]
    public void TruncateLine_LineHeightMultiplierOrFontScaleChangedAfterText_ReTruncates()
    {
        float h = PlainLineAdvance();

        TextRuntime runtime = new();
        runtime.HeightUnits = DimensionUnitType.Absolute;
        runtime.Height = h * 4;
        runtime.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
        runtime.Text = "a\nb\nc\nd\ne\nf";
        runtime.UpdateLayout();
        Text text = (Text)runtime.RenderableComponent!;
        text.WrappedText.Count.ShouldBe(4);

        runtime.LineHeightMultiplier = 1.9f;
        text.WrappedText.Count.ShouldBe(2);

        runtime.LineHeightMultiplier = 1;
        runtime.FontScale = 2;
        text.WrappedText.Count.ShouldBe(2);

        runtime.FontScale = 1;
        text.WrappedText.Count.ShouldBe(4);
    }

    // Each word is wider than the box, so every line comes from a mid-word break.
    [Theory]
    [InlineData("a [FontScale=2]b[/FontScale]")]
    [InlineData("a b")]
    public void TruncateLine_MidWordBrokenLines_KeepOnlyTheLinesThatFit(string markup)
    {
        float h = PlainLineAdvance();

        TextRuntime runtime = new();
        runtime.HeightUnits = DimensionUnitType.Absolute;
        runtime.Height = h;
        runtime.WidthUnits = DimensionUnitType.Absolute;
        runtime.Width = 5;
        runtime.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
        runtime.Text = markup;
        runtime.UpdateLayout();

        Text text = (Text)runtime.RenderableComponent!;
        text.WrappedText.Count.ShouldBe(1);
        text.WrappedText[0].Trim().ShouldBe("a");
    }
}
