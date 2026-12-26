using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Diagnostics;
using Gum.Managers;
using Gum.Messages;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using System;
using System.Collections.Generic;
using System.Linq;
using ToolsUtilities;

namespace Gum.Logic;

#region Copy Type

public enum CopyType
{
    InstanceOrElement = 1,
    State = 2,
    Category = 3,
}

public enum TopOrRecursive
{
    Top,
    Recursive
}

public class CopiedData
{
    /// <summary>
    /// The instances which were selected when the user pressed COPY
    /// </summary>
    public List<InstanceSave> CopiedInstancesSelected = new List<InstanceSave>();
    /// <summary>
    /// The instances which were selected along with all children of the selected instances.
    /// </summary>
    public List<InstanceSave> CopiedInstancesRecursive = new List<InstanceSave>();
    public List<StateSave> CopiedStates = new List<StateSave>();
    /// <summary>
    /// The category of the first of <see cref="CopiedStates"/> when instances were copied with one of its states
    /// selected, otherwise null. Another category can have a state of the same name.
    /// </summary>
    public string? CopiedStateCategoryName = null;
    /// <summary>
    /// The source element's states that are not in <see cref="CopiedStates"/>, when instances were copied. A paste into the
    /// same element gives the copy its values in these states too.
    /// </summary>
    public List<CopiedState> CopiedOtherStates = new List<CopiedState>();
    /// <summary>
    /// Cloned default states of the source element's BaseType chain — kept separate
    /// from <see cref="CopiedStates"/> (which holds the source's OWN selected state)
    /// so paste can filter base-level variables that are owned by reachable
    /// VariableReferences (same logic as the GUM0002 check). Directly-authored
    /// variables on the source's own state pass through untouched.
    /// </summary>
    public List<StateSave> CopiedBaseElementDefaultStates = new List<StateSave>();
    /// <summary>
    /// Qualified item names (variable names like <c>"TextInstance.FontSize"</c> and/or
    /// the list-marker <c>"TextInstance.VariableReferences"</c>) owned by reachable
    /// categorized states on the source instance — covering refs, direct scalars on
    /// those states, and the matched VariableReferences rows themselves. Used to drop
    /// items from base-element captures at paste time so the new instance picks up
    /// the active categorized state instead of the source's base-level orphans.
    /// See <c>ElementSaveExtensions.GetItemNamesOwnedByReachableCategorizedStates</c>.
    /// </summary>
    public HashSet<string> CopiedNamesOwnedByReachableStates = new HashSet<string>(StringComparer.Ordinal);
    /// <summary>
    /// Names of copied instances (top-level or nested) whose tree node was expanded at copy time.
    /// Paste expands the corresponding new instance's node when its name is in this set, so pasting an
    /// expanded parent leaves the new copy expanded too instead of defaulting to collapsed.
    /// </summary>
    public HashSet<string> CopiedExpandedInstanceNames = new HashSet<string>(StringComparer.Ordinal);
    public ElementSave? CopiedElement = null;
    public StateSaveCategory? CopiedCategory = null;
}

#endregion

public class CopyPasteLogic : ICopyPasteLogic
{
    #region Fields/Properties

    private readonly ISelectedState _selectedState;
    private readonly IElementCommands _elementCommands;
    private readonly IDialogService _dialogService;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly ICopyPasteProjectCommands _projectCommands;
    private readonly IUndoManager _undoManager;
    private readonly IDeleteLogic _deleteLogic;
    private readonly ICopyPastePluginNotifier _copyPastePluginNotifier;
    private readonly IAddDestinationTracker _addDestinationTracker;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly ICopyPasteProjectProvider _copyPasteProjectProvider;
    private readonly IStandardElementsManagerGumTool _standardElementsManagerGumTool;
    // Lazy: ElementTreeViewManager (the IElementTreeRoots implementation) takes ICopyPasteLogic in its
    // own constructor, so resolving IElementTreeRoots directly here would cycle back through this class
    // during DI construction. Deferring resolution to first use breaks the cycle.
    private readonly Lazy<IElementTreeRoots> _elementTreeRoots;
    private readonly IRenameLogic _renameLogic;
    private readonly IOutputManager _outputManager;
    private readonly IMovedInstanceReferenceDropper _movedInstanceReferenceDropper;
    private readonly IComponentExtractionLogic _componentExtraction;
    private readonly IProjectRestrictions _projectRestrictions;
    private readonly IElementDuplicateRestrictions _elementDuplicateRestrictions;
    private readonly IExposedNameSync _exposedNameSync;
    private readonly IVariableReferenceLogic _variableReferenceLogic;
    private readonly InstanceCopyLogic _instanceCopy;
    private readonly InstanceRemovalRule _instanceRemovalRule;

    // The screen or component the last cut took, which the next paste on a folder moves. Null when
    // the last copy or cut was anything else, or the cut element was already moved.
    private ElementSave? _cutElement;

