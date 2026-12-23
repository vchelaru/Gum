using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.Input;
using Gum.Controls;
using Gum.DataTypes;
using Gum.Diagnostics;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Mvvm;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.TreeView;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.Plugins.InternalPlugins.TreeView.ViewModels;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.PropertyGridHelpers;
using Gum.SelectionHistory;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using static Gum.Managers.TreeNodeImageIndices;
using Gum.ViewModels;
using RenderingLibrary;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ToolsUtilities;

namespace Gum.Managers;

// Nodes implement ITreeNode directly now, so no per-access wrapper type is needed.

public partial class ElementTreeViewManager : IRecipient<ThemeChangedMessage>, IRecipient<ApplicationStartupMessage>, IElementTreeRoots
{
    #region Fields

    private readonly ISelectedState _selectedState;
    private readonly IEditCommands _editCommands;
    private readonly IGuiCommands _guiCommands;
    private readonly IDialogService _dialogService;
    private readonly IFileCommands _fileCommands;
    private readonly IHotkeyManager _hotkeyManager;
    private readonly ITabManager _tabManager;
    private readonly ICircularReferenceManager _circularReferenceManager;
    private readonly IFavoriteComponentManager _favoriteComponentManager;
    private readonly ISelectionHistory _selectionHistory;
    private readonly IElementTreeViewFactory _viewFactory;
    private readonly IClipboardService _clipboardService;
    private IElementTreeView? _view;

    // The *ImageIndex constants and the node icon-decision logic live on
    // TreeNodeImageIndices/TreeNodeImageLogic (Gum.Presentation, accessed via _treeNodeImageLogic
    // and the using static below) so they can be unit-tested without a tree and referenced from
    // headless code.

    // The head's Project panel, created in Initialize. Internal so end-to-end tests can drive it.
    internal IElementTreeView View => _view
        ?? throw new InvalidOperationException($"{nameof(Initialize)} must run before the tree view is used.");

    private TreeSelectionModel Selection => View.Selection;

    internal void UpdateCollapseButtonSizes(double baseFontSize) => _view?.UpdateCollapseButtonSizes(baseFontSize);

    /// <summary>
    /// The tree's top-level nodes. This is the tree's real root collection rather than the four
    /// m*GumTreeNode fields, because Standard Elements is conditionally absent from the tree while its
    /// field stays populated.
    /// </summary>
    internal IReadOnlyList<ITreeNode> RootTreeNodes => View.Nodes.ToList<ITreeNode>();

    // Created by CreateRootTreeNodesIfNecessary on the first RefreshUi (Initialize).
    ITreeNodeMutable? mScreensTreeNode;
    ITreeNodeMutable? mComponentsTreeNode;
    ITreeNodeMutable? mStandardElementsTreeNode;
    ITreeNodeMutable? mBehaviorsTreeNode;
    GumTreeNode? mLastHoveredNode;
    private DateTime? hoverStartTime;



    /// <summary>
    /// Used to store off what was previously selected
    /// when the tree view refreshes itself - so the user
    /// doesn't lose the old selection.
    /// </summary>
    object? mRecordedSelectedObject;

    /// <summary>
    /// When the recorded selection is an instance, this stores the behavior or element
    /// that owned it at record time. Used as a fallback container for name-based node
    /// lookup after undo/redo replaces instance objects with deep-cloned snapshots,
    /// making reference-based searches fail.
    /// </summary>
    object? mRecordedSelectedContainer;

    /// <summary>
    /// Where the selected node sat (its parent and its index among its siblings) when the selection
    /// was recorded. A refresh can move the selected node itself (a Parent change reparents it, a
    /// reorder moves it among its siblings), which is no selection change, so this is how the
    /// restore knows to scroll it back into view.
    /// </summary>
    GumTreeNode? _recordedSelectedNodeParent;
    int _recordedSelectedNodeIndex = -1;

    /// <summary>
    /// The full set of selected instances captured at record time when more than one
    /// instance is selected. Used to restore a multi-selection after a tree refresh so
    /// it does not collapse to the single primary instance.
    /// </summary>
    List<InstanceSave> _recordedSelectedInstances;
    #endregion

    #region Properties

    public ITreeNode? SelectedNode
    {
        // This could be called before the tree is created.
        get => _view?.Selection.SelectedNode;
        set => Selection.SelectedNode = value as GumTreeNode;
    }

    public List<ITreeNode> SelectedNodes => Selection.SelectedNodes.ToList<ITreeNode>();

    string filterText = string.Empty;
    public string FilterText
    {
        get => filterText;
        set 
        {
            if(value != filterText)
            {
                filterText = value;
                ReactToFilterTextChanged();

            }
        }
    }


    private void SelectFirstElement()
    {
        GumTreeNode? treeNode = View.Nodes.FirstOrDefault();

        while(treeNode != null)
        {
            if (treeNode.Tag != null)
            {
                Select(treeNode);
                break;
            }
            else
            {
                treeNode = treeNode.NextVisibleNode;
            }
        }
    }

    public ITreeNodeMutable RootScreensTreeNode => mScreensTreeNode ?? throw RootsNotCreated();

    public ITreeNodeMutable RootComponentsTreeNode => mComponentsTreeNode ?? throw RootsNotCreated();

    public ITreeNodeMutable RootStandardElementsTreeNode => mStandardElementsTreeNode ?? throw RootsNotCreated();

    public ITreeNodeMutable RootBehaviorsTreeNode => mBehaviorsTreeNode ?? throw RootsNotCreated();

    private static InvalidOperationException RootsNotCreated() =>
        new InvalidOperationException($"{nameof(Initialize)} must run before the tree's root nodes are used.");

    // The four root fields are ITreeNodeMutable, which extends ITreeNode, so these satisfy
    // IElementTreeRoots directly.
    ITreeNode? IElementTreeRoots.Screens => mScreensTreeNode;
    ITreeNode? IElementTreeRoots.Components => mComponentsTreeNode;
    ITreeNode? IElementTreeRoots.StandardElements => mStandardElementsTreeNode;
    ITreeNode? IElementTreeRoots.Behaviors => mBehaviorsTreeNode;

    private IDragDropManager _dragDropManager;
    private readonly IAddInstanceLogic _addInstanceLogic;
    private readonly ICopyPasteLogic _copyPasteLogic;
    private readonly IMessenger _messenger;
    private readonly IAddDestinationTracker _addDestinationTracker;
    private readonly IProjectRestrictions _projectRestrictions;
    private readonly IDeleteLogic _deleteLogic;
    private readonly IUndoManager _undoManager;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly IFileLocations _fileLocations;
    private readonly ISetVariableLogic _setVariableLogic;
    private readonly IProjectState _projectState;
    private readonly ICollapseToggleService _collapseToggleService;
    private readonly TreeNodeImageLogic _treeNodeImageLogic;
    private readonly IPluginManager _pluginManager;
    private readonly IDispatcher _dispatcher;
    private readonly IFileSystemRevealService _fileSystemRevealService;

    public bool HasMouseOver => _view?.IsPointerOver == true;

    #endregion

    public ElementTreeViewManager(
        ISelectedState selectedState,
        IEditCommands editCommands,
        IGuiCommands guiCommands,
        IDialogService dialogService,
        IFileCommands fileCommands,
        IHotkeyManager hotkeyManager,
        ITabManager tabManager,
        ICopyPasteLogic copyPasteLogic,
        IMessenger messenger,
        IDeleteLogic deleteLogic,
        IUndoManager undoManager,
        IWireframeObjectManager wireframeObjectManager,
        IFileLocations fileLocations,
        ISetVariableLogic setVariableLogic,
        ICircularReferenceManager circularReferenceManager,
        IFavoriteComponentManager favoriteComponentManager,
        ISelectionHistory selectionHistory,
        IProjectState projectState,
        IDragDropManager dragDropManager,
        IPluginManager pluginManager,
        IDispatcher dispatcher,
        IFileSystemRevealService fileSystemRevealService,
        IClipboardService clipboardService,
        IElementTreeViewFactory viewFactory,
        IAddInstanceLogic addInstanceLogic,
        IAddDestinationTracker addDestinationTracker,
        IProjectRestrictions projectRestrictions)
    {
        _projectRestrictions = projectRestrictions;
        _projectRestrictions.Changed += (_, _) => HandleRestrictionsChanged();
        _fileSystemRevealService = fileSystemRevealService;
        _selectedState = selectedState;
        _editCommands = editCommands;
        _guiCommands = guiCommands;
        _dialogService = dialogService;
        _fileCommands = fileCommands;
        _hotkeyManager = hotkeyManager;
        _tabManager = tabManager;
        _copyPasteLogic = copyPasteLogic;
        _messenger = messenger;
        _messenger.RegisterAll(this);
        _deleteLogic = deleteLogic;
        _undoManager = undoManager;
        _wireframeObjectManager = wireframeObjectManager;
        _fileLocations = fileLocations;
        _setVariableLogic = setVariableLogic;
        _circularReferenceManager = circularReferenceManager;
        _favoriteComponentManager = favoriteComponentManager;
        _selectionHistory = selectionHistory;
        _projectState = projectState;
        _pluginManager = pluginManager;
        _dispatcher = dispatcher;
        _collapseToggleService = new CollapseToggleService();
        _treeNodeImageLogic = new TreeNodeImageLogic();
        _recordedSelectedInstances = new List<InstanceSave>();
        _dragDropManager = dragDropManager;
        _clipboardService = clipboardService;
        _viewFactory = viewFactory;
        _addInstanceLogic = addInstanceLogic;
        _addDestinationTracker = addDestinationTracker;
        _contextMenuItems = new List<ContextMenuItemViewModel>();
    }

    #region Methods


    #region Find/Get

    // Every method in this region delegates to the headless ITreeNode/IElementTreeRoots-typed search
    // extensions in Gum.Presentation (TreeNodeSearchExtensions/TreeNodeRootSearchExtensions/
    // TreeNodeDirectoryExtensions), casting the result back to the concrete GumTreeNode. The cast is
    // always safe: every node this class constructs is a GumTreeNode.
    public GumTreeNode? GetTreeNodeFor(ElementSave? elementSave) =>
        (GumTreeNode?)((IElementTreeRoots)this).GetTreeNodeFor(elementSave);

    public GumTreeNode? GetTreeNodeFor(ScreenSave screenSave) =>
        (GumTreeNode?)((IElementTreeRoots)this).GetTreeNodeFor(screenSave);

    public GumTreeNode? GetTreeNodeFor(ComponentSave componentSave) =>
        (GumTreeNode?)((IElementTreeRoots)this).GetTreeNodeFor(componentSave);

    public GumTreeNode? GetTreeNodeFor(StandardElementSave standardElementSave) =>
        (GumTreeNode?)((IElementTreeRoots)this).GetTreeNodeFor(standardElementSave);

