using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Undo;
using ToolsUtilities;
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
    public void DeletingAStandardElement_DoesNothing_AndLeavesNoStep()
    {
        StandardElementSave text = new StandardElementSave { Name = "Text" };
        text.States.Add(new StateSave { Name = "Default", ParentContainer = text });
        Project.StandardElements.Add(text);
        Select(text);

        EditCommands.DeleteSelection();

        Project.StandardElements.ShouldContain(text);
        StepCount.ShouldBe(0);
    }

    [Fact]
    public void UndoRedoUndo_LeavesInstancesOfTheComponentAndElementsBasedOnIt_AsTheyWere()
    {
        ComponentSave card = AddComponent("Card");
        ComponentSave bigCard = AddComponent("BigCard");
        bigCard.BaseType = "Card";
        ScreenSave main = AddScreen("Main");
        main.Instances.Add(new InstanceSave { Name = "CardInstance", BaseType = "Card", ParentContainer = main });
        main.DefaultState.SetValue("CardInstance.X", 5f, "float");
        Select(card);

        EditCommands.DeleteSelection();
        UndoManager.PerformUndo();
        UndoManager.PerformRedo();
        UndoManager.PerformUndo();

        Project.Components.ShouldBe(new[] { card, bigCard });
        bigCard.BaseType.ShouldBe("Card");
        main.Instances.Single().BaseType.ShouldBe("Card");
        main.DefaultState.GetValue("CardInstance.X").ShouldBe(5f);
        UndoManager.History.UndoIndex.ShouldBe(-1);
        UndoManager.CanRedo().ShouldBeTrue();
    }

    [Fact]
    public void DeletingAComponentAndAnInstanceInAnotherScreen_IsOneStep_ThatUndoRestoresBoth()
    {
        ComponentSave card = AddComponent("Card");
        ScreenSave main = AddScreen("Main");
        InstanceSave label = new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = main };
        main.Instances.Add(label);
        Select(main);
        SelectTreeNodes(card, label);

        EditCommands.DeleteSelection();

        StepCount.ShouldBe(1);
        main.Instances.ShouldBeEmpty();
        UndoManager.PerformUndo();
        Project.Components.ShouldBe(new[] { card });
        main.Instances.Select(item => item.Name).ShouldBe(new[] { "Label" });
        UndoManager.History.Actions.Single().Description.ShouldContain("Delete component: Card");
        UndoManager.PerformRedo();
        Project.Components.ShouldBeEmpty();
        main.Instances.ShouldBeEmpty();
    }

    [Fact]
    public void Undo_AfterTheSameProjectIsReloaded_RestoresTheComponentIntoTheReloadedProject()
    {
        Project.FullFileName = "/game/Project.gumx";
        UndoManager.HandleProjectLoaded(Project);
        ComponentSave card = AddComponent("Card");
        AddComponent("Button");
        Select(card);
        EditCommands.DeleteSelection();

        GumProjectSave reloaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        reloaded.Components.Add(FileManager.CloneSaveObject(Project.Components.Single()));
        reloaded.ComponentReferences.Add(new ElementReference { Name = "Button", ElementType = ElementType.Component });
        Mocker.GetMock<Gum.Managers.IDeleteProjectProvider>().Setup(x => x.GumProjectSave).Returns(reloaded);
        ObjectFinder.Self.GumProjectSave = reloaded;
        UndoManager.HandleProjectLoaded(reloaded);
        UndoManager.PerformUndo();

        reloaded.Components.Select(item => item.Name).ShouldBe(new[] { "Card", "Button" });
        reloaded.ComponentReferences.Select(item => item.Name).ShouldBe(new[] { "Card", "Button" });
    }

    [Fact]
    public void Undo_ChangesNothing_AndSaysWhy_WhenAComponentWithTheDeletedNameWasAddedSince()
    {
        // A Card that came in outside the history (an import or a reload) sits after the delete in time.
        ComponentSave card = AddComponent("Card");
        Select(card);
        EditCommands.DeleteSelection();
        ComponentSave newCard = AddComponent("card");

        UndoManager.PerformUndo();

        Project.Components.ShouldBe(new[] { newCard });
        Project.ComponentReferences.Select(item => item.Name).ShouldBe(new[] { "card" });
        UndoManager.History.UndoIndex.ShouldBe(0);
        Mocker.GetMock<Gum.Commands.IGuiCommands>().Verify(x => x.PrintOutput(
            "Can't undo the delete: a component named card exists. Rename or delete it, then undo again."), Times.Once);
        PluginNotifier.Verify(x => x.ElementAdd(It.IsAny<ElementSave>()), Times.Never);
    }

    [Fact]
    public void Undo_ChangesNothing_WhenASameProjectReloadBroughtInAnElementWithTheDeletedName()
    {
        Project.FullFileName = "/game/Project.gumx";
        UndoManager.HandleProjectLoaded(Project);
        ComponentSave card = AddComponent("Card");
        Select(card);
        EditCommands.DeleteSelection();

        GumProjectSave reloaded = new GumProjectSave { FullFileName = "/game/Project.gumx" };
        ScreenSave otherCard = new ScreenSave { Name = "Card" };
        reloaded.Screens.Add(otherCard);
        Mocker.GetMock<IDeleteProjectProvider>().Setup(x => x.GumProjectSave).Returns(reloaded);
        ObjectFinder.Self.GumProjectSave = reloaded;
        UndoManager.HandleProjectLoaded(reloaded);
        UndoManager.PerformUndo();

        reloaded.Components.ShouldBeEmpty();
        reloaded.Screens.ShouldBe(new[] { otherCard });
        UndoManager.CanUndo().ShouldBeTrue();
    }

    [Fact]
    public void Redo_DeletesTheReloadedObjects_WhenASameProjectReloadLeftThemAsTheyWere()
    {
        Project.FullFileName = "/game/Project.gumx";
        UndoManager.HandleProjectLoaded(Project);
        ComponentSave card = AddComponent("Card");
        BehaviorSave clickable = AddBehavior("Clickable");
        Select(card);
        EditCommands.DeleteSelection();
        Select(clickable);
        EditCommands.DeleteSelection();
        UndoManager.PerformUndo();
        UndoManager.PerformUndo();

        GumProjectSave reloaded = ReloadProject();
        UndoManager.PerformRedo();
        reloaded.Components.ShouldBeEmpty();
        UndoManager.PerformRedo();
        reloaded.Behaviors.ShouldBeEmpty();
        UndoManager.PerformUndo();
        UndoManager.PerformUndo();

        reloaded.Components.ShouldHaveSingleItem().Name.ShouldBe("Card");
        reloaded.Behaviors.ShouldHaveSingleItem().Name.ShouldBe("Clickable");
    }

    [Fact]
    public void Redo_ChangesNothing_AndSaysWhy_WhenTheReloadedComponentHasOtherContents()
    {
        Project.FullFileName = "/game/Project.gumx";
        UndoManager.HandleProjectLoaded(Project);
        ComponentSave card = AddComponent("Card");
        Select(card);
        EditCommands.DeleteSelection();
        UndoManager.PerformUndo();

        GumProjectSave reloaded = ReloadProject(copy => copy.Components.Single().BaseType = "Sprite");
        UndoManager.PerformRedo();

        reloaded.Components.ShouldHaveSingleItem().BaseType.ShouldBe("Sprite");
        UndoManager.CanRedo().ShouldBeTrue();
        Mocker.GetMock<Gum.Commands.IGuiCommands>().Verify(x => x.PrintOutput(
            "Can't redo the delete: Card is no longer the one in the project. Delete it again instead."), Times.Once);
    }

    [Fact]
    public void Undo_AfterAReload_RestoresTheDeletedComponent_ThenUndoesItsOlderEdit()
    {
        Project.FullFileName = "/game/Project.gumx";
        UndoManager.HandleProjectLoaded(Project);
        ComponentSave card = AddComponent("Card");
        Select(card);
        SetX(card, 1);
        EditCommands.DeleteSelection();

        GumProjectSave reloaded = ReloadProject();
        UndoManager.PerformUndo();
        ValueOf(reloaded.Components.ShouldHaveSingleItem(), "X").ShouldBe(1f);
        UndoManager.PerformUndo();

        ValueOf(reloaded.Components.ShouldHaveSingleItem(), "X").ShouldBeNull();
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