    public CopiedData CopiedData { get; private set; } = new CopiedData();

    CopyType _copyType;

    #endregion

    #region Constructor
    public CopyPasteLogic(ISelectedState selectedState,
        IElementCommands elementCommands,
        IDialogService dialogService,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        ICopyPasteProjectCommands projectCommands,
        IUndoManager undoManager,
        IDeleteLogic deleteLogic,
        ICopyPastePluginNotifier copyPastePluginNotifier,
        IWireframeObjectManager wireframeObjectManager,
        IAddDestinationTracker addDestinationTracker,
        ICopyPasteProjectProvider copyPasteProjectProvider,
        IStandardElementsManagerGumTool standardElementsManagerGumTool,
        Lazy<IElementTreeRoots> elementTreeRoots,
        ICircularReferenceManager circularReferenceManager,
        IRenameLogic renameLogic,
        IOutputManager outputManager,
        IMovedInstanceReferenceDropper movedInstanceReferenceDropper,
        IComponentExtractionLogic componentExtraction,
        IProjectRestrictions projectRestrictions,
        IElementDuplicateRestrictions elementDuplicateRestrictions,
        IExposedNameSync exposedNameSync,
        IVariableReferenceLogic variableReferenceLogic
        )
    {
        _variableReferenceLogic = variableReferenceLogic;
        _exposedNameSync = exposedNameSync;
        _instanceCopy = new InstanceCopyLogic(circularReferenceManager);
        _instanceRemovalRule = new InstanceRemovalRule();
        _projectRestrictions = projectRestrictions;
        _elementDuplicateRestrictions = elementDuplicateRestrictions;
        _movedInstanceReferenceDropper = movedInstanceReferenceDropper;
        _componentExtraction = componentExtraction;
        _renameLogic = renameLogic;
        _outputManager = outputManager;
        _wireframeObjectManager = wireframeObjectManager;
        _selectedState = selectedState;
        _elementCommands = elementCommands;
        _dialogService = dialogService;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _projectCommands = projectCommands;
        _undoManager = undoManager;
        _deleteLogic = deleteLogic;
        _copyPastePluginNotifier = copyPastePluginNotifier;
        _addDestinationTracker = addDestinationTracker;
        _copyPasteProjectProvider = copyPasteProjectProvider;
        _standardElementsManagerGumTool = standardElementsManagerGumTool;
        _elementTreeRoots = elementTreeRoots;
    }

    #endregion

    #region Copy
    public void OnCopy(CopyType copyType)
    {
        StoreCopiedObject(copyType, _selectedState, _selectedState.SelectedInstances.ToList());

        _addDestinationTracker.MarkSelectionUnchanged();
    }


    /// <param name="instances">The selected instances to take.</param>
    /// <param name="canTakeChild">Which of their children come along; null for all.</param>
    private void StoreCopiedObject(CopyType copyType, ISelectedState selectedState, List<InstanceSave> instances,
        Func<InstanceSave, bool>? canTakeChild = null)
    {
        _copyType = copyType;
        _cutElement = null;
        CopiedData.CopiedElement = null;
        CopiedData.CopiedInstancesRecursive.Clear();
        CopiedData.CopiedStates.Clear();
        CopiedData.CopiedOtherStates.Clear();
        CopiedData.CopiedBaseElementDefaultStates.Clear();
        CopiedData.CopiedNamesOwnedByReachableStates.Clear();
        CopiedData.CopiedCategory = null;

        if (copyType == CopyType.InstanceOrElement)
        {
            if (instances.Count != 0)
            {
                StoreCopiedInstances(selectedState, instances, canTakeChild);
            }
            else if (selectedState.SelectedElement != null)
            {
                StoreCopiedElementSave();
            }
        }
        else if (copyType == CopyType.State)
        {
            StoreCopiedState();
        }
        else if (copyType == CopyType.Category)
        {
            StoreCopiedCategory();
        }
    }

    private void StoreCopiedCategory()
    {
        if (_selectedState.SelectedStateCategorySave != null)
        {
            CopiedData.CopiedCategory = _selectedState.SelectedStateCategorySave.Clone();
        }
    }

    private void StoreCopiedState()
    {
        if (_selectedState.SelectedStateSave != null)
        {
            CopiedData.CopiedStates.Clear();
            CopiedData.CopiedStates.Add(_selectedState.SelectedStateSave.Clone());
        }
    }