    public GumTreeNode? GetTreeNodeFor(InstanceSave instanceSave, GumTreeNode container) =>
        (GumTreeNode?)((ITreeNode)container).GetTreeNodeFor(instanceSave);

    public GumTreeNode? GetInstanceTreeNodeByName(string name, GumTreeNode container) =>
        (GumTreeNode?)((ITreeNode)container).GetInstanceTreeNodeByName(name);

    public GumTreeNode? GetTreeNodeFor(BehaviorSave behavior) =>
        (GumTreeNode?)((IElementTreeRoots)this).GetTreeNodeFor(behavior);

    public void UpdateErrorIndicatorsForElement(ElementSave element, bool hasErrors)
    {
        var treeNode = GetTreeNodeFor(element);
        if (treeNode == null) return;

        int desiredIndex = _treeNodeImageLogic.GetElementRefreshImageIndex(element, hasErrors);

        if (treeNode.ImageIndex != desiredIndex)
            treeNode.ImageIndex = desiredIndex;
    }

    /// <summary>
    /// Returns the folder node for <paramref name="absoluteDirectory"/>, or null if there is none or
    /// the project has never been saved (so it has no folder).
    /// </summary>
    public GumTreeNode? GetTreeNodeFor(string absoluteDirectory) =>
        _projectState.ProjectDirectory is { } projectDirectory
            ? (GumTreeNode?)((IElementTreeRoots)this).GetTreeNodeFor(absoluteDirectory, projectDirectory)
            : null;

    public ITreeNode? GetTreeNodeOver() => _view?.NodeUnderPointer;

    #endregion
    

    public void Initialize()
    {
        _view = _viewFactory.Create();
        _view.SearchTextChanged += text => FilterText = text ?? string.Empty;
        _view.SearchResultChosen += HandleSelectedSearchNode;
        _view.CollapseAllRequested += () => _collapseToggleService.HandleCollapseAll(RootTreeNodes, CollapseAll);
        _view.CollapseToElementLevelRequested += () => _collapseToggleService.HandleCollapseToElementLevel(RootTreeNodes, CollapseToElementLevel);
        _view.DeepSearchChecked += ReactToFilterTextChanged;

        _tabManager.AddControl(_view.Content, "Project", TabLocation.Left);

        WireTreeViewEvents();

        ConfigureStandardsPalette();

        RefreshUi();
    }

    private void WireTreeViewEvents()
    {
        Selection.AfterClickSelect += ObjectTreeView_AfterClickSelect;
        Selection.AfterSelect += ObjectTreeView_AfterSelect;
        Selection.AddAsChildOfSelectionRequested += HandleAddAsChildOfSelectionRequested;
        View.UnhandledException += ex => _dialogService.ShowMessage(ex.Message);
        View.KeyDown += HandleKeyDown;
        View.ContextMenuProvider = BuildContextMenu;
        View.NodeExpansionChangedByUser += () => _collapseToggleService.OnNodeManuallyChanged();
        View.PointerMoved += HandleMouseOver;
        View.NodeDoubleClicked += _ => _messenger.Send(ZoomCanvasToFitSelectionMessage.FocusOnSelection());

        View.ExternalDragOver += HandleTreeDragOver;
        View.ExternalDrop += HandleTreeDrop;
        View.ValidateSortingDrop += HandleValidateSortingDrop;
        View.NodeSortingDropped += HandleNodeSortingDropped;
        View.DragEnded += () =>
        {
            LogRefusedHover();
            _dispatcher.Post(() => OnSelect(Selection.SelectedNode));
        };
    }

    /// <summary>
    /// Handles payloads that did not come from the tree - files from the file manager and
    /// Standards-palette chips. Node reordering arrives via <see cref="HandleValidateSortingDrop"/>.
    /// </summary>
    private void HandleTreeDragOver(object? sender, TreeExternalDragEventArgs e)
    {
        if (e.Files != null)
        {
            e.Accepted = true;
        }
        else if (e.StandardElementTypeName != null)
        {
            ChipDrop? chipDrop = ResolveChipDrop(e.TargetNode, e.Kind);
            e.Accepted = chipDrop != null;
            if (chipDrop != null)
            {
                // Draw what the drop will really do (an element row is always "add to it").
                e.Kind = chipDrop.Kind;
            }
        }

        if (e.TargetNode is { } hovered)
        {
            DelayExpandHoveredNode(hovered);
        }
    }

    private void HandleTreeDrop(object? sender, TreeExternalDragEventArgs e)
    {
        if (e.Files != null)
        {
            _dragDropManager.OnFilesDroppedInTreeView(e.Files, e.TargetNode);
        }
        else if (e.StandardElementTypeName is { } standardTypeName
            && ResolveChipDrop(e.TargetNode, e.Kind) is { } chipDrop
            && ObjectFinder.Self.GetStandardElement(standardTypeName) is { } standardElement)
        {
            _addInstanceLogic.AddInstance(standardElement, chipDrop.Container, position: chipDrop.Position);
        }
    }

    private TreeDropValidationEventArgs? _refusedHover;

    private void HandleValidateSortingDrop(object? sender, TreeDropValidationEventArgs e)
    {
        e.Allow = false;

        if (ProcessDrop(e.TargetNode, e.Kind) is { } drop)
        {
            e.Allow = _dragDropManager.ValidateNodeSorting(e.DraggedNodes, drop.TreeTarget, drop.Drop);
        }
        _refusedHover = e.Allow ? null : e;
    }

    // A place that takes no drop raises no drop event, so the last one hovered is logged when the drag ends.
    private void LogRefusedHover()
    {
        if (_refusedHover is { } refused && ToolLog.IsEnabled)
        {
            ToolLog.Write("tree.drop", detail: $"refused: the tree takes no \"{string.Join(", ", refused.DraggedNodes.Select(node => node.Text))}\" " +
                $"on \"{refused.TargetNode?.Text}\" ({refused.Kind})");
        }
        _refusedHover = null;
    }

    private void HandleNodeSortingDropped(object? sender, TreeDropEventArgs e)
    {
        if (ProcessDrop(e.TargetNode, e.Kind) is { } drop)
        {
            _dragDropManager.OnNodeSortingDropped(e.DraggedNodes, drop.TreeTarget, drop.Drop);
        }
    }

    private void ConfigureStandardsPalette()
    {
        View.CurrentElementNameProvider = () =>
            _selectedState.SelectedElement is { } element && element is not StandardElementSave
                ? element.Name
                : _selectedState.SelectedBehavior?.Name;

        View.AddStandardToCurrentRequested += AddStandardAtDestination;

        View.EditStandardDefaultsRequested += typeName =>
        {
            if (ObjectFinder.Self.GetStandardElement(typeName) is { } standardElement)
            {
                _selectedState.SelectedElement = standardElement;
            }
        };

        ApplyStandardsPaletteMode();
    }

    /// <summary>
    /// Applies the current UseStandardsPalette setting: removes or restores the Standard folder in
    /// the tree, shows or hides the chip palette, and (when on) repopulates the chips. Call after the
    /// setting is toggled and whenever a project loads.
    /// </summary>
    public void ApplyStandardsPaletteMode()
    {
        bool usePalette = _projectState.EffectiveUseStandardsPalette;

        if (mStandardElementsTreeNode != null)
        {
            // View.Nodes holds concrete nodes, so the ITreeNodeMutable root fields need a
            // cast here. Always safe - every node this class constructs is a GumTreeNode.
            GumTreeNode standardElementsTreeNode = (GumTreeNode)mStandardElementsTreeNode;
            bool isInTree = View.Nodes.Contains(standardElementsTreeNode);
            if (usePalette && isInTree)
            {
                View.Nodes.Remove(standardElementsTreeNode);
            }
            else if (!usePalette && !isInTree)
            {
                // Restore in canonical order: after Components, before Behaviors.
                int insertIndex = mBehaviorsTreeNode != null
                    ? View.Nodes.IndexOf((GumTreeNode)mBehaviorsTreeNode)
                    : View.Nodes.Count;
                if (insertIndex < 0)
                {
                    insertIndex = View.Nodes.Count;
                }
                View.Nodes.Insert(insertIndex, standardElementsTreeNode);
            }
        }

        View.SetStandardsPaletteVisible(usePalette);
        if (usePalette)
        {
            RefreshStandardsPaletteChips();
        }
    }

    // The engine profile was re-read from disk: refilter the tree and rebuild the palette and root folders.
    private void HandleRestrictionsChanged()
    {
        if (_view == null)
        {
            return;
        }
        RefreshUi();
        ApplyStandardsPaletteMode();
        ApplyElementKindVisibility();
    }

    /// <summary>
    /// Removes or restores the Components and Behaviors root folders to match the project's engine profile
    /// (<see cref="IProjectRestrictions.AreComponentsDisabled"/>, <see cref="IProjectRestrictions.AreBehaviorsDisabled"/>).
    /// Call whenever a project loads.
    /// </summary>
    public void ApplyElementKindVisibility()
    {
        // Screens come first, so Components goes right after them; Behaviors goes last.
        SetRootFolderVisible(mComponentsTreeNode, !_projectRestrictions.AreComponentsDisabled, afterNode: mScreensTreeNode);
        SetRootFolderVisible(mBehaviorsTreeNode, !_projectRestrictions.AreBehaviorsDisabled, afterNode: null);
    }

    private void SetRootFolderVisible(ITreeNodeMutable? rootNode, bool shouldBeVisible, ITreeNodeMutable? afterNode)
    {
        if (rootNode == null)
        {
            return;
        }

        GumTreeNode node = (GumTreeNode)rootNode;
        bool isInTree = View.Nodes.Contains(node);

        if (!shouldBeVisible && isInTree)
        {
            View.Nodes.Remove(node);
        }
        else if (shouldBeVisible && !isInTree)
        {
            int insertIndex = afterNode == null ? View.Nodes.Count : View.Nodes.IndexOf((GumTreeNode)afterNode) + 1;
            View.Nodes.Insert(insertIndex, node);
        }
    }

    /// <summary>
    /// Highlights the palette chip matching the selected element when it is a standard (so the chip
    /// being edited via "Edit defaults..." is visibly indicated), or clears the highlight otherwise.
    /// </summary>
    public void HighlightStandardInPalette(ElementSave? selectedElement)
    {
        string? typeName = selectedElement is StandardElementSave ? selectedElement.Name : null;
        _view?.SetSelectedStandardType(typeName);
    }

    private void RefreshStandardsPaletteChips()
    {
        var typeNames = GetAvailableStandardInstanceTypes(_projectState.GumProjectSave, _projectRestrictions);

        View.RefreshStandardsPaletteChips(typeNames);
    }

