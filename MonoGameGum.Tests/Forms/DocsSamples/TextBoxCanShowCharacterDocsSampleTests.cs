// Sample code is copied from the docs as written, and the docs samples do not use nullable annotations.
#nullable disable warnings
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Graphics.Fonts;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms.DocsSamples;

/// <summary>
/// Runs the "Refusing Characters the Font Can't Show" sample on docs/code/controls/textbox.md.
/// </summary>
public class TextBoxCanShowCharacterDocsSampleTests : BaseTestClass
{
    [Fact]
    public void Sample_RefusesCharactersTheFontLacks()
    {
        IInMemoryFontCreator savedCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = null;
            StackPanel panel = new();

            // Initialize
            var textBox = new TextBox();
            var textInstance = (TextRuntime)textBox.Visual.GetGraphicalUiElementByName("TextInstance");
            textBox.PreviewTextInput += (sender, args) =>
            {
                if (!textInstance.CanShowCharacters(args.Text))
                {
                    args.Handled = true;
                }
            };
            panel.AddChild(textBox);

            textBox.HandleCharEntered('A');
            textBox.HandleCharEntered('中');

            textBox.Text.ShouldBe("A", "because the default font has 'A' but no CJK characters");
        }
        finally
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = savedCreator;
        }
    }
}
