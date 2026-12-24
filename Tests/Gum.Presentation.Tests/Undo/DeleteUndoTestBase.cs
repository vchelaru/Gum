using System;
using System.Collections.Generic;
using System.Linq;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Services;
using Gum.Undo;
using Moq;
using Moq.AutoMock;
using ToolsUtilities;

namespace Gum.Presentation.Tests.Undo;

/// <summary>
/// The real <see cref="EditCommands.DeleteSelection"/>, <see cref="DeleteLogic"/> and <see cref="UndoManager"/> over a
/// selection that behaves like the tool's: setting it records the undo baseline, as the UndoPlugin does. The delete
/// dialog is confirmed unless a test sets <see cref="ConfirmDelete"/> to false.
/// </summary>
public abstract class DeleteUndoTestBase : BaseTestClass
{
    protected readonly AutoMocker Mocker;
    protected readonly GumProjectSave Project;
    protected readonly UndoManager UndoManager;
    protected readonly EditCommands EditCommands;
    protected readonly Mock<IDeletePluginNotifier> PluginNotifier;
    protected readonly Mock<IFileCommands> FileCommands;
    protected readonly Mock<IDeleteDialogService> DeleteDialog;

    protected bool ConfirmDelete = true;

    private List<ElementSave> _selectedElements = new List<ElementSave>();
    private List<BehaviorSave> _selectedBehaviors = new List<BehaviorSave>();
    private List<ITreeNode> _selectedTreeNodes = new List<ITreeNode>();

    protected DeleteUndoTestBase()
    {
        Mocker = new AutoMocker();
        Project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = Project;

        Mocker.GetMock<IReferenceFinderProjectProvider>().Setup(x => x.GumProjectSave).Returns(Project);
        Mocker.GetMock<IDeleteProjectProvider>().Setup(x => x.GumProjectSave).Returns(Project);

        Mock<ISelectedState> selectedState = Mocker.GetMock<ISelectedState>();
        selectedState.SetupGet(x => x.SelectedElement).Returns(() => _selectedElements.FirstOrDefault());
        selectedState.SetupSet(x => x.SelectedElement = It.IsAny<ElementSave?>())
            .Callback<ElementSave?>(element => SelectElements(element == null ? Array.Empty<ElementSave>() : new[] { element }));
        selectedState.SetupGet(x => x.SelectedElements).Returns(() => _selectedElements);
        selectedState.SetupSet(x => x.SelectedElements = It.IsAny<IEnumerable<ElementSave>>())
            .Callback<IEnumerable<ElementSave>>(elements => SelectElements(elements.ToArray()));
        selectedState.SetupGet(x => x.SelectedComponent).Returns(() => _selectedElements.FirstOrDefault() as ComponentSave);
        selectedState.SetupGet(x => x.SelectedScreen).Returns(() => _selectedElements.FirstOrDefault() as ScreenSave);
        selectedState.SetupGet(x => x.SelectedStateSave).Returns(() => _selectedElements.FirstOrDefault()?.DefaultState);
        selectedState.SetupGet(x => x.SelectedBehavior).Returns(() => _selectedBehaviors.FirstOrDefault());
        selectedState.SetupSet(x => x.SelectedBehavior = It.IsAny<BehaviorSave?>())
            .Callback<BehaviorSave?>(behavior => SelectBehaviors(behavior == null ? Array.Empty<BehaviorSave>() : new[] { behavior }));
        selectedState.SetupGet(x => x.SelectedBehaviors).Returns(() => _selectedBehaviors);
        selectedState.SetupSet(x => x.SelectedBehaviors = It.IsAny<IEnumerable<BehaviorSave>>())
            .Callback<IEnumerable<BehaviorSave>>(behaviors => SelectBehaviors(behaviors.ToArray()));
        selectedState.SetupGet(x => x.SelectedInstances).Returns(Array.Empty<InstanceSave>());
        selectedState.SetupGet(x => x.SelectedTreeNodes).Returns(() => _selectedTreeNodes);

        PluginNotifier = Mocker.GetMock<IDeletePluginNotifier>();
        FileCommands = Mocker.GetMock<IFileCommands>();

        DeleteDialog = Mocker.GetMock<IDeleteDialogService>();
        DeleteDialog.Setup(x => x.ShowDeleteDialog(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Array>()))
            .Returns(() => Mock.Of<IDeleteDialogResult>(result => result.Result == ConfirmDelete));

        Mocker.Use<Gum.ProjectServices.Editing.ICategoryVariablePropagator>(new Gum.ProjectServices.Editing.CategoryVariablePropagator());
        UndoManager = Mocker.CreateInstance<UndoManager>();
        Mocker.Use<IUndoManager>(UndoManager);
        Mocker.Use(new Lazy<IUndoManager>(() => UndoManager));
        Mocker.Use<IReferenceFinder>(Mocker.CreateInstance<ReferenceFinder>());
        Mocker.Use<Gum.ProjectServices.Editing.IElementRemovalLogic>(new Gum.ProjectServices.Editing.ElementRemovalLogic());
        Mocker.Use<Gum.ProjectServices.Editing.IVariableOverrideRemover>(new Gum.ProjectServices.Editing.VariableOverrideRemover());
        Mocker.Use<Gum.ProjectServices.Editing.IInstanceRemovalLogic>(Mocker.CreateInstance<Gum.ProjectServices.Editing.InstanceRemovalLogic>());
        Mocker.Use<IInstanceOverrideRemover>(Mocker.CreateInstance<InstanceOverrideRemover>());
        Mocker.Use<IDeleteLogic>(Mocker.CreateInstance<DeleteLogic>());

        EditCommands = Mocker.CreateInstance<EditCommands>();
    }

