using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Input;
using Gum.Managers;
using Gum.Messages;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe.Editors.Visuals;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Wireframe;

public class SelectionManager : ISelectionManager
{
    #region Fields

    public WireframeEditor? WireframeEditor;

    private enum WireframeEditorKind
    {
        None,
        Standard,
        Polygon
    }

    private WireframeEditorKind _currentEditorKind = WireframeEditorKind.None;

    /// <summary>
    /// Set on PrimaryPush when the push was on an already-selected locked instance body.
    /// Used to prevent spurious deselection when the cursor is released outside the instance.
    /// </summary>
    private bool _lastPushWasOnLockedBody;

    /// <summary>
    /// Set when a primary press picked what it landed on. The pick is announced on release, and
    /// dropped if the press turned into a drag, so moving the selection does not name it as the
    /// add destination.
    /// </summary>
    private bool _isPickPendingOnRelease;

    private RectangleSelector? _rectangleSelector;

    List<GraphicalUiElement> mSelectedIpsos = new List<GraphicalUiElement>();
    GraphicalUiElement? mHighlightedIpso;

    public event Action<IPositionedSizedObject?>? HighlightedIpsoChanged;

    // Set by Initialize, which the canvas calls before any selection activity.
    IHighlightOutlineVisual mGraphicalOutline = null!;

    IHighlightOverlayVisual highlightManager = null!;

    #endregion

    #region Properties

    private readonly ISelectedState _selectedState;
    private readonly IUndoManager _undoManager;
    private readonly IContextMenuState _contextMenuState;
    private readonly IDialogService _dialogService;
    private readonly IHotkeyManager _hotkeyManager;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly IGuiCommands _guiCommands;
    private readonly IWireframeEditorFactory _wireframeEditorFactory;
    private readonly INineSliceCoordinateRefresher _nineSliceCoordinateRefresher;
    private readonly IPreciseHitTester _preciseHitTester;
    private readonly IMessenger _messenger;

    // Set by Initialize, which the canvas calls before any selection activity.
    private Layer _overlayLayer = null!;
    private Camera _camera = null!;
    private IGumCursorState _cursor = null!;

    public virtual bool IsOverBody
    {
        get;
        set;
    }

    public bool IsOverSelectedBody { get; private set; }

    public GraphicalUiElement? SelectedGue
    {
        get
        {
            if (mSelectedIpsos.Count == 0)
            {
                return null;
            }
            else
            {
                return mSelectedIpsos[0];
            }
        }
        set
        {
            mSelectedIpsos.Clear();

            if (value != null)
            {
                mSelectedIpsos.Add(value);
            }
            UpdateEditorsToSelection();
        }
    }

    public List<GraphicalUiElement> SelectedGues
    {
        get
        {
            return mSelectedIpsos;
        }
        private set
        {
            mSelectedIpsos.Clear();
            mSelectedIpsos.AddRange(value);
            UpdateEditorsToSelection();
        }
    }

    public GraphicalUiElement? HighlightedIpso
    {
        get
        {
            return mHighlightedIpso;
        }
        set
        {
            // The wireframe canvas's highlight visuals aren't wired up until Initialize(...) runs
            // (see its doc comment - two-stage init). On the Avalonia head the tree view can fire a
            // hover event - and call in here via PluginManager.SetHighlightedIpso - before that
            // happens, since it's a sibling control that can attach independently of the canvas.
            // There's nothing to highlight yet in that window, so no-op instead of NRE.
            if (highlightManager == null)
            {
                return;
            }

            highlightManager.HighlightedIpso = value;
            if (mHighlightedIpso != value)
            {
                if (mHighlightedIpso != null)
                {
                    highlightManager.UnhighlightIpso(mHighlightedIpso);
                }

                mHighlightedIpso = value;

                mGraphicalOutline.HighlightedIpso = mHighlightedIpso;

                HighlightedIpsoChanged?.Invoke(value);
            }
        }
    }

    public bool HasSelection
    {
        get
        {
            return mSelectedIpsos.Any();
        }
    }

    /// <summary>
    /// Whether Shift is currently held, via the same live-modifier-state seam
    /// (<see cref="IHotkeyManager.IsPressedInControl"/>) already used for the multi-select hotkey,
    /// rather than reading a WinForms modifier state directly.
    /// </summary>
    public bool IsShiftDown => _hotkeyManager.IsPressedInControl(KeyCombination.Shift());

    bool restrictToUnitValues;
    public bool RestrictToUnitValues
    {
        get { return restrictToUnitValues; }
        set
        {
            restrictToUnitValues = value;
            if (WireframeEditor != null)
            {
                WireframeEditor.RestrictToUnitValues = value;
            }
        }
    }

    bool snapToGrid;
    public bool SnapToGrid
    {
        get { return snapToGrid; }
        set
        {
            snapToGrid = value;
            if (WireframeEditor != null)
            {
                WireframeEditor.SnapToGrid = value;
            }
        }
    }

    int gridSize = 16;
    public int GridSize
    {
        get { return gridSize; }
        set
        {
            gridSize = value;
            if (WireframeEditor != null)
            {
                WireframeEditor.GridSize = value;
            }
        }
    }

    public bool AreHighlightsVisible
    {
        get => highlightManager.AreHighlightsVisible;
        set
        {
            highlightManager.AreHighlightsVisible = value;
            if (!value)
            {
                // Also drops the yellow hover outline, which Export as Image must leave out.
                HighlightedIpso = null;
            }
        }
    }

    // This is used to punch through the selected and go back up to the top. More info here:
    // https://github.com/vchelaru/Gum/issues/1810
    public bool IsComponentNoInstanceSelected => _selectedState.SelectedInstance == null && _selectedState.SelectedComponent != null;

    #endregion

    #region Methods

