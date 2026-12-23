using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Services.Dialogs;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A saved project can hold Parents that form a loop, which the tool itself refuses to make. Every instance in it has
/// to stay in the tree and stay editable, so the loop can be repaired.
/// </summary>
[Trait("Category", "EndToEnd")]
public class ParentLoopScenarioTests
{
    // Leaf is in Box, and hostParent and boxParent make the loop.
    private static ComponentSave OpenPage(ProjectTreeHarness tree, string boxParent, string? hostParent)
    {
        ComponentSave slotted = tree.Project.AddComponent("Slotted");
        tree.Project.AddInstance(slotted, "Extra", "Container").IsSlot = true;
        ComponentSave page = tree.Project.AddComponent("Page");
        tree.Project.AddInstance(page, "Host", "Slotted");
        tree.Project.AddInstance(page, "Box", "Container");
        tree.Project.AddInstance(page, "Plain", "Container");
        tree.Project.AddInstance(page, "Leaf", "Text");
        StateSaveCategory category = tree.Project.AddCategory(page, "Category");
        tree.Project.AddState(page, category, "State");
        StateSave state = page.GetDefaultStateOrThrow();
        state.SetValue("Leaf.Parent", "Box", "string");
        state.SetValue("Box.Parent", boxParent, "string");
        if (hostParent != null)
        {
            state.SetValue("Host.Parent", hostParent, "string");
        }
        tree.Project.SaveAndReload();
        tree.TreeManager.RefreshUi();
        return tree.Project.Project.Components.Single(component => component.Name == "Page");
    }

    private static List<string> InstancesInTree(GumTreeNode node) =>
        node.Nodes.SelectMany(child => InstancesInTree(child).Append(child.Text)).Order().ToList();

    [AvaloniaTheory]
    [InlineData("Host.Extra", "Box")]
    [InlineData("Host", "Box")]
    [InlineData("Box", null)]
    public void MovingAnInstance_KeepsEveryInstanceInTheTreeOnce(string boxParent, string? hostParent)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave page = OpenPage(tree, boxParent, hostParent);
        string[] allInstances = { "Box", "Host", "Leaf", "Plain" };
        InstancesInTree(tree.NodeFor(page)).ShouldBe(allInstances);
        tree.Click(tree.NodeFor(page.GetInstance("Box")!));

        tree.Press(Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Alt);

        InstancesInTree(tree.NodeFor(page)).ShouldBe(allInstances);
        tree.ThrowIfCrashed();
    }

    [AvaloniaTheory]
    [InlineData("Host.Extra", "Box")]
    [InlineData("Host", "Box")]
    [InlineData("Box", null)]
    public void PickingAParentInACategoryState_StoresIt(string boxParent, string? hostParent)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave page = OpenPage(tree, boxParent, hostParent);
        StateSave state = page.Categories.Single().States.Single();
        tree.Click(tree.NodeFor(page.GetInstance("Box")!));
        tree.SelectedState.SelectedStateSave = state;
        Dispatcher.UIThread.RunJobs();

        tree.Grid.PickComboItem("Parent", "Plain");

        state.GetValue("Box.Parent").ShouldBe("Plain");
        tree.ThrowIfCrashed();
    }

    [AvaloniaTheory]
    [InlineData("Host.Extra")]
    [InlineData("Host")]
    public void DeletingAnInstanceOfTheLoop_LeavesTheOtherWithoutAParent(string boxParent)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave page = OpenPage(tree, boxParent, "Box");
        tree.Click(tree.NodeFor(page.GetInstance("Box")!));
        tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);

        tree.Press(Key.Delete, PhysicalKey.Delete);

        page.GetInstance("Box").ShouldBeNull();
        page.GetDefaultStateOrThrow().GetValue("Host.Parent").ShouldBeNull();
        InstancesInTree(tree.NodeFor(page)).ShouldBe(new[] { "Host", "Leaf", "Plain" });
        tree.AssertOracles();
    }
}
