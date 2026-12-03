using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Localization;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Forms;

/// <summary>
/// Every Forms text or header getter returns the displayed (translated) text, whether the TextInstance is a
/// Text or a custom component, and clearing a binding restores the text that was set rather than translating
/// the translation again (#8754).
/// </summary>
public class LocalizedTextGetterTests : BaseTestClass
{
    public LocalizedTextGetterTests()
    {
        LocalizationService localizationService = new();
        Dictionary<string, string[]> entries = new()
        {
            { "Greeting", new[] { "Greeting", "Hola" } },
        };
        localizationService.AddDatabase(entries, new List<string> { "Key", "Spanish" });
        localizationService.CurrentLanguage = 1;
        CustomSetPropertyOnRenderable.LocalizationService = localizationService;
    }

    private class ViewModel
    {
        public string Name { get; set; } = "";
    }

    public static IEnumerable<object[]> Controls() => new[]
    {
        new object[] { nameof(Button) },
        new object[] { nameof(Label) },
        new object[] { nameof(CheckBox) },
        new object[] { nameof(RadioButton) },
        new object[] { nameof(Expander) },
        new object[] { nameof(MenuItem) },
        new object[] { nameof(TabItem) },
    };

    public static IEnumerable<object[]> ControlsWithTextBox() => new[]
    {
        new object[] { nameof(Button) },
        new object[] { nameof(Label) },
        new object[] { nameof(CheckBox) },
        new object[] { nameof(RadioButton) },
        new object[] { nameof(Expander) },
        new object[] { nameof(MenuItem) },
        new object[] { nameof(TabItem) },
        new object[] { "TextBox.Text" },
        new object[] { "TextBox.Placeholder" },
    };

    // The localized text property of each control: Text, or Header for the header controls.
    private static (FrameworkElement control, string propertyName, Func<string?> get, Action<string?> set) Create(
        string controlName, InteractiveGue? visual)
    {
        switch (controlName)
        {
            case nameof(Button):
                Button button = visual == null ? new Button() : new Button(visual);
                return (button, nameof(Button.Text), () => button.Text, v => button.Text = v);
            case nameof(Label):
                Label label = visual == null ? new Label() : new Label(visual);
                return (label, nameof(Label.Text), () => label.Text, v => label.Text = v);
            case nameof(CheckBox):
                CheckBox checkBox = visual == null ? new CheckBox() : new CheckBox(visual);
                return (checkBox, nameof(CheckBox.Text), () => checkBox.Text, v => checkBox.Text = v);
            case nameof(RadioButton):
                RadioButton radioButton = visual == null ? new RadioButton() : new RadioButton(visual);
                return (radioButton, nameof(RadioButton.Text), () => radioButton.Text, v => radioButton.Text = v);
            case nameof(Expander):
                Expander expander = visual == null ? new Expander() : new Expander(visual);
                return (expander, nameof(Expander.Header), () => expander.Header, v => expander.Header = v);
            case nameof(MenuItem):
                MenuItem menuItem = visual == null ? new MenuItem() : new MenuItem(visual);
                return (menuItem, nameof(MenuItem.Header), () => menuItem.Header, v => menuItem.Header = v);
            case nameof(TabItem):
                TabItem tabItem = visual == null ? new TabItem() : new TabItem(visual);
                return (tabItem, nameof(TabItem.Header), () => tabItem.Header, v => tabItem.Header = v);
            case "TextBox.Text":
                TextBox textBox = new TextBox();
                return (textBox, nameof(TextBox.Text), () => textBox.Text, v => textBox.Text = v);
            case "TextBox.Placeholder":
                TextBox placeholderBox = new TextBox();
                return (placeholderBox, nameof(TextBox.Placeholder), () => placeholderBox.Placeholder, v => placeholderBox.Placeholder = v);
            default:
                throw new ArgumentException(controlName);
        }
    }

