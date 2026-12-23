using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using ToolsUtilities;

namespace Gum.Managers;

public class DeleteLogic : IDeleteLogic
{
    private readonly ISelectedState _selectedState;
    private readonly IDialogService _dialogService;
    private readonly IDeleteDialogService _deleteDialogService;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly IDeletePluginNotifier _deletePluginNotifier;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly IDeleteProjectProvider _deleteProjectProvider;
    private readonly IReferenceFinder _referenceFinder;
    private readonly IInstanceRemovalLogic _instanceRemovalLogic;
    private readonly InstanceRemovalRule _instanceRemovalRule;
    private readonly IStateRemovalLogic _stateRemovalLogic;
    private readonly IElementRemovalLogic _elementRemovalLogic;
    // Lazy: the remover needs IPluginManager, which depends on this class.
    private readonly Lazy<IInstanceOverrideRemover> _instanceOverrideRemover;
    // Lazy: UndoManager depends on RenameLogic, which depends on this class.
    private readonly Lazy<IUndoManager> _undoManager;
    private readonly IVariableReferenceLogic _variableReferenceLogic;

    // Deleting from the project only happens while one is open.
    private GumProjectSave LoadedProject =>
        _deleteProjectProvider.GumProjectSave ?? throw new InvalidOperationException("No Gum project is loaded.");

    public DeleteLogic(
        ISelectedState selectedState,
        IDialogService dialogService,
        IDeleteDialogService deleteDialogService,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        IDeletePluginNotifier deletePluginNotifier,
        IWireframeObjectManager wireframeObjectManager,
        IDeleteProjectProvider deleteProjectProvider,
        IReferenceFinder referenceFinder,
        IInstanceRemovalLogic instanceRemovalLogic,
        IStateRemovalLogic stateRemovalLogic,
        IElementRemovalLogic elementRemovalLogic,
        Lazy<IInstanceOverrideRemover> instanceOverrideRemover,
        Lazy<IUndoManager> undoManager,
        IVariableReferenceLogic variableReferenceLogic)
    {
        _selectedState = selectedState;
        _dialogService = dialogService;
        _deleteDialogService = deleteDialogService;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _deletePluginNotifier = deletePluginNotifier;
        _wireframeObjectManager = wireframeObjectManager;
        _deleteProjectProvider = deleteProjectProvider;
        _referenceFinder = referenceFinder;
        _instanceRemovalLogic = instanceRemovalLogic;
        _stateRemovalLogic = stateRemovalLogic;
        _elementRemovalLogic = elementRemovalLogic;
        _instanceOverrideRemover = instanceOverrideRemover;
        _undoManager = undoManager;
        _variableReferenceLogic = variableReferenceLogic;
        _instanceRemovalRule = new InstanceRemovalRule();
    }


    public void HandleDeleteCommand()
    {
        var handled = _deletePluginNotifier.TryHandleDelete();
        if (!handled)
        {
            DoDeletingLogic();
        }

    }

    private void DoDeletingLogic()
    {
        // Check for mixed-type selections (e.g., instance + behavior, component + behavior)
        // by reading directly from the tree view's selected nodes. SelectedState enforces
        // mutual exclusion between elements, behaviors, and instances, so we bypass it here.
        var allSelectedTags = _selectedState.SelectedTreeNodes
            .Select(n => n.Tag)
            .Where(t => t != null)
            .ToList();

        var elementsFromTree = allSelectedTags.OfType<ElementSave>()
            .Where(e => e is not StandardElementSave).ToList();
        var behaviorsFromTree = allSelectedTags.OfType<BehaviorSave>().ToList();
        var instancesFromTree = allSelectedTags.OfType<InstanceSave>().ToList();

        // Folder nodes have Tag == null so they are not in allSelectedTags.
        // Extract them separately for multi-folder delete support.
        var folderNodes = _selectedState.SelectedTreeNodes
            .Where(n => n.IsScreensFolderTreeNode() || n.IsComponentsFolderTreeNode())
            .ToList();

        int typesPresent = (elementsFromTree.Count > 0 ? 1 : 0)
            + (behaviorsFromTree.Count > 0 ? 1 : 0)
            + (instancesFromTree.Count > 0 ? 1 : 0);

        if (typesPresent > 1)
        {
            HandleMixedTypeDeletion(elementsFromTree, behaviorsFromTree, instancesFromTree);
            return;
        }

        var selectedElements = _selectedState.SelectedElements;
        var selectedInstance = _selectedState.SelectedInstance;
        var selectedBehavior = _selectedState.SelectedBehavior;

        var selectedStateContainer = (IStateContainer?)selectedElements.FirstOrDefault() ?? selectedBehavior;

        if (_selectedState.SelectedInstances.Count() > 1)
        {
            HandleMixedTypeDeletion(
                instances: _selectedState.SelectedInstances.ToList());
        }
        else if (selectedInstance != null)
        {
            var array = new InstanceSave[] { selectedInstance };

            if (_instanceRemovalRule.GetWhyCannotRemoveAny(array) is { } whyNot)
            {
                _dialogService.ShowMessage(whyNot, "Delete Instance");
            }
            else
            {
                var result = ShowDeleteDialog(array);

                if (result.Result == true)
                {
                    PerformConfirmedSingleInstanceDelete(
                        selectedInstance,
                        selectedElements.FirstOrDefault(),
                        selectedBehavior,
                        array,
                        result);
                }
            }
        }
        else if (_selectedState.SelectedElements.Count() > 0)
        {
            var array = _selectedState.SelectedElements
                .Where(item => item is not StandardElementSave).ToArray();

            if (array.Length > 0)
            {
                var deleteDialogResult = ShowDeleteDialog(array);

                if (deleteDialogResult.Result == true)
                {
                    // The confirmed delete can delete the element's files, so the project is written whatever
                    // the Auto Save setting: an unsaved project would still list a file that is gone.
                    using IDisposable fileDeleteSaves = _deleteProjectProvider.ForceAutoSave();
                    using IDisposable recycles = _fileCommands.RecordRecyclesForUndo();
                    DeletedItems deleted = RecordUndoableDelete(array, Array.Empty<BehaviorSave>());
                    foreach (var item in array)
                    {
                        deleted.Add(RemoveElementAndNotify(item));
                    }
                    _selectedState.SelectedElement = null;
                    _deleteDialogService.NotifyConfirmed(deleteDialogResult, array);
                }
            }
        }
        else if (_selectedState.SelectedBehaviors.Count() > 0)
        {
            var array = _selectedState.SelectedBehaviors.ToArray();

            var standardBehaviors = array
                .Where(b => StandardFormsBehaviorNames.All.Contains(b.Name))
                .Select(b => b.Name)
                .ToList();

            if (standardBehaviors.Count > 0)
            {
                var names = string.Join("\n", standardBehaviors.Select(n => $"• {n}"));
                var warning = standardBehaviors.Count == 1
                    ? $"\"{standardBehaviors[0]}\" is a standard Gum Forms behavior.\n\n"
                    : $"The following are standard Gum Forms behaviors:\n{names}\n\n";

                warning += "Deleting a standard Forms behavior will break Forms functionality " +
                           "for all components that use it.\n\nDelete anyway?";

                var confirmed = _dialogService.ShowYesNoMessage(warning, "Delete Standard Forms Behavior");
                if (!confirmed)
                    return;
            }

            var deleteDialogResult = ShowDeleteDialog(array);

            if (deleteDialogResult.Result == true)
            {
                // As with elements: the delete can remove the behavior's file, so the project is written.
                using IDisposable fileDeleteSaves = _deleteProjectProvider.ForceAutoSave();
                using IDisposable recycles = _fileCommands.RecordRecyclesForUndo();
                DeletedItems deleted = RecordUndoableDelete(Array.Empty<ElementSave>(), array);
                foreach (var behavior in array)
                {
                    deleted.Add(RemoveBehaviorAndNotify(behavior));
                }
                _deleteDialogService.NotifyConfirmed(deleteDialogResult, array);
            }
        }
        else if (folderNodes.Count > 0)
        {
            DeleteFolders(folderNodes);
        }
    }

