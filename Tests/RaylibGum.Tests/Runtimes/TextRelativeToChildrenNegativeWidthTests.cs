using Gum.DataTypes;
using Gum.GueDeriving;
using Shouldly;
using Xunit;
using Text = Gum.Renderables.Text;

namespace RaylibGum.Tests.Runtimes;

/// <summary>
/// A RelativeToChildren Text with a negative Width keeps its unwrapped lines; the text draws past the
/// narrower box instead of wrapping at it (#8993).
/// </summary>
public class TextRelativeToChildrenNegativeWidthTests : BaseTestClass
{
    private static TextRuntime MakeText(float width, string text)
    {
        TextRuntime textRuntime = new();
        textRuntime.WidthUnits = DimensionUnitType.RelativeToChildren;
        textRuntime.Width = width;
        textRuntime.HeightUnits = DimensionUnitType.RelativeToChildren;
        textRuntime.Height = 0;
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
        text.AbsoluteHeight.ShouldBe(reference.AbsoluteHeight);
        text.AbsoluteWidth.ShouldBe(reference.AbsoluteWidth + width);
    }
}