    public SelectionManager(ISelectedState selectedState,
        IUndoManager undoManager,
        IContextMenuState contextMenuState,
        IDialogService dialogService,
        IHotkeyManager hotkeyManager,
        IWireframeObjectManager wireframeObjectManager,
        IGuiCommands guiCommands,
        IWireframeEditorFactory wireframeEditorFactory,
        INineSliceCoordinateRefresher nineSliceCoordinateRefresher,
        IPreciseHitTester preciseHitTester,
        IMessenger messenger)
    {
        _selectedState = selectedState;
        _undoManager = undoManager;
        _contextMenuState = contextMenuState;
        _dialogService = dialogService;
        _hotkeyManager = hotkeyManager;
        _wireframeObjectManager = wireframeObjectManager;
        _guiCommands = guiCommands;
        _wireframeEditorFactory = wireframeEditorFactory;
        _nineSliceCoordinateRefresher = nineSliceCoordinateRefresher;
        _preciseHitTester = preciseHitTester;
        _messenger = messenger;
    }

    /// <summary>
    /// Finishes construction with the live rendering-side dependencies (overlay layer, camera,
    /// cursor, and the tool-side visuals SelectionManager decorates but doesn't build itself) —
    /// these aren't available until the XNA host has initialized, so they're supplied here rather
    /// than the constructor (two-stage init).
    /// </summary>
    public void Initialize(
        Layer overlayLayer,
        Camera camera,
        IGumCursorState cursor,
        ISelectionRectangleVisual selectionRectangleVisual,
        IHighlightOutlineVisual highlightOutline,
        IHighlightOverlayVisual highlightOverlay,
        ICanvasDisplayScale displayScale)
    {
        _overlayLayer = overlayLayer;
        _camera = camera;
        _cursor = cursor;

        mGraphicalOutline = highlightOutline;
        highlightManager = highlightOverlay;

        // Initialize rectangle selector for drag-to-select functionality
        _rectangleSelector = new RectangleSelector(
            _hotkeyManager,
            _wireframeObjectManager,
            this,
            _guiCommands,
            _camera,
            _cursor,
            selectionRectangleVisual,
            displayScale,
            _preciseHitTester);
    }

    /// <summary>
    /// Attempts to perform a delete given the current selection. This allows
    /// for custom deletes, such as deleting a point on a polygon. Most of
    /// the time, this does nothing and returns false.
    /// </summary>
    /// <returns>Whether something was deleted in the selection.</returns>
    public bool TryHandleDelete()
    {
        var toReturn = false;
        if (WireframeEditor != null)
        {
            toReturn = WireframeEditor.TryHandleDelete();
        }
        return toReturn;
    }

    public void Activity(bool forceNoHighlight)
    {
        try
        {
            // Always check this even if the cursor isn't over the window because other windows (like
            // the texture coordinate seleciton plugin window) can change the texture coordinates and we
            // want the highlight to update:
            if (_selectedState.SelectedElement != null)
            {
                HighlightActivity(forceNoHighlight);

                SelectionActivity();
            }
        }
        catch (Exception e)
        {
            _dialogService.ShowMessage("Error in SelectionManager.Activity:\n\n" + e.ToString());
        }
    }

    public void LateActivity()
    {
        // Only update visuals here - input processing happens in SelectionActivity via ProcessInputForSelection
        WireframeEditor?.UpdateVisuals(SelectedGues);

        // Update rectangle selector visual
        // Pass handler active state to ensure rectangle doesn't show when handles are being used
        bool isHandlerActive = WireframeEditor?.IsAnyHandlerActive == true;
        _rectangleSelector?.Update(isHandlerActive);
    }

    public void Deselect()
    {
        SelectedGue = null;
    }

    /// <summary>
    /// Deselects all currently selected elements.
    /// </summary>
    public virtual void DeselectAll()
    {
        // Clear the underlying state first (important for multiple selections)
        _selectedState.SelectedInstance = null;

        // Then clear the local selection and update editors
        SelectedGue = null;
    }

    /// <summary>
    /// Selects the specified elements, replacing the current selection.
    /// </summary>
    public void Select(IEnumerable<GraphicalUiElement> elements)
    {
        if (elements == null || !elements.Any())
        {
            DeselectAll();
            return;
        }

        var elementList = elements.ToList();

        // Convert GraphicalUiElements to InstanceSaves
        var instances = new List<InstanceSave>();
        foreach (var element in elementList)
        {
            if (element.Tag is InstanceSave instance)
            {
                instances.Add(instance);
            }
        }

        if (instances.Any())
        {
            _selectedState.SelectedInstances = instances;

            var elementStack = _selectedState.GetTopLevelElementStack();
            var selectedGues = new List<GraphicalUiElement>();
            foreach (var instance in instances)
            {
                var gue = _wireframeObjectManager.GetRepresentation(instance, elementStack);
                if (gue != null)
                {
                    selectedGues.Add(gue);
                }
            }
            SelectedGues = selectedGues;
        }
    }

    /// <inheritdoc/>
    public void NotifySelectionPicked() => _messenger.Send(new SelectionPickedMessage());

    /// <summary>
    /// Toggles the selection state of the specified element.
    /// If selected, deselects it. If not selected, selects it.
    /// </summary>
    public void ToggleSelection(GraphicalUiElement element)
    {
        if (element?.Tag is InstanceSave instance)
        {
            var currentInstances = _selectedState.SelectedInstances.ToList();

            if (currentInstances.Contains(instance))
            {
                // Deselect
                currentInstances.Remove(instance);
            }
            else
            {
                // Select
                currentInstances.Add(instance);
            }

            if (currentInstances.Any())
            {
                _selectedState.SelectedInstances = currentInstances;

                var elementStack = _selectedState.GetTopLevelElementStack();
                var selectedGues = new List<GraphicalUiElement>();
                foreach (var inst in currentInstances)
                {
                    var gue = _wireframeObjectManager.GetRepresentation(inst, elementStack);
                    if (gue != null)
                    {
                        selectedGues.Add(gue);
                    }
                }
                SelectedGues = selectedGues;
            }
            else
            {
                DeselectAll();
            }
        }
    }

