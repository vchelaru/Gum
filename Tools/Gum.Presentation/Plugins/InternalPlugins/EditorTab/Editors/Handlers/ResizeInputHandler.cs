using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Diagnostics;
using Gum.Input;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Wireframe.Editors.Visuals;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math;
using MathHelper = ToolsUtilitiesStandard.Helpers.MathHelper;
using HorizontalAlignment = RenderingLibrary.Graphics.HorizontalAlignment;

namespace Gum.Wireframe.Editors.Handlers;

/// <summary>
/// Handles resizing objects via the 8 corner/edge resize handles.
/// </summary>
public class ResizeInputHandler : InputHandlerBase
{
    private ResizeSide _sideGrabbed = ResizeSide.None;
    private ResizeSide _sideOver = ResizeSide.None;

    // Where each selected instance inside another selected one was on the canvas at the push.
    private readonly Dictionary<InstanceSave, CanvasBox> _carriedAtPush = new Dictionary<InstanceSave, CanvasBox>();

    // How much snap to grid has changed each object's size since the push, on top of the drag. The key is the instance,
    // or the element when it is resized itself.
    private readonly Dictionary<object, Vector2> _sizeAddedBySnap = new Dictionary<object, Vector2>();

    private readonly IResizeHandlesVisual _resizeHandlesVisual;

    public override int Priority => 90; // Higher than move, lower than rotation

    /// <summary>
    /// The resize side currently under the cursor (if any).
    /// Used by visual components like dimension displays.
    /// </summary>
    public ResizeSide SideOver => _sideOver;

    public ResizeInputHandler(EditorContext context, IResizeHandlesVisual resizeHandlesVisual)
        : base(context)
    {
        _resizeHandlesVisual = resizeHandlesVisual;
    }

    public override bool HasCursorOver(float worldX, float worldY)
    {
        if (!_resizeHandlesVisual.Visible)
        {
            return false;
        }

        return _resizeHandlesVisual.GetSideOver(worldX, worldY) != ResizeSide.None || IsOverLockedHandle(worldX, worldY);
    }

    /// <inheritdoc/>
    protected override bool IsOverLockedHandle(float worldX, float worldY) => _resizeHandlesVisual.Visible &&
        _resizeHandlesVisual.GetSideOver(worldX, worldY) == ResizeSide.None && _resizeHandlesVisual.IsOverLockedHandle(worldX, worldY);

    public override GumCursorKind? GetCursorToShow(float worldX, float worldY)
    {
        if (IsSideEffectivelyDisabled(_sideOver)) return null;

        return _sideOver switch
        {
            ResizeSide.TopLeft or ResizeSide.BottomRight => GumCursorKind.SizeNWSE,
            ResizeSide.TopRight or ResizeSide.BottomLeft => GumCursorKind.SizeNESW,
            ResizeSide.Top or ResizeSide.Bottom => GumCursorKind.SizeNS,
            ResizeSide.Left or ResizeSide.Right => GumCursorKind.SizeWE,
            _ => null
        };
    }

    /// <summary>
    /// Returns true if dragging the given side would produce no change, using the exact
    /// same shouldDisableX/shouldDisableY logic as OnDrag. Accounts for object origin
    /// (e.g. a Right handle on a left-origin object has changeXMultiplier=0, so X locking
    /// does not disable it).
    /// </summary>
    private bool IsSideEffectivelyDisabled(ResizeSide side)
    {
        if (side == ResizeSide.None) return false;

        var elementStack = Context.SelectedState.GetTopLevelElementStack();
        IEnumerable<InstanceSave?> instances = Context.SelectedState.SelectedInstances.DefaultIfEmpty(Context.SelectedState.SelectedInstance);

        return instances.All(instance =>
        {
            GetEditableMultipliers(side, instance, elementStack,
                out float changeXMultiplier, out float changeYMultiplier,
                out float widthMultiplier, out float heightMultiplier);
            return changeXMultiplier == 0 && changeYMultiplier == 0 && widthMultiplier == 0 && heightMultiplier == 0;
        });
    }

    public override void UpdateHover(float worldX, float worldY)
    {
        if (!_resizeHandlesVisual.Visible)
        {
            _sideOver = ResizeSide.None;
            return;
        }

        var cursor = Context.Cursor;

        // If dragging, don't change the side over
        if (cursor.PrimaryPush || (!cursor.PrimaryDown && !cursor.PrimaryClick))
        {
            _sideOver = _resizeHandlesVisual.GetSideOver(worldX, worldY);
        }
    }

    protected override void OnPush(float worldX, float worldY)
    {
        _sideGrabbed = _sideOver;
        Context.UpdateAspectRatioForGrabbedIpso();
        _carriedAtPush.Clear();
        _sizeAddedBySnap.Clear();
        foreach (InstanceSave instance in Context.SelectedState.SelectedInstances)
        {
            if (!instance.Locked && Context.WireframeObjectManager.GetRepresentation(instance) is { } visual && HasSelectedParent(visual))
            {
                _carriedAtPush[instance] = CanvasBox.Of(visual);
            }
        }
    }

    protected override void OnDrag()
    {
        if (_sideGrabbed == ResizeSide.None) return;

        float cursorXChange = GetCursorXChange();
        float cursorYChange = GetCursorYChange();

        if (cursorXChange == 0 && cursorYChange == 0) return;

        Context.GrabbedState.AccumulatedXOffset += cursorXChange;
        Context.GrabbedState.AccumulatedYOffset += cursorYChange;

        var shouldSnapX = Context.SelectionManager.SelectedGues.Any(item => item.WidthUnits.GetIsPixelBased());
        var shouldSnapY = Context.SelectionManager.SelectedGues.Any(item => item.HeightUnits.GetIsPixelBased());

        var effectiveXToMoveBy = cursorXChange;
        var effectiveYToMoveBy = cursorYChange;

        if (shouldSnapX)
        {
            var accumulatedXAsInt = (int)Context.GrabbedState.AccumulatedXOffset;
            effectiveXToMoveBy = 0;
            if (accumulatedXAsInt != 0)
            {
                effectiveXToMoveBy = accumulatedXAsInt;
                Context.GrabbedState.AccumulatedXOffset -= accumulatedXAsInt;
            }
        }
        if (shouldSnapY)
        {
            var accumulatedYAsInt = (int)Context.GrabbedState.AccumulatedYOffset;
            effectiveYToMoveBy = 0;
            if (accumulatedYAsInt != 0)
            {
                effectiveYToMoveBy = accumulatedYAsInt;
                Context.GrabbedState.AccumulatedYOffset -= accumulatedYAsInt;
            }
        }

        // The handles were last fitted to the canvas as drawn, which may be rounded to whole pixels.
        _resizeHandlesVisual.Update();
        // Their share is measured before any parent changes size.
        List<CarriedResize> carried = StartCarriedResizes(effectiveXToMoveBy, effectiveYToMoveBy);
        bool hasChange = ApplySizeChange(effectiveXToMoveBy, effectiveYToMoveBy);

        // Snap to grid live, as the object is dragged - not deferred to release, so the user
        // sees exactly where it will land instead of having to guess and re-grab.
        if (hasChange && Context.SnapToGrid)
        {
            SnapSelectedToGrid();
        }

        if (carried.Count > 0)
        {
            hasChange |= ApplyCarriedResizes(carried);
        }

        if (hasChange)
        {
            Context.GuiCommands.RefreshVariables();
            MarkAsChanged();
        }
    }

