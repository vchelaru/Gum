using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using AvaloniaDataUi.Controls;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Shouldly;
using System.Linq;
using WpfDataUi.Controls;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>A selected behavior's Default Implementation drop-down, whose first option is null ("no default") (#9251).</summary>
public class BehaviorDefaultImplementationScenarioTests
{
    [AvaloniaFact]
    public void PickingAComponentThenNone_ShowsNoneAndWritesNull()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        BehaviorSave behavior = new BehaviorSave { Name = "ClickBehavior" };
        grid.Project.Project.Behaviors.Add(behavior);
        ComponentSave button = grid.Project.AddComponent("Button");
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = behavior.Name });
        grid.Select(behavior);

        // Picking refreshes the row, which compared its items against the null option.
        Pick(grid, "Button");
        behavior.DefaultImplementation.ShouldBe("Button");
        grid.Select(button);
        grid.Select(behavior);
        ComboBox combo = DefaultImplementationCombo(grid);
        combo.Items.Cast<object>().ShouldBe(new object[] { ComboBoxDisplayLogic.NullSentinel, "Button" });
        combo.SelectedItem.ShouldBe("Button");

        Pick(grid, ComboBoxDisplayLogic.NullSentinel);
        behavior.DefaultImplementation.ShouldBeNull();
        grid.Select(button);
        grid.Select(behavior);
        DefaultImplementationCombo(grid).SelectedItem.ShouldBe(ComboBoxDisplayLogic.NullSentinel);
    }

    // The behavior rows sit in the tab's behavior grid, not the one VariableGridHarness.Combo reads.
    private static ComboBox DefaultImplementationCombo(VariableGridHarness grid) =>
        grid.View.GetVisualDescendants().OfType<ComboBoxDisplay>()
            .Single(display => display.InstanceMember?.Name == nameof(BehaviorSave.DefaultImplementation))
            .ComboBox;

    private static void Pick(VariableGridHarness grid, string item)
    {
        DefaultImplementationCombo(grid).SelectedItem = item;
        grid.Settle();
    }
}
