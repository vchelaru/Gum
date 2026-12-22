using CommunityToolkit.Mvvm.Messaging;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Undo;
using Moq;
using Shouldly;
using System;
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

    [Fact]
    public void AChangeToTheSelectedElement_NamedInTheLock_RecordsWhenTheSelectionMovesBeforeRelease()
    {
        ComponentSave card = AddComponent("Card");
        ComponentSave other = AddComponent("Other");
        Select(card);

        using (UndoManager.RequestLock(card))
        {
            card.GetDefaultStateOrThrow().SetValue("X", 10f, "float");
            Select(other);
        }

        UndoManager.PerformUndo();
        ValueOf(card, "X").ShouldBeNull();
    }

    [Fact]
    public void AnElementNamedInALockDuringAnUndo_IsNotPartOfTheNextStep()
    {
        ComponentSave card = AddComponent("Card");
        ComponentSave other = AddComponent("Other");
        card.Instances.Add(new InstanceSave { Name = "Item", BaseType = "Container", ParentContainer = card });
        PluginNotifier.Setup(x => x.InstanceAdd(card, It.IsAny<InstanceSave>()))
            .Callback(() => UndoManager.RequestLock(other).Dispose());
        Select(card);
        Edit(() => card.Instances.Clear());
        UndoManager.PerformUndo();
        PluginNotifier.Verify(x => x.InstanceAdd(card, It.IsAny<InstanceSave>()), Times.Once);

        Edit(() =>
        {
            card.GetDefaultStateOrThrow().SetValue("X", 10f, "float");
            other.GetDefaultStateOrThrow().SetValue("X", 10f, "float");
        });

        UndoManager.History.Actions[^1].Parts.ShouldBeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStepWithManyParts_SavesTheProjectAndRefreshesTheToolOnce_AfterEveryPartIsRestored(bool isUndo)
    {
        ComponentSave card = AddComponent("Card");
        ComponentSave first = AddComponent("First");
        ComponentSave second = AddComponent("Second");
        BehaviorSave behavior = new BehaviorSave { Name = "Clickable" };
        ComponentSave[] changed = new[] { card, first, second };
        Select(card);
        using (UndoManager.RequestLock(first))
        using (UndoManager.RequestLock(second))
        {
            UndoManager.RecordBehaviorState(behavior);
            foreach (ComponentSave component in changed)
            {
                component.GetDefaultStateOrThrow().SetValue("X", 10f, "float");
            }
            behavior.Categories.Add(new StateSaveCategory { Name = "Look" });
        }
        StepCount.ShouldBe(1);
        if (!isUndo)
        {
            UndoManager.PerformUndo();
        }
        FileCommands.Invocations.Clear();
        float? expected = isUndo ? null : 10f;
        int afterUndoCount = 0;
        int undosChangedCount = 0;
        Messenger.Register<AfterUndoMessage>(this, (_, _) =>
        {
            afterUndoCount++;
            changed.ShouldAllBe(component => ValueOf(component, "X") == expected);
            behavior.Categories.Count.ShouldBe(isUndo ? 0 : 1);
        });
        UndoManager.UndosChanged += (_, _) => undosChangedCount++;

        if (isUndo)
        {
            UndoManager.PerformUndo();
        }
        else
        {
            UndoManager.PerformRedo();
        }

        afterUndoCount.ShouldBe(1);
        undosChangedCount.ShouldBe(1);
        FileCommands.Verify(x => x.TryAutoSaveProject(It.IsAny<bool>()), Times.Once);
        foreach (ComponentSave component in changed)
        {
            FileCommands.Verify(x => x.TryAutoSaveElement(component), Times.Once);
        }
        FileCommands.Verify(x => x.TryAutoSaveBehavior(behavior), Times.Once);
    }

    // Code generation waits for the second message: plugins still add and remove inherited instances after AfterUndo.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AStep_IsAnnouncedBeforeItsFirstChange_AndAfterPluginsReactedToItsInstances(bool isUndo)
    {
        ComponentSave card = AddComponent("Card");
        ScreenSave screen = AddScreen("Main");
        VariableSave removed = new VariableSave { Name = "Item.Caption", Type = "string", Value = "Hi", SetsValue = true };
        screen.GetDefaultStateOrThrow().Variables.Add(removed);
        Select(card);
        using (UndoManager.RequestLock())
        {
            card.Instances.Add(new InstanceSave { Name = "Added", BaseType = "Container", ParentContainer = card });
            CrossElementVariableChange change = CrossElementVariableChange.CaptureBefore(screen, screen.GetDefaultStateOrThrow(), removed);
            screen.GetDefaultStateOrThrow().Variables.Remove(removed);
            UndoManager.RecordCrossElementVariableChanges(new[] { change });
        }
        if (!isUndo)
        {
            UndoManager.PerformUndo();
        }
        PluginNotifier.Setup(x => x.InstanceAdd(card, It.IsAny<InstanceSave>())).Callback(() => _calls.Add("instances"));
        PluginNotifier.Setup(x => x.InstancesDelete(card, It.Is<InstanceSave[]>(items => items.Length > 0))).Callback(() => _calls.Add("instances"));
        Messenger.Register<UndoStepRestoringMessage>(this, (_, _) => _calls.Add("restoring " + card.Instances.Count));
        Messenger.Register<AfterUndoMessage>(this, (_, _) => _calls.Add("after undo"));
        IReadOnlyCollection<ElementSave>? elements = null;
        Messenger.Register<UndoStepRestoredMessage>(this, (_, message) =>
        {
            _calls.Add("restored " + card.Instances.Count);
            elements = message.Elements;
        });

        if (isUndo)
        {
            UndoManager.PerformUndo();
        }
        else
        {
            UndoManager.PerformRedo();
        }

        _calls.ShouldBe(isUndo
            ? new[] { "restoring 1", "after undo", "instances", "restored 0" }
            : new[] { "restoring 0", "after undo", "instances", "restored 1" });
        elements.ShouldNotBeNull().ShouldBe(new ElementSave[] { card, screen }, ignoreOrder: true);
    }

    [Fact]
    public void AStepWhosePluginReactionThrows_IsStillAnnouncedAsOver()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);
        Edit(() => card.Instances.Add(new InstanceSave { Name = "Added", BaseType = "Container", ParentContainer = card }));
        PluginNotifier.Setup(x => x.InstancesDelete(card, It.IsAny<InstanceSave[]>())).Throws(new InvalidOperationException("plugin"));
        Messenger.Register<UndoStepRestoredMessage>(this, (_, _) => _calls.Add("restored"));

        Should.Throw<InvalidOperationException>(() => UndoManager.PerformUndo());

        _calls.ShouldBe(new[] { "restored" });
    }
}