    private void StoreCopiedInstances(ISelectedState selectedState, List<InstanceSave> instances, Func<InstanceSave, bool>? canTakeChild)
    {
        if (instances.Any())
        {
            var element = selectedState.SelectedElement;

            var state = selectedState.SelectedStateSave;

            // a state may not be selected if the user selected a category.
            if (state == null)
            {
                state = element?.DefaultState;
            }

            List<StateSave> states = new List<StateSave>();
            if (state != null)
            {
                states.Add(state);
            }
            if (selectedState.SelectedStateCategorySave != null && selectedState.SelectedStateSave != null && element != null)
            {
                // it's categorized, so add the default:
                states.Add(element.GetDefaultStateOrThrow());
            }

            CapturedInstances captured = _instanceCopy.Capture(element, states, instances, canTakeChild);

            // A clone is a new object the tree has never tagged a node with, so this reads the originals.
            CopiedData.CopiedExpandedInstanceNames.Clear();
            var elementTreeNode = _elementTreeRoots.Value.GetTreeNodeFor(element);
            if (elementTreeNode != null)
            {
                foreach (var instance in captured.Originals)
                {
                    var instanceTreeNode = elementTreeNode.GetTreeNodeFor(instance);
                    if (instanceTreeNode != null && instanceTreeNode.IsExpanded)
                    {
                        CopiedData.CopiedExpandedInstanceNames.Add(instance.Name);
                    }
                }
            }

            CopiedData.CopiedInstancesSelected = instances.ToList();
            CopiedData.CopiedInstancesRecursive = captured.Instances;
            CopiedData.CopiedStates = captured.States;
            CopiedData.CopiedStateCategoryName = captured.FirstStateCategoryName;
            CopiedData.CopiedOtherStates = captured.OtherStates;
            CopiedData.CopiedBaseElementDefaultStates = captured.BaseElementDefaultStates;
            CopiedData.CopiedNamesOwnedByReachableStates = captured.NamesOwnedByReachableStates;
        }
    }

    private void StoreCopiedElementSave()
    {
        if (_selectedState.SelectedElement != null)
        {
            if (_selectedState.SelectedElement is ScreenSave)
            {
                CopiedData.CopiedElement = ((ScreenSave)_selectedState.SelectedElement).Clone();
            }
            else if (_selectedState.SelectedElement is ComponentSave)
            {
                CopiedData.CopiedElement = ((ComponentSave)_selectedState.SelectedElement).Clone();
            }
        }
    }

    #endregion

    /// <inheritdoc/>
    public void OnDuplicate(CopyType copyType)
    {
        OnCopy(copyType);
        OnPaste(copyType, TopOrRecursive.Recursive);
    }

    public void OnCut(CopyType copyType)
    {
        List<InstanceSave> selected = _selectedState.SelectedInstances.ToList();
        if (copyType == CopyType.InstanceOrElement && _instanceRemovalRule.GetWhyCannotRemoveAny(selected) is { } whyNot)
        {
            // Nothing is cut, so what was copied before stays.
            _dialogService.ShowMessage(whyNot, selected.Count == 1 ? "Cut Instance" : "Cut Instances");
            return;
        }

        // The removal below is what Ctrl+Z must bring back, so the whole cut records as one action
        // the way Delete and Paste do (#4691).
        using var undoLock = _undoManager.RequestLock();
        using IDisposable saveBatch = _fileCommands.BeginAutoSaveBatch();

        StoreCopiedObject(copyType, _selectedState, selected.Where(CanRemove).ToList(), CanRemove);
        foreach (InstanceSave inherited in selected.Where(item => !CanRemove(item)))
        {
            _guiCommands.PrintOutput(_instanceRemovalRule.GetWhyCannotRemove(inherited)!);
        }

        _addDestinationTracker.MarkSelectionUnchanged();

        ElementSave? sourceElement = _selectedState.SelectedElement;

        if(sourceElement != null)
        {
            if (CopiedData.CopiedInstancesRecursive.Any())
            {
                foreach (var clone in CopiedData.CopiedInstancesRecursive)
                {
                    // copied instances is a clone, so need to find by name:
                    var originalForCopy = sourceElement.Instances.FirstOrDefault(item => item.Name == clone.Name);
                    if (originalForCopy != null)
                    {
                        // Pasting it back brings what derived elements set on it and put in it back too.
                        _deleteLogic.RemoveInstanceKeepingInheritingValues(originalForCopy, sourceElement);
                    }
                }

                _fileCommands.TryAutoSaveElement(sourceElement);
                _wireframeObjectManager.RefreshAll(true);
                _guiCommands.RefreshVariables();
                _guiCommands.RefreshElementTreeView();
            }
        }


        // A cut element stays where it is until a paste on a folder moves it, so cutting and never
        // pasting loses nothing.
        if (CopiedData.CopiedElement != null)
        {
            _cutElement = sourceElement;
        }
    }

    private bool CanRemove(InstanceSave instance) => _instanceRemovalRule.GetWhyCannotRemove(instance) == null;

    #region Paste

