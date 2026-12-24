using Gum.Commands;
using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.PropertyGridHelpers;
using Gum.RenderingLibrary;
using Gum.Services;
using Gum.ToolStates;
using Gum.Wireframe;
using Gum.ProjectServices.Editing;
using GumRuntime;
using RenderingLibrary;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Numerics;
using ToolsUtilities;

namespace Gum.ToolCommands;

public class ElementCommands : IElementCommands
{
    #region Fields

    private readonly ISelectedState _selectedState;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly IVariableInCategoryPropagationLogic _variableInCategoryPropagationLogic;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly IPluginManager _pluginManager;
    private readonly IProjectManager _projectManager;
    private readonly IProjectState _projectState;
    private readonly IInstanceCreationLogic _instanceCreationLogic;
    private readonly IStateCreationLogic _stateCreationLogic;
    private readonly IExposedNameSync _exposedNameSync;
    private readonly IComponentBehaviorLogic _componentBehaviorLogic;

    #endregion

    public ElementCommands(ISelectedState selectedState,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        IVariableInCategoryPropagationLogic variableInCategoryPropagationLogic,
        IWireframeObjectManager wireframeObjectManager,
        IPluginManager pluginManager,
        IProjectManager projectManager,
        IProjectState projectState,
        IInstanceCreationLogic instanceCreationLogic,
        IStateCreationLogic stateCreationLogic,
        IExposedNameSync exposedNameSync,
        ICategoryVariablePropagator categoryVariablePropagator)
    {
        _exposedNameSync = exposedNameSync;
        _selectedState = selectedState;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _variableInCategoryPropagationLogic = variableInCategoryPropagationLogic;
        _wireframeObjectManager = wireframeObjectManager;
        _pluginManager = pluginManager;
        _projectManager = projectManager;
        _projectState = projectState;
        _instanceCreationLogic = instanceCreationLogic;
        _stateCreationLogic = stateCreationLogic;
        _componentBehaviorLogic = new ComponentBehaviorLogic(stateCreationLogic, categoryVariablePropagator);
    }

    #region Instance

    public InstanceSave? AddInstance(ElementSave elementToAddTo, string name, string? type = null, string? parentName = null, int? desiredIndex = null)
    {
        InstanceSave instanceSave = new InstanceSave();
        instanceSave.Name = name;
        instanceSave.ParentContainer = elementToAddTo;
        instanceSave.BaseType = type ?? StandardElementsManager.Self.DefaultType;

        return AddInstance(elementToAddTo, instanceSave, parentName, desiredIndex);
    }

    public InstanceSave? AddInstance(ElementSave elementToAddTo, InstanceSave instanceSave, string? parentName = null, int? desiredIndex = null)
    {
        if (elementToAddTo == null)
        {
            throw new Exception("Could not add instance named " + instanceSave.Name + " because no element is selected");
        }

        // The parent is set before plugins hear of the instance, in case they want to reject its creation.
        _instanceCreationLogic.AddInstance(elementToAddTo, instanceSave, parentName, desiredIndex);

        _guiCommands.RefreshElementTreeView(elementToAddTo);

        _wireframeObjectManager.RefreshAll(true);

        // We need to call InstanceAdd before we select the new object - the Undo manager expects it
        _pluginManager.InstanceAdd(elementToAddTo, instanceSave);

        // a plugin may have removed this instance. If so, we need to refresh the tree node again:
        if (elementToAddTo.Instances.Contains(instanceSave) == false)
        {
            _guiCommands.RefreshElementTreeView(elementToAddTo);
            _wireframeObjectManager.RefreshAll(true);

            // August 2, 2022 - this is currently returned even if a plugin
            // removes the new instance. Should it be? Will it causes NullReferenceExceptions
            // on systems which always expect this to be non-null? Unsure....
            // August 4, 2022 - nope, this already is causing problems, we should return null.
            _fileCommands.TryAutoSaveElement(elementToAddTo);
            return null;
        }

        _selectedState.SelectedInstance = instanceSave;

        _fileCommands.TryAutoSaveElement(elementToAddTo);

        return instanceSave;
    }

    public string GetUniqueNameForNewInstance(ElementSave elementSaveForNewInstance, ElementSave containerForNewInstance)
    {
#if DEBUG
        if (elementSaveForNewInstance == null)
        {
            throw new ArgumentNullException("elementSave");
        }
#endif
        // remove the path - we dont want folders to be part of the name
        string name = FileManager.RemovePath(elementSaveForNewInstance.Name) + "Instance";
        return containerForNewInstance.GetUniqueInstanceName(name);
    }

    public string GetUniqueNameForNewInstance(ElementSave elementSaveForNewInstance, BehaviorSave containerForNewInstance)
    {
#if DEBUG
        if (elementSaveForNewInstance == null)
        {
            throw new ArgumentNullException(nameof(elementSaveForNewInstance));
        }
#endif
        // remove the path - we dont want folders to be part of the name
        string name = FileManager.RemovePath(elementSaveForNewInstance.Name) + "Instance";
        IEnumerable<string> existingNames = containerForNewInstance.RequiredInstances.Select(i => i.Name);

        return StringFunctions.MakeStringUnique(name, existingNames);
    }

