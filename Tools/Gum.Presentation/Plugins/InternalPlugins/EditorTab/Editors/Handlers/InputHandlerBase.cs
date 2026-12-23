using System;
using Gum.Input;

namespace Gum.Wireframe.Editors.Handlers;

/// <summary>
/// Base class for input handlers providing common functionality. OnPush, OnDrag and OnRelease run on a canvas laid
/// out without whole-pixel snapping, because they work out the values to save. Hit tests see the canvas as drawn.
/// </summary>
public abstract class InputHandlerBase : IInputHandler
{
    protected EditorContext Context { get; }

    protected InputHandlerBase(EditorContext context)
    {
        Context = context;
    }

    public abstract int Priority { get; }

    public virtual bool IsActive { get; protected set; }

    public abstract bool HasCursorOver(float worldX, float worldY);

    public virtual GumCursorKind? GetCursorToShow(float worldX, float worldY) => null;

    public virtual bool HandlePush(float worldX, float worldY)
    {
        if (Context.IsSelectionLocked())
        {
            return false;
        }
        // Selecting a category (rather than a state) leaves no state for an edit to write to.
        if (Context.SelectedState.SelectedStateSave == null)
        {
            return false;
        }
        if (IsOverLockedHandle(worldX, worldY))
        {
            // Active, so no marquee starts and the release picks nothing. OnPush did not run, so OnDrag has nothing to move.
            IsActive = true;
            return true;
        }
        if (HasCursorOver(worldX, worldY))
        {
            IsActive = true;
            using IDisposable unsnapped = Context.WireframeObjectManager.LayoutWithoutSnapping();
            OnPush(worldX, worldY);
            return true;
        }
        return false;
    }

    /// <summary>Whether a push here lands on a handle a lock turned off. It is taken and does nothing.</summary>
    protected virtual bool IsOverLockedHandle(float worldX, float worldY) => false;

    protected virtual void OnPush(float worldX, float worldY) { }

    public virtual void HandleDrag()
    {
        if (!IsActive) return;

        if (Context.GrabbedState.HasMovedEnough)
        {
            Context.GrabbedState.BeginDragFrame();
            using IDisposable unsnapped = Context.WireframeObjectManager.LayoutWithoutSnapping();
            // One frame can set variables on every selected instance and on whatever reads them.
            using IDisposable variableSetBatch = Context.PluginManager.BeginVariableSetBatch();
            OnDrag();
        }
    }

    protected virtual void OnDrag() { }

    public virtual void HandleRelease()
    {
        if (!IsActive) return;

        using (Context.WireframeObjectManager.LayoutWithoutSnapping())
        using (Context.PluginManager.BeginVariableSetBatch())
        {
            OnRelease();
        }
        IsActive = false;
    }

    protected virtual void OnRelease() { }

    public virtual void UpdateHover(float worldX, float worldY) { }

    public virtual void OnSelectionChanged() { }

    public virtual bool TryHandleDelete() => false;

    #region Helper Methods

    /// <summary>
    /// This drag frame's cursor movement in world units. Handlers read this rather than the
    /// cursor's own frame change, which leaves out the movement made inside the dead zone.
    /// </summary>
    protected float GetCursorXChange()
    {
        return Context.GrabbedState.DragXChange / Context.Camera.Zoom;
    }

    /// <inheritdoc cref="GetCursorXChange"/>
    protected float GetCursorYChange()
    {
        return Context.GrabbedState.DragYChange / Context.Camera.Zoom;
    }

    protected void MarkAsChanged()
    {
        Context.HasChangedAnythingSinceLastPush = true;
    }

    #endregion
}
