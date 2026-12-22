using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ToolStates;
using Gum.Undo;
using Moq;
using System;

namespace Gum.Presentation.Tests.Undo;

/// <summary>
/// The real <see cref="UndoManager"/> over a mocked selection that a test moves between elements and
/// behaviors with <see cref="Select(ElementSave)"/> and <see cref="Select(BehaviorSave)"/>. Selecting
/// does what the UndoPlugin does on a selection: it records the new baseline.
/// </summary>
public abstract class RealUndoManagerTestBase : BaseTestClass
{
    protected readonly Mock<ISelectedState> SelectedState;
    protected readonly Mock<IUndoRenameLogic> RenameLogic;
    protected readonly Mock<IFileCommands> FileCommands;
    protected readonly Mock<IUndoPluginNotifier> PluginNotifier;
    protected readonly IMessenger Messenger;
    protected readonly GumProjectSave Project;
    protected readonly UndoManager UndoManager;

    private ElementSave? _selectedElement;
    private BehaviorSave? _selectedBehavior;

    protected RealUndoManagerTestBase()
    {
        SelectedState = new Mock<ISelectedState>();
        SelectedState.Setup(x => x.SelectedElement).Returns(() => _selectedElement);
        SelectedState.Setup(x => x.SelectedComponent).Returns(() => _selectedElement as ComponentSave);
        SelectedState.Setup(x => x.SelectedScreen).Returns(() => _selectedElement as ScreenSave);
        SelectedState.Setup(x => x.SelectedStateSave).Returns(() => _selectedElement?.DefaultState);
        SelectedState.Setup(x => x.SelectedBehavior).Returns(() => _selectedBehavior);

        RenameLogic = new Mock<IUndoRenameLogic>();
        FileCommands = new Mock<IFileCommands>();
        PluginNotifier = new Mock<IUndoPluginNotifier>();
        Messenger = new WeakReferenceMessenger();
        Project = new GumProjectSave();
        Mock<IReferenceFinderProjectProvider> projectProvider = new Mock<IReferenceFinderProjectProvider>();
        projectProvider.Setup(x => x.GumProjectSave).Returns(Project);

        Mock<IAnimationUndoProvider> animations = new Mock<IAnimationUndoProvider>();
        animations.Setup(x => x.CanRenameAnimation(It.IsAny<ElementSave>(), It.IsAny<string>())).Returns(true);

        UndoManager = new UndoManager(
            SelectedState.Object,
            RenameLogic.Object,
            new Mock<IGuiCommands>().Object,
            FileCommands.Object,
            Messenger,
            PluginNotifier.Object,
            animations.Object,
            projectProvider.Object,
            new Lazy<IVariableReferenceLogic>(() => new Mock<IVariableReferenceLogic>().Object), new Gum.ProjectServices.Editing.CategoryVariablePropagator());
    }

    protected ComponentSave AddComponent(string name)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        Project.Components.Add(component);
        return component;
    }

    protected ScreenSave AddScreen(string name)
    {
        ScreenSave screen = new ScreenSave { Name = name };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        Project.Screens.Add(screen);
        return screen;
    }

    protected void Select(ElementSave element)
    {
        _selectedBehavior = null;
        _selectedElement = element;
        UndoManager.RecordState();
    }

    protected void Select(BehaviorSave behavior)
    {
        _selectedElement = null;
        _selectedBehavior = behavior;
        UndoManager.RecordState();
    }

    /// <summary>Makes a change the way feature code does: under one undo lock.</summary>
    protected void Edit(Action change)
    {
        using UndoLock undoLock = UndoManager.RequestLock();
        change();
    }

    /// <summary>The number of steps in the project's undo history. The one place a test reads the history's size.</summary>
    protected int StepCount => UndoManager.History.Actions.Count;

    protected static float? ValueOf(ElementSave element, string variableName) =>
        (float?)element.DefaultState.GetVariableSave(variableName)?.Value;
}
