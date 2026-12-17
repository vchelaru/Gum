using System;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using Gum.Plugins.BaseClasses;
using Gum.ToolStates;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// The Variables tab plugin: refreshes <see cref="PropertyGridManager"/> in response to selection,
/// undo, variable, and element events. Each head exports a subclass (named
/// <c>MainVariableGridPlugin</c>) so MEF discovers it in that head's assembly; the subclasses add
/// nothing.
/// </summary>
public abstract class VariableGridPluginBase : PluginBase, IPriorityPlugin
{
    private readonly PropertyGridManager _propertyGridManager;
    private readonly IVariableReferenceLogic _variableReferenceLogic;
    private readonly ISelectedState _selectedState;
    private readonly VariableGridSelectionCoordinator _selectionCoordinator;

    /// <summary>Creates the plugin over the shared grid manager.</summary>
    protected VariableGridPluginBase(ISelectedState selectedState, PropertyGridManager propertyGridManager, IVariableReferenceLogic variableReferenceLogic)
    {
        _selectedState = selectedState;
        _propertyGridManager = propertyGridManager;
        _variableReferenceLogic = variableReferenceLogic;
        _selectionCoordinator = new VariableGridSelectionCoordinator();
        GumExpressionService.Initialize();
        Gum.ProjectServices.DesignTokenResolution.Install();
    }

    /// <inheritdoc/>
    public override string FriendlyName => GetType().Name;

    /// <inheritdoc/>
    public override Version Version => new Version();

    /// <inheritdoc/>
    public override bool ShutDown(PluginShutDownReason shutDownReason) => false;
    public override bool CanUserDisable => false;

    /// <inheritdoc/>
    public override void StartUp()
    {
        AssignEvents();
    }

    private void AssignEvents()
    {
        this.TreeNodeSelected += HandleTreeNodeSelected;
        this.ReactToStateSaveSelected += HandleStateSelected;
        this.ReactToStateSaveCategorySelected += HandleStateSaveCategorySelected;
        this.StateMovedToCategory += HandleStateMovedToCategory;
        // A "Set by" category link selects the category's first state setting the variable, in state order.
        this.StatesReordered += _ => _propertyGridManager.RefreshEntireGrid(force: true);
        this.InstanceSelected += HandleInstanceSelected;
        this.ElementSelected += HandleElementSelected;
        this.ElementDelete += HandleElementDeleted;
        this.ElementRename += HandleElementRenamed;
        this.BehaviorSelected += HandleBehaviorSelected;
        this.RefreshVariableView += HandleRefreshVariableView;
        this.AfterUndo += HandleAfterUndo;
        this.VariableSet += HandleVariableSet;
        this.VariableSetBatchCompleted += _ => FlushDeferredRefresh();
        this.FocusVariableFilter += HandleFocusVariableFilter;
        this.BehaviorReferencesChanged += HandleBehaviorReferencesChanged;
        this.InstanceAdd += (element, _) => _variableReferenceLogic.ReapplySiblingDependentReferences(element);
        this.InstanceDelete += (element, _) => ReapplySiblingDependentReferencesOn(element);
        this.InstanceReordered += _ => ReapplySiblingDependentReferencesOn(null);
        this.WireframeRefreshed += HandleWireframeRefreshed;
    }

    // A container's shader parameters come from the effect the editor compiles when it creates its
    // objects, which can happen after the grid for the selection was built.
    private void HandleWireframeRefreshed()
    {
        if (_propertyGridManager.HaveShaderParametersChanged())
        {
            _propertyGridManager.RefreshEntireGrid(force: true);
        }
    }

    // Index (position among siblings) goes stale when a structural change moves instances around.
    private void ReapplySiblingDependentReferencesOn(ElementSave? element)
    {
        ElementSave? target = element ?? _selectedState.SelectedElement;
        if (target != null)
        {
            _variableReferenceLogic.ReapplySiblingDependentReferences(target);
        }
    }

    private void HandleBehaviorReferencesChanged(ElementSave element)
    {
        // The grid's error banner lists the variables the element's behaviors require.
        if (element == _selectedState.SelectedElement)
        {
            _propertyGridManager.RefreshEntireGrid(force: true);
        }
    }

    private void HandleFocusVariableFilter()
    {
        _propertyGridManager.FocusVariableFilter();
    }

    private void HandleElementRenamed(ElementSave save, string oldName)
    {
        _propertyGridManager.RefreshVariablesDataGridValues();
    }

    // A multi-select edit sets the variable once per selected instance. Each set asks for a grid
    // rebuild, and a rebuild costs the same however many sets came before it, so the batch rebuilds
    // once, when it completes.
    private bool _isRefreshDeferred;
    private bool _isDeferredRefreshForced;
    private (ElementSave? Element, InstanceSave? Instance, string Name, object? OldValue)? _deferredVariableSet;

    private void HandleVariableSet(ElementSave? element, InstanceSave? instance, string strippedName, object? oldValue,
        bool isFullCommit)
    {
        // A new SourceFile reaches @Texture.Width only once the wireframe has loaded it.
        if (strippedName == "SourceFile" && isFullCommit && element != null)
        {
            _variableReferenceLogic.ReapplyTextureDependentReferences(element);
        }

        if (strippedName == "Parent" && isFullCommit && element != null)
        {
            _variableReferenceLogic.ReapplySiblingDependentReferences(element);
        }

        if (IsVariableSetBatchOpen && isFullCommit)
        {
            if (strippedName == "VariableReferences")
            {
                _isRefreshDeferred = true;
                _isDeferredRefreshForced = true;
            }
            else
            {
                _deferredVariableSet = (element, instance, strippedName, oldValue);
            }
            return;
        }

        _propertyGridManager.HandleVariableSet(element, instance, strippedName, oldValue, isFullCommit);
    }

