using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.DataTypes.Behaviors;
using RenderingLibrary.Graphics;
using Gum.Responses;
using Gum.Wireframe;
using ToolsUtilities;
using Gum.ToolStates;
using RenderingLibrary;
using System.Numerics;
using Gum.Commands;
using Gum.Managers;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.SettingsWindow;
using Gum.Input;

namespace Gum.Plugins.BaseClasses;

public abstract class PluginBase : IPlugin
{
    // These shared services are supplied by MEF as property imports. They are bridged into
    // the plugin container in PluginManager.LoadPlugins (AddExportedValue). MEF sets them
    // after construction and before StartUp(), so reference them in StartUp()/handlers, not
    // in a plugin constructor (a plugin needing one at construction time should inject it via
    // its own [ImportingConstructor] instead).
    protected IGuiCommands _guiCommands = null!;
    protected IFileCommands _fileCommands = null!;
    protected ITabManager _tabManager = null!;
    protected IDialogService _dialogService = null!;

    [Import] public IGuiCommands GuiCommands { get => _guiCommands; set => _guiCommands = value; }
    [Import] public IFileCommands FileCommands { get => _fileCommands; set => _fileCommands = value; }
    private ITabManager _importedTabManager = null!;
    /// <summary>
    /// The head's tab manager as imported. <see cref="_tabManager"/> wraps it so the tabs a plugin
    /// adds are hidden while the plugin is off.
    /// </summary>
    [Import] public ITabManager TabManager
    {
        get => _importedTabManager;
        set
        {
            _importedTabManager = value;
            _tabManager = TrackTabsFrom(value);
        }
    }
    [Import] public IDialogService DialogService { get => _dialogService; set => _dialogService = value; }

    private Gum.Menus.MenuModel? _menu;
    /// <summary>The head's menu model. Optional so heads that still render menus themselves compose.</summary>
    [Import(AllowDefault = true)] public Gum.Menus.MenuModel? Menu { get => _menu; set => _menu = value; }

    private ISettingsPageRegistry? _settingsPageRegistry;
    /// <summary>The Settings window's page registry. Optional so a host without a Settings window still composes.</summary>
    [Import(AllowDefault = true)] public ISettingsPageRegistry? SettingsPageRegistry { get => _settingsPageRegistry; set => _settingsPageRegistry = value; }

    private ISettingsWindowService? _settingsWindowService;
    /// <summary>Opens the Settings window. Optional so a host without one still composes.</summary>
    [Import(AllowDefault = true)] public ISettingsWindowService? SettingsWindowService { get => _settingsWindowService; set => _settingsWindowService = value; }

    /// <summary>Adds a page to the Settings window. Call from <c>StartUp</c>.</summary>
    protected void AddSettingsPage(SettingsPage page) => _settingsPageRegistry?.Register(page);

    /// <summary>Opens the Settings window, on <paramref name="pageId"/> (see <see cref="SettingsPageIds"/>) when given.</summary>
    protected void ShowSettingsWindow(string? pageId = null) => _settingsWindowService?.Show(pageId);

    // Leaf items this plugin added, so turning the plugin off can disable them (a top-level menu
    // returned for a one-part path may be shared with other plugins, so it is not tracked).
    private readonly List<Gum.Menus.MenuItemModel> _addedMenuEntries = new();
    // Tabs added through a tab manager wrapped by TrackTabsFrom, and not removed since.
    private readonly List<IPluginTab> _addedTabs = new();
    // What the plugin itself had set when it was turned off; null while it is on.
    private Dictionary<Gum.Menus.MenuItemModel, bool>? _menuEntryStateWhileSuspended;
    private Dictionary<IPluginTab, bool>? _tabVisibilityWhileSuspended;

    /// <summary>
    /// Adds a menu item at the given path (top menu, submenus, item) and returns its model.
    /// <paramref name="iconKey"/> is the item's icon, a GumIcon key such as one in
    /// <see cref="Gum.ViewModels.ContextMenuIconKeys"/>; the returned model's <c>IconKey</c> can also be set later.
    /// </summary>
    public Gum.Menus.MenuItemModel AddMenuEntry(IEnumerable<string> menuAndSubmenus, Action? click = null, string? iconKey = null)
    {
        Gum.Menus.MenuModel menu = _menu ?? throw new InvalidOperationException("This head does not export a MenuModel for plugins.");
        List<string> path = menuAndSubmenus.ToList();
        Gum.Menus.MenuItemModel item = menu.AddMenuItem(path, click);
        if (iconKey != null)
        {
            item.IconKey = iconKey;
        }
        if (path.Count > 1)
        {
            DropMenuEntriesNoLongerInTheMenu();
            _addedMenuEntries.Add(item);
        }
        return item;
    }