    /// <summary>
    /// Performs every-frame highlight activity.
    /// </summary>
    /// <param name="forceNoHighlight">If force no highlight, the highlight will not act as if it's over anything. This is used
    /// to un-highlight anything if the cursor is outside of the window</param>
    void HighlightActivity(bool forceNoHighlight)
    {
        if (!_cursor.PrimaryDownIgnoringIsInWindow)
        {
            // There is currently a known
            // bug where the user can click+drag
            // on the divider and move "in" to the
            // wireframe window and the cursor will
            // change.

            var cursorToSet = GumCursorKind.Arrow;

            _camera.ScreenToWorld(_cursor.X, _cursor.Y, out float worldXAt, out float worldYAt);

            GraphicalUiElement? representationOver = null;

            if (_contextMenuState.IsContextMenuOpen)
            {
                // do nothing!
            }
            else
            {
                if (_rectangleSelector != null)
                {
                    var rectangleCursor = _rectangleSelector.GetCursorToShow();
                    if (rectangleCursor != null)
                        cursorToSet = rectangleCursor.Value;
                }

                // Cursor and IsOverBody are determined by which of four mutually exclusive
                // states we're in: highlight suppressed, over a resize/rotation handle,
                // dragging a body already grabbed, or hovering over the body.
                if (forceNoHighlight)
                {
                    IsOverBody = false;
                    if (WireframeEditor != null)
                        cursorToSet = ApplyHandlerCursor(cursorToSet, worldXAt, worldYAt);
                }
                else if (WireframeEditor?.HasCursorOverHandles == true)
                {
                    representationOver = _wireframeObjectManager.GetSelectedRepresentation();
                    IsOverBody = false;
                    cursorToSet = ApplyHandlerCursor(cursorToSet, worldXAt, worldYAt);
                }
                else if (IsOverBody && _cursor.PrimaryDown)
                {
                    representationOver = _wireframeObjectManager.GetSelectedRepresentation();
                    var selectedIsLocked = _selectedState.IsWholeSelectionLocked();
                    if (!selectedIsLocked && WireframeEditor != null)
                        cursorToSet = ApplyHandlerCursor(cursorToSet, worldXAt, worldYAt);
                }
                else
                {
                    // With no element selected the canvas is cleared, so there is nothing to hit and
                    // the stack stays empty.
                    var elementStack = new List<ElementWithState>();
                    if (_selectedState.SelectedElement is { } selectedElement)
                    {
                        elementStack.Add(new ElementWithState(selectedElement));
                    }
                    representationOver = GetRepresentationAt(worldXAt, worldYAt, IsComponentNoInstanceSelected, elementStack);

                    if (representationOver != null)
                    {
                        var isRepresentationLocked = representationOver?.Tag is InstanceSave lockedInst && lockedInst.Locked;
                        IsOverBody = !isRepresentationLocked;
                        if (!isRepresentationLocked && WireframeEditor != null)
                            cursorToSet = ApplyHandlerCursor(cursorToSet, worldXAt, worldYAt);
                    }
                    else
                    {
                        IsOverBody = false;
                    }
                }

                IsOverSelectedBody = IsOverBody && representationOver != null &&
                    mSelectedIpsos.Contains(representationOver);
            }

            // This updates the sizes and texture coordinates of the highlighted representation if
            // it's a NineSlice. This is needed before we set the HighlightedIpso and before we
            // update the highlight objects. No-op for any other component type.
            _nineSliceCoordinateRefresher.RefreshIfNineSlice(representationOver?.RenderableComponent);

            // We used to not check this, but we have to now because the cursor might be
            if (_cursor.IsInWindow)
            {
                _cursor.SetCursor(cursorToSet);

                // We don't want to show the highlight when the user is performing some kind of editing.
                // Therefore make sure the cursor isn't down.
                if (representationOver != null && _cursor.PrimaryDown == false)
                {
                    HighlightedIpso = representationOver;

                    mGraphicalOutline.UpdateHighlightElements();
                }
                else
                {
                    HighlightedIpso = null;
                }
            }
        }
        else if (_cursor.PrimaryDown && _cursor.IsInWindow)
        {
            // We only want to hide it if the user is holding the cursor down over the wireframe window.
            HighlightedIpso = null;
        }

        if (forceNoHighlight)
        {
            HighlightedIpso = null;
        }

        highlightManager.UpdateHighlightObjects();
    }

    /// <summary>
    /// Asks <see cref="WireframeEditor"/> (headless, in Gum.Presentation) which cursor its
    /// handlers want to show, falling back to <paramref name="defaultCursor"/> if no handler has an
    /// opinion. Mapping the resulting <see cref="GumCursorKind"/> to a real framework cursor is
    /// <see cref="IGumCursorState.SetCursor"/>'s job, not this class's.
    /// </summary>
    private GumCursorKind ApplyHandlerCursor(GumCursorKind defaultCursor, float worldXAt, float worldYAt)
    {
        var cursorKind = WireframeEditor?.GetCursorToShow(worldXAt, worldYAt);
        return cursorKind ?? defaultCursor;
    }

