using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.Undo;

/// <summary>Deleting a behavior through the Delete command is one undo step that undo and redo replay.</summary>
public class BehaviorDeleteUndoTests : DeleteUndoTestBase
{
    [Fact]
    public void Undo_RestoresTheSameBehaviorAtItsIndex_WithItsReferenceAndTheElementsReferences_AndSelectsIt()
    {
        AddBehavior("A");
        BehaviorSave clickable = AddBehavior("Clickable");
        AddBehavior("B");
        BehaviorReference clickableReference = Project.BehaviorReferences[1];
        ComponentSave button = AddComponent("Button");
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "A" });
        ElementBehaviorReference buttonReference = new ElementBehaviorReference { BehaviorName = "Clickable" };
        button.Behaviors.Add(buttonReference);
        ScreenSave main = AddScreen("Main");
        main.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Clickable" });
        Select(clickable);

        EditCommands.DeleteSelection();
        button.Behaviors.Select(item => item.BehaviorName).ShouldBe(new[] { "A" });
        UndoManager.PerformUndo();

        Project.Behaviors.Select(item => item.Name).ShouldBe(new[] { "A", "Clickable", "B" });
        Project.Behaviors[1].ShouldBeSameAs(clickable);
        Project.BehaviorReferences[1].ShouldBeSameAs(clickableReference);
        button.Behaviors.Select(item => item.BehaviorName).ShouldBe(new[] { "A", "Clickable" });
        button.Behaviors[1].ShouldBeSameAs(buttonReference);
        main.Behaviors.Select(item => item.BehaviorName).ShouldBe(new[] { "Clickable" });
        SelectedBehavior.ShouldBe(clickable);
        PluginNotifier.Verify(x => x.BehaviorCreated(clickable), Times.Once);
        FileCommands.Verify(x => x.TryAutoSaveElement(button), Times.Exactly(2));
        UndoManager.History.Actions.Single().Description.ShouldBe("Delete behavior: Clickable");
    }

    [Fact]
    public void Redo_DeletesTheBehaviorAgain_WithTheElementsReferences()
    {
        BehaviorSave clickable = AddBehavior("Clickable");
        ComponentSave button = AddComponent("Button");
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Clickable" });
        Select(clickable);
        EditCommands.DeleteSelection();
        UndoManager.PerformUndo();

        UndoManager.PerformRedo();

        Project.Behaviors.ShouldBeEmpty();
        Project.BehaviorReferences.ShouldBeEmpty();
        button.Behaviors.ShouldBeEmpty();
        SelectedBehavior.ShouldBeNull();
        PluginNotifier.Verify(x => x.BehaviorDeleted(clickable), Times.Exactly(2));
    }

    [Fact]
    public void DeletingAComponentAndABehaviorTogether_IsOneStep_ThatUndoRestoresBoth()
    {
        ComponentSave card = AddComponent("Card");
        BehaviorSave clickable = AddBehavior("Clickable");
        ComponentSave button = AddComponent("Button");
        button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Clickable" });
        Select(card);
        SelectTreeNodes(card, clickable);

        EditCommands.DeleteSelection();

        StepCount.ShouldBe(1);
        UndoManager.PerformUndo();
        Project.Components.Select(item => item.Name).ShouldBe(new[] { "Card", "Button" });
        Project.Behaviors.ShouldBe(new[] { clickable });
        button.Behaviors.Select(item => item.BehaviorName).ShouldBe(new[] { "Clickable" });
        UndoManager.PerformRedo();
        Project.Components.ShouldBe(new[] { button });
        Project.Behaviors.ShouldBeEmpty();
    }
}
