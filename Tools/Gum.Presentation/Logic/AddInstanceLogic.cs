using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Diagnostics;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.TreeView;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using System;

namespace Gum.Logic;

/// <inheritdoc cref="IAddInstanceLogic"/>
public class AddInstanceLogic : IAddInstanceLogic
{
    private readonly ISelectedState _selectedState;
    private readonly IElementCommands _elementCommands;
    private readonly IDialogService _dialogService;
    private readonly IInstanceAddRules _instanceAddRules;
    private readonly IUndoManager _undoManager;
    private readonly ISetVariableLogic _setVariableLogic;
    private readonly IAddDestinationTracker _addDestinationTracker;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly IProjectRestrictions _projectRestrictions;
    private readonly IFileCommands _fileCommands;
    private readonly ContainedTypeRule _containedTypeRule;

    public AddInstanceLogic(ISelectedState selectedState,
        IElementCommands elementCommands,
        IDialogService dialogService,
        ICircularReferenceManager circularReferenceManager,
        IUndoManager undoManager,
        ISetVariableLogic setVariableLogic,
        IAddDestinationTracker addDestinationTracker,
        IWireframeObjectManager wireframeObjectManager,
        IProjectRestrictions projectRestrictions,
        IFileCommands fileCommands)
    {
        _fileCommands = fileCommands;
        _containedTypeRule = new ContainedTypeRule();
        _projectRestrictions = projectRestrictions;
        _wireframeObjectManager = wireframeObjectManager;
        _selectedState = selectedState;
        _elementCommands = elementCommands;
        _dialogService = dialogService;
        _instanceAddRules = new InstanceAddRules(circularReferenceManager);
        _undoManager = undoManager;
        _setVariableLogic = setVariableLogic;
        _addDestinationTracker = addDestinationTracker;
    }

    /// <inheritdoc/>
    public InstanceSave? AddInstanceAtDestination(ElementSave elementToAdd, string? name = null)
    {
        object? container = _addDestinationTracker.Destination
            ?? (object?)_selectedState.SelectedInstance
            ?? (object?)_selectedState.SelectedElement
            ?? _selectedState.SelectedBehavior;

        // A behavior's required instances are a flat list, so one cannot be a parent; the add goes
        // to the behavior that holds it.
        if (container is InstanceSave { ParentContainer: null } requiredInstance &&
            ObjectFinder.Self.GetBehaviorContainerOf(requiredInstance) is { } behavior)
        {
            container = behavior;
        }

        return AddInstance(elementToAdd, container, name);
    }

    /// <inheritdoc/>
    public InstanceSave? AddInstance(ElementSave elementToAdd, object? container, string? name = null, DropPosition? position = null)
    {
        if (GetErrorMessage(elementToAdd, container) is { } errorMessage)
        {
            ToolLog.Write("tree.drop", detail: $"add of \"{elementToAdd.Name}\" refused: {errorMessage}");
            _dialogService.ShowMessage(errorMessage);
            return null;
        }

        InstanceSave? newInstance = container switch
        {
            BehaviorSave behavior => AddToBehavior(elementToAdd, behavior, name),
            // GetErrorMessage rejected a parent with no element (a behavior's instance).
            InstanceSave parent => AddToElement(elementToAdd, parent.ParentContainer!, parent, name, position),
            _ => AddToElement(elementToAdd, (ElementSave)container!, null, name, position),
        };

        // After the add, so its selection of the new instance does not count as a user pick.
        _addDestinationTracker.Anchor(container);

        return newInstance;
    }

    /// <inheritdoc/>
    public string? GetRestrictionMessage(ElementSave elementToAdd, bool asChild)
    {
        if (_projectRestrictions.IsInstanceTypeBlocked(elementToAdd))
        {
            return $"The project does not support \"{elementToAdd.Name}\" objects";
        }
        if (asChild && _projectRestrictions.IsHierarchyBlockedFor(elementToAdd))
        {
            return $"The project does not support parenting \"{elementToAdd.Name}\" objects";
        }
        return null;
    }

    private string? GetErrorMessage(ElementSave elementToAdd, object? container)
    {
        ElementSave? target = container switch
        {
            InstanceSave parent => parent.ParentContainer,
            ElementSave element => element,
            _ => null,
        };

        if (GetRestrictionMessage(elementToAdd, container is InstanceSave) is { } restrictionMessage)
        {
            return restrictionMessage;
        }

        if (container is BehaviorSave)
        {
            return elementToAdd is ScreenSave
                ? "Screens cannot be added as required instances in behaviors"
                : null;
        }
        if (target == null)
        {
            return "No Screen or Component selected";
        }
        if (_instanceAddRules.GetWhyCannotAdd(elementToAdd, target) is { } whyNot)
        {
            return whyNot;
        }
        return container is InstanceSave containerInstance
            ? _containedTypeRule.GetWhyCannotContain(target, target.GetDefaultStateOrThrow(), GetParentName(containerInstance),
                elementToAdd.Name, elementToAdd.Name)
            : null;
    }

    private InstanceSave? AddToElement(ElementSave elementToAdd, ElementSave target, InstanceSave? parent, string? name, DropPosition? position)
    {
        // One undo entry for the add and its parenting, recorded on the target even when a drop
        // targets an element that was not selected: selecting it under the lock captures no baseline.
        using UndoLock undoLock = _undoManager.RequestLock(target);
        // The add saves the element and so does setting its Parent below: one write once both are
        // done, while the undo lock is still held (#8417).
        using IDisposable saveBatch = _fileCommands.BeginAutoSaveBatch();

        name ??= _elementCommands.GetUniqueNameForNewInstance(elementToAdd, target);

        // The target is selected first so plugins reacting to the add see it as the selected element
        // (a drag can start from another element's node).
        _selectedState.SelectedElement = target;

        string? parentName = parent == null ? null : GetParentName(parent);
        int? desiredIndex = position?.ResolveFlatIndex(target);

        InstanceSave? newInstance = _elementCommands.AddInstance(target, name, elementToAdd.Name, parentName, desiredIndex);

        if (newInstance != null && parentName != null)
        {
            _setVariableLogic.PropertyValueChanged("Parent", null, newInstance, target.DefaultState);
            // The add refreshes the wireframe before the Parent variable exists, so the child would
            // draw un-parented until the next refresh (#973).
            _wireframeObjectManager.RefreshAll(true, forceReloadTextures: false);
        }

        return newInstance;
    }

    private InstanceSave AddToBehavior(ElementSave elementToAdd, BehaviorSave behavior, string? name)
    {
        name ??= _elementCommands.GetUniqueNameForNewInstance(elementToAdd, behavior);

        // The undo snapshot is taken before any change; a lock held by a caller would block it later.
        _undoManager.RecordBehaviorState(behavior);

        _selectedState.SelectedBehavior = behavior;

        return _elementCommands.AddInstance(behavior, name, elementToAdd.Name);
    }

    /// <summary>
    /// The value of a child's Parent variable for <paramref name="parent"/>: the parent's name, plus
    /// its default child slot (e.g. a ScrollViewer's clip panel) when it has one.
    /// </summary>
    private static string GetParentName(InstanceSave parent)
    {
        // Parent lives in the default state, so its slot is read there too, whatever state is selected.
        string? defaultChild = ObjectFinder.Self.GetDefaultChildName(parent);
        return string.IsNullOrEmpty(defaultChild) ? parent.Name : $"{parent.Name}.{defaultChild}";
    }
}