    public void OnPaste(CopyType copyType, TopOrRecursive topOrRecursive = TopOrRecursive.Recursive)
    {
        ////////////////////Early Out
        if (_copyType != copyType)
        {
            return;
        }

        if (_copyType == CopyType.InstanceOrElement && _cutElement != null)
        {
            MoveCutElement(_cutElement);
            return;
        }

        using var undoLock = _undoManager.RequestLock();
        // A paste saves its target element at more than one step: one write once all are done (#8417).
        using IDisposable saveBatch = _fileCommands.BeginAutoSaveBatch();

        // To make sure we didn't copy one type and paste another
        if (_copyType == CopyType.InstanceOrElement)
        {
            if (CopiedData.CopiedElement != null)
            {
                PasteCopiedElement();

            }
            // We need to both duplicate the InstanceSave, but we also need to duplicate all of the variables
            // that use the copied InstanceSave.
            else if (CopiedData.CopiedInstancesRecursive.Count != 0)
            {
                PasteCopiedInstanceSaves(topOrRecursive);
            }
        }
        else if (_copyType == CopyType.State && CopiedData.CopiedStates?.Count > 0)
        {
            PastedCopiedState();
        }
        else if (_copyType == CopyType.Category && CopiedData.CopiedCategory != null)
        {
            PasteCopiedCategory();
        }

    }

    private void PasteCopiedCategory()
    {
        var targetElement = _selectedState.SelectedElement;
        // OnPaste only gets here with a copied category.
        var copiedCategory = CopiedData.CopiedCategory;

        if (targetElement == null || copiedCategory == null)
        {
            return;
        }

        StateSaveCategory newCategory = copiedCategory.Clone();
        newCategory.Name = StringFunctions.MakeStringUnique(
            newCategory.Name,
            targetElement.Categories.Select(item => item.Name));

        foreach (var state in newCategory.States)
        {
            state.ParentContainer = targetElement;
            _exposedNameSync.SyncState(targetElement, state);
        }

        targetElement.Categories.Add(newCategory);
        _elementCommands.AddCategoryStateVariable(targetElement, newCategory.Name);
        _copyPastePluginNotifier.CategoryAdd(newCategory);
        _variableReferenceLogic.ApplyPastedReferences(targetElement, newCategory.States);

        var targetInstanceNames = new HashSet<string>(targetElement.Instances.Select(item => item.Name));
        var missingInstanceNames = newCategory.States
            .SelectMany(state => state.Variables)
            .Select(variable => variable.SourceObject)
            .Where(name => !string.IsNullOrEmpty(name) && !targetInstanceNames.Contains(name))
            .Distinct()
            .ToList();

        _guiCommands.RefreshStateTreeView();
        _fileCommands.TryAutoSaveElement(targetElement);

        if (missingInstanceNames.Count > 0)
        {
            string message =
                $"The category \"{newCategory.Name}\" was pasted, but the following instance(s) " +
                $"referenced by its states do not exist on \"{targetElement.Name}\". " +
                $"These variables were copied but will not apply until matching instances exist:\n\n" +
                string.Join("\n", missingInstanceNames);

            _dialogService.ShowMessage(message, "Pasted category has missing instance references");
        }
    }

    private void PasteCopiedInstanceSaves(TopOrRecursive topOrRecursive)
    {
        var selectedElement = _selectedState.SelectedElement;
        List<InstanceSave> pasted = new List<InstanceSave>();

        if (selectedElement == null)
        {
            _dialogService.ShowMessage("Select a target Screen or component to paste the copied instance(s).");
        }
        else if (topOrRecursive == TopOrRecursive.Recursive)
        {
            pasted = PasteInstanceSaves(CopiedData.CopiedInstancesRecursive, CopiedData.CopiedStates, selectedElement, _selectedState.SelectedInstance,
                baseElementDefaultStates: CopiedData.CopiedBaseElementDefaultStates,
                itemsOwnedByReachableStates: CopiedData.CopiedNamesOwnedByReachableStates,
                instancesToSelectAfterPaste: CopiedData.CopiedInstancesSelected,
                expandedInstanceNames: CopiedData.CopiedExpandedInstanceNames);
        }
        else
        {
            pasted = PasteInstanceSaves(CopiedData.CopiedInstancesSelected, CopiedData.CopiedStates, selectedElement, _selectedState.SelectedInstance,
                baseElementDefaultStates: CopiedData.CopiedBaseElementDefaultStates,
                itemsOwnedByReachableStates: CopiedData.CopiedNamesOwnedByReachableStates,
                expandedInstanceNames: CopiedData.CopiedExpandedInstanceNames);
        }

        // A refused paste changes nothing.
        if (selectedElement != null && pasted.Count > 0)
        {
            _elementCommands.SortVariables(selectedElement);
            _fileCommands.TryAutoSaveElement(selectedElement);
        }
    }

