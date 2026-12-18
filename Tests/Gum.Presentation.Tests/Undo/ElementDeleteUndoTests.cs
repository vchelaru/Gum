using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.Undo;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.Undo;

/// <summary>Deleting a screen or component through the Delete command is one undo step that undo and redo replay.</summary>
public class ElementDeleteUndoTests : DeleteUndoTestBase
{
    [Fact]
    public void Undo_RestoresTheSameComponentAtItsIndex_WithItsReferenceAndFavorite_AndSelectsIt()
    {
        AddComponent("A");
        ComponentSave card = AddComponent("Card");
        AddComponent("B");
        ElementReference cardReference = Project.ComponentReferences[1];
        Project.FavoriteComponents = new List<string> { "B", "Card" };
        Select(card);

        EditCommands.DeleteSelection();
        Project.Components.ShouldNotContain(card);
        Project.FavoriteComponents.ShouldBe(new[] { "B" });
        UndoManager.PerformUndo();

        Project.Components.Select(item => item.Name).ShouldBe(new[] { "A", "Card", "B" });
        Project.Components[1].ShouldBeSameAs(card);
        Project.ComponentReferences[1].ShouldBeSameAs(cardReference);
        Project.FavoriteComponents.ShouldBe(new[] { "B", "Card" });
        SelectedElement.ShouldBe(card);
        PluginNotifier.Verify(x => x.ElementAdd(card), Times.Once);
    }

    [Fact]
    public void Redo_DeletesTheComponentAgain_AndClearsTheSelection()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);
        EditCommands.DeleteSelection();
        UndoManager.PerformUndo();

        UndoManager.PerformRedo();

        Project.Components.ShouldBeEmpty();
        Project.ComponentReferences.ShouldBeEmpty();
        SelectedElement.ShouldBeNull();
        PluginNotifier.Verify(x => x.ElementDelete(card), Times.Exactly(2));
        UndoManager.PerformUndo();
        Project.Components.ShouldBe(new[] { card });
    }

    [Fact]
    public void DeletingAScreenAndAComponentTogether_IsOneStep_ThatUndoRestoresBoth()
    {
        ScreenSave main = AddScreen("Main");
        AddScreen("Other");
        ComponentSave card = AddComponent("Card");
        Select(main, card);

        EditCommands.DeleteSelection();

        StepCount.ShouldBe(1);
        UndoManager.History.Actions[0].Description.ShouldBe("Delete screen: Main\n    Delete component: Card");
        UndoManager.PerformUndo();
        Project.Screens.Select(item => item.Name).ShouldBe(new[] { "Main", "Other" });
        Project.ScreenReferences.Select(item => item.Name).ShouldBe(new[] { "Main", "Other" });
        Project.Components.ShouldBe(new[] { card });
        Project.ComponentReferences.Select(item => item.Name).ShouldBe(new[] { "Card" });
    }

    [Fact]
    public void Undo_ReachesTheDeletedElementsOlderSteps_AfterTheDeleteAndLaterEdits()
    {
        // Every step of the deleted element is older than the delete, so undo restores the same object before it
        // reaches them.
        ComponentSave card = AddComponent("Card");
        ComponentSave other = AddComponent("Other");
        Select(card);
        SetX(card, 1);
        EditCommands.DeleteSelection();
        Select(other);
        SetX(other, 2);

        UndoManager.PerformUndo();
        UndoManager.PerformUndo();
        Project.Components.ShouldContain(card);
        UndoManager.PerformUndo();

        ValueOf(card, "X").ShouldBeNull();
        ValueOf(other, "X").ShouldBeNull();
        SelectedElement.ShouldBe(card);
        UndoManager.PerformRedo();
        ValueOf(card, "X").ShouldBe(1f);
    }

    [Fact]
    public void ACancelledDelete_LeavesNoStep()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);
        ConfirmDelete = false;

        EditCommands.DeleteSelection();

        StepCount.ShouldBe(0);
        Project.Components.ShouldContain(card);
    }

    [Fact]
    public void AConfirmedDelete_RecyclesFilesInsideTheUndoableRecycleScope()
    {
        // The element file, its .ganx, its custom code and its .codsj are recycled by plugins reacting to the delete
        // (DeleteOptionsConfirmed and ElementDelete); inside the scope each recycle is a part of the delete's step.
        ComponentSave card = AddComponent("Card");
        Select(card);
        bool isScopeOpen = false;
        Mock<IDisposable> scope = new Mock<IDisposable>();
        scope.Setup(x => x.Dispose()).Callback(() => isScopeOpen = false);
        FileCommands.Setup(x => x.RecordRecyclesForUndo()).Returns(() =>
        {
            isScopeOpen = true;
            return scope.Object;
        });
        List<string> openAt = new List<string>();
        PluginNotifier.Setup(x => x.ElementDelete(card)).Callback(() => openAt.Add($"ElementDelete:{isScopeOpen}"));
        DeleteDialog.Setup(x => x.NotifyConfirmed(It.IsAny<Gum.Services.Dialogs.IDeleteDialogResult>(), It.IsAny<Array>()))
            .Callback(() => openAt.Add($"Confirmed:{isScopeOpen}"));

        EditCommands.DeleteSelection();

        openAt.ShouldBe(new[] { "ElementDelete:True", "Confirmed:True" });
        isScopeOpen.ShouldBeFalse();
    }
}
