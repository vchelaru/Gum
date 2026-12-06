using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Gum.DataTypes;
using Gum.Managers;
using Shouldly;

namespace Gum.Avalonia.Tests.VariableGrid;

/// <summary>
/// Reverses Children sits right after Wraps Children and shows only when Children Layout places the children.
/// </summary>
public class ReversesChildrenRowScenarioTests
{
    [AvaloniaFact]
    public void ContainerInstance_ReversesChildrenRow_ShowsForAStackAndStoresTheCheckedValue()
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave list = grid.Project.AddComponent("List");
        InstanceSave stack = grid.Project.AddInstance(list, "StackInstance", "Container");
        grid.Select(stack);

        grid.ShownMemberNames().ShouldNotContain("StackInstance.ReversesChildren");

        list.GetDefaultStateOrThrow().SetValue("StackInstance.ChildrenLayout", ChildrenLayout.TopToBottomStack, "ChildrenLayout");
        grid.Select(list);
        grid.Select(stack);

        List<string> shown = grid.ShownMemberNames();
        shown.IndexOf("StackInstance.ReversesChildren").ShouldBe(shown.IndexOf("StackInstance.WrapsChildren") + 1);

        grid.Row("ReversesChildren").GetVisualDescendants().OfType<CheckBox>().First().IsChecked = true;
        grid.Settle();

        VariableGridHarness.StoredValue(list, "StackInstance.ReversesChildren").ShouldBe(true);
    }
}
