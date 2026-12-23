using System;
using System.Collections.Generic;
using System.Linq;
using Gum.ToolCommands;
using Gum.DataTypes;
using Gum.ProjectServices.Editing;
using Gum.ToolStates;
using System.Diagnostics;
using System.IO;
using ToolsUtilities;
using Gum.Logic;
using Gum.DataTypes.Behaviors;
using Gum.PropertyGridHelpers;
using Gum.Controls;
using Gum.Commands;
using Gum.Dialogs;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.Plugins.ImportPlugin.ViewModel;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ViewModels;

namespace Gum.Managers;

public partial class ElementTreeViewManager
{

    #region Menu helpers

    /// <summary>
    /// The standard element type names that can be added as a child/sibling instance for
    /// <paramref name="gumProject"/>. Reads the project's actual <see cref="GumProjectSave.StandardElements"/>
    /// instead of a hardcoded list, so a type that isn't seeded into this project (e.g. the deprecated
    /// "ColoredRectangle", excluded from new projects since #2965 phase 2) never appears as a choice that
    /// would crash when instantiated (#4499). "Component" is excluded because it's a StandardElementSave
    /// used internally for default-value lookups, not a type meant to be instantiated directly.
    /// </summary>
    internal static List<string> GetAvailableStandardInstanceTypes(GumProjectSave? gumProject, IProjectRestrictions projectRestrictions)
    {
        if (gumProject == null)
        {
            return new List<string>();
        }

        var typeNames = gumProject.StandardElements
            .Where(standard => standard.Name != "Component")
            .Where(standard => !projectRestrictions.IsStandardTypeBlocked(standard.Name))
            .Select(standard => standard.Name)
            .ToList();

        return SortStandardTypeNamesForPalette(typeNames);
    }

    // The menu being built by BuildContextMenuItems.
    private List<ContextMenuItemViewModel> _contextMenuItems;

    private void AddMenuItem(string text, Action clickAction, KeyCombination? shortcut = null, string? iconKey = null) =>
        _contextMenuItems.Add(new ContextMenuItemViewModel { Text = text, Action = clickAction, Shortcut = shortcut, IconKey = iconKey });

    private void AddSeparator() => _contextMenuItems.Add(new ContextMenuItemViewModel { IsSeparator = true });

    private void AddFolderMenuItems()
    {
        var folderCount = _selectedState.SelectedTreeNodes
            .Count(n => n.IsScreensFolderTreeNode() || n.IsComponentsFolderTreeNode());
        var deleteText = folderCount > 1 ? $"Delete {folderCount} Folders" : "Delete Folder";
        AddMenuItem(deleteText, HandleDeleteFolder, _hotkeyManager.Delete, ContextMenuIconKeys.Delete);
        if (folderCount == 1)
        {
            AddMenuItem("Rename Folder", HandleRenameFolder, _hotkeyManager.Rename, ContextMenuIconKeys.Rename);
        }
    }

    #endregion

    #region Event handlers

    void HandleDeleteObject()
    {
        _editCommands.DeleteSelection();
    }

    void HandleDuplicateElement()
    {
        if (_selectedState.SelectedScreen != null ||
            _selectedState.SelectedComponent != null)
        {
            _editCommands.DuplicateSelectedElement();
        }
    }

    void HandleDuplicateInstance()
    {
        _copyPasteLogic.OnDuplicate(CopyType.InstanceOrElement);
    }

    void HandleGoToDefinition()
    {
        if (_selectedState.SelectedInstance != null)
        {
            ElementSave? element = ObjectFinder.Self.GetElementSave(_selectedState.SelectedInstance);

            _selectedState.SelectedElement = element;
        }
    }

    void HandleCreateComponent()
    {
        if (_selectedState.SelectedScreen != null ||
            _selectedState.SelectedComponent != null)
        {
            _editCommands.ShowCreateComponentFromInstancesDialog();
        }
    }

    void HandleForceSaveObject()
    {
        if (_selectedState.SelectedElement is { } element)
        {
            _fileCommands.ForceSaveElement(element);
        }
    }

    void HandleCopyFullPath()
    {
        ElementSave? element = _selectedState.SelectedElement;
        if (element == null)
        {
            return;
        }
        string fullPath = _fileCommands.GetFullPathXmlFile(element, element.Name)!.FullPath;
        try
        {
            _clipboardService.SetText(fullPath);
        }
        catch
        {
            // Clipboard access can throw if another process holds it; ignore.
        }
    }