    /// <summary>
    /// While the plugin is off, disables every menu entry it added and hides every tab it added;
    /// turning it back on restores each one's own enabled state and visibility. Called by
    /// <see cref="PluginContainer"/>.
    /// </summary>
    internal void SetAddedUiSuspended(bool isSuspended)
    {
        if (isSuspended && _menuEntryStateWhileSuspended == null)
        {
            DropMenuEntriesNoLongerInTheMenu();
            _menuEntryStateWhileSuspended = _addedMenuEntries.ToDictionary(item => item, item => item.IsEnabled);
            foreach (Gum.Menus.MenuItemModel item in _addedMenuEntries)
            {
                item.IsEnabled = false;
            }

            _tabVisibilityWhileSuspended = _addedTabs.ToDictionary(tab => tab, tab => tab.IsVisible);
            foreach (IPluginTab tab in _addedTabs)
            {
                tab.Hide();
            }
        }
        else if (!isSuspended && _menuEntryStateWhileSuspended != null)
        {
            foreach (KeyValuePair<Gum.Menus.MenuItemModel, bool> pair in _menuEntryStateWhileSuspended)
            {
                pair.Key.IsEnabled = pair.Value;
            }
            _menuEntryStateWhileSuspended = null;

            // A tab removed while the plugin was off (a failed plugin's ShutDown) stays removed.
            foreach (KeyValuePair<IPluginTab, bool> pair in _tabVisibilityWhileSuspended!)
            {
                if (pair.Value && _addedTabs.Contains(pair.Key))
                {
                    pair.Key.Show();
                }
            }
            _tabVisibilityWhileSuspended = null;
        }
    }

    // A plugin may take its item out of the menu and add a new one (the Forms plugin does on each
    // project load); the one it took out is no longer its to disable.
    private void DropMenuEntriesNoLongerInTheMenu()
    {
        if (_addedMenuEntries.Count == 0 || _menu == null)
        {
            return;
        }
        HashSet<Gum.Menus.MenuItemModel> inMenu = new();
        AddWithDescendants(_menu.TopLevelItems, inMenu);
        _addedMenuEntries.RemoveAll(item => !inMenu.Contains(item));
    }

    private static void AddWithDescendants(IEnumerable<Gum.Menus.MenuItemModel> items, HashSet<Gum.Menus.MenuItemModel> into)
    {
        foreach (Gum.Menus.MenuItemModel item in items)
        {
            into.Add(item);
            AddWithDescendants(item.Items, into);
        }
    }

    /// <summary>Adds a menu item at the given path and returns its model.</summary>
    public Gum.Menus.MenuItemModel AddMenuEntry(Action? click, params string[] menuAndSubmenus) => AddMenuEntry(menuAndSubmenus, click);

    #region Events

    public event Action<GumProjectSave>? ProjectLoad;
    public event Action<GumProjectSave>? AfterProjectSave;
    public event Action<GumProjectSave>? BeforeProjectSave;
    public event Action<FilePath>? ProjectLocationSet;
    public event Action<string>? ProjectPropertySet;

    public event Action<ElementSave>? BeforeElementSave;
    public event Action<ElementSave>? AfterElementSave;
    public event Action<ElementSave>? Export;

    public event Action<ElementSave>? ElementAdd;
    public event Action<ElementSave>? ElementDelete;
    /// <summary>
    /// Raised when an element (screen or component) is imported into the project.
    /// </summary>
    public event Action<ElementSave>? ElementImported;
    /// <summary>
    /// Raised when an element is duplicated, before the new element is added to the project, so a
    /// plugin can copy the element's sidecar files (animations, code settings) in time for
    /// <see cref="ElementAdd"/> handlers to see them. First argument is the old element, second is
    /// the new.
    /// </summary>
    public event Action<ElementSave, ElementSave>? ElementDuplicate;
    public event Action<ElementSave>? ElementReloaded;

    /// <summary>
    /// Event raised when the element is renamed.
    /// </summary>
    /// <remarks>
    /// [ElementSave] is the element that was renamed
    /// [string] is the old name
    /// </remarks>
    public event Action<ElementSave, string>? ElementRename;
    /// <summary>
    /// Action raised when a state is renamed. String parameter is the State's old name.
    /// </summary>
    public event Action<StateSave, string>? StateRename;
    public event Action<StateSave>? StateAdd;

