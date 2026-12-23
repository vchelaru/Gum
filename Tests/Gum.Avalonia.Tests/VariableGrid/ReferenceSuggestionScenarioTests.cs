using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using AvaloniaDataUi.Controls;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>#8023: the suggestion list under the caret of the VariableReferences editor.</summary>
public class ReferenceSuggestionScenarioTests
{
    private static ReferenceSuggestionPopup PopupFor(VariableGridHarness grid)
    {
        AvaloniaVariableGridHead head = (AvaloniaVariableGridHead)TestAppBuilder.Services.GetRequiredService<IVariableGridHead>();
        StringListTextBoxDisplay editor = grid.Editor<StringListTextBoxDisplay>("VariableReferences");
        return head.GetSuggestionPopup(editor) ?? throw new InvalidOperationException("The reference editor has no suggestion list.");
    }

    private static void Press(VariableGridHarness grid, Key key, PhysicalKey physicalKey, RawInputModifiers modifiers = RawInputModifiers.None) =>
        grid.Input.Press(key, physicalKey, modifiers);

    private static (VariableGridHarness grid, ComponentSave button, InstanceSave follower) Arrange()
    {
        VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Project.AddInstance(button, "Leader", "Container");
        InstanceSave follower = grid.Project.AddInstance(button, "Follower", "Container");
        grid.Select(follower);
        return (grid, button, follower);
    }

    [AvaloniaFact]
    public void TypingARightSidePrefix_ListsMatchingInstances_WithoutLeavingTheEditor()
    {
        (VariableGridHarness grid, _, _) = Arrange();
        using DiscardingScope owned = new DiscardingScope(grid);

        grid.TypeLines("VariableReferences", "X = Lea");

        ReferenceSuggestionPopup popup = PopupFor(grid);
        popup.IsOpen.ShouldBeTrue();
        popup.Items.Select(item => item.Text).ShouldContain("Leader");
        grid.Editor<StringListTextBoxDisplay>("VariableReferences").EditorTextBox.IsFocused.ShouldBeTrue();
    }