    void HandleAddFolder()
    {
        if (SelectedNode != null)
        {
            _editCommands.ShowAddFolderDialog();
        }
    }


    void HandleViewInExplorer()
    {
        var treeNode = _selectedState.SelectedTreeNode;

        if (treeNode != null)
        {
            FilePath? fullFilePath;
            if (treeNode.Tag is ElementSave elementSave)
            {
                fullFilePath = _fileCommands.GetFullPathXmlFile(elementSave, elementSave.Name);
            }
            else if (treeNode.Tag is BehaviorSave behaviorSave)
            {
                fullFilePath = _fileCommands.GetFullPathXmlFile(behaviorSave);
            }
            else
            {
                // A top folder node of an unsaved project tells the user why itself.
                fullFilePath = treeNode.GetFullFilePath();
            }

            // Null when the project was never saved, so it has no folder yet.
            if (fullFilePath == null)
            {
                if (treeNode.Tag != null)
                {
                    _dialogService.ShowMessage("The project must be saved before its files can be shown.");
                }
                return;
            }

            string fullFile = fullFilePath.FullPath;
            bool isFolder = fullFile.EndsWith("\\") || fullFile.EndsWith("/");

            try
            {
                if (isFolder)
                {
                    if (!System.IO.Directory.Exists(fullFile))
                    {
                        // The folder doesn't exist, but if it's a standard folder we can make one:
                        if (treeNode.IsTopComponentContainerTreeNode() ||
                            treeNode.IsTopScreenContainerTreeNode())
                        {
                            System.IO.Directory.CreateDirectory(fullFile);
                        }
                    }
                    _fileSystemRevealService.OpenFolder(fullFile);
                }
                else
                {
                    _fileSystemRevealService.RevealFile(fullFile);
                }
            }
            catch (Exception exc)
            {
                _dialogService.ShowMessage("Could not open location:\n\n" + exc.ToString());
            }
        }
    }

    void HandleDeleteFolder()
    {
        var folderNodes = _selectedState.SelectedTreeNodes
            .Where(n => n.IsScreensFolderTreeNode() || n.IsComponentsFolderTreeNode())
            .ToList();

        if (folderNodes.Count > 0)
        {
            _deleteLogic.DeleteFolders(folderNodes);
        }
    }

    #endregion


