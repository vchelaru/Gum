using Gum.Plugins.InternalPlugins.EditorTab.Services;
using System.Collections.Generic;
using System.Linq;
using Gum.Commands;
using Gum.Input;
using Gum.PropertyGridHelpers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Services;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe.Editors;
using Gum.Wireframe.Editors.Handlers;
using Gum.Wireframe.Editors.Visuals;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Color = System.Drawing.Color;

namespace Gum.Wireframe;

public abstract class WireframeEditor
{
    #region Fields/Properties

    // Shared context and move handler for all wireframe editors
    protected readonly EditorContext _context;
    protected readonly MoveInputHandler _moveInputHandler;

    // Collections for handlers and visuals to enable unified Activity loop
    protected readonly List<IInputHandler> _inputHandlers = new List<IInputHandler>();
    protected readonly List<IEditorVisual> _visuals = new List<IEditorVisual>();

    public bool RestrictToUnitValues
    {
        get => _context.RestrictToUnitValues;
        set => _context.RestrictToUnitValues = value;
    }

    public bool SnapToGrid
    {
        get => _context.SnapToGrid;
        set => _context.SnapToGrid = value;
    }

    public int GridSize
    {
        get => _context.GridSize;
        set => _context.GridSize = value;
    }

    #endregion

    public WireframeEditor(
        global::Gum.Managers.IHotkeyManager hotkeyManager,
        ISelectionManager selectionManager,
        ISelectedState selectedState,
        IElementCommands elementCommands,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        ISetVariableLogic setVariableLogic,
        IUndoManager undoManager,
        IVariableInCategoryPropagationLogic variableInCategoryPropagationLogic,
        IWireframeObjectManager wireframeObjectManager,
        IUiSettingsService uiSettingsService,
        Layer layer,
        Color lineColor,
        Color textColor,
        Camera camera,
        IGumCursorState cursor,
        IPluginManager pluginManager,
        ICanvasDisplayScale displayScale)
    {
        // Create shared EditorContext and MoveInputHandler
        _context = new EditorContext(
            selectedState,
            selectionManager,
            elementCommands,
            guiCommands,
            fileCommands,
            setVariableLogic,
            undoManager,
            variableInCategoryPropagationLogic,
            hotkeyManager,
            wireframeObjectManager,
            uiSettingsService,
            layer,
            lineColor,
            textColor,
            camera,
            cursor,
            pluginManager,
            displayScale);

        _moveInputHandler = new MoveInputHandler(_context);
    }

    /// <summary>
    /// Updates all visuals and handlers to reflect the current selection.
    /// Override to add custom selection handling, but call base.UpdateToSelection() to ensure
    /// visuals and handlers are updated.
    /// </summary>
    public virtual void UpdateToSelection(ICollection<GraphicalUiElement> selectedObjects)
    {
        // Update context's selected objects
        _context.SelectedObjects.Clear();
        _context.SelectedObjects.AddRange(selectedObjects);

        // Update all visuals
        foreach (var visual in _visuals)
        {
            visual.UpdateToSelection(selectedObjects);
        }

        // Notify all handlers of selection change
        foreach (var handler in _inputHandlers)
        {
            handler.OnSelectionChanged();
        }
    }

    public abstract bool HasCursorOverHandles { get; }

    /// <summary>
    /// Returns true if any input handler (resize, rotate, polygon points, etc.) is currently active/dragging.
    /// </summary>
    public bool IsAnyHandlerActive => _inputHandlers.Any(h => h.IsActive);

    /// <summary>
    /// Whether the held button has moved past the drag dead zone since the last press.
    /// </summary>
    public bool HasCursorMovedEnoughToDrag => _context.GrabbedState.HasMovedEnough;

    public void UpdateAspectRatioForGrabbedIpso()
    {
        _context.UpdateAspectRatioForGrabbedIpso();
    }

    /// <summary>
    /// Updates hover state for all handlers.
    /// This should be called EVERY frame to show hover highlights correctly.
    /// </summary>
    public virtual void UpdateHover(float worldX, float worldY)
    {
        foreach (var handler in _inputHandlers)
        {
            handler.UpdateHover(worldX, worldY);
        }
    }