    #endregion

    #region State


    public StateSave AddState(IStateContainer stateContainer, StateSaveCategory category, string name)
    {
        // elementToAddTo may be null if category is not null
        if (stateContainer == null && category == null)
        {
            throw new Exception("Could not add state named " + name + " because no element is selected");
        }

        StateSave stateSave = new StateSave();
        stateSave.Name = name;
        AddState(stateContainer!, category, stateSave);

        return stateSave;
    }

    public void AddState(IStateContainer stateContainer, StateSaveCategory? category, StateSave stateSave, int? desiredIndex = null)
    {
        _stateCreationLogic.AddState(stateContainer, category, stateSave, desiredIndex);

        if (stateContainer is ElementSave elementSave)
        {
            _variableInCategoryPropagationLogic.PropagateAllVariablesInCategory(elementSave, category);
        }


        _pluginManager.StateAdd(stateSave);

        _guiCommands.RefreshStateTreeView();

        if(stateContainer is BehaviorSave behavior)
        {
            _fileCommands.TryAutoSaveBehavior(behavior);
        }
        else
        {
            _fileCommands.TryAutoSaveElement(stateContainer as ElementSave);
        }
    }

    /// <inheritdoc/>
    public StateSave AddCopyOfState(IStateContainer stateContainer, StateSaveCategory category, StateSave source, int? desiredIndex = null)
    {
        StateSave copy = source.Clone();
        // A copy of the default state can carry variables a categorized state may not set.
        copy.Variables.RemoveAll(item => item.CanOnlyBeSetInDefaultState);
        copy.Name = StringFunctions.MakeStringUnique(source.Name, stateContainer.AllStates.Select(item => item.Name));

        if (stateContainer is ElementSave element)
        {
            // The source may be from another element, or copied before the exposed variable was renamed.
            _exposedNameSync.SyncState(element, copy);
        }

        AddState(stateContainer, category, copy, desiredIndex);

        return copy;
    }

    #endregion

    #region Variables

    public void SortVariables()
    {
        var gumProject = _projectState.GetLoadedProject();

        foreach (var elementSave in gumProject.AllElements)
        {
            SortVariables(elementSave);
        }
        foreach (var behavior in gumProject.Behaviors)
        {
            SortVariables(behavior);
        }
    }

    public void SortVariables(IStateContainer container) => SortStateVariables(container);

    /// <summary>
    /// Sorts every state's variables by name, the order a project save writes them in. Every
    /// element write goes through this, so a file's bytes do not depend on which save wrote it.
    /// </summary>
    internal static void SortStateVariables(IStateContainer container) =>
        new StateVariableSorter().SortStateVariables(container);

    public bool MoveSelectedObjectsBy(float xToMoveBy, float yToMoveBy)
    {
        bool hasMovedOnCanvas = MoveSelectedObjectsOnCanvasBy(xToMoveBy, yToMoveBy);
        return MoveSelectedInstancesOffCanvasBy(xToMoveBy, yToMoveBy) || hasMovedOnCanvas;
    }

    /// <inheritdoc/>
    public bool MoveSelectedInstancesOffCanvasBy(float xToMoveBy, float yToMoveBy)
    {
        bool hasChangeOccurred = MoveInstancesBy(xToMoveBy, yToMoveBy, _selectedState.GetSelectedInstancesOffCanvas());
        if (hasChangeOccurred)
        {
            _guiCommands.RefreshVariableValues();
        }
        return hasChangeOccurred;
    }

    /// <inheritdoc/>
    public bool MoveSelectedObjectsOnCanvasBy(float xToMoveBy, float yToMoveBy)
    {
        using IDisposable unsnapped = _wireframeObjectManager.LayoutWithoutSnapping();
        bool hasChangeOccurred = false;
        // This can get called either by
        // click+drag or by nudge (and who
        // knows, maybe other parts of the code
        // in the future), so we should make sure
        // that something is really selected.
        var hasSelection = _selectedState.SelectedComponent != null ||
            _selectedState.SelectedStandardElement != null ||
            _selectedState.SelectedInstance != null;

        /////////////////////////Early out////////////////////////
        if(!hasSelection)
        {
            return hasChangeOccurred;
        }
        ///////////////////////End Early Out//////////////////////

        var isMovingElement = _selectedState.SelectedInstances.Count() == 0 &&
            (_selectedState.SelectedComponent != null || _selectedState.SelectedStandardElement != null);

        // A selected component or standard element is the selected element.
        if (isMovingElement && _selectedState.SelectedElement is { } element)
        {
            if (xToMoveBy != 0 && !_selectedState.IsVariableLocked(null, "X"))
            {
                hasChangeOccurred = true;
                ModifyVariable("X", xToMoveBy, element);
            }
            if (yToMoveBy != 0 && !_selectedState.IsVariableLocked(null, "Y"))
            {
                hasChangeOccurred = true;
                ModifyVariable("Y", yToMoveBy, element);
            }
        }
        else
        {
            List<InstanceSave> offCanvas = _selectedState.GetSelectedInstancesOffCanvas();
            hasChangeOccurred = MoveInstancesBy(xToMoveBy, yToMoveBy, _selectedState.SelectedInstances.Except(offCanvas).ToList());
        }

        if (hasChangeOccurred)
        {
            _guiCommands.RefreshChangedVariableValues();
        }

        return hasChangeOccurred;
    }