    /// <summary>The right-click menu for the current selection; empty when nothing applies.</summary>
    internal IReadOnlyList<ContextMenuItemViewModel> BuildContextMenuItems()
    {
        _contextMenuItems = new List<ContextMenuItemViewModel>();

        if (SelectedNode != null)
        {
            // Check for mixed-type selections by reading directly from tree view
            var allSelectedTags = _selectedState.SelectedTreeNodes
                .Select(n => n.Tag)
                .Where(t => t != null)
                .ToList();

            var elementsFromTree = allSelectedTags.OfType<ElementSave>()
                .Where(e => e is not StandardElementSave).ToList();
            var behaviorsFromTree = allSelectedTags.OfType<BehaviorSave>().ToList();
            var instancesFromTree = allSelectedTags.OfType<InstanceSave>().ToList();

            int typesPresent = (elementsFromTree.Count > 0 ? 1 : 0)
                + (behaviorsFromTree.Count > 0 ? 1 : 0)
                + (instancesFromTree.Count > 0 ? 1 : 0);

            if (typesPresent > 1)
            {
                int totalCount = elementsFromTree.Count + behaviorsFromTree.Count + instancesFromTree.Count;
                AddMenuItem($"Delete {totalCount} items", HandleDeleteObject, _hotkeyManager.Delete, ContextMenuIconKeys.Delete);
            }

            #region InstanceSave
            // InstanceSave selected
            else if (_selectedState.SelectedInstance != null)
            {
                var containerElement = _selectedState.SelectedElement;
                AddMenuItem("Go to definition", HandleGoToDefinition, _hotkeyManager.GoToDefinition, ContextMenuIconKeys.GoToDefinition);

                // "Create Component" promotes a single instance into a new component (the instance's
                // children become the component's children). Multi-instance promotion isn't supported
                // yet, so only offer it when exactly one instance is selected.
                if (containerElement != null && _selectedState.SelectedInstances.Count() == 1 &&
                    !_projectRestrictions.AreComponentsDisabled)
                {
                    AddSeparator();

                    AddMenuItem("Create Component", HandleCreateComponent, iconKey: ContextMenuIconKeys.Component);
                }

                AddSeparator();

                var instances = _selectedState.SelectedInstances.ToList();
                var allLocked = instances.All(i => i.Locked);
                var lockText = instances.Count > 1
                    ? (allLocked ? $"Unlock {instances.Count} instances" : $"Lock {instances.Count} instances")
                    : (allLocked ? $"Unlock \"{_selectedState.SelectedInstance.Name}\"" : $"Lock \"{_selectedState.SelectedInstance.Name}\"");
                AddMenuItem(lockText, HandleToggleLock, iconKey: allLocked ? ContextMenuIconKeys.Unlock : ContextMenuIconKeys.Lock);

                var duplicateText = instances.Count > 1
                    ? $"Duplicate {instances.Count} instances"
                    : $"Duplicate \"{_selectedState.SelectedInstance.Name}\"";
                AddMenuItem(duplicateText, HandleDuplicateInstance, _hotkeyManager.Duplicate, ContextMenuIconKeys.Duplicate);

                var deleteText = instances.Count > 1
                    ? $"Delete {instances.Count} instances"
                    : $"Delete \"{_selectedState.SelectedInstance.Name}\"";
                AddMenuItem(deleteText, () => _editCommands.DeleteSelection(), _hotkeyManager.Delete, ContextMenuIconKeys.Delete);

                if (containerElement != null)
                {
                    AddSeparator();

                    if (!_projectRestrictions.IsHierarchyBlocked)
                    {
                        AddCreateInstanceMenuItems($"Add child object to \"{_selectedState.SelectedInstance.Name}\"", containerElement);

                        // Parent is only set in the default state, so its lock is read there too.
                        if (!new VariableLocks(containerElement, _selectedState.SelectedInstance, containerElement.GetDefaultStateOrThrow()).IsLocked("Parent"))
                        {
                            AddMenuItem($"Add parent object to \"{_selectedState.SelectedInstance.Name}\"",
                                () => _dialogService.Show<AddInstanceDialogViewModel>(x => x.IsAddingAsParentToSelectedInstance = true), iconKey: ContextMenuIconKeys.AddParent);
                        }
                    }

                    if (!string.IsNullOrEmpty(containerElement?.BaseType))
                    {
                        var containerBase = ObjectFinder.Self.GetElementSave(containerElement.BaseType);

                        if ((containerBase is ScreenSave || containerBase is ComponentSave) &&
                            CanMoveToBase(_selectedState.SelectedInstances, containerElement!))
                        {
                            AddMenuItem($"Add \"{_selectedState.SelectedInstance.Name}\" to base {Gum.Logic.ElementDisplayText.QuotedWithBaseType(containerBase)}",
                                () => HandleMoveToBase(_selectedState.SelectedInstances, containerElement, containerBase), iconKey: ContextMenuIconKeys.MoveToBase);
                        }
                    }

                }
                AddCopyMenuItems();
                AddCutMenuItems();
                AddPasteMenuItems();
            }

            #endregion

            #region Screen or Component
            // ScreenSave or ComponentSave
            else if (((ElementSave?)_selectedState.SelectedScreen ?? _selectedState.SelectedComponent) is { } selectedElement)
            {
                AddMenuItem("View in explorer", HandleViewInExplorer, iconKey: ContextMenuIconKeys.ShowInFolder);

                AddMenuItem("View References", HandleViewReferences, iconKey: ContextMenuIconKeys.References);

                AddMenuItem("Copy Full Path", HandleCopyFullPath, iconKey: ContextMenuIconKeys.CopyPath);

                AddSeparator();

                AddCreateInstanceMenuItems($"Add object to \"{selectedElement.Name}\"", selectedElement);

                var duplicateText = $"Duplicate \"{selectedElement.Name}\"";
                AddMenuItem(duplicateText, HandleDuplicateElement, _hotkeyManager.Duplicate, ContextMenuIconKeys.Duplicate);

                AddSeparator();

                var selectedElements = _selectedState.SelectedElements.ToList();
                string elementDeleteText;
                if (selectedElements.Count > 1)
                {
                    bool allScreens = selectedElements.All(e => e is ScreenSave);
                    bool allComponents = selectedElements.All(e => e is ComponentSave);
                    if (allScreens)
                        elementDeleteText = $"Delete {selectedElements.Count} Screens";
                    else if (allComponents)
                        elementDeleteText = $"Delete {selectedElements.Count} Components";
                    else
                        elementDeleteText = $"Delete {selectedElements.Count} elements";
                }
                else
                {
                    elementDeleteText = $"Delete {Gum.Logic.ElementDisplayText.QuotedWithBaseType(selectedElement)}";
                }
                AddMenuItem(elementDeleteText, HandleDeleteObject, _hotkeyManager.Delete, ContextMenuIconKeys.Delete);

                AddSeparator();

                AddCopyMenuItems();
                AddCutMenuItems();
                AddPasteMenuItems();

                AddSeparator();

                AddMenuItem("Force Save Object", HandleForceSaveObject, iconKey: ContextMenuIconKeys.Save);

                // Add favorite toggle for components only
                if (_selectedState.SelectedComponent != null)
                {
                    var isFavorite = _favoriteComponentManager.IsFavorite(_selectedState.SelectedComponent);
                    var favoriteText = isFavorite ? "Remove from Favorites" : "Add to Favorites";
                    AddMenuItem(favoriteText, HandleToggleFavorite, iconKey: isFavorite ? ContextMenuIconKeys.Unfavorite : ContextMenuIconKeys.Favorite);
                }

            }
            #endregion

            #region Behavior

            else if (_selectedState.SelectedBehavior != null)
            {
                AddMenuItem("View in explorer", HandleViewInExplorer, iconKey: ContextMenuIconKeys.ShowInFolder);
                var selectedBehaviors = _selectedState.SelectedBehaviors.ToList();
                if (selectedBehaviors.Count == 1)
                {
                    AddMenuItem("Rename", () => _editCommands.AskToRenameBehavior(_selectedState.SelectedBehavior), _hotkeyManager.Rename, ContextMenuIconKeys.Rename);
                    AddSeparator();
                    AddCreateBehaviorInstanceMenuItems($"Add object to \"{_selectedState.SelectedBehavior.Name}\"");
                }
                AddSeparator();
                var behaviorDeleteText = selectedBehaviors.Count > 1
                    ? $"Delete {selectedBehaviors.Count} Behaviors"
                    : $"Delete \"{_selectedState.SelectedBehavior.Name}\"";
                AddMenuItem(behaviorDeleteText, HandleDeleteObject, _hotkeyManager.Delete, ContextMenuIconKeys.Delete);
            }

            #endregion

            #region Standard Element

            else if (_selectedState.SelectedStandardElement != null)
            {
                AddMenuItem("View in explorer", HandleViewInExplorer, iconKey: ContextMenuIconKeys.ShowInFolder);

                AddSeparator();

                AddMenuItem("Force Save Object", HandleForceSaveObject, iconKey: ContextMenuIconKeys.Save);
            }

            #endregion

            #region Screens Folder (top or contained)

            else if (SelectedNode.IsTopScreenContainerTreeNode() || SelectedNode.IsScreensFolderTreeNode())
            {
                AddMenuItem("Add Screen", _editCommands.ShowAddScreenDialog, iconKey: ContextMenuIconKeys.Screen);
                AddMenuItem("Import Screen", HandleImportScreen, iconKey: ContextMenuIconKeys.Import);
                AddMenuItem("Add Folder", HandleAddFolder, iconKey: ContextMenuIconKeys.AddFolder);
                AddMenuItem("View in explorer", HandleViewInExplorer, iconKey: ContextMenuIconKeys.ShowInFolder);

                if (SelectedNode.IsScreensFolderTreeNode())
                {
                    AddFolderMenuItems();
                }
            }

            #endregion

            #region Component Folder (top or contained)

            else if (SelectedNode.IsTopComponentContainerTreeNode() || SelectedNode.IsComponentsFolderTreeNode())
            {
                AddMenuItem("Add Component", _editCommands.ShowAddComponentDialog, iconKey: ContextMenuIconKeys.Component);
                if (!_projectRestrictions.AreComponentsDisabled)
                {
                    AddMenuItem("Import Components", HandleImportComponents, iconKey: ContextMenuIconKeys.Import);
                }
                AddMenuItem("Add Folder", HandleAddFolder, iconKey: ContextMenuIconKeys.AddFolder);
                AddMenuItem("View in explorer", HandleViewInExplorer, iconKey: ContextMenuIconKeys.ShowInFolder);

                if (SelectedNode.IsComponentsFolderTreeNode())
                {
                    AddFolderMenuItems();
                }
            }

            #endregion

            #region Standard Elements Folder (top)

            else if (SelectedNode.IsTopStandardElementTreeNode())
            {
                AddMenuItem("View in explorer", HandleViewInExplorer, iconKey: ContextMenuIconKeys.ShowInFolder);
            }

            #endregion

            #region Behavior Folder (top)

            else if (SelectedNode.IsTopBehaviorTreeNode())
            {
                AddMenuItem("Add Behavior", HandleAddBehavior, iconKey: ContextMenuIconKeys.Behavior);
                if (!_projectRestrictions.AreBehaviorsDisabled)
                {
                    AddMenuItem("Import Behavior", HandleImportBehavior, iconKey: ContextMenuIconKeys.Import);
                }
                AddMenuItem("View in explorer", HandleViewInExplorer, iconKey: ContextMenuIconKeys.ShowInFolder);

            }

            #endregion
        }

        return _contextMenuItems;
    }