    /// <summary>
    /// Processes input for handles (resize, rotate, polygon points).
    /// This is called DIRECTLY from SelectionManager, not in a separate Activity method.
    /// This ensures input decisions are made in the same frame.
    /// NOTE: Hover updates are called separately in UpdateHover() every frame.
    /// </summary>
    public void ProcessHandleInput(IGumCursorState cursor, float worldX, float worldY)
    {
        // NOTE: Hover state is updated separately in UpdateHover() which is called every frame
        // We don't update hover here to avoid duplicate updates

        // Process input based on cursor state
        if (cursor.PrimaryPush)
        {
            _context.HasChangedAnythingSinceLastPush = false;
            _context.GrabbedState.HandlePush();

            // Try handlers in priority order
            foreach (var handler in _inputHandlers.OrderByDescending(h => h.Priority))
            {
                if (handler.HandlePush(worldX, worldY))
                {
                    break; // Handler claimed the input
                }
            }
        }
        else if (cursor.PrimaryDown && _context.GrabbedState.HasMovedEnough)
        {
            var activeHandler = _inputHandlers.FirstOrDefault(h => h.IsActive);
            activeHandler?.HandleDrag();
        }
        else if (cursor.PrimaryClick || !cursor.PrimaryDownIgnoringIsInWindow)
        {
            // PrimaryClick is a one-frame edge that needs the cursor on the canvas, so a release
            // during a camera pan (the canvas skips selection activity while panning) or off the
            // canvas is never seen as a click. An active handler with the button up is that lost
            // release; without this it stays active, suppressing marquee selection and dragging
            // again on the next unrelated left-drag.
            FinishActiveHandler();
        }
    }

    /// <summary>Ends the drag in progress, if any, as releasing the button does.</summary>
    public void FinishActiveHandler() => _inputHandlers.FirstOrDefault(handler => handler.IsActive)?.HandleRelease();

    /// <summary>Makes the drag in progress end without saving, as if it had moved nothing.</summary>
    public void ForgetDragChanges() => _context.HasChangedAnythingSinceLastPush = false;

    /// <summary>Whether the drag in progress has changed anything since the press.</summary>
    public bool HasDragChanges => _context.HasChangedAnythingSinceLastPush;

    /// <summary>Puts back what the selected state and its category held at the press. The canvas is not redrawn.</summary>
    public void RestoreStatesAtPush() => _context.GrabbedState.RestoreStates();

    /// <summary>
    /// Updates visual state only. Called separately from input processing.
    /// This is the new preferred way to update visuals.
    /// </summary>
    public virtual void UpdateVisuals(ICollection<GraphicalUiElement> selectedObjects)
    {
        if (selectedObjects.Count == 0)
            return;

        // Update all visuals
        foreach (var visual in _visuals)
        {
            visual.Update();
        }

        // Allow derived classes to do custom post-processing
        OnActivityComplete(selectedObjects);
    }

    /// <summary>
    /// Determines whether activity processing should continue for the current frame.
    /// Override to add custom conditions (e.g., checking selection state).
    /// </summary>
    protected virtual bool ShouldProcessActivity(ICollection<GraphicalUiElement> selectedObjects)
    {
        return selectedObjects.Count != 0;
    }

    /// <summary>
    /// Called at the end of Activity after all handlers and visuals have been updated.
    /// Override to add custom post-processing logic.
    /// </summary>
    protected virtual void OnActivityComplete(ICollection<GraphicalUiElement> selectedObjects)
    {
    }

    /// <summary>
    /// Gets the cursor to display based on current handler states, or null if the default cursor
    /// should be used. Iterates through handlers by priority to find the first one that wants to
    /// change the cursor. Mapping this to a real <see cref="System.Windows.Forms.Cursor"/> is the
    /// tool-side caller's job (<c>SelectionManager.HighlightActivity</c>) — that mapping stays
    /// outside this headless assembly.
    /// </summary>
    public virtual GumCursorKind? GetCursorToShow(float worldXAt, float worldYAt)
    {
        if (_context.IsSelectionLocked()) return null;
        foreach (var handler in _inputHandlers.OrderByDescending(h => h.Priority))
        {
            var cursor = handler.GetCursorToShow(worldXAt, worldYAt);
            if (cursor != null) return cursor;
        }
        return null;
    }

    /// <summary>
    /// Destroys all registered visuals and handlers.
    /// Override to add custom cleanup, but call base.Destroy() to ensure visuals are cleaned up.
    /// </summary>
    public virtual void Destroy()
    {
        foreach (var visual in _visuals)
        {
            visual.Destroy();
        }
    }

    public virtual bool TryHandleDelete()
    {
        foreach (var handler in _inputHandlers.OrderByDescending(h => h.Priority))
        {
            if (handler.TryHandleDelete())
            {
                return true;
            }
        }
        return false;
    }
}
