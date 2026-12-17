using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// A row's "Set by" category link selects the category's first state, in state order, that sets the
/// variable, so reordering the states must rebuild the link (issue #9318).
/// </summary>
public class SetByLinkStateOrderScenarioTests
{
    [AvaloniaFact]
    public void MovingAStateDown_ThenClickingTheSetByLink_SelectsTheNewFirstStateSettingTheVariable()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave inner = grid.Project.AddInstance(button, "Inner", "Container");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave highlighted = grid.Project.AddState(button, category, "Highlighted");
        StateSave pushed = grid.Project.AddState(button, category, "Pushed");
        highlighted.SetValue("Inner.Y", 5f, "float");
        pushed.SetValue("Inner.Y", 7f, "float");
        grid.Select(button);
        grid.Select(inner);
        grid.Select(highlighted);
        using StatesTabHarness states = new StatesTabHarness(grid.ThrowIfPluginFailed);

        // Alt+Down moves the selected state without changing the selection.
        states.Press(Key.Down, PhysicalKey.ArrowDown, RawInputModifiers.Alt);
        grid.Settle();
        category.States.ShouldBe(new[] { pushed, highlighted });

        grid.ClickDetailLink("Y", "ButtonCategory");

        grid.SelectedState.SelectedStateSave.ShouldBe(pushed);
    }
}