    private void AddCreateInstanceMenuItems(string itemText, ElementSave parent)
    {
        var parentMenuItem = new ContextMenuItemViewModel { Text = itemText, IconKey = ContextMenuIconKeys.Add };
        _contextMenuItems.Add(parentMenuItem);

        // Add favorited components first
        var favoritedComponents = _favoriteComponentManager.GetFilteredFavoritedComponentsFor(
            parent,
            _circularReferenceManager);
        favoritedComponents.RemoveAll(_projectRestrictions.IsInstanceTypeBlocked);
        if (favoritedComponents.Count > 0)
        {
            foreach (var component in favoritedComponents)
            {
                var menuItem = new ContextMenuItemViewModel
                {
                    Text = component.Name,
                    IconKey = ContextMenuIconKeys.Component,
                };
                parentMenuItem.Children.Add(menuItem);

                menuItem.Action = () => _addInstanceLogic.AddInstanceAtDestination(component);
            }

            // Add separator after favorited components
            parentMenuItem.Children.Add(new ContextMenuItemViewModel { IsSeparator = true });
        }

        foreach (var type in GetAvailableStandardInstanceTypes(_projectState.GumProjectSave, _projectRestrictions))
        {
            var menuItem = new ContextMenuItemViewModel
            {
                Text = type,
                IconKey = $"{type}_Instance.png",
            };
            parentMenuItem.Children.Add(menuItem);

            menuItem.Action = () =>
            {
                if (ObjectFinder.Self.GetStandardElement(type) is { } standardElement)
                {
                    _addInstanceLogic.AddInstanceAtDestination(standardElement);
                }
            };
        }
    }