    /// <summary>
    /// Event raised when a state is moved to a new category. First argument is the state, second is the new category, third is the old category.
    /// </summary>
    public event Action<StateSave, StateSaveCategory, StateSaveCategory>? StateMovedToCategory;
    /// <summary>
    /// Event raised after the states of a category were put in a new order (drag/drop, Move Up/Down, sort).
    /// The argument is the category, or null for the uncategorized states.
    /// </summary>
    public event Action<StateSaveCategory?>? StatesReordered;
    public event Action<StateSave>? StateDelete;
    public event Action<StateSave?>? ReactToStateSaveSelected;
    public event Action<StateSave?>? ReactToCustomStateSaveSelected;

    public event Action? RefreshStateTreeView;
    public event Action<IInstanceContainer?>? RefreshElementTreeView;

    public event Action? AfterUndo;

    public event Action<StateSaveCategory, string>? CategoryRename;
    public event Action<StateSaveCategory>? CategoryAdd;
    public event Action<StateSaveCategory>? CategoryDelete;
    /// <summary>Raised after a category's palette color was set or cleared.</summary>
    public event Action<StateSaveCategory>? CategoryColorChange;
    public event Action<string, StateSaveCategory>? VariableRemovedFromCategory;
    public event Action<StateSaveCategory?>? ReactToStateSaveCategorySelected;

    public event Action<VariableSave, List<Attribute>>? FillVariableAttributes;
    public event Action<string, StateSave>? AddAndRemoveVariablesForType;
    /// <summary>
    /// Returns whether the argument variable should be excluded from editing in the UI.
    /// This allows plugins to limit the variables which are displayed in certain contexts. 
    /// For example, Gum could be used to create UI for a UI system which doesn't support some
    /// of Gum's properties. These variables could be excluded by a plugin to make the editing experience
    /// more natural and less error prone.
    /// </summary>
    public event Func<VariableSave, RecursiveVariableFinder, bool>? VariableExcluded;

    /// <summary>
    /// Event raised after the wireframe has refreshed itself. This can be used to inspect
    /// values of GraphicalUiElements, such as their final positions or sizes.
    /// </summary>
    public event Action? WireframeRefreshed;
    public event Action<string>? WireframePropertyChanged;
    public event Func<bool>? GetIfShouldSuppressRemoveEditorHighlight;

    /// <summary>
    /// Event raised when an ElementSave's variable is set.
    /// [ElementSave] - current ElementSave (like the Screen) 
    /// [InstanceSave] - current InstanceSave (like a sprite in a Screen). This may be null 
    /// [string] - name of the variable set. If an InstanceSave exists, this is the variable name on the instance without the instance name (the stripped name)
    /// [object] - OLD value of the variable.  New value must be obtained through the InstanceSave
    /// [bool] - whether the value is committed, as opposed to an intermediate value produced while the
    /// user is still dragging. A handler that does expensive work (checking for errors, generating code,
    /// rebuilding a grid) should only do it for a committed value; one that keeps a live display in step
    /// with the drag (the wireframe, the texture coordinate selector) reacts to both.
    /// </summary>
    public event Action<ElementSave?, InstanceSave?, string, object?, bool>? VariableSet;

    /// <summary>
    /// Raised instead of <see cref="VariableSet"/> when a variable changed because a variable reference
    /// re-applied it, for plugins that subscribe to it. A commit raises one per reference line, often on
    /// an element other than the selected one. Plugins that don't subscribe get <see cref="VariableSet"/>.
    /// Same arguments as <see cref="VariableSet"/>.
    /// </summary>
    public event Action<ElementSave?, InstanceSave?, string, object?, bool>? VariableSetThroughReference;

    /// <summary>
    /// Event raised after a variable has been set - this can be used to perform action after most
    /// plugins have responded to VariableSet, such as refreshing views.
    /// [ElementSave] - current ElementSave (like the Screen)
    /// [InstanceSave] - current InstanceSave (like a sprite in a Screen). This may be null
    /// [string] - name of the variable set
    /// [object] - OLD value of the variable.  New value must be obtained through the InstanceSave
    /// [bool] - whether the value is committed, as described on <see cref="VariableSet"/>.
    /// </summary>
    public event Action<ElementSave?, InstanceSave?, string, object?, bool>? VariableSetLate;

    /// <summary>
    /// True while a batch of <see cref="VariableSet"/> calls is running (a multi-select edit). A plugin
    /// whose reaction covers the whole element can skip it then and do it once in
    /// <see cref="VariableSetBatchCompleted"/>.
    /// </summary>
    protected internal bool IsVariableSetBatchOpen { get; set; }