    private bool MoveInstancesBy(float xToMoveBy, float yToMoveBy, List<InstanceSave> instances)
    {
        using IDisposable unsnapped = _wireframeObjectManager.LayoutWithoutSnapping();
        using OffCanvasElements offCanvas = new OffCanvasElements(_pluginManager);
        bool hasChangeOccurred = false;

        foreach (InstanceSave instance in instances)
        {
            // A behavior's instance has no element to move it in.
            if (instance.Locked || _selectedState.GetOwnerOf(instance) == null)
            {
                continue;
            }

            // Read once for both axes: this runs on every step of a drag.
            VariableLocks? locks = _selectedState.GetVariableLocks(instance);
            Vector2 change = GetPositionChange(instance, new Vector2(xToMoveBy, yToMoveBy), offCanvas, locks);
            // This could prevent a double-layout by locking layout until all values have been set
            if (change.X != 0)
            {
                hasChangeOccurred = true;
                ModifyVariable("X", change.X, instance, offCanvas, locks);
            }
            if (change.Y != 0)
            {
                hasChangeOccurred = true;
                ModifyVariable("Y", change.Y, instance, offCanvas, locks);
            }
        }

        return hasChangeOccurred;
    }

    /// <inheritdoc/>
    public Vector2 GetPositionChange(InstanceSave instance, float xToMoveBy, float yToMoveBy)
    {
        using OffCanvasElements offCanvas = new OffCanvasElements(_pluginManager);
        return GetPositionChange(instance, new Vector2(xToMoveBy, yToMoveBy), offCanvas, _selectedState.GetVariableLocks(instance));
    }

    private Vector2 GetPositionChange(InstanceSave instance, Vector2 movement, OffCanvasElements offCanvas, VariableLocks? locks)
    {
        Vector2 change = Vector2.TransformNormal(movement, GetMovementToPosition(instance, offCanvas));
        return new Vector2(locks?.IsLocked("X") == true ? 0 : change.X, locks?.IsLocked("Y") == true ? 0 : change.Y);
    }

    /// <inheritdoc/>
    public bool ShouldSkipDraggingMovementOn(InstanceSave instanceSave, string variableName)
    {
        using OffCanvasElements offCanvas = new OffCanvasElements(_pluginManager);
        List<InstanceSave> movingAncestors = GetMovingAncestors(instanceSave);
        if (movingAncestors.Count == 0)
        {
            return false;
        }
        Matrix3x2 toPosition = GetMovementToPosition(instanceSave, movingAncestors, offCanvas);
        return variableName == "X"
            ? toPosition.M11 == 0 && toPosition.M21 == 0
            : toPosition.M12 == 0 && toPosition.M22 == 0;
    }

    // Outermost first. A locked one carries nothing.
    private List<InstanceSave> GetMovingAncestors(InstanceSave instance) =>
        GetAncestors(instance).Where(ancestor => !ancestor.Locked && _selectedState.SelectedInstances.Contains(ancestor)).Reverse().ToList();

    private Matrix3x2 GetMovementToPosition(InstanceSave instance, OffCanvasElements offCanvas) =>
        GetMovementToPosition(instance, GetMovingAncestors(instance), offCanvas);

    /// <summary>
    /// Turns a movement on the canvas into the change of the instance's X and Y: what its selected parents do not carry
    /// it by, in its own parent's rotated space. The instance's own locks are not applied.
    /// </summary>
    private Matrix3x2 GetMovementToPosition(InstanceSave instance, List<InstanceSave> movingAncestors, OffCanvasElements offCanvas)
    {
        // The part of the movement that is still to be made, which each ancestor lowers by what its X and Y can do.
        Matrix3x2 remaining = Matrix3x2.Identity;
        foreach (InstanceSave ancestor in movingAncestors)
        {
            VariableLocks? locks = _selectedState.GetVariableLocks(ancestor);
            (bool isXLocked, bool isYLocked) = (locks?.IsLocked("X") == true, locks?.IsLocked("Y") == true);
            if (!isXLocked && !isYLocked)
            {
                return default;
            }
            GraphicalUiElement? visual = GetRepresentation(ancestor, offCanvas);
            Matrix3x2 change = remaining * visual.GetCanvasToParentRotation() * Matrix3x2.CreateScale(isXLocked ? 0 : 1, isYLocked ? 0 : 1);
            remaining -= change * visual.GetParentToCanvasRotation();
        }
        return RemoveNoise(remaining * GetRepresentation(instance, offCanvas).GetCanvasToParentRotation());
    }

    private GraphicalUiElement? GetRepresentation(InstanceSave instance, OffCanvasElements offCanvas) =>
        _selectedState.GetOwnerOf(instance) == _selectedState.SelectedElement
            ? _wireframeObjectManager.GetRepresentation(instance, null)
            : offCanvas.GetRepresentation(instance);

