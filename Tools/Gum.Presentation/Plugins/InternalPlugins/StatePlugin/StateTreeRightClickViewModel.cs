using System;
using System.Collections.Generic;
using System.Linq;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Gum.Input;
using Gum.Logic;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.StatePlugin;
using Gum.ProjectServices.Editing;
using Gum.Services.Dialogs;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Undo;
using Gum.ViewModels;
using ToolsUtilities;

namespace Gum.Managers;

/// <summary>
/// Headless decision logic behind <see cref="StateTreeRightClickService.PopulateContextMenu"/>
/// (ADR-0005): which items to show for the current selection, their header text, and the actions
/// they perform. <see cref="StateTreeRightClickService"/> hands the returned
/// the returned <see cref="ContextMenuItemViewModel"/> tree into real WPF <c>ContextMenu</c> items,
/// and for the one WPF-only side effect ("Move Up"/"Move Down" re-populating the live context menu
/// so its enabled state is fresh for the next right-click).
/// </summary>
public class StateTreeRightClickViewModel
{
    private readonly ISelectedState _selectedState;
    private readonly IElementCommands _elementCommands;
    private readonly IEditCommands _editCommands;
    private readonly IDialogService _dialogService;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly ICopyPasteLogic _copyPasteLogic;
    private readonly IUndoManager _undoManager;
    private readonly IPluginManager _pluginManager;

    public StateTreeRightClickViewModel(
        ISelectedState selectedState,
        IElementCommands elementCommands,
        IEditCommands editCommands,
        IDialogService dialogService,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        ICopyPasteLogic copyPasteLogic,
        IUndoManager undoManager,
        IPluginManager pluginManager)
    {
        _selectedState = selectedState;
        _elementCommands = elementCommands;
        _editCommands = editCommands;
        _dialogService = dialogService;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _copyPasteLogic = copyPasteLogic;
        _undoManager = undoManager;
        _pluginManager = pluginManager;
    }