    private void FlushDeferredRefresh()
    {
        bool isRefreshDeferred = _isRefreshDeferred;
        bool isForced = _isDeferredRefreshForced;
        var deferredSet = _deferredVariableSet;
        _isRefreshDeferred = false;
        _isDeferredRefreshForced = false;
        _deferredVariableSet = null;

        if (isRefreshDeferred)
        {
            // A rebuild also refreshes the values.
            _propertyGridManager.RefreshEntireGrid(isForced);
        }
        else if (deferredSet is { } set)
        {
            _propertyGridManager.HandleVariableSet(set.Element, set.Instance, set.Name, set.OldValue, isFullCommit: true);
        }

        _propertyGridManager.FlushDeferredValueRefresh();
    }

    private void HandleElementDeleted(ElementSave save)
    {
        _propertyGridManager.RefreshEntireGrid(force: false);
    }

    private void HandleAfterUndo()
    {
        // The undo itself already re-read the references (ElementUndoStrategy), before this event.
        // An undo can result in variables added or removed, so do a full refresh.
        _propertyGridManager.RefreshEntireGrid(force: true);
    }

    private void HandleElementSelected(ElementSave? save)
    {
        _selectionCoordinator.Reset();
        RefreshAddVariableButtonVisibility();
        // Selecting an element also selects a state, and the state refresh covers the grid.
    }

    private void HandleBehaviorSelected(BehaviorSave? save)
    {
        RefreshAddVariableButtonVisibility();
        _propertyGridManager.RefreshEntireGrid(force: true);
    }

    private void HandleInstanceSelected(ElementSave? element, InstanceSave? instance)
    {
        RefreshAddVariableButtonVisibility();

        if (!_selectionCoordinator.ShouldRefreshOnInstanceSelected(instance))
        {
            // HandleStateSelected already refreshed the grid for this instance
            // during the synchronous selection cascade.
            return;
        }

        // Not forced: when an instance is selected in a new component, the state and instance are
        // both selected, and forcing here would refresh the instance twice.
        _propertyGridManager.RefreshEntireGrid(force: false);
    }

    private void HandleStateSaveCategorySelected(StateSaveCategory? category)
    {
        _propertyGridManager.RefreshEntireGrid(force: true);
    }

    private void HandleStateMovedToCategory(StateSave state, StateSaveCategory newCategory, StateSaveCategory oldCategory)
    {
        _propertyGridManager.RefreshEntireGrid(force: true);
    }

    private void HandleStateSelected(StateSave? save)
    {
        _propertyGridManager.RefreshEntireGrid(force: true);
        // Record which instance the grid was just refreshed for, so that if
        // HandleInstanceSelected fires next in the same synchronous cascade for
        // that same instance it can skip its refresh. A later instance change
        // (e.g. user clicks a sibling instance after a state-pane click) won't
        // match and will refresh - see issue #2615.
        _selectionCoordinator.OnStateRefreshed(_selectedState.SelectedInstance);
    }

    private void HandleTreeNodeSelected(ITreeNode? node)
    {
        _selectionCoordinator.Reset();
        RefreshAddVariableButtonVisibility();

        if (_selectedState.SelectedBehavior == null && _selectedState.SelectedInstance == null && _selectedState.SelectedElement == null)
        {
            _propertyGridManager.RefreshEntireGrid(force: true);
        }
    }

    // Every selection event recomputes this: a programmatic selection (adding a component, or
    // auto-selecting a new instance) raises only its own event, not TreeNodeSelected (#4067, #4961).
    private void RefreshAddVariableButtonVisibility()
    {
        _propertyGridManager.VariableViewModel.IsAddVariableButtonVisible =
            AddVariableButtonVisibilityLogic.ShouldShow(_selectedState);
    }

    private void HandleRefreshVariableView(bool force)
    {
        if (IsVariableSetBatchOpen)
        {
            _isRefreshDeferred = true;
            _isDeferredRefreshForced |= force;
            return;
        }

        _propertyGridManager.RefreshEntireGrid(force);
    }
}

/// <summary>
/// Wires the VariableExcluded/VariableSet plugin events to <see cref="ExclusionsLogic"/>, which owns
/// the variable-exclusion decisions. Each head exports a subclass (named <c>ExclusionsPlugin</c>).
/// </summary>
public abstract class ExclusionsPluginBase : PluginBase, IPriorityPlugin
{
    private readonly ExclusionsLogic _logic;

    /// <summary>Creates the plugin.</summary>
    protected ExclusionsPluginBase(ISelectedState selectedState, Commands.IGuiCommands guiCommands)
    {
        _logic = new ExclusionsLogic(selectedState, guiCommands);
    }

    /// <inheritdoc/>
    public override string FriendlyName => GetType().Name;

    /// <inheritdoc/>
    public override Version Version => new Version();

    /// <inheritdoc/>
    public override bool ShutDown(PluginShutDownReason shutDownReason) => false;
    public override bool CanUserDisable => false;

    /// <inheritdoc/>
    public override void StartUp()
    {
        this.VariableExcluded += _logic.GetIfVariableIsExcluded;
        this.VariableSet += (element, instance, variableName, oldValue, _) =>
            _logic.HandleVariableSet(element, instance, variableName, oldValue);
    }
}
