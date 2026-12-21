using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Setting a TextBox's text raises TextChanged exactly once, whether its text visual is a TextRuntime
/// (which raises PropertyChanged("Text")) or a plain GraphicalUiElement over a Text renderable, which is
/// how FlatRedBall builds every text visual and raises nothing.
/// </summary>
public class TextBoxTextChangedTests : BaseTestClass
{
    private static TextBox CreateTextBox(bool plainTextVisual)
    {
        ContainerRuntime visual = new();
        GraphicalUiElement textInstance = plainTextVisual
            ? new GraphicalUiElement(new Text())
            : new TextRuntime();
        textInstance.Name = "TextInstance";
        visual.Children.Add(textInstance);
        visual.Children.Add(new ContainerRuntime { Name = "CaretInstance" });
        return new TextBox(visual);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Text_Set_RaisesTextChangedOnce(bool plainTextVisual)
    {
        TextBox textBox = CreateTextBox(plainTextVisual);
        int raised = 0;
        textBox.TextChanged += (_, _) => raised++;

        textBox.Text = "a";

        raised.ShouldBe(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SetTextNoTranslate_RaisesTextChangedOnce(bool plainTextVisual)
    {
        TextBox textBox = CreateTextBox(plainTextVisual);
        int raised = 0;
        textBox.TextChanged += (_, _) => raised++;

        textBox.SetTextNoTranslate("a");

        raised.ShouldBe(1);
    }
}
