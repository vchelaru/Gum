using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Gum.Avalonia.Plugins.DesignTokens;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.Avalonia.Services;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.DesignTokens;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// The Tokens tab (#9018) in the head: the plugin adds it to the bottom-right area, fills it when a project loads, and the
/// chip menu's Show in Tokens tab brings it forward on the bound token.
/// </summary>
[Trait("Category", "EndToEnd")]
public class TokensTabScenarioTests
{
    [AvaloniaFact]
    public void ProjectLoad_FillsTheTokensTab_AndShowInTokensTab_SelectsTheTabAndTheBoundToken()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTab9018");
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        AvaloniaPluginTab tokensTab = tabs.RightBottom.Single(tab => tab.Title == "Tokens");
        TokensTabView view = tokensTab.Content.ShouldBeOfType<TokensTabView>();
        TokensTabViewModel viewModel = view.DataContext.ShouldBeOfType<TokensTabViewModel>();
        File.WriteAllText(Path.Combine(fixture.ProjectFolder, "Brand.tokens.json"), """
            {
              "colors": { "$type": "color", "primary": { "$value": "#2255ff" } },
              "numbers": { "$type": "number", "padding": { "$value": 24 }, "gap": { "$value": 8 } }
            }
            """);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        ComponentSave card = fixture.AddComponent("Card");
        card.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string",
            Value = new List<string> { "Width = {Brand:numbers.gap}" },
        });

        fixture.SaveAndReload();

        viewModel.IsTableVisible.ShouldBeTrue();
        viewModel.Rows.Where(row => row.IsToken).Select(row => row.Path).ShouldBe(new[] { "colors.primary", "numbers.padding", "numbers.gap" });

        tabs.Select(tabs.RightBottom.First(tab => tab != tokensTab));
        tokensTab.IsSelected.ShouldBeFalse();
        ComponentSave reloaded = fixture.Project.Components.Single(item => item.Name == "Card");
        IDesignTokenPicker picker = TestAppBuilder.Services.GetRequiredService<IDesignTokenPicker>();
        DesignTokenRow row = new DesignTokenRow("Width", new[] { "number", "dimension" }, reloaded, null, reloaded.DefaultState!);

        picker.BuildMenu(row).Single(item => item.Header == DesignTokenPicker.ShowInTokensTabHeader).Execute!();

        tokensTab.IsSelected.ShouldBeTrue();
        viewModel.SelectedRow!.Path.ShouldBe("numbers.gap");
    }

    [AvaloniaFact]
    public void TypingANumber_WritesTheFile_RebakesTheRow_AndCtrlZInTheTab_RevertsTypingThenUndoesIt()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTabEdit9018");
        string tokenPath = Path.Combine(fixture.ProjectFolder, "Brand.tokens.json");
        const string tokens = """
            {
              "numbers": { "$type": "number", "gap": { "$value": 8 } }
            }
            """;
        File.WriteAllText(tokenPath, tokens);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        ComponentSave card = fixture.AddComponent("Card");
        card.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string",
            Value = new List<string> { "Width = {Brand:numbers.gap}" },
        });
        fixture.SaveAndReload();

        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        TokensTabView view = tabs.RightBottom.Single(tab => tab.Title == "Tokens").Content.ShouldBeOfType<TokensTabView>();
        HeadlessWindowDriver.DetachFromHost(view);
        using HeadlessWindowDriver input = new HeadlessWindowDriver(view, width: 700, height: 240, framesFolderName: "GumTokensTabEdit9018");
        AppWideWindowInput.RouteHotkeys(input.Window, TestAppBuilder.Services.GetRequiredService<IHotkeyManager>(),
            TestAppBuilder.Services.GetRequiredService<AvaloniaModifierKeyState>());
        float CardWidth() => (float)fixture.Project.Components.Single(item => item.Name == "Card").DefaultState!.GetValue("Width")!;
        CardWidth().ShouldBe(8f);

        input.TypeAndEnter(ValueBox(view, "8"), "32");

        File.ReadAllText(tokenPath).ShouldContain("\"$value\": 32");
        CardWidth().ShouldBe(32f);

        // Uncommitted typing: Ctrl+Z is the text box's, reverting the typing and leaving the file alone.
        TextBox box = ValueBox(view, "32");
        input.TypeInto(box, "50");
        input.Press(Key.Z, PhysicalKey.Z, RawInputModifiers.Control);

        box.Text.ShouldBe("32");
        File.ReadAllText(tokenPath).ShouldContain("\"$value\": 32");

        // Nothing uncommitted and focus inside the tab, so Ctrl+Z steps the token file, not the element history.
        input.Press(Key.Z, PhysicalKey.Z, RawInputModifiers.Control);

        File.ReadAllText(tokenPath).ShouldBe(tokens);
        CardWidth().ShouldBe(8f);
        ValueBox(view, "8").ShouldNotBeNull();
    }

    [AvaloniaFact]
    public void ColorRow_PickerDrag_WritesOnceWhenThePickerCloses_AndOneCtrlZRestoresIt()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTabColor9018");
        string tokenPath = Path.Combine(fixture.ProjectFolder, "Brand.tokens.json");
        const string tokens = """
            {
              "colors": { "$type": "color", "primary": { "$value": "#ffffff" } }
            }
            """;
        File.WriteAllText(tokenPath, tokens);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        fixture.SaveAndReload();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        TokensTabView view = tabs.RightBottom.Single(tab => tab.Title == "Tokens").Content.ShouldBeOfType<TokensTabView>();
        TokensTabViewModel viewModel = (TokensTabViewModel)view.DataContext!;
        HeadlessWindowDriver.DetachFromHost(view);
        using HeadlessWindowDriver input = new HeadlessWindowDriver(view, width: 700, height: 500, framesFolderName: "GumTokensTabColor9018");
        AppWideWindowInput.RouteHotkeys(input.Window, TestAppBuilder.Services.GetRequiredService<IHotkeyManager>(),
            TestAppBuilder.Services.GetRequiredService<AvaloniaModifierKeyState>());

        Button swatch = view.GetVisualDescendants().OfType<Button>().Single(button => button.Flyout != null);
        input.Click(swatch);
        input.RenderFrame();
        CompactColorPicker picker = ((Flyout)swatch.Flyout!).Content.ShouldBeOfType<CompactColorPicker>();
        picker.IsEffectivelyVisible.ShouldBeTrue("clicking the swatch should open the picker");
        Control square = picker.Spectrum.GetVisualDescendants().OfType<Control>().Single(control => control.Name == "PART_InputTarget");
        input.Drag(PointIn(input, square, 0.25, 0.25), PointIn(input, square, 0.99, 0.01), steps: 6);

        File.ReadAllText(tokenPath).ShouldBe(tokens, "a drag previews; the file is written when the pick is done");

        swatch.Flyout!.Hide();
        input.Layout();

        File.ReadAllText(tokenPath).ShouldNotBe(tokens);
        DesignTokenTableRow row = viewModel.Rows.Single(item => item.Path == "colors.primary");
        row.Value.ShouldBe($"#{picker.Color.R:X2}{picker.Color.G:X2}{picker.Color.B:X2}");

        viewModel.PerformUndo();
        File.ReadAllText(tokenPath).ShouldBe(tokens, "one undo restores the whole pick");
    }

    private static Point PointIn(HeadlessWindowDriver input, Control control, double fractionX, double fractionY)
    {
        input.Layout();
        return control.TranslatePoint(new Point(control.Bounds.Width * fractionX, control.Bounds.Height * fractionY), input.Window)
            ?? throw new InvalidOperationException($"{control.GetType().Name} is not in the window.");
    }

    private static TextBox ValueBox(TokensTabView view, string text) =>
        view.GetVisualDescendants().OfType<TextBox>().First(box => box.Text == text);

    [AvaloniaFact]
    public void ProjectWithNoTokenFile_ShowsTheEmptyState()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTabEmpty9018");
        fixture.SaveAndReload();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        TokensTabViewModel viewModel = (TokensTabViewModel)((Control)tabs.RightBottom.Single(tab => tab.Title == "Tokens").Content).DataContext!;

        viewModel.IsEmptyStateVisible.ShouldBeTrue();
        viewModel.NewTokenFileCommand.CanExecute(null).ShouldBeTrue();
    }
}
