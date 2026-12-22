using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Services.Dialogs;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>Deselecting everything leaves no instance selected and no rows in the Variables tab (#9518).</summary>
[Trait("Category", "EndToEnd")]
public class DeselectScenarioTests
{
    [AvaloniaFact]
    public void ClickingAFolder_AfterAnInstance_ShowsNoRows()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        InstanceSave front = AddCardWithFront(tree);
        tree.Click(tree.NodeFor(front));
        tree.Grid.Settle();
        tree.Grid.ShownMemberNames().ShouldNotBeEmpty();

        tree.Click(tree.RootNode("Components"));

        ShouldShowNothing(tree);
    }

    // Redo deletes the element again while one of its instances is selected.
    [AvaloniaFact]
    public void RedoingAnElementDelete_WithItsInstanceSelected_ShowsNoRows()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        InstanceSave front = AddCardWithFront(tree);
        ElementSave card = front.ParentContainer!;
        _ = tree.Grid;
        tree.Click(tree.NodeFor(card));
        tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
        tree.Press(Key.Delete, PhysicalKey.Delete);
        ShouldShowNothing(tree);

        tree.Undo();
        tree.Click(tree.NodeFor(tree.Project.Project.Components.Single(item => item.Name == "Card").Instances.Single()));
        tree.Grid.Settle();
        tree.Grid.ShownMemberNames().ShouldNotBeEmpty();
        tree.Redo();

        tree.Project.Project.Components.ShouldNotContain(item => item.Name == "Card");
        ShouldShowNothing(tree);
    }

    // As above for a behavior: redo deletes it again while one of its instances is selected (#9538).
    [AvaloniaFact]
    public void RedoingABehaviorDelete_WithItsInstanceSelected_ShowsNoRows()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Dialogs.AnswerNextUserString("Clickable");
        tree.RightClick(tree.RootNode("Behaviors"));
        tree.PickMenu("Add Behavior");
        BehaviorSave clickable = tree.Project.Project.Behaviors.Single();
        tree.RightClick(tree.NodeFor(clickable));
        tree.PickMenu("Add object to \"Clickable\"", "Sprite");
        _ = tree.Grid;
        tree.Click(tree.NodeFor(clickable));
        tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
        tree.Press(Key.Delete, PhysicalKey.Delete);
        ShouldShowNothing(tree);

        tree.Undo();
        tree.Click(tree.NodeFor(tree.Project.Project.Behaviors.Single()).Nodes.Single());
        tree.Grid.Settle();
        tree.Grid.ShownMemberNames().ShouldNotBeEmpty();
        tree.Redo();

        tree.Project.Project.Behaviors.ShouldBeEmpty();
        tree.SelectedState.SelectedBehavior.ShouldBeNull();
        ShouldShowNothing(tree);
    }

    private static InstanceSave AddCardWithFront(ProjectTreeHarness tree)
    {
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave front = tree.Project.AddInstance(card, "Front", "Container");
        tree.SaveAll();
        return front;
    }

    private static void ShouldShowNothing(ProjectTreeHarness tree)
    {
        tree.Grid.Settle();
        tree.SelectedState.SelectedInstances.ShouldBeEmpty();
        tree.SelectedState.SelectedElement.ShouldBeNull();
        tree.Grid.ShownMemberNames().ShouldBeEmpty();
        tree.AssertOracles();
    }
}
