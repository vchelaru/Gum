using Gum.Forms;
using Gum.Forms.Controls;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Forms;

public class AriaSnapshotTests : BaseTestClass
{
    private static string Snapshot() => Gum.GumService.Default.GetAriaSnapshot();

    [Fact]
    public void GetAriaSnapshot_Button_IsButtonNamedByItsText()
    {
        new Button { Text = "Start" }.AddToRoot();

        Snapshot().ShouldBe("- button \"Start\"\n");
    }

    [Fact]
    public void GetAriaSnapshot_DisabledButton_IsMarkedDisabled()
    {
        new Button { Text = "Online", IsEnabled = false }.AddToRoot();

        Snapshot().ShouldBe("- button \"Online\" [disabled]\n");
    }

    [Fact]
    public void GetAriaSnapshot_ToggleButton_IsButtonPressedWhenChecked()
    {
        new ToggleButton { Text = "Bold", IsChecked = true }.AddToRoot();
        new ToggleButton { Text = "Italic", IsChecked = false }.AddToRoot();

        Snapshot().ShouldBe("- button \"Bold\" [pressed]\n- button \"Italic\"\n");
    }

    [Fact]
    public void GetAriaSnapshot_CheckBox_WritesCheckedUncheckedAndMixed()
    {
        new CheckBox { Text = "Music", IsChecked = true }.AddToRoot();
        new CheckBox { Text = "Sound", IsChecked = false }.AddToRoot();
        new CheckBox { Text = "All", IsThreeState = true, IsChecked = null }.AddToRoot();

        Snapshot().ShouldBe(
            "- checkbox \"Music\" [checked]\n" +
            "- checkbox \"Sound\"\n" +
            "- checkbox \"All\" [checked=mixed]\n");
    }

    [Fact]
    public void GetAriaSnapshot_RadioButton_IsRadioWithChecked()
    {
        new RadioButton { Text = "Easy", IsChecked = true }.AddToRoot();

        Snapshot().ShouldBe("- radio \"Easy\" [checked]\n");
    }

    [Fact]
    public void GetAriaSnapshot_TextBox_IsTextboxNamedByPlaceholderWithTextAsValue()
    {
        new TextBox { Placeholder = "Player name", Text = "Victor" }.AddToRoot();

        Snapshot().ShouldBe("- textbox \"Player name\": Victor\n");
    }

    [Fact]
    public void GetAriaSnapshot_PasswordBox_NeverWritesItsValue()
    {
        PasswordBox password = new PasswordBox { Placeholder = "Password" };
        password.AddToRoot();
        password.Password = "secret";

        Snapshot().ShouldBe("- textbox \"Password\"\n");
    }

    [Fact]
    public void GetAriaSnapshot_ComboBox_IsComboboxWithSelectedTextAsValue()
    {
        ComboBox comboBox = new ComboBox();
        comboBox.AddToRoot();
        comboBox.Items.Add("Easy");
        comboBox.Items.Add("Hard");
        comboBox.SelectedIndex = 1;

        Snapshot().ShouldBe("- combobox: Hard\n");
    }

    [Fact]
    public void GetAriaSnapshot_ListBox_IsListboxOfOptionsWithSelection()
    {
        ListBox listBox = new ListBox();
        listBox.AddToRoot();
        listBox.Items.Add("Slot 1");
        listBox.Items.Add("Slot 2");
        listBox.SelectedIndex = 1;

        Snapshot().ShouldBe(
            "- listbox:\n" +
            "  - option \"Slot 1\"\n" +
            "  - option \"Slot 2\" [selected]\n");
    }

    [Fact]
    public void GetAriaSnapshot_SliderAndProgressBar_WriteTheirValue()
    {
        new Slider { Minimum = 0, Maximum = 100, Value = 50, ToolTip = "Volume" }.AddToRoot();
        new ProgressBar { Minimum = 0, Maximum = 100, Value = 25, ToolTip = "Loading" }.AddToRoot();

        Snapshot().ShouldBe("- slider \"Volume\": \"50\"\n- progressbar \"Loading\": \"25\"\n");
    }

    [Fact]
    public void GetAriaSnapshot_Menu_IsMenubarOfMenuItemsNamedByHeader()
    {
        Menu menu = new Menu();
        menu.AddToRoot();
        menu.Items.Add(new MenuItem { Header = "File" });
        menu.Items.Add(new MenuItem { Header = "Edit" });

        Snapshot().ShouldBe(
            "- menubar:\n" +
            "  - menuitem \"File\"\n" +
            "  - menuitem \"Edit\"\n");
    }

    [Fact]
    public void GetAriaSnapshot_OpenSubmenu_WrapsItsMenuItemsInAMenu()
    {
        Menu menu = new Menu();
        menu.AddToRoot();
        MenuItem file = new MenuItem { Header = "File" };
        menu.Items.Add(file);
        file.Items.Add(new MenuItem { Header = "Open" });
        file.Items.Add(new MenuItem { Header = "Save" });
        file.IsSelected = true;

        Snapshot().ShouldBe(
            "- menubar:\n" +
            "  - menuitem \"File\"\n" +
            "- menu:\n" +
            "  - menuitem \"Open\"\n" +
            "  - menuitem \"Save\"\n");
    }