    internal void PerformConfirmedSingleInstanceDelete(
        InstanceSave selectedInstance,
        ElementSave? selectedElement,
        BehaviorSave? selectedBehavior,
        Array objectsDeleted,
        IDeleteDialogResult? deleteDialogResult)
    {
        // The plugins save what they change in response to the removal: one write per file once all is done.
        using IDisposable saveBatch = _fileCommands.BeginAutoSaveBatch();
        var siblings = selectedInstance.GetSiblingsIncludingThis();
        var parentInstance = selectedInstance.GetParentInstance();

        // Fire DeleteConfirmed before removal so plugins can still find
        // children via parent reference variables (e.g. "Child.Parent = thisInstance").
        // RemoveInstanceFromElement destroys those references, breaking GetChildrenOf.
        _deleteDialogService.NotifyConfirmed(deleteDialogResult!, objectsDeleted);

        if (selectedElement != null)
        {
            RemoveInstanceFromElement(selectedInstance, selectedElement);
        }
        else if (selectedBehavior != null && selectedInstance is BehaviorInstanceSave behaviorInstanceToDelete)
        {
            RemoveInstanceFromBehavior(behaviorInstanceToDelete, selectedBehavior);
        }

        // Restore the owning element to live SelectedState before firing InstanceDelete.
        // Earlier steps in the delete flow may have cleared it (e.g. when the user only
        // had the instance highlighted in the tree), and plugins that read live
        // SelectedElement (CodeOutputPlugin.RefreshCodeDisplay) would otherwise NRE.
        if (selectedElement != null)
        {
            _selectedState.SelectedElement = selectedElement;
        }

        _deletePluginNotifier.InstanceDelete(selectedElement, selectedInstance);

        var deletedSelection = _selectedState.SelectedInstance == selectedInstance;

        RefreshAndSaveAfterInstanceRemoval(selectedElement, selectedBehavior);

        if (deletedSelection)
        {
            SelectAfterInstanceRemoval(
                siblings,
                siblings.IndexOf(selectedInstance),
                new List<InstanceSave> { selectedInstance },
                parentInstance,
                selectedElement);
        }
    }

    private void RemoveInstanceFromBehavior(BehaviorInstanceSave instance, BehaviorSave behavior)
    {
        behavior.RequiredInstances.Remove(instance);
        _deletePluginNotifier.BehaviorInstanceDelete(behavior, instance);
    }

    private void HandleMixedTypeDeletion(
        List<ElementSave>? elements = null,
        List<BehaviorSave>? behaviors = null,
        List<InstanceSave>? instances = null)
    {
        elements ??= new List<ElementSave>();
        behaviors ??= new List<BehaviorSave>();
        instances ??= new List<InstanceSave>();

        var deletableInstances = instances.Where(i => _instanceRemovalRule.GetWhyCannotRemove(i) == null).ToList();
        var instancesFromBase = instances.Except(deletableInstances).ToList();

        var combinedList = new List<object>();
        combinedList.AddRange(elements);
        combinedList.AddRange(behaviors);
        combinedList.AddRange(deletableInstances);

        if (combinedList.Count == 0)
        {
            if (_instanceRemovalRule.GetWhyCannotRemoveAny(instances) is { } whyNot)
            {
                _dialogService.ShowMessage(whyNot, "Delete Instances");
            }
            return;
        }

        var standardBehaviors = behaviors
            .Where(b => StandardFormsBehaviorNames.All.Contains(b.Name))
            .Select(b => b.Name)
            .ToList();

        if (standardBehaviors.Count > 0)
        {
            var names = string.Join("\n", standardBehaviors.Select(n => $"• {n}"));
            var warning = standardBehaviors.Count == 1
                ? $"\"{standardBehaviors[0]}\" is a standard Gum Forms behavior.\n\n"
                : $"The following are standard Gum Forms behaviors:\n{names}\n\n";

            warning += "Deleting a standard Forms behavior will break Forms functionality " +
                       "for all components that use it.\n\nDelete anyway?";

            if (!_dialogService.ShowYesNoMessage(warning, "Delete Standard Forms Behavior"))
                return;
        }

        var combinedArray = combinedList.ToArray();
        var result = ShowDeleteDialog(combinedArray, instancesFromBase);

        if (result.Result != true) return;

        PerformConfirmedMixedTypeDelete(elements, behaviors, deletableInstances, combinedArray, result);
    }