    /// <summary>
    /// Raised once per element when a batch of <see cref="VariableSet"/> calls ends.
    /// [ElementSave] - the element the batch changed. May be null.
    /// </summary>
    public event Action<ElementSave?>? VariableSetBatchCompleted;

    public void CallVariableSetBatchCompleted(ElementSave? element) =>
        VariableSetBatchCompleted?.Invoke(element);

    /// <summary>
    /// Raised once when a batch of <see cref="VariableSet"/> calls ends, after <see cref="VariableSetBatchCompleted"/>
    /// and also when no variable was set in it.
    /// </summary>
    public event Action? VariableSetBatchEnded;

    public void CallVariableSetBatchEnded() => VariableSetBatchEnded?.Invoke();

    public event Action<IStateContainer?, VariableSave?>? VariableSelected;

    /// <summary>
    /// Event raised when a new variable is added. At the time of this writing
    /// this will only occur when a new exposed variable is added.
    /// [ElementSave] - the element which contains the variable 
    /// [string] - the name of the variable added, which may be an exposed name
    /// </summary>
    /// <remarks>
    /// Technically this
    /// is not a new variable but rather a "public" alias of an existing variable. However,
    /// plugins may need to respond to this so it is treated as an event.
    /// </remarks>
    public event Action<ElementSave?, string>? VariableAdd;
    public event Action<ElementSave?, string>? VariableDelete;

    public event Action<ElementSave?>? ElementSelected;
    public event Action<ITreeNode?>? TreeNodeSelected;
    public event Func<ITreeNode?>? GetTreeNodeOver;
    public event Func<IEnumerable<ITreeNode>>? GetSelectedNodes;
    public event Action? FocusSearch;
    public event Action? FocusVariableFilter;
    public event Action? ShowHotkeys;

    public event Action<BehaviorSave?>? BehaviorSelected;
    public event Action<BehaviorSave>? BehaviorCreated;
    public event Action<BehaviorSave>? BehaviorDeleted;
    public event Action<VariableSave?>? BehaviorVariableSelected;


    public event Action<ElementBehaviorReference?, ElementSave?>? BehaviorReferenceSelected;
    public event Action<ElementSave>? BehaviorReferencesChanged;

    /// <summary>
    /// Raised after the user hides a variable of an element from its instances, or shows it again.
    /// </summary>
    public event Action<ElementSave>? VariablesHiddenFromInstancesChanged;

    public event Action<ElementSave?, InstanceSave?>? InstanceSelected;

    /// <summary>
    /// Event raised whenever a new instance is added. Note that this can be called after the parent is set on the new instance.
    /// </summary>
    public event Action<ElementSave, InstanceSave>? InstanceAdd;
    /// <summary>Raised when an instance is deleted. The element is null for a behavior's instance.</summary>
    public event Action<ElementSave?, InstanceSave>? InstanceDelete;
    public event Action<ElementSave, InstanceSave[]>? InstancesDelete;


    /// <summary>
    /// Event raised whenever an instance is renamed. Third parameter is the old name.
    /// </summary>
    public event Action<ElementSave?, InstanceSave, string>? InstanceRename;
    public event Action<InstanceSave>? InstanceReordered;

    /// <summary>
    /// Event raised whenever a new instance is added to a behavior's RequiredInstances list.
    /// </summary>
    public event Action<BehaviorSave, BehaviorInstanceSave>? BehaviorInstanceAdd;

    /// <summary>
    /// Event raised whenever an instance is removed from a behavior's RequiredInstances list.
    /// </summary>
    public event Action<BehaviorSave, BehaviorInstanceSave>? BehaviorInstanceDelete;

    /// <summary>
    /// Raised before the delete confirmation is shown, so the plugin can add check boxes or pick-one
    /// groups to it. Works under both heads; the WPF-only <c>DeleteOptionsWindowShow</c> on
    /// <c>WpfPluginBase</c> is kept for plugins that still add WPF controls.
    /// </summary>
    public event Action<DeleteOptionsDialogViewModel, Array>? DeleteOptionsShow;

    /// <summary>
    /// Raised when the user confirms a delete, with the options as the user left them. Pairs with
    /// <see cref="DeleteOptionsShow"/>.
    /// </summary>
    public event Action<DeleteOptionsDialogViewModel, Array>? DeleteOptionsConfirmed;

    /// <summary>
    /// Event raised whenever an instance in a behavior's RequiredInstances list is renamed.
    /// </summary>
    public event Action<BehaviorSave, BehaviorInstanceSave>? BehaviorInstanceRename;

    public event Action? RefreshBehaviorView;
    public event Action<bool>? RefreshVariableView;