    /// <summary>
    /// Builds the right-click menu items for the currently selected state/category.
    /// </summary>
    /// <param name="moveUpClick">
    /// Overrides the "^ Move Up" item's action, used by <see cref="StateTreeRightClickService"/>
    /// to re-populate the live WPF context menu after a successful move. Defaults to a move with no
    /// further side effect, which is sufficient for headless callers/tests.
    /// </param>
    /// <param name="moveDownClick">Same as <paramref name="moveUpClick"/>, for "v Move Down".</param>
    public List<ContextMenuItemViewModel> GetMenuItems(Action? moveUpClick = null, Action? moveDownClick = null)
    {
        var items = new List<ContextMenuItemViewModel>();

        if (_selectedState.SelectedStateContainer == null)
        {
            return items;
        }

        if (_selectedState.SelectedStateCategorySave != null)
        {
            // As of 5/24/2023, we no longer support uncategorized states
            items.Add(new ContextMenuItemViewModel
            {
                Text = "Add State",
                IconKey = ContextMenuIconKeys.State,
                Action = () => _dialogService.Show<AddStateDialogViewModel>()
            });
        }

        items.Add(new ContextMenuItemViewModel
        {
            Text = "Add Category",
            IconKey = ContextMenuIconKeys.Category,
            Action = () => _dialogService.Show<AddCategoryDialogViewModel>()
        });

        if (_copyPasteLogic.CopiedData.CopiedCategory != null)
        {
            items.Add(new ContextMenuItemViewModel
            {
                Text = "Paste Category",
                IconKey = ContextMenuIconKeys.Paste,
                Action = () => _copyPasteLogic.OnPaste(CopyType.Category)
            });
        }

        if (_selectedState.SelectedStateSave != null)
        {
            bool isDefault = _selectedState.SelectedStateSave == _selectedState.SelectedElement?.DefaultState;

            if (!isDefault)
            {
                items.Add(new ContextMenuItemViewModel { IsSeparator = true });

                items.Add(new ContextMenuItemViewModel
                {
                    Text = "Rename [" + _selectedState.SelectedStateSave.Name + "]",
                    IconKey = ContextMenuIconKeys.Rename,
                    Action = RenameStateClick
                });
                items.Add(new ContextMenuItemViewModel
                {
                    Text = "Delete [" + _selectedState.SelectedStateSave.Name + "]",
                    IconKey = ContextMenuIconKeys.Delete,
                    Action = DeleteStateClick
                });
                items.Add(new ContextMenuItemViewModel
                {
                    Text = "Duplicate [" + _selectedState.SelectedStateSave.Name + "]",
                    IconKey = ContextMenuIconKeys.Duplicate,
                    Action = DuplicateStateClick
                });
                items.Add(new ContextMenuItemViewModel
                {
                    Text = "Set [" + _selectedState.SelectedStateSave.Name + "] variables to default",
                    IconKey = ContextMenuIconKeys.ResetToDefault,
                    Action = AssignToDefault
                });

                AddMoveToCategoryItems(items);

                items.Add(new ContextMenuItemViewModel { IsSeparator = true });

                if (GetMoveNeighbor(-1) != null)
                {
                    items.Add(new ContextMenuItemViewModel
                    {
                        Text = "^ Move Up",
                        IconKey = ContextMenuIconKeys.MoveUp,
                        Action = moveUpClick ?? MoveUpClick,
                        Shortcut = KeyCombination.Alt(GumKey.Up)
                    });
                }
                if (GetMoveNeighbor(1) != null)
                {
                    items.Add(new ContextMenuItemViewModel
                    {
                        Text = "v Move Down",
                        IconKey = ContextMenuIconKeys.MoveDown,
                        Action = moveDownClick ?? MoveDownClick,
                        Shortcut = KeyCombination.Alt(GumKey.Down)
                    });
                }
            }
        }
        // We used to show the category editing commands if a state was selected
        // (if a state is selected, a category is implicitly selected too). Now we
        // check if a category is highlighted (not state)
        if (_selectedState.SelectedStateCategorySave != null && _selectedState.SelectedStateSave == null)
        {
            items.Add(new ContextMenuItemViewModel { IsSeparator = true });

            items.Add(new ContextMenuItemViewModel
            {
                Text = "Rename Category",
                IconKey = ContextMenuIconKeys.Rename,
                Action = RenameCategoryClick
            });
            items.Add(CreateColorMenuItem(_selectedState.SelectedStateCategorySave));
            items.Add(new ContextMenuItemViewModel
            {
                Text = "Sort Alphabetically",
                IconKey = ContextMenuIconKeys.SortAlphabetically,
                Action = SortStatesAlphabeticallyClick
            });
            items.Add(new ContextMenuItemViewModel
            {
                Text = "Copy [" + _selectedState.SelectedStateCategorySave.Name + "]",
                IconKey = ContextMenuIconKeys.Copy,
                Action = () => _copyPasteLogic.OnCopy(CopyType.Category)
            });
            items.Add(new ContextMenuItemViewModel
            {
                Text = "Delete [" + _selectedState.SelectedStateCategorySave.Name + "]",
                IconKey = ContextMenuIconKeys.Delete,
                Action = DeleteCategoryClick
            });
        }

        return items;
    }

    /// <summary>
    /// The "Color" submenu of <paramref name="category"/>: one row per palette color with a check on the
    /// current one, a separator, and "None". A color this build does not know checks nothing and shows
    /// no dot; choosing a row replaces it.
    /// </summary>
    private ContextMenuItemViewModel CreateColorMenuItem(StateSaveCategory category)
    {
        string? current = CategoryColors.GetName(category);
        ContextMenuItemViewModel colorItem = new ContextMenuItemViewModel
        {
            Text = "Color",
            IconColorName = current,
            // A colored category shows its color dot instead.
            IconKey = current == null ? ContextMenuIconKeys.Color : null,
        };
        foreach (string name in CategoryColors.Names)
        {
            colorItem.Children.Add(new ContextMenuItemViewModel
            {
                Text = name,
                ColorName = name,
                IsChecked = name == current,
                Action = () => _editCommands.SetStateCategoryColor(category, name),
            });
        }
        colorItem.Children.Add(new ContextMenuItemViewModel { IsSeparator = true });
        colorItem.Children.Add(new ContextMenuItemViewModel
        {
            Text = "None",
            Action = () => _editCommands.SetStateCategoryColor(category, null),
        });
        return colorItem;
    }