    protected override void OnRelease()
    {
        if (Context.HasChangedAnythingSinceLastPush)
        {
            if (ToolLog.IsEnabled && Context.SelectedState.GetSelectedInstancesOffCanvas() is { Count: > 0 } offCanvas)
            {
                ToolLog.Write("edit.resize", detail: "skipped, not on the canvas: " +
                    string.Join(", ", offCanvas.Select(instance => $"{instance.ParentContainer?.Name}.{instance.Name}")));
            }
            RoundSelectionToUnitValues(isMove: false);
            SelectionEditLog.WriteResize(_sideGrabbed.ToString(), Context.SnapToGrid ? Context.GridSize : null,
                Context.SelectedState, Context.SelectionManager.SelectedGues);
            Context.DoEndOfSettingValuesLogic();
        }

        _sideGrabbed = ResizeSide.None;
    }

    /// <summary>
    /// Snaps the current selection's position/size to the grid. Called live from
    /// <see cref="OnDrag"/> on every tick that changes something - the caller refreshes the
    /// Variables grid afterward, so this doesn't refresh itself.
    /// </summary>
    private void SnapSelectedToGrid()
    {
        float gridSize = Context.GridSize;
        var elementStack = Context.SelectedState.GetTopLevelElementStack();

        if (Context.SelectionManager.HasSelection &&
            Context.SelectedState.SelectedInstances.Count() == 0)
        {
            var gue = Context.WireframeObjectManager.GetRepresentation(elementStack.Last().Element) as GraphicalUiElement;
            SnapInstanceToGrid(gue, instanceSave: null, gridSize,
                Context.GrabbedState.ComponentPosition, Context.GrabbedState.ComponentSize,
                Context.GrabbedState.TrueComponentPositionOffset, Context.GrabbedState.TrueComponentSizeOffset,
                elementStack);
        }

        foreach (InstanceSave save in Context.SelectedState.SelectedInstances)
        {
            if (save.Locked || _carriedAtPush.ContainsKey(save))
            {
                continue;
            }

            var gue = Context.WireframeObjectManager.GetRepresentation(save, elementStack) as GraphicalUiElement;
            if (gue == null)
            {
                continue;
            }

            Vector2 grabStartPosition = Context.GrabbedState.InstancePositions.TryGetValue(save, out var grabbedPosition)
                ? new Vector2(grabbedPosition.AbsoluteX, grabbedPosition.AbsoluteY) // despite the field name, these are local X/Y at grab
                : new Vector2(gue.X, gue.Y);
            Vector2 grabStartSize = Context.GrabbedState.InstanceSizes.TryGetValue(save, out var grabbedSize)
                ? grabbedSize
                : new Vector2(gue.AbsoluteWidth, gue.AbsoluteHeight);

            SnapInstanceToGrid(gue, save, gridSize,
                grabStartPosition, grabStartSize,
                Context.GrabbedState.GetTruePositionOffset(save), Context.GrabbedState.GetTrueSizeOffset(save),
                elementStack);
        }
    }

    private void SnapInstanceToGrid(GraphicalUiElement? gue, InstanceSave? instanceSave, float gridSize,
        Vector2 grabStartPosition, Vector2 grabStartSize, Vector2 truePositionOffset, Vector2 trueSizeOffset,
        List<ElementWithState> elementStack)
    {
        // Resizing happens on an element's canvas; without an instance, the element itself is resized.
        if (gue == null || Context.SelectedState.SelectedElement is not { } selectedElement)
        {
            return;
        }

        GetEditableMultipliers(_sideGrabbed, instanceSave, elementStack,
            out _, out _, out float widthMultiplier, out float heightMultiplier);

        float xOriginRatio = GetRatioXOverInSelection(gue, GetCurrentXOrigin(instanceSave));
        float yOriginRatio = GetRatioYDownInSelection(gue, GetCurrentYOrigin(instanceSave));

        Vector2 direction = gue.GetPositionDirection();

        object key = instanceSave ?? (object)selectedElement;
        _sizeAddedBySnap.TryGetValue(key, out Vector2 addedBySnap);

        GetDifferenceToGridForResizeAxis(gridSize,
            grabStartPosition.X * direction.X, grabStartSize.X, trueSizeOffset.X, widthMultiplier, xOriginRatio,
            gue.XUnits.GetIsPixelBased(), gue.WidthUnits.GetIsPixelBased(),
            gue.AbsoluteLeft, gue.X * direction.X, gue.AbsoluteWidth,
            GetSizeFromStoredValue(gue.WidthUnits, gue.Width, grabStartSize.X + trueSizeOffset.X, addedBySnap.X),
            out float differenceToGridX, out float differenceToGridWidth);

        GetDifferenceToGridForResizeAxis(gridSize,
            grabStartPosition.Y * direction.Y, grabStartSize.Y, trueSizeOffset.Y, heightMultiplier, yOriginRatio,
            gue.YUnits.GetIsPixelBased(), gue.HeightUnits.GetIsPixelBased(),
            gue.AbsoluteTop, gue.Y * direction.Y, gue.AbsoluteHeight,
            GetSizeFromStoredValue(gue.HeightUnits, gue.Height, grabStartSize.Y + trueSizeOffset.Y, addedBySnap.Y),
            out float differenceToGridY, out float differenceToGridHeight);

        _sizeAddedBySnap[key] = addedBySnap + new Vector2(differenceToGridWidth, differenceToGridHeight);

        if (differenceToGridX != 0)
        {
            gue.X = Modify("X", differenceToGridX);
        }
        if (differenceToGridY != 0)
        {
            gue.Y = Modify("Y", differenceToGridY);
        }
        if (differenceToGridWidth != 0)
        {
            gue.Width = Modify("Width", differenceToGridWidth);
        }
        if (differenceToGridHeight != 0)
        {
            gue.Height = Modify("Height", differenceToGridHeight);
        }

        float Modify(string name, float difference) => instanceSave != null
            ? Context.ElementCommands.ModifyVariable(name, difference, instanceSave)
            : Context.ElementCommands.ModifyVariable(name, difference, selectedElement);
    }

    /// <summary>
    /// The size, in canvas pixels, that the stored Width or Height stands for. When the stored value is an offset from
    /// the parent's or children's size, this is what the drag and the snap have made of the size at the push. The drawn
    /// size can't be used: a min or max, or a parent larger than the children, can hold it while the value changes, and
    /// the snap would then change the value again on every frame.
    /// </summary>
    private static float GetSizeFromStoredValue(DimensionUnitType units, float storedValue, float signedDraggedSize, float addedBySnap) =>
        units switch
        {
            DimensionUnitType.Absolute => storedValue,
            DimensionUnitType.AbsoluteMultipliedByFontScale => storedValue * GraphicalUiElement.GlobalFontScale,
            _ => Math.Abs(signedDraggedSize) + addedBySnap,
        };

    private HorizontalAlignment GetCurrentXOrigin(InstanceSave? instanceSave)
    {
        object? xOriginAsObject = Context.ElementCommands.GetCurrentValueForVariable("XOrigin", instanceSave);
        return xOriginAsObject != null ? (HorizontalAlignment)xOriginAsObject : HorizontalAlignment.Left;
    }