    private static Matrix3x2 RemoveNoise(Matrix3x2 matrix)
    {
        return new Matrix3x2(Clean(matrix.M11), Clean(matrix.M12), Clean(matrix.M21), Clean(matrix.M22), 0, 0);

        static float Clean(float value) => Math.Abs(value) < .00001f ? 0 : value;
    }

    /// <inheritdoc/>
    public void RoundPositionMadeFractional(InstanceSave instance, float oldX, float oldY)
    {
        if (_projectManager.GumProjectSave?.RestrictToUnitValues != true)
        {
            return;
        }
        Round("X", oldX);
        Round("Y", oldY);

        void Round(string variableName, float oldValue)
        {
            if (oldValue == MathF.Round(oldValue) &&
                GetCurrentValueForVariable(variableName, instance) is float value && value != MathF.Round(value) &&
                UnitConverter.ConvertToGeneralUnit(GetCurrentValueForVariable(variableName + "Units", instance)).GetIsPixelBased())
            {
                AddToVariable(variableName, MathF.Round(value) - value, instance);
            }
        }
    }

    private IEnumerable<InstanceSave> GetAncestors(InstanceSave instance)
    {
        if (instance.ParentContainer is { } owner && owner != _selectedState.SelectedElement)
        {
            // The canvas shows no representation of another element's instance, so its Parent variable tells.
            // Seen instances are remembered because a file can hold a parent loop.
            HashSet<InstanceSave> seen = new HashSet<InstanceSave> { instance };
            InstanceSave? parent = GetParent(owner, instance);
            while (parent != null && seen.Add(parent))
            {
                yield return parent;
                parent = GetParent(owner, parent);
            }
            yield break;
        }

        for (GraphicalUiElement? parent = _wireframeObjectManager.GetRepresentation(instance)?.Parent as GraphicalUiElement;
            parent != null; parent = parent.Parent as GraphicalUiElement)
        {
            if (parent.Tag is InstanceSave parentInstance)
            {
                yield return parentInstance;
            }
        }
    }

    private static InstanceSave? GetParent(ElementSave owner, InstanceSave instance)
    {
        string? parentPath = owner.DefaultState?.GetValueRecursive(instance.Name + ".Parent") as string;
        return owner.GetInstance(parentPath?.Split('.')[0]);
    }

    public float ModifyVariable(string baseVariableName, float modificationAmount, InstanceSave instanceSave)
    {
        using OffCanvasElements offCanvas = new OffCanvasElements(_pluginManager);
        return ModifyVariable(baseVariableName, modificationAmount, instanceSave, offCanvas, _selectedState.GetVariableLocks(instanceSave));
    }

    /// <inheritdoc/>
    public float AddToVariable(string baseVariableName, float amount, InstanceSave instanceSave)
    {
        using OffCanvasElements offCanvas = new OffCanvasElements(_pluginManager);
        return ModifyVariable(baseVariableName, amount, instanceSave, offCanvas, _selectedState.GetVariableLocks(instanceSave),
            isCanvasMovement: false);
    }

    // The value goes in the instance's own element, which need not be the selected one.
    private float ModifyVariable(string baseVariableName, float modificationAmount, InstanceSave instanceSave, OffCanvasElements offCanvas,
        VariableLocks? locks, bool isCanvasMovement = true)
    {
        using IDisposable unsnapped = _wireframeObjectManager.LayoutWithoutSnapping();
        GetCurrentValueForVariable(baseVariableName, instanceSave, out string nameWithInstance, out object? currentValueAsObject);

        // A value is only found while a state, and so its element, is selected. A custom state
        // (animation preview) is not edited.
        if (_selectedState.CustomCurrentStateSave == null && currentValueAsObject != null &&
            _selectedState.GetOwnerOf(instanceSave) is { } element &&
            _selectedState.GetStateFor(element) is { } stateSave)
        {
            if (locks?.IsLocked(baseVariableName) == true)
            {
                return (float)currentValueAsObject;
            }

            bool isOnCanvas = element == _selectedState.SelectedElement;
            GraphicalUiElement? graphicalUiElement = isOnCanvas
                ? _wireframeObjectManager.GetRepresentation(instanceSave, null)
                : offCanvas.GetRepresentation(instanceSave);
            GraphicalUiElement? rootGue = isOnCanvas ? _wireframeObjectManager.RootGue : offCanvas.GetRoot(element);

            float currentValue = (float)currentValueAsObject;

            string unitsVariableName = baseVariableName + "Units";
            GetCurrentValueForVariable(unitsVariableName, instanceSave, out _, out object? unitsVariableAsObject);

            if (float.IsPositiveInfinity(modificationAmount))
            {
                throw new InvalidOperationException("Cannot be infinite");
            }

            if (isCanvasMovement &&
                (baseVariableName == "Width" || baseVariableName == "Height") &&
                unitsVariableAsObject is DimensionUnitType.Ratio &&
                graphicalUiElement != null)
            {
                return ModifyRatioVariable(baseVariableName, modificationAmount, instanceSave,
                    graphicalUiElement, currentValue, nameWithInstance, stateSave, element, rootGue);
            }

            if (isCanvasMovement)
            {
                modificationAmount = ConvertAmountToPixelAccordingToUnitType(baseVariableName, modificationAmount,
                    unitsVariableAsObject, graphicalUiElement);
            }

            if (float.IsPositiveInfinity(modificationAmount))
            {
                throw new InvalidOperationException("Cannot be infinite");
            }

            if (isCanvasMovement && baseVariableName == "X")
            {
                modificationAmount *= graphicalUiElement.GetXDirection();
            }

            float newValue = currentValue + modificationAmount;
            stateSave.SetValue(nameWithInstance, newValue, instanceSave, "float");

            // Push the dragged instance's own new value onto its live GUE *before* resolving
            // references, so a sibling reference reading a runtime-computed identifier such as
            // AbsoluteWidth (which only exists on a live, laid-out GraphicalUiElement) sees this
            // tick's position rather than the previous one.
            graphicalUiElement?.SetProperty(baseVariableName, newValue);

            ApplyReferencesAfterChange(element, stateSave, rootGue, new List<string> { nameWithInstance });

            PropagateInCategory(nameWithInstance, element);

            return newValue;
        }
        else
        {
            return 0;
        }
    }