    [AvaloniaFact]
    public void TypingTheLeftSide_OffersNothing()
    {
        (VariableGridHarness grid, _, _) = Arrange();
        using DiscardingScope owned = new DiscardingScope(grid);

        grid.TypeLines("VariableReferences", "Wid");

        PopupFor(grid).IsOpen.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void AcceptingAnInstanceWithEnter_InsertsItWithADot_AndListsItsVariables_WithoutApplying()
    {
        (VariableGridHarness grid, ComponentSave button, _) = Arrange();
        using DiscardingScope owned = new DiscardingScope(grid);
        grid.TypeLines("VariableReferences", "X = Lea");

        Press(grid, Key.Enter, PhysicalKey.Enter);

        TextBox box = grid.Editor<StringListTextBoxDisplay>("VariableReferences").EditorTextBox;
        box.Text.ShouldBe("X = Leader.");
        ReferenceSuggestionPopup popup = PopupFor(grid);
        popup.IsOpen.ShouldBeTrue();
        popup.Items.Select(item => item.Text).ShouldContain("Leader.Width");
        // Focus never left the editor, so nothing was applied.
        grid.SelectedState.SelectedElement!.DefaultState.VariableLists.Any(list => list.Name == "Follower.VariableReferences").ShouldBeFalse();
    }

    [AvaloniaFact]
    public void ArrowDownThenTab_AcceptsTheSecondEntry()
    {
        (VariableGridHarness grid, _, _) = Arrange();
        using DiscardingScope owned = new DiscardingScope(grid);
        grid.TypeLines("VariableReferences", "X = Leader.X");
        ReferenceSuggestionPopup popup = PopupFor(grid);
        string second = popup.Items[1].Text;

        Press(grid, Key.Down, PhysicalKey.ArrowDown);
        popup.Selected!.Value.Text.ShouldBe(second);
        Press(grid, Key.Tab, PhysicalKey.Tab);

        grid.Editor<StringListTextBoxDisplay>("VariableReferences").EditorTextBox.Text.ShouldBe("X = " + second);
        popup.IsOpen.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void ArrowUp_MovesBackToTheFirstEntry_AndStopsAtTheTop()
    {
        (VariableGridHarness grid, _, _) = Arrange();
        using DiscardingScope owned = new DiscardingScope(grid);
        grid.TypeLines("VariableReferences", "X = Leader.X");
        ReferenceSuggestionPopup popup = PopupFor(grid);
        string first = popup.Items[0].Text;

        Press(grid, Key.Down, PhysicalKey.ArrowDown);
        Press(grid, Key.Up, PhysicalKey.ArrowUp);
        popup.Selected!.Value.Text.ShouldBe(first);
        Press(grid, Key.Up, PhysicalKey.ArrowUp);
        popup.Selected!.Value.Text.ShouldBe(first);
    }

    [AvaloniaFact]
    public void ArrowDown_StopsAtTheLastEntry()
    {
        (VariableGridHarness grid, _, _) = Arrange();
        using DiscardingScope owned = new DiscardingScope(grid);
        grid.TypeLines("VariableReferences", "X = Leader.X");
        ReferenceSuggestionPopup popup = PopupFor(grid);
        string last = popup.Items[^1].Text;

        for (int i = 0; i < popup.Items.Count + 2; i++)
        {
            Press(grid, Key.Down, PhysicalKey.ArrowDown);
        }

        popup.Selected!.Value.Text.ShouldBe(last);
    }

    [AvaloniaFact]
    public void Escape_ClosesTheList_AndKeepsTheTypedText()
    {
        (VariableGridHarness grid, _, _) = Arrange();
        using DiscardingScope owned = new DiscardingScope(grid);
        grid.TypeLines("VariableReferences", "X = Lea");

        Press(grid, Key.Escape, PhysicalKey.Escape);

        PopupFor(grid).IsOpen.ShouldBeFalse();
        grid.Editor<StringListTextBoxDisplay>("VariableReferences").EditorTextBox.Text.ShouldBe("X = Lea");
    }

    [AvaloniaFact]
    public void AcceptingAFunction_InsertsTheParenthesis_AndClosesTheList()
    {
        (VariableGridHarness grid, _, _) = Arrange();
        using DiscardingScope owned = new DiscardingScope(grid);
        grid.TypeLines("VariableReferences", "X = Cla");

        Press(grid, Key.Enter, PhysicalKey.Enter);

        grid.Editor<StringListTextBoxDisplay>("VariableReferences").EditorTextBox.Text.ShouldBe("X = Clamp(");
        PopupFor(grid).IsOpen.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void AcceptingTheLocalizationName_ClosesTheList()
    {
        (VariableGridHarness grid, _, _) = Arrange();
        using DiscardingScope owned = new DiscardingScope(grid);
        grid.TypeLines("VariableReferences", "X = Loc");

        Press(grid, Key.Enter, PhysicalKey.Enter);

        grid.Editor<StringListTextBoxDisplay>("VariableReferences").EditorTextBox.Text.ShouldBe("X = global::Localization.CurrentLanguage");
        PopupFor(grid).IsOpen.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void ClickingAnEntry_AcceptsIt_WithoutLeavingTheEditor()
    {
        (VariableGridHarness grid, _, _) = Arrange();
        using DiscardingScope owned = new DiscardingScope(grid);
        grid.TypeLines("VariableReferences", "X = Lea");
        ReferenceSuggestionPopup popup = PopupFor(grid);
        ListBoxItem item = popup.List.GetVisualDescendants().OfType<ListBoxItem>().First();

        item.RaiseEvent(new global::Avalonia.Input.PointerPressedEventArgs(
            item, new global::Avalonia.Input.Pointer(0, global::Avalonia.Input.PointerType.Mouse, true), item, new global::Avalonia.Point(5, 5),
            0, new global::Avalonia.Input.PointerPointProperties(RawInputModifiers.LeftMouseButton, global::Avalonia.Input.PointerUpdateKind.LeftButtonPressed), KeyModifiers.None)
        { RoutedEvent = InputElement.PointerPressedEvent });

        TextBox box = grid.Editor<StringListTextBoxDisplay>("VariableReferences").EditorTextBox;
        box.Text.ShouldBe("X = Leader.");
        box.IsFocused.ShouldBeTrue();
    }

    [AvaloniaFact]
    public void CtrlEnter_WithTheListOpen_StillAppliesTheLine()
    {
        (VariableGridHarness grid, _, _) = Arrange();
        using DiscardingScope owned = new DiscardingScope(grid);
        grid.TypeLines("VariableReferences", "X = Leader.X");

        Press(grid, Key.Enter, PhysicalKey.Enter, RawInputModifiers.Control);

        grid.SelectedState.SelectedElement!.DefaultState.VariableLists
            .Any(list => list.Name == "Follower.VariableReferences").ShouldBeTrue();
    }

    [AvaloniaFact]
    public void TypingABrace_OffersTokenFiles_ThenTheirTokens_AndAcceptingClosesTheToken()
    {
        VariableGridHarness grid = new VariableGridHarness();
        File.WriteAllText(Path.Combine(grid.Project.ProjectFolder, "Brand.tokens.json"), """
            {
              "color": { "primary": { "$type": "color", "$value": "#3366ff" } },
              "spacing": { "md": { "$type": "dimension", "$value": "16px" } }
            }
            """);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        using DiscardingScope owned = new DiscardingScope(grid);
        TextBox box = grid.Editor<StringListTextBoxDisplay>("VariableReferences").EditorTextBox;

        grid.TypeLines("VariableReferences", "FontSize = {");
        ReferenceSuggestionPopup popup = PopupFor(grid);
        popup.Items.Select(item => item.Text).ShouldBe(new[] { "Brand" });
        Press(grid, Key.Enter, PhysicalKey.Enter);
        box.Text.ShouldBe("FontSize = {Brand:");
        popup.Items.Select(item => item.Text).ShouldBe(new[] { "spacing.md", "color.primary" });
        Press(grid, Key.Enter, PhysicalKey.Enter);

        box.Text.ShouldBe("FontSize = {Brand:spacing.md}");
        popup.IsOpen.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void AcceptingATokenFromAnUnlistedFile_ThenApplying_ListsTheFile_AndUndoesBothInOneStep()
    {
        VariableGridHarness grid = new VariableGridHarness();
        File.WriteAllText(Path.Combine(grid.Project.ProjectFolder, "Brand.tokens.json"), """
            { "spacing": { "md": { "$type": "dimension", "$value": "16px" } } }
            """);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(label);
        using DiscardingScope owned = new DiscardingScope(grid);
        grid.TypeLines("VariableReferences", "X = {");
        Press(grid, Key.Enter, PhysicalKey.Enter);
        Press(grid, Key.Enter, PhysicalKey.Enter);

        Press(grid, Key.Enter, PhysicalKey.Enter, RawInputModifiers.Control);

        ElementSave element = grid.SelectedState.SelectedElement!;
        element.DefaultState.GetVariableListSave("Label.VariableReferences")!.ValueAsIList.Cast<string>()
            .ShouldBe(new[] { "X = {Brand:spacing.md}" });
        VariableGridHarness.StoredValue(element, "Label.X").ShouldBe(16f);
        grid.Project.Project.DesignTokenFiles.Single().Alias.ShouldBe("Brand");

        grid.Undo();

        grid.Project.Project.DesignTokenFiles.ShouldBeEmpty();
        (grid.SelectedState.SelectedElement!.DefaultState.GetVariableListSave("Label.VariableReferences")?.ValueAsIList.Count ?? 0).ShouldBe(0);
    }

    [AvaloniaFact]
    public void TypedTypographyRow_SetsTheTextVariables_AsPickingDoes()
    {
        VariableGridHarness grid = new VariableGridHarness();
        File.WriteAllText(Path.Combine(grid.Project.ProjectFolder, "Brand.tokens.json"), """
            {
              "typo": { "$type": "typography", "$value": { "fontFamily": "Arial", "fontSize": "20px", "fontWeight": 700,
                "letterSpacing": "0px", "lineHeight": 1.5 } }
            }
            """);
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        grid.Select(button);
        grid.Select(label);
        using DiscardingScope owned = new DiscardingScope(grid);

        grid.TypeLinesAndApply("VariableReferences", "Typography = {Brand:typo}");

        ElementSave element = grid.SelectedState.SelectedElement!;
        VariableGridHarness.StoredValue(element, "Label.Font").ShouldBe("Arial");
        VariableGridHarness.StoredValue(element, "Label.FontSize").ShouldBe(20);
    }
}

/// <summary>Empties the reference editor before the harness goes, so unapplied text never reaches focus-loss apply.</summary>
internal sealed class DiscardingScope : IDisposable
{
    private readonly VariableGridHarness _grid;

    public VariableGridHarness Grid => _grid;

    public DiscardingScope(VariableGridHarness grid) => _grid = grid;

    public void Dispose()
    {
        try
        {
            _grid.Editor<StringListTextBoxDisplay>("VariableReferences").EditorTextBox.Text = string.Empty;
        }
        finally
        {
            // A test that failed before the row showed has no editor; the harness must still go.
            _grid.Dispose();
        }
    }
}
