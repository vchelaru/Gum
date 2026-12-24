using System;
using System.Collections.Generic;
using System.Linq;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.Services.Dialogs;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Undo;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.Undo;

/// <summary>
/// Adding or duplicating a screen, component or behavior through its command is one undo step: undo deletes what the
/// add made, redo puts the same object back.
/// </summary>
public class ElementAddUndoTests : DeleteUndoTestBase
{
    private readonly ProjectCommands _projectCommands;
    private readonly EditCommands _editCommands;
    private string? _nameTyped;

    public ElementAddUndoTests()
    {
        Mocker.Use<IElementCreationLogic>(new ElementCreationLogic());
        Mocker.GetMock<IProjectManager>().Setup(x => x.GumProjectSave).Returns(Project);
        Mocker.GetMock<IProjectState>().Setup(x => x.GumProjectSave).Returns(Project);
        Mocker.GetMock<ISelectedState>().SetupSet(x => x.SelectedComponent = It.IsAny<ComponentSave?>())
            .Callback<ComponentSave?>(component => Select(component == null ? Array.Empty<ElementSave>() : new ElementSave[] { component }));
        Mocker.GetMock<IDialogService>()
            .Setup(x => x.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>()))
            .Returns(() => _nameTyped);

        _projectCommands = Mocker.CreateInstance<ProjectCommands>();
        Mocker.Use(_projectCommands);
        _editCommands = Mocker.CreateInstance<EditCommands>();
    }

    private ComponentSave AddComponentThroughCommand(string name)
    {
        ComponentSave component = new ComponentSave();
        _projectCommands.PrepareNewComponentSave(component, name);
        _projectCommands.AddComponent(component);
        return component;
    }

    [Fact]
    public void AddComponent_IsOneStep_ThatUndoRemovesAndRedoPutsTheSameComponentBackSelected()
    {
        ComponentSave first = AddComponent("A");
        ComponentSave last = AddComponent("Zed");
        Select(last);

        ComponentSave card = AddComponentThroughCommand("Card");

        HistoryAction step = UndoManager.History.Actions.ShouldHaveSingleItem();
        new Gum.Plugins.InternalPlugins.Undos.UndoItemViewModel { Target = step.TargetName, Display = step.DisplayDescription }.Text
            .ShouldBe("Project: Add component: Card");
        SelectedElement.ShouldBe(card);
        UndoManager.PerformUndo();
        Project.Components.ShouldBe(new[] { first, last });
        Project.ComponentReferences.Select(item => item.Name).ShouldBe(new[] { "A", "Zed" });
        SelectedElement.ShouldBe(last);
        PluginNotifier.Verify(x => x.ElementDelete(card), Times.Once);
        UndoManager.PerformRedo();
        Project.Components.ShouldBe(new[] { first, card, last });
        Project.ComponentReferences.Select(item => item.Name).ShouldBe(new[] { "A", "Card", "Zed" });
        SelectedElement.ShouldBe(card);
        PluginNotifier.Verify(x => x.ElementAdd(card), Times.Once);
        UndoManager.PerformUndo();
        Project.Components.ShouldBe(new[] { first, last });
    }

    [Fact]
    public void AddScreen_IsOneStep_ThatUndoRemovesWithNothingSelected_AndRedoSelects()
    {
        ScreenSave main = new ScreenSave { Name = "Main" };

        _projectCommands.AddScreen(main);

        UndoManager.History.Actions.ShouldHaveSingleItem().Description.ShouldBe("Add screen: Main");
        UndoManager.PerformUndo();
        Project.Screens.ShouldBeEmpty();
        Project.ScreenReferences.ShouldBeEmpty();
        SelectedElement.ShouldBeNull();
        UndoManager.PerformRedo();
        Project.Screens.ShouldBe(new[] { main });
        Project.ScreenReferences.Select(item => item.Name).ShouldBe(new[] { "Main" });
        SelectedElement.ShouldBe(main);
    }

    [Fact]
    public void AddBehavior_IsOneStep_ThatUndoRemovesAndRedoPutsTheSameBehaviorBackSelected()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);
        _nameTyped = "Clickable";

        _editCommands.AddBehavior();

        BehaviorSave clickable = Project.Behaviors.ShouldHaveSingleItem();
        UndoManager.History.Actions.ShouldHaveSingleItem().Description.ShouldBe("Add behavior: Clickable");
        UndoManager.PerformUndo();
        Project.Behaviors.ShouldBeEmpty();
        Project.BehaviorReferences.ShouldBeEmpty();
        SelectedElement.ShouldBe(card);
        PluginNotifier.Verify(x => x.BehaviorDeleted(clickable), Times.Once);
        UndoManager.PerformRedo();
        Project.Behaviors.ShouldBe(new[] { clickable });
        Project.BehaviorReferences.Select(item => item.Name).ShouldBe(new[] { "Clickable" });
        SelectedBehavior.ShouldBe(clickable);
        PluginNotifier.Verify(x => x.BehaviorCreated(clickable), Times.Once);
    }

    [Fact]
    public void DuplicateComponent_IsOneStep_ThatUndoRemovesTheCopyAndSelectsTheSource_AndRedoPutsTheCopyBack()
    {
        ComponentSave card = AddComponent("Card");
        card.Instances.Add(new InstanceSave { Name = "Title", BaseType = "Text", ParentContainer = card });
        Select(card);
        _nameTyped = "CardCopy";

        _editCommands.DuplicateSelectedElement();

        ComponentSave copy = Project.Components.Single(item => item.Name == "CardCopy");
        copy.Instances.ShouldHaveSingleItem().Name.ShouldBe("Title");
        UndoManager.History.Actions.ShouldHaveSingleItem().Description.ShouldBe("Duplicate component: CardCopy");
        UndoManager.PerformUndo();
        Project.Components.ShouldBe(new[] { card });
        SelectedElement.ShouldBe(card);
        UndoManager.PerformRedo();
        Project.Components.ShouldBe(new[] { card, copy });
        SelectedElement.ShouldBe(copy);
    }

    [Fact]
    public void DuplicateScreen_IsOneStep_NamedForTheDuplicate()
    {
        ScreenSave main = AddScreen("Main");
        Select(main);
        _nameTyped = "MainCopy";

        _editCommands.DuplicateSelectedElement();

        ScreenSave copy = Project.Screens.Single(item => item.Name == "MainCopy");
        UndoManager.History.Actions.ShouldHaveSingleItem().Description.ShouldBe("Duplicate screen: MainCopy");
        UndoManager.PerformUndo();
        Project.Screens.ShouldBe(new[] { main });
        SelectedElement.ShouldBe(main);
        UndoManager.PerformRedo();
        Project.Screens.ShouldBe(new[] { main, copy });
    }

    [Fact]
    public void CancelledAddBehaviorAndDuplicate_LeaveNoStep()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);
        _nameTyped = null;

        _editCommands.AddBehavior();
        _editCommands.DuplicateSelectedElement();

        StepCount.ShouldBe(0);
        Project.Behaviors.ShouldBeEmpty();
        Project.Components.ShouldBe(new[] { card });
    }

    [Fact]
    public void AnEditAfterTheAdd_IsUndoneFirst_AndRedoneAfterTheAdd()
    {
        ComponentSave card = AddComponentThroughCommand("Card");
        SetX(card, 1);

        UndoManager.PerformUndo();
        ValueOf(card, "X").ShouldBeNull();
        Project.Components.ShouldBe(new[] { card });
        UndoManager.PerformUndo();
        Project.Components.ShouldBeEmpty();
        UndoManager.PerformRedo();
        Project.Components.ShouldBe(new[] { card });
        ValueOf(card, "X").ShouldBeNull();
        UndoManager.PerformRedo();

        ValueOf(card, "X").ShouldBe(1f);
        UndoManager.CanRedo().ShouldBeFalse();
    }

    [Fact]
    public void UndoRecyclesThroughTheDeleteOptions_AndRedoWritesTheFilesBackBeforeElementAdd()
    {
        List<string> log = new List<string>();
        bool isCollecting = false;
        FileCommands.Setup(x => x.CollectRecycles(It.IsAny<ICollection<ProjectUndoChange>>(), It.IsAny<Func<ToolsUtilities.FilePath, bool>>()))
            .Returns<ICollection<ProjectUndoChange>, Func<ToolsUtilities.FilePath, bool>>((recycled, _) =>
            {
                isCollecting = true;
                recycled.Add(new ProjectUndoChange(() => log.Add("restore Card.gucx"), () => { }));
                return new UndoLock(() => isCollecting = false);
            });
        PluginNotifier.Setup(x => x.ShowDeleteOptions(It.IsAny<DeleteOptionsDialogViewModel>(), It.IsAny<Array>()))
            .Callback<DeleteOptionsDialogViewModel, Array>((_, objects) => log.Add($"options {((ElementSave)objects.GetValue(0)!).Name} {isCollecting}"));
        PluginNotifier.Setup(x => x.ElementDelete(It.IsAny<ElementSave>())).Callback(() => log.Add($"ElementDelete {isCollecting}"));
        PluginNotifier.Setup(x => x.ConfirmDeleteOptions(It.IsAny<DeleteOptionsDialogViewModel>(), It.IsAny<Array>()))
            .Callback(() => log.Add($"confirm {isCollecting}"));
        PluginNotifier.Setup(x => x.ElementAdd(It.IsAny<ElementSave>())).Callback(() => log.Add("ElementAdd"));
        AddComponentThroughCommand("Card");

        UndoManager.PerformUndo();
        UndoManager.PerformRedo();

        log.ShouldBe(new[] { "options Card True", "ElementDelete True", "confirm True", "restore Card.gucx", "ElementAdd" });
    }

    [Fact]
    public void Redo_ChangesNothing_AndSaysWhy_WhenTheNameWasTakenSinceTheUndo()
    {
        AddComponentThroughCommand("Card");
        UndoManager.PerformUndo();
        // A same-project reload or an import brought in another Card, which is not a step.
        ComponentSave other = AddComponent("card");

        UndoManager.PerformRedo();

        Project.Components.ShouldBe(new[] { other });
        UndoManager.History.UndoIndex.ShouldBe(-1);
        Mocker.GetMock<IGuiCommands>().Verify(x => x.PrintOutput(
            "Can't redo the add: a component named card exists. Rename or delete it, then redo again."), Times.Once);
    }

    [Fact]
    public void Undo_ChangesNothing_AndSaysWhy_WhenAReloadReplacedTheAddedComponent()
    {
        ComponentSave card = AddComponentThroughCommand("Card");
        Project.Components.Remove(card);
        ComponentSave reloaded = AddComponent("Card");

        UndoManager.PerformUndo();

        Project.Components.ShouldBe(new[] { reloaded });
        UndoManager.History.UndoIndex.ShouldBe(0);
        Mocker.GetMock<IGuiCommands>().Verify(x => x.PrintOutput(
            "Can't undo the add: Card is no longer the one in the project. Delete it instead."), Times.Once);
    }

    [Fact]
    public void UndoRedoUndo_OfAComponentInAFolderWithABaseType_KeepsItsNameBaseTypeAndIndex()
    {
        ComponentSave button = AddComponent("Button");
        ComponentSave zed = AddComponent("Zed");
        ComponentSave card = new ComponentSave();
        _projectCommands.PrepareNewComponentSave(card, "Controls/Card", "Button");
        _projectCommands.AddComponent(card);

        UndoManager.PerformUndo();
        UndoManager.PerformRedo();
        Project.Components.ShouldBe(new[] { button, card, zed });
        Project.ComponentReferences.Select(item => item.Name).ShouldBe(new[] { "Button", "Controls/Card", "Zed" });
        card.Name.ShouldBe("Controls/Card");
        card.BaseType.ShouldBe("Button");
        UndoManager.PerformUndo();

        Project.Components.ShouldBe(new[] { button, zed });
        UndoManager.History.UndoIndex.ShouldBe(-1);
    }

    [Fact]
    public void TwoAdds_AreTwoSteps_UndoneNewestFirst()
    {
        ComponentSave card = AddComponentThroughCommand("Card");
        ComponentSave panel = AddComponentThroughCommand("Panel");

        StepCount.ShouldBe(2);
        UndoManager.PerformUndo();
        Project.Components.ShouldBe(new[] { card });
        SelectedElement.ShouldBe(card);
        UndoManager.PerformUndo();
        Project.Components.ShouldBeEmpty();
        UndoManager.PerformRedo();
        UndoManager.PerformRedo();
        Project.Components.ShouldBe(new[] { card, panel });
        SelectedElement.ShouldBe(panel);
    }

    [Fact]
    public void AddThenDelete_UndoesTheDeleteThenTheAdd_AndRedoesBoth()
    {
        ComponentSave card = AddComponentThroughCommand("Card");
        EditCommands.DeleteSelection();
        Project.Components.ShouldBeEmpty();

        UndoManager.PerformUndo();
        Project.Components.ShouldBe(new[] { card });
        UndoManager.PerformUndo();
        Project.Components.ShouldBeEmpty();
        UndoManager.PerformRedo();
        Project.Components.ShouldBe(new[] { card });
        UndoManager.PerformRedo();

        Project.Components.ShouldBeEmpty();
        UndoManager.CanRedo().ShouldBeFalse();
    }

    [Fact]
    public void AddedBehavior_ReferencedByAComponentAfterward_UndoesTheReferenceFirst()
    {
        ComponentSave card = AddComponent("Card");
        Select(card);
        _nameTyped = "Clickable";
        _editCommands.AddBehavior();
        BehaviorSave clickable = Project.Behaviors.Single();
        using (UndoManager.RequestLock(card))
        {
            card.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Clickable" });
        }

        UndoManager.PerformUndo();
        card.Behaviors.ShouldBeEmpty();
        Project.Behaviors.ShouldBe(new[] { clickable });
        UndoManager.PerformUndo();
        Project.Behaviors.ShouldBeEmpty();
        UndoManager.PerformRedo();
        UndoManager.PerformRedo();

        Project.Behaviors.ShouldBe(new[] { clickable });
        card.Behaviors.Single().BehaviorName.ShouldBe("Clickable");
    }

    [Fact]
    public void Undo_RemovesTheReloadedObjects_AfterTheSameProjectIsReloaded_AndRedoPutsThemBack()
    {
        Project.FullFileName = "/game/Project.gumx";
        UndoManager.HandleProjectLoaded(Project);
        ComponentSave card = AddComponentThroughCommand("Card");
        SetX(card, 1);
        _nameTyped = "Clickable";
        _editCommands.AddBehavior();

        GumProjectSave reloaded = ReloadProject();
        UndoManager.PerformUndo();
        reloaded.Behaviors.ShouldBeEmpty();
        SelectedElement.ShouldBe(reloaded.Components.Single());
        UndoManager.PerformUndo();
        ValueOf(reloaded.Components.Single(), "X").ShouldBeNull();
        UndoManager.PerformUndo();
        reloaded.Components.ShouldBeEmpty();
        UndoManager.PerformRedo();
        UndoManager.PerformRedo();
        UndoManager.PerformRedo();

        ValueOf(reloaded.Components.ShouldHaveSingleItem(), "X").ShouldBe(1f);
        reloaded.Behaviors.ShouldHaveSingleItem().Name.ShouldBe("Clickable");
    }

    [Fact]
    public void Undo_ChangesNothing_AndSaysWhy_WhenTheReloadedComponentHasOtherContents()
    {
        Project.FullFileName = "/game/Project.gumx";
        UndoManager.HandleProjectLoaded(Project);
        ComponentSave card = AddComponentThroughCommand("Card");
        // What another program wrote to the file before the reload.
        GumProjectSave reloaded = ReloadProject(copy => copy.Components.Single().BaseType = "Sprite");

        UndoManager.PerformUndo();

        reloaded.Components.ShouldHaveSingleItem().BaseType.ShouldBe("Sprite");
        Mocker.GetMock<IGuiCommands>().Verify(x => x.PrintOutput(
            "Can't undo the add: Card is no longer the one in the project. Delete it instead."), Times.Once);
    }

    [Fact]
    public void UndoOfAnAddedBehavior_ChangesNothing_AndSaysWhy_WhenAReloadDroppedTheStepThatUsedIt()
    {
        Project.FullFileName = "/game/Project.gumx";
        UndoManager.HandleProjectLoaded(Project);
        ComponentSave card = AddComponent("Card");
        _nameTyped = "Clickable";
        _editCommands.AddBehavior();
        using (UndoManager.RequestLock(card))
        {
            card.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "Clickable" });
        }
        GumProjectSave reloaded = ReloadProject(copy => copy.Components.Single().DefaultState.SetValue("X", 5f, "float"));

        UndoManager.PerformUndo();

        reloaded.Behaviors.ShouldHaveSingleItem();
        reloaded.Components.Single().Behaviors.ShouldHaveSingleItem();
        Mocker.GetMock<IGuiCommands>().Verify(x => x.PrintOutput(
            "Can't undo the add: Card uses Clickable. Delete Clickable instead."), Times.Once);
    }

    [Fact]
    public void Redo_BringsBackTheEditsAndTheName_WhenEverythingWasUndoneBeforeTheReload()
    {
        Project.FullFileName = "/game/Project.gumx";
        UndoManager.HandleProjectLoaded(Project);
        ComponentSave card = AddComponentThroughCommand("Card");
        SetX(card, 1);
        using (UndoManager.RequestLock(card))
        {
            card.Name = "Panel";
        }
        _nameTyped = "Clickable";
        _editCommands.AddBehavior();
        BehaviorSave clickable = Project.Behaviors.Single();
        using (UndoManager.RequestLock())
        {
            UndoManager.RecordBehaviorState(clickable);
            clickable.Categories.Add(new StateSaveCategory { Name = "Added" });
        }
        for (int i = 0; i < 5; i++)
        {
            UndoManager.PerformUndo();
        }
        UndoManager.CanUndo().ShouldBeFalse();

        GumProjectSave reloaded = ReloadProject();
        for (int i = 0; i < 5; i++)
        {
            UndoManager.PerformRedo();
        }

        ComponentSave panel = reloaded.Components.ShouldHaveSingleItem();
        panel.Name.ShouldBe("Panel");
        ValueOf(panel, "X").ShouldBe(1f);
        reloaded.Behaviors.ShouldHaveSingleItem().Categories.ShouldHaveSingleItem().Name.ShouldBe("Added");
        UndoManager.CanRedo().ShouldBeFalse();
    }

    [Fact]
    public void RedoOfABehaviorRename_ChangesNothing_AndSaysWhy_WhenAReloadBroughtInABehaviorWithThatName()
    {
        Project.FullFileName = "/game/Project.gumx";
        UndoManager.HandleProjectLoaded(Project);
        Mock<IUndoRenameLogic> renameLogic = Mocker.GetMock<IUndoRenameLogic>();
        renameLogic.Setup(x => x.RenameBehavior(It.IsAny<BehaviorSave>(), It.IsAny<string>()))
            .Callback<BehaviorSave, string>((behavior, name) => behavior.Name = name);
        _nameTyped = "Clickable";
        _editCommands.AddBehavior();
        using (UndoManager.RequestLock())
        {
            Project.Behaviors.Single().Name = "Pressable";
        }
        UndoManager.PerformUndo();
        renameLogic.Invocations.Clear();

        GumProjectSave reloaded = ReloadProject(copy => copy.Behaviors.Add(new BehaviorSave { Name = "pressable" }));
        UndoManager.PerformRedo();

        reloaded.Behaviors.Select(item => item.Name).ShouldBe(new[] { "Clickable", "pressable" });
        renameLogic.Verify(x => x.RenameBehavior(It.IsAny<BehaviorSave>(), It.IsAny<string>()), Times.Never);
        UndoManager.CanRedo().ShouldBeTrue();
        Mocker.GetMock<IGuiCommands>().Verify(x => x.PrintOutput(
            "Can't redo the rename: a behavior named pressable exists. Rename or delete it, then redo again."), Times.Once);
    }

    [Fact]
    public void Redo_NeverTouchesAnUndoneAdd_WhoseStepAReloadDropped()
    {
        Project.FullFileName = "/game/Project.gumx";
        UndoManager.HandleProjectLoaded(Project);
        ComponentSave main = AddComponent("Main");
        Select(main);
        ComponentSave card;
        // One step that changes Main and adds Card, as Create Component does.
        using (UndoManager.RequestLock(main))
        {
            card = AddComponentThroughCommand("Card");
            main.DefaultState!.SetValue("Y", 2f, "float");
        }
        SetX(card, 1);
        EditCommands.DeleteSelection();
        for (int i = 0; i < 3; i++)
        {
            UndoManager.PerformUndo();
        }

        GumProjectSave reloaded = ReloadProject(copy => copy.Components.Single().DefaultState!.SetValue("Y", 9f, "float"));

        UndoManager.CanRedo().ShouldBeFalse("nothing can add Card again");
        UndoManager.CanUndo().ShouldBeFalse();
        ValueOf(reloaded.Components.ShouldHaveSingleItem(), "Y").ShouldBe(9f);
    }
}
