using Gum.DataTypes;
using Gum.ViewModels;
using Gum.Dialogs;
using Gum.Logic;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.PropertyGridHelpers;
using Gum.Services;
using Gum.ToolCommands;
using Gum.ToolStates;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ViewModels;

public class RightClickViewModel
{
    private readonly ISelectedState _selectedState;
    private readonly IReorderLogic _reorderLogic;
    private readonly ObjectFinder _objectFinder;
    private readonly IAddInstanceLogic _addInstanceLogic;
    private readonly ISetVariableLogic _setVariableLogic;
    private readonly ICircularReferenceManager _circularReferenceManager;
    private readonly IFavoriteComponentManager _favoriteComponentManager;
    private readonly IHotkeyManager _hotkeyManager;
    private readonly IProjectRestrictions _projectRestrictions;

    public RightClickViewModel(
        ISelectedState selectedState,
        IReorderLogic reorderLogic,
        ObjectFinder objectFinder,
        IAddInstanceLogic addInstanceLogic,
        ISetVariableLogic setVariableLogic,
        ICircularReferenceManager circularReferenceManager,
        IFavoriteComponentManager favoriteComponentManager,
        IHotkeyManager hotkeyManager,
        IProjectRestrictions projectRestrictions)
    {
        _projectRestrictions = projectRestrictions;
        _selectedState = selectedState;
        _reorderLogic = reorderLogic;
        _objectFinder = objectFinder;
        _addInstanceLogic = addInstanceLogic;
        _setVariableLogic = setVariableLogic;
        _circularReferenceManager = circularReferenceManager;
        _favoriteComponentManager = favoriteComponentManager;
        _hotkeyManager = hotkeyManager;
    }

    public List<ContextMenuItemViewModel> GetMenuItems()
    {
        var items = new List<ContextMenuItemViewModel>();

        if (_selectedState.SelectedInstance == null)
        {
            return items;
        }

        items.Add(new ContextMenuItemViewModel
        {
            Text = "Bring to Front",
            IconKey = ContextMenuIconKeys.BringToFront,
            Action = () => _reorderLogic.MoveSelectedInstanceToFront()
        });

        items.Add(new ContextMenuItemViewModel
        {
            Text = "Move Forward",
            IconKey = ContextMenuIconKeys.MoveUp,
            Action = () => _reorderLogic.MoveSelectedInstanceForward(),
            Shortcut = _hotkeyManager.ReorderDown
        });

        var moveInFrontOf = new ContextMenuItemViewModel { Text = "Move In Front Of", IconKey = ContextMenuIconKeys.MoveInFrontOf };
        PopulateMoveInFrontOfChildren(moveInFrontOf);
        items.Add(moveInFrontOf);

        items.Add(new ContextMenuItemViewModel
        {
            Text = "Move Backward",
            IconKey = ContextMenuIconKeys.MoveDown,
            Action = () => _reorderLogic.MoveSelectedInstanceBackward(),
            Shortcut = _hotkeyManager.ReorderUp
        });

        items.Add(new ContextMenuItemViewModel
        {
            Text = "Send to Back",
            IconKey = ContextMenuIconKeys.SendToBack,
            Action = () => _reorderLogic.MoveSelectedInstanceToBack()
        });


        items.Add(new ContextMenuItemViewModel
        {
            IsSeparator = true
        });


        ContextMenuItemViewModel addChildItem = AddCreateInstanceMenuItems($"Add child object to \"{_selectedState.SelectedInstance.Name}\"");
        if (addChildItem.Children.Count > 0)
        {
            items.Add(addChildItem);
            items.Add(new ContextMenuItemViewModel { IsSeparator = true });
        }

        var instance = _selectedState.SelectedInstance;
        items.Add(new ContextMenuItemViewModel
        {
            Text = instance.Locked ? $"Unlock \"{instance.Name}\"" : $"Lock \"{instance.Name}\"",
            IconKey = instance.Locked ? ContextMenuIconKeys.Unlock : ContextMenuIconKeys.Lock,
            Action = () =>
            {
                var element = _selectedState.SelectedElement;
                if (element == null) return;

                var oldValue = instance.Locked;
                instance.Locked = !oldValue;
                _setVariableLogic.PropertyValueChanged("Locked", oldValue, instance, element.DefaultState);
            }
        });

        return items;
    }

