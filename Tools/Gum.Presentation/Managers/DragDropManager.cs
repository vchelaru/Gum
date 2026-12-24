using Gum.Commands;
using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Diagnostics;
using Gum.Logic;
using Gum.Plugins;
using Gum.Plugins.ImportPlugin.Manager;
using Gum.ProjectServices.Editing;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using RenderingLibrary;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ToolsUtilities;
using Gum.Plugins.InternalPlugins.TreeView;
using Gum.Plugins.InternalPlugins.VariableGrid;

namespace Gum.Managers;


public class DragDropManager : IDragDropManager
{
    /// <summary>
    /// Drag-and-drop data format used by the Standards chip palette. The payload is the standard
    /// type name (e.g. "Text"). Shared by the WPF chip (drag source) and the WinForms tree /
    /// XNA wireframe drop targets so they can recognize a chip drag across the WPF/WinForms boundary.
    /// </summary>
    public const string StandardElementNameDataFormat = "GumStandardElementName";

    #region Fields

    private readonly IAddInstanceLogic _addInstanceLogic;
    private readonly ICircularReferenceManager _circularReferenceManager;
    private readonly ISelectedState _selectedState;
    private readonly IElementCommands _elementCommands;
    private readonly IRenameLogic _renameLogic;
    private readonly IUndoManager _undoManager;
    private readonly IDialogService _dialogService;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly ISetVariableLogic _setVariableLogic;
    private readonly ICopyPasteLogic _copyPasteLogic;
    private readonly IImportLogic _importLogic;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly IPluginManager _pluginManager;
    private readonly IReorderLogic _reorderLogic;
    private readonly IProjectManager _projectManager;
    private readonly IProjectState _projectState;
    private readonly IPathCaseSensitivity _pathCaseSensitivity;
    private readonly IProjectRestrictions _projectRestrictions;
    private readonly FolderMover _folderMover;
    private readonly ContainedTypeRule _containedTypeRule;
    private readonly DefaultSlotRule _defaultSlotRule;

    #endregion

    private readonly IVariableReferenceLogic _variableReferenceLogic;

    #region Constructor

    public DragDropManager(IAddInstanceLogic addInstanceLogic,
        ICircularReferenceManager circularReferenceManager,
        ISelectedState selectedState,
        IElementCommands elementCommands,
        IRenameLogic renameLogic,
        IUndoManager undoManager,
        IDialogService dialogService,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        ISetVariableLogic setVariableLogic,
        ICopyPasteLogic copyPasteLogic,
        IImportLogic importLogic,
        IWireframeObjectManager wireframeObjectManager,
        IPluginManager pluginManager,
        IReorderLogic reorderLogic,
        IProjectManager projectManager,
        IProjectState projectState,
        IPathCaseSensitivity pathCaseSensitivity,
        IProjectRestrictions projectRestrictions,
        IVariableReferenceLogic variableReferenceLogic)
    {
        _variableReferenceLogic = variableReferenceLogic;
        _containedTypeRule = new ContainedTypeRule();
        _defaultSlotRule = new DefaultSlotRule();
        _projectRestrictions = projectRestrictions;
        _pathCaseSensitivity = pathCaseSensitivity;
        _addInstanceLogic = addInstanceLogic;
        _circularReferenceManager = circularReferenceManager;
        _selectedState = selectedState;
        _elementCommands = elementCommands;
        _renameLogic = renameLogic;
        _undoManager = undoManager;
        _dialogService = dialogService;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _setVariableLogic = setVariableLogic;
        _copyPasteLogic = copyPasteLogic;
        _importLogic = importLogic;
        _wireframeObjectManager = wireframeObjectManager;
        _pluginManager = pluginManager;
        _reorderLogic = reorderLogic;
        _projectManager = projectManager;
        _projectState = projectState;
        _folderMover = new FolderMover(renameLogic, fileCommands, guiCommands, projectState, selectedState, undoManager, pathCaseSensitivity);
    }

    #endregion

    #region Drag+drop File (from windows explorer)

    public IEnumerable<string> ValidTextureExtensions
    {
        get
        {
            return ImageFileExtensions.AllSourceFileFormats;
        }
    }

    /// <inheritdoc/>
    public IEnumerable<string> ValidFontExtensions
    {
        get
        {
            foreach (string extension in global::RenderingLibrary.Graphics.Fonts.BmfcSave.FontFileExtensions)
            {
                yield return extension.TrimStart('.');
            }
        }
    }

    public bool IsValidExtensionForFileDrop(string file)
    {
        string extension = FileManager.GetExtension(file);
        return ValidTextureExtensions.Contains(extension) || ValidFontExtensions.Contains(extension);
    }

    #endregion

    #region Drop Element (like components) on TreeView

    private void HandleDroppedElementSave(object draggedComponentOrElement, ITreeNode treeNodeDroppedOn, object? targetTag, ITreeNode targetTreeNode, DropTarget? dropTarget)
    {
        ElementSave draggedAsElementSave = (ElementSave)draggedComponentOrElement;

        // User dragged an element save - so they want to take something like a
        // text object and make an instance in another element like a Screen

        if (targetTag is ElementSave or InstanceSave)
        {
            _addInstanceLogic.AddInstance(draggedAsElementSave, targetTag, position: dropTarget?.Position);
        }
        else if (treeNodeDroppedOn.IsTopComponentContainerTreeNode())
        {
            HandleDroppedElementOnTopComponentTreeNode(draggedAsElementSave);

        }
        else if (draggedAsElementSave is ComponentSave && treeNodeDroppedOn.IsPartOfComponentsFolderStructure())
        {
            HandleDroppedElementOnFolder(draggedAsElementSave, treeNodeDroppedOn);
        }
        else if(draggedAsElementSave is ScreenSave && treeNodeDroppedOn.IsPartOfScreensFolderStructure())
        {
            HandleDroppedElementOnFolder(draggedAsElementSave, treeNodeDroppedOn);
        }
        else if(targetTag is BehaviorSave)
        {
            _addInstanceLogic.AddInstance(draggedAsElementSave, targetTag);
        }
        else
        {
            RefuseWithMessage("You must drop \"" + draggedAsElementSave.Name + "\" on either a Screen or an Component");
        }
    }