    private void PastedCopiedState()
    {
        var container = _selectedState.SelectedElement;
        var targetCategory = _selectedState.SelectedStateCategorySave;

        /////////////////////Early Out//////////////////
        if (container == null)
        {
            return;
        }
        // States are only pasted into a category; the Default state has none.
        if (targetCategory == null)
        {
            _dialogService.ShowMessage("Select a state category to paste the state into.", "Failed to paste state");
            return;
        }
        //////////////////End Early Out////////////////

        StateSave copiedState = CopiedData.CopiedStates.First();

        var validationResponse = ValidateStatePaste(targetCategory, container, copiedState);

        if (validationResponse.Succeeded == false)
        {
            _dialogService.ShowMessage(validationResponse.Message, "Failed to paste state");
        }
        else
        {
            // Duplicate shares this routine; a paste adds at the end because the source may be in another category.
            StateSave newState = _elementCommands.AddCopyOfState(container, targetCategory, copiedState);
            _selectedState.SelectedStateSave = newState;
            _variableReferenceLogic.ApplyPastedReferences(container, new[] { newState });
        }
    }

    private GeneralResponse ValidateStatePaste(StateSaveCategory targetCategory, ElementSave targetElement, StateSave newState)
    {
        var toReturn = GeneralResponse.SuccessfulResponse;

        if (targetCategory.States.Count > 0)
        {
            HashSet<string> existingVariables = targetCategory.States.SelectMany(item => item.Variables.Select(variable => variable.Name)).ToHashSet();

            var newVariablesNotPresentInTarget = newState.Variables
                .Where(item => !existingVariables.Contains(item.Name))
                .ToArray();

            if (newVariablesNotPresentInTarget.Length > 0)
            {
                toReturn.Succeeded = false;

                string variableVariables = newVariablesNotPresentInTarget.Length == 1 ? "variable" : "variables";
                string isAre = newVariablesNotPresentInTarget.Length == 1 ? "is" : "are";

                toReturn.Message = $"The state \"{newState.Name}\" can not be pasted in \"{targetCategory.Name}\" because " +
                    $"the state has the following {variableVariables} which {isAre} not already set in the category:\n";

                foreach (var item in newVariablesNotPresentInTarget)
                {
                    toReturn.Message += item.Name + "\n";
                }
            }
        }

        if (toReturn.Succeeded)
        {
            var newStateVariableNames = newState.Variables.Select(item => item.Name).ToArray();

            List<string> newUnsupportedVariables = new List<string>();

            foreach (var variableName in newStateVariableNames)
            {
                // this variable better exist..somewhere:
                var existingVariable = targetElement.GetDefaultStateOrThrow().GetVariableRecursive(variableName);

                if (existingVariable == null)
                {
                    newUnsupportedVariables.Add(variableName);
                }
            }

            if (newUnsupportedVariables.Count > 0)
            {
                toReturn.Succeeded = false;

                toReturn.Message = $"The state \"{newState.Name}\" can not be pasted in \"{targetCategory.Name}\" because " +
                    $"the state has the following unsupported variable(s):\n";

                foreach (var variableName in newUnsupportedVariables)
                {
                    toReturn.Message += variableName + "\n";
                }
            }
        }

        return toReturn;
    }