    private void AddCreateBehaviorInstanceMenuItems(string itemText)
    {
        var parentMenuItem = new ContextMenuItemViewModel { Text = itemText, IconKey = ContextMenuIconKeys.Add };
        _contextMenuItems.Add(parentMenuItem);

        foreach (var type in GetAvailableStandardInstanceTypes(_projectState.GumProjectSave, _projectRestrictions))
        {
            var menuItem = new ContextMenuItemViewModel
            {
                Text = type,
                IconKey = $"{type}_Instance.png",
            };
            parentMenuItem.Children.Add(menuItem);

            menuItem.Action = () =>
            {
                if (ObjectFinder.Self.GetStandardElement(type) is { } standardElement)
                {
                    _addInstanceLogic.AddInstanceAtDestination(standardElement);
                }
            };
        }
    }

    private void AddCopyMenuItems()
    {
        AddMenuItem("Copy", () => _copyPasteLogic.OnCopy(CopyType.InstanceOrElement), _hotkeyManager.Copy, ContextMenuIconKeys.Copy);
    }

    private void AddCutMenuItems()
    {
        AddMenuItem("Cut", () => _copyPasteLogic.OnCut(CopyType.InstanceOrElement), _hotkeyManager.Cut, ContextMenuIconKeys.Cut);
    }

    private void AddPasteMenuItems()
    {
        if (_copyPasteLogic.CopiedData.CopiedInstancesRecursive.Count > 0)
        {
            // Ctrl+V pastes Recursive (see HotkeyManager.HandleCopyCutPaste), so only this variant -
            // not "Paste Top Level Instance(s)" below - gets the shortcut label.
            AddMenuItem("Paste", () => _copyPasteLogic.OnPaste(CopyType.InstanceOrElement, TopOrRecursive.Recursive), _hotkeyManager.Paste, ContextMenuIconKeys.Paste);
        }
        if (_copyPasteLogic.CopiedData.CopiedInstancesSelected.Count > 0)
        {
            string text;
            if (_copyPasteLogic.CopiedData.CopiedInstancesSelected.Count == 1)
                text = "Paste Top Level Instance";
            else
                text = "Paste Top Level Instances";

            AddMenuItem(text, () => _copyPasteLogic.OnPaste(CopyType.InstanceOrElement, TopOrRecursive.Top), iconKey: ContextMenuIconKeys.Paste);
        }
    }