    internal void PerformConfirmedMixedTypeDelete(
        List<ElementSave> elements,
        List<BehaviorSave> behaviors,
        List<InstanceSave> deletableInstances,
        Array combinedArray,
        IDeleteDialogResult? deleteDialogResult)
    {
        // Deleting an element or behavior can delete its files, so the project is written whatever the
        // Auto Save setting: an unsaved project would still list a file that is gone.
        bool deletesFromProject = elements.Count > 0 || behaviors.Count > 0;
        using IDisposable? fileDeleteSaves = deletesFromProject ? _deleteProjectProvider.ForceAutoSave() : null;
        using IDisposable? recycles = deletesFromProject ? _fileCommands.RecordRecyclesForUndo() : null;
        DeletedItems? deleted = deletesFromProject ? RecordUndoableDelete(elements, behaviors) : null;

        // One write per file, as for a single instance.
        using IDisposable saveBatch = _fileCommands.BeginAutoSaveBatch();

        // Cache behavior parents before removal (GetBehaviorContainerOf won't find them after)
        var affectedBehaviorParents = deletableInstances
            .Select(i => ObjectFinder.Self.GetBehaviorContainerOf(i))
            .Where(b => b != null && !behaviors.Contains(b))
            .Distinct()
            .ToList();

        // The selection can span elements, and only the selected one has an undo baseline. Taken before the plugins run,
        // since they detach or delete the children.
        foreach (ElementSave parent in deletableInstances.Select(i => i.ParentContainer).OfType<ElementSave>().Distinct())
        {
            using UndoLock? parentLock = _undoManager.Value.RequestLock(parent);
        }

        // 1. Notify plugins before removal so they can still find children via
        //    parent reference variables (e.g. "Child.Parent = thisInstance").
        //    RemoveInstanceFromElement destroys those references, breaking GetChildrenOf.
        _deleteDialogService.NotifyConfirmed(deleteDialogResult!, combinedArray);

        // Group instances by their (non-deleted) parent element. Used both for the
        // post-removal InstancesDelete plugin notification and for the file-save pass below.
        // Capture before removal so ParentContainer back-references are still intact.
        var instancesByElementParent = deletableInstances
            .Where(i => i.ParentContainer != null && !elements.Contains(i.ParentContainer))
            .GroupBy(i => i.ParentContainer!)
            .ToList();

        // Capture what's needed to pick a sensible post-delete selection before removal:
        // GetSiblingsIncludingThis reads ParentContainer, which RemoveInstanceFromElement
        // clears. Anchor on the first deletable instance whose owning element survives the
        // delete (issue #3025 — without a fallback the editor went blank after a
        // multi-instance delete).
        var selectionAnchor = deletableInstances
            .FirstOrDefault(i => i.ParentContainer != null && !elements.Contains(i.ParentContainer));
        var anchorElement = selectionAnchor?.ParentContainer;
        var anchorSiblings = selectionAnchor?.GetSiblingsIncludingThis() ?? new List<InstanceSave>();
        var anchorParentInstance = selectionAnchor?.GetParentInstance();
        var anchorIndex = selectionAnchor != null ? anchorSiblings.IndexOf(selectionAnchor) : -1;

        // 2. Remove instances (skip if parent element/behavior is also being deleted)
        foreach (var instance in deletableInstances)
        {
            var parentElement = instance.ParentContainer;
            var parentBehavior = ObjectFinder.Self.GetBehaviorContainerOf(instance);

            if (parentElement != null && !elements.Contains(parentElement))
            {
                RemoveInstanceFromElement(instance, parentElement);
            }
            else if (parentBehavior != null && !behaviors.Contains(parentBehavior)
                && instance is BehaviorInstanceSave behaviorInstance)
            {
                RemoveInstanceFromBehavior(behaviorInstance, parentBehavior);
            }
        }

        // 3. Notify plugins per affected parent element so listeners (e.g. the codegen
        //    plugin that regenerates a screen's .Generated.cs) see the change. Without
        //    this, multi-instance deletes leave plugin-owned state stale.
        foreach (var group in instancesByElementParent)
        {
            _deletePluginNotifier.InstancesDelete(group.Key, group.ToArray());
        }

        // 4. Remove elements
        foreach (var element in elements)
        {
            deleted!.Add(RemoveElementAndNotify(element));
        }

        // 5. Remove behaviors
        foreach (var behavior in behaviors)
        {
            deleted!.Add(RemoveBehaviorAndNotify(behavior));
        }

        // 6. Update selection to avoid stale references
        if (elements.Count > 0)
        {
            _selectedState.SelectedElement = null;
        }
        if (deletableInstances.Count > 0)
        {
            DeselectInstances(deletableInstances);
            SelectAfterInstanceRemoval(anchorSiblings, anchorIndex, deletableInstances, anchorParentInstance, anchorElement);
        }

        // 7. Refresh and save for instance parents that were not themselves deleted
        if (deletableInstances.Count > 0)
        {
            foreach (var group in instancesByElementParent)
            {
                SaveElementAfterInstanceRemoval(group.Key);
            }

            foreach (var behavior in affectedBehaviorParents)
            {
                SaveBehaviorAfterInstanceRemoval(behavior);
            }
        }

        _wireframeObjectManager.RefreshAll(true);
    }

    /// <summary>
    /// Picks the selection after one or more instances are removed so the editor never goes
    /// blank (issue #3025): a surviving sibling (searching forward then backward from the
    /// deleted group), otherwise the surviving parent instance, otherwise the owning
    /// screen/component. Shared by both the single- and multi-instance delete paths; the
    /// single-instance case passes a one-element <paramref name="deletedInstances"/>.
    /// </summary>
    private void SelectAfterInstanceRemoval(
        List<InstanceSave> anchorSiblings,
        int anchorIndex,
        List<InstanceSave> deletedInstances,
        InstanceSave? anchorParentInstance,
        ElementSave? anchorElement)
    {
        InstanceSave? fallback = null;

        if (anchorIndex >= 0)
        {
            for (int i = anchorIndex + 1; i < anchorSiblings.Count && fallback == null; i++)
            {
                if (!deletedInstances.Contains(anchorSiblings[i]))
                {
                    fallback = anchorSiblings[i];
                }
            }

            for (int i = anchorIndex - 1; i >= 0 && fallback == null; i--)
            {
                if (!deletedInstances.Contains(anchorSiblings[i]))
                {
                    fallback = anchorSiblings[i];
                }
            }
        }

        if (fallback == null && anchorParentInstance != null && !deletedInstances.Contains(anchorParentInstance))
        {
            fallback = anchorParentInstance;
        }

        if (fallback != null)
        {
            _selectedState.SelectedInstance = fallback;
        }
        else
        {
            // No sibling or parent instance survived — fall back to the owning
            // screen/component so the editor still shows the element instead of going blank.
            _selectedState.SelectedInstance = null;
            if (anchorElement != null)
            {
                _selectedState.SelectedElement = anchorElement;
            }
        }
    }

    IDeleteDialogResult ShowDeleteDialog(Array objectsToDelete,
        List<InstanceSave>? instancesFromBase = null)
    {
        string titleText = "Delete?";
        if (objectsToDelete.Length == 1)
        {
            var objectToDelete = objectsToDelete.GetValue(0);
            if (objectToDelete is ComponentSave)
            {
                titleText = "Delete Component?";
            }
            else if (objectToDelete is ScreenSave)
            {
                titleText = "Delete Screen?";
            }
            else if (objectToDelete is InstanceSave)
            {
                titleText = "Delete Instance?";
            }
            else if (objectToDelete is BehaviorSave)
            {
                titleText = "Delete Behavior?";
            }
        }

        var message = BuildDeleteDialogMessage(objectsToDelete, instancesFromBase);

        return _deleteDialogService.ShowDeleteDialog(titleText, message, objectsToDelete);
    }

    internal string BuildDeleteDialogMessage(Array objectsToDelete, List<InstanceSave>? instancesFromBase = null)
    {
        var message = "Are you sure you want to delete:\n";

        // Collect the short name of every item, then find which names appear more than once
        var names = new List<string>();
        foreach (var item in objectsToDelete)
        {
            if (item != null) names.Add(GetShortName(item));
        }
        var duplicateNames = new HashSet<string>(
            names.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key));

        foreach (var item in objectsToDelete)
        {
            if (item != null)
            {
                // I tried a tab, but the spacing was too big
                message += $"  • {GetItemDisplayName(item, duplicateNames)}\n";
            }
        }