    /// <summary>
    /// Pastes copies of the argument instancesToCopy into the targetElement. An instance that the Contained Type
    /// of its new parent refuses is left out with its children, and Output says why.
    /// </summary>
    /// <param name="instancesToCopy"></param>
    /// <param name="copiedStates"></param>
    /// <param name="targetElement"></param>
    /// <param name="selectedInstance"></param>
    /// <param name="forcedSelectedState">The selection to paste on instead of the tool's, whatever was pasted before.</param>
    /// <param name="instancesToSelectAfterPaste">The source instances whose new copies should end up
    /// selected after the paste. Pass the explicitly-selected (non-recursive) set so that pasting a parent
    /// does not also leave its recursively-dragged children selected. When null, every new instance is
    /// selected (the legacy behavior used by drag-drop and the top-level paste path).</param>
    /// <param name="expandedInstanceNames">Names of source instances (from <paramref name="instancesToCopy"/>)
    /// whose tree node should end up expanded, so a pasted copy of an expanded parent starts expanded too
    /// instead of defaulting to collapsed. Only meaningful for callers pasting from <see cref="CopiedData"/>;
    /// drag-drop and other direct callers pass null.</param>
    /// <returns>The newly-created instances</returns>
    public List<InstanceSave> PasteInstanceSaves(List<InstanceSave> instancesToCopy,
        List<StateSave> copiedStates,
        ElementSave targetElement,
        InstanceSave? selectedInstance,
        ISelectedState? forcedSelectedState = null,
        List<StateSave>? baseElementDefaultStates = null,
        HashSet<string>? itemsOwnedByReachableStates = null,
        List<InstanceSave>? instancesToSelectAfterPaste = null,
        HashSet<string>? expandedInstanceNames = null)
    {
        var selectedState = forcedSelectedState ?? _selectedState;

        bool hasSelectionChanged = forcedSelectedState != null || _addDestinationTracker.HasSelectionChangedSinceAnchor;
        // The container the user picked, kept across pastes/adds that only moved the selection to what
        // they created, so a repeat paste lands beside the last one instead of under it (#4846).
        object? destination = hasSelectionChanged
            ? (object?)selectedState.SelectedInstance ?? selectedState.SelectedElement
            : _addDestinationTracker.Destination;

        InstancePasteResult result = _instanceCopy.Paste(new InstancePasteRequest
        {
            Instances = instancesToCopy,
            States = copiedStates,
            FirstStateCategoryName = copiedStates.FirstOrDefault() is { } first && first == CopiedData.CopiedStates.FirstOrDefault()
                ? CopiedData.CopiedStateCategoryName
                : null,
            OtherStates = CopiedData.CopiedOtherStates,
            BaseElementDefaultStates = baseElementDefaultStates ?? new List<StateSave>(),
            NamesOwnedByReachableStates = itemsOwnedByReachableStates ?? new HashSet<string>(),
            Target = targetElement,
            Destination = destination,
            IsDestinationNew = hasSelectionChanged,
            SelectedInstances = selectedState.SelectedInstances.ToList(),
            IsTypeBlocked = _projectRestrictions.IsInstanceTypeBlocked,
            IsParentHidden = instance => _projectRestrictions.IsVariableHidden(instance, "Parent"),
            InstanceRefused = whyNot =>
            {
                ToolLog.Write("edit.paste", detail: "refused: " + whyNot);
                _guiCommands.PrintOutput(whyNot);
            },
            StatesLeftOut = message => _dialogService.ShowMessage(message),
            // Before we select the new object - the Undo manager expects it. This includes before other managers refresh
            InstanceAdded = newInstance => _copyPastePluginNotifier.InstanceAdd(targetElement, newInstance),
        });
        if (result.WhyCannotPaste != null)
        {
            _dialogService.ShowMessage(result.WhyCannotPaste);
        }
        List<InstanceSave> newInstances = result.NewInstances;
        if (newInstances.Count == 0)
        {
            return newInstances;
        }

        _wireframeObjectManager.RefreshAll(true);
        _guiCommands.RefreshElementTreeView(targetElement);
        // The reaction saves the target too when a line depends on the paste: one write for both.
        using (_fileCommands.BeginAutoSaveBatch())
        {
            _variableReferenceLogic.ApplyPastedReferences(targetElement, targetElement.AllStates, newInstances);
            _fileCommands.TryAutoSaveElement(targetElement);
        }

        if (expandedInstanceNames != null && expandedInstanceNames.Count > 0)
        {
            ExpandPastedInstanceNodes(instancesToCopy, newInstances, result.NewNames, targetElement, expandedInstanceNames);
        }

        selectedState.SelectedInstances = GetInstancesToSelectAfterPaste(newInstances, result.NewNames, instancesToSelectAfterPaste);
        // After the selection, so it does not count as the user picking a new paste target.
        _addDestinationTracker.Anchor(destination);

        return newInstances;
    }

    // Expands the tree node of each newly-pasted instance whose source (by name) was expanded at copy
    // time. Runs after RefreshElementTreeView so the new instances' nodes already exist.
    private void ExpandPastedInstanceNodes(List<InstanceSave> instancesToCopy,
        List<InstanceSave> newInstances,
        IReadOnlyDictionary<string, string> oldNewNameDictionary,
        ElementSave targetElement,
        HashSet<string> expandedInstanceNames)
    {
        var targetTreeNode = _elementTreeRoots.Value.GetTreeNodeFor(targetElement);
        if (targetTreeNode == null)
        {
            return;
        }

        foreach (var sourceInstance in instancesToCopy)
        {
            if (!expandedInstanceNames.Contains(sourceInstance.Name) ||
                !oldNewNameDictionary.TryGetValue(sourceInstance.Name, out var newName))
            {
                continue;
            }

            var newInstance = newInstances.FirstOrDefault(item => item.Name == newName);
            if (newInstance == null)
            {
                continue;
            }

            targetTreeNode.GetTreeNodeFor(newInstance)?.Expand();
        }
    }

    // Narrows the post-paste selection to mirror what was selected at copy time. Pasting a parent
    // also recursively duplicates its children, but only the originally-selected instances (passed in
    // sourceInstancesToSelect) should remain selected. Falls back to selecting every new instance when
    // no source selection is supplied (drag-drop / top-level paste) or when none of the selected source
    // names map to a new instance (a defensive guard against odd repeat-paste states).
    private static List<InstanceSave> GetInstancesToSelectAfterPaste(
        List<InstanceSave> newInstances,
        IReadOnlyDictionary<string, string> oldNewNameDictionary,
        List<InstanceSave>? sourceInstancesToSelect)
    {
        if (sourceInstancesToSelect == null || sourceInstancesToSelect.Count == 0)
        {
            return newInstances;
        }

        HashSet<string> newNamesToSelect = new();
        foreach (InstanceSave sourceInstance in sourceInstancesToSelect)
        {
            if (oldNewNameDictionary.TryGetValue(sourceInstance.Name, out string? newName))
            {
                newNamesToSelect.Add(newName);
            }
        }

        List<InstanceSave> toSelect = newInstances
            .Where(item => newNamesToSelect.Contains(item.Name))
            .ToList();

        return toSelect.Count > 0 ? toSelect : newInstances;
    }