    private VerticalAlignment GetCurrentYOrigin(InstanceSave? instanceSave)
    {
        object? yOriginAsObject = Context.ElementCommands.GetCurrentValueForVariable("YOrigin", instanceSave);
        return yOriginAsObject != null ? (VerticalAlignment)yOriginAsObject : VerticalAlignment.Top;
    }

    /// <summary>
    /// Computes the delta to apply to one axis's position and size for resize grid-snap. Unlike
    /// rounding Width/Height in isolation (which only lands the dragged edge on-grid when the
    /// opposite/anchor edge already happens to be grid-aligned) or independently grid-snapping X/Y
    /// (which fights with the size snap for the shared edge and drifts frame to frame - reported as
    /// "grab the top handle... the bottom doesn't stay fixed, it snaps around"), this resolves both
    /// edges together from a single source of truth: the anchor edge's position AT GRAB TIME
    /// (<paramref name="grabStartPositionAxis"/>/<paramref name="grabStartSizeAxis"/> combined via
    /// <paramref name="originRatio"/>), which is frame-invariant by construction - re-deriving it
    /// from "live" state each tick is exactly what let it drift. Only the dragged edge (identified by
    /// <paramref name="sizeMultiplier"/>'s sign - negative means Left/Top, positive means Right/
    /// Bottom, zero means this axis isn't resized this gesture) is snapped, from its true (never-
    /// snapped) position - anchor +/- the true, unsnapped size (<paramref name="grabStartSizeAxis"/> +
    /// <paramref name="trueSizeOffsetSinceGrabAxis"/>; see the "movement fights you" explanation on
    /// <see cref="MoveInputHandler.GetDifferenceToGrid"/>). Position and size are then both derived
    /// from the same resolved pair of edges via <paramref name="originRatio"/> (0 = Left/Top origin,
    /// .5 = Center, 1 = Right/Bottom), so a Center-origin object's X/Y (which tracks neither edge
    /// alone) comes out correct too. Axes where either the position or size units aren't pixel-based
    /// are left untouched. <paramref name="liveSizeAxis"/> is the size on the canvas, and
    /// <paramref name="sizeFromStoredValueAxis"/> the size the stored value stands for
    /// (<see cref="GetSizeFromStoredValue"/>), which the size difference is measured from. Positions, and the position
    /// difference, are positive to the right and down (<see cref="ParentRotationExtensions.GetPositionDirection"/>).
    /// </summary>
    internal static void GetDifferenceToGridForResizeAxis(float gridSize,
        float grabStartPositionAxis, float grabStartSizeAxis, float trueSizeOffsetSinceGrabAxis,
        float sizeMultiplier, float originRatio,
        bool positionIsPixelBased, bool sizeIsPixelBased,
        float liveAbsoluteMin, float livePositionAxis, float liveSizeAxis, float sizeFromStoredValueAxis,
        out float differenceToGridPosition, out float differenceToGridSize)
    {
        differenceToGridPosition = 0;
        differenceToGridSize = 0;

        if (sizeMultiplier == 0 || !positionIsPixelBased || !sizeIsPixelBased)
        {
            return;
        }

        // Always exact: AbsoluteMin (AbsoluteLeft/Top) is, by definition, the parent offset plus
        // the local min edge (position minus the origin's share of the size) - solving for the
        // parent offset here means the drag's own past snap corrections (baked into the live
        // position/size) cancel out exactly, regardless of how they drifted.
        float parentOffset = liveAbsoluteMin - (livePositionAxis - originRatio * liveSizeAxis);

        GetAnchorAndDraggedLocal(grabStartPositionAxis, grabStartSizeAxis, trueSizeOffsetSinceGrabAxis,
            sizeMultiplier, originRatio, out float anchorLocal, out float trueDraggedLocal);

        float snappedDraggedWorld = GridSnapper.SnapRound(parentOffset + trueDraggedLocal, gridSize);
        float snappedDraggedLocal = snappedDraggedWorld - parentOffset;

        ResolveEdgesToPositionAndSize(anchorLocal, snappedDraggedLocal, originRatio,
            out float newPositionLocal, out float newSize);

        differenceToGridPosition = newPositionLocal - livePositionAxis;
        differenceToGridSize = newSize - sizeFromStoredValueAxis;
    }

    /// <summary>
    /// Resolves the raw (non-grid-snapped) per-axis position/size delta for THIS tick of a resize
    /// drag, allowing the dragged edge to cross the anchor edge instead of clamping Width/Height at
    /// 0. See <see cref="GetAnchorAndDraggedLocal"/> and <see cref="ResolveEdgesToPositionAndSize"/> -
    /// this is the same anchor/dragged-edge resolution <see cref="GetDifferenceToGridForResizeAxis"/>
    /// uses, minus the grid-snap rounding step, so both paths flip identically (#4385).
    ///
    /// The delta is computed ENTIRELY from grab-time state (<paramref name="trueSizeOffsetBeforeAxis"/>
    /// and <paramref name="trueSizeOffsetAfterAxis"/> - the accumulated true size offset immediately
    /// before and after this tick) rather than by diffing against the live representation's current
    /// X/Y. The live X/Y can't be used as the "before" reference for a rotated object: on a rotated
    /// object the position delta this method returns gets rotated before being applied (see
    /// ApplySizeChangeForInstance), so the STORED X/Y no longer represents the same local,
    /// pre-rotation frame that grabStartPositionAxis (and this method's own math) is expressed in
    /// once even one prior tick has written a rotated delta into it. Resolving "before" and "after"
    /// from the same grab-time-relative accumulator and diffing those keeps every tick in the local
    /// frame, so per-tick deltas sum to the same result as one big tick regardless of rotation
    /// (confirmed by ResizeInputHandlerFlipRotationTests's multi-tick case, which drifted under the
    /// live-X/Y-diffing approach this replaced).
    /// </summary>
    internal static void ResolveResizeAxis(
        float grabStartPositionAxis, float grabStartSizeAxis,
        float trueSizeOffsetBeforeAxis, float trueSizeOffsetAfterAxis,
        float sizeMultiplier, float originRatio,
        out float positionDelta, out float sizeDelta)
    {
        positionDelta = 0;
        sizeDelta = 0;

        if (sizeMultiplier == 0)
        {
            return;
        }

        GetAnchorAndDraggedLocal(grabStartPositionAxis, grabStartSizeAxis, trueSizeOffsetBeforeAxis,
            sizeMultiplier, originRatio, out float anchorLocal, out float oldDraggedLocal);
        ResolveEdgesToPositionAndSize(anchorLocal, oldDraggedLocal, originRatio,
            out float oldPositionLocal, out float oldSizeLocal);

        GetAnchorAndDraggedLocal(grabStartPositionAxis, grabStartSizeAxis, trueSizeOffsetAfterAxis,
            sizeMultiplier, originRatio, out anchorLocal, out float newDraggedLocal);
        ResolveEdgesToPositionAndSize(anchorLocal, newDraggedLocal, originRatio,
            out float newPositionLocal, out float newSizeLocal);

        positionDelta = newPositionLocal - oldPositionLocal;
        sizeDelta = newSizeLocal - oldSizeLocal;
    }

