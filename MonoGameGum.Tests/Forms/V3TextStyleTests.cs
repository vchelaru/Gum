using Gum.Forms.Controls;
using Gum.GueDeriving;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Code-only V3 text is 18 everywhere, regular for text and bold for buttons, matching the Standard Forms
/// template (#8471). Linked into RaylibGum.Tests and SkiaGum.Tests so every runtime draws the same size and weight.
/// </summary>
public class V3TextStyleTests : BaseTestClass
{
    [Fact]
    public void Button_Text_ShouldBeBold18()
    {
        Button button = new();

        AssertText(button.Visual, isBold: true);
    }

    [Fact]
    public void ToggleButton_Text_ShouldBeBold18()
    {
        ToggleButton toggleButton = new();

        AssertText(toggleButton.Visual, isBold: true);
    }

    [Fact]
    public void Label_Text_ShouldBeRegular18()
    {
        Label label = new();

        AssertText(label.Visual, isBold: false);
    }

    private static void AssertText(Gum.Wireframe.GraphicalUiElement visual, bool isBold)
    {
        TextRuntime text = (visual as TextRuntime
            ?? visual.GetGraphicalUiElementByName("TextInstance") as TextRuntime).ShouldNotBeNull();
        text.FontSize.ShouldBe(18);
        text.IsBold.ShouldBe(isBold);
        text.IsItalic.ShouldBeFalse();
    }
}