        if (instancesFromBase != null && instancesFromBase.Count > 0)
        {
            message += "\nThe following will NOT be deleted (defined in base):";
            foreach (var instance in instancesFromBase)
            {
                message += $"\n  • {instance.Name}";
            }
            message += "\n";
        }

        var elementItems = objectsToDelete.OfType<ElementSave>().ToList();
        bool multipleElements = elementItems.Count > 1;
        foreach (var element in elementItems)
        {
            ElementReferences impactChanges = _referenceFinder.GetReferencesToElement(element, element.Name);
            impactChanges.ExcludeContainersBeingDeleted(elementItems);
            impactChanges.ExcludeBehaviorsBeingDeleted(objectsToDelete.OfType<BehaviorSave>());
            AppendImpactSection(ref message, impactChanges.GetDeleteImpactDetails(), element.Name, multipleElements);
        }

        var instanceItems = objectsToDelete.OfType<InstanceSave>().ToList();
        bool multipleInstances = instanceItems.Count > 1;
        foreach (var instance in instanceItems)
        {
            if (instance.ParentContainer == null)
            {
                continue;
            }
            InstanceReferences impactChanges = _referenceFinder.GetReferencesToInstance(
                instance.ParentContainer, instance, instance.Name);
            AppendImpactSection(ref message, impactChanges.GetDeleteImpactDetails(), instance.Name, multipleInstances);
        }

        var behaviorItems = objectsToDelete.OfType<BehaviorSave>().ToList();
        bool multipleBehaviors = behaviorItems.Count > 1;
        foreach (var behavior in behaviorItems)
        {
            BehaviorReferences impactChanges = _referenceFinder.GetReferencesToBehavior(behavior, behavior.Name);
            AppendImpactSection(ref message, impactChanges.GetDeleteImpactDetails(), behavior.Name, multipleBehaviors);
        }