    /// <summary>
    /// Method which allows a plugin to provide a default StateSave for a given type. This can be used
    /// to return a set of variables and their defaults for a completely custom StandardElementSave instead
    /// of relying on StandardElementsManager
    /// </summary>
    public event Func<string, StateSave?>? GetDefaultStateForType;


    public event Func<string, IRenderableIpso?>? CreateRenderableForType;

    /// <summary>
    /// Query event: a plugin that knows the named regions of a Source File (a sprite sheet, a PSD) returns
    /// them, in texture pixels, and the Texture Coordinates tab outlines them and applies one on
    /// double-click. The argument is the Source File as the project stores it; return null or empty when
    /// the file is not one the plugin knows. Called when the selection or its Source File changes, and
    /// the result is cached per file, so it should be cheap. Results from every plugin are concatenated.
    /// </summary>
    public event Func<FilePath, IReadOnlyList<TextureRegion>?>? GetTextureRegionsForFile;

    /// <summary>
    /// Raised once after the user clicks a region in the Texture Coordinates tab and the region has been
    /// applied to the selected object's texture variables. Carries the Source File and the region, so a
    /// plugin can tell which one (by Key) was chosen. Not raised for drags, hovers, or clicks outside every region.
    /// </summary>
    public event Action<FilePath, TextureRegion>? TextureRegionChosen;

    // Vic says - why did we make these events? It adds lots of overhead, and I dont' think it helps in any way
    // Oct 6, 2021 - If we have an event, we can have the null check inside the plugin base, which makes
    // the plugin manager simpler. If we don't have an event with a null check in the plugin, then the check
    // has to be made in the PluginManager. Glue uses this approach.
    // Which is better? I don't know yet, so I'm going to keep Gum using the event approach and Glue using the non-event
    // approach to see if a preference emerges.
    public Func<StateSave, IStateContainer, DeleteResponse>? GetDeleteStateResponse;
    public Func<StateSaveCategory, IStateContainer, DeleteResponse>? GetDeleteStateCategoryResponse;

    public event Action? CameraChanged;
    public event Action? XnaInitialized;
    public event Action? WireframeResized;

    public event Action? BeforeRender;
    public event Action? AfterRender;

    public event Action<FilePath>? ReactToFileChanged;

    // Parameters are: extension, parentElement, instance, changedMember
    public event Func<string, ElementSave, InstanceSave?, string, bool>? IsExtensionValid;

    public event Action<GraphicalUiElement?>? SetHighlightedIpso;
    public event Action<IPositionedSizedObject?>? HighlightTreeNode;
    public event Action<IPositionedSizedObject?>? IpsoSelected;
    public event Func<IEnumerable<IPositionedSizedObject>?>? GetSelectedIpsos;

    public event Func<ElementSave, GraphicalUiElement?>? CreateGraphicalUiElement;

    public event Func<bool>? TryHandleDelete;

    public event Func<IGumCursorState, Vector2?>? GetWorldCursorPosition;

    public event Func<IEnumerable<ErrorViewModel>>? GetAllErrors;

    #endregion

    // Assigned by PluginManager.StartupPlugin before StartUp runs.
    public string UniqueId
    {
        get;
        set;
    } = null!;

    public abstract string FriendlyName { get; }

    public virtual Version Version => new Version(1, 0);

    public virtual void FillTopLevelNames(ElementSave element, List<TopLevelName> names) { }

    public abstract void StartUp();
    public abstract bool ShutDown(PluginShutDownReason shutDownReason);

    /// <summary>
    /// Whether the user can turn this plugin off in Manage Plugins. A plugin the tool needs to run
    /// (its <see cref="ShutDown"/> refuses a user shutdown) returns false: its checkbox is not
    /// offered, and a disabled entry left for it in the plugin settings is ignored at load.
    /// </summary>
    public virtual bool CanUserDisable => true;

    #region Plugin Tabs

    public IPluginTab CreateTab(object control, string tabName, TabLocation defaultLocation = TabLocation.RightBottom)
    {
        IPluginTab newTab = _tabManager.AddControl(control, tabName, defaultLocation);
        newTab.Location = defaultLocation;
        newTab.Hide();
        return newTab;
    }

    public IPluginTab AddControl(object control, string tabName, TabLocation tabLocation)
    {
        return _tabManager.AddControl(control, tabName, tabLocation);
    }

    public void RemoveTab(IPluginTab tab)
    {
        _tabManager.RemoveTab(tab);
    }

    /// <summary>
    /// Wraps <paramref name="tabManager"/> so the tabs added through it belong to this plugin and are
    /// hidden while it is off. <see cref="_tabManager"/> is already wrapped; a plugin that receives
    /// its tab manager through its constructor passes it through this before using it.
    /// </summary>
    protected ITabManager TrackTabsFrom(ITabManager tabManager) => new TabOwnershipTracker(tabManager, this);