    private void HandleDroppedElementOnFolder(ElementSave draggedAsElementSave, ITreeNode treeNodeDroppedOn)
    {
        if(draggedAsElementSave is StandardElementSave)
        {
            RefuseWithMessage("Cannot move standard elements to different folders");
        }
        else
        {
            var fullFolderPath = treeNodeDroppedOn.GetFullFilePath();

            var fullElementFilePath = GetFullPathXmlFile(draggedAsElementSave)?.GetDirectoryContainingThis();

            // Folder nodes only exist once the project is saved, so both paths are known here.
            if(fullFolderPath != null && fullElementFilePath != null && fullFolderPath != fullElementFilePath)
            {
                var projectFolder = FileManager.GetDirectory(_projectManager.GetLoadedProject().GetSavedFileName());

                string nodeRelativeToProject = FileManager.MakeRelative(fullFolderPath.FullPath, projectFolder + draggedAsElementSave.Subfolder + "/", preserveCase:true)
                    .Replace("\\", "/");

                MoveElement(draggedAsElementSave, nodeRelativeToProject + FileManager.RemovePath(draggedAsElementSave.Name));
            }

        }

    }

    private void HandleDroppedElementOnTopComponentTreeNode(ElementSave draggedAsElementSave)
    {
        string name = draggedAsElementSave.Name;

        string currentDirectory = FileManager.GetDirectory(draggedAsElementSave.Name);

        if(!string.IsNullOrEmpty(currentDirectory))
        {
            // It's in a directory, we're going to move it out
            MoveElement(draggedAsElementSave, FileManager.RemovePath(name));
        }
    }

    // The dragged element need not be the selected one, so the lock names it: the move is a step whatever is selected.
    private void MoveElement(ElementSave element, string newName)
    {
        using UndoLock undoLock = _undoManager.RequestLock(element);
        string oldName = element.Name;
        element.Name = newName;
        _renameLogic.HandleRename(element, (InstanceSave?)null, oldName, NameChangeAction.Move);
    }

    /// <summary>
    /// Computes the full path to <paramref name="elementSave"/>'s XML file. Inlined from the
    /// (Locator-based) <c>ElementSave.GetFullPathXmlFile()</c> extension method — that method
    /// resolves <see cref="IProjectManager"/> via <c>Locator</c>, which is a WinForms-tool-only
    /// static and can't be referenced from this headless assembly, so this uses the already-injected
    /// <see cref="_projectManager"/> instead. Behavior is identical, including the reference-Link
    /// override the newer headless <c>ElementFilePathHelper</c> helper does not implement.
    /// </summary>
    private FilePath? GetFullPathXmlFile(ElementSave elementSave)
    {
        var gumProject = _projectManager.GumProjectSave;
        if (string.IsNullOrEmpty(gumProject?.FullFileName))
        {
            return null;
        }

        // Extension follows the open project's own format so a .gumj project resolves
        // .gusj/.gucj/.gutj (issue #4595).
        var extension = elementSave.GetFileExtension(GumProjectSave.IsJsonFormat(gumProject.FullFileName));

        var reference =
            gumProject.ScreenReferences.FirstOrDefault(item => item.Name == elementSave.Name) ??
            gumProject.ComponentReferences.FirstOrDefault(item => item.Name == elementSave.Name) ??
            gumProject.StandardElementReferences.FirstOrDefault(item => item.Name == elementSave.Name);

        FilePath gumDirectory = FileManager.GetDirectory(gumProject.FullFileName);
        if (!string.IsNullOrWhiteSpace(reference?.Link))
        {
            return gumDirectory.Original + reference.Link;
        }
        else
        {
            return gumDirectory.Original + elementSave.Subfolder + "\\" + elementSave.Name + "." + extension;
        }
    }


    #endregion

    #region Drop BehaviorSave

    private void HandleDroppedBehavior(BehaviorSave behavior, ITreeNode treeNodeDroppedOn)
    {
        var targetTag = treeNodeDroppedOn.Tag;

        var targetComponent = targetTag as ComponentSave;

        //////////////////Early Out///////////////
        if(targetComponent == null)
        {
            LogRefusal($"\"{behavior.Name}\" is a behavior and the target is not a component");
            return;
        }
        if (_projectRestrictions.AreBehaviorsDisabled)
        {
            RefuseWithMessage("This project does not support behaviors");
            return;
        }
        var alreadyHasBehavior = targetComponent.Behaviors.Any(item => item.BehaviorName == behavior.Name);

        if(alreadyHasBehavior)
        {
            LogRefusal($"\"{targetComponent.Name}\" already has the behavior \"{behavior.Name}\"");
            return;
        }
        ///////////////End Early Out//////////////

        // This can happen if the user drags a behavior onto a component
        // which is not currently selected. We need it to be selected for
        // undos to record properly, so let's select it first:
        _selectedState.SelectedComponent = targetComponent;

        using var undoLock = _undoManager.RequestLock();


        _elementCommands.AddBehaviorTo(behavior, targetComponent);

        if(targetComponent == _selectedState.SelectedComponent)
        {
            _guiCommands.RefreshStateTreeView();
            _guiCommands.BroadcastRefreshBehaviorView();
        }
    }

    #endregion

    #region Drop Instance on TreeNode