    /// <summary>
    /// Handles <see cref="ModifyVariable(string, float, InstanceSave)"/> for a Width/Height whose
    /// units is <see cref="DimensionUnitType.Ratio"/>. A Ratio value's rendered pixel size depends on
    /// every Ratio-typed sibling's value (see <see cref="RatioResizeCalculator"/>), so the dragged
    /// instance's Ratio siblings - other instances sharing its layout parent, with the same axis also
    /// set to Ratio - are adjusted alongside it to keep the drag tracking the cursor.
    /// </summary>
    private float ModifyRatioVariable(string baseVariableName, float modificationAmount, InstanceSave instanceSave,
        GraphicalUiElement graphicalUiElement, float currentValue, string nameWithInstance,
        StateSave stateSave, ElementSave element, GraphicalUiElement? rootGue)
    {
        var ratioSiblings = (graphicalUiElement.Parent?.Children ?? Enumerable.Empty<GraphicalUiElement>())
            .Where(child => child != graphicalUiElement && child.Tag is InstanceSave)
            .Where(child => (baseVariableName == "Width" ? child.WidthUnits : child.HeightUnits) == DimensionUnitType.Ratio)
            .ToList();

        float currentPixelSize = baseVariableName == "Width" ? graphicalUiElement.AbsoluteWidth : graphicalUiElement.AbsoluteHeight;
        List<float> siblingCurrentRatios = ratioSiblings
            .Select(sibling => baseVariableName == "Width" ? sibling.Width : sibling.Height)
            .ToList();

        RatioResizeCalculator.ApplyResize(currentValue, currentPixelSize, modificationAmount, siblingCurrentRatios,
            out float newValue, out float[] siblingNewRatios);

        stateSave.SetValue(nameWithInstance, newValue, instanceSave, "float");
        graphicalUiElement.SetProperty(baseVariableName, newValue);
        List<string> changedNames = new List<string> { nameWithInstance };

        for (int i = 0; i < ratioSiblings.Count; i++)
        {
            InstanceSave siblingInstance = (InstanceSave)ratioSiblings[i].Tag!;
            if (_selectedState.IsVariableLocked(siblingInstance, baseVariableName))
            {
                continue;
            }
            string siblingNameWithInstance = siblingInstance.Name + "." + baseVariableName;

            stateSave.SetValue(siblingNameWithInstance, siblingNewRatios[i], siblingInstance, "float");
            ratioSiblings[i].SetProperty(baseVariableName, siblingNewRatios[i]);
            changedNames.Add(siblingNameWithInstance);
        }

        ApplyReferencesAfterChange(element, stateSave, rootGue, changedNames);

        PropagateInCategory(nameWithInstance, element);

        for (int i = 0; i < ratioSiblings.Count; i++)
        {
            InstanceSave siblingInstance = (InstanceSave)ratioSiblings[i].Tag!;
            PropagateInCategory(siblingInstance.Name + "." + baseVariableName, element);
        }

        return newValue;
    }

    /// <inheritdoc/>
    public void ApplyReferencesAfterChange(string baseVariableName, InstanceSave? instanceSave)
    {
        if (_selectedState.SelectedElement is { } element && _selectedState.SelectedStateSave is { } stateSave)
        {
            string name = instanceSave == null ? baseVariableName : instanceSave.Name + "." + baseVariableName;
            ApplyReferencesAfterChange(element, stateSave, _wireframeObjectManager.RootGue, new List<string> { name });
        }
    }

    private static void ApplyReferencesAfterChange(ElementSave element, StateSave stateSave, GraphicalUiElement? rootGue,
        List<string> changedNames)
    {
        // Only the graph of the default state is cached.
        VariableReferenceGraph graph = stateSave == element.DefaultState
            ? VariableReferenceGraph.GetFor(element)
            : VariableReferenceGraph.GetForState(element, stateSave);
        if (!graph.HasRows || !HasReferenceInvolving(graph, element, changedNames))
        {
            return;
        }
        int passes = 1 + CountRowsReadingLaterResult(graph, element);
        for (int i = 0; i < passes; i++)
        {
            ElementSaveExtensions.ApplyVariableReferences(element, stateSave, rootGue);
        }
        rootGue?.ApplyVariableReferences(stateSave);
    }

