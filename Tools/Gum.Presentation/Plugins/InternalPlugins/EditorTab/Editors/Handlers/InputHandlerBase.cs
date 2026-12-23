using System;
using System.Collections.Generic;
using System.Linq;
using Gum.Converters;
using Gum.DataTypes;
using Gum.Input;
using RenderingLibrary.Math;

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

    /// <summary>
    /// With <see cref="EditorContext.RestrictToUnitValues"/> on, rounds the selection's X, Y, Width and Height to
    /// whole numbers. Only values in pixel-based units are rounded. Called on release, before the edit is saved.
    /// </summary>
    protected void RoundSelectionToUnitValues()
    {
        if (!Context.RestrictToUnitValues)
        {
            return;
        }

        bool wasAnythingModified = false;

        // A selected component or standard element is the selected element, shown as the selected elementGue.
        if (!Context.SelectedState.SelectedInstances.Any())
        {
            if ((Context.SelectedState.SelectedComponent != null || Context.SelectedState.SelectedStandardElement != null) &&
                Context.SelectedState.SelectedElement is { } selectedElement &&
                Context.SelectionManager.SelectedGue is { } elementGue)
            {
                wasAnythingModified = RoundToUnitValues(elementGue,
                    (name, difference) => Context.ElementCommands.ModifyVariable(name, difference, selectedElement));
            }
        }
        else
        {
            wasAnythingModified = RoundInstancesToUnitValues(Context.SelectionManager.SelectedGues.ToArray());
        }

        if (wasAnythingModified)
        {
            Context.GuiCommands.RefreshVariables(true);
        }
    }

    /// <summary>Rounds each unlocked instance in <paramref name="gues"/>. Returns whether anything changed.</summary>
    protected bool RoundInstancesToUnitValues(IReadOnlyCollection<GraphicalUiElement> gues)
    {
        bool wasAnythingModified = false;
        foreach (GraphicalUiElement gue in gues)
        {
            if (gue.Tag is InstanceSave { Locked: false } instance && !Context.ElementCommands.ShouldSkipDraggingMovementOn(instance))
            {
                wasAnythingModified |= RoundToUnitValues(gue,
                    (name, difference) => Context.ElementCommands.ModifyVariable(name, difference, instance));
            }
        }
        return wasAnythingModified;
    }

    private static bool RoundToUnitValues(GraphicalUiElement gue, Func<string, float, float> modifyVariable)
    {
        float differenceX = GetDifferenceToUnit(gue.X, gue.XUnits.GetIsPixelBased());
        float differenceY = GetDifferenceToUnit(gue.Y, gue.YUnits.GetIsPixelBased());
        float differenceWidth = GetDifferenceToUnit(gue.Width, gue.WidthUnits.GetIsPixelBased());
        float differenceHeight = GetDifferenceToUnit(gue.Height, gue.HeightUnits.GetIsPixelBased());

        if (differenceX != 0)
        {
            gue.X = modifyVariable("X", differenceX);
        }
        if (differenceY != 0)
        {
            gue.Y = modifyVariable("Y", differenceY);
        }
        if (differenceWidth != 0)
        {
            gue.Width = modifyVariable("Width", differenceWidth);
        }
        if (differenceHeight != 0)
        {
            gue.Height = modifyVariable("Height", differenceHeight);
        }

        return differenceX != 0 || differenceY != 0 || differenceWidth != 0 || differenceHeight != 0;
    }

    private static float GetDifferenceToUnit(float value, bool isPixelBased) =>
        isPixelBased ? MathFunctions.RoundToInt(value) - value : 0;

    #endregion
}
