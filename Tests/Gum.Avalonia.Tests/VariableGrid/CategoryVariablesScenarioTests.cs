using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Services.Dialogs;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>The Variables tab with a state category selected: every variable any of its states sets, each with a remove button.</summary>
public class CategoryVariablesScenarioTests
{
    private static (ComponentSave Slider, StateSaveCategory Category) BuildSlider(VariableGridHarness grid)
    {
        ComponentSave slider = grid.Project.AddComponent("Slider");
        grid.Project.AddInstance(slider, "Thumb", "Text");
        StateSaveCategory category = grid.Project.AddCategory(slider, "SliderCategory");
        StateSave enabled = grid.Project.AddState(slider, category, "Enabled");
        StateSave disabled = grid.Project.AddState(slider, category, "Disabled");
        StateSave focused = grid.Project.AddState(slider, category, "DisabledFocused");

        enabled.SetValue("Thumb.Red", 10, "int");
        disabled.SetValue("Thumb.Red", 20, "int");
        disabled.SetValue("Thumb.Green", 30, "int");
        disabled.VariableLists.Add(new VariableListSave<string> { Name = "Thumb.VariableReferences", Type = "string", ValueAsIList = new List<string> { "A = B.C" } });
        focused.SetValue("Thumb.Green", 40, "int");
        focused.SetValue("Thumb.Blue", 50, "int");
        return (slider, category);
    }

    private static void ClickTrash(VariableGridHarness grid, string name)
        => ((Gum.Avalonia.Plugins.VariableGrid.VariableRemoveButton)grid.Row(name).Displayer!).Remove();

    private static StateSaveCategory Category(VariableGridHarness grid)
        => grid.SelectedState.SelectedElement!.Categories.Single(item => item.Name == "SliderCategory");

    private static void SelectCategory(VariableGridHarness grid, ComponentSave slider, StateSaveCategory category)
    {
        grid.Select(slider);
        grid.SelectedState.SelectedStateCategorySave = category;
        grid.Settle();
    }

