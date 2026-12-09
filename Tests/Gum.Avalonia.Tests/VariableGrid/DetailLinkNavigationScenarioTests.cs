using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// Clicking a "Set by" link under a row selects where the value comes from (the referenced element and
/// instance, or the category state that sets it) and puts focus on that variable's row, without an undo step.
/// </summary>
public class DetailLinkNavigationScenarioTests
{
    [AvaloniaFact]
    public void ClickingAReferenceToAnotherElement_SelectsItsInstance_AndFocusesTheVariableRow()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave styles = grid.Project.AddComponent("Styles");
        InstanceSave accent = grid.Project.AddInstance(styles, "Accent", "Container");
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave follower = grid.Project.AddInstance(button, "Follower", "Container");
        grid.Select(button);
        grid.Select(follower);
        grid.TypeLinesAndApply("VariableReferences", "Y = Components/Styles.Accent.Y");
        int undoCount = grid.UndoManager.CurrentElementHistory.ShouldNotBeNull().Actions.Count;

        grid.ClickDetailLink("Y");

        grid.SelectedState.SelectedElement.ShouldBe(styles);
        grid.SelectedState.SelectedInstance.ShouldBe(accent);
        grid.FocusedMemberName().ShouldBe("Accent.Y");
        grid.Select(button);
        grid.UndoManager.CurrentElementHistory!.Actions.Count.ShouldBe(undoCount);
    }

    [AvaloniaFact]
    public void ClickingAReferenceToTheContainingElement_SelectsTheElement_AndFocusesItsRow()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave follower = grid.Project.AddInstance(button, "Follower", "Container");
        grid.Select(button);
        grid.Select(follower);
        // A bare right-side name reads the containing element.
        grid.TypeLinesAndApply("VariableReferences", "Y = Height");

        grid.ClickDetailLink("Y");

        grid.SelectedState.SelectedElement.ShouldBe(button);
        grid.SelectedState.SelectedInstance.ShouldBeNull();
        grid.FocusedMemberName().ShouldBe("Height");
    }

    [AvaloniaFact]
    public void AReferenceToSomethingMissing_ShowsNoLink()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave follower = grid.Project.AddInstance(button, "Follower", "Container");
        // Stored as a file would hold it after Missing was deleted; typing it would comment it out.
        button.GetDefaultStateOrThrow().VariableLists.Add(new VariableListSave<string>
        {
            Name = "Follower.VariableReferences",
            Type = "string",
            Value = new List<string> { "Y = Components/Missing.Accent.Y" },
        });
        grid.Select(button);
        grid.Select(follower);

        grid.Member("Y").DetailText.ShouldNotBeNull().ShouldContain("Components/Missing.Accent.Y");
        grid.Member("Y").DetailLink.ShouldBeNull();
    }

    [AvaloniaFact]
    public void ClickingTheCategoryInSetBy_SelectsTheFirstStateSettingTheVariable_AndFocusesTheRow()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave inner = grid.Project.AddInstance(button, "Inner", "Container");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        grid.Project.AddState(button, category, "Enabled");
        StateSave highlighted = grid.Project.AddState(button, category, "Highlighted");
        StateSave pushed = grid.Project.AddState(button, category, "Pushed");
        highlighted.SetValue("Inner.Y", 5f, "float");
        pushed.SetValue("Inner.Y", 7f, "float");
        grid.Select(button);
        grid.Select(inner);
        grid.Select(button.GetDefaultStateOrThrow());
        int undoCount = grid.UndoManager.CurrentElementHistory.ShouldNotBeNull().Actions.Count;

        grid.ClickDetailLink("Y", "ButtonCategory");

        grid.SelectedState.SelectedStateSave.ShouldBe(highlighted);
        grid.SelectedState.SelectedElement.ShouldBe(button);
        grid.SelectedState.SelectedInstance.ShouldBe(inner);
        grid.FocusedMemberName().ShouldBe("Inner.Y");
        grid.UndoManager.CurrentElementHistory!.Actions.Count.ShouldBe(undoCount);
    }

    [AvaloniaFact]
    public void ClickingTheCategoryUnderAColorRow_SelectsTheStateSettingAChannel()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave inner = grid.Project.AddInstance(button, "Inner", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        grid.Project.AddState(button, category, "Enabled");
        StateSave highlighted = grid.Project.AddState(button, category, "Highlighted");
        highlighted.SetValue("Inner.Green", 20, "int");
        grid.Select(button);
        grid.Select(inner);
        grid.Select(button.GetDefaultStateOrThrow());

        grid.ClickDetailLink("Color", "ButtonCategory");

        grid.SelectedState.SelectedStateSave.ShouldBe(highlighted);
        grid.SelectedState.SelectedInstance.ShouldBe(inner);
        grid.FocusedMemberName().ShouldBe(grid.Member("Color").Name);
    }

    [AvaloniaFact]
    public void ClickingAColorReferenceToAnotherElement_FocusesTheColorRowThere()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave styles = grid.Project.AddComponent("Styles");
        InstanceSave accent = grid.Project.AddInstance(styles, "Accent", "Text");
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave follower = grid.Project.AddInstance(button, "Follower", "Text");
        grid.Select(button);
        grid.Select(follower);
        grid.TypeLinesAndApply("VariableReferences", "Color = Components/Styles.Accent.Color");

        grid.ClickDetailLink("Color");

        grid.SelectedState.SelectedElement.ShouldBe(styles);
        grid.SelectedState.SelectedInstance.ShouldBe(accent);
        grid.FocusedMemberName().ShouldBe(grid.Member("Color").Name);
    }

    [AvaloniaFact]
    public void ACategoryNamedInTheRowsDescription_IsLinkedOnTheSetByLine()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave inner = grid.Project.AddInstance(button, "Inner", "Container");
        button.GetDefaultStateOrThrow().SetValue("Inner.ClipsChildren", true, "bool");
        // ClipMode's description starts with "Bounds hides children...".
        StateSaveCategory bounds = grid.Project.AddCategory(button, "Bounds");
        StateSave clipped = grid.Project.AddState(button, bounds, "Clipped");
        clipped.SetValue("Inner.ClipMode", global::RenderingLibrary.ClipMode.Bounds, "ClipMode");
        grid.Select(button);
        grid.Select(inner);
        grid.Select(button.GetDefaultStateOrThrow());

        grid.Member("ClipMode").DetailText.ShouldNotBeNull().ShouldStartWith("Bounds hides");
        grid.TextBeforeLink("ClipMode", "Bounds").ShouldEndWith("\nSet by ");
    }

    [AvaloniaFact]
    public void ClickingTheCategoryUnderAListRow_SelectsTheStateSettingIt()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave follower = grid.Project.AddInstance(button, "Follower", "Container");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave highlighted = grid.Project.AddState(button, category, "Highlighted");
        highlighted.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Follower.VariableReferences",
            Type = "string",
            Value = new List<string> { "X = 5" },
        });
        grid.Select(button);
        grid.Select(follower);
        grid.Select(button.GetDefaultStateOrThrow());

        grid.Member("VariableReferences").MoreDetailLinks.ShouldNotBeNull();
        grid.ClickDetailLink("VariableReferences", "ButtonCategory");

        grid.SelectedState.SelectedStateSave.ShouldBe(highlighted);
        grid.SelectedState.SelectedInstance.ShouldBe(follower);
    }

    [AvaloniaFact]
    public void ClickingALinkToARowInACollapsedCategory_SelectsTheTarget_AndLeavesTheCategoryCollapsed()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave styles = grid.Project.AddComponent("Styles");
        InstanceSave accent = grid.Project.AddInstance(styles, "Accent", "Container");
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave follower = grid.Project.AddInstance(button, "Follower", "Container");
        grid.Select(button);
        grid.Select(follower);
        grid.TypeLinesAndApply("VariableReferences", "Y = Components/Styles.Accent.Width");
        grid.Input.Click(grid.CategoryHeader("Dimensions"));
        grid.Settle();
        try
        {
            grid.ClickDetailLink("Y");

            grid.SelectedState.SelectedInstance.ShouldBe(accent);
            grid.Grid.Categories.Single(category => category.Name == "Dimensions").IsExpanded.ShouldBeFalse();
            grid.FocusedMemberName().ShouldBeNull();
        }
        finally
        {
            // Expansion is remembered by name for every later grid; leave it as found.
            grid.Input.Click(grid.CategoryHeader("Dimensions"));
            grid.Settle();
        }
    }

    [AvaloniaFact]
    public void FocusingAReadOnlyRow_MakesItsEditorFocusableOnlyUntilFocusMovesOn()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave styles = grid.Project.AddComponent("Styles");
        InstanceSave accent = grid.Project.AddInstance(styles, "Accent", "Container");
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave follower = grid.Project.AddInstance(button, "Follower", "Container");
        grid.Select(styles);
        grid.Select(accent);
        grid.TypeLinesAndApply("VariableReferences", "Y = Height");
        grid.Select(button);
        grid.Select(follower);
        grid.TypeLinesAndApply("VariableReferences", "Y = Components/Styles.Accent.Y");

        grid.ClickDetailLink("Y");

        grid.FocusedMemberName().ShouldBe("Accent.Y");
        global::Avalonia.Controls.Control editor = grid.Row("Y").Displayer!;
        editor.Focusable.ShouldBeTrue();
        grid.View.FilterTextBox.Focus();
        grid.Settle();
        editor.Focusable.ShouldBeFalse();
    }

    [AvaloniaFact]
    public void ClickingALink_LeavesEveryElementSaved()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave styles = grid.Project.AddComponent("Styles");
        grid.Project.AddInstance(styles, "Accent", "Container");
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave follower = grid.Project.AddInstance(button, "Follower", "Container");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave highlighted = grid.Project.AddState(button, category, "Highlighted");
        highlighted.SetValue("Follower.X", 5f, "float");
        grid.Select(button);
        grid.Select(follower);
        grid.TypeLinesAndApply("VariableReferences", "Y = Components/Styles.Accent.Y");
        grid.Select(button.GetDefaultStateOrThrow());
        Gum.Managers.IUnsavedChangesTracker tracker = Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
            .GetRequiredService<Gum.Managers.IUnsavedChangesTracker>(TestAppBuilder.Services);
        bool buttonUnsavedBefore = tracker.HasUnsavedChanges(button);
        bool stylesUnsavedBefore = tracker.HasUnsavedChanges(styles);

        grid.ClickDetailLink("X", "ButtonCategory");
        grid.Select(button.GetDefaultStateOrThrow());
        grid.Select(follower);
        grid.ClickDetailLink("Y");

        tracker.HasUnsavedChanges(button).ShouldBe(buttonUnsavedBefore);
        tracker.HasUnsavedChanges(styles).ShouldBe(stylesUnsavedBefore);
    }
}
