using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Gum.Converters;
using Gum.DataTypes;
using Gum.Input;
using RenderingLibrary.Graphics;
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
    /// <param name="isMove">Whether the edit was a move, which leaves alone what a selected parent carried.</param>
    protected void RoundSelectionToUnitValues(bool isMove)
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
                    (name, difference) => Context.ElementCommands.AddToVariable(name, difference, selectedElement));
            }
        }
        else
        {
            wasAnythingModified = RoundInstancesToUnitValues(Context.SelectionManager.SelectedGues.ToArray(), isMove);
        }

        if (wasAnythingModified)
        {
            Context.GuiCommands.RefreshVariables(true);
        }
    }

    /// <summary>
    /// Rounds each unlocked instance in <paramref name="gues"/>. Returns whether anything changed. After a resize, an object
    /// sized by its children keeps the size the drag gave it when what is inside it is rounded too.
    /// </summary>
    protected bool RoundInstancesToUnitValues(IReadOnlyCollection<GraphicalUiElement> gues, bool isMove)
    {
        bool wasAnythingModified = false;
        List<(GraphicalUiElement Visual, Vector2 Size)> sized =
            gues.Select(gue => (gue, new Vector2(gue.AbsoluteWidth, gue.AbsoluteHeight))).ToList();
        // Innermost first: the size of an object sized by its children depends on theirs.
        foreach ((GraphicalUiElement gue, Vector2 size) in sized.OrderByDescending(item => GetDepth(item.Visual)))
        {
            if (gue.Tag is InstanceSave { Locked: false } instance)
            {
                bool roundsX = !isMove || !Context.ElementCommands.ShouldSkipDraggingMovementOn(instance, "X");
                bool roundsY = !isMove || !Context.ElementCommands.ShouldSkipDraggingMovementOn(instance, "Y");
                wasAnythingModified |= RoundToUnitValues(gue,
                    (name, difference) => Context.ElementCommands.AddToVariable(name, difference, instance), roundsX, roundsY,
                    isMove ? null : size);
            }
        }
        return wasAnythingModified;
    }

    protected static int GetDepth(IRenderableIpso visual) => visual.Parent == null ? 0 : 1 + GetDepth(visual.Parent);

    // An object sized by its children is rounded to stay at sizeToKeep.
    private static bool RoundToUnitValues(GraphicalUiElement gue, Func<string, float, float> addToVariable,
        bool roundsX = true, bool roundsY = true, Vector2? sizeToKeep = null)
    {
        float differenceX = GetDifferenceToUnit(gue.X, roundsX && gue.XUnits.GetIsPixelBased());
        float differenceY = GetDifferenceToUnit(gue.Y, roundsY && gue.YUnits.GetIsPixelBased());
        float differenceWidth = GetDifferenceToUnit(gue.Width, roundsX && gue.WidthUnits.GetIsPixelBased(),
            IsSizedByChildren(gue.WidthUnits) ? sizeToKeep?.X - gue.AbsoluteWidth : null);
        float differenceHeight = GetDifferenceToUnit(gue.Height, roundsY && gue.HeightUnits.GetIsPixelBased(),
            IsSizedByChildren(gue.HeightUnits) ? sizeToKeep?.Y - gue.AbsoluteHeight : null);

        if (differenceX != 0)
        {
            gue.X = addToVariable("X", differenceX);
        }
        if (differenceY != 0)
        {
            gue.Y = addToVariable("Y", differenceY);
        }
        if (differenceWidth != 0)
        {
            gue.Width = addToVariable("Width", differenceWidth);
        }
        if (differenceHeight != 0)
        {
            gue.Height = addToVariable("Height", differenceHeight);
        }

        return differenceX != 0 || differenceY != 0 || differenceWidth != 0 || differenceHeight != 0;
    }

    // A whole value stays as it is. Another one goes to the whole number nearest to where the correction puts it.
    private static float GetDifferenceToUnit(float value, bool isPixelBased, float? correction = null) =>
        isPixelBased && value != MathFunctions.RoundToInt(value) ? MathFunctions.RoundToInt(value + (correction ?? 0)) - value : 0;

    protected static bool IsSizedByChildren(DimensionUnitType units) =>
        units is DimensionUnitType.RelativeToChildren or DimensionUnitType.RelativeToMaxParentOrChildren;

    #endregion
}