    [AvaloniaFact]
    public void SelectingACategory_ListsEachVariableAnyStateSets_OnceEach()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave slider, StateSaveCategory category) = BuildSlider(grid);

        SelectCategory(grid, slider, category);

        grid.ShownCategoryNames().ShouldBe(new[] { "SliderCategory Variables" });
        grid.ShownMemberNames().ShouldBe(new[] { "Thumb.Red", "Thumb.Green", "Thumb.Blue", "Thumb.VariableReferences" }, ignoreOrder: true);
        grid.ShownMemberNames().Count.ShouldBe(4);
    }

    [AvaloniaFact]
    public void SelectingACategory_ListsVariablesAlphabetically()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave slider = grid.Project.AddComponent("Slider");
        grid.Project.AddInstance(slider, "Thumb", "Text");
        StateSaveCategory category = grid.Project.AddCategory(slider, "SliderCategory");
        StateSave a = grid.Project.AddState(slider, category, "A");
        StateSave b = grid.Project.AddState(slider, category, "B");
        a.SetValue("Thumb.Red", 1, "int");
        a.SetValue("Thumb.Green", 2, "int");
        b.SetValue("Thumb.Green", 3, "int");
        b.SetValue("Thumb.Red", 4, "int");

        SelectCategory(grid, slider, category);

        grid.ShownMemberNames().ShouldBe(new[] { "Thumb.Green", "Thumb.Red" });
    }

    [AvaloniaFact]
    public void TrashCan_RemovesTheVariableFromEveryStateThatSetsIt_AsOneUndoStep()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave slider, StateSaveCategory category) = BuildSlider(grid);
        SelectCategory(grid, slider, category);

        grid.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        ClickTrash(grid, "Thumb.Green");
        grid.Settle();

        grid.Dialogs.Messages.Last().ShouldContain("DisabledFocused");
        grid.Dialogs.Messages.Last().ShouldNotContain("\nEnabled");

        StateSaveCategory afterRemove = Category(grid);
        afterRemove.States.SelectMany(state => state.Variables).Select(v => v.Name).ShouldNotContain("Thumb.Green");
        afterRemove.States.SelectMany(state => state.Variables).Count(v => v.Name == "Thumb.Red").ShouldBe(2);
        afterRemove.States.Single(s => s.Name == "DisabledFocused").Variables.Select(v => v.Name).ShouldBe(new[] { "Thumb.Blue" });
        grid.ShownMemberNames().ShouldNotContain("Thumb.Green");

        grid.Undo();
        Category(grid).States.SelectMany(state => state.Variables).Count(v => v.Name == "Thumb.Green").ShouldBe(2);
        grid.Redo();
        Category(grid).States.SelectMany(state => state.Variables).Count(v => v.Name == "Thumb.Green").ShouldBe(0);

        grid.Project.SaveAndReload();
        StateSaveCategory reloaded = grid.Project.Project.Components.Single(c => c.Name == "Slider").Categories.Single();
        reloaded.States.SelectMany(state => state.Variables).Select(v => v.Name).ShouldNotContain("Thumb.Green");
        reloaded.States.Single(s => s.Name == "Disabled").VariableLists.Single().Name.ShouldBe("Thumb.VariableReferences");
    }

    [AvaloniaFact]
    public void SelectingACategory_ListsPlainVariablesSetAcrossStates()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave slider = grid.Project.AddComponent("Slider");
        grid.Project.AddInstance(slider, "Thumb", "Text");
        StateSaveCategory category = grid.Project.AddCategory(slider, "SliderCategory");
        StateSave small = grid.Project.AddState(slider, category, "Small");
        StateSave large = grid.Project.AddState(slider, category, "Large");
        small.SetValue("Width", 10f, "float");
        small.SetValue("Thumb.X", 1f, "float");
        large.SetValue("Width", 30f, "float");
        large.SetValue("Height", 40f, "float");

        SelectCategory(grid, slider, category);

        grid.ShownMemberNames().ShouldBe(new[] { "Height", "Thumb.X", "Width" });
    }

    [AvaloniaFact]
    public void SelectingACategory_ListsEveryColorChannel_AsItsOwnRow()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave slider = grid.Project.AddComponent("Slider");
        grid.Project.AddInstance(slider, "Thumb", "Text");
        StateSaveCategory category = grid.Project.AddCategory(slider, "SliderCategory");
        StateSave enabled = grid.Project.AddState(slider, category, "Enabled");
        enabled.SetValue("Thumb.Red", 1, "int");
        enabled.SetValue("Thumb.Green", 2, "int");
        enabled.SetValue("Thumb.Blue", 3, "int");

        SelectCategory(grid, slider, category);

        grid.ShownMemberNames().ShouldBe(new[] { "Thumb.Blue", "Thumb.Green", "Thumb.Red" });
    }

    [AvaloniaFact]
    public void TrashCan_OnAPlainVariable_RemovesItsRow_AndUndoBringsTheRowBack()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave slider = grid.Project.AddComponent("Slider");
        StateSaveCategory category = grid.Project.AddCategory(slider, "SliderCategory");
        StateSave small = grid.Project.AddState(slider, category, "Small");
        StateSave large = grid.Project.AddState(slider, category, "Large");
        small.SetValue("Width", 10f, "float");
        small.SetValue("Height", 20f, "float");
        large.SetValue("Width", 30f, "float");
        SelectCategory(grid, slider, category);

        grid.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        ClickTrash(grid, "Width");
        grid.Settle();

        grid.ShownMemberNames().ShouldBe(new[] { "Height" });
        Category(grid).States.SelectMany(state => state.Variables).Select(v => v.Name).ShouldBe(new[] { "Height" });

        grid.Undo();
        SelectCategory(grid, slider, Category(grid));
        grid.ShownMemberNames().ShouldBe(new[] { "Height", "Width" });
        Category(grid).States.SelectMany(state => state.Variables).Count(v => v.Name == "Width").ShouldBe(2);
    }

    [AvaloniaFact]
    public void TrashCan_Declined_KeepsTheVariable()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave slider = grid.Project.AddComponent("Slider");
        StateSaveCategory category = grid.Project.AddCategory(slider, "SliderCategory");
        StateSave small = grid.Project.AddState(slider, category, "Small");
        small.SetValue("Width", 10f, "float");
        SelectCategory(grid, slider, category);

        grid.Dialogs.AnswerNextMessage(MessageDialogResult.Negative);
        ClickTrash(grid, "Width");
        grid.Settle();

        grid.ShownMemberNames().ShouldBe(new[] { "Width" });
        small.GetValue("Width").ShouldBe(10f);
    }

    [AvaloniaFact]
    public void NoVariablesNotice_IsHidden_WhenOnlyALaterStateSetsVariables_AndShownWhenNoStateDoes()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave slider = grid.Project.AddComponent("Slider");
        grid.Project.AddInstance(slider, "Thumb", "Text");
        StateSaveCategory category = grid.Project.AddCategory(slider, "SliderCategory");
        grid.Project.AddState(slider, category, "Empty");
        StateSave later = grid.Project.AddState(slider, category, "Later");

        SelectCategory(grid, slider, category);
        grid.ViewModel.HasCategoryNotification.ShouldBeTrue();

        later.SetValue("Thumb.Red", 5, "int");
        grid.Select(slider);
        SelectCategory(grid, slider, category);

        grid.ViewModel.HasCategoryNotification.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void TrashCan_OnAListVariable_RemovesItFromTheStatesThatSetIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave slider, StateSaveCategory category) = BuildSlider(grid);
        SelectCategory(grid, slider, category);

        grid.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        ClickTrash(grid, "Thumb.VariableReferences");
        grid.Settle();

        Category(grid).States.SelectMany(state => state.VariableLists).ShouldBeEmpty();
        grid.Undo();
        Category(grid).States.SelectMany(state => state.VariableLists).Count().ShouldBe(1);
    }
}