    /// <summary>
    /// Center-anchored counterpart to <see cref="ResolveResizeAxis"/> (#4390). Resize From Center
    /// grows/shrinks symmetrically around a fixed CENTER point rather than a fixed edge, so the
    /// anchor-edge/dragged-edge Math.Min/Max approach doesn't apply - there is no "other" edge to
    /// flip against. Flip here is simpler: Width/Height is the absolute value of the true (signed,
    /// never-clamped) size accumulated since grab, and position is re-derived each tick from the
    /// grab-time CENTER (itself invariant - it never moves) and the new size, so the center never
    /// drifts even as the size crosses zero and grows again in the "flipped" direction.
    /// </summary>
    internal static void ResolveResizeAxisFromCenter(
        float grabStartPositionAxis, float grabStartSizeAxis,
        float trueSizeOffsetBeforeAxis, float trueSizeOffsetAfterAxis,
        float originRatio,
        out float positionDelta, out float sizeDelta)
    {
        float oldSizeLocal = Math.Abs(grabStartSizeAxis + trueSizeOffsetBeforeAxis);
        float newSizeLocal = Math.Abs(grabStartSizeAxis + trueSizeOffsetAfterAxis);

        float centerAxis = grabStartPositionAxis + (0.5f - originRatio) * grabStartSizeAxis;

        float oldPositionLocal = centerAxis - (0.5f - originRatio) * oldSizeLocal;
        float newPositionLocal = centerAxis - (0.5f - originRatio) * newSizeLocal;

        positionDelta = newPositionLocal - oldPositionLocal;
        sizeDelta = newSizeLocal - oldSizeLocal;
    }

    /// <summary>
    /// Computes the grab-time ANCHOR edge (the edge opposite the one being dragged - invariant for
    /// the whole gesture) and the DRAGGED edge's raw, never-clamped local position (anchor plus or
    /// minus the true, unclamped size accumulated since grab). The dragged edge is free to cross
    /// past the anchor; see <see cref="ResolveEdgesToPositionAndSize"/> for how that's turned into
    /// a flip instead of a negative size.
    /// </summary>
    private static void GetAnchorAndDraggedLocal(
        float grabStartPositionAxis, float grabStartSizeAxis, float trueSizeOffsetSinceGrabAxis,
        float sizeMultiplier, float originRatio,
        out float anchorLocal, out float draggedLocal)
    {
        float grabStartMinLocal = grabStartPositionAxis - originRatio * grabStartSizeAxis;
        float grabStartMaxLocal = grabStartMinLocal + grabStartSizeAxis;

        bool draggedIsMin = sizeMultiplier < 0;
        anchorLocal = draggedIsMin ? grabStartMaxLocal : grabStartMinLocal;

        float trueSize = grabStartSizeAxis + trueSizeOffsetSinceGrabAxis;
        draggedLocal = draggedIsMin ? anchorLocal - trueSize : anchorLocal + trueSize;
    }

    /// <summary>
    /// Resolves the final local position/size from an anchor edge and a dragged edge. Taking
    /// Math.Min/Max of the two (rather than assuming the dragged edge is always the min or always
    /// the max) is what makes crossing the anchor "just work" as a flip: once the dragged edge
    /// passes the anchor, it naturally becomes the new min (or max) and the anchor becomes the
    /// other - Width/Height (their difference) can never go negative.
    /// </summary>
    private static void ResolveEdgesToPositionAndSize(
        float anchorLocal, float draggedLocal, float originRatio,
        out float newPositionLocal, out float newSizeLocal)
    {
        float newMinLocal = Math.Min(anchorLocal, draggedLocal);
        float newMaxLocal = Math.Max(anchorLocal, draggedLocal);
        newSizeLocal = newMaxLocal - newMinLocal;
        newPositionLocal = newMinLocal + originRatio * newSizeLocal;
    }

    public override void OnSelectionChanged()
    {
        // Visibility and updates are now handled by ResizeHandlesVisual.UpdateToSelection
    }

    private bool ApplySizeChange(float cursorXChange, float cursorYChange)
    {
        bool hasChangeOccurred = false;
        var elementStack = Context.SelectedState.GetTopLevelElementStack();

        if (Context.SelectionManager.HasSelection &&
            Context.SelectedState.SelectedInstances.Count() == 0)
        {
            // That means we have the entire component selected
            hasChangeOccurred |= ApplySizeChangeForInstance(
                cursorXChange, cursorYChange, instanceSave: null, elementStack: elementStack);
        }

        foreach (InstanceSave save in Context.SelectedState.SelectedInstances)
        {
            if (save.Locked || _carriedAtPush.ContainsKey(save))
            {
                continue;
            }

            hasChangeOccurred |= ApplySizeChangeForInstance(
                cursorXChange, cursorYChange, instanceSave: save, elementStack: elementStack);
        }

        return hasChangeOccurred;
    }

    #region Instances inside another selected instance

    /// <summary>An object's top left corner, size and rotation on the canvas.</summary>
    private readonly record struct CanvasBox(Vector2 TopLeft, Vector2 Size, float Radians)
    {
        public static CanvasBox Of(GraphicalUiElement visual) => new CanvasBox(
            new Vector2(visual.GetAbsoluteLeft(), visual.GetAbsoluteTop()),
            new Vector2(visual.AbsoluteWidth, visual.AbsoluteHeight),
            MathHelper.ToRadians(visual.GetAbsoluteRotation()));

        /// <summary>The canvas position of a point given as a ratio of the width and height.</summary>
        public Vector2 GetPoint(float ratioX, float ratioY) => TopLeft + Rotate(new Vector2(ratioX, ratioY) * Size, Radians);
    }

    // Counterclockwise, with Y down.
    private static Vector2 Rotate(Vector2 vector, float radians)
    {
        vector.Y *= -1;
        MathFunctions.RotateVector(ref vector, radians);
        vector.Y *= -1;
        return vector;
    }

    /// <summary>One drag frame of an instance that is inside another selected one.</summary>
    private readonly record struct CarriedResize(InstanceSave Instance, GraphicalUiElement Visual, Vector2 SizeBefore,
        float WidthMultiplier, float HeightMultiplier, Vector2 OffsetBefore, Vector2 OffsetAfter, bool FollowsWidth, bool FollowsHeight);