    private ContextMenuItemViewModel AddCreateInstanceMenuItems(string itemText)
    {
        var parentMenuItem = new ContextMenuItemViewModel();
        parentMenuItem.Text = itemText;
        parentMenuItem.IconKey = ContextMenuIconKeys.Add;

        // Add favorited components submenu. A behavior's instance has no owning element to filter
        // circular references against, so it gets no favorites.
        List<ComponentSave> favoritedComponents = _selectedState.SelectedElement is { } selectedElement
            ? _favoriteComponentManager.GetFilteredFavoritedComponentsFor(selectedElement, _circularReferenceManager)
            : new List<ComponentSave>();
        favoritedComponents.RemoveAll(_projectRestrictions.IsInstanceTypeBlocked);
        if (favoritedComponents.Count > 0)
        {
            var favoritesParent = new ContextMenuItemViewModel();
            favoritesParent.Text = "Favorited Components";
            favoritesParent.IconKey = ContextMenuIconKeys.Favorite;
            parentMenuItem.Children.Add(favoritesParent);

            foreach (var component in favoritedComponents)
            {
                var menuItem = new ContextMenuItemViewModel();
                menuItem.Text = component.Name;
                menuItem.IconKey = ContextMenuIconKeys.Component;
                favoritesParent.Children.Add(menuItem);

                menuItem.Action = () => _addInstanceLogic.AddInstanceAtDestination(component);
            }

            // Add separator between favorites and standard elements
            var separator = new ContextMenuItemViewModel();
            separator.IsSeparator = true;
            parentMenuItem.Children.Add(separator);
        }

        // Add child menu items for each type
        var types = new[] {
            "Circle",
            "ColoredRectangle",
            "Container",
            "NineSlice",
            "Polygon",
            "Rectangle",
            "Sprite", 
            "Text"
             };

        foreach (var type in types)
        {
            // The menu always creates a child, so hierarchy rules apply too.
            if (_objectFinder.GetElementSave(type) is { } typeElement &&
                (_projectRestrictions.IsInstanceTypeBlocked(typeElement) ||
                _projectRestrictions.IsHierarchyBlockedFor(typeElement)))
            {
                continue;
            }

            var menuItem = new ContextMenuItemViewModel();
            menuItem.Text = type;
            // The element tree's icon for the type, as in its own add menu.
            menuItem.IconKey = $"{type}_Instance.png";
            parentMenuItem.Children.Add(menuItem);

            menuItem.Action = () =>
            {
                if (_objectFinder.GetElementSave(type) is { } standardElement)
                {
                    _addInstanceLogic.AddInstanceAtDestination(standardElement);
                }
            };
        }

        return parentMenuItem;
    }

    private void PopulateMoveInFrontOfChildren(ContextMenuItemViewModel moveInFrontOf)
    {
        var selectedInstance = _selectedState.SelectedInstance;
        var selectedElement = _selectedState.SelectedElement;

        if (selectedInstance == null || selectedElement == null)
        {
            return;
        }

        var selectedParent = GetEffectiveParentNameFor(selectedInstance, selectedElement);

        foreach (var instance in selectedElement.Instances)
        {
            if (instance != selectedInstance)
            {
                var instanceParent = GetEffectiveParentNameFor(instance, selectedElement);
                var hasSameParent = instanceParent == selectedParent;

                if (hasSameParent)
                {
                    var capturedInstance = instance;
                    moveInFrontOf.Children.Add(new ContextMenuItemViewModel
                    {
                        Text = instance.Name,
                        Action = () => _reorderLogic.MoveSelectedInstanceInFrontOf(capturedInstance)
                    });
                }
            }
        }
    }

    public static string? GetEffectiveParentNameFor(InstanceSave instance, ElementSave owner)
    {
        var variableName = instance.Name + ".Parent";

        var parentVariableValue = owner.DefaultState?.Variables.Find(item => item.Name == variableName)?.Value;

        var parentName = (string?)parentVariableValue;

        // even though an instance may have a parent variable, we don't consider
        // it an actual parent if there is no instance with that name (it could be
        // a left-over variable).
        if (!string.IsNullOrEmpty(parentName))
        {
            var matchingInstance = owner.GetInstance(parentName);
            if (matchingInstance == null)
            {
                parentName = null;
            }
        }

        return parentName;
    }

}