    private void AddMoveToCategoryItems(List<ContextMenuItemViewModel> items)
    {
        var stateContainer = _selectedState.SelectedStateContainer;
        if (stateContainer == null)
        {
            return;
        }

        var categoryNames = stateContainer.Categories
            .Where(item => item != _selectedState.SelectedStateCategorySave)
            .Select(item => item.Name).ToList();

        // As of before 2024 we no longer allow uncategorized non-default states
        if (categoryNames.Count != 0)
        {
            items.Add(new ContextMenuItemViewModel { IsSeparator = true });

            var moveToCategory = new ContextMenuItemViewModel { Text = "Move to category", IconKey = ContextMenuIconKeys.MoveToGroup };
            items.Add(moveToCategory);

            foreach (var categoryName in categoryNames)
            {
                moveToCategory.Children.Add(new ContextMenuItemViewModel
                {
                    Text = categoryName,
                    IconKey = ContextMenuIconKeys.Category,
                Action = () => MoveToCategory(categoryName)
                });
            }
        }
    }

    private void MoveUpClick()
    {
        MoveStateInDirection(-1);
    }

    private void MoveDownClick()
    {
        MoveStateInDirection(1);
    }

    /// <summary>
    /// Whether <paramref name="state"/> can be moved next to <paramref name="target"/>: both are in the same
    /// category (or both uncategorized) of the selected element, and neither is its default state.
    /// </summary>
    public bool CanMoveState(StateSave state, StateSave target) => FindReorderList(state, target) != null;

    /// <summary>
    /// Moves <paramref name="state"/> before or after <paramref name="target"/> within their category, as one undo
    /// step, then refreshes the States tab and saves. Refused when <see cref="CanMoveState"/> is false.
    /// </summary>
    /// <returns>True if the order changed.</returns>
    public bool MoveState(StateSave state, StateSave target, ReorderPlacement placement)
    {
        if (FindReorderList(state, target) is not { } list)
        {
            return false;
        }
        StateSaveCategory? category = _selectedState.SelectedStateContainer!.Categories.FirstOrDefault(item => item.States == list);

        using var undoLock = _undoManager.RequestLock();
        int oldIndex = list.IndexOf(state);
        ListMover.Move(list, state, placement, target);
        if (list.IndexOf(state) == oldIndex)
        {
            return false;
        }

        _guiCommands.RefreshStateTreeView();
        _pluginManager.StatesReordered(category);
        _fileCommands.TryAutoSaveCurrentObject();
        return true;
    }

    private IList<StateSave>? FindReorderList(StateSave state, StateSave target)
    {
        if (state == target || _selectedState.SelectedStateContainer is not { } container)
        {
            return null;
        }

        StateSave? defaultState = (container as ElementSave)?.DefaultState;
        if (defaultState != null && (state == defaultState || target == defaultState))
        {
            return null;
        }

        return container.Categories.Select(category => (IList<StateSave>)category.States)
            .Prepend(container.UncategorizedStates)
            .FirstOrDefault(list => list.Contains(state) && list.Contains(target));
    }

    /// <summary>
    /// Moves the selected state up/down within its category (or uncategorized list).
    /// </summary>
    /// <param name="direction">-1 to move up, 1 to move down.</param>
    /// <returns>True if the state actually moved (and the tree/state were saved).</returns>
    public bool MoveStateInDirection(int direction) =>
        GetMoveNeighbor(direction) is { } neighbor &&
        MoveState(_selectedState.SelectedStateSave!, neighbor, direction < 0 ? ReorderPlacement.Before : ReorderPlacement.After);

    // The state the selected one would swap with when moved by direction, or null when it cannot move that way.
    private StateSave? GetMoveNeighbor(int direction)
    {
        // The reorder hotkey also reaches here from an empty States tab.
        if (_selectedState.SelectedStateSave is not { } state ||
            _selectedState.SelectedStateContainer is not { } stateContainer)
        {
            return null;
        }

        IList<StateSave> list = _selectedState.SelectedStateCategorySave?.States ?? stateContainer.UncategorizedStates;
        int index = list.IndexOf(state);
        int neighborIndex = index + direction;
        if (index < 0 || neighborIndex < 0 || neighborIndex >= list.Count)
        {
            return null;
        }

        StateSave neighbor = list[neighborIndex];
        return CanMoveState(state, neighbor) ? neighbor : null;
    }