    public GraphicalUiElement? GetRepresentationAt(float x, float y, bool trySkipSelected, List<ElementWithState> elementStack)
    {
        GraphicalUiElement? ipsoOver = null;

        // First check if we're over the current
        var selectedRepresentations = _wireframeObjectManager.GetSelectedRepresentations();

        int indexToStartAt = -1;
        if (trySkipSelected)
        {
            if (selectedRepresentations?.FirstOrDefault() is { } firstSelected)
            {
                indexToStartAt = _wireframeObjectManager.AllIpsos.IndexOf(firstSelected);
            }
        }
        else
        {
            if ((selectedRepresentations?.FirstOrDefault()?.Tag is ScreenSave) == false)
            {
                if (selectedRepresentations != null)
                {
                    // Unlocked ones first, so a locked parent does not hide the selected child inside it.
                    foreach (var selectedRepresentation in selectedRepresentations.OrderBy(item => item?.Tag is InstanceSave { Locked: true }))
                    {
                        // If this is a container, and dotted lines are not drawn, then this has no renderable component:
                        if (selectedRepresentation?.RenderableComponent != null)
                        {
                            if (_preciseHitTester.HasCursorOver(selectedRepresentation, x, y))
                            {
                                ipsoOver = selectedRepresentation;
                                break;
                            }
                        }
                    }
                }
            }
        }

        if (ipsoOver == null)
        {
            // We used to loop through the IPSOs that are part of the WireframeObjectManager,
            // but we want to do it in the order that they appear in the
            // Renderer.  So we'll just loop through the IPositionedSizedObjects
            // in the Renderer's Layer[0], test if they're part of one of the WireframeObjectManager's
            // lists, and if so, check collision.

            if (indexToStartAt == -1)
            {
                indexToStartAt = _wireframeObjectManager.AllIpsos.Count;
            }

            #region First check only visible objects
            ipsoOver = ReverseLoopToFindIpso(x, y, indexToStartAt - 1, -1, true, elementStack);

            if (ipsoOver == null && indexToStartAt != _wireframeObjectManager.AllIpsos.Count - 1)
            {
                ipsoOver = ReverseLoopToFindIpso(x, y, _wireframeObjectManager.AllIpsos.Count - 1, indexToStartAt, true, elementStack);
            }
            #endregion

            #region If none were found, check invisible objects

            if (ipsoOver == null)
            {
                ipsoOver = ReverseLoopToFindIpso(x, y, indexToStartAt - 1, -1, false, elementStack);

                if (ipsoOver == null && indexToStartAt != _wireframeObjectManager.AllIpsos.Count - 1)
                {
                    ipsoOver = ReverseLoopToFindIpso(x, y, _wireframeObjectManager.AllIpsos.Count - 1, indexToStartAt, false, elementStack);
                }


            }

            #endregion
        }

        // If we didn't find anything and we are skipping selected, try again without skipping selected:
        if(trySkipSelected && ipsoOver == null)
        {
            ipsoOver = GetRepresentationAt(x, y, trySkipSelected: false, elementStack);
        }

        // Right now we're going to assume that we only want to select IPSOs that represent the current
        // element or its InstanceSaves - not any children.  So we're going to get the InstanceSave - if that's
        // null, get the ElementSave
        if (ipsoOver != null)
        {
            InstanceSave? instance;
            ElementSave? element;

            GetElementOrInstanceForIpso(ipsoOver, elementStack, out instance, out element);

            if (instance != null)
            {
                ipsoOver = _wireframeObjectManager.GetRepresentation(instance, elementStack);
            }
            else if (element != null) // both may be null if the user drag+dropped onto the wireframe window
            {
                try
                {
                    ipsoOver = _wireframeObjectManager.GetRepresentation(element);
                }
                catch (Exception)
                {
                    throw;
                }
            }

        }

        return ipsoOver;
    }

    private GraphicalUiElement? ReverseLoopToFindIpso(float x, float y, int indexToStartAt, int indexToEndAt, bool visibleToCheck, List<ElementWithState> elementStack)
    {
        GraphicalUiElement? ipsoOver = null;

        if (indexToEndAt < -1)
        {
            throw new Exception("Index cannot be less than -1");
        }
        if (indexToStartAt >= _wireframeObjectManager.AllIpsos.Count)
        {
            throw new Exception("Index must be less than the AllIpsos Count");
        }

        // Let's try to get visible ones first, then if we don't find anything, look at invisible ones
        for (int i = indexToStartAt; i > indexToEndAt; i--)
        {

            GraphicalUiElement graphicalUiElement = _wireframeObjectManager.AllIpsos[i];
            bool skip = graphicalUiElement.Tag is ScreenSave;
            if (!skip)
            {
                bool visible = IsIpsoVisible(graphicalUiElement);


                if (visible == visibleToCheck)
                {
                    bool hasCursorOver = _preciseHitTester.HasCursorOver(graphicalUiElement, x, y);

                    if (hasCursorOver && (_wireframeObjectManager.IsRepresentation(graphicalUiElement)))
                    {

                        // hold on, even though this is a valid IPSO and the cursor is over it, we gotta see if
                        // it's an instance that is locked.  If so, we shouldn't select it!
                        var instanceSave = graphicalUiElement.Tag as InstanceSave;
                        if (instanceSave == null || instanceSave.Locked == false)
                        {
                            ipsoOver = graphicalUiElement;
                            break;
                        }
                    }
                }
            }
        }

        return ipsoOver;
    }

    private static bool IsIpsoVisible(IPositionedSizedObject ipso)
    {
        bool isVisible = true;
        if (ipso is GraphicalUiElement)
        {
            if (ipso.Tag == null || ipso.Tag is ScreenSave == false)
            {
                // If this has no object, then just treat it as true:
                try
                {
                    isVisible = ((IVisible)ipso).AbsoluteVisible;
                }
                catch
                {
                    isVisible = true;
                }
            }
            else
            {
                isVisible = false;
            }
        }
        else if (ipso is IVisible asIVisible)
        {
            isVisible = (asIVisible).AbsoluteVisible;
        }

        return isVisible;
    }