    private void HandleDroppedInstance(object draggedObject, ITreeNode targetTreeNode, DropTarget? dropTarget)
    {
        object? targetObject = targetTreeNode.Tag;

        // The caller only sends instances here.
        InstanceSave draggedAsInstanceSave = (InstanceSave)draggedObject;

        var targetElementSave = targetObject as ElementSave;
        var targetInstanceSave = targetObject as InstanceSave;
        if (targetElementSave == null && targetInstanceSave != null)
        {
            targetElementSave = targetInstanceSave.ParentContainer;
        }


        bool isSameElement = targetElementSave == draggedAsInstanceSave.ParentContainer;

        if (targetElementSave != null)
        {
            var canBeAdded = _circularReferenceManager.CanTypeBeAddedToElement(targetElementSave, draggedAsInstanceSave.BaseType);

            if (!canBeAdded)
            {
                RefuseWithMessage($"Cannot add \"{draggedAsInstanceSave.Name}\" " +
                    $"to \"{targetElementSave.Name}\" because it would create a circular reference");
                return;
            }

            else if (isSameElement)
            {
                if (dropTarget != null)
                {
                    HandleDroppingInstanceOnTarget(draggedAsInstanceSave, targetTreeNode, dropTarget);
                }
            }
            else
            {
                List<InstanceSave> instances = new List<InstanceSave>() { draggedAsInstanceSave };
                List<StateSave> stateWithVariablesForOriginalInstance = new List<StateSave>
                {
                    draggedAsInstanceSave.ParentContainer?.GetDefaultStateOrThrow().Clone() ?? new StateSave()
                };

                // by creating a forced selected state,
                // we can precisely control the target for
                // the paste without having to actually change
                // the selection which would have side effects app-wide.

                SelectedStateSnapshot forcedSelectedState = new SelectedStateSnapshot
                {
                    SelectedElement = targetElementSave,
                    SelectedStateSave = targetElementSave.DefaultState,
                    SelectedInstance = targetInstanceSave
                };

                //var forcedSelectedState = _selectedState;

                var newInstances = _copyPasteLogic.PasteInstanceSaves(instances,
                    stateWithVariablesForOriginalInstance,
                    targetElementSave,
                    targetInstanceSave,
                    forcedSelectedState);

                if (newInstances.Count == 0)
                {
                    // The paste showed why.
                    LogRefusal($"\"{draggedAsInstanceSave.Name}\" could not be pasted into \"{targetElementSave.Name}\"");
                    return;
                }

                // January 17, 2025
                // For now, let's just
                // handle the most common
                // case - dropping a single
                // instance. We can handle multiples
                // later, but this is a rarer case and
                // this bug fix has already dragged on too
                // long. The unit test for one case is here:
                // DragDropManagerTests.OnNodeSortingDropped_DropInstance_ShouldInsertAtIndex_OnDifferentElement
                var firstInstance = newInstances.FirstOrDefault();
                int desiredFlatIndex = dropTarget?.Position.ResolveFlatIndex(targetElementSave)
                    ?? targetElementSave.Instances.Count;
                if(firstInstance != null && targetElementSave.Instances.IndexOf(firstInstance) != desiredFlatIndex)
                {
                    targetElementSave.Instances.Remove(firstInstance);
                    int safeIndex = Math.Min(desiredFlatIndex, targetElementSave.Instances.Count);
                    targetElementSave.Instances.Insert(safeIndex, firstInstance);

                    _reorderLogic.RefreshInResponseToReorder(firstInstance);
                }
                if (firstInstance != null)
                {
                    _reorderLogic.PlaceAddedInstance(firstInstance, dropTarget?.Position);
                }

                _selectedState.SelectedInstances = newInstances;
                // Only now is the target displayed, which a line reading a laid-out value (Src.AbsoluteWidth) needs.
                _variableReferenceLogic.ApplyPastedReferences(targetElementSave, targetElementSave.AllStates, newInstances);
            }
        }
        else if(targetObject is BehaviorSave asBehaviorSave)
        {
            HandleDroppingInstanceOnBehaviorSave(draggedAsInstanceSave, asBehaviorSave);
        }
    }

    private void HandleDroppingInstanceOnBehaviorSave(InstanceSave draggedAsInstanceSave, BehaviorSave asBehaviorSave)
    {
        if (_projectRestrictions.AreBehaviorsDisabled)
        {
            RefuseWithMessage("This project does not support behaviors");
            return;
        }

        // Capture the pre-change state for undo (bypasses the undo lock held by OnNodeSortingDropped).
        _undoManager.RecordBehaviorState(asBehaviorSave);

        _selectedState.SelectedBehavior = asBehaviorSave;

        string name = StringFunctions.MakeStringUnique(draggedAsInstanceSave.Name,
            asBehaviorSave.RequiredInstances.Select(instance => instance.Name));
        _elementCommands.AddInstance(asBehaviorSave, name, draggedAsInstanceSave.BaseType);
    }