    [Fact]
    public void GetAriaSnapshot_ListBoxItemOutsideAListBox_IsWrappedInAListbox()
    {
        new ListBoxItem().AddToRoot();

        Snapshot().ShouldStartWith("- listbox:\n  - option");
    }

    [Fact]
    public void GetAriaSnapshot_TabControl_WritesTablistWithSelectionAndTheSelectedPanel()
    {
        TabControl tabs = new TabControl();
        tabs.AddToRoot();
        tabs.AddTab("Video", new Button { Text = "Play" });
        tabs.AddTab("Audio", new Button { Text = "Mute" });
        tabs.SelectedIndex = 0;

        Snapshot().ShouldBe(
            "- tablist:\n" +
            "  - tab \"Video\" [selected]\n" +
            "  - tab \"Audio\"\n" +
            "- tabpanel:\n" +
            "  - button \"Play\"\n");
    }

    [Fact]
    public void GetAriaSnapshot_Expander_IsGroupNamedByHeaderAndExpanded()
    {
        InteractiveGue visual = new(new InvisibleRenderable());
        visual.Children!.Add(new InteractiveGue(new InvisibleRenderable()) { Name = "HeaderContainer" });
        visual.Children.Add(new InteractiveGue(new InvisibleRenderable()) { Name = "ContentContainer" });
        Expander expander = new(visual) { Header = "Advanced", IsExpanded = true };
        expander.AddContent(new Button { Text = "Reset" });
        expander.AddToRoot();

        Snapshot().ShouldBe(
            "- group \"Advanced\" [expanded]:\n" +
            "  - button \"Reset\"\n");
    }

    [Fact]
    public void GetAriaSnapshot_Window_IsDialogContainingItsControls()
    {
        Window window = new Window();
        window.AddToRoot();
        window.AddChild(new Button { Text = "OK" });

        Snapshot().ShouldBe(
            "- dialog:\n" +
            "  - button \"OK\"\n");
    }

    [Fact]
    public void GetAriaSnapshot_ImageWithToolTip_IsImgNamedByToolTip()
    {
        new Image { ToolTip = "Logo" }.AddToRoot();

        Snapshot().ShouldBe("- img \"Logo\"\n");
    }

    [Fact]
    public void GetAriaSnapshot_LabelAndTextVisual_AreTextAndAdjacentTextJoins()
    {
        new Label { Text = "Player" }.AddToRoot();
        TextRuntime text = new TextRuntime { Text = "One" };
        text.AddToRoot();
        new Button { Text = "Go" }.AddToRoot();

        Snapshot().ShouldBe("- text: Player One\n- button \"Go\"\n");
    }

    [Fact]
    public void GetAriaSnapshot_PanelsAndContainers_AreSkippedAndTheirChildrenHoisted()
    {
        StackPanel panel = new StackPanel();
        panel.AddToRoot();
        ContainerRuntime container = new ContainerRuntime();
        panel.AddChild(container);
        Button button = new Button { Text = "Go" };
        container.Children.Add(button.Visual);

        Snapshot().ShouldBe("- button \"Go\"\n");
    }

    [Fact]
    public void GetAriaSnapshot_InvisibleControl_IsOmitted()
    {
        new Button { Text = "Hidden", IsVisible = false }.AddToRoot();

        Snapshot().ShouldBe("");
    }

    [Fact]
    public void GetAriaSnapshot_ScrollBar_IsOmitted()
    {
        new ScrollBar().AddToRoot();

        Snapshot().ShouldBe("");
    }

    [Fact]
    public void GetAriaSnapshot_PopupRoot_IsIncludedAfterRoot()
    {
        new Button { Text = "Main" }.AddToRoot();
        Gum.GumService.Default.PopupRoot.Children.Add(new Button { Text = "Popup" }.Visual);

        Snapshot().ShouldBe("- button \"Main\"\n- button \"Popup\"\n");
    }

    [Theory]
    [InlineData("Plain words", "Plain words")]
    [InlineData("Ends with a colon:", "\"Ends with a colon:\"")]
    [InlineData("Key: value", "\"Key: value\"")]
    [InlineData("- dash first", "\"- dash first\"")]
    [InlineData("42", "\"42\"")]
    [InlineData("true", "\"true\"")]
    [InlineData("say \"hi\"", "say \"hi\"")]
    public void GetAriaSnapshot_TextValues_AreQuotedWhenYamlWouldMisreadThem(string text, string expected)
    {
        new TextRuntime { Text = text }.AddToRoot();

        Snapshot().ShouldBe("- text: " + expected + "\n");
    }

    [Fact]
    public void GetAriaSnapshot_MultiLineTextBoxValue_EscapesTheLineBreak()
    {
        new TextBox { Placeholder = "Notes", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Text = "a\nb" }.AddToRoot();

        Snapshot().ShouldBe("- textbox \"Notes\": \"a\\nb\"\n");
    }

    [Fact]
    public void GetAriaSnapshot_NameWithQuote_IsEscaped()
    {
        new Button { Text = "Say \"hi\"" }.AddToRoot();

        Snapshot().ShouldBe("- button \"Say \\\"hi\\\"\"\n");
    }
}
