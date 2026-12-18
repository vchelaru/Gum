using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Plugins.Undos;
using Gum.Undo;
using Moq;
using Shouldly;
using System.Linq;
using ToolsUtilities;

namespace Gum.Presentation.Tests.Undo;

/// <summary>
/// The project has one undo history: undo and redo take the newest step whatever is selected, selecting its target
/// first; a new step drops the redo tail; deleting an element drops its steps.
/// </summary>
public class OneHistoryTests : RealUndoManagerTestBase
{
    private void SetX(ComponentSave component, float value) =>
        Edit(() => component.DefaultState.SetValue("X", value, "float"));

    [Fact]
    public void Undo_TakesTheNewestStep_OfAnotherElement_AndSelectsIt()
    {
        ComponentSave a = AddComponent("A");
        ComponentSave b = AddComponent("B");
        Select(a);
        SetX(a, 1);
        Select(b);
        SetX(b, 2);
        Select(a);

        UndoManager.PerformUndo();

        ValueOf(b, "X").ShouldBeNull();
        ValueOf(a, "X").ShouldBe(1f);
        SelectedState.VerifySet(x => x.SelectedElement = b, Times.Once);
    }

    [Fact]
    public void Undo_OfABehaviorStep_SelectsTheBehavior()
    {
        ComponentSave card = AddComponent("Card");
        BehaviorSave behavior = new BehaviorSave { Name = "Clickable" };
        Project.Behaviors.Add(behavior);
        Select(behavior);
        Edit(() => behavior.Categories.Add(new StateSaveCategory { Name = "Shown" }));
        Select(card);

        UndoManager.PerformUndo();

        behavior.Categories.ShouldBeEmpty();
        SelectedState.VerifySet(x => x.SelectedBehavior = behavior, Times.Once);
    }

    [Fact]
    public void Undo_OfAProjectOnlyStep_LeavesTheSelectionAlone()
    {
        ComponentSave card = AddComponent("Card");
        int undone = 0;
        Select(card);
        Edit(() => UndoManager.RecordProjectChange(() => undone++, () => { }));

        UndoManager.PerformUndo();

        undone.ShouldBe(1);
        SelectedState.VerifySet(x => x.SelectedElement = It.IsAny<ElementSave?>(), Times.Never);
        SelectedState.VerifySet(x => x.SelectedBehavior = It.IsAny<BehaviorSave?>(), Times.Never);
    }

    [Fact]
    public void Redo_TakesTheOldestUndoneStep_AcrossElements()
    {
        ComponentSave a = AddComponent("A");
        ComponentSave b = AddComponent("B");
        Select(a);
        SetX(a, 1);
        Select(b);
        SetX(b, 2);
        UndoManager.PerformUndo();
        UndoManager.PerformUndo();

        UndoManager.PerformRedo();

        ValueOf(a, "X").ShouldBe(1f);
        ValueOf(b, "X").ShouldBeNull();
        UndoManager.PerformRedo();
        ValueOf(b, "X").ShouldBe(2f);
    }

    [Fact]
    public void ANewStep_OnAnyElement_DropsTheRedoTail()
    {
        ComponentSave a = AddComponent("A");
        ComponentSave b = AddComponent("B");
        Select(a);
        SetX(a, 1);
        Select(b);
        SetX(b, 2);
        UndoManager.PerformUndo();

        Select(a);
        SetX(a, 3);

        UndoManager.CanRedo().ShouldBeFalse();
        StepCount.ShouldBe(2);
    }

    [Fact]
    public void DeletingAnElement_DropsItsSteps_AndKeepsThePositionOfTheRest()
    {
        ComponentSave a = AddComponent("A");
        ComponentSave b = AddComponent("B");
        Select(a);
        SetX(a, 1);
        Select(b);
        SetX(b, 2);
        Select(a);
        SetX(a, 3);
        UndoManager.PerformUndo();

        UndoManager.DiscardHistory(b);

        UndoManager.History.Actions.Select(step => step.Element).ShouldBe(new ElementSave[] { a, a });
        UndoManager.History.UndoIndex.ShouldBe(0);
        UndoManager.PerformRedo();
        ValueOf(a, "X").ShouldBe(3f);
    }

    [Fact]
    public void DeletingAnElement_ThatIsAPartOfAStep_DropsOnlyThatPart()
    {
        ComponentSave card = AddComponent("Card");
        ComponentSave other = AddComponent("Other");
        Select(card);
        using (UndoManager.RequestLock(other))
        {
            card.DefaultState.SetValue("X", 1f, "float");
            other.DefaultState.SetValue("X", 2f, "float");
        }

        UndoManager.DiscardHistory(other);

        HistoryAction step = UndoManager.History.Actions.Single();
        step.Element.ShouldBe(card);
        step.Parts.ShouldBeNull();
    }

    [Fact]
    public void EditUndoAndRedo_WhileAnEditHoldsALock_DoNothing()
    {
        // A drop holds its lock while it shows a message (DragDropManager), and the macOS menu bar's Edit > Undo stays
        // clickable while that message is open.
        ComponentSave a = AddComponent("A");
        Select(a);
        SetX(a, 1);
        SetX(a, 2);
        UndoManager.PerformUndo();
        UndoContext editMenu = new UndoContext(UndoManager);

        using (UndoManager.RequestLock())
        {
            editMenu.PerformUndo();
            ValueOf(a, "X").ShouldBe(1f);
            editMenu.PerformRedo();
            ValueOf(a, "X").ShouldBe(1f);
        }

        UndoManager.History.UndoIndex.ShouldBe(0);
        StepCount.ShouldBe(2);
    }