    // This runs on every step of a drag, so the lines are evaluated only when one can give a new value: it reads a changed
    // variable or the layout, or it writes a changed variable and so replaces the dragged value.
    private static bool HasReferenceInvolving(VariableReferenceGraph graph, ElementSave element, List<string> changedNames)
    {
        HashSet<string> names = VariableReferenceCascade.WithExposedNames(element, changedNames);
        List<ReferenceRow> affected = new List<ReferenceRow>();
        graph.FindAffectedRows(names, affected);
        string elementName = ElementReference.GetQualifiedName(element, element.Name);
        return affected.Count > 0 ||
            graph.OrderedRows.Any(row => names.Contains(row.WrittenName) || row.ElementReads.Contains(elementName));
    }

    // The graph does not order a line that reads an exposed name (PicWidth) after the line that writes the variable behind
    // it (Pic.Width). Each such line needs one more pass to see the new value.
    private static int CountRowsReadingLaterResult(VariableReferenceGraph graph, ElementSave element)
    {
        if (graph.OrderedRows.Count < 2 || element.DefaultState?.Variables.Any(item => !string.IsNullOrEmpty(item.ExposedAsName)) != true)
        {
            return 0;
        }

        int count = 0;
        HashSet<string> writtenLater = new HashSet<string>();
        foreach (ReferenceRow row in graph.OrderedRows.Reverse())
        {
            if (row.Reads.Any(writtenLater.Contains))
            {
                count++;
            }
            writtenLater.UnionWith(VariableReferenceCascade.WithExposedNames(element, new[] { row.WrittenName }));
        }
        return count;
    }

    // The selected category belongs to the selected element; another element is edited in its default state.
    private void PropagateInCategory(string variableName, ElementSave element)
    {
        if (element == _selectedState.SelectedElement)
        {
            _variableInCategoryPropagationLogic.PropagateVariablesInCategory(variableName, element,
                _selectedState.SelectedStateCategorySave);
        }
    }


    public float ModifyVariable(string baseVariableName, float modificationAmount, ElementSave elementSave) =>
        ModifyVariable(baseVariableName, modificationAmount, elementSave, isCanvasMovement: true);

    /// <inheritdoc/>
    public float AddToVariable(string baseVariableName, float amount, ElementSave elementSave) =>
        ModifyVariable(baseVariableName, amount, elementSave, isCanvasMovement: false);

    private float ModifyVariable(string baseVariableName, float modificationAmount, ElementSave elementSave, bool isCanvasMovement)
    {
        using IDisposable unsnapped = _wireframeObjectManager.LayoutWithoutSnapping();
        object? currentValueAsObject = GetCurrentValueForVariable(baseVariableName, null);

        // Selecting only a category leaves no state selected, so there is no value to move.
        if (currentValueAsObject == null || _selectedState.SelectedStateSave is not { } selectedStateSave)
        {
            return 0;
        }

        float currentValue = (float)currentValueAsObject;
        if (_selectedState.IsVariableLocked(null, baseVariableName))
        {
            return currentValue;
        }

        string unitsVariableName = baseVariableName + "Units";
        GetCurrentValueForVariable(unitsVariableName, null, out _, out object? unitsVariableAsObject);

        if (isCanvasMovement)
        {
            modificationAmount = ConvertAmountToPixelAccordingToUnitType(baseVariableName, modificationAmount, unitsVariableAsObject,
                _wireframeObjectManager.GetRepresentation(elementSave));
        }

        float newValue = currentValue + modificationAmount;
        selectedStateSave.SetValue(baseVariableName, newValue, null, "float");


        var ipso = _wireframeObjectManager.GetRepresentation(elementSave);
        ipso?.SetProperty(baseVariableName, newValue);

        ApplyReferencesAfterChange(elementSave, selectedStateSave, _wireframeObjectManager.RootGue, new List<string> { baseVariableName });

        _variableInCategoryPropagationLogic.PropagateVariablesInCategory(baseVariableName,
            elementSave,
            _selectedState.SelectedStateCategorySave);

        return newValue;
    }


    public object? GetCurrentValueForVariable(string baseVariableName, InstanceSave? instanceSave)
    {
        string throwaway;
        object? currentValueAsObject;
        GetCurrentValueForVariable(baseVariableName, instanceSave, out throwaway, out currentValueAsObject);
        return currentValueAsObject;
    }

    /// <summary>
    /// Returns the current value for a variable, considering inheritance and states. It returns the "effective" value of the variable.
    /// This value is in the current object's units.
    /// </summary>
    /// <param name="baseVariableName"></param>
    /// <param name="instanceSave"></param>
    /// <param name="nameWithInstance"></param>
    /// <param name="currentValue"></param>
    /// <returns></returns>
    private object? GetCurrentValueForVariable(string baseVariableName, InstanceSave? instanceSave, out string nameWithInstance, out object? currentValue)
    {
        nameWithInstance = baseVariableName;

