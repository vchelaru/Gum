using Gum.DataTypes;
using Gum.GueDeriving;
using Shouldly;
using Xunit;
using Text = RenderingLibrary.Graphics.Text;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A RelativeToChildren Text with a negative Width keeps its unwrapped lines (or the lines at MaxWidth); the
/// text draws past the narrower box instead of wrapping at it (#8993).
/// </summary>
public class TextRelativeToChildrenNegativeWidthTests : BaseTestClass
{
    private static TextRuntime MakeText(float width, string text, float? maxWidth = null)
    {
        TextRuntime textRuntime = new();
        textRuntime.WidthUnits = DimensionUnitType.RelativeToChildren;
        textRuntime.Width = width;
        textRuntime.HeightUnits = DimensionUnitType.RelativeToChildren;
        textRuntime.Height = 0;
        textRuntime.MaxWidth = maxWidth;
        textRuntime.Text = text;
        return textRuntime;
    }

    [Theory]
    [InlineData(-74f)]
    [InlineData(0f)]
    [InlineData(20f)]
    public void Lines_ShouldMatchUnwrappedLines_ForAnyRelativeToChildrenWidth(float width)
    {
        string content = "a a a a a aa a a a a a a a a";
        TextRuntime reference = MakeText(0, content);
        Text referenceText = (Text)reference.RenderableComponent!;

        TextRuntime text = MakeText(width, content);
        Text renderable = (Text)text.RenderableComponent!;

        referenceText.WrappedText.Count.ShouldBe(1);
        renderable.WrappedText.Count.ShouldBe(1);
        renderable.WrappedTextWidth.ShouldBe(referenceText.WrappedTextWidth);
        text.AbsoluteHeight.ShouldBe(reference.AbsoluteHeight);
        text.AbsoluteWidth.ShouldBe(reference.AbsoluteWidth + width);
    }

    [Fact]
    public void Lines_ShouldWrapAtMaxWidth_WhenWidthIsNegative()
    {
        string content = "a a a a a aa a a a a a a a a";
        float unwrappedWidth = MakeText(0, content).AbsoluteWidth;
        // Narrower than the unwrapped line and wider than the box, so wrapping at the box would move words.
        float maxWidth = unwrappedWidth - 5;
        TextRuntime reference = MakeText(0, content, maxWidth);
        Text referenceText = (Text)reference.RenderableComponent!;

        TextRuntime text = MakeText(-40, content, maxWidth);
        Text renderable = (Text)text.RenderableComponent!;

        referenceText.WrappedText.Count.ShouldBe(2);
        renderable.WrappedText.ShouldBe(referenceText.WrappedText);
        text.AbsoluteHeight.ShouldBe(reference.AbsoluteHeight);
        text.AbsoluteWidth.ShouldBe(unwrappedWidth - 40);
    }

    [Fact]
    public void Lines_ShouldStayUnwrapped_WhenTextChangesWithNegativeWidth()
    {
        TextRuntime text = MakeText(-74, "a a a");
        Text renderable = (Text)text.RenderableComponent!;

        text.Text = "a a a a a aa a a a a a a a a";

        renderable.WrappedText.Count.ShouldBe(1);
    }

    [Fact]
    public void Lines_ShouldWrapAtBox_WhenWidthUnitsChangeFromRelativeToChildren()
    {
        TextRuntime text = MakeText(-74, "a a a a a aa a a a a a a a a");
        Text renderable = (Text)text.RenderableComponent!;

        text.WidthUnits = DimensionUnitType.Absolute;
        text.Width = 40;

        renderable.WrappedText.Count.ShouldBeGreaterThan(1);
    }
}