    List<GraphicalUiElement> _emptyGraphicalUiElementList = new List<GraphicalUiElement>();
    private void UpdateEditorsToSelection()
    {
        var isPolygon = false;
        if(SelectedGues.Count == 1)
        {
            if(SelectedGue?.Tag is InstanceSave instanceSaveTag)
            {
                isPolygon =
                    ObjectFinder.Self.GetRootStandardElementSave(instanceSaveTag)?.Name == "Polygon";
            }
            else if(SelectedGue?.Tag is ComponentSave componentSave)
            {
                isPolygon =
                    ObjectFinder.Self.GetRootStandardElementSave(componentSave)?.Name == "Polygon";
            }
        }

        if (isPolygon)
        {
            // use the Polygon wireframe editor
            SwitchToPolygonEditor();
        }
        // SelectedGue is the first of SelectedGues, so it's non-null whenever any are selected.
        else if (SelectedGue is { } selectedGue && selectedGue.Tag is ScreenSave == false)
        {
            var tag = selectedGue.Tag as ElementSave;

            if (ObjectFinder.Self.GetRootStandardElementSave(tag)?.Name == "Polygon")
            {
                isPolygon = true;
            }

            if (isPolygon)
            {
                SwitchToPolygonEditor();
            }
            else if (_currentEditorKind != WireframeEditorKind.Standard)
            {
                WireframeEditor?.Destroy();

                WireframeEditor = _wireframeEditorFactory.CreateStandardEditor(this, _overlayLayer, _camera, _cursor);
                _currentEditorKind = WireframeEditorKind.Standard;
            }
        }
        else if (WireframeEditor != null)
        {
            WireframeEditor.Destroy();
            WireframeEditor = null;
            _currentEditorKind = WireframeEditorKind.None;
        }

        if (WireframeEditor != null)
        {
            if (_selectedState.CustomCurrentStateSave != null)
            {
                WireframeEditor.UpdateToSelection(_emptyGraphicalUiElementList);
            }
            else
            {
                WireframeEditor.UpdateToSelection(mSelectedIpsos);
            }
            WireframeEditor.RestrictToUnitValues = RestrictToUnitValues;
            WireframeEditor.SnapToGrid = SnapToGrid;
            WireframeEditor.GridSize = GridSize;
        }
    }

    private void SwitchToPolygonEditor()
    {
        if (_currentEditorKind != WireframeEditorKind.Polygon)
        {
            WireframeEditor?.Destroy();
            WireframeEditor = _wireframeEditorFactory.CreatePolygonEditor(this, _overlayLayer, _camera, _cursor);
            _currentEditorKind = WireframeEditorKind.Polygon;
        }
    }

    #region New Explicit Input Processing System

    /// <summary>
    /// Context about what's under the cursor and the current state.
    /// Everything needed to make an input decision.
    /// </summary>
    private struct InputContext
    {
        public bool IsOverHandle;           // Is cursor over a handle (resize, rotate, polygon point)?
        public bool IsHandlerCurrentlyActive; // Is a handler already active (mid-drag)?
        public bool IsOverElementBody;      // Is cursor over an element's body?
        public bool IsMultiSelectHeld;      // Is the multi-select key held?
        public IRenderableIpso? ElementUnderCursor; // What element is under cursor (if any)?
        public float WorldX;               // World X coordinate
        public float WorldY;               // World Y coordinate

        // For debugging and logging
        public string DebugInfo;
    }

    /// <summary>
    /// Possible input handling decisions, in priority order.
    /// </summary>
    private enum InputDecision
    {
        None,                    // Don't handle input this frame
        HandleSelection,         // Let handles (resize, rotate, polygon) handle it (HIGHEST PRIORITY)
        RectangleSelection,      // Let rectangle selector handle it (MEDIUM PRIORITY)
        NormalClickSelection,    // Do normal click selection (LOWEST PRIORITY)
    }

    /// <summary>
    /// Processes all mouse input for selection in a single, explicit order.
    /// This replaces the implicit timing dependencies between Activity and LateActivity.
    ///
    /// CRITICAL ORDERING:
    /// - On PrimaryPush: Selection logic runs FIRST, then handlers (so handlers see correct selection)
    /// - On PrimaryDown/PrimaryClick: Handlers run FIRST (to continue their operation)
    /// </summary>
    private void ProcessInputForSelection()
    {
        var cursor = _cursor;
        if (_isPressUsedUp)
        {
            _isPressUsedUp = cursor.PrimaryDownIgnoringIsInWindow;
            if (!cursor.PrimaryPush)
            {
                return;
            }
            _isPressUsedUp = false;
        }
        _camera.ScreenToWorld(cursor.X, cursor.Y, out float worldX, out float worldY);

        // ═══════════════════════════════════════════════════════════════
        // DIFFERENT ORDERING FOR PUSH vs DOWN/CLICK
        // ═══════════════════════════════════════════════════════════════

        if (cursor.PrimaryPush || cursor.SecondaryPush || cursor.PrimaryDoubleClick)
        {
            // ───────────────────────────────────────────────────────────
            // ON PUSH: Selection logic FIRST, then handlers
            // This ensures that clicking object B when A is selected will
            // select B first, then handlers operate on B (not A)
            // ───────────────────────────────────────────────────────────
            _undoManager.FinishOpenGesture("mouse press");

            // Track if this push was on a locked body so we can prevent
            // spurious deselection when the cursor is released outside it.
            if (cursor.PrimaryPush)
            {
                _lastPushWasOnLockedBody = _selectedState.IsWholeSelectionLocked() && IsOverBody;
            }

            // PHASE 1: QUERY - What's under the cursor?
            var inputContext = DetermineInputContext(worldX, worldY, cursor);

            // PHASE 2: DECIDE - What selection logic to run?
            var decision = MakeInputDecision(inputContext, cursor);

            // PHASE 3: EXECUTE SELECTION - Update selection if needed
            ExecuteInputDecision(decision, inputContext, cursor, worldX, worldY);

            // PHASE 4: HANDLERS - Now let handlers process with correct selection
            ProcessHandleInput(cursor, worldX, worldY);
        }
        else if (cursor.PrimaryDown || cursor.PrimaryClick)
        {
            // ───────────────────────────────────────────────────────────
            // ON DOWN/CLICK: Handlers FIRST
            // If a handler is active (dragging), it should continue its
            // operation without any selection logic interfering
            // ───────────────────────────────────────────────────────────

            // Track whether a handler owned this push-drag-release cycle.
            // If a handler was active and just released (PrimaryClick),
            // we must not run selection logic that could spuriously deselect.
            bool handlerProcessedRelease = false;

            if (WireframeEditor?.IsAnyHandlerActive == true && cursor.PrimaryClick)
            {
                handlerProcessedRelease = true;

                // Even when a handler owns the release, clean up the rectangle
                // selector: it may have been partially started before the handler
                // took over, or hold the push a Shift press also gave it.
                _rectangleSelector?.HandleRelease();
            }

            // PHASE 1: HANDLERS - Let active handlers continue/release
            ProcessHandleInput(cursor, worldX, worldY);

            if (!handlerProcessedRelease)
            {
                // PHASE 2: QUERY - Check state after handlers ran
                var inputContext = DetermineInputContext(worldX, worldY, cursor);

                // PHASE 3: DECIDE - Do we need additional logic?
                var decision = MakeInputDecision(inputContext, cursor);

                // PHASE 4: EXECUTE - Additional selection logic if no handler claimed it
                ExecuteInputDecision(decision, inputContext, cursor, worldX, worldY);

                // PHASE 5: Always give rectangle selector a chance to clean up on release.
                // The decision logic may route to NormalClickSelection (e.g., when the
                // cursor ends over an instance body), but the rectangle selector may still
                // be active from the initial push. We must release it so the visual clears.
                if (cursor.PrimaryClick
                    && decision != InputDecision.RectangleSelection
                    && _rectangleSelector?.IsActive == true)
                {
                    _rectangleSelector.HandleRelease();
                }
            }
        }
        else
        {
            // Idle frame. The only handler work left is ending a drag whose release this manager
            // never ran for (camera pan, off-canvas release) - see WireframeEditor.ProcessHandleInput.
            ProcessHandleInput(cursor, worldX, worldY);
        }

        ResolvePendingPick(cursor);

        // Handle off-canvas drag/release while a rectangle selection is in progress.
        // cursor.PrimaryDown and PrimaryClick both require IsInWindow, so neither fires
        // once the cursor leaves the canvas. Detect that state here and either continue
        // updating the rectangle bounds or finalise the selection.
        if (_rectangleSelector?.IsActive == true && !cursor.IsInWindow)
        {
            if (cursor.PrimaryDownIgnoringIsInWindow)
            {
                _rectangleSelector.HandleDrag(isHandlerActive: false);
            }
            else
            {
                _rectangleSelector.HandleRelease();
            }
        }
    }

