using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Gum.Avalonia.Panels;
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
using Gum.Services.Dialogs;
using Gum.Undo;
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
    public void TypingANumber_WithAutoSaveOff_WritesTheTokenFile_AndTheRebakedElementWaitsForSaveAll()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTabAutoSaveOff");
        string tokenPath = Path.Combine(fixture.ProjectFolder, "Brand.tokens.json");
        File.WriteAllText(tokenPath, """
            {
              "numbers": { "$type": "number", "gap": { "$value": 8 } }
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
        IProjectManager projectManager = TestAppBuilder.Services.GetRequiredService<IProjectManager>();
        IUnsavedChangesTracker tracker = TestAppBuilder.Services.GetRequiredService<IUnsavedChangesTracker>();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        TokensTabView view = tabs.RightBottom.Single(tab => tab.Title == "Tokens").Content.ShouldBeOfType<TokensTabView>();
        HeadlessWindowDriver.DetachFromHost(view);
        using HeadlessWindowDriver input = new HeadlessWindowDriver(view, width: 700, height: 240, framesFolderName: "GumTokensTabAutoSaveOff");
        object? SavedCardWidth() => GumProjectSave.Load(fixture.ProjectFilePath, out _)!.Components
            .Single(item => item.Name == "Card").DefaultState!.GetValue("Width");
        object? widthBefore = SavedCardWidth();
        bool autoSave = projectManager.AutoSave;
        try
        {
            projectManager.AutoSave = false;

            input.TypeAndEnter(ValueBox(view, "8"), "32");

            File.ReadAllText(tokenPath).ShouldContain("\"$value\": 32", customMessage: "the token file is its own file and is written at once");
            tracker.HasAnyUnsavedChanges(fixture.Project).ShouldBeTrue("the rebaked Card waits for Save All");
            SavedCardWidth().ShouldBe(widthBefore);

            TestAppBuilder.Services.GetRequiredService<Gum.Commands.IFileCommands>().SaveAll();

            tracker.HasAnyUnsavedChanges(fixture.Project).ShouldBeFalse();
            SavedCardWidth().ShouldBe(32f);
        }
        finally
        {
            projectManager.AutoSave = autoSave;
        }
    }

    [AvaloniaFact]
    public void ColorRow_PickerDrag_PreviewsEachStepWithThePickerOpen_AndTheWholePickIsOneUndoStep()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTabColor9018");
        string tokenPath = Path.Combine(fixture.ProjectFolder, "Brand.tokens.json");
        const string tokens = """
            {
              "colors": { "$type": "color", "primary": { "$value": "#ffffff" }, "accent": { "$value": "{colors.primary}" } }
            }
            """;
        File.WriteAllText(tokenPath, tokens);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        ComponentSave card = fixture.AddComponent("Card", "ColoredRectangle");
        card.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string",
            Value = new List<string> { "Red = {Brand:colors.primary}.Red" },
        });
        fixture.SaveAndReload();
        int CardRed() => (int)fixture.Project.Components.Single(item => item.Name == "Card").DefaultState!.GetValue("Red")!;
        CardRed().ShouldBe(255);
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
        Flyout flyout = (Flyout)swatch.Flyout!;
        string Hex() => $"#{picker.Color.R:X2}{picker.Color.G:X2}{picker.Color.B:X2}".ToLowerInvariant();

        // Each drag step re-bakes the rows that read the token in memory, with the picker still open; the file waits for the close.
        input.PressLeftAt(PointIn(input, square, 0.25, 0.25));
        input.MoveWithLeftHeld(PointIn(input, square, 0.3, 0.5));
        flyout.IsOpen.ShouldBeTrue("a drag step must not close the picker");
        File.ReadAllText(tokenPath).ShouldBe(tokens, "a drag step is previewed in memory, not written");
        CardRed().ShouldBe((int)picker.Color.R);
        CardRed().ShouldNotBe(255);
        int firstStepRed = CardRed();

        input.MoveWithLeftHeld(PointIn(input, square, 0.99, 0.01));
        input.Window.MouseUp(PointIn(input, square, 0.99, 0.01), MouseButton.Left, RawInputModifiers.None);
        input.Layout();
        flyout.IsOpen.ShouldBeTrue("releasing the drag leaves the picker open");
        File.ReadAllText(tokenPath).ShouldBe(tokens);
        CardRed().ShouldBe((int)picker.Color.R);
        CardRed().ShouldNotBe(firstStepRed);
        viewModel.Rows.Single(item => item.Path == "colors.accent").SwatchColor!.ToLowerInvariant().ShouldBe(Hex(),
            "the other rows refresh in place while the picker stays open");
        viewModel.HistoryItems.ShouldBeEmpty("drag steps are previews, not history steps");

        // A second drag in the same pick.
        input.Drag(PointIn(input, square, 0.6, 0.6), PointIn(input, square, 0.7, 0.4), steps: 3);
        flyout.IsOpen.ShouldBeTrue();

        flyout.Hide();
        input.Layout();

        viewModel.HistoryItems.Count.ShouldBe(1, "closing the picker commits the whole pick as one step");
        File.ReadAllText(tokenPath).ShouldContain(Hex());
        viewModel.Rows.Single(item => item.Path == "colors.primary").Value!.ToLowerInvariant().ShouldBe(Hex());

        viewModel.PerformUndo();
        File.ReadAllText(tokenPath).ShouldBe(tokens, "one undo restores the whole pick");
        CardRed().ShouldBe(255);
    }

    [AvaloniaFact]
    public void ColorRow_PickerPreview_EndsWhenThePickerGoesAwayWithoutClosing_AndWhenTheProjectReloads()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTabColorPreviewEnd9079");
        string tokenPath = Path.Combine(fixture.ProjectFolder, "Brand.tokens.json");
        File.WriteAllText(tokenPath, """
            {
              "colors": { "$type": "color", "primary": { "$value": "#ffffff" } }
            }
            """);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        ComponentSave card = fixture.AddComponent("Card", "ColoredRectangle");
        card.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string",
            Value = new List<string> { "Red = {Brand:colors.primary}.Red" },
        });
        fixture.SaveAndReload();
        int CardRed() => (int)fixture.Project.Components.Single(item => item.Name == "Card").DefaultState!.GetValue("Red")!;
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        TokensTabView view = tabs.RightBottom.Single(tab => tab.Title == "Tokens").Content.ShouldBeOfType<TokensTabView>();
        HeadlessWindowDriver.DetachFromHost(view);

        void DragOneStep(HeadlessWindowDriver input)
        {
            Button swatch = view.GetVisualDescendants().OfType<Button>().Single(button => button.Flyout != null);
            input.Click(swatch);
            input.RenderFrame();
            CompactColorPicker picker = ((Flyout)swatch.Flyout!).Content.ShouldBeOfType<CompactColorPicker>();
            Control square = picker.Spectrum.GetVisualDescendants().OfType<Control>().Single(control => control.Name == "PART_InputTarget");
            input.PressLeftAt(PointIn(input, square, 0.25, 0.25));
            input.MoveWithLeftHeld(PointIn(input, square, 0.3, 0.5));
            Gum.ProjectServices.DesignTokenResolution.GetPreview(tokenPath).ShouldNotBeNull();
            CardRed().ShouldNotBe(255);
        }

        // The picker's window goes away mid-drag: the pick is committed, as the Variables tab does when its row goes away.
        HeadlessWindowDriver first = new HeadlessWindowDriver(view, width: 700, height: 500, framesFolderName: "GumTokensTabColorPreviewEnd9079");
        DragOneStep(first);
        first.Dispose();

        Gum.ProjectServices.DesignTokenResolution.GetPreview(tokenPath).ShouldBeNull();
        File.ReadAllText(tokenPath).ShouldNotContain("#ffffff");
        int committedRed = CardRed();
        committedRed.ShouldNotBe(255);

        // The project reloads mid-drag: the preview ends and the rows read the file.
        HeadlessWindowDriver second = new HeadlessWindowDriver(view, width: 700, height: 500, framesFolderName: "GumTokensTabColorPreviewEnd9079b");
        DragOneStep(second);
        fixture.SaveAndReload();

        Gum.ProjectServices.DesignTokenResolution.GetPreview(tokenPath).ShouldBeNull();
        CardRed().ShouldBe(committedRed);

        // The project closes mid-drag, with no other project loaded: the preview ends with it.
        second.Dispose();
        using HeadlessWindowDriver third = new HeadlessWindowDriver(view, width: 700, height: 500, framesFolderName: "GumTokensTabColorPreviewEnd9079c");
        DragOneStep(third);
        fixture.Dialogs.AnswerNext<Gum.Dialogs.NewProjectDialogViewModel>(_ => false);
        TestAppBuilder.Services.GetRequiredService<Gum.Commands.IFileCommands>().CloseProjectAsync().GetAwaiter().GetResult();

        Gum.ProjectServices.DesignTokenResolution.GetPreview(tokenPath).ShouldBeNull();
    }

    private static Point PointIn(HeadlessWindowDriver input, Control control, double fractionX, double fractionY)
    {
        input.Layout();
        return control.TranslatePoint(new Point(control.Bounds.Width * fractionX, control.Bounds.Height * fractionY), input.Window)
            ?? throw new InvalidOperationException($"{control.GetType().Name} is not in the window.");
    }

    [AvaloniaFact]
    public void FocusInTheTab_PointsEditUndoAndTheHistoryTabAtTheTokenFile_UntilFocusMovesElsewhere()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTabUndoContext9018");
        string tokenPath = Path.Combine(fixture.ProjectFolder, "Brand.tokens.json");
        const string tokens = """
            {
              "numbers": { "$type": "number", "gap": { "$value": 8 } }
            }
            """;
        File.WriteAllText(tokenPath, tokens);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        fixture.SaveAndReload();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        TokensTabView view = tabs.RightBottom.Single(tab => tab.Title == "Tokens").Content.ShouldBeOfType<TokensTabView>();
        Control history = (Control)tabs.RightBottom.Single(tab => tab.Title == "History").Content;
        HeadlessWindowDriver.DetachFromHost(view);
        HeadlessWindowDriver.DetachFromHost(history);
        TextBox outside = new TextBox();
        StackPanel content = new StackPanel();
        content.Children.Add(outside);
        content.Children.Add(view);
        content.Children.Add(history);
        // The tab views are the run's singletons; the panel lets go of them at the end so later tests can host them.
        using IDisposable release = new ReleaseChildren(content);
        using HeadlessWindowDriver input = new HeadlessWindowDriver(content, width: 700, height: 500, framesFolderName: "GumTokensTabUndoContext9018");
        IUndoContext undoContext = TestAppBuilder.Services.GetRequiredService<IUndoContext>();
        UndoScope.Track(input.Window, undoContext);
        TokensTabViewModel viewModel = (TokensTabViewModel)view.DataContext!;

        input.TypeAndEnter(ValueBox(view, "8"), "32");
        input.Click(ValueBox(view, "32"));

        undoContext.ActiveTarget.ShouldBeSameAs(viewModel);
        undoContext.CanUndo().ShouldBeTrue();

        // Clicking into the History tab keeps the token file's history in use, as a menu does.
        input.Click(((HistoryTabView)history).History);
        undoContext.ActiveTarget.ShouldBeSameAs(viewModel);
        Gum.Plugins.Undos.UndosViewModel historyViewModel = (Gum.Plugins.Undos.UndosViewModel)history.DataContext!;
        historyViewModel.HistoryItems.Select(item => item.Display).ShouldBe(new[] { "Set numbers.gap to 32" });
        input.Layout();
        history.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "HistorySource").Text.ShouldBe("History of Brand · Brand.tokens.json");

        undoContext.PerformUndo();
        File.ReadAllText(tokenPath).ShouldBe(tokens);

        input.Click(outside);
        undoContext.ActiveTarget.ShouldBeNull();
    }

    [AvaloniaFact]
    public void ClickingTheCanvasAfterTheTab_ReturnsEditUndoToTheElementHistory()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTabCanvasClick9018");
        string tokenPath = Path.Combine(fixture.ProjectFolder, "Brand.tokens.json");
        File.WriteAllText(tokenPath, """
            {
              "numbers": { "$type": "number", "gap": { "$value": 8 } }
            }
            """);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        fixture.SaveAndReload();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        TokensTabView view = tabs.RightBottom.Single(tab => tab.Title == "Tokens").Content.ShouldBeOfType<TokensTabView>();
        HeadlessWindowDriver.DetachFromHost(view);
        // The canvas takes no focus on a click; a plain filled border stands in for it.
        Border canvas = new Border { Height = 100, Background = Brushes.Gray, Focusable = false };
        StackPanel content = new StackPanel();
        content.Children.Add(canvas);
        content.Children.Add(view);
        using IDisposable release = new ReleaseChildren(content);
        using HeadlessWindowDriver input = new HeadlessWindowDriver(content, width: 700, height: 500, framesFolderName: "GumTokensTabCanvasClick9018");
        IUndoContext undoContext = TestAppBuilder.Services.GetRequiredService<IUndoContext>();
        UndoScope.Track(input.Window, undoContext);
        input.TypeAndEnter(ValueBox(view, "8"), "32");
        input.Click(ValueBox(view, "32"));
        undoContext.ActiveTarget.ShouldBeSameAs(view.DataContext);
        string written = File.ReadAllText(tokenPath);

        input.Click(canvas);
        undoContext.ActiveTarget.ShouldBeNull();
        undoContext.PerformUndo();

        File.ReadAllText(tokenPath).ShouldBe(written);
    }

    [AvaloniaFact]
    public void PlusToken_AddsANamedColor_UsedByShowsTheCount_AndRowDelete_AsksFirstForAUsedToken()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTabAddDelete9018");
        string tokenPath = Path.Combine(fixture.ProjectFolder, "Brand.tokens.json");
        File.WriteAllText(tokenPath, """
            {
              "numbers": { "$type": "number", "gap": { "$value": 8 } }
            }
            """);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        ComponentSave card = fixture.AddComponent("Card");
        card.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string", Value = new List<string> { "Width = {Brand:numbers.gap}" },
        });
        fixture.SaveAndReload();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        TokensTabView view = tabs.RightBottom.Single(tab => tab.Title == "Tokens").Content.ShouldBeOfType<TokensTabView>();
        using HeadlessWindowDriver input = new HeadlessWindowDriver(view, width: 760, height: 420, framesFolderName: "GumTokensTabAddDelete9018");

        view.GetVisualDescendants().OfType<TextBlock>().Where(text => text.Name == "UsedBy").Select(text => text.Text).ShouldBe(new[] { "1" });

        fixture.Dialogs.AnswerNextUserString("accent");
        input.Click(view.GetVisualDescendants().OfType<Button>().Single(button => button.Content as string == "+ Token"));
        input.ContextMenuHeaders().ShouldBe(new[] { "Color", "Number", "String", "Boolean" });
        input.PickContextMenuItem("Color");
        File.ReadAllText(tokenPath).ShouldContain("\"accent\"");
        input.Layout();
        ValueBox(view, "#FFFFFF").ShouldNotBeNull();

        fixture.Dialogs.AnswerNextMessage(MessageDialogResult.Negative);
        input.RightClick(view.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == "gap"));
        input.PickContextMenuItem("Delete");
        fixture.Dialogs.Messages.Last().ShouldContain("Components/Card · Width");
        File.ReadAllText(tokenPath).ShouldContain("gap");
    }

    private sealed class ReleaseChildren(Panel panel) : IDisposable
    {
        public void Dispose() => panel.Children.Clear();
    }

    [AvaloniaFact]
    public void SetAliasMenu_ListsSameTypeTokens_WritesTheAlias_AndALoopIsShownOnTheRow()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTabAlias9018");
        string tokenPath = Path.Combine(fixture.ProjectFolder, "Brand.tokens.json");
        File.WriteAllText(tokenPath, """
            {
              "colors": { "$type": "color", "primary": { "$value": "#2255ff" }, "accent": { "$value": "{colors.primary}" },
                "danger": { "$value": "#e03030" } },
              "numbers": { "$type": "number", "gap": { "$value": 8 } }
            }
            """);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        fixture.SaveAndReload();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        TokensTabView view = tabs.RightBottom.Single(tab => tab.Title == "Tokens").Content.ShouldBeOfType<TokensTabView>();
        using HeadlessWindowDriver input = new HeadlessWindowDriver(view, width: 760, height: 420, framesFolderName: "GumTokensTabAlias9018");

        view.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text).ShouldContain("→ colors.primary");

        input.RightClick(view.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == "danger"));
        PickAlias(input, "colors.primary");
        File.ReadAllText(tokenPath).ShouldContain("\"danger\": { \"$value\": \"{colors.primary}\" }");

        input.Layout();
        input.RightClick(view.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == "primary"));
        PickAlias(input, "colors.accent");
        input.Layout();
        view.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Name == "RowError").ShouldBeTrue();

        input.RightClick(view.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == "accent"));
        input.ContextMenuHeaders().ShouldContain("Use a value instead");
        input.PickContextMenuItem("Use a value instead");
        File.ReadAllText(tokenPath).ShouldContain("\"accent\": { \"$value\": \"#2255ff\" }");
    }

    [AvaloniaFact]
    public void RenamingAToken_ThenUndoingAnOlderCardEdit_KeepsTheNewName_AndAfterTheTokenUndoTheOldOne()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTabRenameUndo9018");
        string tokenPath = Path.Combine(fixture.ProjectFolder, "Brand.tokens.json");
        const string tokens = """
            {
              "numbers": { "$type": "number", "size": { "$value": 16 } }
            }
            """;
        File.WriteAllText(tokenPath, tokens);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        ComponentSave card = fixture.AddComponent("Card");
        card.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string", Value = new List<string> { "Width = {Brand:numbers.size}" },
        });
        fixture.SaveAndReload();
        TokensTabViewModel viewModel = TestAppBuilder.Services.GetRequiredService<TokensTabViewModel>();
        viewModel.Refresh();
        ComponentSave Card() => fixture.Project.Components.Single(item => item.Name == "Card");
        string Line() => (string)Card().DefaultState!.VariableLists.Single(list => list.Name == "VariableReferences").ValueAsIList![0]!;
        object? Value(string name) => Card().DefaultState!.Variables.FirstOrDefault(variable => variable.Name == name)?.Value;
        fixture.SelectedState.SelectedElement = Card();

        // An older Card edit, then the rename.
        fixture.UndoManager.RecordState();
        Card().DefaultState!.Variables.Add(new VariableSave { Name = "Height", Type = "float", SetsValue = true, Value = 50f });
        fixture.UndoManager.RecordUndo();
        viewModel.TryRename(viewModel.Rows.Single(row => row.Path == "numbers.size"), "base").ShouldBeTrue();

        fixture.UndoManager.PerformUndo();

        Value("Height").ShouldBeNull();
        Line().ShouldBe("Width = {Brand:numbers.base}");
        Value("Width").ShouldBe(16f);
        viewModel.Refresh();
        viewModel.Rows.Single(row => row.Path == "numbers.base").UsedBy.ShouldBe(1);

        fixture.UndoManager.PerformRedo();
        viewModel.PerformUndo();

        File.ReadAllText(tokenPath).ShouldBe(tokens);
        Line().ShouldBe("Width = {Brand:numbers.size}");
        fixture.UndoManager.PerformUndo();
        Value("Height").ShouldBeNull();
        Line().ShouldBe("Width = {Brand:numbers.size}");
        Value("Width").ShouldBe(16f);
    }

    [AvaloniaFact]
    public void AliasingATokenAnElementUses_TheElementGetsTheNewTargetsValue_AndUsedByStaysOnTheTokenItReads()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTabAliasUsed9018");
        string tokenPath = Path.Combine(fixture.ProjectFolder, "Brand.tokens.json");
        File.WriteAllText(tokenPath, """
            {
              "numbers": { "$type": "number", "size": { "$value": 16 }, "wide": { "$value": 40 } }
            }
            """);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        ComponentSave card = fixture.AddComponent("Card");
        card.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string", Value = new List<string> { "Width = {Brand:numbers.size}" },
        });
        fixture.SaveAndReload();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        TokensTabView view = tabs.RightBottom.Single(tab => tab.Title == "Tokens").Content.ShouldBeOfType<TokensTabView>();
        using HeadlessWindowDriver input = new HeadlessWindowDriver(view, width: 760, height: 420, framesFolderName: "GumTokensTabAliasUsed9018");
        TokensTabViewModel viewModel = view.DataContext.ShouldBeOfType<TokensTabViewModel>();
        float CardWidth() => (float)fixture.Project.Components.Single(item => item.Name == "Card").DefaultState!.GetValue("Width")!;
        int UsedBy(string path) => viewModel.Rows.Single(row => row.Path == path).UsedBy;
        CardWidth().ShouldBe(16f);

        input.RightClick(view.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == "size"));
        PickAlias(input, "numbers.wide");

        File.ReadAllText(tokenPath).ShouldContain("\"size\": { \"$value\": \"{numbers.wide}\" }");
        CardWidth().ShouldBe(40f);
        UsedBy("numbers.size").ShouldBe(1);
        UsedBy("numbers.wide").ShouldBe(0);
    }

    [AvaloniaFact]
    public void TypographyRow_ExpandsIntoItsValues_AndARefusedValueStaysInItsBox()
    {
        using ToolProjectFixture fixture = new ToolProjectFixture("GumTokensTabTypography9018");
        string tokenPath = Path.Combine(fixture.ProjectFolder, "Brand.tokens.json");
        File.WriteAllText(tokenPath, """
            {
              "typography": { "$type": "typography", "body": { "$value": {
                "fontFamily": "Arial", "fontSize": { "value": 18, "unit": "px" }, "fontWeight": 400,
                "letterSpacing": { "value": 0, "unit": "px" }, "lineHeight": 1.2 } } }
            }
            """);
        fixture.Project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        fixture.SaveAndReload();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        TokensTabView view = tabs.RightBottom.Single(tab => tab.Title == "Tokens").Content.ShouldBeOfType<TokensTabView>();
        using HeadlessWindowDriver input = new HeadlessWindowDriver(view, width: 760, height: 420, framesFolderName: "GumTokensTabTypography9018");

        input.Click(view.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "TypographyExpander"));
        input.Layout();
        input.TypeAndEnter(ValueBox(view, "18"), "20");
        File.ReadAllText(tokenPath).ShouldContain("\"fontSize\": { \"value\": 20, \"unit\": \"px\" }");

        input.Layout();
        input.TypeAndEnter(ValueBox(view, "1.2"), "tall");
        input.Layout();
        ValueBox(view, "tall").ShouldNotBeNull();
        view.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "RowError").Text.ShouldBe("Enter a number.");
    }

    private static void PickAlias(HeadlessWindowDriver input, string path)
    {
        MenuItem setAlias = input.OpenContextMenu!.Items.OfType<MenuItem>().Single(item => item.Header as string == "Set alias");
        MenuItem target = setAlias.Items.OfType<MenuItem>().Single(item => item.Header as string == path);
        target.RaiseEvent(new global::Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        input.OpenContextMenu?.Close();
        input.Layout();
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