    public void DeleteCategoryClick()
    {
        if (_selectedState.SelectedStateCategorySave is not { } category ||
            _selectedState.SelectedStateContainer is not { } stateContainer)
        {
            return;
        }
        _editCommands.AskToDeleteStateCategory(category, stateContainer);
    }

    public void DeleteStateClick()
    {
        if (_selectedState.SelectedStateSave is not { } state ||
            _selectedState.SelectedStateContainer is not { } stateContainer)
        {
            return;
        }
        _editCommands.AskToDeleteState(state, stateContainer);
    }

    private void DuplicateStateClick()
    {
        // Is there a "custom" current state save, like an interpolation or animation?
        if (_selectedState.CustomCurrentStateSave != null)
        {
            _dialogService.ShowMessage("Cannot duplicate state while a custom state is displaying. Are you creating or playing animations?");
            return;
        }
        if (_selectedState.SelectedStateCategorySave is not { } category)
        {
            _dialogService.ShowMessage("Cannot duplicate uncategorized states. Select a state in a category first.");
            return;
        }
        // The menu item only shows while a state, and so its container, is selected.
        if (_selectedState.SelectedStateSave is not { } selectedStateSave ||
            _selectedState.SelectedStateContainer is not { } stateContainer)
        {
            return;
        }
        ////////End Early Out///////////////

        using var undoLock = _undoManager.RequestLock();
        StateSave newState = selectedStateSave.Clone();

        // A behavior's states have no element, so their ParentContainer stays null.
        newState.ParentContainer = _selectedState.SelectedElement!;

        int index = category.States.IndexOf(selectedStateSave);

        while (stateContainer.AllStates.Any(item => item != newState && item.Name == newState.Name))
        {
            newState.Name = StringFunctions.IncrementNumberAtEnd(newState.Name);
        }

        _elementCommands.AddState(stateContainer, category, newState, index + 1);

        _guiCommands.RefreshStateTreeView();

        _selectedState.SelectedStateSave = newState;

        _fileCommands.TryAutoSaveCurrentElement();
    }

    public void RenameStateClick()
    {
        if (_selectedState.SelectedStateSave is not { } state ||
            _selectedState.SelectedStateContainer is not { } stateContainer)
        {
            return;
        }
        _editCommands.AskToRenameState(state, stateContainer);
    }

    public void RenameCategoryClick()
    {
        if (_selectedState.SelectedStateCategorySave is not { } category ||
            _selectedState.SelectedStateContainer is not { } stateContainer)
        {
            return;
        }
        _editCommands.AskToRenameStateCategory(category, stateContainer);
    }

    /// <summary>Sorts the selected category's states alphabetically by name.</summary>
    public void SortStatesAlphabeticallyClick()
    {
        var category = _selectedState.SelectedStateCategorySave;
        if (category == null)
        {
            return;
        }

        using var undoLock = _undoManager.RequestLock();
        category.States.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));

        _guiCommands.RefreshStateTreeView();
        _pluginManager.StatesReordered(category);
        _fileCommands.TryAutoSaveCurrentObject();
    }

    private void MoveToCategory(string categoryNameToMoveTo)
    {
        if (_selectedState.SelectedStateSave is not { } stateToMove ||
            _selectedState.SelectedStateContainer is not { } stateContainer)
        {
            return;
        }
        _editCommands.MoveToCategory(categoryNameToMoveTo, stateToMove, stateContainer);
    }

    private void AssignToDefault()
    {
        var selectedStateSave = _selectedState.SelectedStateSave;
        var selectedStateContainer = _selectedState.SelectedStateContainer;

        if (selectedStateSave == null || selectedStateContainer == null)
        {
            return;
        }

        _editCommands.SetSetValuesToDefault(selectedStateSave, selectedStateContainer);
    }
}
