using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Undo;
using Shouldly;
using System.Collections.Generic;

namespace Gum.Presentation.Tests.Undo;

/// <summary>
/// <see cref="UndoManager.RecordProjectChange"/>: a change to the project made under the held lock undoes and
/// redoes as part of the step recorded when the lock is released.
/// </summary>
public class ProjectChangeUndoTests : RealUndoManagerTestBase
{
    private readonly List<string> _calls = new List<string>();

    private void RecordProjectChange(string name) =>
        UndoManager.RecordProjectChange(() => _calls.Add("undo " + name), () => _calls.Add("redo " + name));

    [Fact]
    public void Undo_RunsTheUndoActionOnce_AndRedoRunsTheRedoActionOnce()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);
        Edit(() =>
        {
            card.DefaultState.SetValue("X", 10f, "float");
            RecordProjectChange("A");
        });

        UndoManager.PerformUndo();
        _calls.ShouldBe(new[] { "undo A" });
        UndoManager.PerformRedo();
        _calls.ShouldBe(new[] { "undo A", "redo A" });
    }

    [Fact]
    public void SeveralChangesInOneStep_UndoInReverseOrder_AndRedoInOrder()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);
        Edit(() =>
        {
            card.DefaultState.SetValue("X", 10f, "float");
            RecordProjectChange("A");
            RecordProjectChange("B");
        });

        UndoManager.PerformUndo();
        UndoManager.PerformRedo();

        _calls.ShouldBe(new[] { "undo B", "undo A", "redo A", "redo B" });
    }

    [Fact]
    public void AChangeRecordedWithoutALock_IsIgnored()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);
        RecordProjectChange("A");
        Edit(() => card.DefaultState.SetValue("X", 10f, "float"));

        UndoManager.PerformUndo();

        _calls.ShouldBeEmpty();
    }

    [Fact]
    public void EachStepReplaysOnlyItsOwnChanges_InHistoryOrder()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);
        Edit(() =>
        {
            card.DefaultState.SetValue("X", 10f, "float");
            RecordProjectChange("A");
        });
        Edit(() =>
        {
            card.DefaultState.SetValue("Y", 20f, "float");
            RecordProjectChange("B");
        });

        UndoManager.PerformUndo();
        _calls.ShouldBe(new[] { "undo B" });
        UndoManager.PerformUndo();
        UndoManager.PerformRedo();
        UndoManager.PerformRedo();

        _calls.ShouldBe(new[] { "undo B", "undo A", "redo A", "redo B" });
    }

    [Fact]
    public void AStepWithAProjectChangeAndACrossElementChange_ReplaysBoth()
    {
        ComponentSave card = AddComponent("Card");
        ScreenSave screen = AddScreen("Main");
        screen.Instances.Add(new InstanceSave { Name = "Item", BaseType = "Card", ParentContainer = screen });
        VariableSave removed = new VariableSave { Name = "Item.Caption", Type = "string", Value = "Hi", SetsValue = true };
        screen.DefaultState.Variables.Add(removed);
        Select(card);

        Edit(() =>
        {
            card.DefaultState.SetValue("X", 10f, "float");
            CrossElementVariableChange change = CrossElementVariableChange.CaptureBefore(screen, screen.DefaultState, removed);
            screen.DefaultState.Variables.Remove(removed);
            UndoManager.RecordCrossElementVariableChanges(new[] { change });
            RecordProjectChange("A");
        });

        UndoManager.PerformUndo();
        _calls.ShouldBe(new[] { "undo A" });
        screen.DefaultState.GetVariableSave("Item.Caption").ShouldNotBeNull();

        UndoManager.PerformRedo();
        _calls.ShouldBe(new[] { "undo A", "redo A" });
        screen.DefaultState.GetVariableSave("Item.Caption").ShouldBeNull();
    }
}