    // The rest of a press whose drag something else finished: it moves, selects and marquees nothing until released.
    private bool _isPressUsedUp;

    // Runs the editor's handlers, and holds an active one as the open gesture while it waits for the next frame.
    private void ProcessHandleInput(IGumCursorState cursor, float worldX, float worldY)
    {
        if (WireframeEditor is not { } editor)
        {
            return;
        }
        if (editor.IsAnyHandlerActive)
        {
            _undoManager.ReleaseOpenGesture();
        }
        editor.ProcessHandleInput(cursor, worldX, worldY);
        if (editor.IsAnyHandlerActive)
        {
            _undoManager.HoldOpenGesture("drag", () => FinishDrag(editor), () => DropDrag(editor));
        }
    }

    private void FinishDrag(WireframeEditor editor)
    {
        _isPressUsedUp = true;
        _isPickPendingOnRelease = false;
        _rectangleSelector?.HandleRelease();
        editor.FinishActiveHandler();
    }

    /// <summary>
    /// Ends the drag or marquee in progress as if it had not started: what was dragged goes back to where it was and a
    /// marquee selects nothing. The rest of the press does nothing. Returns false when neither is in progress.
    /// </summary>
    public bool TryCancelDrag()
    {
        if (WireframeEditor is { IsAnyHandlerActive: true } editor)
        {
            bool didChange = editor.HasDragChanges;
            _undoManager.DropOpenGesture("canceled");
            if (didChange)
            {
                editor.RestoreStatesAtPush();
                _wireframeObjectManager.RefreshAll(forceLayout: true);
                _guiCommands.RefreshStateTreeView();
                _guiCommands.RefreshVariables(force: true);
            }
            return true;
        }
        if (_rectangleSelector?.IsActive == true)
        {
            _isPressUsedUp = true;
            _rectangleSelector.Cancel();
            return true;
        }
        return false;
    }

    private void DropDrag(WireframeEditor editor)
    {
        editor.ForgetDragChanges();
        FinishDrag(editor);
    }

    /// <summary>
    /// Announces a press's pick once the button is released without the press having become a
    /// drag. A drag, or a release the canvas never saw, drops it.
    /// </summary>
    private void ResolvePendingPick(IGumCursorState cursor)
    {
        if (!_isPickPendingOnRelease)
        {
            return;
        }

        if (cursor.PrimaryDownIgnoringIsInWindow)
        {
            if (WireframeEditor?.HasCursorMovedEnoughToDrag == true)
            {
                _isPickPendingOnRelease = false;
            }
            return;
        }

        _isPickPendingOnRelease = false;
        if (cursor.PrimaryClick)
        {
            NotifySelectionPicked();
        }
    }

    /// <summary>
    /// Determines what's under the cursor without changing any state.
    /// This is a pure query - no side effects.
    /// </summary>
    private InputContext DetermineInputContext(float worldX, float worldY, IGumCursorState cursor)
    {
        var context = new InputContext
        {
            WorldX = worldX,
            WorldY = worldY
        };

        // Check handles FIRST (highest priority)
        // Important: Call the wireframe editor directly to get CURRENT frame data
        if (WireframeEditor != null)
        {
            // Check if cursor is over any handle right now
            context.IsOverHandle = WireframeEditor.HasCursorOverHandles;

            // Check if any handler is currently active (mid-drag)
            context.IsHandlerCurrentlyActive = WireframeEditor.IsAnyHandlerActive;
        }

        // Check if over element body (for normal selection)
        context.IsOverElementBody = IsOverBody;

        // Check modifiers
        context.IsMultiSelectHeld = _hotkeyManager.IsPressedInControl(_hotkeyManager.MultiSelect);

        // Find what element is under cursor (for normal selection)
        if (!context.IsOverHandle)
        {
            var elementStack = _selectedState.GetTopLevelElementStack();
            context.ElementUnderCursor = GetRepresentationAt(
                worldX, worldY,
                cursor.PrimaryDoubleClick || IsComponentNoInstanceSelected,
                elementStack);
        }

        // Build debug info
        context.DebugInfo = $"IsOverHandle={context.IsOverHandle}, " +
                           $"IsHandlerActive={context.IsHandlerCurrentlyActive}, " +
                           $"IsOverBody={context.IsOverElementBody}, " +
                           $"HasElement={context.ElementUnderCursor != null}";

        return context;
    }