    private void PasteCopiedElement()
    {
        ElementSave toAdd;

        // Only screens and components are copied (see StoreCopiedElementSave).
        if (CopiedData.CopiedElement is ScreenSave copiedScreen)
        {
            toAdd = copiedScreen.Clone();
            toAdd.Initialize(null);
            _standardElementsManagerGumTool.FixCustomTypeConverters(toAdd);
        }
        else if (CopiedData.CopiedElement is ComponentSave copiedComponent)
        {
            toAdd = copiedComponent.Clone();
            ((ComponentSave)toAdd).InitializeDefaultAndComponentVariables();
            _standardElementsManagerGumTool.FixCustomTypeConverters((ComponentSave)toAdd);

        }
        else
        {
            return;
        }

        if (_elementDuplicateRestrictions.GetRefusalMessage(toAdd) is { } refusal)
        {
            _dialogService.ShowMessage(refusal);
            return;
        }
        _elementDuplicateRestrictions.RemoveUnsupportedParents(toAdd);

        if (GetSelectedSubfolderFor(toAdd) is { } path)
        {
            toAdd.Name = (path + "/" + toAdd.StrippedName).Replace("\\", "/");
        }

        List<string> allElementNames = new List<string>();
        // Pasting an element only happens while a project is open.
        var gumProject = _copyPasteProjectProvider.GumProjectSave
            ?? throw new InvalidOperationException("No Gum project is loaded.");
        allElementNames.AddRange(gumProject.Screens.Select(item => item.Name.ToLowerInvariant()));
        allElementNames.AddRange(gumProject.Components.Select(item => item.Name.ToLowerInvariant()));
        allElementNames.AddRange(gumProject.StandardElements.Select(item => item.Name.ToLowerInvariant()));

        while (allElementNames.Contains(toAdd.Name.ToLowerInvariant()))
        {
            toAdd.Name = StringFunctions.IncrementNumberAtEnd(toAdd.Name);
        }

        // The base may have renamed or un-exposed the variable since the copy.
        foreach (StateSave state in toAdd.AllStates.Where(state => state != toAdd.DefaultState))
        {
            _exposedNameSync.SyncState(toAdd, state);
        }

        _projectCommands.AddCopy(CopiedData.CopiedElement, toAdd, "Paste");

        _selectedState.SelectedElement = toAdd;

        // What its lines read may have changed since the copy.
        _variableReferenceLogic.ApplyPastedReferences(toAdd, toAdd.AllStates);
        _fileCommands.TryAutoSaveElement(toAdd);
        _fileCommands.TryAutoSaveProject();
    }

    /// <summary>
    /// The selected folder's path below the Screens or Components root, matching the kind of
    /// <paramref name="element"/>, or null when no such subfolder is selected.
    /// </summary>
    private string? GetSelectedSubfolderFor(ElementSave element)
    {
        var selectedNode = _selectedState.SelectedTreeNode;

        if (element is ScreenSave && selectedNode.IsScreensFolderTreeNode())
        {
            return selectedNode!.FullPath.Substring("Screens\\".Length);
        }
        if (element is ComponentSave && selectedNode.IsComponentsFolderTreeNode())
        {
            return selectedNode!.FullPath.Substring("Components\\".Length);
        }
        return null;
    }