    /// <summary>Records each tab added through the wrapped manager as <see cref="_owner"/>'s.</summary>
    private sealed class TabOwnershipTracker : ITabManager
    {
        private readonly ITabManager _inner;
        private readonly PluginBase _owner;

        public TabOwnershipTracker(ITabManager inner, PluginBase owner)
        {
            _inner = inner;
            _owner = owner;
        }

        public IPluginTab AddControl(object element, string tabTitle, TabLocation tabLocation = TabLocation.CenterBottom)
        {
            IPluginTab tab = _inner.AddControl(element, tabTitle, tabLocation);
            _owner._addedTabs.Add(tab);
            return tab;
        }

        public void RemoveTab(IPluginTab plugin)
        {
            _owner._addedTabs.Remove(plugin);
            _inner.RemoveTab(plugin);
        }
    }

    #endregion

    #region Event calling

    public void CallDeleteOptionsShow(DeleteOptionsDialogViewModel dialog, Array objectsToDelete) =>
        DeleteOptionsShow?.Invoke(dialog, objectsToDelete);

    public void CallDeleteOptionsConfirmed(DeleteOptionsDialogViewModel dialog, Array deletedObjects) =>
        DeleteOptionsConfirmed?.Invoke(dialog, deletedObjects);

    public void CallProjectLoad(GumProjectSave newlyLoadedProject) =>
        ProjectLoad?.Invoke(newlyLoadedProject);
    public void CallProjectSave(GumProjectSave savedProject) =>
        AfterProjectSave?.Invoke(savedProject);
    public void CallProjectLocationSet(FilePath filePath) =>
        ProjectLocationSet?.Invoke(filePath);

    public void CallProjectPropertySet(string propertyName) =>
        ProjectPropertySet?.Invoke(propertyName);

    public void CallExport(ElementSave elementSave) =>
        Export?.Invoke(elementSave);

    public bool CallTryHandleDelete()
    {
        if (TryHandleDelete != null)
        {
            return TryHandleDelete();
        }
        return false;
    }

    public void CallElementAdd(ElementSave element) =>
        ElementAdd?.Invoke(element);
    public void CallElementDelete(ElementSave element) =>
        ElementDelete?.Invoke(element);
    public void CallElementImported(ElementSave element) =>
        ElementImported?.Invoke(element);
    public void CallElementDuplicate(ElementSave oldElement, ElementSave newElement) =>
        ElementDuplicate?.Invoke(oldElement, newElement);
    public void CallElementRename(ElementSave elementSave, string oldName) =>
        ElementRename?.Invoke(elementSave, oldName);

    public void CallElementReloaded(ElementSave elementSave) =>
        ElementReloaded?.Invoke(elementSave);
    public void CallStateRename(StateSave stateSave, string oldName) => 
        StateRename?.Invoke(stateSave, oldName);
    public void CallStateAdd(StateSave stateSave) => StateAdd?.Invoke(stateSave);
    public void CallStateMovedToCategory(StateSave stateSave, StateSaveCategory newCategory, StateSaveCategory oldCategory) =>
        StateMovedToCategory?.Invoke(stateSave, newCategory, oldCategory);
    public void CallStatesReordered(StateSaveCategory? category) => StatesReordered?.Invoke(category);
    public void CallStateDelete(StateSave stateSave) => StateDelete?.Invoke(stateSave);

    public void CallRefreshStateTreeView() => RefreshStateTreeView?.Invoke();
    public void CallRefreshElementTreeView(IInstanceContainer? instanceContanier) => RefreshElementTreeView?.Invoke(instanceContanier);
    public void CallAfterUndo() => AfterUndo?.Invoke();


    public void CallReactToStateSaveSelected(StateSave? stateSave) => ReactToStateSaveSelected?.Invoke(stateSave);
    public void CallReactToCustomStateSaveSelected(StateSave? stateSave) => ReactToCustomStateSaveSelected?.Invoke(stateSave);
    public void CallReactToStateSaveCategorySelected(StateSaveCategory? category) => ReactToStateSaveCategorySelected?.Invoke(category);
    public void CallStateCategoryRename(StateSaveCategory category, string oldName) => CategoryRename?.Invoke(category, oldName);

    public void CallStateCategoryAdd(StateSaveCategory category) => CategoryAdd?.Invoke(category);

    public void CallStateCategoryDelete(StateSaveCategory category) => CategoryDelete?.Invoke(category);

