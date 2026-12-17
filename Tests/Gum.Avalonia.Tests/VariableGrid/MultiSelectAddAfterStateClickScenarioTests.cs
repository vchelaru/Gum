using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;
using AvaloniaDataUi.Controls;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// With three circles selected, clicking a state and then shift+clicking a fourth circle left the
/// grid on the three-circle rows, so toggling Visible skipped the fourth. Any change that keeps the
/// first instance had the same problem; a marquee sets SelectedInstances the same way grid.Select does.
/// </summary>
public class MultiSelectAddAfterStateClickScenarioTests
{
    [AvaloniaFact]
    public void AddingAnInstanceAfterAStateClick_EditWritesToEverySelectedInstance()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ScreenSave screen = grid.Project.AddScreen("Main");
        InstanceSave a = grid.Project.AddInstance(screen, "CircleA", "Circle");
        InstanceSave b = grid.Project.AddInstance(screen, "CircleB", "Circle");
        InstanceSave c = grid.Project.AddInstance(screen, "CircleC", "Circle");
        InstanceSave d = grid.Project.AddInstance(screen, "CircleD", "Circle");
        StateSaveCategory category = grid.Project.AddCategory(screen, "Category1");

        grid.Select(a, b, c);
        StateSave newState = grid.Project.AddState(screen, category, "NewState");
        grid.Select(newState);
        // Shift+click on the canvas appends to the current selection (SelectionManager).
        grid.Select(a, b, c, d);

        grid.Input.Click(grid.Editor<CheckBoxDisplay>("Visible").CheckBox);
        grid.Settle();

        newState.GetValue("CircleD.Visible").ShouldBe(newState.GetValue("CircleA.Visible"));
        newState.GetValue("CircleD.Visible").ShouldNotBeNull();
    }

    [AvaloniaFact]
    public void RemovingANonFirstInstanceAfterAStateClick_EditSkipsTheRemovedInstance()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ScreenSave screen = grid.Project.AddScreen("Main");
        InstanceSave a = grid.Project.AddInstance(screen, "CircleA", "Circle");
        InstanceSave b = grid.Project.AddInstance(screen, "CircleB", "Circle");
        InstanceSave c = grid.Project.AddInstance(screen, "CircleC", "Circle");
        InstanceSave d = grid.Project.AddInstance(screen, "CircleD", "Circle");
        StateSaveCategory category = grid.Project.AddCategory(screen, "Category1");

        grid.Select(a, b, c, d);
        StateSave newState = grid.Project.AddState(screen, category, "NewState");
        grid.Select(newState);
        // Shift+click on a selected instance removes it from the selection (SelectionManager).
        grid.Select(a, b, c);

        grid.Input.Click(grid.Editor<CheckBoxDisplay>("Visible").CheckBox);
        grid.Settle();

        newState.GetValue("CircleA.Visible").ShouldNotBeNull();
        newState.GetValue("CircleD.Visible").ShouldBeNull();
    }
}
