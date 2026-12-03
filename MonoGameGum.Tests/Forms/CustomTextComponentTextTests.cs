using Gum.Forms.Controls;
using Gum.GueDeriving;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Forms controls whose TextInstance is a custom component (no IText renderable) return the text
/// that was set (#8754). TabItem is covered in TabControlTests; translation is covered in LocalizedTextGetterTests.
/// </summary>
public class CustomTextComponentTextTests : BaseTestClass
{
    private static ContainerRuntime CreateVisual(CustomTextComponent customText)
    {
        ContainerRuntime visual = new ContainerRuntime();
        visual.Children.Add(customText);
        return visual;
    }

    [Fact]
    public void ButtonText_ShouldReturnSetValue_WhenTextInstanceIsCustomComponent()
    {
        CustomTextComponent customText = new CustomTextComponent();
        Button button = new Button(CreateVisual(customText));

        button.Text = "Play";
        customText.Text.ShouldBe("Play");
        button.Text.ShouldBe("Play");

        button.SetTextNoTranslate("Quit");
        button.Text.ShouldBe("Quit");
    }

    [Fact]
    public void CheckBoxText_ShouldReturnSetValue_WhenTextInstanceIsCustomComponent()
    {
        CustomTextComponent customText = new CustomTextComponent();
        CheckBox checkBox = new CheckBox(CreateVisual(customText));

        checkBox.Text = "Mute";
        customText.Text.ShouldBe("Mute");
        checkBox.Text.ShouldBe("Mute");

        checkBox.SetTextNoTranslate("Loud");
        checkBox.Text.ShouldBe("Loud");
    }

    [Fact]
    public void ExpanderHeader_ShouldReturnSetValue_WhenTextInstanceIsCustomComponent()
    {
        CustomTextComponent customText = new CustomTextComponent();
        Expander expander = new Expander(CreateVisual(customText));

        expander.Header = "Advanced";
        customText.Text.ShouldBe("Advanced");
        expander.Header.ShouldBe("Advanced");
    }

    [Fact]
    public void LabelText_ShouldReturnSetValue_WhenTextInstanceIsCustomComponent()
    {
        CustomTextComponent customText = new CustomTextComponent();
        Label label = new Label(CreateVisual(customText));

        label.Text = "Score";
        customText.Text.ShouldBe("Score");
        label.Text.ShouldBe("Score");

        label.SetTextNoTranslate("Lives");
        label.Text.ShouldBe("Lives");
    }

    [Fact]
    public void MenuItemHeader_ShouldReturnSetValue_WhenTextInstanceIsCustomComponent()
    {
        CustomTextComponent customText = new CustomTextComponent();
        MenuItem menuItem = new MenuItem(CreateVisual(customText));

        menuItem.Header = "File";
        customText.Text.ShouldBe("File");
        menuItem.Header.ShouldBe("File");

        menuItem.SetHeaderNoTranslate("Edit");
        menuItem.Header.ShouldBe("Edit");
    }
}