        currentValue = null;

        StateSave? stateSave = _selectedState.SelectedStateSave;
        if (instanceSave != null)
        {
            nameWithInstance = instanceSave.Name + "." + baseVariableName;
            stateSave = _selectedState.GetOwnerOf(instanceSave) is { } owner ? _selectedState.GetStateFor(owner) : null;
        }
        currentValue = stateSave?.GetValueRecursive(nameWithInstance);

        return currentValue;
    }

    private float ConvertAmountToPixelAccordingToUnitType(string baseVariableName, float amount, object? unitsVariableAsObject,
        GraphicalUiElement? ipso)
    {
        if (unitsVariableAsObject is DimensionUnitType.AbsoluteMultipliedByFontScale)
        {
            // Rendered pixel size = raw Width/Height * GlobalFontScale (see
            // GraphicalUiElement.UpdateDimensions's AbsoluteMultipliedByFontScale case), so a raw 1:1
            // pixel-to-value mapping (correct for plain Absolute) over-scales the drag by GlobalFontScale.
            return GraphicalUiElement.GlobalFontScale == 0 ? 0 : amount / GraphicalUiElement.GlobalFontScale;
        }

        if (unitsVariableAsObject is DimensionUnitType.ScreenPixel)
        {
            // Size on the canvas = raw Width/Height / camera zoom, read from the same camera as the layout reads it.
            return amount * ((ipso?.EffectiveManagers ?? ISystemManagers.Default)?.Renderer.Camera.Zoom ?? 1);
        }

        GeneralUnitType generalUnitType = UnitConverter.ConvertToGeneralUnit(unitsVariableAsObject);

        float xAmount;
        float yAmount;

        if (baseVariableName == "X" || baseVariableName == "Width")
        {
            xAmount = amount;
            yAmount = 0;
        }
        else
        {
            xAmount = 0;
            yAmount = amount;
        }

        if (generalUnitType.GetIsPixelBased())
        {
            return amount * generalUnitType.GetYDirection();
        }
        else
        {

            float parentWidth;
            float parentHeight;
            float fileWidth;
            float fileHeight;
            float outX;
            float outY;


            // Nothing can be measured for an object without a visual, such as one whose type is missing.
            if (ipso == null)
            {
                return 0;
            }
            var project = _projectManager.GetLoadedProject();
            ipso.GetFileWidthAndHeightOrDefault(out fileWidth, out fileHeight);
            ipso.GetParentWidthAndHeight(
                project.DefaultCanvasWidth, project.DefaultCanvasHeight,
                out parentWidth, out parentHeight);

            var unitsVariable = UnitConverter.ConvertToGeneralUnit(unitsVariableAsObject);

            UnitConverter.Self.ConvertToUnitTypeCoordinates(xAmount, yAmount, unitsVariable, unitsVariable,
                ipso.Width, ipso.Height,
                parentWidth, parentHeight,
                fileWidth, fileHeight,
                out outX, out outY);

            if (generalUnitType == GeneralUnitType.PercentageOfFile &&
                // If using the entire texture, the TextureWidth and TextureHeight values are ignored
                ipso.TextureAddress != TextureAddress.EntireTexture)
            {
                // need to amplify the value based on the ratio of what is displayed to the file size
                if (baseVariableName == "Width")
                {
                    var ratio = ipso.TextureWidth / fileWidth;

                    if (float.IsPositiveInfinity(ratio) == false && ratio != 0)
                    {
                        outX /= ratio;
                    }
                }
                if (baseVariableName == "Height")
                {
                    var ratio = ipso.TextureHeight / fileHeight;
                    if (float.IsPositiveInfinity(ratio) == false && ratio != 0)
                    {
                        outY /= ratio;
                    }
                }
            }

            // Values can become infinite. For example, if the Units is percent and the parent has a width or height of 0, then the value will be infinite.
            if (float.IsPositiveInfinity(outX) || float.IsNegativeInfinity(outX))
            {
                outX = 0;
            }
            if (float.IsPositiveInfinity(outY) || float.IsNegativeInfinity(outY))
            {
                outY = 0;
            }

            if (baseVariableName == "X" || baseVariableName == "Width")
            {
                return outX;
            }
            else
            {
                return outY;
            }
        }
    }


    #endregion

    #region Category