    /// <summary>
    /// False when moving the instances into the base would create an instance of a type the project
    /// does not support, or would drop the Parent of an instance whose type has no hierarchy.
    /// </summary>
    private bool CanMoveToBase(IEnumerable<InstanceSave> instances, ElementSave derivedElement)
    {
        foreach (InstanceSave instance in instances)
        {
            if (ObjectFinder.Self.GetElementSave(instance) is not { } instanceType)
            {
                continue;
            }
            if (_projectRestrictions.IsInstanceTypeBlocked(instanceType))
            {
                return false;
            }
            bool hasParent = !string.IsNullOrEmpty(derivedElement.DefaultState?.GetValue($"{instance.Name}.Parent") as string);
            if (hasParent && _projectRestrictions.IsHierarchyBlockedFor(instanceType))
            {
                return false;
            }
        }
        return true;
    }

    private void HandleMoveToBase(IEnumerable<InstanceSave> instances, ElementSave derivedElement, ElementSave baseElement)
    {
        // The derived element inherits the instance by its name, so the base cannot take it under another one.
        foreach (InstanceSave instance in instances)
        {
            if (!_nameVerifier.IsInstanceNameValid(instance.Name, instance, baseElement, out string? whyNotValid))
            {
                _dialogService.ShowMessage(whyNotValid);
                return;
            }
        }

        // Each element records its own undo step. The derived element's is recorded first, while it is
        // still selected: the paste below selects the new instances in the base element.
        using (_undoManager.RequestLock(derivedElement))
        {
            foreach (var instance in instances)
            {
                instance.DefinedByBase = true;
            }
            _fileCommands.TryAutoSaveElement(derivedElement);
        }

        using var baseUndoLock = _undoManager.RequestLock(baseElement);
        _copyPasteLogic.PasteInstanceSaves(
            instances.ToList(),
            derivedElement.DefaultState is { } defaultState
                ? new List<DataTypes.Variables.StateSave> { defaultState.Clone() }
                : new List<DataTypes.Variables.StateSave>(),
            baseElement,
            null);
    }

    private void HandleToggleLock()
    {
        var instances = _selectedState.SelectedInstances.ToList();
        var element = _selectedState.SelectedElement;
        if (element == null || instances.Count == 0) return;

        var shouldLock = instances.Any(i => !i.Locked);

        using var undoLock = _undoManager.RequestLock();

        for (int i = 0; i < instances.Count; i++)
        {
            var instance = instances[i];
            if (instance.Locked != shouldLock)
            {
                var oldValue = instance.Locked;
                instance.Locked = shouldLock;
                var isLast = i == instances.Count - 1;
                _setVariableLogic.PropertyValueChanged("Locked", oldValue, instance, element.DefaultState,
                    refresh: isLast, trySave: isLast);
            }
        }
    }

    private void HandleToggleFavorite()
    {
        var component = _selectedState.SelectedComponent;
        if (component == null) return;

        var isFavorite = _favoriteComponentManager.IsFavorite(component);
        if (isFavorite)
        {
            _favoriteComponentManager.RemoveFromFavorites(component);
        }
        else
        {
            _favoriteComponentManager.AddToFavorites(component);
        }
    }

    private void HandleViewReferences()
    {
        _dialogService.Show<DisplayReferencesDialog>(vm => vm.ElementSave = _selectedState.SelectedElement);
    }

    private void HandleRenameFolder()
    {
        _dialogService.Show<RenameFolderDialogViewModel>(vm =>
        {
            vm.FolderNode = SelectedNode;
        });
    }

    private void HandleAddBehavior()
    {
        _editCommands.AddBehavior();
    }

    private void HandleImportBehavior()
    {
        if (_editCommands.EnsureProjectSaved("importing behaviors"))
        {
            _dialogService.Show<ImportBehaviorDialog>();
        }
    }

    private void HandleImportScreen()
    {
        if (_editCommands.EnsureProjectSaved("importing screens"))
        {
            _dialogService.Show<ImportScreenDialog>();
        }
    }

    private void HandleImportComponents()
    {
        if (_editCommands.EnsureProjectSaved("importing components"))
        {
            _dialogService.Show<ImportComponentDialog>();
        }
    }

}