    public void CallStateCategoryColorChange(StateSaveCategory category) => CategoryColorChange?.Invoke(category);

    public void CallVariableRemovedFromCategory(string variableName, StateSaveCategory category) => VariableRemovedFromCategory?.Invoke(variableName, category);

    public void CallInstanceRename(ElementSave? parentElement, InstanceSave instanceSave, string oldName) => 
        InstanceRename?.Invoke(parentElement, instanceSave, oldName);

    public void CallFillVariableAttributes(VariableSave variableSave, List<Attribute> listToFill) =>
        FillVariableAttributes?.Invoke(variableSave, listToFill);

    public void CallVariableAdd(ElementSave? elementSave, string variableName) =>
        VariableAdd?.Invoke(elementSave, variableName);

    public void CallVariableDelete(ElementSave? elementSave, string variableName) =>
        VariableDelete?.Invoke(elementSave, variableName);

    public void CallVariableSet(ElementSave? parentElement, InstanceSave? instance, string changedMember, object? oldValue,
        bool isFullCommit = true) =>
        VariableSet?.Invoke(parentElement, instance, changedMember, oldValue, isFullCommit);

    /// <summary>
    /// Raises <see cref="VariableSetThroughReference"/> if the plugin subscribed to it, otherwise
    /// <see cref="VariableSet"/>. Called by <see cref="PluginManager.VariableSetThroughReference"/>.
    /// </summary>
    public void CallVariableSetThroughReference(ElementSave? parentElement, InstanceSave? instance, string changedMember,
        object? oldValue, bool isFullCommit = true)
    {
        if (VariableSetThroughReference != null)
        {
            VariableSetThroughReference.Invoke(parentElement, instance, changedMember, oldValue, isFullCommit);
        }
        else
        {
            VariableSet?.Invoke(parentElement, instance, changedMember, oldValue, isFullCommit);
        }
    }

    public void CallVariableSetLate(ElementSave? parentElement, InstanceSave? instance, string changedMember, object? oldValue,
        bool isFullCommit = true) =>
        VariableSetLate?.Invoke(parentElement, instance, changedMember, oldValue, isFullCommit);

    public void CallVariableSelected(IStateContainer? container, VariableSave? variable) =>
        VariableSelected?.Invoke(container, variable);

    public void CallAddAndRemoveVariablesForType(string type, StateSave standardDefaultStateSave) =>
        AddAndRemoveVariablesForType?.Invoke(type, standardDefaultStateSave);

    public void CallElementSelected(ElementSave? element) => ElementSelected?.Invoke(element);

    public void CallTreeNodeSelected(ITreeNode? treeNode) => TreeNodeSelected?.Invoke(treeNode);

    public void CallBehaviorSelected(BehaviorSave? behavior) => BehaviorSelected?.Invoke(behavior);

    public void CallBehaviorCreated(BehaviorSave behavior) => BehaviorCreated?.Invoke(behavior);

    public void CallBehaviorDeleted(BehaviorSave behavior) => BehaviorDeleted?.Invoke(behavior);
    public void CallBehaviorVariableSelected(VariableSave? behaviorVariable) => BehaviorVariableSelected?.Invoke(behaviorVariable);

    public void CallInstanceSelected(ElementSave? elementSave, InstanceSave? instance) => InstanceSelected?.Invoke(elementSave, instance);

    public void CallInstanceAdd(ElementSave elementSave, InstanceSave instance) => InstanceAdd?.Invoke(elementSave, instance);

    public void CallBehaviorInstanceAdd(BehaviorSave behavior, BehaviorInstanceSave instance) => BehaviorInstanceAdd?.Invoke(behavior, instance);
    public void CallBehaviorInstanceDelete(BehaviorSave behavior, BehaviorInstanceSave instance) => BehaviorInstanceDelete?.Invoke(behavior, instance);
    public void CallBehaviorInstanceRename(BehaviorSave behavior, BehaviorInstanceSave instance) => BehaviorInstanceRename?.Invoke(behavior, instance);

    public void CallBehaviorReferencesChanged(ElementSave element) => BehaviorReferencesChanged?.Invoke(element);

    /// <summary>Raises <see cref="VariablesHiddenFromInstancesChanged"/>. Called by the plugin manager.</summary>
    public void CallVariablesHiddenFromInstancesChanged(ElementSave element) => VariablesHiddenFromInstancesChanged?.Invoke(element);

    public void CallBehaviorReferenceSelected(ElementBehaviorReference? behaviorReference, ElementSave? element) => BehaviorReferenceSelected?.Invoke(behaviorReference, element);