    /// <summary>
    /// Decides what selection logic should run based on priority rules.
    /// This makes the priority system EXPLICIT.
    ///
    /// NOTE: Timing varies by input type:
    /// - PrimaryPush: Called BEFORE handlers (selection updates first)
    /// - PrimaryDown/Click: Called AFTER handlers (handlers continue operation)
    /// </summary>
    private InputDecision MakeInputDecision(InputContext context, IGumCursorState cursor)
    {
        // ═══════════════════════════════════════════════════════════════
        // PRIORITY 1: If any handler is active (dragging),
        // skip all other selection logic to avoid interfering.
        // Exception: PrimaryDoubleClick overrides this so that
        // "punch through" (cycling to the next overlapping object)
        // works even though the second click's push activated a handler.
        // ═══════════════════════════════════════════════════════════════
        if (context.IsHandlerCurrentlyActive && !cursor.PrimaryDoubleClick)
        {
            return InputDecision.HandleSelection;
        }

        // ═══════════════════════════════════════════════════════════════
        // PRIORITY 2: Rectangle selection (if shift held OR not over body)
        // IMPORTANT: Don't trigger rectangle selection when over a handle!
        // When over a handle, IsOverElementBody is false (intentional), but
        // we should let handlers process it, not rectangle selector.
        // Rectangle selector will only activate if user drags far enough.
        // If user just clicks without dragging, it will return early and
        // we'll handle it in ProcessRectangleSelection as a fallback.
        // ═══════════════════════════════════════════════════════════════
        if (context.IsMultiSelectHeld || (!context.IsOverElementBody && !context.IsOverHandle))
        {
            return InputDecision.RectangleSelection;
        }

        // ═══════════════════════════════════════════════════════════════
        // PRIORITY 3: Normal click selection
        // Handles clicking on element bodies and selecting them
        // ═══════════════════════════════════════════════════════════════
        if (cursor.PrimaryPush || cursor.SecondaryPush || cursor.PrimaryDoubleClick)
        {
            return InputDecision.NormalClickSelection;
        }

        // No selection logic needed this frame
        return InputDecision.None;
    }

    /// <summary>
    /// Executes the selection logic based on the decision.
    ///
    /// NOTE: Handler timing varies:
    /// - PrimaryPush: This runs BEFORE handlers (updates selection, then handlers operate on it)
    /// - PrimaryDown/Click: This runs AFTER handlers (handlers already processed)
    /// </summary>
    private void ExecuteInputDecision(
        InputDecision decision,
        InputContext context,
        IGumCursorState cursor,
        float worldX,
        float worldY)
    {
        switch (decision)
        {
            case InputDecision.HandleSelection:
                // A handler is active - don't run any other selection logic
                // Handlers will process separately (before or after this depending on input type)
                break;

            case InputDecision.RectangleSelection:
                ProcessRectangleSelection(cursor, worldX, worldY, context);
                break;

            case InputDecision.NormalClickSelection:
                ProcessNormalClickSelection(context, worldX, worldY);
                break;

            case InputDecision.None:
                // Nothing to do this frame
                break;
        }
    }

    /// <summary>
    /// Handles rectangle selection input.
    /// Separated into its own method for clarity.
    /// If rectangle selector doesn't activate (no drag), falls back to normal selection.
    /// </summary>
    private void ProcessRectangleSelection(IGumCursorState cursor, float worldX, float worldY, InputContext context)
    {
        if (_rectangleSelector == null)
            return;

        if (cursor.PrimaryPush)
        {
            if (cursor.IsInWindow)
            {
                _rectangleSelector.HandlePush(worldX, worldY);
            }
        }
        else if (cursor.PrimaryDown)
        {
            // Pass the handler active state so rectangle selector can bail if needed
            _rectangleSelector.HandleDrag(context.IsHandlerCurrentlyActive);
        }
        else if (cursor.PrimaryClick)
        {
            // Check if rectangle selector was activated (user dragged)
            bool wasActive = _rectangleSelector.IsActive;

            _rectangleSelector.HandleRelease();

            // If rectangle selector was never activated (simple click, no drag),
            // fall back to normal click selection to handle deselection.
            // Skip the fallback if the push was on a locked body — releasing
            // outside the locked instance should not deselect it.
            if (!wasActive && !_lastPushWasOnLockedBody)
            {
                ProcessNormalClickSelection(context, worldX, worldY);
            }
        }
    }

    /// <summary>
    /// Handles normal click selection (clicking on elements, not handles).
    /// Separated into its own method for clarity.
    /// </summary>
    private void ProcessNormalClickSelection(InputContext context, float worldX, float worldY)
    {
        // Don't do normal selection if rectangle selector is active
        if (_rectangleSelector?.IsActive == true)
            return;

        // Call the existing PushAndDoubleClickSelectionActivity logic
        // but with the context we already gathered
        PushAndDoubleClickSelectionActivity();
    }

    #endregion