    private bool HasSelectedParent(GraphicalUiElement visual)
    {
        for (GraphicalUiElement? parent = visual.Parent as GraphicalUiElement; parent != null; parent = parent.Parent as GraphicalUiElement)
        {
            if (parent.Tag is InstanceSave { Locked: false } instance && Context.SelectedState.SelectedInstances.Contains(instance))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Works out this frame's share of the drag for every carried instance, parents before their children.</summary>
    private List<CarriedResize> StartCarriedResizes(float cursorXChange, float cursorYChange)
    {
        List<CarriedResize> toReturn = new List<CarriedResize>();
        List<ElementWithState> elementStack = Context.SelectedState.GetTopLevelElementStack();
        foreach (InstanceSave instance in _carriedAtPush.Keys)
        {
            if (Context.WireframeObjectManager.GetRepresentation(instance) is not { } visual)
            {
                continue;
            }
            GetEditableMultipliers(_sideGrabbed, instance, elementStack, out _, out _, out float widthMultiplier, out float heightMultiplier);
            float xChange = cursorXChange;
            float yChange = cursorYChange;
            AdjustCursorChangeValuesForAxisLockedDrag(ref xChange, ref yChange, instance, elementStack);
            Vector2 offsetBefore = Context.GrabbedState.GetTrueSizeOffset(instance);
            Context.GrabbedState.AccumulateTrueSizeOffset(instance, xChange * widthMultiplier, yChange * heightMultiplier);
            toReturn.Add(new CarriedResize(instance, visual, new Vector2(visual.AbsoluteWidth, visual.AbsoluteHeight),
                widthMultiplier, heightMultiplier, offsetBefore, Context.GrabbedState.GetTrueSizeOffset(instance),
                FollowsParentSize(visual, XOrY.X, elementStack), FollowsParentSize(visual, XOrY.Y, elementStack)));
        }
        return toReturn.OrderBy(resize => GetDepth(resize.Visual)).ToList();
    }

    private static int GetDepth(IRenderableIpso visual) => visual.Parent == null ? 0 : 1 + GetDepth(visual.Parent);

    /// <summary>Whether the object's units already give it its share when the drag resizes its parent.</summary>
    private bool FollowsParentSize(GraphicalUiElement visual, XOrY axis, List<ElementWithState> elementStack)
    {
        DimensionUnitType units = axis == XOrY.X ? visual.WidthUnits : visual.HeightUnits;
        float value = axis == XOrY.X ? visual.Width : visual.Height;
        if (visual.Parent is not GraphicalUiElement parent ||
            !(units is DimensionUnitType.PercentageOfParent or DimensionUnitType.Ratio ||
              (units == DimensionUnitType.RelativeToParent && value == 0)))
        {
            return false;
        }
        if (parent.Tag is InstanceSave { Locked: false } instance && Context.SelectedState.SelectedInstances.Contains(instance))
        {
            GetEditableMultipliers(_sideGrabbed, instance, elementStack, out _, out _, out float widthMultiplier, out float heightMultiplier);
            if ((axis == XOrY.X ? widthMultiplier : heightMultiplier) != 0)
            {
                return true;
            }
        }
        return FollowsParentSize(parent, axis, elementStack);
    }

    /// <summary>
    /// Resizes the carried instances, parents before their children.
    /// </summary>
    private bool ApplyCarriedResizes(List<CarriedResize> carried)
    {
        bool hasChange = false;
        List<(InstanceSave Instance, GraphicalUiElement Visual, Vector2 Size)> sized = new List<(InstanceSave, GraphicalUiElement, Vector2)>();
        foreach (InstanceSave instance in Context.SelectedState.SelectedInstances)
        {
            if (!instance.Locked && !_carriedAtPush.ContainsKey(instance) &&
                Context.WireframeObjectManager.GetRepresentation(instance) is { } visual)
            {
                sized.Add((instance, visual, new Vector2(visual.AbsoluteWidth, visual.AbsoluteHeight)));
            }
        }
        foreach (CarriedResize resize in carried)
        {
            hasChange |= ApplyCarriedResize(resize, sized);
            sized.Add((resize.Instance, resize.Visual, new Vector2(resize.Visual.AbsoluteWidth, resize.Visual.AbsoluteHeight)));
        }
        return hasChange;
    }

    /// <summary>
    /// Gives back to each object sized by its children the size its own share of the drag gave it, which a change inside
    /// it changed again.
    /// </summary>
    private bool RestoreSizesFromChildren(List<(InstanceSave Instance, GraphicalUiElement Visual, Vector2 Size)> sized)
    {
        bool hasChange = false;
        List<ElementWithState> elementStack = Context.SelectedState.GetTopLevelElementStack();
        // Innermost first: each one's size depends on what is inside it.
        for (int i = sized.Count - 1; i >= 0; i--)
        {
            (InstanceSave instance, GraphicalUiElement visual, Vector2 size) = sized[i];
            GetEditableMultipliers(_sideGrabbed, instance, elementStack, out _, out _, out float widthMultiplier, out float heightMultiplier);
            if (widthMultiplier != 0 && IsSizedByChildren(visual.WidthUnits))
            {
                hasChange |= ModifyCarried(instance, "Width", size.X - visual.AbsoluteWidth);
            }
            if (heightMultiplier != 0 && IsSizedByChildren(visual.HeightUnits))
            {
                hasChange |= ModifyCarried(instance, "Height", size.Y - visual.AbsoluteHeight);
            }
        }
        return hasChange;

        static bool IsSizedByChildren(DimensionUnitType units) =>
            units is DimensionUnitType.RelativeToChildren or DimensionUnitType.RelativeToMaxParentOrChildren;
    }

    private bool ModifyCarried(InstanceSave instance, string name, float change)
    {
        // Less than this is float noise from the parent's layout.
        if (Math.Abs(change) < .001f || Context.SelectedState.IsVariableLocked(instance, name))
        {
            return false;
        }
        Context.ElementCommands.ModifyVariable(name, change, instance);
        return true;
    }

    /// <summary>
    /// Gives a carried instance its share of the drag, then puts its edge opposite the handle back where it was on the
    /// canvas at the push, as if it had no selected parent. Its parents already have this frame's size and position.
    /// </summary>
    private bool ApplyCarriedResize(CarriedResize resize, List<(InstanceSave Instance, GraphicalUiElement Visual, Vector2 Size)> parents)
    {
        (InstanceSave instance, GraphicalUiElement visual) = (resize.Instance, resize.Visual);
        CanvasBox atPush = _carriedAtPush[instance];
        bool isFromCenter = Context.HotkeyManager.IsPressedInControl(Context.HotkeyManager.ResizeFromCenter);

        (float anchorRatioX, float anchorRatioNowX, float widthChange) = GetCarriedAxisChange(resize.WidthMultiplier, isFromCenter,
            atPush.TopLeft.X, atPush.Size.X, resize.OffsetBefore.X, resize.OffsetAfter.X, resize.SizeBefore.X, visual.AbsoluteWidth,
            visual.Width, visual.WidthUnits, visual.XUnits.GetIsPixelBased(), atPush.Radians == 0, resize.FollowsWidth);
        // Before the height is read, which can depend on it.
        bool hasChange = ModifyCarried(instance, "Width", widthChange);
        (float anchorRatioY, float anchorRatioNowY, float heightChange) = GetCarriedAxisChange(resize.HeightMultiplier, isFromCenter,
            atPush.TopLeft.Y, atPush.Size.Y, resize.OffsetBefore.Y, resize.OffsetAfter.Y, resize.SizeBefore.Y, visual.AbsoluteHeight,
            visual.Height, visual.HeightUnits, visual.YUnits.GetIsPixelBased(), atPush.Radians == 0, resize.FollowsHeight);

        hasChange |= ModifyCarried(instance, "Height", heightChange);
        // Before the position is read: a parent with a center or far origin moves with its size.
        hasChange |= RestoreSizesFromChildren(parents);
        // In a rotated parent, a change of one axis alone leaves the object in the wrong place until a full layout.
        visual.UpdateLayout();

        // X and Y are in the parent's space.
        Vector2 toAnchor = atPush.GetPoint(anchorRatioX, anchorRatioY) - CanvasBox.Of(visual).GetPoint(anchorRatioNowX, anchorRatioNowY);
        GraphicalUiElement? parent = visual.Parent as GraphicalUiElement;
        toAnchor = Rotate(toAnchor, -MathHelper.ToRadians(parent?.GetAbsoluteRotation() ?? 0));

        // A parent that places its children along an axis keeps doing so.
        ChildrenLayout layout = parent?.ChildrenLayout ?? ChildrenLayout.Regular;
        bool isWrapped = parent?.WrapsChildren == true;
        bool isXFree = layout == ChildrenLayout.Regular || (layout == ChildrenLayout.TopToBottomStack && !isWrapped);
        bool isYFree = layout == ChildrenLayout.Regular || (layout == ChildrenLayout.LeftToRightStack && !isWrapped);
        hasChange |= isXFree && ModifyCarried(instance, "X", toAnchor.X);
        hasChange |= isYFree && ModifyCarried(instance, "Y", toAnchor.Y);
        hasChange |= RestoreSizesFromChildren(parents);
        visual.UpdateLayout();
        return hasChange;
    }

    /// <summary>
    /// For one axis: the edge that stays (0 is left or top, 1 is right or bottom) at the push and now, which differ once
    /// the drag has gone past it, and how much to change the size by.
    /// </summary>
    private (float AnchorRatio, float AnchorRatioNow, float SizeChange) GetCarriedAxisChange(float sizeMultiplier, bool isFromCenter,
        float minAtPush, float sizeAtPush, float offsetBefore, float offsetAfter, float sizeBefore, float sizeNow,
        float storedSize, DimensionUnitType units, bool isPositionInPixels, bool isUnrotated, bool followsParent)
    {
        if (sizeMultiplier == 0)
        {
            return (0, 0, 0);
        }

        float signedSize = sizeAtPush + offsetAfter;
        float anchorRatio = sizeMultiplier < 0 ? 1 : 0;
        if (Context.SnapToGrid && units == DimensionUnitType.Absolute && isPositionInPixels && isUnrotated)
        {
            float direction = sizeMultiplier < 0 ? -1 : 1;
            float anchor = minAtPush + anchorRatio * sizeAtPush;
            signedSize = direction * (GridSnapper.SnapRound(anchor + direction * signedSize, Context.GridSize) - anchor);
        }
        else if (isFromCenter)
        {
            anchorRatio = .5f;
        }

        float sizeChange = followsParent ? 0
            : units == DimensionUnitType.Absolute ? Math.Abs(signedSize) - storedSize
            // The parent may have changed part of the size already.
            : Math.Abs(signedSize) - Math.Abs(sizeAtPush + offsetBefore) - (sizeNow - sizeBefore);
        return (anchorRatio, signedSize < 0 ? 1 - anchorRatio : anchorRatio, sizeChange);
    }

    #endregion

    private bool ApplySizeChangeForInstance(
        float cursorXChange,
        float cursorYChange,
        InstanceSave? instanceSave,
        List<ElementWithState> elementStack)
    {
        GetEditableMultipliers(_sideGrabbed, instanceSave, elementStack,
            out float changeXMultiplier, out float changeYMultiplier,
            out float widthMultiplier, out float heightMultiplier);

        AdjustCursorChangeValuesForAxisLockedDrag(
            ref cursorXChange, ref cursorYChange, instanceSave, elementStack);

        bool hasChange = false;

        GraphicalUiElement? representation = null;

        if (instanceSave != null)
        {
            representation = Context.WireframeObjectManager.GetRepresentation(instanceSave);
        }
        else
        {
            representation = Context.WireframeObjectManager.GetRepresentation(elementStack.Last().Element);
        }

        if (representation == null)
        {
            return false;
        }

        // Track the raw, never-clamped size change since grab - unconditionally (not just for
        // Snap To Grid, and toggled unconditionally so no discontinuity appears if the user toggles
        // Snap To Grid mid-drag) - so a resize that overflows past zero can reflect the dragged edge
        // to the opposite side (see ResolveResizeAxis) instead of getting stuck at Width/Height == 0.
        // Captured before AND after this tick's accumulation - ResolveResizeAxis diffs those two
        // grab-time-relative snapshots rather than the live representation, since the live X/Y gets
        // overwritten with a ROTATED delta each tick (see ResolveResizeAxis's own doc comment).
        Vector2 trueSizeOffsetBefore = Context.GrabbedState.GetTrueSizeOffset(instanceSave);
        Context.GrabbedState.AccumulateTrueSizeOffset(instanceSave,
            cursorXChange * widthMultiplier, cursorYChange * heightMultiplier);
        Vector2 trueSizeOffsetAfter = Context.GrabbedState.GetTrueSizeOffset(instanceSave);

        bool isResizeFromCenter = Context.HotkeyManager.IsPressedInControl(Context.HotkeyManager.ResizeFromCenter);

        float xOriginRatio = GetRatioXOverInSelection(representation, GetCurrentXOrigin(instanceSave));
        float yOriginRatio = GetRatioYDownInSelection(representation, GetCurrentYOrigin(instanceSave));

        Vector2 grabStartPosition = instanceSave == null
            ? Context.GrabbedState.ComponentPosition
            : Context.GrabbedState.InstancePositions.TryGetValue(instanceSave, out var grabbedPosition)
                ? new Vector2(grabbedPosition.AbsoluteX, grabbedPosition.AbsoluteY)
                : new Vector2(representation.X, representation.Y);
        Vector2 grabStartSize = instanceSave == null
            ? Context.GrabbedState.ComponentSize
            : Context.GrabbedState.InstanceSizes.TryGetValue(instanceSave, out var grabbedSize)
                ? grabbedSize
                : new Vector2(representation.AbsoluteWidth, representation.AbsoluteHeight);

        float positionDeltaX, sizeDeltaX;
        if (isResizeFromCenter && widthMultiplier != 0)
        {
            ResolveResizeAxisFromCenter(
                grabStartPosition.X, grabStartSize.X,
                trueSizeOffsetBefore.X, trueSizeOffsetAfter.X,
                xOriginRatio,
                out positionDeltaX, out sizeDeltaX);
        }
        else
        {
            ResolveResizeAxis(
                grabStartPosition.X, grabStartSize.X,
                trueSizeOffsetBefore.X, trueSizeOffsetAfter.X,
                widthMultiplier, xOriginRatio,
                out positionDeltaX, out sizeDeltaX);
        }

        float positionDeltaY, sizeDeltaY;
        if (isResizeFromCenter && heightMultiplier != 0)
        {
            ResolveResizeAxisFromCenter(
                grabStartPosition.Y, grabStartSize.Y,
                trueSizeOffsetBefore.Y, trueSizeOffsetAfter.Y,
                yOriginRatio,
                out positionDeltaY, out sizeDeltaY);
        }
        else
        {
            ResolveResizeAxis(
                grabStartPosition.Y, grabStartSize.Y,
                trueSizeOffsetBefore.Y, trueSizeOffsetAfter.Y,
                heightMultiplier, yOriginRatio,
                out positionDeltaY, out sizeDeltaY);
        }

        // Apply position changes
        Vector2 reposition = new Vector2(positionDeltaX, positionDeltaY);
        // invert Y so up is positive
        reposition.Y *= -1;

        float rotation = MathHelper.ToRadians(representation.GetAbsoluteRotation());
        MathFunctions.RotateVector(ref reposition, rotation);
        // flip Y back
        reposition.Y *= -1;

        if (reposition.X != 0)
        {
            hasChange = true;
            if (instanceSave != null)
            {
                Context.ElementCommands.ModifyVariable("X", reposition.X, instanceSave);
            }
            else
            {
                Context.ElementCommands.ModifyVariable("X", reposition.X, elementStack.Last().Element);
            }
        }
        if (reposition.Y != 0)
        {
            hasChange = true;
            if (instanceSave != null)
            {
                Context.ElementCommands.ModifyVariable("Y", reposition.Y, instanceSave);
            }
            else
            {
                Context.ElementCommands.ModifyVariable("Y", reposition.Y, elementStack.Last().Element);
            }
        }

        // Apply size changes
        if (heightMultiplier != 0 && sizeDeltaY != 0)
        {
            hasChange = true;
            if (instanceSave != null)
            {
                Context.ElementCommands.ModifyVariable("Height", sizeDeltaY, instanceSave);
            }
            else
            {
                Context.ElementCommands.ModifyVariable("Height", sizeDeltaY, elementStack.Last().Element);
            }
        }
        if (widthMultiplier != 0 && sizeDeltaX != 0)
        {
            hasChange = true;
            if (instanceSave != null)
            {
                Context.ElementCommands.ModifyVariable("Width", sizeDeltaX, instanceSave);
            }
            else
            {
                Context.ElementCommands.ModifyVariable("Width", sizeDeltaX, elementStack.Last().Element);
            }
        }

        if (Context.SnapToGrid)
        {
            Context.GrabbedState.AccumulateTruePositionOffset(instanceSave, reposition.X, reposition.Y);
        }

        return hasChange;
    }

    /// <summary>
    /// <see cref="CalculateMultipliers"/> with 0 for an axis the drag may not change: resizing moves the position and
    /// the size together, so a lock on either leaves that axis alone.
    /// </summary>
    private void GetEditableMultipliers(
        ResizeSide side,
        InstanceSave? instanceSave,
        List<ElementWithState> elementStack,
        out float changeXMultiplier,
        out float changeYMultiplier,
        out float widthMultiplier,
        out float heightMultiplier)
    {
        CalculateMultipliers(side, instanceSave, elementStack,
            out changeXMultiplier, out changeYMultiplier, out widthMultiplier, out heightMultiplier);

        VariableLocks? locks = Context.SelectedState.GetVariableLocks(instanceSave);
        if ((changeXMultiplier != 0 && (!Context.IsXMovementEnabled || locks?.IsLocked("X") == true)) ||
            (widthMultiplier != 0 && (!Context.IsWidthChangeEnabled || locks?.IsLocked("Width") == true)))
        {
            changeXMultiplier = 0;
            widthMultiplier = 0;
        }
        if ((changeYMultiplier != 0 && (!Context.IsYMovementEnabled || locks?.IsLocked("Y") == true)) ||
            (heightMultiplier != 0 && (!Context.IsHeightChangeEnabled || locks?.IsLocked("Height") == true)))
        {
            changeYMultiplier = 0;
            heightMultiplier = 0;
        }
    }

    private void CalculateMultipliers(
        ResizeSide side,
        InstanceSave? instanceSave,
        List<ElementWithState> elementStack,
        out float changeXMultiplier,
        out float changeYMultiplier,
        out float widthMultiplier,
        out float heightMultiplier)
    {
        changeXMultiplier = 0;
        changeYMultiplier = 0;
        widthMultiplier = 0;
        heightMultiplier = 0;

        var ipso = instanceSave != null
            ? Context.WireframeObjectManager.GetRepresentation(instanceSave, elementStack)
            : Context.SelectedState.SelectedElement is { } selectedElement
                ? Context.WireframeObjectManager.GetRepresentation(selectedElement)
                : null;

        if (ipso == null) return;

        switch (side)
        {
            case ResizeSide.TopLeft:
                changeXMultiplier = GetXMultiplierForLeft(instanceSave, ipso);
                widthMultiplier = -1;
                changeYMultiplier = GetYMultiplierForTop(instanceSave, ipso);
                heightMultiplier = -1;
                break;
            case ResizeSide.Top:
                changeYMultiplier = GetYMultiplierForTop(instanceSave, ipso);
                heightMultiplier = -1;
                break;
            case ResizeSide.TopRight:
                changeXMultiplier = GetXMultiplierForRight(instanceSave, ipso);
                widthMultiplier = 1;
                changeYMultiplier = GetYMultiplierForTop(instanceSave, ipso);
                heightMultiplier = -1;
                break;
            case ResizeSide.Right:
                changeXMultiplier = GetXMultiplierForRight(instanceSave, ipso);
                widthMultiplier = 1;
                break;
            case ResizeSide.BottomRight:
                changeXMultiplier = GetXMultiplierForRight(instanceSave, ipso);
                changeYMultiplier = GetYMultiplierForBottom(instanceSave, ipso);
                widthMultiplier = 1;
                heightMultiplier = 1;
                break;
            case ResizeSide.Bottom:
                heightMultiplier = 1;
                changeYMultiplier = GetYMultiplierForBottom(instanceSave, ipso);
                break;
            case ResizeSide.BottomLeft:
                changeYMultiplier = GetYMultiplierForBottom(instanceSave, ipso);
                changeXMultiplier = GetXMultiplierForLeft(instanceSave, ipso);
                widthMultiplier = -1;
                heightMultiplier = 1;
                break;
            case ResizeSide.Left:
                changeXMultiplier = GetXMultiplierForLeft(instanceSave, ipso);
                widthMultiplier = -1;
                break;
        }

        if (_resizeHandlesVisual.HandlesWidth != 0)
        {
            widthMultiplier *= (((IPositionedSizedObject)ipso).Width / _resizeHandlesVisual.HandlesWidth);
        }

        if (_resizeHandlesVisual.HandlesHeight != 0)
        {
            heightMultiplier *= (((IPositionedSizedObject)ipso).Height / _resizeHandlesVisual.HandlesHeight);
        }

        if (Context.HotkeyManager.IsPressedInControl(Context.HotkeyManager.ResizeFromCenter))
        {
            if (widthMultiplier != 0)
            {
                // user grabbed a corner that can change width, so adjust the x multiplier
                changeXMultiplier = (changeXMultiplier - .5f) * 2;
            }

            if (heightMultiplier != 0)
            {
                changeYMultiplier = (changeYMultiplier - .5f) * 2;
            }

            heightMultiplier *= 2;
            widthMultiplier *= 2;
        }
    }

    private float GetXMultiplierForLeft(InstanceSave? instanceSave, GraphicalUiElement ipso)
    {
        object? xOriginAsObject = Context.ElementCommands.GetCurrentValueForVariable("XOrigin", instanceSave);
        if (xOriginAsObject != null)
        {
            HorizontalAlignment xOrigin = (HorizontalAlignment)xOriginAsObject;
            float ratioOver = GetRatioXOverInSelection(ipso, xOrigin);
            return 1 - ratioOver;
        }
        return 0;
    }

    private float GetYMultiplierForTop(InstanceSave? instanceSave, GraphicalUiElement gue)
    {
        object? yOriginAsObject = Context.ElementCommands.GetCurrentValueForVariable("YOrigin", instanceSave);
        if (yOriginAsObject != null)
        {
            VerticalAlignment yOrigin = (VerticalAlignment)yOriginAsObject;
            float ratioOver = GetRatioYDownInSelection(gue, yOrigin);
            return 1 - ratioOver;
        }
        return 0;
    }

    private float GetYMultiplierForBottom(InstanceSave? instanceSave, GraphicalUiElement ipso)
    {
        object? yOriginAsObject = Context.ElementCommands.GetCurrentValueForVariable("YOrigin", instanceSave);
        if (yOriginAsObject != null)
        {
            VerticalAlignment yOrigin = (VerticalAlignment)yOriginAsObject;
            float ratioOver = GetRatioYDownInSelection(ipso, yOrigin);
            return ratioOver;
        }
        return 0;
    }

    private float GetXMultiplierForRight(InstanceSave? instanceSave, GraphicalUiElement ipso)
    {
        object? xOriginAsObject = Context.ElementCommands.GetCurrentValueForVariable("XOrigin", instanceSave);
        if (xOriginAsObject != null)
        {
            HorizontalAlignment xOrigin = (HorizontalAlignment)xOriginAsObject;
            float ratioOver = GetRatioXOverInSelection(ipso, xOrigin);
            return ratioOver;
        }
        return 0;
    }

    private static float GetRatioXOverInSelection(GraphicalUiElement gue, HorizontalAlignment horizontalAlignment)
    {
        // The layout measures from the opposite edge in a flipped parent.
        if (gue.GetXDirection() < 0)
        {
            horizontalAlignment = horizontalAlignment.Flip();
        }

        if (horizontalAlignment == HorizontalAlignment.Left)
        {
            return 0;
        }
        else if (horizontalAlignment == HorizontalAlignment.Center)
        {
            return .5f;
        }
        else // Right
        {
            return 1;
        }
    }

    private static float GetRatioYDownInSelection(GraphicalUiElement gue, VerticalAlignment verticalAlignment)
    {
        if (verticalAlignment == VerticalAlignment.Top)
        {
            return 0;
        }
        else if (verticalAlignment == VerticalAlignment.TextBaseline)
        {
            // IWrappedText, not the concrete Text (XNALIKE-only, unreachable from this headless
            // assembly): every Text implements IWrappedText, so the runtime match is identical.
            if (gue.RenderableComponent is IWrappedText text && text.Height > 0)
            {
                return 1 - (text.DescenderHeight * text.FontScale / text.Height);
            }
            else
            {
                return 1;
            }
        }
        else if (verticalAlignment == VerticalAlignment.Center)
        {
            return .5f;
        }
        else // Bottom
        {
            return 1;
        }
    }

    private void AdjustCursorChangeValuesForAxisLockedDrag(
        ref float cursorXChange,
        ref float cursorYChange,
        InstanceSave? instanceSave,
        List<ElementWithState> elementStack)
    {
        var isAxisLocked = Context.HotkeyManager.IsPressedInControl(Context.HotkeyManager.LockMovementToAxis);
        if (!isAxisLocked) return;

        bool supportsLockedAxis =
            _sideGrabbed == ResizeSide.TopLeft || _sideGrabbed == ResizeSide.TopRight ||
            _sideGrabbed == ResizeSide.BottomLeft || _sideGrabbed == ResizeSide.BottomRight;

        if (supportsLockedAxis && instanceSave != null)
        {
            IRenderableIpso? ipso = Context.WireframeObjectManager.GetRepresentation(instanceSave, elementStack);
            if (ipso == null) return;

            var cursor = Context.Cursor;
            Context.Camera.ScreenToWorld(cursor.X, cursor.Y, out float cursorX, out float cursorY);

            float top = ipso.GetAbsoluteTop();
            float bottom = ipso.GetAbsoluteBottom();
            float left = ipso.GetAbsoluteLeft();
            float right = ipso.GetAbsoluteRight();

            float absoluteXDifference = 1;
            float absoluteYDifference = 1;

            switch (_sideGrabbed)
            {
                case ResizeSide.BottomRight:
                    absoluteXDifference = Math.Abs(left - cursorX);
                    absoluteYDifference = Math.Abs(top - cursorY);
                    break;
                case ResizeSide.BottomLeft:
                    absoluteXDifference = Math.Abs(right - cursorX);
                    absoluteYDifference = Math.Abs(top - cursorY);
                    break;
                case ResizeSide.TopLeft:
                    absoluteXDifference = Math.Abs(right - cursorX);
                    absoluteYDifference = Math.Abs(bottom - cursorY);
                    break;
                case ResizeSide.TopRight:
                    absoluteXDifference = Math.Abs(left - cursorX);
                    absoluteYDifference = Math.Abs(bottom - cursorY);
                    break;
            }

            float aspectRatio = absoluteXDifference / absoluteYDifference;

            if (aspectRatio > Context.AspectRatioOnGrab)
            {
                float yToUse = 0;
                // We use the X, but adjust the Y
                switch (_sideGrabbed)
                {
                    case ResizeSide.BottomRight:
                        cursorXChange = cursorX - right;
                        yToUse = top + absoluteXDifference / Context.AspectRatioOnGrab;
                        cursorYChange = yToUse - bottom;
                        break;
                    case ResizeSide.BottomLeft:
                        cursorXChange = cursorX - left;
                        yToUse = top + absoluteXDifference / Context.AspectRatioOnGrab;
                        cursorYChange = yToUse - bottom;
                        break;
                    case ResizeSide.TopRight:
                        cursorXChange = cursorX - right;
                        yToUse = bottom - absoluteXDifference / Context.AspectRatioOnGrab;
                        cursorYChange = yToUse - top;
                        break;
                    case ResizeSide.TopLeft:
                        cursorXChange = cursorX - left;
                        yToUse = bottom - absoluteXDifference / Context.AspectRatioOnGrab;
                        cursorYChange = yToUse - top;
                        break;
                }
            }
            else
            {
                float xToUse;
                // We use the Y, but adjust the X
                switch (_sideGrabbed)
                {
                    case ResizeSide.BottomRight:
                        cursorYChange = cursorY - bottom;
                        xToUse = left + absoluteYDifference * Context.AspectRatioOnGrab;
                        cursorXChange = xToUse - right;
                        break;
                    case ResizeSide.BottomLeft:
                        cursorYChange = cursorY - bottom;
                        xToUse = right - absoluteYDifference * Context.AspectRatioOnGrab;
                        cursorXChange = xToUse - left;
                        break;
                    case ResizeSide.TopRight:
                        cursorYChange = cursorY - top;
                        xToUse = left + absoluteYDifference * Context.AspectRatioOnGrab;
                        cursorXChange = xToUse - right;
                        break;
                    case ResizeSide.TopLeft:
                        cursorYChange = cursorY - top;
                        xToUse = right - absoluteYDifference * Context.AspectRatioOnGrab;
                        cursorXChange = xToUse - left;
                        break;
                }
            }
        }
    }
}