    private void HandleDroppingInstanceOnTarget(InstanceSave dragDroppedInstance, ITreeNode? targetTreeNode, DropTarget dropTarget)
    {
        // Taken before the reorder below and for the element being changed, which need not be the
        // selected one (#4692); a lock for the selected element is the plain lock.
        using var undoLock = _undoManager.RequestLock(dropTarget.ParentElement);
        // Setting Parent saves, and so does the reorder after it: one write once both are done. Both also move instances.
        using IDisposable saveBatch = _fileCommands.BeginAutoSaveBatch();
        using IDisposable siblingBatch = _variableReferenceLogic.BeginSiblingBatch();

        bool isParentLocked = IsParentLocked(dragDroppedInstance, dropTarget.ParentElement);
        if (dragDroppedInstance.DefinedByBase || isParentLocked)
        {
            // The base, or what locks Parent, decides the parent, so only the order can change here.
            if (IsChildOf(dropTarget.ParentElement, dragDroppedInstance, dropTarget.ParentInstance))
            {
                ReorderBesideSibling(dragDroppedInstance, dropTarget.Position);
                return;
            }

            if (isParentLocked)
            {
                // The drag already showed that it can't be dropped here.
                LogRefusal($"the Parent of \"{dragDroppedInstance.Name}\" is locked");
                return;
            }

            object describedTarget = (object?)dropTarget.ParentInstance ?? dropTarget.ParentElement;
            RefuseWithMessage($"\"{dragDroppedInstance.Name}\" cannot be added as a child of {describedTarget} because it is defined in a base element");
            return;
        }

        ElementSave targetElementSave = dropTarget.ParentElement;
        InstanceSave? parentInstance = dropTarget.ParentInstance;
        string variableName = dragDroppedInstance.Name + ".Parent";

        // Dropping on the element itself detaches.
        string? parentName = parentInstance == null ? null : _defaultSlotRule.GetParentName(parentInstance, _selectedState.GetStateFor(targetElementSave));

        if (parentInstance != null &&
            _projectRestrictions.IsVariableHidden(dragDroppedInstance, "Parent") &&
            !ParentVariableAlreadyMatches(targetElementSave, dragDroppedInstance, parentName))
        {
            RefuseWithMessage($"The project does not support parenting, so \"{dragDroppedInstance.Name}\" cannot become a child of \"{parentInstance.Name}\"");
            return;
        }

        // No-op when dropping an instance on a parent it already has. For
        // Append (the kind=Into drop kind), the user's intent is "make this a
        // child of parent" — already satisfied — so the flat-list reorder is
        // a surprising side effect. Explicit BeforeSibling/AfterSibling drops
        // still reorder because the user picked a specific new position.
        if (dropTarget.Position is DropPosition.Append &&
            ParentVariableAlreadyMatches(targetElementSave, dragDroppedInstance, parentName))
        {
            return;
        }

        if (!ParentVariableAlreadyMatches(targetElementSave, dragDroppedInstance, parentName) &&
            IsRefusedByContainedType(targetElementSave, parentName, dragDroppedInstance))
        {
            return;
        }

        // The flat list does not decide every order, so the reorder commands' move finds the place or refuses it.
        bool isPlacedByMove = dropTarget.Position is DropPosition.BeforeSibling or DropPosition.AfterSibling;
        bool keepsParent = ParentVariableAlreadyMatches(targetElementSave, dragDroppedInstance, parentName);
        if (isPlacedByMove && keepsParent && !ReorderBesideSibling(dragDroppedInstance, dropTarget.Position))
        {
            return;
        }

        // Since the Parent property can only be set in the default state, we will
        // set the Parent variable on that instead of the _selectedState.SelectedStateSave
        StateSave stateToAssignOn = targetElementSave.GetDefaultStateOrThrow();
        bool hadParentVariable = stateToAssignOn.GetVariableSave(variableName) != null;
        string? oldValue = stateToAssignOn.GetValue(variableName) as string;
        stateToAssignOn.SetValue(variableName, parentName, "string");

        GeneralResponse? response = _setVariableLogic.PropertyValueChanged("Parent", oldValue, dragDroppedInstance, targetElementSave.DefaultState);

        // The setter and the plugins can put the old parent back, so the order is changed only once the parent is in.
        string? assignedParent = stateToAssignOn.GetValue(variableName) as string;
        if ((assignedParent ?? string.Empty) != (parentName ?? string.Empty))
        {
            if (!hadParentVariable)
            {
                stateToAssignOn.Variables.RemoveAll(variable => variable.Name == variableName);
            }
            LogRefusal($"\"{dragDroppedInstance.Name}\" was not accepted by \"{parentName}\": {response?.Message ?? "a plugin put the old parent back"}");
            _guiCommands.RefreshElementTreeView(targetElementSave);
            _guiCommands.RefreshVariables(force: true);
            return;
        }

        if (isPlacedByMove)
        {
            if (!keepsParent)
            {
                // Refused, it stays in the new parent, where the canvas draws it.
                ReorderBesideSibling(dragDroppedInstance, dropTarget.Position);
            }
            _guiCommands.RefreshElementTreeView(targetElementSave);
            targetTreeNode?.Expand();
            return;
        }

        int flatListPosition = ResolveFlatListPositionForReorder(dropTarget, dragDroppedInstance);

        int droppedInstanceIndexBeforeMove = targetElementSave.Instances.IndexOf(dragDroppedInstance);

        if (droppedInstanceIndexBeforeMove != -1 && droppedInstanceIndexBeforeMove != flatListPosition)
        {
            InstanceSave[] orderBefore = targetElementSave.Instances.ToArray();
            targetElementSave.Instances.RemoveAt(droppedInstanceIndexBeforeMove);

            if (flatListPosition > droppedInstanceIndexBeforeMove)
            {
                flatListPosition -= 1;
            }
            if (flatListPosition > targetElementSave.Instances.Count)
            {
                flatListPosition = targetElementSave.Instances.Count;
            }
            if (flatListPosition < 0)
            {
                flatListPosition = 0;
            }

            targetElementSave.Instances.Insert(flatListPosition, dragDroppedInstance);

            _reorderLogic.NotifyInstanceReordered(dragDroppedInstance, orderBefore);
            _guiCommands.RefreshElementTreeView(targetElementSave);
        }

        targetTreeNode?.Expand();
    }

    private bool IsRefusedByContainedType(ElementSave element, string? parentName, InstanceSave dropped)
    {
        // Parent is written in the default state, so the restriction is read there too.
        if (_containedTypeRule.GetWhyCannotContain(element, element.GetDefaultStateOrThrow(), parentName, dropped.Name, dropped.BaseType) is not { } whyNot)
        {
            return false;
        }
        LogRefusal(whyNot);
        _guiCommands.PrintOutput(whyNot);
        return true;
    }

    // Parent is only set in the default state, so its lock is read there too.
    private static bool IsParentLocked(InstanceSave instance, ElementSave element) =>
        new VariableLocks(element, instance, element.GetDefaultStateOrThrow()).IsLocked("Parent");

    private static bool WouldChangeALockedParent(ITreeNode dragged, DropTarget dropTarget) =>
        dragged.Tag is InstanceSave instance &&
        // Dropped in another element it is a copy.
        instance.ParentContainer == dropTarget.ParentElement &&
        IsParentLocked(instance, dropTarget.ParentElement) &&
        !IsChildOf(dropTarget.ParentElement, instance, dropTarget.ParentInstance);

    private void RefuseWithMessage(string reason)
    {
        LogRefusal(reason);
        _dialogService.ShowMessage(reason);
    }

    private static void LogRefusal(string reason)
    {
        if (ToolLog.IsEnabled)
        {
            ToolLog.Write("tree.drop", detail: "refused: " + reason);
        }
    }

    // Dropping an instance beside itself, or into the parent it already has, changes nothing. False when refused.
    private bool ReorderBesideSibling(InstanceSave instance, DropPosition position) =>
        position.GetPlacement() is not { } target || target.Anchor == instance
            || _reorderLogic.MoveInstance(instance, target.Placement, target.Anchor);

