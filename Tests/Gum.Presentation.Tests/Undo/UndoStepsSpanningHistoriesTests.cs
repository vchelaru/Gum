using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Undo;
using Shouldly;
using System.Collections.Generic;

namespace Gum.Presentation.Tests.Undo;

/// <summary>
/// An edit whose changes are not all in the selected element (a project change, a change to another element, a
/// variable change on another element) is still one undo step that undoes and redoes every part of it.
/// </summary>
public class UndoStepsSpanningHistoriesTests : RealUndoManagerTestBase
{
    private readonly List<string> _calls = new List<string>();

    private void RecordProjectChange(string name) =>
        UndoManager.RecordProjectChange(() => _calls.Add("undo " + name), () => _calls.Add("redo " + name));

    [Fact]
    public void AProjectChange_WithNoElementChanged_IsUndoable()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);

        Edit(() => RecordProjectChange("A"));

        UndoManager.CanUndo().ShouldBeTrue();
        UndoManager.PerformUndo();
        _calls.ShouldBe(new[] { "undo A" });
    }

    [Fact]
    public void AProjectChange_AlongsideAChangeToAnotherElementOnly_UndoesWithThatChange()
    {
        ComponentSave card = AddComponent("Card");
        ComponentSave other = AddComponent("Other");
        Select(card);

        using (UndoManager.RequestLock(other))
        {
            other.DefaultState.SetValue("X", 10f, "float");
            RecordProjectChange("A");
        }

        Select(other);
        UndoManager.PerformUndo();
        ValueOf(other, "X").ShouldBeNull();
        _calls.ShouldBe(new[] { "undo A" });
    }

    [Fact]
    public void ACrossElementVariableChange_AlongsideAChangeToAnotherElementOnly_UndoesWithThatChange()
    {
        ComponentSave card = AddComponent("Card");
        ComponentSave other = AddComponent("Other");
        ScreenSave screen = AddScreen("Main");
        screen.Instances.Add(new InstanceSave { Name = "Item", BaseType = "Other", ParentContainer = screen });
        VariableSave removed = new VariableSave { Name = "Item.Caption", Type = "string", Value = "Hi", SetsValue = true };
        screen.DefaultState.Variables.Add(removed);
        Select(card);

        using (UndoManager.RequestLock(other))
        {
            other.DefaultState.SetValue("X", 10f, "float");
            CrossElementVariableChange change = CrossElementVariableChange.CaptureBefore(screen, screen.DefaultState, removed);
            screen.DefaultState.Variables.Remove(removed);
            UndoManager.RecordCrossElementVariableChanges(new[] { change });
        }

        Select(other);
        UndoManager.PerformUndo();
        ValueOf(other, "X").ShouldBeNull();
        screen.DefaultState.GetVariableSave("Item.Caption").ShouldNotBeNull();
    }
}
