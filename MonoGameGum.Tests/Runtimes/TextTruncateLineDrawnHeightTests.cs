using Gum.DataTypes;
using Gum.GueDeriving;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;
using Text = RenderingLibrary.Graphics.Text;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// #8338: TruncateLine keeps only the lines whose drawn heights fit the box, so a line a size run makes taller
/// counts as more than one base line. Skia does the same (SkiaGum.Tests TextTruncateLineDrawnHeightTests).
/// </summary>
public class TextTruncateLineDrawnHeightTests : BaseTestClass
{
    private static Text Make(string markup, float baseLines, float? width = null, bool ellipsis = false)
    {
        TextRuntime runtime = new();
        Text renderable = (Text)runtime.RenderableComponent!;
        runtime.HeightUnits = DimensionUnitType.Absolute;
        runtime.Height = renderable.LineHeightInPixels * baseLines;
        if (width != null)
        {
            runtime.WidthUnits = DimensionUnitType.Absolute;
            runtime.Width = width.Value;
        }
        runtime.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
        runtime.IsTruncatingWithEllipsisOnLastLine = ellipsis;
        runtime.Text = markup;
        runtime.UpdateLayout();
        return renderable;
    }

    [Theory]
    [InlineData("a\nb\nc\nd", 2, 2)]
    [InlineData("a\nb\nc\nd", 2.5f, 2)]
    [InlineData("[Color=Red]a[/Color]\nb\nc\nd", 2, 2)]
    [InlineData("[FontScale=0.5]a\nb\nc\nd[/FontScale]", 2, 2)]
    [InlineData("[FontScale=2]a\nb\nc\nd[/FontScale]", 2, 1)]
    [InlineData("[FontScale=2]a\nb\nc\nd[/FontScale]", 1.5f, 1)]
    [InlineData("[FontScale=5]hi[/FontScale]", 1, 1)]
    [InlineData("a\nb", 0.5f, 0)]
    [InlineData("a\n[FontScale=2]b[/FontScale]\nc\nd", 3, 2)]
    [InlineData("a\n[FontScale=2]b[/FontScale]\nc\nd", 4, 3)]
    [InlineData("a\n[FontScale=2]b[/FontScale]\nc\nd", 10, 4)]
    public void TruncateLine_KeepsTheLinesWhoseDrawnHeightFits(string markup, float baseLines, int expectedLines)
    {
        Text text = Make(markup, baseLines);

        text.WrappedText.Count.ShouldBe(expectedLines);
        if (expectedLines > 1)
        {
            text.GetDrawnLineTop(text.WrappedText.Count).ShouldBeLessThanOrEqualTo(text.LineHeightInPixels * baseLines + 0.001f);
        }
    }

    // Each word is wider than the box, so every line comes from a mid-word break.
    [Theory]
    [InlineData("a [FontScale=2]b[/FontScale]")]
    [InlineData("a b")]
    public void TruncateLine_MidWordBrokenLines_KeepOnlyTheLinesThatFit(string markup)
    {
        Text text = Make(markup, 1, width: 5);

        text.WrappedText.Count.ShouldBe(1);
        text.WrappedText[0].Trim().ShouldBe("a");
    }

    [Fact]
    public void TruncateLine_TallRuns_PutTheEllipsisOnTheLastLineThatFits()
    {
        Text text = Make("[FontScale=2]one two three four five six[/FontScale]", 2, width: 150, ellipsis: true);

        text.WrappedText.Count.ShouldBe(1);
        text.WrappedText[0].ShouldEndWith("...");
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
        TextRuntime runtime = new();
        Text renderable = (Text)runtime.RenderableComponent!;
        runtime.HeightUnits = DimensionUnitType.Absolute;
        runtime.Height = renderable.LineHeightInPixels * unscaledLines;
        if (centered)
        {
            runtime.VerticalAlignment = VerticalAlignment.Center;
        }
        runtime.LineHeightMultiplier = multiplier;
        runtime.FontScale = fontScale;
        runtime.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
        runtime.Text = markup;
        runtime.UpdateLayout();

        renderable.WrappedText.Count.ShouldBe(expectedLines);
        renderable.GetDrawnLineTop(expectedLines).ShouldBeLessThanOrEqualTo(runtime.Height + 0.001f);
    }

    [Fact]
    public void TruncateLine_LineHeightMultiplierOrFontScaleChangedAfterText_ReTruncates()
    {
        TextRuntime runtime = new();
        Text renderable = (Text)runtime.RenderableComponent!;
        runtime.HeightUnits = DimensionUnitType.Absolute;
        runtime.Height = renderable.LineHeightInPixels * 4;
        runtime.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
        runtime.Text = "a\nb\nc\nd\ne\nf";
        runtime.UpdateLayout();
        renderable.WrappedText.Count.ShouldBe(4);

        runtime.LineHeightMultiplier = 1.9f;
        renderable.WrappedText.Count.ShouldBe(2);

        runtime.LineHeightMultiplier = 1;
        runtime.FontScale = 2;
        renderable.WrappedText.Count.ShouldBe(2);

        runtime.FontScale = 1;
        renderable.WrappedText.Count.ShouldBe(4);
    }

    [Fact]
    public void TruncateLine_TallRuns_RespectsMaxNumberOfLines()
    {
        TextRuntime runtime = new();
        Text renderable = (Text)runtime.RenderableComponent!;
        runtime.HeightUnits = DimensionUnitType.Absolute;
        runtime.Height = renderable.LineHeightInPixels * 10;
        runtime.TextOverflowVerticalMode = TextOverflowVerticalMode.TruncateLine;
        runtime.MaxNumberOfLines = 2;
        runtime.Text = "[FontScale=2]a\nb\nc\nd[/FontScale]";
        runtime.UpdateLayout();

        renderable.WrappedText.Count.ShouldBe(2);
    }
}