    /// <summary>
    /// Whether <paramref name="instance"/> sits under <paramref name="parent"/>, in any of its slots, or at the
    /// element's root when it is null. A Parent naming no instance counts as the root, as it does for sibling order.
    /// </summary>
    private static bool IsChildOf(ElementSave element, InstanceSave instance, InstanceSave? parent)
    {
        string? parentPath = element.GetDefaultStateOrThrow().GetVariableRecursive(instance.Name + ".Parent")?.Value as string;
        return element.GetInstance(parentPath?.Split('.')[0]) == parent;
    }

    /// <summary>
    /// Computes the flat-list index inside <c>dropTarget.ParentElement.Instances</c>
    /// at which <paramref name="dragDroppedInstance"/> should land. For
    /// <see cref="DropPosition.Append"/> on an instance-targeted drop, this
    /// resolves to "after the last existing sibling-child"; for a direct
    /// element drop it resolves to "end of list" (which is the same thing
    /// since top-level instances are by definition the last in the flat list
    /// when the invariant holds). Self-inclusion no longer needs special
    /// handling because the caller's Remove/Insert math adjusts for the
    /// dragged instance being in the list.
    /// </summary>
    private int ResolveFlatListPositionForReorder(DropTarget dropTarget, InstanceSave dragDroppedInstance)
    {
        ElementSave element = dropTarget.ParentElement;
        switch (dropTarget.Position)
        {
            case DropPosition.Append:
                if (dropTarget.ParentInstance == null)
                {
                    return element.Instances.Count;
                }
                // Append-onto-Instance: place after the last existing child of
                // ParentInstance in the flat list. Excludes the dragged instance
                // so reorder-onto-own-parent doesn't anchor on itself.
                InstanceSave? lastSibling = FindLastSiblingOfParent(element, dropTarget.ParentInstance, dragDroppedInstance);
                return lastSibling != null
                    ? element.Instances.IndexOf(lastSibling) + 1
                    : element.Instances.IndexOf(dropTarget.ParentInstance) + 1;
            case DropPosition.InsertAt insertAt:
                return Math.Clamp(insertAt.Index, 0, element.Instances.Count);
            default:
                return element.Instances.Count;
        }
    }

    private static bool ParentVariableAlreadyMatches(ElementSave element, InstanceSave instance, string? expectedParentName)
    {
        var currentParent = element.GetDefaultStateOrThrow().GetVariableRecursive(instance.Name + ".Parent")?.Value as string;
        if (string.IsNullOrEmpty(expectedParentName))
        {
            return string.IsNullOrEmpty(currentParent);
        }
        // Exact match only. A bare "parent" and a "parent.defaultChild" slot
        // are different parentings (container root vs. the default child slot),
        // so they must NOT be treated as already-matching — otherwise the
        // early-out skips upgrading a freshly-added instance (created with the
        // bare parent name by AddInstance) to the parent's default child slot,
        // leaving it attached to the container root instead of the slot.
        return currentParent == expectedParentName;
    }

    private static InstanceSave? FindLastSiblingOfParent(ElementSave element, InstanceSave parentInstance, InstanceSave excludeInstance)
    {
        string parentName = parentInstance.Name;
        InstanceSave? last = null;
        foreach (var instance in element.Instances)
        {
            if (instance == excludeInstance)
            {
                continue;
            }
            var parentValue = element.GetDefaultStateOrThrow().GetVariableRecursive(instance.Name + ".Parent")?.Value;
            if (parentValue is string parentString &&
                (parentString == parentName || parentString.StartsWith(parentName + ".", StringComparison.Ordinal)))
            {
                last = instance;
            }
        }
        return last;
    }

    #endregion

    #region General Functions

    public bool ValidateNodeSorting(IEnumerable<ITreeNode> draggedNodes, ITreeNode? targetNode, DropTarget? dropTarget)
    {
        if (targetNode == null) return false;

        List<ITreeNode> nodes = draggedNodes.ToList();
        // With some of them free, the drop moves those.
        if (dropTarget != null && nodes.Count > 0 && nodes.All(item => WouldChangeALockedParent(item, dropTarget)))
        {
            return false;
        }

        return nodes.All(item => ValidateDrop(item, targetNode));
    }

