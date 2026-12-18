using Gum.DataTypes;
using Gum.Undo;
using Shouldly;
using System.Linq;

namespace Gum.Presentation.Tests.Undo;

/// <summary>
/// When an undo step is recorded: once, at the release of the last held lock, diffed against the
/// baseline taken before the first lock; and, for <see cref="UndoManager.RequestLock(ElementSave)"/>,
/// in the history of the element the lock names.
/// </summary>
public class UndoLockRecordingTests : RealUndoManagerTestBase
{
    [Fact]
    public void NestedLocks_RecordOneStep_WhenTheOutermostIsReleased()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);

        using (UndoManager.RequestLock())
        {
            card.DefaultState.SetValue("X", 10f, "float");
            using (UndoManager.RequestLock())
            {
                card.DefaultState.SetValue("Y", 20f, "float");
            }
            UndoManager.CurrentElementHistory!.Actions.Count.ShouldBe(0, "the outer lock is still held");
        }

        UndoManager.CurrentElementHistory!.Actions.Count.ShouldBe(1);
        UndoManager.PerformUndo();
        ValueOf(card, "X").ShouldBeNull();
        ValueOf(card, "Y").ShouldBeNull();
    }

    [Fact]
    public void LocksReleasedInAnyOrder_RecordOneStep_WhenTheLastIsReleased()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);

        UndoLock first = UndoManager.RequestLock();
        UndoLock second = UndoManager.RequestLock();
        card.DefaultState.SetValue("X", 10f, "float");
        first.Dispose();
        UndoManager.CurrentElementHistory!.Actions.Count.ShouldBe(0, "the second lock is still held");
        second.Dispose();

        UndoManager.CurrentElementHistory!.Actions.Count.ShouldBe(1);
    }

    [Fact]
    public void RecordState_WhileALockIsHeld_KeepsTheBaselineTakenBeforeTheLock()
    {
        ComponentSave card = AddComponent("Card");
        card.DefaultState.SetValue("X", 1f, "float");
        Select(card);

        using (UndoManager.RequestLock())
        {
            card.DefaultState.SetValue("X", 10f, "float");
            // A selection event raised in the middle of an edit (the edit re-selects a state).
            UndoManager.RecordState();
            card.DefaultState.SetValue("X", 20f, "float");
        }

        UndoManager.PerformUndo();
        ValueOf(card, "X").ShouldBe(1f);
    }

    [Fact]
    public void ALockReleasedWithoutAChange_RecordsNothing()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);

        Edit(() => { });

        UndoManager.CurrentElementHistory!.Actions.Count.ShouldBe(0);
        UndoManager.CanUndo().ShouldBeFalse();
    }

    [Fact]
    public void ALockForAnotherElement_RequestedTwiceInOneEdit_KeepsTheBaselineFromTheFirstRequest()
    {
        ComponentSave card = AddComponent("Card");
        ComponentSave other = AddComponent("Other");
        other.DefaultState.SetValue("X", 1f, "float");
        Select(card);

        using (UndoManager.RequestLock(other))
        {
            other.DefaultState.SetValue("X", 10f, "float");
            // A nested step of the same operation asks again, after the first change.
            using (UndoManager.RequestLock(other))
            {
                other.DefaultState.SetValue("X", 20f, "float");
            }
        }

        Select(other);
        UndoManager.CurrentElementHistory!.Actions.Count.ShouldBe(1);
        UndoManager.PerformUndo();
        ValueOf(other, "X").ShouldBe(1f);
    }

    [Fact]
    public void LocksForTwoOtherElements_InOneEdit_RecordAStepInEachHistory()
    {
        ComponentSave card = AddComponent("Card");
        ComponentSave first = AddComponent("First");
        ComponentSave second = AddComponent("Second");
        Select(card);

        using (UndoManager.RequestLock(first))
        using (UndoManager.RequestLock(second))
        {
            first.DefaultState.SetValue("X", 10f, "float");
            second.DefaultState.SetValue("X", 20f, "float");
        }

        Select(first);
        UndoManager.PerformUndo();
        ValueOf(first, "X").ShouldBeNull();
        ValueOf(second, "X").ShouldBe(20f, "undoing First leaves Second alone");

        Select(second);
        UndoManager.PerformUndo();
        ValueOf(second, "X").ShouldBeNull();
    }

    [Fact]
    public void ALockForAnotherElement_ThatDoesNotChangeIt_RecordsNothingInItsHistory()
    {
        ComponentSave card = AddComponent("Card");
        ComponentSave other = AddComponent("Other");
        Select(card);

        using (UndoManager.RequestLock(other))
        {
            card.DefaultState.SetValue("X", 10f, "float");
        }

        UndoManager.CurrentElementHistory!.Actions.Count.ShouldBe(1, "the selected element changed");
        Select(other);
        UndoManager.CanUndo().ShouldBeFalse();
    }

    [Fact]
    public void ALockForAnotherElement_AlongsideAChangeToTheSelectedOne_RecordsInBothHistories()
    {
        ComponentSave card = AddComponent("Card");
        ComponentSave other = AddComponent("Other");
        Select(card);

        using (UndoManager.RequestLock(other))
        {
            card.DefaultState.SetValue("X", 10f, "float");
            other.DefaultState.SetValue("Y", 20f, "float");
        }

        UndoManager.PerformUndo();
        ValueOf(card, "X").ShouldBeNull();
        Select(other);
        UndoManager.PerformUndo();
        ValueOf(other, "Y").ShouldBeNull();
    }

    [Fact]
    public void ATargetedStep_RedoesAfterItIsUndone()
    {
        ComponentSave card = AddComponent("Card");
        ComponentSave other = AddComponent("Other");
        Select(card);

        using (UndoManager.RequestLock(other))
        {
            other.Instances.Add(new InstanceSave { Name = "Added", BaseType = "Sprite", ParentContainer = other });
        }

        Select(other);
        UndoManager.PerformUndo();
        other.Instances.ShouldBeEmpty();
        UndoManager.CanRedo().ShouldBeTrue();
        UndoManager.PerformRedo();
        other.Instances.Select(instance => instance.Name).ShouldBe(new[] { "Added" });
    }

    [Fact]
    public void Redo_PastTheEnd_ChangesNothing()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);
        Edit(() => card.DefaultState.SetValue("X", 10f, "float"));

        UndoManager.CanRedo().ShouldBeFalse();
        UndoManager.PerformRedo();

        ValueOf(card, "X").ShouldBe(10f);
        UndoManager.CurrentElementHistory!.UndoIndex.ShouldBe(0);
    }

    [Fact]
    public void SeveralSteps_UndoneAndRedoneInFull_EndWhereTheyStarted()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);
        Edit(() => card.DefaultState.SetValue("X", 10f, "float"));
        Edit(() => card.Instances.Add(new InstanceSave { Name = "Icon", BaseType = "Sprite", ParentContainer = card }));
        Edit(() => card.DefaultState.SetValue("Icon.Width", 30f, "float"));
        Edit(() => card.Behaviors.Add(new Gum.DataTypes.Behaviors.ElementBehaviorReference { BehaviorName = "Clickable" }));

        for (int i = 0; i < 4; i++) UndoManager.PerformUndo();
        ValueOf(card, "X").ShouldBeNull();
        card.Instances.ShouldBeEmpty();
        ValueOf(card, "Icon.Width").ShouldBeNull();
        card.Behaviors.ShouldBeEmpty();
        UndoManager.CanUndo().ShouldBeFalse();

        for (int i = 0; i < 4; i++) UndoManager.PerformRedo();
        ValueOf(card, "X").ShouldBe(10f);
        card.Instances.Select(instance => instance.Name).ShouldBe(new[] { "Icon" });
        ValueOf(card, "Icon.Width").ShouldBe(30f);
        card.Behaviors.Select(behavior => behavior.BehaviorName).ShouldBe(new[] { "Clickable" });
        UndoManager.CanRedo().ShouldBeFalse();
    }
}
