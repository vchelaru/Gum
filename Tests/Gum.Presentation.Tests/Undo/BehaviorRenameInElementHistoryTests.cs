using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Moq;
using Shouldly;
using System.Linq;

namespace Gum.Presentation.Tests.Undo;

/// <summary>
/// Renaming a behavior rewrites its name in every stored element snapshot, so replaying an older element step
/// brings back a reference to the behavior under the name it has now.
/// </summary>
public class BehaviorRenameInElementHistoryTests : RealUndoManagerTestBase
{
    [Fact]
    public void RedoingAnElementsBehaviorAdd_AfterTheBehaviorWasRenamed_AddsTheReferenceUnderTheNewName()
    {
        ComponentSave card = AddComponent("Card");
        BehaviorSave behavior = new BehaviorSave { Name = "Old" };
        Project.Behaviors.Add(behavior);
        Select(card);
        Edit(() => card.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Old" }));
        UndoManager.PerformUndo();
        card.Behaviors.ShouldBeEmpty();

        Select(behavior);
        Edit(() => behavior.Name = "New");

        Select(card);
        UndoManager.PerformRedo();
        card.Behaviors.Select(reference => reference.BehaviorName).ShouldBe(new[] { "New" });
    }

    [Fact]
    public void UndoingAnElementsBehaviorRemove_AfterTheBehaviorWasRenamed_RestoresTheReferenceUnderTheNewName()
    {
        ComponentSave card = AddComponent("Card");
        BehaviorSave behavior = new BehaviorSave { Name = "Old" };
        Project.Behaviors.Add(behavior);
        card.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Old" });
        Select(card);
        Edit(() => card.Behaviors.Clear());

        Select(behavior);
        Edit(() => behavior.Name = "New");

        Select(card);
        UndoManager.PerformUndo();
        card.Behaviors.Select(reference => reference.BehaviorName).ShouldBe(new[] { "New" });
    }

    [Fact]
    public void UndoingTheRename_AsksTheRenameLogicForTheOldName_AndTheElementHistoryFollows()
    {
        ComponentSave card = AddComponent("Card");
        BehaviorSave behavior = new BehaviorSave { Name = "Old" };
        Project.Behaviors.Add(behavior);
        card.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Old" });
        Select(card);
        Edit(() => card.Behaviors.Clear());

        Select(behavior);
        Edit(() => behavior.Name = "New");
        RenameLogic.Setup(x => x.RenameBehavior(behavior, It.IsAny<string>()))
            .Callback<BehaviorSave, string>((renamed, name) => renamed.Name = name);
        UndoManager.PerformUndo();
        RenameLogic.Verify(x => x.RenameBehavior(behavior, "Old"), Times.Once);

        Select(card);
        UndoManager.PerformUndo();
        card.Behaviors.Select(reference => reference.BehaviorName).ShouldBe(new[] { "Old" });
    }
}