    bool ValidateDrop(ITreeNode draggedNode, ITreeNode targetTreeNode)
    {
        var draggedObject = draggedNode.Tag;
        var target = targetTreeNode.Tag;

        if (draggedObject == null)
        {
            return ValidateFolderDrop(draggedNode, targetTreeNode);
        }

        if(target is StandardElementSave)
        {
            // nothing can be dropped on standard elements:
            return false;
        }
        if(targetTreeNode.IsTopStandardElementTreeNode())
        {
            // nothing can be dropped on the standard elements folder:
            return false;
        }
        if(targetTreeNode.IsTopComponentContainerTreeNode())
        {
            if(draggedObject is StandardElementSave || draggedObject is BehaviorSave)
            {
                return false;
            }
        }
        if(draggedObject is ScreenSave && !targetTreeNode.IsScreensFolderTreeNode() && !targetTreeNode.IsTopScreenContainerTreeNode())
        {
            // screens cannot be added to anything else:
            return false;
        }

        ElementSave? targetElement = target as ElementSave;
        BehaviorSave? targetBehavior = target as BehaviorSave;



        if (target is InstanceSave targetInstance)
        {
            targetElement = ObjectFinder.Self.GetElementContainerOf(targetInstance);
            targetBehavior = ObjectFinder.Self.GetBehaviorContainerOf(targetInstance);
        }

        if(draggedObject is BehaviorSave behavior)
        {
            // behaviors cannot be added to screens currently:
            return targetElement is ComponentSave && !_projectRestrictions.AreBehaviorsDisabled;
        }

        if (targetBehavior != null && _projectRestrictions.AreBehaviorsDisabled)
        {
            return false;
        }

        if(draggedObject is ElementSave draggedElement)
        {
            if ((targetElement != null || targetBehavior != null) &&
                _projectRestrictions.IsInstanceTypeBlocked(draggedElement))
            {
                return false;
            }

            if(targetElement != null)
            {
                return _circularReferenceManager.CanTypeBeAddedToElement(
                    targetElement, draggedElement.Name);
            }
            else if(
                ( (targetTreeNode.IsComponentsFolderTreeNode() || targetTreeNode.IsTopComponentContainerTreeNode()) && draggedElement is ComponentSave) ||
                ( (targetTreeNode.IsScreensFolderTreeNode() || targetTreeNode.IsTopScreenContainerTreeNode()) && draggedElement is ScreenSave)
                )
            {
                var fullFolderPath = targetTreeNode.GetFullFilePath();

                var fullElementFilePath = GetFullPathXmlFile(draggedElement)?.GetDirectoryContainingThis();

                // If not equal, it was moved to a different folder, which is allowed:
                return fullFolderPath != fullElementFilePath;
            }
            else if(targetBehavior != null)
            {
                return draggedObject is StandardElementSave ||
                    draggedObject is ComponentSave;
            }
        }

        if(draggedObject is InstanceSave draggedInstance)
        {
            if (targetElement != null)
            {
                bool isSameElement = targetElement == draggedInstance.ParentContainer;

                if(isSameElement)
                {
                    return true;
                }
                else
                {
                    if (ObjectFinder.Self.GetElementSave(draggedInstance) is { } draggedType &&
                        _projectRestrictions.IsInstanceTypeBlocked(draggedType))
                    {
                        return false;
                    }

                    // do circular reference checks:
                    return _circularReferenceManager.CanTypeBeAddedToElement(
                        targetElement, draggedInstance.BaseType);
                }
            }
            else if(targetBehavior != null)
            {
                // Instances can always be added to behaviors:
                return true;
            }
        }

        return false;
    }

    private bool ValidateFolderDrop(ITreeNode draggedFolderNode, ITreeNode targetTreeNode)
    {
        bool isDraggedComponentsFolder = draggedFolderNode.IsComponentsFolderTreeNode();
        bool isDraggedScreensFolder = draggedFolderNode.IsScreensFolderTreeNode();

        // Only component and screen subfolders can be dragged
        if (!isDraggedComponentsFolder && !isDraggedScreensFolder)
        {
            return false;
        }

        // Target must be in the same folder hierarchy as the source
        bool isTargetInSameHierarchy;
        if (isDraggedComponentsFolder)
        {
            isTargetInSameHierarchy = targetTreeNode.IsComponentsFolderTreeNode() || targetTreeNode.IsTopComponentContainerTreeNode();
        }
        else if (isDraggedScreensFolder)
        {
            isTargetInSameHierarchy = targetTreeNode.IsScreensFolderTreeNode() || targetTreeNode.IsTopScreenContainerTreeNode();
        }
        else
        {
            return false;
        }

        if (!isTargetInSameHierarchy)
        {
            return false;
        }

        var draggedPath = draggedFolderNode.GetFullFilePath();
        var targetPath = targetTreeNode.GetFullFilePath();

        if (draggedPath == null || targetPath == null)
        {
            return false;
        }

        // Foo and foo are one folder only where the file system ignores case.
        StringComparison pathComparison = _pathCaseSensitivity.GetComparison(draggedPath.FullPath);

        // Cannot drop onto itself
        if (IsSameFolder(draggedPath, targetPath, pathComparison))
        {
            return false;
        }

        // Cannot drop into a descendant of itself (circular move)
        if (targetPath.FullPath.StartsWith(draggedPath.FullPath, pathComparison))
        {
            return false;
        }

        // Cannot drop into current parent (no-op)
        var parentPath = draggedFolderNode.Parent?.GetFullFilePath();
        if (parentPath != null && IsSameFolder(targetPath, parentPath, pathComparison))
        {
            return false;
        }

        return true;
    }

    // FilePath's == ignores case everywhere; this ignores it only where the file system does.
    private static bool IsSameFolder(FilePath first, FilePath second, StringComparison pathComparison) =>
        string.Equals(first.FullPath, second.FullPath, pathComparison);

    public void OnNodeSortingDropped(IEnumerable<ITreeNode> draggedNodes, ITreeNode targetNode, DropTarget? dropTarget)
    {
        // Sort so that folders come first (they restructure the tree), then
        // InstanceSaves by source index. The direction depends on DropPosition:
        // BeforeSibling and Append both need ASCENDING processing; AfterSibling/InsertAt need
        // DESCENDING. The distinguishing factor is whether the anchor is fixed (outside the
        // dragged batch) or grows to include already-moved siblings from this same batch:
        //   - BeforeSibling/AfterSibling/InsertAt anchor on a literal sibling or index that
        //     doesn't shift as a result of this batch's own inserts, so each subsequent item
        //     stacks at that same fixed spot — descending order (AfterSibling/InsertAt) or
        //     ascending order (BeforeSibling) makes that stacking come out in drag-order.
        //   - Append's anchor (ResolveFlatListPositionForReorder / FindLastSiblingOfParent) is
        //     recomputed from the CURRENT flat list on every call, so once the first dragged
        //     instance is attached to the target container it becomes the anchor for the next
        //     one. Descending order would then stack the highest-source-index item closest to
        //     the container and reverse drag order (#4825); ascending order attaches each item
        //     right after the previous one and preserves it.
        bool ascendingForSiblings = dropTarget?.Position is DropPosition.BeforeSibling or DropPosition.Append;

        var orderedByTag = draggedNodes.OrderBy(n => n.Tag == null ? 0 : 1);
        var sortedNodes = (ascendingForSiblings
            ? orderedByTag.ThenBy(InstanceSourceIndex)
            : orderedByTag.ThenByDescending(InstanceSourceIndex))
            .ToList();

        // The drop changes the element it lands in, which need not be the selected one (#4692), so
        // the lock targets that element; a drop onto a folder or behavior changes no element.
        ElementSave? changedElement = dropTarget?.ParentElement ?? GetElementOf(targetNode);
        using var undoLock = changedElement != null
            ? _undoManager.RequestLock(changedElement)
            : _undoManager.RequestLock();
        // Each dragged node saves what it changes: one write per file once all have landed.
        using IDisposable saveBatch = _fileCommands.BeginAutoSaveBatch();
        using IDisposable siblingBatch = _variableReferenceLogic.BeginSiblingBatch();

        foreach (var node in sortedNodes)
        {
            HandleDroppedItemOnTreeView(node, targetNode, dropTarget);
        }
    }