    /// <summary>
    /// Moves the cut element into the selected folder, or to the root when its kind's top node
    /// (Screens or Components) is selected, the way dragging it onto that folder does. When anything
    /// else, or the folder it is already in, is selected, it writes why to the Output tab and leaves
    /// the cut pending. The move records in the element's own undo history.
    /// </summary>
    private void MoveCutElement(ElementSave element)
    {
        if (_copyPasteProjectProvider.GumProjectSave?.AllElements.Contains(element) != true)
        {
            // A cut never copies, so forget the clone too or the next paste would add it back.
            _cutElement = null;
            CopiedData.CopiedElement = null;
            _outputManager.AddOutput($"Cut \"{element.Name}\" was deleted, so there is nothing to paste.");
            return;
        }

        var selectedNode = _selectedState.SelectedTreeNode;
        bool isScreen = element is ScreenSave;
        string kindFolder = isScreen ? "Screens" : "Components";
        bool isRootSelected = isScreen
            ? selectedNode.IsTopScreenContainerTreeNode()
            : selectedNode.IsTopComponentContainerTreeNode();
        string? folder = isRootSelected ? string.Empty : GetSelectedSubfolderFor(element);
        if (folder == null)
        {
            bool isOtherKindFolder = isScreen
                ? selectedNode.IsTopComponentContainerTreeNode() || selectedNode.IsComponentsFolderTreeNode()
                : selectedNode.IsTopScreenContainerTreeNode() || selectedNode.IsScreensFolderTreeNode();
            _outputManager.AddOutput(isOtherKindFolder
                ? $"Cut \"{element.Name}\" is a {(isScreen ? "screen" : "component")}, so it can only be pasted on a {kindFolder} folder, not on {selectedNode!.FullPath.Replace("\\", "/")}."
                : $"Cut \"{element.Name}\" can only be pasted on a {kindFolder} folder.");
            return;
        }

        string oldName = element.Name;
        string newName = (folder.Length == 0 ? element.StrippedName : folder + "/" + element.StrippedName)
            .Replace("\\", "/");
        if (newName == oldName)
        {
            _outputManager.AddOutput($"Cut \"{element.Name}\" is already in {selectedNode!.FullPath.Replace("\\", "/")}.");
            return;
        }

        bool didMove;
        using (_undoManager.RequestLock(element))
        {
            element.Name = newName;
            didMove = _renameLogic.HandleRename(element, (InstanceSave?)null, oldName, NameChangeAction.Move, askAboutRename: false).Succeeded;
        }

        if (didMove)
        {
            _cutElement = null;
            CopiedData.CopiedElement = null;
            _selectedState.SelectedElement = element;
        }
    }

    #endregion

    /// <inheritdoc/>
    public ComponentSave CreateComponentFromInstance(InstanceSave instance, string componentName, bool replaceWithInstance)
    {
        ComponentExtraction extraction = _componentExtraction.CreateComponent(instance, componentName, replaceWithInstance);
        ComponentSave component = extraction.Component;
        _standardElementsManagerGumTool.FixCustomTypeConverters(component);

        if (replaceWithInstance)
        {
            // The undo for the replace is recorded against the SOURCE element. Its baseline snapshot
            // was captured when the user selected the instance. AddComponent selects the new
            // component, and if that selection change happened outside the undo lock, the undo
            // baseline would be overwritten to the component — leaving RecordUndo to diff the source
            // element against a component snapshot (a corrupt, unusable undo). Holding the lock
            // across AddComponent suppresses that RecordState so the source-element baseline survives.
            using var undoLock = _undoManager.RequestLock();
            _projectCommands.AddComponent(component);
            ReplaceSubtreeWithComponentInstance(extraction);
        }
        else
        {
            _projectCommands.AddComponent(component);
        }

        return component;
    }

    /// <summary>
    /// Phase 2 of <see cref="CreateComponentFromInstance"/>: drops the references the move breaks,
    /// replaces the promoted instance and its descendants with one instance of the new component,
    /// and lists the dropped references in Output. Recorded as one undo.
    /// </summary>
    private void ReplaceSubtreeWithComponentInstance(ComponentExtraction extraction)
    {
        // The undo lock is taken by the caller (CreateComponentFromInstance) so that AddComponent's
        // selection change is also covered — see the comment there.
        ElementSave sourceElement = extraction.SourceElement;

        // Runs while the moved instances are still in the element, so their references still resolve.
        MovedInstanceReference[] droppedReferences = _movedInstanceReferenceDropper.DropReferencesBrokenByMove(
            sourceElement, extraction.Instance, extraction.MovedInstances);

        InstanceSave replacement = _componentExtraction.ReplaceWithComponentInstance(extraction,
            moved => _deleteLogic.RemoveInstance(moved, sourceElement),
            replaced => _deleteLogic.RemoveReplacedInstance(replaced, sourceElement));

        _copyPastePluginNotifier.InstanceAdd(sourceElement, replacement);
        _fileCommands.TryAutoSaveElement(sourceElement);

        // Rebuild the wireframe + tree so the replacement renders with its component's children
        // right away (otherwise it stays blank until the element is reselected), and leave the new
        // instance selected — AddComponent had selected the new component and the delete cleared the
        // instance selection.
        _wireframeObjectManager.RefreshAll(true);
        _guiCommands.RefreshElementTreeView(sourceElement);
        _selectedState.SelectedInstance = replacement;

        ReportDroppedReferences(droppedReferences, extraction.Component);
    }

    private void ReportDroppedReferences(MovedInstanceReference[] droppedReferences, ComponentSave component)
    {
        IReadOnlyList<string> message = MovedInstanceReference.Describe(droppedReferences, component.Name);
        if (message.Count > 0)
        {
            _outputManager.AddOutput(string.Join(Environment.NewLine, message));
        }
    }
}