    void SelectionActivity()
    {
        // Update hover state EVERY frame (not just when there's input)
        // This ensures hover highlights (e.g., polygon point highlights) show correctly
        var cursor = _cursor;
        _camera.ScreenToWorld(cursor.X, cursor.Y, out float worldX, out float worldY);
        WireframeEditor?.UpdateHover(worldX, worldY);

        // Process input only when no context menu is visible
        if (!_contextMenuState.IsContextMenuOpen)
        {
            ProcessInputForSelection();
        }
    }

    private void PushAndDoubleClickSelectionActivity()
    {
        try
        {
            // If the SideOver is a non-None
            // value, that means that the object
            // is already selected
            if (WireframeEditor?.HasCursorOverHandles != true)
            {
                _camera.ScreenToWorld(_cursor.X, _cursor.Y, out float x, out float y);

                List<ElementWithState> elementStack = new List<ElementWithState>();
                // With no element selected the canvas is cleared, so there is nothing to hit and
                // the stack stays empty.
                if (_selectedState.SelectedElement is { } elementShown)
                {
                    elementStack.Add(new ElementWithState(elementShown));
                }


                IRenderableIpso? representation =
                    GetRepresentationAt(x, y, _cursor.PrimaryDoubleClick || IsComponentNoInstanceSelected, elementStack);
                bool hasChanged = true;

                if (representation != null)
                {
                    InstanceSave? selectedInstance;
                    ElementSave? selectedElement;
                    GetElementOrInstanceForIpso(representation, elementStack, out selectedInstance, out selectedElement);

                    if (selectedInstance == null && selectedElement == null)
                    {
                        throw new Exception("Either the selected element or instance should not be null");
                    }
                    // The representation
                    // will become invalid
                    // in the following if/else
                    // because the Wireframe view
                    // is refreshed.  So we need to
                    // re-get the representationl
                    if (selectedInstance != null)
                    {
                        bool isAlreadySelected = _selectedState.SelectedInstances.Contains(selectedInstance);

                        if (isAlreadySelected)
                        {
                            hasChanged = false;
                        }
                        else
                        {
                            // If the user shift+clicks, then we want to select multiple
                            bool selectMultiple = IsShiftDown;

                            if (selectMultiple)
                            {
                                List<InstanceSave> instances = new List<InstanceSave>();
                                instances.AddRange(_selectedState.SelectedInstances);
                                instances.Add(selectedInstance);
                                _selectedState.SelectedInstances = instances;
                            }
                            else
                            {
                                _selectedState.SelectedInstance = selectedInstance;
                            }
                            // See comment above on why we do this
                            representation = _wireframeObjectManager.GetRepresentation(selectedInstance, elementStack);
                        }
                    }
                    else if (selectedElement != null)
                    {
                        _selectedState.SelectedInstance = null;
                        _selectedState.SelectedElement = selectedElement;

                        representation = _wireframeObjectManager.GetRepresentation(selectedElement);
                    }
                    _undoManager.RecordUndo();

                }
                else
                {
                    _selectedState.SelectedInstance = null;
                }

                if (hasChanged)
                {
                    if (_selectedState.SelectedInstances.Count() > 1)
                    {
                        List<GraphicalUiElement> selectedIpsos = new List<GraphicalUiElement>();
                        foreach (var instance in _selectedState.SelectedInstances)
                        {
                            var representationToAdd = _wireframeObjectManager.GetRepresentation(instance, elementStack);
                            if(representationToAdd != null)
                            {
                                selectedIpsos.Add(representationToAdd);
                            }
                        }
                        SelectedGues = selectedIpsos;
                    }
                    else
                    {
                        SelectedGue = representation as GraphicalUiElement;
                    }
                }

                // A click picks what it lands on even when that is already selected, which raises
                // no selection change (#7007). A primary press waits for the release, because a
                // press that becomes a drag only moves the selection.
                if (_cursor.PrimaryPush || _cursor.PrimaryDoubleClick)
                {
                    _isPickPendingOnRelease = true;
                }
                else
                {
                    NotifySelectionPicked();
                }
            }
        }
        catch (Exception e)
        {
            _dialogService.ShowMessage("Error in PushAndDoubleClickSelectionActivity: " + e.ToString());
            throw;
        }

    }

    private void GetElementOrInstanceForIpso(IRenderableIpso representation, List<ElementWithState> elementStack,
                                                    out InstanceSave? selectedInstance, out ElementSave? selectedElement)
    {
        selectedInstance = null;
        selectedElement = null;

        IRenderableIpso ipsoToUse = representation;

        while (ipsoToUse != null && ipsoToUse.Parent != null && _wireframeObjectManager.AllIpsos.Contains(ipsoToUse) == false)
        {
            ipsoToUse = ipsoToUse.Parent;
        }

        if (ipsoToUse != null)
        {
            if (ipsoToUse.Tag is InstanceSave asInstanceSave)
            {
                selectedInstance = asInstanceSave;
            }
            else if (ipsoToUse.Tag is ElementSave asElementSave)
            {
                selectedElement = asElementSave;
            }
            else
            {
                throw new Exception("This should never happen");
            }
        }

        if (selectedInstance == null && selectedElement == null)
        {
            throw new Exception("Either the selected element or instance should not be null");
        }
    }

    public void Refresh()
    {
        Clear();

        List<GraphicalUiElement> representations = new List<GraphicalUiElement>();

        var elementStack = _selectedState.GetTopLevelElementStack();
        if (_selectedState.SelectedInstances.Count() != 0)
        {

            foreach (var instance in _selectedState.SelectedInstances)
            {
                GraphicalUiElement? toAdd =
                    _wireframeObjectManager.GetRepresentation(instance, elementStack);
                if (toAdd != null)
                {
                    representations.Add(toAdd);
                }
            }
        }
        else if (_selectedState.SelectedElement != null)
        {
            GraphicalUiElement? toAdd =
                _wireframeObjectManager.GetRepresentation(_selectedState.SelectedElement);

            if (toAdd != null)
            {
                representations.Add(toAdd);
            }
        }

        SelectedGues = representations;
    }

    private void Clear()
    {
        HighlightedIpso = null;
    }

    #endregion
}