    [Fact]
    public void DeletingAStepsPrimaryTarget_KeepsTheStepForItsOtherParts()
    {
        ComponentSave a = AddComponent("A");
        ComponentSave b = AddComponent("B");
        int undone = 0;
        Select(a);
        using (UndoManager.RequestLock(b))
        {
            a.DefaultState.SetValue("X", 1f, "float");
            b.DefaultState.SetValue("X", 2f, "float");
            UndoManager.RecordProjectChange(() => undone++, () => { });
        }

        UndoManager.DiscardHistory(a);

        HistoryAction step = UndoManager.History.Actions.Single();
        step.Element.ShouldBe(b);
        UndoManager.PerformUndo();
        ValueOf(b, "X").ShouldBeNull();
        undone.ShouldBe(1);
    }

    [Fact]
    public void DeletingAStepsOnlyElement_LeavesAProjectOnlyStep_WhenItHasProjectChanges()
    {
        ComponentSave a = AddComponent("A");
        int undone = 0;
        Select(a);
        Edit(() =>
        {
            a.DefaultState.SetValue("X", 1f, "float");
            UndoManager.RecordProjectChange(() => undone++, () => { });
        });

        UndoManager.DiscardHistory(a);

        HistoryAction step = UndoManager.History.Actions.Single();
        step.Element.ShouldBeNull();
        step.Description.ShouldBe("Modify project");
        UndoManager.PerformUndo();
        undone.ShouldBe(1);
    }

    [Fact]
    public void ReloadingTheSameFile_KeepsTheStepsOfUnchangedElements_InOrder_AndDropsTheChangedOnes()
    {
        Project.FullFileName = "/game/Project.gumx";
        ComponentSave a = AddComponent("A");
        ComponentSave b = AddComponent("B");
        UndoManager.HandleProjectLoaded(Project);
        Select(a);
        SetX(a, 1);
        Select(b);
        SetX(b, 2);
        Select(a);
        SetX(a, 3);

        GumProjectSave reloaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        ComponentSave reloadedA = FileManager.CloneSaveObject(a);
        ComponentSave changedB = FileManager.CloneSaveObject(b);
        changedB.DefaultState.SetValue("X", 99f, "float");
        reloaded.Components.Add(reloadedA);
        reloaded.Components.Add(changedB);
        UndoManager.HandleProjectLoaded(reloaded);

        UndoManager.History.Actions.Select(step => step.Element).ShouldBe(new ElementSave[] { reloadedA, reloadedA });
        UndoManager.PerformUndo();
        ValueOf(reloadedA, "X").ShouldBe(1f);
    }

    [Fact]
    public void AnElementStep_OlderThanABehaviorRename_UndoesAndRedoesWithTheNameItHad()
    {
        // Undoing the older step needs the rename undone first, and that puts the old name back on the element's
        // reference; recording anything after the undo drops both from the redo tail. So the older step's snapshot never
        // needs the new name written into it.
        ComponentSave card = AddComponent("Card");
        BehaviorSave behavior = new BehaviorSave { Name = "Old" };
        Project.Behaviors.Add(behavior);
        // What BehaviorRenamer does: the behavior and every element reference to it.
        void Rename(BehaviorSave target, string newName)
        {
            foreach (ElementBehaviorReference reference in card.Behaviors.Where(item => item.BehaviorName == target.Name))
            {
                reference.BehaviorName = newName;
            }
            target.Name = newName;
        }
        RenameLogic.Setup(x => x.RenameBehavior(behavior, It.IsAny<string>())).Callback<BehaviorSave, string>(Rename);
        UndosViewModel history = new UndosViewModel(SelectedState.Object, UndoManager, new UndoContext(UndoManager));
        Select(card);
        Edit(() => card.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Old" }));
        Select(behavior);
        Edit(() => Rename(behavior, "New"));

        history.HistoryItems.Select(item => item.Text).ShouldBe(new[]
        {
            "Card: Add behaviors: Old",
            "New: Rename behavior: \"Old\" to \"New\"",
        });

        UndoManager.PerformUndo();
        UndoManager.PerformUndo();
        card.Behaviors.ShouldBeEmpty();
        behavior.Name.ShouldBe("Old");

        UndoManager.PerformRedo();
        card.Behaviors.Single().BehaviorName.ShouldBe("Old");
        UndoManager.PerformRedo();
        card.Behaviors.Single().BehaviorName.ShouldBe("New");
        behavior.Name.ShouldBe("New");
    }

    [Fact]
    public void HistoryRows_NameEachStepsTarget_AndEachPart()
    {
        ComponentSave card = AddComponent("Card");
        ComponentSave other = AddComponent("Other");
        UndosViewModel history = new UndosViewModel(SelectedState.Object, UndoManager, new UndoContext(UndoManager));
        Select(card);
        SetX(card, 10);
        using (UndoManager.RequestLock(other))
        {
            card.DefaultState.SetValue("Y", 5f, "float");
            other.DefaultState.SetValue("Y", 6f, "float");
        }
        Edit(() => UndoManager.RecordProjectChange(() => { }, () => { }));

        history.HistoryItems.Select(item => item.Text).ShouldBe(new[]
        {
            "Card: Variables in Default: X=10",
            "Card: Variables in Default: Y=5\n    Other: Variables in Default: Y=6",
            "Project: Modify project",
        });
    }
}