    public StateSaveCategory AddCategory(IStateContainer objectToAddTo, string name)
    {
        if (objectToAddTo == null)
        {
            throw new Exception("Could not add category " + name + " because no element or behavior is selected");
        }



        StateSaveCategory category = _stateCreationLogic.AddCategory(objectToAddTo, name);

        // September 20, 2018
        // Not sure why we have
        // this category add itself
        // as a variable to the default
        // state. States can't set other
        // states, and I don't think the rest
        // of Gum depends on this. Commenting it
        // out to see.
        // Update - even though the element can't set
        // it's own categorized state in the default state,
        // instances use this variable to determine if a variable
        // should be shown.
        if (objectToAddTo is ElementSave elementToAddTo)
        {
            AddCategoryStateVariable(elementToAddTo, category.Name);
        }
        else if(objectToAddTo is BehaviorSave behaviorSave)
        {
            var componentsUsingBehavior = ObjectFinder.Self.GetElementsReferencing(behaviorSave).ToHashSet();

            foreach(var component in componentsUsingBehavior)
            {
                var newCategories = _componentBehaviorLogic.AddCategoriesFromBehavior(behaviorSave, component);
                AnnounceCategoriesFromBehavior(component, newCategories);

                _fileCommands.TryAutoSaveElement(component);
            }
        }

        _guiCommands.RefreshStateTreeView();

        _pluginManager.CategoryAdd(category);

        _fileCommands.TryAutoSaveCurrentObject();

        return category;
    }

    /// <inheritdoc/>
    public void AddCategoryStateVariable(ElementSave element, string categoryName)
    {
        if (_stateCreationLogic.AddCategoryStateVariable(element, categoryName) is { } variable)
        {
            variable.CustomTypeConverter = new Gum.PropertyGridHelpers.Converters.AvailableStatesConverter(categoryName, _selectedState);
        }
    }

    #endregion

    #region Behavior

    public BehaviorInstanceSave AddInstance(BehaviorSave behaviorToAddTo, string name, string? type = null, string? parentName = null)
    {
        if (behaviorToAddTo == null)
        {
            throw new Exception("Could not add instance named " + name + " because no element is selected");
        }


        var instanceSave = new BehaviorInstanceSave();
        instanceSave.Name = name;
        //instanceSave.ParentContainer = elementToAddTo;
        instanceSave.BaseType = type ?? StandardElementsManager.Self.DefaultType;
        behaviorToAddTo.RequiredInstances.Add(instanceSave);

        _pluginManager.BehaviorInstanceAdd(behaviorToAddTo, instanceSave);

        _guiCommands.RefreshElementTreeView(behaviorToAddTo);

        _wireframeObjectManager.RefreshAll(true);
        //_selectedState.SelectedInstance = instanceSave;

        // Set the parent before adding the instance in case plugins want to reject the creation of the object...
        //if (!string.IsNullOrEmpty(parentName))
        //{
        //    elementToAddTo.DefaultState.SetValue($"{instanceSave.Name}.Parent", parentName, "string");
        //}

        // We need to call InstanceAdd before we select the new object - the Undo manager expects it
        //_pluginManager.InstanceAdd(elementToAddTo, instanceSave);

        // a plugin may have removed this instance. If so, we need to refresh the tree node again:
        //if (elementToAddTo.Instances.Contains(instanceSave) == false)
        //{
        //    _guiCommands.RefreshElementTreeView(elementToAddTo);
        //    _wireframeObjectManager.RefreshAll(true);

        //    // August 2, 2022 - this is currently returned even if a plugin
        //    // removes the new instance. Should it be? Will it causes NullReferenceExceptions
        //    // on systems which always expect this to be non-null? Unsure....
        //    // August 4, 2022 - nope, this already is causing problems, we should return null.
        //    instanceSave = null;
        //}
        //else
        {
            _selectedState.SelectedInstance = instanceSave;
        }

        _fileCommands.TryAutoSaveBehavior(behaviorToAddTo);

        return instanceSave;
    }

    public void AddBehaviorTo(BehaviorSave behavior, ComponentSave componentSave, bool performSave = true)
    {
        AddBehaviorTo(behavior.Name, componentSave, performSave);
    }

    public void AddBehaviorTo(string? behaviorName, ComponentSave componentSave, bool performSave = true)
    {
        var project = _projectManager.GetLoadedProject();
        var behaviorSave = project.Behaviors.FirstOrDefault(item => item.Name == behaviorName);

        if(behaviorSave != null)
        {
            var newCategories = _componentBehaviorLogic.AddBehavior(componentSave, behaviorSave);
            AnnounceCategoriesFromBehavior(componentSave, newCategories);

            _pluginManager.BehaviorReferencesChanged(componentSave);

            _guiCommands.PrintOutput($"Added behavior \"{behaviorName}\" to \"{componentSave}\"");

            if (performSave)
            {
                _fileCommands.TryAutoSaveElement(componentSave);
            }
        }
    }

    /// <summary>
    /// Does what the tool adds around the categories <see cref="IComponentBehaviorLogic"/> created: the state
    /// dropdown on each category's selector variable, the tree refresh and the category-add plugin event.
    /// </summary>
    private void AnnounceCategoriesFromBehavior(ElementSave element, IReadOnlyList<StateSaveCategory> newCategories)
    {
        foreach (var category in newCategories)
        {
            var variable = element.DefaultState?.Variables.FirstOrDefault(item => item.Name == category.Name + "State");
            if (variable != null)
            {
                variable.CustomTypeConverter = new Gum.PropertyGridHelpers.Converters.AvailableStatesConverter(category.Name, _selectedState);
            }

            _guiCommands.RefreshStateTreeView();

            _pluginManager.CategoryAdd(category);

            _fileCommands.TryAutoSaveCurrentObject();
        }
    }


    #endregion


}
