using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A text variable set by name on an element that holds a text but is not a TextRuntime (a Text root with a
/// Forms behavior, #8713) is written to the renderable. One that changes the measured size lays the element out,
/// as the TextRuntime property does.
/// </summary>
public class PlainTextElementLayoutTests : BaseTestClass
{
    [Theory]
    [InlineData("LineHeightMultiplier", 2f, false)]
    [InlineData("LineHeightMultiplier", 2f, true)]
    [InlineData("LetterSpacing", 9f, false)]
    [InlineData("LetterSpacing", 9f, true)]
    [InlineData("MaxNumberOfLines", 1, false)]
    [InlineData("MaxNumberOfLines", 1, true)]
    public void SizeChangingVariable_LaysOutAsOnATextRuntime(string variable, object value, bool setByState)
    {
        (GraphicalUiElement text, ContainerRuntime parent) = Build(new TextRuntime());
        (GraphicalUiElement plain, ContainerRuntime plainParent) =
            Build(new GraphicalUiElement((IRenderable)new TextRuntime().RenderableComponent!));
        (float Width, float Height) sizeBefore = SizeOf(plain);

        Set(text, parent, variable, value, setByState);
        Set(plain, plainParent, variable, value, setByState);

        SizeOf(plain).ShouldNotBe(sizeBefore);
        SizeOf(plain).ShouldBe(SizeOf(text));
        SizeOf(plainParent).ShouldBe(SizeOf(parent));
    }

    // The ellipsis widens the one line of the two that is kept.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TextOverflowHorizontalMode_OnATruncatedText_LaysOutAsOnATextRuntime(bool setByState)
    {
        (GraphicalUiElement text, ContainerRuntime parent) = Build(new TextRuntime());
        (GraphicalUiElement plain, ContainerRuntime plainParent) =
            Build(new GraphicalUiElement((IRenderable)new TextRuntime().RenderableComponent!));
        text.SetProperty("MaxNumberOfLines", 1);
        plain.SetProperty("MaxNumberOfLines", 1);
        (float Width, float Height) sizeBefore = SizeOf(plain);

        Set(text, parent, "TextOverflowHorizontalMode", TextOverflowHorizontalMode.EllipsisLetter, setByState);
        Set(plain, plainParent, "TextOverflowHorizontalMode", TextOverflowHorizontalMode.EllipsisLetter, setByState);

        SizeOf(plain).ShouldNotBe(sizeBefore);
        SizeOf(plain).ShouldBe(SizeOf(text));
        SizeOf(plainParent).ShouldBe(SizeOf(parent));
    }

    private static (float Width, float Height) SizeOf(GraphicalUiElement element) =>
        (element.AbsoluteWidth, element.AbsoluteHeight);

    private static (GraphicalUiElement text, ContainerRuntime parent) Build(GraphicalUiElement text)
    {
        ContainerRuntime parent = new();
        parent.WidthUnits = DimensionUnitType.RelativeToChildren;
        parent.Width = 0;
        parent.HeightUnits = DimensionUnitType.RelativeToChildren;
        parent.Height = 0;
        text.Name = "Label";
        text.WidthUnits = DimensionUnitType.RelativeToChildren;
        text.Width = 0;
        text.HeightUnits = DimensionUnitType.RelativeToChildren;
        text.Height = 0;
        text.SetProperty("Text", "First line\nSecond line");
        parent.AddChild(text);
        parent.UpdateLayout();
        return (text, parent);
    }

    private static void Set(GraphicalUiElement text, ContainerRuntime parent, string variable, object value, bool setByState)
    {
        if (setByState)
        {
            StateSave state = new();
            state.Variables.Add(new VariableSave { Name = "Label." + variable, Value = value, SetsValue = true });
            parent.ApplyState(state);
        }
        else
        {
            text.SetProperty(variable, value);
        }
    }
}