    public void CallRefreshBehaviorUi() => RefreshBehaviorView?.Invoke();

    public void CallRefreshVariableView(bool force) => RefreshVariableView?.Invoke(force);

    public void CallInstanceDelete(ElementSave? elementSave, InstanceSave instance) => InstanceDelete?.Invoke(elementSave, instance);

    public void CallInstancesDelete(ElementSave elementSave, InstanceSave[] instances)
    {
        if(InstancesDelete != null)
        {
            InstancesDelete(elementSave, instances);
        }
        else if(InstanceDelete != null)
        {
            foreach(var instance in instances)
            {
                InstanceDelete(elementSave, instance);
            }
        }
    }

    public void CallInstanceReordered(InstanceSave instance) => InstanceReordered?.Invoke(instance);

    public void CallBeforeElementSave(ElementSave elementSave) => BeforeElementSave?.Invoke(elementSave);

    public void CallAfterElementSave(ElementSave elementSave) => AfterElementSave?.Invoke(elementSave);

    public void CallBeforeProjectSave(GumProjectSave savedProject) => BeforeProjectSave?.Invoke(savedProject);

    public void CallWireframeRefreshed() => WireframeRefreshed?.Invoke();

    public void CallWireframePropertyChanged(string propertyName) =>
        WireframePropertyChanged?.Invoke(propertyName);

    public StateSave? CallGetDefaultStateFor(string type) => GetDefaultStateForType?.Invoke(type);

    public IRenderableIpso? CallCreateRenderableForType(string type) => CreateRenderableForType?.Invoke(type);

    public IReadOnlyList<TextureRegion>? CallGetTextureRegionsForFile(FilePath file) => GetTextureRegionsForFile?.Invoke(file);

    public void CallTextureRegionChosen(FilePath file, TextureRegion region) => TextureRegionChosen?.Invoke(file, region);

    // Was internal - bumped to public because PluginBase moved to Gum.Presentation while its only
    // caller (PluginManager) stays in Gum.csproj; the two no longer share an assembly (issue #3950).
    public bool GetIfVariableIsExcluded(VariableSave defaultVariable, RecursiveVariableFinder rvf) =>
        VariableExcluded?.Invoke(defaultVariable, rvf) ?? false;

    public void CallCameraChanged() => CameraChanged?.Invoke();
    public void CallXnaInitialized() => XnaInitialized?.Invoke();
    public void CallWireframeResized() => WireframeResized?.Invoke();

    public void CallBeforeRender() => BeforeRender?.Invoke();
    public void CallAfterRender() => AfterRender?.Invoke();

    public void CallReactToFileChanged(FilePath filePath) => ReactToFileChanged?.Invoke(filePath);

    public bool CallIsExtensionValid(string extension, ElementSave parentElement, InstanceSave? instance, string changedMember) =>
        IsExtensionValid?.Invoke(extension, parentElement, instance, changedMember) ?? false;

    public void CallSetHighlightedIpso(GraphicalUiElement? element) =>
        SetHighlightedIpso?.Invoke(element);

    public void CallHighlightTreeNode(IPositionedSizedObject? ipso) =>
        HighlightTreeNode?.Invoke(ipso);

    public void CallIpsoSelected(IPositionedSizedObject? ipso) =>
        IpsoSelected?.Invoke(ipso);

    public GraphicalUiElement? CallCreateGraphicalUiElement(ElementSave elementSave) =>
        CreateGraphicalUiElement?.Invoke(elementSave);

    public Vector2? CallGetWorldCursorPosition(IGumCursorState cursor) =>
        GetWorldCursorPosition?.Invoke(cursor);

    public IEnumerable<ErrorViewModel>? CallGetAllErrors() =>
        GetAllErrors?.Invoke();
    public IEnumerable<IPositionedSizedObject>? CallGetSelectedIpsos() =>
        GetSelectedIpsos?.Invoke();

    public bool CallGetIfShouldSuppressRemoveEditorHighlight()
    {
        if (GetIfShouldSuppressRemoveEditorHighlight != null)
        {
            return GetIfShouldSuppressRemoveEditorHighlight();
        }
        return false;
    }

    public void CallFocusSearch() => FocusSearch?.Invoke();

    public void CallFocusVariableFilter() => FocusVariableFilter?.Invoke();

    public void CallShowHotkeys() => ShowHotkeys?.Invoke();

    public ITreeNode? CallGetTreeNodeOver() => GetTreeNodeOver?.Invoke();

    public IEnumerable<ITreeNode>? CallGetSelectedNodes()
    {
        return GetSelectedNodes?.Invoke();
    }

    #endregion
}