        return message;
    }

    private static void AppendImpactSection(ref string message, string impactDetails, string itemName, bool multipleItems)
    {
        if (string.IsNullOrEmpty(impactDetails))
        {
            return;
        }

        message += "\n";
        if (multipleItems)
        {
            message += $"\nImpact of deleting \"{itemName}\":\n{impactDetails}";
        }
        else
        {
            message += $"\n{impactDetails}";
        }
    }

    private static string GetShortName(object item)
    {
        if (item is InstanceSave instance) return instance.Name;
        if (item is ElementSave element) return element.Name;
        if (item is BehaviorSave behavior) return behavior.Name;
        return item.ToString() ?? "";
    }

    private static string GetItemDisplayName(object item, HashSet<string> duplicateNames)
    {
        if (item is InstanceSave instanceSave)
        {
            if (duplicateNames.Contains(instanceSave.Name))
            {
                var parent = instanceSave.ParentContainer;
                var typePrefix = parent is ScreenSave ? ElementReference.ScreenSubfolder : ElementReference.ComponentSubfolder;
                return $"{typePrefix}/{parent?.Name}/{instanceSave.Name}";
            }
            return instanceSave.Name;
        }
        if (item is ElementSave elementSave)
        {
            return duplicateNames.Contains(elementSave.Name)
                ? ElementReference.GetQualifiedName(elementSave, elementSave.Name) : elementSave.Name;
        }
        if (item is BehaviorSave behaviorSave)
        {
            return duplicateNames.Contains(behaviorSave.Name)
                ? $"Behaviors/{behaviorSave.Name}" : behaviorSave.Name;
        }
        return item.ToString() ?? "";
    }

    private void RefreshAndSaveAfterInstanceRemoval(ElementSave? selectedElement, BehaviorSave? behavior)
    {
        SaveElementAfterInstanceRemoval(selectedElement);
        SaveBehaviorAfterInstanceRemoval(behavior);
        PickSelectedInstanceAfterInstanceRemoval(selectedElement, behavior);
        RefreshAll();
    }

    private void SaveBehaviorAfterInstanceRemoval(BehaviorSave? behavior)
    {
        if (behavior != null)
        {
            _fileCommands.TryAutoSaveBehavior(behavior);
            _guiCommands.RefreshElementTreeView(behavior);
        }
    }

    private void SaveElementAfterInstanceRemoval(ElementSave? selectedElement)
    {
        if (selectedElement != null)
        {
            _fileCommands.TryAutoSaveElement(selectedElement);
            _guiCommands.RefreshElementTreeView(selectedElement);
        }
    }

    private void PickSelectedInstanceAfterInstanceRemoval(ElementSave? selectedElement, BehaviorSave? behavior)
    {
        _selectedState.SelectedInstance = null;
        if (selectedElement != null)
        {
            _selectedState.SelectedElement = selectedElement;
        }
        else if (behavior != null)
        {
            _selectedState.SelectedBehavior = behavior;
        }
    }

    private void DeselectInstances(IEnumerable<InstanceSave> instancesToDeselect)
    {
        var newSelection = _selectedState.SelectedInstances.ToList()
            .Except(instancesToDeselect);
        _selectedState.SelectedInstances = newSelection;
    }

    private void RefreshAll()
    {
        _wireframeObjectManager.RefreshAll(true);
    }

    public void RemoveStateCategory(StateSaveCategory category, IStateContainer stateCategoryListContainer)
    {
        var isRemovingSelectedCategory = _selectedState.SelectedStateCategorySave == category;

        ReactToRemovedVariables(_stateRemovalLogic.RemoveCategory(category, stateCategoryListContainer));

        if (isRemovingSelectedCategory)
        {
            if (_selectedState.SelectedElement != null)
            {
                _selectedState.SelectedStateSave = _selectedState.SelectedElement.DefaultState;
            }
        }

        _fileCommands.TryAutoSaveCurrentElement();

        _guiCommands.RefreshStateTreeView();
        _wireframeObjectManager.RefreshAll(true);

        _deletePluginNotifier.CategoryDelete(category);
    }

    public List<BehaviorSave> GetBehaviorsNeedingCategory(StateSaveCategory category, ComponentSave? componentSave) =>
        _stateRemovalLogic.GetBehaviorsNeedingCategory(category, componentSave);

    public void Remove(StateSave stateSave)
    {
        var stateCategory = _selectedState.SelectedStateCategorySave;
        var shouldSelectAfterRemoval = stateSave == _selectedState.SelectedStateSave;
        int index = stateCategory?.States.IndexOf(stateSave) ?? -1;

        // Deleting a state starts from the selected element or behavior.
        RemoveState(stateSave, _selectedState.SelectedStateContainer
            ?? throw new InvalidOperationException("No element or behavior is selected"));
        _deletePluginNotifier.StateDelete(stateSave);

        _wireframeObjectManager.RefreshAll(true);

        if (shouldSelectAfterRemoval)
        {
            int? newIndex = null;
            // index is only found when there is a category.
            if (index != -1 && stateCategory != null)
            {
                if (index < stateCategory.States.Count)
                {
                    newIndex = index;
                }
                else if (stateCategory.States.Count > 0)
                {
                    newIndex = stateCategory.States.Count - 1;
                }
            }

            if (newIndex == null && stateCategory != null)
            {
                _selectedState.SelectedStateCategorySave = stateCategory;
                _selectedState.SelectedStateSave = null;
            }
            else if (newIndex != null && stateCategory != null)
            {
                _selectedState.SelectedStateSave = stateCategory.States[newIndex.Value];
            }
            else if (_selectedState.SelectedElement != null)
            {
                _selectedState.SelectedStateSave = _selectedState.SelectedElement.DefaultState;
            }
            else
            {
                _selectedState.SelectedStateSave = null;
            }
        }
    }

    /// <summary>
    /// Removes the argument instance from the argument elementToRemoveFrom, and detaches any
    /// object that was attached to this parent.
    /// </summary>
    /// <param name="instanceToRemove">The instance to remove.</param>
    /// <param name="elementToRemoveFrom">The element to remove from.</param>
    public void RemoveInstance(InstanceSave instanceToRemove, ElementSave elementToRemoveFrom) =>
        RemoveInstance(instanceToRemove, elementToRemoveFrom, _instanceRemovalLogic.RemoveInstance);

    /// <inheritdoc/>
    public void RemoveInstanceKeepingInheritingValues(InstanceSave instanceToRemove, ElementSave elementToRemoveFrom) =>
        RemoveInstance(instanceToRemove, elementToRemoveFrom, _instanceRemovalLogic.RemoveInstanceKeepingInheritingValues);

    /// <inheritdoc/>
    public void RemoveReplacedInstance(InstanceSave instanceToRemove, ElementSave elementToRemoveFrom) =>
        RemoveInstance(instanceToRemove, elementToRemoveFrom, _instanceRemovalLogic.RemoveReplacedInstance);

    private void RemoveInstance(InstanceSave instanceToRemove, ElementSave elementToRemoveFrom,
        Func<InstanceSave, ElementSave, IReadOnlyList<RemovedVariable>> removeData)
    {
        if (!elementToRemoveFrom.Instances.Contains(instanceToRemove))
        {
            throw new Exception("Could not find the instance " + instanceToRemove.Name + " in " + elementToRemoveFrom.Name);
        }

        RemoveInstanceFromElement(instanceToRemove, elementToRemoveFrom, removeData);

        // Plugins handling InstanceDelete (e.g. CodeOutputPlugin) read
        // _selectedState.SelectedElement to decide what to regenerate. Earlier steps
        // in the delete flow can leave SelectedElement null (e.g. when the user had
        // only the instance selected), so restore the owning element before
        // notifying plugins to avoid NREs and stale-state misroutes.
        _selectedState.SelectedElement = elementToRemoveFrom;

        _deletePluginNotifier.InstanceDelete(elementToRemoveFrom, instanceToRemove);

        if (_selectedState.SelectedInstance == instanceToRemove)
        {
            _selectedState.SelectedInstance = null;
        }
    }

    private void RemoveInstanceFromElement(InstanceSave instance, ElementSave element,
        Func<InstanceSave, ElementSave, IReadOnlyList<RemovedVariable>>? removeData = null)
    {
        // Before the removal, which also clears values the inheriting elements set.
        _undoManager.Value.IncludeInheritingElements(element);
        _instanceOverrideRemover.Value.RecordRemoved((removeData ?? _instanceRemovalLogic.RemoveInstance)(instance, element));
    }

    public void RemoveReferencesToInstance(InstanceSave instanceToRemove, ElementSave elementToRemoveFrom) =>
        _instanceRemovalLogic.RemoveReferencesToInstance(instanceToRemove, elementToRemoveFrom);


    public void RemoveInstances(List<InstanceSave> instances, ElementSave elementToRemoveFrom)
    {
        foreach (var instance in instances)
        {
            RemoveInstanceFromElement(instance, elementToRemoveFrom);
        }


        _deletePluginNotifier.InstancesDelete(elementToRemoveFrom, instances.ToArray());

        DeselectInstances(instances);
    }

    public void RemoveState(StateSave stateSave, IStateContainer elementToRemoveFrom)
    {
        ReactToRemovedVariables(_stateRemovalLogic.RemoveState(stateSave, elementToRemoveFrom));

        if (elementToRemoveFrom is BehaviorSave behaviorSave)
        {
            _fileCommands.TryAutoSaveBehavior(behaviorSave);
        }
        else if (elementToRemoveFrom is ElementSave elementSave)
        {
            _fileCommands.TryAutoSaveElement(elementSave);
        }
    }

    /// <summary>
    /// Records variables a state or category removal took out of elements or cleared, so undo restores them, updates the
    /// variable references that read them, and saves those elements. Their own undo snapshots cover only their selected
    /// state, so each removal is recorded as a cross-element change.
    /// </summary>
    private void ReactToRemovedVariables(IReadOnlyList<RemovedVariable> removed)
    {
        _undoManager.Value.RecordCrossElementVariableChanges(removed
            .Select(item =>
            {
                CrossElementVariableChange change = CrossElementVariableChange.CaptureBefore(item.Container, item.State, item.Variable);
                if (item.Cleared != null)
                {
                    change.CaptureAfter(item.Cleared);
                }
                return change;
            })
            .ToList());

        UpdateReferencesReading(removed);

        foreach (ElementSave elementToSave in removed.Select(item => item.Container).Distinct())
        {
            _fileCommands.TryAutoSaveElement(elementToSave);
        }
    }

    private void UpdateReferencesReading(IReadOnlyList<RemovedVariable> removed)
    {
        List<ElementSave> elementsWithLines = _deleteProjectProvider.GumProjectSave?.AllElements
            .Where(element => element.AllStates.Any(state => state.VariableLists.Any(list => list.GetRootName() == "VariableReferences")))
            .ToList() ?? new List<ElementSave>();
        if (removed.Count == 0 || elementsWithLines.Count == 0)
        {
            return;
        }

        // Captured after the removals, which are recorded on their own, so a step holds only what the lines change.
        _undoManager.Value.IncludeDependentElements(elementsWithLines.Concat(removed.Select(item => item.Container)).Distinct());
        // A line reads the shown objects, so they must already have lost the state.
        _wireframeObjectManager.RefreshAll(true);
        using (_variableReferenceLogic.BeginReferenceBatch())
        {
            foreach (RemovedVariable item in removed)
            {
                _variableReferenceLogic.DoVariableReferenceReaction(item.Container, item.Container.GetInstance(item.Variable.SourceObject),
                    item.Variable.GetRootName(), item.State, item.Variable.Name, trySave: true);
            }
        }
    }

    public void RemoveElement(ElementSave element) => RemoveElementAndNotify(element);

    private ElementRemoval? RemoveElementAndNotify(ElementSave element)
    {
        ElementRemoval? removal = _elementRemovalLogic.RemoveElementRestorably(LoadedProject, element);
        if (removal != null)
        {
            if (_selectedState.SelectedElements.Contains(element))
            {
                _selectedState.SelectedElement = null;
            }
            _deletePluginNotifier.ElementDelete(element);
            _fileCommands.TryAutoSaveProject();
        }
        return removal;
    }

    public void RemoveBehavior(BehaviorSave behavior) => RemoveBehaviorAndNotify(behavior);

    private BehaviorRemoval RemoveBehaviorAndNotify(BehaviorSave behavior)
    {
        GumProjectSave project = LoadedProject;
        BehaviorRemoval removal = BehaviorRemovalLogic.Remove(project, behavior);

        _selectedState.SelectedBehavior = null;

        _deletePluginNotifier.BehaviorDeleted(behavior);

        _guiCommands.RefreshStateTreeView();
        _guiCommands.RefreshVariables();

        _fileCommands.TryAutoSaveProject();
        HashSet<string> changedElementNames = removal.ElementReferences.Select(reference => reference.ElementName).ToHashSet();
        foreach (ElementSave element in project.AllElements.Where(element => changedElementNames.Contains(element.Name)))
        {
            _fileCommands.TryAutoSaveElement(element);
        }
        return removal;
    }

    /// <summary>What one confirmed delete removed from the project, which its undo step puts back.</summary>
    private sealed class DeletedItems
    {
        public List<ElementRemoval> Elements { get; } = new List<ElementRemoval>();
        public List<BehaviorRemoval> Behaviors { get; } = new List<BehaviorRemoval>();

        public void Add(ElementRemoval? removal)
        {
            if (removal != null)
            {
                Elements.Add(removal);
            }
        }

        public void Add(BehaviorRemoval removal) => Behaviors.Add(removal);
    }

    /// <summary>
    /// Records a confirmed delete of <paramref name="elements"/> and <paramref name="behaviors"/> as a project change of
    /// the command's undo step. Recorded before anything is removed or recycled, so its undo runs after the recycled files
    /// are written back: plugins hear ElementAdd and BehaviorCreated with the element's files (its code settings among
    /// them) already in place.
    /// </summary>
    private DeletedItems RecordUndoableDelete(IReadOnlyList<ElementSave> elements, IReadOnlyList<BehaviorSave> behaviors)
    {
        DeletedItems deleted = new DeletedItems();
        string description = string.Join("\n    ",
            elements.Select(element => $"Delete {GetKindName(element)}: {element.Name}")
                .Concat(behaviors.Select(behavior => $"Delete behavior: {behavior.Name}")));
        _undoManager.Value.RecordProjectChange(() => RestoreDeleted(deleted), () => DeleteAgain(deleted), description,
            isUndo => isUndo
                ? WhyCannotRestore(deleted, "undo the delete", "undo")
                : WhyCannotRemoveAgain(deleted.Elements.Select(removal => removal.Element), deleted.Behaviors.Select(removal => removal.Behavior), "redo the delete", "Delete it again instead."));
        return deleted;
    }

    private static string GetKindName(ElementSave element) =>
        element is ScreenSave ? "screen" : element is StandardElementSave ? "standard element" : "component";

    // Putting the items back would give the project two elements or behaviors with one name when one with an item's
    // name was added since or came in with a reload.
    private string? WhyCannotRestore(DeletedItems deleted, string action, string retry)
    {
        GumProjectSave project = LoadedProject;
        string? taken = deleted.Elements.Select(removal => _elementRemovalLogic.FindNameConflict(project, removal))
                .OfType<ElementSave>().Select(element => $"a {GetKindName(element)} named {element.Name}").FirstOrDefault()
            ?? deleted.Behaviors.Select(removal => BehaviorRemovalLogic.FindNameConflict(project, removal))
                .OfType<BehaviorSave>().Select(behavior => $"a behavior named {behavior.Name}").FirstOrDefault();
        return taken == null ? null : $"Can't {action}: {taken} exists. Rename or delete it, then {retry} again.";
    }

    // Removing the items again needs the same objects; a reload since then replaced them.
    private string? WhyCannotRemoveAgain(IEnumerable<ElementSave> elements, IEnumerable<BehaviorSave> behaviors, string action, string remedy)
    {
        GumProjectSave project = LoadedProject;
        string? missing = elements.Where(element => !project.AllElements.Contains(element)).Select(element => element.Name).FirstOrDefault()
            ?? behaviors.Where(behavior => !project.Behaviors.Contains(behavior)).Select(behavior => behavior.Name).FirstOrDefault();
        return missing == null ? null : $"Can't {action}: {missing} is no longer the one in the project. {remedy}";
    }

    private void RestoreDeleted(DeletedItems deleted)
    {
        GumProjectSave project = LoadedProject;
        using IDisposable saves = _deleteProjectProvider.ForceAutoSave();

        // In reverse, so each goes back at the index it had when it was removed.
        List<ElementSave> elementsWithRestoredBehaviors = new List<ElementSave>();
        foreach (BehaviorRemoval removal in Enumerable.Reverse(deleted.Behaviors))
        {
            elementsWithRestoredBehaviors.AddRange(BehaviorRemovalLogic.Restore(project, removal));
        }
        foreach (ElementRemoval removal in Enumerable.Reverse(deleted.Elements))
        {
            _elementRemovalLogic.RestoreElement(project, removal);
        }

        _fileCommands.TryAutoSaveProject();
        foreach (ElementSave element in elementsWithRestoredBehaviors.Distinct())
        {
            _fileCommands.TryAutoSaveElement(element);
        }

        foreach (ElementRemoval removal in deleted.Elements)
        {
            _deletePluginNotifier.ElementAdd(removal.Element);
        }
        foreach (BehaviorRemoval removal in deleted.Behaviors)
        {
            _deletePluginNotifier.BehaviorCreated(removal.Behavior);
        }

        if (deleted.Elements.Count > 0)
        {
            _selectedState.SelectedElements = deleted.Elements.Select(removal => removal.Element).ToList();
        }
        else if (deleted.Behaviors.Count > 0)
        {
            _selectedState.SelectedBehaviors = deleted.Behaviors.Select(removal => removal.Behavior).ToList();
        }
    }

    // Redo removes the same objects as the command did, without its dialog. The files the command recycled are recycled
    // again by their own project changes.
    private void DeleteAgain(DeletedItems deleted)
    {
        using IDisposable saves = _deleteProjectProvider.ForceAutoSave();
        List<ElementSave> elements = deleted.Elements.Select(removal => removal.Element).ToList();
        RemoveInto(deleted, elements, deleted.Behaviors.Select(removal => removal.Behavior).ToList());
        if (elements.Count > 0)
        {
            _selectedState.SelectedElement = null;
        }
    }

    private void RemoveInto(DeletedItems deleted, IReadOnlyList<ElementSave> elements, IReadOnlyList<BehaviorSave> behaviors)
    {
        deleted.Elements.Clear();
        deleted.Behaviors.Clear();
        foreach (ElementSave element in elements)
        {
            deleted.Add(RemoveElementAndNotify(element));
        }
        foreach (BehaviorSave behavior in behaviors)
        {
            deleted.Add(RemoveBehaviorAndNotify(behavior));
        }
    }

    /// <inheritdoc/>
    public void RecordUndoableAdd(ElementSave element, string historyVerb) =>
        RecordUndoableAdd(new AddedItems(new ProjectChangeTargets(new[] { element }, Array.Empty<BehaviorSave>())),
            $"{historyVerb} {GetKindName(element)}: {element.Name}");

    /// <inheritdoc/>
    public void RecordUndoableAdd(BehaviorSave behavior) =>
        RecordUndoableAdd(new AddedItems(new ProjectChangeTargets(Array.Empty<ElementSave>(), new[] { behavior })), $"Add behavior: {behavior.Name}");

    /// <summary>
    /// What one add put in the project. Undoing it is a confirmed delete of those items; redoing it is that delete's
    /// undo, with the files the delete recycled written back first.
    /// </summary>
    private sealed class AddedItems
    {
        public AddedItems(ProjectChangeTargets targets)
        {
            Targets = targets;
        }

        public ProjectChangeTargets Targets { get; }
        public IReadOnlyList<ElementSave> Elements => Targets.Elements;
        public IReadOnlyList<BehaviorSave> Behaviors => Targets.Behaviors;
        public DeletedItems Removed { get; } = new DeletedItems();
        public List<ProjectUndoChange> RecycledFiles { get; } = new List<ProjectUndoChange>();

        /// <summary>Whether a file the undo would recycle was on disk before the add, so the add did not write it.</summary>
        public Func<FilePath, bool> WasThereBeforeTheAdd { get; set; } = _ => false;
    }

    // Recorded before the add changes anything, so the selection it keeps is the one the add replaces.
    private void RecordUndoableAdd(AddedItems added, string description)
    {
        List<ElementSave> elementsSelectedBefore = _selectedState.SelectedElements.ToList();
        List<BehaviorSave> behaviorsSelectedBefore = _selectedState.SelectedBehaviors.ToList();
        added.WasThereBeforeTheAdd = CaptureFilesThereBeforeTheAdd(added);
        _undoManager.Value.RecordProjectChange(
            () => RemoveAdded(added, elementsSelectedBefore, behaviorsSelectedBefore),
            () => AddAgain(added),
            description,
            (isUndo, elementsOfTheStep) => isUndo
                ? WhyCannotRemoveAgain(added.Elements, added.Behaviors, "undo the add", "Delete it instead.")
                    ?? WhyStillInUse(added, elementsOfTheStep)
                : WhyCannotRestore(added.Removed, "redo the add", "redo"),
            added.Targets);
    }

    // The edits that used the item are undone before its add. A use that is left has no step to undo: a reload dropped it
    // with a changed file, or it came from outside the tool. Finds the uses the delete dialog warns about.
    // An element of the same step does not count: Create Component replaces an instance with the component it adds, and
    // undoing the step takes that use back.
    private string? WhyStillInUse(AddedItems added, IReadOnlyCollection<ElementSave> elementsOfTheStep)
    {
        HashSet<string> namesInTheStep = elementsOfTheStep.Select(element => element.Name).ToHashSet();
        IEnumerable<(string Item, string User)> elementUses = added.Elements.SelectMany(element =>
            _referenceFinder.GetReferencesToElement(element, element.Name).GetUserNames()
                .Where(user => user != element.Name && !namesInTheStep.Contains(user)).Select(user => (element.Name, user)));
        IEnumerable<(string Item, string User)> behaviorUses = added.Behaviors.SelectMany(behavior =>
            _referenceFinder.GetReferencesToBehavior(behavior, behavior.Name).ElementsWithBehaviorReference
                .Select(use => (behavior.Name, use.Container.Name)));
        return elementUses.Concat(behaviorUses)
            .Select(use => $"Can't undo the add: {use.User} uses {use.Item}. Delete {use.Item} instead.")
            .FirstOrDefault();
    }

    // Undoing an add recycles only files the add wrote, never one the add adopted (an animations file or custom code
    // already at the new name). The folders of the items' own files, where their animations and code settings go, are
    // listed now. Anywhere else (generated and custom code) a file was there before when it was neither created nor
    // written since the add started; the margin covers file systems that store whole seconds.
    private Func<FilePath, bool> CaptureFilesThereBeforeTheAdd(AddedItems added)
    {
        DateTime addStartedUtc = DateTime.UtcNow.AddSeconds(-2);
        List<FilePath> folders = added.Elements.Select(_fileCommands.GetFullFileName)
            .Concat(added.Behaviors.Select(_fileCommands.GetFullPathXmlFile))
            .Select(file => file?.GetDirectoryContainingThis())
            .OfType<FilePath>()
            .ToList();
        List<FilePath> filesInFolders = folders
            .Where(folder => System.IO.Directory.Exists(folder.FullPath))
            .SelectMany(folder => System.IO.Directory.EnumerateFiles(folder.FullPath))
            .Select(file => new FilePath(file))
            .ToList();

        return file =>
        {
            FilePath? folder = file.GetDirectoryContainingThis();
            if (folders.Any(item => item == folder))
            {
                return filesInFolders.Any(item => item == file);
            }
            return System.IO.File.Exists(file.FullPath)
                && System.IO.File.GetCreationTimeUtc(file.FullPath) < addStartedUtc
                && System.IO.File.GetLastWriteTimeUtc(file.FullPath) < addStartedUtc;
        };
    }

    // A confirmed delete of what the add made, with the delete dialog's default options, so the plugins recycle the
    // files they would for a delete the user confirmed with OK, less the files that were there before the add. The
    // recycles are kept for redo.
    private void RemoveAdded(AddedItems added, List<ElementSave> elementsSelectedBefore, List<BehaviorSave> behaviorsSelectedBefore)
    {
        using IDisposable saves = _deleteProjectProvider.ForceAutoSave();
        added.RecycledFiles.Clear();
        using IDisposable recycles = _fileCommands.CollectRecycles(added.RecycledFiles, added.WasThereBeforeTheAdd);
        Array objects = added.Elements.Cast<object>().Concat(added.Behaviors).ToArray();
        DeleteOptionsDialogViewModel options = new DeleteOptionsDialogViewModel();
        _deletePluginNotifier.ShowDeleteOptions(options, objects);
        RemoveInto(added.Removed, added.Elements, added.Behaviors);
        _deletePluginNotifier.ConfirmDeleteOptions(options, objects);

        GumProjectSave project = LoadedProject;
        // By name: a reload since the add may have replaced them.
        List<ElementSave> elementsToSelect = elementsSelectedBefore
            .Select(before => project.AllElements.FirstOrDefault(element => element.Name == before.Name && element.GetType() == before.GetType()))
            .OfType<ElementSave>().ToList();
        List<BehaviorSave> behaviorsToSelect = behaviorsSelectedBefore
            .Select(before => project.Behaviors.FirstOrDefault(behavior => behavior.Name == before.Name))
            .OfType<BehaviorSave>().ToList();
        if (elementsToSelect.Count > 0)
        {
            if (!_selectedState.SelectedElements.SequenceEqual(elementsToSelect))
            {
                _selectedState.SelectedElements = elementsToSelect;
            }
        }
        else if (behaviorsToSelect.Count > 0)
        {
            _selectedState.SelectedBehaviors = behaviorsToSelect;
        }
    }

    private void AddAgain(AddedItems added)
    {
        // Before the items come back, so plugins hear ElementAdd with the element's files (its code settings among
        // them) in place.
        foreach (ProjectUndoChange recycledFile in added.RecycledFiles)
        {
            recycledFile.Undo();
        }
        RestoreDeleted(added.Removed);

        // The project written above lists the items, and with Auto Save off the add wrote no file for them.
        using IDisposable saves = _deleteProjectProvider.ForceAutoSave();
        foreach (ElementSave element in added.Elements)
        {
            _fileCommands.TryAutoSaveElement(element);
        }
        foreach (BehaviorSave behavior in added.Behaviors)
        {
            _fileCommands.TryAutoSaveBehavior(behavior);
        }
    }

    private void DeleteFolder(ITreeNode treeNode)
    {
        DeleteFolders(new List<ITreeNode> { treeNode });
    }

    public void DeleteFolders(List<ITreeNode> folderNodes)
    {
        if (folderNodes.Count == 0) return;

        var (deletable, blocked, needsRefresh) = ClassifyFolders(folderNodes);

        // If any folder is blocked, show error and abort the entire operation
        if (blocked.Count > 0)
        {
            string blockedTitle = folderNodes.Count == 1 ? "Delete Folder" : "Delete Folders";
            _dialogService.ShowMessage(BuildBlockedMessage(folderNodes, deletable, blocked), blockedTitle);
            return;
        }

        // All folders are deletable (or non-existent). Confirm with user.
        if (deletable.Count > 0)
        {
            string title = deletable.Count == 1 ? "Delete Folder" : "Delete Folders";
            bool result = _dialogService.ShowYesNoMessage(
                BuildConfirmationMessage(deletable), title);

            if (result)
            {
                // One undo step: undo makes each empty folder again, redo deletes it again.
                using UndoLock undoLock = _undoManager.Value.RequestLock();
                foreach (var (node, fullPath) in deletable)
                {
                    try
                    {
                        FileManager.DeleteDirectory(fullPath);
                        string name = node.Text;
                        _undoManager.Value.RecordProjectChange(
                            () => { System.IO.Directory.CreateDirectory(fullPath); _guiCommands.RefreshElementTreeView(); },
                            () => { FileManager.DeleteDirectory(fullPath); _guiCommands.RefreshElementTreeView(); },
                            $"Delete folder: {name}",
                            isUndo => isUndo
                                ? (System.IO.Directory.Exists(fullPath) ? $"Can't undo the folder delete: a folder named {name} exists." : null)
                                : (GetFolderDeletionBlocker(fullPath) is { } blocker ? $"Can't redo the folder delete: {name} {blocker}." : null));
                    }
                    catch (Exception exception)
                    {
                        _guiCommands.PrintOutput(
                            $"Exception attempting to delete folder \"{node.Text}\":\n{exception}");
                        _dialogService.ShowMessage(
                            "Could not delete folder \"" + node.Text + "\""
                            + "\nSee the output tab for more info",
                            "Delete Folder");
                    }
                }
                needsRefresh = true;
            }
        }

        if (needsRefresh)
        {
            _guiCommands.RefreshElementTreeView();
        }
    }

    private static (List<(ITreeNode node, string fullPath)> deletable,
        List<(ITreeNode node, string reason)> blocked,
        bool needsRefresh) ClassifyFolders(List<ITreeNode> folderNodes)
    {
        var deletable = new List<(ITreeNode node, string fullPath)>();
        var blocked = new List<(ITreeNode node, string reason)>();
        bool needsRefresh = false;

        foreach (var node in folderNodes)
        {
            // Folder nodes always have a path on disk.
            string fullPath = node.GetFullFilePath()!.FullPath;
            string? blocker = GetFolderDeletionBlocker(fullPath);

            if (blocker != null)
            {
                blocked.Add((node, blocker));
            }
            else if (!System.IO.Directory.Exists(fullPath))
            {
                // Stale node - doesn't exist on disk, will be cleaned up by tree refresh
                needsRefresh = true;
            }
            else
            {
                deletable.Add((node, fullPath));
            }
        }

        return (deletable, blocked, needsRefresh);
    }

    private static string BuildBlockedMessage(
        List<ITreeNode> folderNodes,
        List<(ITreeNode node, string fullPath)> deletable,
        List<(ITreeNode node, string reason)> blocked)
    {
        if (folderNodes.Count == 1)
        {
            return "Cannot delete this folder, it currently " + blocked[0].reason + ".";
        }

        string message = "";
        if (deletable.Count > 0)
        {
            message += "Can be deleted:\n";
            foreach (var (node, _) in deletable)
            {
                message += $"  • {node.Text}\n";
            }
            message += "\n";
        }

        message += "Cannot be deleted:\n";
        foreach (var (node, reason) in blocked)
        {
            message += $"  • {node.Text} - {reason}\n";
        }
        return message;
    }

    private static string BuildConfirmationMessage(
        List<(ITreeNode node, string fullPath)> deletable)
    {
        if (deletable.Count == 1)
        {
            return "Delete folder \"" + deletable[0].node.Text + "\"?";
        }

        string message = "Delete " + deletable.Count + " folders?\n";
        foreach (var (node, _) in deletable)
        {
            message += $"  • {node.Text}\n";
        }
        return message;
    }

    /// <summary>
    /// Returns null if the folder can be deleted (empty or doesn't exist on disk),
    /// or a reason string describing why it cannot be deleted.
    /// </summary>
    internal static string? GetFolderDeletionBlocker(string fullPath)
    {
        if (!System.IO.Directory.Exists(fullPath))
        {
            return null;
        }

        int fileCount = System.IO.Directory.GetFiles(fullPath).Length;
        int folderCount = System.IO.Directory.GetDirectories(fullPath).Length;

        if (fileCount == 0 && folderCount == 0)
        {
            return null;
        }

        string? filePart = null;
        if (fileCount == 1)
        {
            filePart = "a file";
        }
        else if (fileCount > 1)
        {
            filePart = fileCount + " files";
        }

        string? folderPart = null;
        if (folderCount == 1)
        {
            folderPart = "a folder";
        }
        else if (folderCount > 1)
        {
            folderPart = folderCount + " folders";
        }

        if (filePart != null && folderPart != null)
        {
            return "contains " + filePart + " and " + folderPart;
        }
        else if (filePart != null)
        {
            return "contains " + filePart;
        }
        else
        {
            return "contains " + folderPart;
        }
    }
}
