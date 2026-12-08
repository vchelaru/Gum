using Gum.DataTypes;
using Gum.GueDeriving;
using RenderingLibrary.Graphics;
using Shouldly;
using Topten.RichTextKit;

namespace SkiaGum.Tests.Renderables;

/// <summary>
/// #8338: pins Skia's TruncateLine, the reference MonoGame and raylib match: a line a size run makes taller
/// counts as more than one base line, and a smaller run does not shrink its line.
/// </summary>
public class TextTruncateLineDrawnHeightTests : BaseTestClass
{
    [Theory]
    [InlineData("a\nb\nc\nd", 2, 2)]
    [InlineData("[FontScale=0.5]a\nb\nc\nd[/FontScale]", 2, 2)]
    [InlineData("[FontScale=2]a\nb\nc\nd[/FontScale]", 2, 1)]
    [InlineData("[FontScale=2]a\nb\nc\nd[/FontScale]", 1.5f, 1)]
    [InlineData("a\nb", 0.5f, 0)]
    public void TruncateLine_KeepsTheLinesWhoseDrawnHeightFits(string markup, float baseLines, int expectedLines)
    {
        TextRuntime plain = new();
        plain.Text = "a\nb";
        TextBlock plainBlock = ((SkiaGum.Text)plain.RenderableComponent!).GetTextBlock();
        float h = plainBlock.Lines[1].YCoord - plainBlock.Lines[0].YCoord;

        TextRuntime runtime = new();
        runtime.HeightUnits = DimensionUnitType.Absolute;
        runtime.Height = h * baseLines;
        runtime.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
        runtime.Text = markup;
        runtime.UpdateLayout();

        ((SkiaGum.Text)runtime.RenderableComponent!).GetTextBlock().Lines.Count.ShouldBe(expectedLines);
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
        TextRuntime plain = new();
        plain.Text = "a\nb";
        TextBlock plainBlock = ((SkiaGum.Text)plain.RenderableComponent!).GetTextBlock();
        float h = plainBlock.Lines[1].YCoord - plainBlock.Lines[0].YCoord;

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

        ((SkiaGum.Text)runtime.RenderableComponent!).GetTextBlock().Lines.Count.ShouldBe(expectedLines);
    }

    [Fact]
    public void TruncateLine_LineHeightMultiplierOrFontScaleChangedAfterText_ReTruncates()
    {
        TextRuntime plain = new();
        plain.Text = "a\nb";
        TextBlock plainBlock = ((SkiaGum.Text)plain.RenderableComponent!).GetTextBlock();
        float h = plainBlock.Lines[1].YCoord - plainBlock.Lines[0].YCoord;

        TextRuntime runtime = new();
        runtime.HeightUnits = DimensionUnitType.Absolute;
        runtime.Height = h * 4;
        runtime.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
        runtime.Text = "a\nb\nc\nd\ne\nf";
        runtime.UpdateLayout();
        SkiaGum.Text text = (SkiaGum.Text)runtime.RenderableComponent!;
        text.GetTextBlock().Lines.Count.ShouldBe(4);

        runtime.LineHeightMultiplier = 1.9f;
        text.GetTextBlock().Lines.Count.ShouldBe(2);

        runtime.LineHeightMultiplier = 1;
        runtime.FontScale = 2;
        text.GetTextBlock().Lines.Count.ShouldBe(2);

        runtime.FontScale = 1;
        text.GetTextBlock().Lines.Count.ShouldBe(4);
    }
}