    private static InteractiveGue CreateCustomTextVisual(CustomTextComponent customText)
    {
        ContainerRuntime visual = new ContainerRuntime();
        visual.Children.Add(customText);
        return visual;
    }

    [Theory]
    [MemberData(nameof(Controls))]
    public void Getter_ShouldReturnTranslation_WhenTextInstanceIsCustomComponent(string controlName)
    {
        CustomTextComponent customText = new CustomTextComponent();
        var (_, _, get, set) = Create(controlName, CreateCustomTextVisual(customText));

        set("Greeting");

        customText.Text.ShouldBe("Hola");
        get().ShouldBe("Hola");
    }

    [Theory]
    [MemberData(nameof(ControlsWithTextBox))]
    public void ClearBinding_ShouldRestoreTranslationOfSetKey_WithDefaultVisual(string controlName)
    {
        var (control, propertyName, get, set) = Create(controlName, visual: null);
        set("Greeting");
        control.BindingContext = new ViewModel { Name = "Bound" };
        control.SetBinding(propertyName, nameof(ViewModel.Name));

        control.ClearBinding(propertyName);

        get().ShouldBe("Hola");
    }

    [Theory]
    [MemberData(nameof(Controls))]
    public void ClearBinding_ShouldRestoreTranslationOfSetKey_WhenTextInstanceIsCustomComponent(string controlName)
    {
        CustomTextComponent customText = new CustomTextComponent();
        var (control, propertyName, get, set) = Create(controlName, CreateCustomTextVisual(customText));
        set("Greeting");
        control.BindingContext = new ViewModel { Name = "Bound" };
        control.SetBinding(propertyName, nameof(ViewModel.Name));

        control.ClearBinding(propertyName);

        customText.Text.ShouldBe("Hola");
        get().ShouldBe("Hola");
    }

    [Fact]
    public void ClearBinding_ShouldRestoreUntranslatedText_WhenTextWasSetNoTranslate()
    {
        Label label = new Label();
        label.SetTextNoTranslate("Greeting");
        label.BindingContext = new ViewModel { Name = "Bound" };
        label.SetBinding(nameof(Label.Text), nameof(ViewModel.Name));

        label.ClearBinding(nameof(Label.Text));

        label.Text.ShouldBe("Greeting");
    }

    [Fact]
    public void ClearBinding_ShouldRestoreAuthoredKey_SoTextFollowsLanguageChange()
    {
        Button button = new Button();
        button.Visual.AddToRoot();
        TextRuntime textInstance = (TextRuntime)button.Visual.GetGraphicalUiElementByName("TextInstance")!;
        // Text the Visual authored, not set through the Forms property.
        textInstance.Text = "Greeting";
        button.BindingContext = new ViewModel { Name = "Bound" };
        button.SetBinding(nameof(Button.Text), nameof(ViewModel.Name));

        button.ClearBinding(nameof(Button.Text));
        button.Text.ShouldBe("Hola");

        CustomSetPropertyOnRenderable.LocalizationService!.CurrentLanguage = 0;
        Gum.GumService.Default.RefreshLocalization();

        button.Text.ShouldBe("Greeting");
    }

    [Fact]
    public void TextRuntimeClearBinding_ShouldRestoreTranslationOfSetKey()
    {
        TextRuntime text = new TextRuntime();
        text.Text = "Greeting";
        text.BindingContext = new ViewModel { Name = "Bound" };
        text.SetBinding(nameof(TextRuntime.Text), nameof(ViewModel.Name));

        text.ClearBinding(nameof(TextRuntime.Text));

        text.Text.ShouldBe("Hola");
    }

    [Fact]
    public void TextRuntimeBindingContextNull_ShouldRestoreTranslationOfSetKey()
    {
        TextRuntime text = new TextRuntime();
        text.Text = "Greeting";
        text.BindingContext = new ViewModel { Name = "Bound" };
        text.SetBinding(nameof(TextRuntime.Text), nameof(ViewModel.Name));

        text.BindingContext = null;

        text.Text.ShouldBe("Hola");
    }
}