    /// <summary>
    /// Alphabetizes standard type names for the palette, matching the ordering the classic
    /// "Standard" tree folder applies via <c>SortByName</c> -- the palette otherwise inherits
    /// <see cref="GumProjectSave.StandardElements"/>'s dictionary-insertion order, which has no
    /// relation to display order.
    /// </summary>
    internal static List<string> SortStandardTypeNamesForPalette(IReadOnlyList<string> typeNames)
    {
        return typeNames.OrderBy(name => name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Handles a click on a Standards palette chip (and the chip's "add to current" menu
    /// item): adds the standard at the add destination, like every other add gesture.
    /// </summary>
    private void AddStandardAtDestination(string typeName)
    {
        if (ObjectFinder.Self.GetStandardElement(typeName) is { } standardElement)
        {
            AddInstanceWithoutScrollingIntoView(() => _addInstanceLogic.AddInstanceAtDestination(standardElement));
        }
    }

    /// <summary>
    /// Handles Ctrl+Shift-click on a top-level Component/Screen node (#4837): adds it at the add
    /// destination, like every other add gesture. Nodes other than a top-level element (an
    /// instance, a folder) are not addable this way and are ignored.
    /// </summary>
    private void HandleAddAsChildOfSelectionRequested(GumTreeNode clickedNode)
    {
        if (clickedNode.Tag is ElementSave elementToAdd)
        {
            AddInstanceWithoutScrollingIntoView(() => _addInstanceLogic.AddInstanceAtDestination(elementToAdd));
        }
    }

    /// <summary>
    /// Runs an add-instance gesture that repeats rapidly (click a Standards chip, Ctrl+Shift-click
    /// an element node) without scrolling the tree to the newly-selected instance, so users can keep
    /// adding instances one after another without the view jumping (#4882). Drag, the right-click Add
    /// menu, and the Add Instance dialog are excluded on purpose: each is a single deliberate
    /// placement the user is already looking at, not a rapid-fire sequence the scroll interrupts.
    /// </summary>
    private void AddInstanceWithoutScrollingIntoView(Action addInstance)
    {
        SuppressNextEnsureVisible = true;
        try
        {
            addInstance();
        }
        finally
        {
            SuppressNextEnsureVisible = false;
        }
    }

    /// <summary>Where a dropped Standards chip lands: the container, the place in its flat list, and the drop kind that names it.</summary>
    internal sealed record ChipDrop(object Container, DropPosition? Position, TreeDropKind Kind);

    /// <summary>
    /// Resolves a Standards-chip drop on <paramref name="target"/> the way a node drop is resolved
    /// (<see cref="ProcessDrop"/>), so a chip can land between rows and as a first child, not only
    /// at the end of the row under the pointer. Null when the chip cannot be dropped there.
    /// </summary>
    internal static ChipDrop? ResolveChipDrop(GumTreeNode? target, TreeDropKind kind)
    {
        if (target == null)
        {
            return null;
        }

        // An element row has no siblings to insert beside; anywhere on it means "add to it".
        if (target.Tag is ElementSave)
        {
            kind = TreeDropKind.Into;
        }

        (GumTreeNode TreeTarget, DropTarget? Drop)? resolved = ProcessDrop(target, kind);
        if (resolved is { Drop: { } drop })
        {
            return GetChipDropTargetNode(resolved.Value.TreeTarget) is { Tag: { } container }
                ? new ChipDrop(container, drop.Position, kind)
                : null;
        }

        // No flat-list meaning (an instance the tree cannot place, e.g. a behavior's required
        // instance): onto the row still adds to it, as before.
        return kind == TreeDropKind.Into && GetChipDropTargetNode(target) is { Tag: { } rowTag }
            ? new ChipDrop(rowTag, null, kind)
            : null;
    }

    /// <summary>
    /// Returns the tree node under the drag cursor if it is a valid Standards-chip drop target
    /// (a Screen/Component element, or an instance within one); otherwise null.
    /// </summary>
    private static GumTreeNode? GetChipDropTargetNode(GumTreeNode? node)
    {
        if (node == null)
        {
            return null;
        }
        if (node.Tag is ElementSave element && element is not StandardElementSave)
        {
            return node;
        }
        if (node.Tag is InstanceSave)
        {
            return node;
        }
        return null;
    }

    /// <summary>
    /// Maps a tree drop (target node + kind) to the tree node that becomes the
    /// drop's container and a typed <see cref="DropTarget"/> describing where
    /// the dragged item lands inside that container's flat instances list.
    /// Returns the tree node alone (with a null <see cref="DropTarget"/>) for
    /// folder/behavior drops where flat-list semantics do not apply.
    /// Internal so it can be unit-tested without instantiating the manager.
    /// </summary>
    internal static (GumTreeNode TreeTarget, DropTarget? Drop)? ProcessDrop(GumTreeNode? originalTarget, TreeDropKind kind)
    {
        if (originalTarget == null)
        {
            return null;
        }

        // The adornment the user is aiming at decides where the drop lands in the flat
        // Instances list the new visual is added to — never a stale tree-child index
        // (issue #2864). Into draws a box around the row and appends to it. IntoFirst
        // draws an insert line indented under the row (issue #4913), so it lands ahead of
        // that row's existing children, matching the line the user sees — the same place a
        // DropKind.Before on the first child row, whose line is drawn at the same spot,
        // already lands (issue #4927).
        switch (kind)
        {
            case TreeDropKind.Into:
            case TreeDropKind.IntoFirst:
            {
                InstanceSave? firstChild = kind == TreeDropKind.IntoFirst
                    ? FirstChildInstanceOf(originalTarget)
                    : null;
                DropPosition position = firstChild != null
                    ? new DropPosition.BeforeSibling(firstChild)
                    : new DropPosition.Append();
                switch (originalTarget.Tag)
                {
                    case ElementSave element:
                        return (originalTarget, new DropTarget(element, null, position));
                    case InstanceSave instance when instance.ParentContainer != null:
                        return (originalTarget, new DropTarget(instance.ParentContainer, instance, position));
                    default:
                        // Folder/behavior drops: no flat-list semantics. The caller
                        // routes by treeNode kind (IsTopComponentContainerTreeNode etc.).
                        return (originalTarget, null);
                }
            }
            case TreeDropKind.After:
            case TreeDropKind.Before:
            {
                GumTreeNode? parent = originalTarget.Parent;
                if (parent == null)
                {
                    return null;
                }
                if (originalTarget.Tag is InstanceSave sibling && sibling.ParentContainer != null)
                {
                    InstanceSave? parentInstance = parent.Tag as InstanceSave;
                    DropPosition position = kind == TreeDropKind.Before
                        ? new DropPosition.BeforeSibling(sibling)
                        : new DropPosition.AfterSibling(sibling);
                    return (parent, new DropTarget(sibling.ParentContainer, parentInstance, position));
                }
                // Reordering element/folder/behavior nodes does not feed an
                // instances list — the downstream consumer reads the tree node.
                return (parent, null);
            }
            default:
                return null;
        }
    }

    /// <summary>
    /// The instance the first of <paramref name="target"/>'s child rows shows, or null when it has
    /// no child rows or they are not instances (folder and behavior rows). Child rows are in flat
    /// Instances order, so inserting before this one makes the dropped instance the new first child.
    /// </summary>
    private static InstanceSave? FirstChildInstanceOf(GumTreeNode target) =>
        target.Nodes.FirstOrDefault(node => node.Tag is InstanceSave)?.Tag as InstanceSave;

    private void CollapseAll()
    {
        foreach (GumTreeNode node in View.Nodes.SelectMany(root => root.SelfAndDescendants()))
        {
            node.IsExpanded = false;
        }
    }

    private void CollapseToElementLevel() => CollapseElementNodesRecursively(View.Nodes);

    /// <summary>
    /// Collapses element nodes while leaving folder nodes as the user left them.
    /// </summary>
    private static void CollapseElementNodesRecursively(GumTreeNodeCollection nodes)
    {
        foreach (GumTreeNode node in nodes)
        {
            // A node with a Tag is an element (Screen, Component, Behavior, Instance).
            if (node.Tag != null)
            {
                node.Collapse();
            }
            else if (node.IsTopElementContainerTreeNode() ||
                     node.IsScreensFolderTreeNode() ||
                     node.IsComponentsFolderTreeNode())
            {
                CollapseElementNodesRecursively(node.Nodes);
            }
        }
    }

    internal void FocusSearch()
    {
        View.FocusSearch();
    }

    void IRecipient<ThemeChangedMessage>.Receive(ThemeChangedMessage message)
    {
        _view?.ApplyThemeColors();
    }

    private void DelayExpandHoveredNode(GumTreeNode hoveredNode)
    {
        // Can't do this, it seems to interfere with the Undo History
        //treeview.SelectedNode = hoveredNode;

        // So...lets fake it with backcolor/forecolor instead?
        if (mLastHoveredNode != hoveredNode)
        {
            hoverStartTime = DateTime.Now;
            mLastHoveredNode = hoveredNode;

            // If partially off the screen, make it visible
            View.EnsureVisible(hoveredNode);
        }
        else
        {
            // Make it so that we can EXPAND folders or nodes/items if we hover for half a second
            if (hoveredNode.Nodes.Count > 0 && !hoveredNode.IsExpanded)
            {
                if (hoverStartTime == null)
                {
                    hoverStartTime = DateTime.Now;
                }

                TimeSpan duration = (TimeSpan)(DateTime.Now - hoverStartTime);
                int hoverDelayMiliseconds = 500;
                if (duration.TotalMilliseconds > hoverDelayMiliseconds)
                {
                    hoveredNode.Expand();
                }
            }
        }
    }

    private void AddAndRemoveFolderNodes()
    {
        if (ObjectFinder.Self.GumProjectSave != null && 
            
            !string.IsNullOrEmpty(ObjectFinder.Self.GumProjectSave.FullFileName))
        {
            string currentDirectory = FileManager.GetDirectory(ObjectFinder.Self.GumProjectSave.FullFileName);

            // Let's make sure these folders exist, they better!
            Directory.CreateDirectory(RootStandardElementsTreeNode.GetFullFilePath()!.FullPath);
            Directory.CreateDirectory(RootScreensTreeNode.GetFullFilePath()!.FullPath);
            Directory.CreateDirectory(RootComponentsTreeNode.GetFullFilePath()!.FullPath);
            Directory.CreateDirectory(RootBehaviorsTreeNode.GetFullFilePath()!.FullPath);


            // add folders to the screens, entities, and standard elements
            AddAndRemoveFolderNodesFromFileSystem(RootStandardElementsTreeNode.GetFullFilePath()!.FullPath, RootStandardElementsTreeNode);
            AddAndRemoveFolderNodesFromFileSystem(RootScreensTreeNode.GetFullFilePath()!.FullPath, RootScreensTreeNode);
            AddAndRemoveFolderNodesFromFileSystem(RootComponentsTreeNode.GetFullFilePath()!.FullPath, RootComponentsTreeNode);
            AddAndRemoveFolderNodesFromFileSystem(RootBehaviorsTreeNode.GetFullFilePath()!.FullPath, RootBehaviorsTreeNode);


            AddNeededButMissingFromFileSystemFolderNodes();
            //AddAndRemoveFolderNodes(currentDirectory, this.mTreeView.Nodes);
        }
        else
        {
            RootScreensTreeNode.ClearChildren();
            RootComponentsTreeNode.ClearChildren();
            RootBehaviorsTreeNode.ClearChildren();
        }
    }

    private void AddNeededButMissingFromFileSystemFolderNodes()
    {
        var project = ObjectFinder.Self.GumProjectSave;
        System.Diagnostics.Debug.Assert(project != null, "GumProjectSave was null when trying to add missing folder nodes.");
        HashSet<string> neededFolders = new HashSet<string>();

        foreach(var element in project.AllElements)
        {
            var rootDirectoryForElementType =
                element is ScreenSave ? _fileLocations.ScreensFolder
                : element is ComponentSave ? _fileLocations.ComponentsFolder
                : element is StandardElementSave ? _fileLocations.StandardsFolder
                : string.Empty;

            string fullPath = rootDirectoryForElementType + FileManager.GetDirectory(element.Name);

            neededFolders.Add(fullPath);
        }

        foreach (BehaviorSave behavior in project.Behaviors)
        {
            if (behavior.Name != null)
            {
                neededFolders.Add(_fileLocations.BehaviorsFolder + FileManager.GetDirectory(behavior.Name));
            }
        }

        foreach(var item in neededFolders)
        {
            CreateNodeIfNecessary(item);
        }
    }

    private GumTreeNode CreateNodeIfNecessary(string directory)
    {
        var treeNode = GetTreeNodeFor(directory);

        if(treeNode == null)
        {
            GumTreeNode? parentNode = null;
            string parentDirectory = string.Empty;
            try
            {
                parentDirectory = FileManager.GetDirectory(directory);
            }
            catch { }

            if(parentDirectory != string.Empty)
            {
                parentNode = CreateNodeIfNecessary(parentDirectory);
            }

            if(parentNode != null)
            {
                var treeNodeText = FileManager.RemovePath(directory);
                if(treeNodeText.EndsWith("/"))
                {
                    treeNodeText = treeNodeText.Substring(0, treeNodeText.Length - 1);
                }
                treeNode = new GumTreeNode(treeNodeText);
                // parentNode is always a GumTreeNode, which implements ITreeNodeMutable directly.
                ((ITreeNodeMutable)parentNode).AddChild((ITreeNodeMutable)treeNode);
                treeNode.ImageIndex = ExclamationIndex;
            }
        }

        return treeNode!;
    }

    // nodesToAddTo is ITreeNodeMutable so this method's add/remove decisions go through the mutation
    // interface rather than the concrete node type.
    private void AddAndRemoveFolderNodesFromFileSystem(string currentDirectory, ITreeNodeMutable nodesToAddTo)
    {
        // todo: removes
        var directories = Directory.EnumerateDirectories(currentDirectory).ToArray();

        foreach (string directory in directories)
        {
            ITreeNodeMutable? existingTreeNode = GetTreeNodeFor(directory);

            if (existingTreeNode == null)
            {
                existingTreeNode = new GumTreeNode(FileManager.RemovePath(directory));
                nodesToAddTo.AddChild(existingTreeNode);
                existingTreeNode.ImageIndex = FolderImageIndex;
            }
            AddAndRemoveFolderNodesFromFileSystem(directory, existingTreeNode);
        }

        for(int i = nodesToAddTo.ChildCount - 1; i > -1; i--)
        {
            ITreeNodeMutable node = nodesToAddTo.GetChildAt(i);

            bool found = false;

            foreach (string directory in directories)
            {
                string directoryStripped = FileManager.RemovePath(directory);

                if (directoryStripped.Equals(node.Text, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }

            // only remove nodes if they are directory nodes (aka they have a null tag)
            if (!found && node.Tag == null)
            {
                nodesToAddTo.RemoveChildAt(i);
            }
        }
    }

    bool ShouldShow(ScreenSave screen) => string.IsNullOrEmpty(filterText) || screen.Name.ToLower().Contains(filterText.ToLower());
    bool ShouldShow(ComponentSave component) => string.IsNullOrEmpty(filterText) || component.Name.ToLower().Contains(filterText.ToLower());
    bool ShouldShow(StandardElementSave standardElementSave)
    {
        if (_projectRestrictions.IsStandardTypeBlocked(standardElementSave.Name))
        {
            return false;
        }
        return string.IsNullOrEmpty(filterText) || standardElementSave.Name.ToLower().Contains(filterText.ToLower());
    }
    bool ShouldShow(BehaviorSave behavior) => string.IsNullOrEmpty(filterText) || behavior.Name?.ToLower().Contains(filterText.ToLower()) == true;

    private void AddAndRemoveScreensComponentsStandardsAndBehaviors()
    {
        var gumProject = _projectState.GumProjectSave;
        /////////////Early Out////////////////
        if (gumProject == null)
            return;
        ////////////End Early Out////////////

        // Save off old selected stuff
        InstanceSave? selectedInstance = _selectedState.SelectedInstance;
        ElementSave? selectedElement = _selectedState.SelectedElement;
        BehaviorSave? selectedBehavior = _selectedState.SelectedBehavior;


        #region Add nodes that haven't been added yet

        foreach (ScreenSave screenSave in gumProject.Screens)
        {
            var treeNode = GetTreeNodeFor(screenSave);
            if (treeNode == null && ShouldShow(screenSave))
            {
                string fullPath = _fileLocations.ScreensFolder + FileManager.GetDirectory(screenSave.Name);
                GumTreeNode parentNode = GetTreeNodeFor(fullPath)
                    ?? throw new InvalidOperationException($"Error trying to get parent node for screen {fullPath}");

                // The return value isn't read afterward - treeNode above only guards whether the
                // node already exists.
                AddTreeNodeForElement(screenSave, parentNode, ScreenImageIndex);
            }
        }

        foreach (ComponentSave componentSave in gumProject.Components)
        {
            if (GetTreeNodeFor(componentSave) == null && ShouldShow(componentSave))
            {
                string fullPath = _fileLocations.ComponentsFolder + FileManager.GetDirectory(componentSave.Name);
                GumTreeNode parentNode = GetTreeNodeFor(fullPath)
                    ?? throw new InvalidOperationException($"Error trying to get parent node for component {fullPath}");

                AddTreeNodeForElement(componentSave, parentNode, ComponentImageIndex);
            }
        }

        foreach (StandardElementSave standardSave in gumProject.StandardElements)
        {
            if (standardSave.Name != "Component")
            {
                if (GetTreeNodeFor(standardSave) == null &&  ShouldShow(standardSave))
                {
                    AddTreeNodeForElement(standardSave, RootStandardElementsTreeNode, _treeNodeImageLogic.GetImageIndexForStandardElement(standardSave.Name));
                }
            }
        }

        foreach(BehaviorSave behaviorSave in gumProject.Behaviors)
        {
            if(GetTreeNodeFor(behaviorSave) == null && ShouldShow(behaviorSave))
            {
                string fullPath = _fileLocations.BehaviorsFolder;
                
                if(behaviorSave.Name != null)
                {
                    fullPath = _fileLocations.BehaviorsFolder + FileManager.GetDirectory(behaviorSave.Name);
                }
                GumTreeNode parentNode = GetTreeNodeFor(fullPath)
                    ?? throw new InvalidOperationException($"Error trying to get parent node for behavior {fullPath}");

                AddTreeNodeForBehavior(behaviorSave, parentNode, BehaviorImageIndex);
            }
        }

        #endregion

        #region Remove nodes that are no longer needed

        RootScreensTreeNode.RemoveRecursivelyIfStale<ScreenSave>(
            screen => gumProject.Screens.Contains(screen) && ShouldShow(screen));

        RootComponentsTreeNode.RemoveRecursivelyIfStale<ComponentSave>(
            component => gumProject.Components.Contains(component) && ShouldShow(component));

        // Standard elements don't support subfolders, so this pass is flat (non-recursive) and,
        // unlike the screen/component pass above, removes any non-StandardElementSave-tagged node
        // outright rather than recursing into it.
        for (int i = RootStandardElementsTreeNode.ChildCount - 1; i > -1; i--)
        {
            // Do we want to support folders here?
            StandardElementSave? standardElement = RootStandardElementsTreeNode.GetChildAt(i).Tag as StandardElementSave;

            if (standardElement == null || !gumProject.StandardElements.Contains(standardElement) || !ShouldShow(standardElement))
            {
                RootStandardElementsTreeNode.RemoveChildAt(i);
            }
        }

        RootBehaviorsTreeNode.RemoveRecursivelyIfStale<BehaviorSave>(
            behavior => gumProject.Behaviors.Contains(behavior) && ShouldShow(behavior));

        #endregion

        #region Update the nodes

        RefreshChildNodes(RootScreensTreeNode, RefreshUi);

        RefreshChildNodes(RootComponentsTreeNode, RefreshUi);

        RefreshChildNodes(RootStandardElementsTreeNode, RefreshUi);

        RefreshChildNodes(RootBehaviorsTreeNode, RefreshUi);

        #endregion

        #region Sort everything

        RootScreensTreeNode.SortByName(recursive:true);

        RootComponentsTreeNode.SortByName(recursive: true);

        RootStandardElementsTreeNode.SortByName(recursive: true);

        RootBehaviorsTreeNode.SortByName(recursive: true);

        #endregion

        #region Re-select whatever was selected before

        try
        {
            if (selectedInstance != null)
            {
                _selectedState.SelectedInstance = selectedInstance;
            }
            if(selectedBehavior != null)
            {
                _selectedState.SelectedBehavior = selectedBehavior;
            }
        }
        catch
        {
            // This exception can happen if a user has an item selected, then loads a new 
            // project. In that case the previous selection will no longer be valid, so this
            // fails. That's okay.
        }
        #endregion
    }

    // parentNode is ITreeNodeMutable rather than the concrete node type so the construction work
    // (Tag/ImageIndex/child-add) is expressed through the mutation interface.
    private ITreeNodeMutable AddTreeNodeForElement(ElementSave element, ITreeNodeMutable parentNode, int defaultImageIndex)
    {
        if (parentNode == null)
        {
            throw new NullReferenceException($"{nameof(parentNode)} cannot be null");
        }
        ITreeNodeMutable treeNode = new GumTreeNode();

        treeNode.ImageIndex = _treeNodeImageLogic.GetCreateImageIndex(element.IsSourceFileMissing, defaultImageIndex);

        treeNode.SetTag(element);

        parentNode.AddChild(treeNode);

        return treeNode;
    }

    private void AddTreeNodeForBehavior(BehaviorSave behavior, ITreeNodeMutable parentNode, int defaultImageIndex)
    {
        ITreeNodeMutable treeNode = new GumTreeNode();

        treeNode.ImageIndex = _treeNodeImageLogic.GetCreateImageIndex(behavior.IsSourceFileMissing, defaultImageIndex);

        treeNode.SetTag(behavior);

        parentNode.AddChild(treeNode);
    }

    private void CreateRootTreeNodesIfNecessary()
    {
        if (mScreensTreeNode == null)
        {
            // View.Nodes holds concrete nodes, so each root is built as a GumTreeNode local
            // and then assigned to its ITreeNodeMutable field.
            GumTreeNode screensTreeNode = new GumTreeNode("Screens");
            screensTreeNode.ImageIndex = FolderImageIndex;
            View.Nodes.Add(screensTreeNode);
            mScreensTreeNode = screensTreeNode;

            GumTreeNode componentsTreeNode = new GumTreeNode("Components");
            componentsTreeNode.ImageIndex = FolderImageIndex;
            View.Nodes.Add(componentsTreeNode);
            mComponentsTreeNode = componentsTreeNode;

            GumTreeNode standardElementsTreeNode = new GumTreeNode("Standard");
            standardElementsTreeNode.ImageIndex = FolderImageIndex;
            // When the Standards palette is on, the Standard folder is replaced by the
            // chip palette, so it is not shown in the tree. The node object is still kept (and still
            // populated) so toggling the setting at runtime can restore it without a full rebuild.
            if (!_projectState.EffectiveUseStandardsPalette)
            {
                View.Nodes.Add(standardElementsTreeNode);
            }
            mStandardElementsTreeNode = standardElementsTreeNode;

            GumTreeNode behaviorsTreeNode = new GumTreeNode("Behaviors");
            behaviorsTreeNode.ImageIndex = FolderImageIndex;
            View.Nodes.Add(behaviorsTreeNode);
            mBehaviorsTreeNode = behaviorsTreeNode;
        }
    }


    public void RecordSelection()
    {
        mRecordedSelectedObject =
            (object?)_selectedState.SelectedInstance ??
            (object?)_selectedState.SelectedElement ??
            (object?)_selectedState.SelectedBehavior;

        // When an instance is selected, record its container so FindTreeNodeForRecordedObject
        // can fall back to a name-based search if the instance reference becomes stale after
        // undo/redo replaces it with a deep-cloned snapshot object.
        mRecordedSelectedContainer = _selectedState.SelectedInstance != null
            ? (object?)_selectedState.SelectedBehavior ?? _selectedState.SelectedElement
            : null;

        // Record the full multi-selection so a tree refresh can restore every selected
        // instance rather than collapsing to the single primary one (issue #2954).
        _recordedSelectedInstances = _selectedState.SelectedInstances.ToList();
        GumTreeNode? selectedNode = _view?.Selection.SelectedNode;
        _recordedSelectedNodeParent = selectedNode?.Parent;
        _recordedSelectedNodeIndex = IndexAmongSiblings(selectedNode);
    }

    public void SelectRecordedSelection()
    {
        try
        {
            // Restore a multi-selection first so it isn't collapsed to the single
            // primary instance after a tree refresh (issue #2954).
            if (_recordedSelectedInstances.Count > 1)
            {
                List<ITreeNode> nodes = GetReselectableNodes(
                    _recordedSelectedInstances,
                    instance => FindTreeNodeFor(instance, mRecordedSelectedContainer));

                if (nodes.Count > 1)
                {
                    Select(nodes.Cast<GumTreeNode>().ToList());
                    return;
                }
            }

            if (mRecordedSelectedObject != null)
            {
                var desiredNode = FindTreeNodeForRecordedObject();

                if (desiredNode != null)
                {
                    // Use the tree-node-based Select so the correct node is set even when
                    // the equality check in the _selectedState setter short-circuits (i.e.
                    // the instance was never un-assigned, so assigning it again fires no events
                    // and the tree node is never updated to reflect the new node).
                    GumTreeNode node = (GumTreeNode)desiredNode;
                    bool wasSelected = Selection.SelectedNode == node;
                    Select(node);
                    if (wasSelected &&
                        (node.Parent != _recordedSelectedNodeParent || IndexAmongSiblings(node) != _recordedSelectedNodeIndex))
                    {
                        // Still selected, but the refresh moved it (reparented or reordered).
                        EnsureVisibleUnlessSuppressed(node);
                    }
                }
                else
                {
                    // Node not found (object may have been deleted). Fall back to the
                    // state-based path, which preserves the existing restoration behavior.
                    if (mRecordedSelectedObject is InstanceSave instanceSave)
                    {
                        // A required instance the refresh dropped (undo/redo replaced it with a
                        // clone, or it was removed) must not be selected: selecting it clears the
                        // behavior, since a behavior is found through its required instances.
                        // The behavior stays selected instead.
                        BehaviorSave? behaviorOfStaleInstance = GetBehaviorOfStaleInstance(instanceSave, mRecordedSelectedContainer);
                        if (behaviorOfStaleInstance != null)
                            _selectedState.SelectedBehavior = behaviorOfStaleInstance;
                        else
                            _selectedState.SelectedInstance = instanceSave;
                    }
                    else if (mRecordedSelectedObject is ElementSave elementSave)
                        _selectedState.SelectedElement = elementSave;
                    else if (mRecordedSelectedObject is BehaviorSave behaviorSave)
                        _selectedState.SelectedBehavior = behaviorSave;
                }
            }
        }
        catch
        {
            // no big deal, this could have been re-loaded
        }
    }

    /// <summary>
    /// Maps each recorded instance to its current tree node via <paramref name="nodeFinder"/>,
    /// dropping instances that no longer have a node (e.g. deleted before the refresh) while
    /// preserving order. Used to restore a multi-selection after a tree refresh.
    /// </summary>
    internal static List<ITreeNode> GetReselectableNodes(
        IReadOnlyList<InstanceSave> recordedInstances,
        Func<InstanceSave, ITreeNode?> nodeFinder)
    {
        List<ITreeNode> nodes = new List<ITreeNode>();
        foreach (InstanceSave instance in recordedInstances)
        {
            ITreeNode? node = nodeFinder(instance);
            if (node != null)
            {
                nodes.Add(node);
            }
        }
        return nodes;
    }

    /// <summary>
    /// The behavior to select in place of <paramref name="instance"/> after a tree refresh found no
    /// node for it, or null when the behavior still holds that very instance or the instance was
    /// not selected in a behavior. <paramref name="recordedContainer"/> is the behavior that was
    /// selected with the instance.
    /// </summary>
    internal static BehaviorSave? GetBehaviorOfStaleInstance(InstanceSave instance, object? recordedContainer)
    {
        return recordedContainer is BehaviorSave behavior && !behavior.RequiredInstances.Contains(instance)
            ? behavior
            : null;
    }

    private ITreeNode? FindTreeNodeForRecordedObject() =>
        FindTreeNodeFor(mRecordedSelectedObject, mRecordedSelectedContainer);

    private ITreeNode? FindTreeNodeFor(object? recordedObject, object? recordedContainer)
    {
        if (recordedObject is InstanceSave instanceSave)
        {
            var behavior = ObjectFinder.Self.GetBehaviorContainerOf(instanceSave);
            if (behavior != null)
            {
                var behaviorNode = GetTreeNodeFor(behavior);
                if (behaviorNode != null)
                    return (ITreeNode?)GetTreeNodeFor(instanceSave, behaviorNode)
                        ?? (ITreeNode?)GetInstanceTreeNodeByName(instanceSave.Name, behaviorNode);
            }

            if (instanceSave.ParentContainer != null)
            {
                var elementNode = GetTreeNodeFor(instanceSave.ParentContainer);
                if (elementNode != null)
                    return (ITreeNode?)GetTreeNodeFor(instanceSave, elementNode)
                        ?? (ITreeNode?)GetInstanceTreeNodeByName(instanceSave.Name, elementNode);
            }

            // Behavior instances have no ParentContainer, and GetBehaviorContainerOf fails when
            // the reference is stale (undo/redo replaces instances with deep-cloned snapshots).
            // Fall back to name-based search using the container recorded before the refresh.
            if (!string.IsNullOrEmpty(instanceSave.Name) &&
                recordedContainer is BehaviorSave recordedBehavior)
            {
                var behaviorNode = GetTreeNodeFor(recordedBehavior);
                if (behaviorNode != null)
                    return (ITreeNode?)GetInstanceTreeNodeByName(instanceSave.Name, behaviorNode);
            }

            return null;
        }
        else if (recordedObject is ElementSave elementSave)
        {
            return (ITreeNode?)GetTreeNodeFor(elementSave);
        }
        else if (recordedObject is BehaviorSave behaviorSave)
        {
            return (ITreeNode?)GetTreeNodeFor(behaviorSave);
        }

        return null;
    }

    // Discussion about Selection
    // Selection is a rather complicated
    // system in Gum because tree nodes can
    // be selected in a number of ways:
    // 1.  The user can push/release (click)
    // 2.  The user can select an item in the
    //     wireframe window which in turn selects
    //     the appropriate tree node.
    // 3.  The user pushes on a tree node, but then
    //     drags off of it to do a drag+drop somewhere
    //     else.
    // We want the app to refresh what it is displaying
    // in scenario 1 and 2, but not in 3.  Therefore the
    // GumTreeView class has an event called AfterClickSelect
    // which only fires when the user actually clicks on an item (1) so
    // that #3 doesn't fire off an event.  However, this means that #2 will
    // no longer fire off the event either.  We need to then make sure that #2
    // does still fire off an event, so we'll do this by manually raising the event
    // in the Select methods where a Save object is selected.
    public void Select(InstanceSave instanceSave, ElementSave parent)
    {
        if (IsInUiInitiatedSelection) return;
        if (instanceSave != null)
        {
            GumTreeNode? parentTreeNode = GetTreeNodeFor(parent);

            // This could be null if the user started a new project or loaded a different project.
            if (parentTreeNode != null)
            {
                Select(GetTreeNodeFor(instanceSave, parentTreeNode));
            }
        }
        else
        {
            Select((GumTreeNode?)null);
        }
    }

    public void Select(BehaviorSave behavior)
    {
        if (IsInUiInitiatedSelection) return;

        if (behavior != null)
        {
            var treeNode = GetTreeNodeFor(behavior);

            Select(treeNode);
        }
    }

    public void Select(IEnumerable<InstanceSave> list)
    {
        if (IsInUiInitiatedSelection) return;

        if (list.Count() != 0)
        {
            var firstItem = list.First();

            GumTreeNode? parentContainer = null;
            if(firstItem.ParentContainer != null)
            {
                parentContainer = GetTreeNodeFor(firstItem.ParentContainer);
            }
            else
            {
                var behavior = ObjectFinder.Self.GetBehaviorContainerOf(firstItem);
                if(behavior != null)
                {
                    parentContainer = GetTreeNodeFor(behavior);
                }
            }

            List<GumTreeNode> treeNodeList = parentContainer != null
                ? GetReselectableNodes(list.ToList(), item => GetTreeNodeFor(item, parentContainer))
                    .Cast<GumTreeNode>()
                    .ToList()
                : new List<GumTreeNode>();

            // As the single-instance overload above: nodes the tree does not hold (a project just
            // loaded, a refresh it has not had, a filter that dropped them) leave the tree's own
            // selection alone. Clearing it here travels back out through AfterSelect and nulls the
            // instance the caller just selected.
            if (treeNodeList.Count != 0)
            {
                Select(treeNodeList);
            }
        }
        else
        {
            Select((GumTreeNode?)null);
        }
    }


    public void Select(ElementSave elementSave)
    {
        if (IsInUiInitiatedSelection) return;

        if (elementSave == null)
        {
            if (Selection.SelectedNode != null && Selection.SelectedNode.Tag != null && Selection.SelectedNode.Tag is ElementSave)
            {
                // why do we explicitly set this here rather than calling Select? If we set it to null without calling that, we don't get the benefit of the 
                // plugins being notified of a null selection:
                //Selection.SelectedNode = null;
                Select((GumTreeNode?)null);

            }
        }
        else
        {
            var treeNode = GetTreeNodeFor(elementSave);

            if(treeNode == null && !string.IsNullOrEmpty(filterText))
            {
                View.ClearSearchText();
                treeNode = GetTreeNodeFor(elementSave);
            }

            Select(treeNode);
        }
    }

    private void Select(GumTreeNode? treeNode)
    {
        if (IsInUiInitiatedSelection) return;

        treeNode = ResolveNodeToSelect(treeNode, View.Nodes);

        bool selectionChanged = PrepareNodeForSelection(treeNode, Selection.SelectedNode);

        if (selectionChanged)
        {
            // See comment above about why we have to manually raise the AfterClick

            Selection.SelectedNode = treeNode;

            if (treeNode != null)
            {
                EnsureVisibleUnlessSuppressed(treeNode);
            }

            if (!SuppressCallAfterClickSelect)
            {
                Selection.CallAfterClickSelect(treeNode);
            }
        }
    }

    /// <summary>
    /// Expands <paramref name="treeNode"/>'s ancestors unconditionally, even when it's already
    /// <paramref name="currentlySelectedNode"/> by reference, and reports whether the selection is
    /// actually changing. A tree refresh can reparent an already-selected instance's GumTreeNode
    /// object in place - e.g. adding a container's first child sets the new instance's Parent
    /// variable, which moves the very same node under the container - without ever replacing
    /// Selection.SelectedNode. Gating expansion on "the selection object changed" left the
    /// container collapsed after its first child was added (#4831).
    /// </summary>
    internal static bool PrepareNodeForSelection(GumTreeNode? treeNode, GumTreeNode? currentlySelectedNode)
    {
        treeNode?.EnsureAncestorsExpanded();

        return currentlySelectedNode != treeNode;
    }

    /// <summary>
    /// Resolves the node that should actually be selected. A node detached from the tree - never
    /// attached, as standard elements are while the Standards palette is on, or detached during a
    /// rebuild - has no visible row to select, so it resolves to null (clearing any prior selection)
    /// rather than being selected outright.
    /// </summary>
    internal static GumTreeNode? ResolveNodeToSelect(GumTreeNode? treeNode, GumTreeNodeCollection rootNodes)
    {
        if (treeNode != null && !IsInTree(treeNode, rootNodes))
        {
            return null;
        }

        return treeNode;
    }

    private static bool IsInTree(GumTreeNode node, GumTreeNodeCollection rootNodes)
    {
        GumTreeNode root = node;
        while (root.Parent is { } parent)
        {
            root = parent;
        }

        return rootNodes.Contains(root);
    }

    private void Select(List<GumTreeNode> treeNodes)
    {
        if (IsInUiInitiatedSelection) return;

        Selection.SelectedNodes = treeNodes;

        if (treeNodes.Count != 0)
        {
            EnsureVisibleUnlessSuppressed(treeNodes[0]);

            if (!SuppressCallAfterClickSelect)
            {
                Selection.CallAfterClickSelect(treeNodes[0]);
            }
        }
    }

    private int IndexAmongSiblings(GumTreeNode? node)
    {
        if (node == null)
        {
            return -1;
        }
        GumTreeNodeCollection siblings = node.Parent?.Nodes ?? View.Nodes;
        return siblings.IndexOf(node);
    }

    /// <summary>
    /// Scrolls <paramref name="treeNode"/> into view unless <see cref="SuppressNextEnsureVisible"/> is
    /// set, which an add-instance gesture that repeats rapidly (click a Standards chip,
    /// Ctrl+Shift-click an element node) uses so each add doesn't jerk the tree view's scroll
    /// position (#4882).
    /// </summary>
    private void EnsureVisibleUnlessSuppressed(GumTreeNode treeNode)
    {
        if (!SuppressNextEnsureVisible)
        {
            View.EnsureVisible(treeNode);
            EnsureVisibleCallCount++;
        }
    }

    /// <summary>
    /// Refreshes the entirety of the tree view, preserving selection.
    /// </summary>
    public void RefreshUi()
    {
        _collapseToggleService.Clear();
        var expandedPaths = _collapseToggleService.SaveExpandedPaths(RootTreeNodes);
        RecordSelection();
        // brackets are used simply to indicate the recording and selection should
        // go around the rest of the function:
        {
            CreateRootTreeNodesIfNecessary();

            AddAndRemoveFolderNodes();

            AddAndRemoveScreensComponentsStandardsAndBehaviors();

            // A removed folder or element takes its selected descendants out of the tree with it.
            Selection.PruneDetachedSelection();
        }
        SelectRecordedSelection();
        _collapseToggleService.RestoreExpandedPaths(RootTreeNodes, expandedPaths);

        // Keep the chip palette in sync with the project's standards. A full tree rebuild is the
        // signal that standard elements may have changed (e.g. "Add Skia Standard Elements", which
        // only calls RefreshElementTreeView and raises no ElementAdd event). RefreshChips is
        // idempotent, so this is a no-op when the standard set is unchanged.
        if (_projectState.EffectiveUseStandardsPalette)
        {
            RefreshStandardsPaletteChips();
        }
    }


    public void RefreshUi(IInstanceContainer instanceContainer)
    {
        var foundNode = (GumTreeNode?)((IElementTreeRoots)this).GetTreeNodeForTag(instanceContainer);

        if(foundNode != null)
        {
            RecordSelection();
            HashSet<(string, string)> parentsBefore = InstanceParents(foundNode);
            RefreshUi(foundNode);
            // An inheriting element's instances take the Parent their base sets, so its nodes move with the base's.
            if (instanceContainer is ElementSave element && !parentsBefore.SetEquals(InstanceParents(foundNode)))
            {
                HashSet<ElementSave> inheriting = ObjectFinder.Self.GetElementsInheritingFrom(element).ToHashSet();
                foreach (GumTreeNode inheritingNode in ElementNodes().Where(node => inheriting.Contains((ElementSave)node.Tag!)).ToList())
                {
                    RefreshInstanceNodes(inheritingNode, (ElementSave)inheritingNode.Tag!);
                }
            }
            SelectRecordedSelection();
        }
    }

    // Every component and screen node, in one walk: searching for each node would walk the tree once per element.
    private IEnumerable<GumTreeNode> ElementNodes()
    {
        IEnumerable<GumTreeNode> Walk(GumTreeNode? node) => node == null ? Enumerable.Empty<GumTreeNode>()
            : node.Tag is ElementSave ? new[] { node }
            : node.Nodes.SelectMany(Walk);
        return Walk((GumTreeNode?)mComponentsTreeNode).Concat(Walk((GumTreeNode?)mScreensTreeNode));
    }

    // Each instance shown under another instance, with that instance.
    private static HashSet<(string, string)> InstanceParents(GumTreeNode elementNode)
    {
        HashSet<(string, string)> parents = new HashSet<(string, string)>();
        void Add(GumTreeNode parent)
        {
            foreach (GumTreeNode child in parent.Nodes)
            {
                if (parent != elementNode)
                {
                    parents.Add((child.Text, parent.Text));
                }
                Add(child);
            }
        }
        Add(elementNode);
        return parents;
    }

    /// <summary>
    /// Refreshes the tree nodes for the argument stateContainer. This includes the displayed text and contained nodes, and the parent
    /// folder node.
    /// </summary>
    /// <param name="stateContainer">The StateContainer to refresh.</param>
    public void RefreshUi(IStateContainer stateContainer)
    {
        var foundNode = (GumTreeNode?)((IElementTreeRoots)this).GetTreeNodeForTag(stateContainer);

        if(foundNode != null)
        {
            RecordSelection();
            RefreshUi(foundNode);
            SelectRecordedSelection();
        }
    }

    public void RefreshUi(InstanceSave instance)
    {
        var parentElement = instance.ParentContainer;
        if (parentElement == null)
        {
            return;
        }

        var parentTreeNode = GetTreeNodeFor(parentElement);
        if(parentTreeNode == null)
        {
            return;
        }

        var treeNode = GetTreeNodeFor(instance, parentTreeNode);
        if(treeNode != null)
        {
            RefreshUi(treeNode);
        }
    }
    public void RefreshUi(GumTreeNode node)
    {
        if(node  == null)
        {
            throw new ArgumentNullException(nameof(node));
        }

        if (node.Tag is ElementSave elementSave)
        {
            RefreshElementTreeNode(node, elementSave);
        }
        else if (node.Tag is InstanceSave instanceSave)
        {
            // this if check improves speed quite a bit!
            if(instanceSave.Name != node.Text)
            {
                node.Text = instanceSave.Name;
            }

            var currentIndex = node.ImageIndex;
            if (currentIndex == InstanceImageIndex || currentIndex == LockedInstanceImageIndex)
            {
                int desiredImageIndex = instanceSave.Locked ? LockedInstanceImageIndex : InstanceImageIndex;
                if (currentIndex != desiredImageIndex)
                {
                    node.ImageIndex = desiredImageIndex;
                }
            }
        }
        else if(node.Tag is BehaviorSave behavior)
        {
            if(behavior.Name != node.Text)
            {
                node.Text = behavior.Name;
            }
            RefreshBehaviorTreeNode(node, behavior);
        }

        RefreshChildNodes(node, RefreshUi);
    }

    /// <summary>
    /// Refreshes every child of <paramref name="node"/>, against a snapshot of the child list taken
    /// up front. Refreshing a child can reparent it - an element whose folder changed moves under the
    /// folder node that now owns it - which mutates the collection being walked.
    /// </summary>
    internal static void RefreshChildNodes(ITreeNodeMutable node, Action<GumTreeNode> refreshChild)
    {
        List<GumTreeNode> children = new List<GumTreeNode>(node.ChildCount);
        for (int i = 0; i < node.ChildCount; i++)
        {
            if (node.GetChildAt(i) is GumTreeNode child)
            {
                children.Add(child);
            }
        }

        foreach (GumTreeNode child in children)
        {
            refreshChild(child);
        }
    }

    private void RefreshElementTreeNode(GumTreeNode node, ElementSave elementSave)
    {
        // This could be because of a corruption:
        if (string.IsNullOrEmpty(elementSave.Name))
        {
            throw new ArgumentException("ElementSave cannot have a null name");
        }
        if(elementSave is ScreenSave || elementSave is ComponentSave)
        {

            string fullPath;
            if(elementSave is ScreenSave)
            {
                fullPath = _fileLocations.ScreensFolder + FileManager.GetDirectory(elementSave.Name);
            }
            else
            {
                fullPath = _fileLocations.ComponentsFolder + FileManager.GetDirectory(elementSave.Name);
            }
            GumTreeNode? desiredNode = GetTreeNodeFor(fullPath);
            var parentNode = node.Parent;
            if(parentNode != desiredNode)
            {
                if (parentNode != null)
                {
                    ((ITreeNodeMutable)node).RemoveSelf();
                }
                if(desiredNode != null)
                {
                    ((ITreeNodeMutable)desiredNode).AddChild((ITreeNodeMutable)node);
                }
            }
        }

        var nodeText = FileManager.RemovePath(elementSave.Name);
        if(nodeText != node.Text)
        {
            var hadTextBefore = !string.IsNullOrEmpty(node.Text);
            node.Text = nodeText;

            if(hadTextBefore && node.Parent != null)
            {
                ((ITreeNodeMutable)node.Parent).SortByName();
            }
        }

        RefreshInstanceNodes(node, elementSave);
    }

    private void RefreshInstanceNodes(GumTreeNode node, ElementSave elementSave)
    {
        List<InstanceSave> expandedInstances = new List<InstanceSave>();
        List<InstanceSave> allInstances = elementSave.Instances;

        foreach (InstanceSave instance in allInstances)
        {
            // use name because an undo can change references. Same with reloads if were called there
            var treeNode = GetInstanceTreeNodeByName(instance.Name, node);

            if (treeNode?.Nodes.Count > 0 && treeNode?.IsExpanded == true)
            {
                expandedInstances.Add(instance);
            }
        }

        var allTreeNodesRecursively = ((ITreeNode)node).GetAllChildrenNodesRecursively();

        // why do we clear? wouldn't this require re-creation of all nodes? that seems like it might be slow...
        //node.Nodes.Clear();
        // Let's be smart about removal...
        foreach(ITreeNode instanceNode in allTreeNodesRecursively)
        {
            var instance = instanceNode.Tag as InstanceSave;

            if(instance == null || !allInstances.Contains(instance))
            {
                ((ITreeNodeMutable)instanceNode).RemoveSelf();
            }
        }

        // All of them before any is placed: an instance can come before its parent in the list.
        Dictionary<InstanceSave, GumTreeNode> nodesByInstance = new Dictionary<InstanceSave, GumTreeNode>();
        foreach (InstanceSave instance in allInstances)
        {
            nodesByInstance[instance] = GetTreeNodeFor(instance, node)
                ?? (GumTreeNode)AddTreeNodeForInstance(instance, node, tolerateMissingTypes: false);
        }

        // Built on first use: per sibling group, GetSiblingsIncludingThis read every instance's Parent again.
        InstanceSiblingGroups? siblingGroups = null;
        List<(GumTreeNode Node, int Index)> desiredPlaces = new List<(GumTreeNode, int)>();

        foreach (InstanceSave instance in allInstances)
        {
            GumTreeNode nodeForInstance = nodesByInstance[instance];

            if(instance.DefinedByBase)
            {
                nodeForInstance.ImageIndex = DerivedInstanceImageIndex;
            }

            // todo - do this after we have all the children created:
            if (expandedInstances.Any(item => item.Name == instance.Name))
            {
                nodeForInstance.Expand();
            }

            // An instance in elementSave.Instances belongs to elementSave, whatever its back reference
            // says. A clone of a base's instance keeps the base as its ParentContainer, and the sibling
            // and parent lookups below read the container's lists, not elementSave's (#7005).
            if (!ReferenceEquals(instance.ParentContainer, elementSave))
            {
                instance.ParentContainer = elementSave;
            }

            siblingGroups ??= new InstanceSiblingGroups(elementSave);
            var desiredIndex = siblingGroups.SiblingsIncludingThis(instance)?.IndexOf(instance) ?? -1;

            // Every instance here comes from elementSave.Instances, so elementSave is its container.
            var container = elementSave;
            var defaultState = container.DefaultState;
            var thisParentValue = defaultState?.GetValueRecursive($"{instance.Name}.Parent") as string;

            // If thisParentValue has a period, the instance is attached to an item inside the parent.
            if(thisParentValue?.Contains(".") == true)
            {
                thisParentValue = thisParentValue.Substring(0, thisParentValue.IndexOf('.'));
            }

            GumTreeNode? desiredParentNode = node;
            if(!string.IsNullOrEmpty(thisParentValue))
            {
                var instanceParent = allInstances.FirstOrDefault(item => item.Name == thisParentValue);

                if(instanceParent != null)
                {
                    desiredParentNode = nodesByInstance[instanceParent];
                }
            }
            // A saved project can hold Parents that form a loop. One instance of the loop stays directly under the
            // element, so all of them can still be selected and repaired.
            if (desiredParentNode != null && IsOrIsInside(desiredParentNode, nodeForInstance))
            {
                desiredParentNode = node;
            }
            if(desiredParentNode != nodeForInstance.Parent && desiredParentNode != null)
            {
                ((ITreeNodeMutable)nodeForInstance).RemoveSelf();
                ((ITreeNodeMutable)desiredParentNode).AddChild((ITreeNodeMutable)nodeForInstance);
            }

            if (desiredIndex >= 0)
            {
                desiredPlaces.Add((nodeForInstance, desiredIndex));
            }
            else
            {
                // One misplaced instance must not take the whole tree down.
                _guiCommands.PrintOutput($"The tree could not find \"{instance.Name}\" among the instances of \"{elementSave.Name}\"; it is left where it is.");
            }

            var element = ObjectFinder.Self.GetElementSave(instance);

            int desiredImageIndex = _treeNodeImageLogic.GetInstanceRefreshImageIndex(instance, element);

            if(nodeForInstance.ImageIndex != desiredImageIndex)
            {
                nodeForInstance.ImageIndex = desiredImageIndex;
            }
        }

        // Lowest first, once every node is under its parent, so a later move does not shift one already placed.
        foreach ((GumTreeNode placed, int index) in desiredPlaces.OrderBy(item => item.Index))
        {
            ((ITreeNodeMutable)placed).MoveToIndex(index);
        }

        foreach(var expandedInstance in expandedInstances)
        {
            var toExpand = GetInstanceTreeNodeByName(expandedInstance.Name, node);
            toExpand?.Expand();
        }
    }

    private static bool IsOrIsInside(GumTreeNode node, GumTreeNode container)
    {
        for (GumTreeNode? current = node; current != null; current = current.Parent)
        {
            if (current == container)
            {
                return true;
            }
        }
        return false;
    }

    private void RefreshBehaviorTreeNode(GumTreeNode node, BehaviorSave behavior)
    {
        var allInstances = behavior.RequiredInstances;

        // Remove nodes that no longer have a corresponding instance
        foreach (GumTreeNode instanceNode in node.Nodes.Cast<GumTreeNode>().ToList())
        {
            var instance = instanceNode.Tag as InstanceSave;
            if (instance == null || !allInstances.Contains(instance))
            {
                ((ITreeNodeMutable)instanceNode).RemoveSelf();
            }
        }

        // Add missing nodes and fix ordering by index
        // Behaviors do not support hierarchy so all instances are at the top level
        for (int i = 0; i < allInstances.Count; i++)
        {
            var instance = allInstances[i];
            GumTreeNode nodeForInstance = GetTreeNodeFor(instance, node)
                ?? (GumTreeNode)AddTreeNodeForInstance(instance, node, tolerateMissingTypes: true);

            if (instance.DefinedByBase)
            {
                nodeForInstance.ImageIndex = DerivedInstanceImageIndex;
            }

            ((ITreeNodeMutable)nodeForInstance).MoveToIndex(i);
        }
    }

    // parentContainerNode is ITreeNodeMutable for the same reason as AddTreeNodeForElement above.
    private ITreeNodeMutable AddTreeNodeForInstance(InstanceSave instance, ITreeNodeMutable parentContainerNode,
        bool tolerateMissingTypes, HashSet<InstanceSave>? pendingAdditions = null)
    {
        ITreeNodeMutable treeNode = new GumTreeNode();

        bool validBaseType = ObjectFinder.Self.GetElementSave(instance) != null;

        treeNode.ImageIndex = _treeNodeImageLogic.GetInstanceCreateImageIndex(instance, validBaseType, tolerateMissingTypes);

        treeNode.SetTag(instance);

        ITreeNodeMutable parentNode = parentContainerNode;
        InstanceSave? parentInstance = FindParentInstance(instance);

        if (parentInstance != null)
        {
            GumTreeNode? parentInstanceNode = GetTreeNodeFor(parentInstance, (GumTreeNode)parentContainerNode);

            // Make sure we are not already trying to add the parent (protects against stack overflow with invalid data)
            pendingAdditions ??= new HashSet<InstanceSave>();
            pendingAdditions.Add(instance);
            if (parentInstanceNode == null && !pendingAdditions.Contains(parentInstance))
            {
                parentInstanceNode = (GumTreeNode)AddTreeNodeForInstance(parentInstance, parentContainerNode, tolerateMissingTypes, pendingAdditions);
            }

            if (parentInstanceNode != null)
            {
                parentNode = (ITreeNodeMutable)parentInstanceNode;
            }
        }

        parentNode.AddChild(treeNode);

        return treeNode;
    }

    private InstanceSave? FindParentInstance(InstanceSave instance)
    {
        if(instance is BehaviorInstanceSave)
        {
            // instances in behaviors cannot (currently) have parents
            return null;
        }
        else
        {
            ElementSave? element = instance.ParentContainer ?? ObjectFinder.Self.GetElementContainerOf(instance);
            if (element == null)
            {
                return null;
            }

            string name = instance.Name + ".Parent";
            // Recursive: a derived element gets the Parent of an instance it inherits from its base.
            if (element.DefaultState?.GetValueRecursive(name) is string parentName)
            {
                // This could be attached to a child inside the parent. Therefore, if ParentInstance contains a dot, return 
                // the instance with the name before the dot
                if (parentName.Contains('.'))
                {
                    parentName = parentName.Substring(0, parentName.IndexOf('.'));
                }

                return element.GetInstance(parentName);
            }
        }

        return null;
    }

    bool IsInUiInitiatedSelection = false;

    /// <summary>
    /// When true, Select methods update the tree node visually but skip
    /// CallAfterClickSelect to avoid re-firing the plugin event cascade.
    /// Used when the tree view is syncing to match a selection that already
    /// triggered plugin events (e.g. InstanceSelected → tree sync).
    /// </summary>
    internal bool SuppressCallAfterClickSelect;

    /// <summary>
    /// When true, Select skips scrolling the newly-selected node into view. Set around an
    /// add-instance gesture that repeats rapidly (click a Standards chip, Ctrl+Shift-click an
    /// element node) so each add doesn't jerk the tree view's scroll position (#4882).
    /// </summary>
    internal bool SuppressNextEnsureVisible;

    /// <summary>
    /// Counts real (non-suppressed) calls to <see cref="IElementTreeView.EnsureVisible"/>. Exposed
    /// for tests to confirm whether a gesture scrolled the tree (#4882).
    /// </summary>
    internal int EnsureVisibleCallCount;

    internal void OnSelect(ITreeNode? selectedTreeNode)
    {
        GumTreeNode? treeNode = Selection.SelectedNode;

        object? selectedObject = null;

        if (treeNode != null)
        {
            selectedObject = treeNode.Tag;
        }


        try
        {
            IsInUiInitiatedSelection = true;
            if (selectedObject == null)
            {
                _selectedState.SelectedElement = null;
                _selectedState.SelectedBehavior = null;
                _selectedState.SelectedInstance = null;

                // do nothing
            }
            else if(selectedObject is ElementSave elementSave)
            {
                _selectedState.SelectedInstance = null;
                var elements = this.SelectedNodes
                    .Select(item => item.Tag)
                    .OfType<ElementSave>();

                _selectedState.SelectedElements = elements;
            }
            else if (selectedObject is InstanceSave selectedInstance)
            {
                var instances = this.SelectedNodes.Select(item => item.Tag)
                    .OfType<InstanceSave>();

                //_selectedState.SelectedInstance = selectedInstance;
                _selectedState.SelectedInstances = instances;
            }
            else if(selectedObject is BehaviorSave behavior)
            {
                var behaviors = this.SelectedNodes.Select(item => item.Tag)
                    .OfType<BehaviorSave>();

                _selectedState.SelectedBehaviors = behaviors;
            }

            _pluginManager.TreeNodeSelected(selectedTreeNode);

        }
        finally
        {
            IsInUiInitiatedSelection = false;
        }
    }

    public void VerifyComponentsAreInTreeView(GumProjectSave gumProject)
    {
        foreach (ComponentSave component in gumProject.Components)
        {
            if (GetTreeNodeFor(component) == null)
            {
                throw new Exception();
            }
        }
    }

    internal void HandleKeyDown(GumKeyEventArgs keyArgs)
    {
        bool didTreeViewHaveFocus = View.IsKeyboardFocusWithin;

        if (keyArgs.Key is GumKey.Up or GumKey.Down)
        {
            // The tree moves the selection in its own handler, so scroll to wherever it landed.
            if (Selection.SelectedNode is { } selected)
            {
                View.EnsureVisible(selected);
            }
            OnSelect(Selection.SelectedNode);
        }

        _hotkeyManager.HandleKeyDownElementTreeView(keyArgs);

        if (didTreeViewHaveFocus)
        {
            // On a delete, the popup appears, which steals focus from the treeview.
            // If we had focus before, let's get it now.
            View.FocusTree();
        }
    }

    private void ObjectTreeView_AfterSelect(GumTreeNode? node)
    {
        // If we use AfterClickSelect instead of AfterSelect then
        // we don't get notified when the user selects nothing.
        // Update - we only want to do this if it's null:
        // Otherwise we can't drag drop
        if (Selection.SelectedNode == null)
        {
            OnSelect((ITreeNode?)Selection.SelectedNode);
        }
    }

    private void ObjectTreeView_AfterClickSelect(GumTreeNode? node)
    {
        // A click or key press on a node picks it as the add destination even when it was already
        // selected, which raises no selection change for the tracker to hear (#7003).
        _addDestinationTracker.MarkSelectionChanged();
        OnSelect(Selection.SelectedNode);
    }

    private IReadOnlyList<ContextMenuItemViewModel> BuildContextMenu()
    {
        OnSelect(Selection.SelectedNode);

        // An empty list tells the view to suppress the menu rather than open an empty popup.
        return BuildContextMenuItems();
    }


    #endregion

    #region Searching



    private void ReactToFilterTextChanged()
    {
        if (string.IsNullOrEmpty(filterText))
        {
            View.ShowSearchResults(null);
            return;
        }

        var project = _projectState.GumProjectSave;
        // The project loads asynchronously at startup, so the search box can be typed in before it exists.
        if (project == null)
        {
            View.ShowSearchResults(null);
            return;
        }

        List<SearchItemViewModel> results = new List<SearchItemViewModel>();
        string filterTextLower = filterText.ToLower();
        bool includeVariables = View.IsDeepSearchChecked;

        foreach (var screen in project.Screens)
        {
            if (screen.Name.ToLower().Contains(filterTextLower))
            {
                AddToFlatList(results, screen);
            }

            AddMatchingInstances(results, screen, filterTextLower);

            if (includeVariables)
            {
                SearchInstanceVariables(results, screen, filterTextLower);
            }
        }
        foreach (var component in project.Components)
        {
            if (component.Name.ToLower().Contains(filterTextLower))
            {
                AddToFlatList(results, component);
            }

            AddMatchingInstances(results, component, filterTextLower);

            if (includeVariables)
            {
                SearchInstanceVariables(results, component, filterTextLower);
            }
        }
        foreach (var standard in project.StandardElements)
        {
            if (standard.Name.ToLower().Contains(filterTextLower))
            {
                AddToFlatList(results, standard);
            }

            if (includeVariables)
            {
                SearchInstanceVariables(results, standard, filterTextLower);
            }
        }

        foreach (var behavior in project.Behaviors)
        {
            // Feb 5, 2025 - at some point a behavior with an empty name
            // snuck into a FRB project. We shouldn't crash here because of it...
            if (behavior.Name?.ToLower().Contains(filterTextLower) == true)
            {
                AddToFlatList(results, behavior);
            }
        }

        View.ShowSearchResults(results);
    }

    private static void AddMatchingInstances(List<SearchItemViewModel> results, ElementSave element, string filterTextLower)
    {
        foreach (var instance in element.Instances)
        {
            if (instance.Name.ToLower().Contains(filterTextLower))
            {
                AddToFlatList(results, instance, $"{element.Name}/{instance.Name} ({instance.BaseType})");
            }
        }
    }

    private static void SearchInstanceVariables(List<SearchItemViewModel> results, ElementSave element, string filterTextLower)
    {
        foreach (var state in element.AllStates)
        {
            foreach (var variable in state.Variables)
            {
                if (variable == null)
                {
                    continue;
                }

                if (variable.Value != null && (variable.Value is string str) && str.ToLower().Contains(filterTextLower))
                {
                    var instance = element.Instances.FirstOrDefault(item => item.Name == variable.SourceObject);
                    if (instance != null)
                    {
                        AddToFlatList(results, instance, $"{variable.Name}={variable.Value} on {element.Name}/{variable.SourceObject}");
                    }
                    else
                    {
                        AddToFlatList(results, element, $"{variable.Name}={variable.Value} on {element.Name}");
                    }
                }
            }
        }
    }

    private static void AddToFlatList(List<SearchItemViewModel> results, object element, string customName = "")
    {
        if (element == null)
        {
            throw new ArgumentNullException($"{nameof(element)}");
        }
        var vm = new SearchItemViewModel();
        vm.BackingObject = element;
        vm.CustomText = customName;
        results.Add(vm);
    }

    private void HandleSelectedSearchNode(SearchItemViewModel? vm)
    {
        var backingObject = vm?.BackingObject;
        if(backingObject != null)
        {
            // Choosing a result picks it as the add destination even when it is already selected (#7003).
            _addDestinationTracker.MarkSelectionChanged();

            if (backingObject is ScreenSave asScreen)
                _selectedState.SelectedElement = asScreen;
            else if (backingObject is ComponentSave asComponent)
                _selectedState.SelectedElement = asComponent;
            else if (backingObject is StandardElementSave asStandard)
                _selectedState.SelectedElement = asStandard;
            else if (backingObject is InstanceSave asInstance)
                _selectedState.SelectedInstance = asInstance;
            else if (backingObject is VariableSave asVariable)
                _selectedState.SelectedBehaviorVariable = asVariable;
            else if(backingObject is BehaviorSave asBehavior)
                _selectedState.SelectedBehavior = asBehavior;

            View.ClearSearchText();
            FilterText = string.Empty;
        }
    }


    #endregion


    internal void HandleMouseOver(GumTreeNode? objectOver)
    {

        ElementSave? element = null;
        InstanceSave? instance = null;

        if(objectOver != null && objectOver.Tag != null)
        {
            if(objectOver.Tag is ElementSave)
            {
                element = objectOver.Tag as ElementSave;
            }
            else if(objectOver.Tag is InstanceSave)
            {
                instance = objectOver.Tag as InstanceSave;
            }
        }

        GraphicalUiElement? whatToHighlight = null;

        if(element != null)
        {
            whatToHighlight = _wireframeObjectManager.GetRepresentation(element);
        }
        else if(instance != null)
        {
            whatToHighlight = _wireframeObjectManager.GetRepresentation(instance, null);
        }

        if(_pluginManager.IsInitialized)
        {
            _pluginManager.SetHighlightedIpso(whatToHighlight);
        }
    }

    internal void HighlightTreeNodeForIpso(IPositionedSizedObject? ipso)
    {
        if (_view == null)
        {
            return;
        }

        if (ipso == null)
        {
            Selection.SetExternalHotNode(null);
            return;
        }

        GumTreeNode? treeNode = null;

        if (ipso.Tag is InstanceSave instance)
        {
            GumTreeNode? containerNode = GetTreeNodeFor(_selectedState.SelectedElement);
            if (containerNode == null)
            {
                var behavior = ObjectFinder.Self.GetBehaviorContainerOf(instance);
                if (behavior != null)
                {
                    containerNode = GetTreeNodeFor(behavior);
                }
            }
            if (containerNode == null && instance.ParentContainer != null)
            {
                containerNode = GetTreeNodeFor(instance.ParentContainer);
            }
            if (containerNode != null)
            {
                treeNode = GetTreeNodeFor(instance, containerNode);
            }
        }
        else if (ipso.Tag is ElementSave element)
        {
            treeNode = GetTreeNodeFor(element);
        }

        Selection.SetExternalHotNode(treeNode);
    }

    void IRecipient<ApplicationStartupMessage>.Receive(ApplicationStartupMessage message)
    {
        _view?.ApplyThemeColors();
    }
}