    private void SelectElements(ElementSave[] elements)
    {
        _selectedBehaviors = new List<BehaviorSave>();
        _selectedElements = elements.ToList();
        UndoManager.RecordState();
    }

    private void SelectBehaviors(BehaviorSave[] behaviors)
    {
        _selectedElements = new List<ElementSave>();
        _selectedBehaviors = behaviors.ToList();
        UndoManager.RecordState();
    }

    protected ElementSave? SelectedElement => _selectedElements.FirstOrDefault();

    protected BehaviorSave? SelectedBehavior => _selectedBehaviors.FirstOrDefault();

    protected void Select(params ElementSave[] elements) => SelectElements(elements);

    protected void Select(params BehaviorSave[] behaviors) => SelectBehaviors(behaviors);

    /// <summary>Selects tree nodes of different kinds, as a mixed selection in the tree does.</summary>
    protected void SelectTreeNodes(params object[] tags)
    {
        _selectedTreeNodes = tags.Select(tag => Mock.Of<ITreeNode>(node => node.Tag == tag)).ToList();
    }

    protected ComponentSave AddComponent(string name)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        Project.Components.Add(component);
        Project.ComponentReferences.Add(new ElementReference { Name = name, ElementType = ElementType.Component });
        return component;
    }

    protected ScreenSave AddScreen(string name)
    {
        ScreenSave screen = new ScreenSave { Name = name };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        Project.Screens.Add(screen);
        Project.ScreenReferences.Add(new ElementReference { Name = name, ElementType = ElementType.Screen });
        return screen;
    }

    protected BehaviorSave AddBehavior(string name)
    {
        BehaviorSave behavior = new BehaviorSave { Name = name };
        Project.Behaviors.Add(behavior);
        Project.BehaviorReferences.Add(new BehaviorReference { Name = name });
        return behavior;
    }

    /// <summary>Sets X on the element's default state as the Variables tab does: under one undo lock.</summary>
    protected void SetX(ElementSave element, float value)
    {
        using UndoLock undoLock = UndoManager.RequestLock();
        element.DefaultState.SetValue("X", value, "float");
    }

    protected static float? ValueOf(ElementSave element, string variableName) =>
        (float?)element.DefaultState.GetVariableSave(variableName)?.Value;

    /// <summary>
    /// Loads a copy of the project from the same file, as the tool does when the .gumx changes on disk.
    /// <paramref name="changeOnDisk"/> makes the changes another program wrote before the reload.
    /// </summary>
    protected GumProjectSave ReloadProject(Action<GumProjectSave>? changeOnDisk = null)
    {
        GumProjectSave current = ObjectFinder.Self.GumProjectSave!;
        GumProjectSave reloaded = new GumProjectSave { FullFileName = current.FullFileName };
        reloaded.Screens.AddRange(current.Screens.Select(FileManager.CloneSaveObject));
        reloaded.ScreenReferences.AddRange(current.ScreenReferences);
        reloaded.Components.AddRange(current.Components.Select(FileManager.CloneSaveObject));
        reloaded.ComponentReferences.AddRange(current.ComponentReferences);
        reloaded.Behaviors.AddRange(current.Behaviors.Select(FileManager.CloneSaveObject));
        reloaded.BehaviorReferences.AddRange(current.BehaviorReferences);
        foreach (ElementSave element in reloaded.AllElements)
        {
            element.States.ForEach(state => state.ParentContainer = element);
            element.Instances.ForEach(instance => instance.ParentContainer = element);
        }
        changeOnDisk?.Invoke(reloaded);
        Mocker.GetMock<IDeleteProjectProvider>().Setup(x => x.GumProjectSave).Returns(reloaded);
        Mocker.GetMock<IReferenceFinderProjectProvider>().Setup(x => x.GumProjectSave).Returns(reloaded);
        ObjectFinder.Self.GumProjectSave = reloaded;
        UndoManager.HandleProjectLoaded(reloaded);
        return reloaded;
    }

    protected int StepCount => UndoManager.History.Actions.Count;
}