    /// <summary>The element <paramref name="node"/> stands for or belongs to, or null for a folder or behavior node.</summary>
    private static ElementSave? GetElementOf(ITreeNode node) => node.Tag switch
    {
        ElementSave element => element,
        InstanceSave instance => instance.ParentContainer,
        _ => null,
    };

    // The order the tree shows, so instances dragged together keep it.
    private static int InstanceSourceIndex(ITreeNode node) =>
        node.Tag is InstanceSave { ParentContainer: { } container } instance
            ? new InstanceSiblingGroups(container).InOrder.ToList().IndexOf(instance)
            : int.MinValue;

    private void HandleDroppedFolder(ITreeNode draggedFolderNode, ITreeNode targetNode)
    {
        var oldFullPath = draggedFolderNode.GetFullFilePath();
        var targetFullPath = targetNode.GetFullFilePath();
        if (oldFullPath == null || targetFullPath == null)
        {
            return;
        }

        string folderName = draggedFolderNode.Text;
        // Through FilePath so the separator is the platform's own: a backslash is a file name
        // character on macOS and Linux, where it would end up in the folder's name.
        string newFullPath = new FilePath(targetFullPath.FullPath + folderName + "/").FullPath;

        if (Directory.Exists(newFullPath))
        {
            RefuseWithMessage(
                $"A folder named \"{folderName}\" already exists at the destination.");
            return;
        }

        // Folder nodes only exist once the project is saved.
        string projectFolder =
            FileManager.GetDirectory(_projectManager.GetLoadedProject().GetSavedFileName());

        bool isScreens = draggedFolderNode.IsScreensFolderTreeNode();
        if (!isScreens && !draggedFolderNode.IsComponentsFolderTreeNode())
        {
            return;
        }
        string elementsRoot = projectFolder + (isScreens ? ElementReference.ScreenSubfolder : ElementReference.ComponentSubfolder) + "/";

        try
        {
            _folderMover.Move(new FolderMove(isScreens, elementsRoot, oldFullPath.FullPath, newFullPath), "move",
                FolderName(oldFullPath.FullPath, elementsRoot), FolderName(newFullPath, elementsRoot));
        }
        catch (Exception e)
        {
            _dialogService.ShowMessage($"Could not move the folder. Additional information:\n{e}");
        }
    }

    // The folder as the tree shows it, with its parent folders: Widgets/Controls.
    private static string FolderName(string fullPath, string elementsRoot) =>
        FileManager.MakeRelative(fullPath, elementsRoot, preserveCase: true).Replace("\\", "/").TrimEnd('/');

    public void OnFilesDroppedInTreeView(string[] files, ITreeNode? targetTreeNode)
    {

        // The main window opens a dropped project, so nothing gets imported into the one it replaces.
        if (files != null && !files.Any(GumProjectSave.IsProjectFile))
        {
            var isTargetRootScreenTreeNode = targetTreeNode.IsTopScreenContainerTreeNode();
            foreach (FilePath file in files)
            {
                // A JSON-format screen file drops the same way its XML counterpart does (issue #4595).
                bool isScreenFile = file.Extension == GumProjectSave.ScreenExtension
                    || file.Extension == GumProjectSave.ScreenJsonExtension;
                if (isScreenFile && isTargetRootScreenTreeNode)
                {
                    _importLogic.ImportScreen(file);
                }
            }
        }
    }

    private void HandleDroppedItemOnTreeView(ITreeNode draggedNode, ITreeNode treeNodeDroppedOn, DropTarget? dropTarget)
    {
        var draggedObject = draggedNode.Tag;
        if (ToolLog.IsEnabled)
        {
            ToolLog.Write("tree.drop", detail: $"\"{draggedNode.Text}\" on \"{treeNodeDroppedOn.Text}\" {dropTarget?.Position}");
        }
        if (treeNodeDroppedOn != null)
        {
            object? targetTag = treeNodeDroppedOn.Tag;

            if (draggedObject == null)
            {
                HandleDroppedFolder(draggedNode, treeNodeDroppedOn);
            }
            else if (draggedObject is ElementSave)
            {
                HandleDroppedElementSave(draggedObject, treeNodeDroppedOn, targetTag, treeNodeDroppedOn, dropTarget);
            }
            else if (draggedObject is InstanceSave)
            {
                HandleDroppedInstance(draggedObject, treeNodeDroppedOn, dropTarget);
            }
            else if(draggedObject is BehaviorSave behaviorSave)
            {
                HandleDroppedBehavior(behaviorSave, treeNodeDroppedOn);
            }
        }
    }

    public void OnNodeObjectDroppedInWireframe(object draggedObject, InstanceSave? instanceUnderCursor = null)
    {
        if (_selectedState.CustomCurrentStateSave != null)
        {
            _guiCommands.PrintOutput($"Drop ignored: {PreviewBlockedReason}.");
            return;
        }

        ElementSave? draggedAsElementSave = draggedObject as ElementSave;
        ElementSave? target = _wireframeObjectManager.ElementShowing;

        // Depending on how fast the user clicks the UI may think they dragged an instance rather than
        // an element, so let's protect against that with this null check.
        if (draggedAsElementSave != null && target is not null)
        {
            // Bundle the instance creation and the cursor-driven X/Y assignment into a
            // single undo entry. Without this lock, AddInstance records its own undo via
            // the InstanceAdd plugin event, and the subsequent X/Y SetValue calls leak
            // into whatever edit comes next. (issue #2658)
            using var undoLock = _undoManager.RequestLock();

            // Attach the new instance to the current selection only when the drop both hit-tests
            // onto an instance AND that instance is the current selection (#4834) — landing on a
            // different, unselected instance (or missing every instance) keeps the old top-level
            // append behavior even though something happens to be selected.
            InstanceSave? selectedInstance = _selectedState.SelectedInstance;
            InstanceSave? parentInstance = selectedInstance != null && instanceUnderCursor == selectedInstance &&
                !_projectRestrictions.IsHierarchyBlockedFor(draggedAsElementSave)
                ? selectedInstance
                : null;

            var newInstance = _addInstanceLogic.AddInstance(draggedAsElementSave, (object?)parentInstance ?? target);

            float worldX, worldY;

            var position = _pluginManager.GetWorldCursorPosition();

            worldX = position?.X ?? 0;
            worldY = position?.Y ?? 0;

            if(newInstance != null)
            {
                SetInstanceToPosition(worldX, worldY, newInstance, parentInstance);

                SaveAndRefresh();
            }
        }
    }

    private const string PreviewBlockedReason = "an animation preview is showing; select a state to edit the canvas";

    /// <inheritdoc/>
    public string? GetFileDropBlockedReason()
    {
        if (_selectedState.SelectedStandardElement != null)
        {
            return $"a Standard element ({_selectedState.SelectedStandardElement.Name}) is selected — select a Screen or Component instead";
        }
        if (_selectedState.SelectedElement == null)
        {
            return "no Screen or Component is selected";
        }
        if (_selectedState.CustomCurrentStateSave != null)
        {
            return PreviewBlockedReason;
        }
        if (_selectedState.SelectedStateSave == null)
        {
            return "no state is selected";
        }
        return null;
    }

    /// <inheritdoc/>
    public DragAcceptDecision DecideWireframeDragEffect(bool hasFileDrop, bool hasNodes)
    {
        // The canvas shows a preview, not a state, and is not edited while it does, as with the wireframe editor.
        if (_selectedState.CustomCurrentStateSave != null)
        {
            return new DragAcceptDecision(Accept: false, BlockedReason: PreviewBlockedReason);
        }

        string? fileDropBlockedReason = GetFileDropBlockedReason();
        bool canDropFile = hasFileDrop && fileDropBlockedReason == null;

        if (canDropFile || hasNodes)
        {
            return new DragAcceptDecision(Accept: true, BlockedReason: null);
        }

        if (hasFileDrop && fileDropBlockedReason != null)
        {
            // The drop is being rejected (no Copy cursor). Surface why so an
            // otherwise-silent "drag+drop stopped working" is diagnosable (#3128).
            return new DragAcceptDecision(Accept: false, BlockedReason: fileDropBlockedReason);
        }

        return new DragAcceptDecision(Accept: false, BlockedReason: null);
    }

    private void SaveAndRefresh()
    {
        _fileCommands.TryAutoSaveCurrentElement();
        _guiCommands.RefreshVariables();
        // The instance was added to the selected element, so only its nodes need a refresh.
        _guiCommands.RefreshElementTreeView(_selectedState.SelectedElement);

        _wireframeObjectManager.RefreshAll(true);
    }

    public void SetInstanceToPosition(float worldX, float worldY, InstanceSave instance, InstanceSave? parentInstance = null)
    {
        using IDisposable unsnapped = _wireframeObjectManager.LayoutWithoutSnapping();
        var component = _selectedState.SelectedComponent;

        float xToSet = worldX;
        float yToSet = worldY;

        float containerLeft = 0;
        float containerTop = 0;

        var project = _projectState.GetLoadedProject();
        float containerWidth = project.DefaultCanvasWidth;
        float containerHeight = project.DefaultCanvasHeight;

        if (component != null && _wireframeObjectManager.GetRepresentation(component) is { } runtime)
        {
            containerLeft = runtime.GetAbsoluteLeft();
            containerTop = runtime.GetAbsoluteTop();

            containerWidth = runtime.Width;
            containerHeight = runtime.Height;

        }
        else
        {
            // leave default
        }

        if (parentInstance != null)
        {
            // The instance is being attached as a child of parentInstance rather than the
            // top-level element/component root, so its X/Y is relative to parentInstance's own
            // bounds, not the element's (issue #4834 follow-up: the parent isn't necessarily at
            // the canvas origin the way the top-level root is). Falls back to the root-relative
            // container above if the parent's representation can't be found for some reason.
            var parentRuntime = _wireframeObjectManager.GetRepresentation(parentInstance);
            if (parentRuntime != null)
            {
                containerLeft = parentRuntime.GetAbsoluteLeft();
                containerTop = parentRuntime.GetAbsoluteTop();

                containerWidth = parentRuntime.Width;
                containerHeight = parentRuntime.Height;
            }
        }

        var differenceX = worldX - containerLeft;



        // A new instance's values go in the default state even when a category state is selected.
        StateSave defaultState = (instance.ParentContainer ?? throw new InvalidOperationException($"{instance.Name} is in no element"))
            .GetDefaultStateOrThrow();
        // Every standard type defines XUnits and YUnits, so the dropped instance has both.
        var instanceXUnits = (PositionUnitType)(defaultState.GetValueRecursive($"{instance.Name}.XUnits")
            ?? throw new InvalidOperationException($"{instance.Name} has no XUnits"));
        var asGeneralXUnitType = UnitConverter.ConvertToGeneralUnit(instanceXUnits);
        xToSet = UnitConverter.Self.ConvertXPosition(differenceX, GeneralUnitType.PixelsFromSmall, asGeneralXUnitType, containerWidth);

        var differenceY = worldY - containerTop;
        var instanceYUnits = (PositionUnitType)(defaultState.GetValueRecursive($"{instance.Name}.YUnits")
            ?? throw new InvalidOperationException($"{instance.Name} has no YUnits"));
        var asGeneralYUnitType = UnitConverter.ConvertToGeneralUnit(instanceYUnits);
        yToSet = UnitConverter.Self.ConvertYPosition(differenceY, GeneralUnitType.PixelsFromSmall, asGeneralYUnitType, containerHeight);


        defaultState.SetValue(instance.Name + ".X", xToSet, "float");
        defaultState.SetValue(instance.Name + ".Y", yToSet, "float");
    }

    #endregion
}
