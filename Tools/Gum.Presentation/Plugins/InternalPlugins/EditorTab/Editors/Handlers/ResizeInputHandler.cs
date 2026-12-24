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

    // Where each selected instance was on the canvas at the push.
    private readonly Dictionary<InstanceSave, CanvasBox> _boxesAtPush = new Dictionary<InstanceSave, CanvasBox>();

    // The selected instances inside another selected one.
    private readonly List<InstanceSave> _carried = new List<InstanceSave>();

    // The value at the push of every variable the drag can change.
    private readonly List<(InstanceSave? Instance, string Name, float Value)> _valuesAtPush = new List<(InstanceSave?, string, float)>();

    // Each of several objects' share of the drag, measured at the push so that the sizes on the way make no difference.
    // Empty between drags.
    private readonly Dictionary<object, Vector2> _shares = new Dictionary<object, Vector2>();

    // How much the drag has changed each object's size since the push, before any snap. For the keys, see GetKey.
    private readonly Dictionary<object, Vector2> _sizeOffsets = new Dictionary<object, Vector2>();

    // How much snap to grid has changed each object's size since the push, on top of the drag.
    private readonly Dictionary<object, Vector2> _sizeAddedBySnap = new Dictionary<object, Vector2>();

    // The keys held in the last drag frame, or null before the first one.
    private (bool IsFromCenter, bool KeepsAspectRatio)? _lastKeys;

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
        _boxesAtPush.Clear();
        _carried.Clear();
        _valuesAtPush.Clear();
        _sizeOffsets.Clear();
        _sizeAddedBySnap.Clear();
        _lastKeys = null;
        foreach (InstanceSave instance in Context.SelectedState.SelectedInstances)
        {
            if (!instance.Locked && Context.WireframeObjectManager.GetRepresentation(instance) is { } visual)
            {
                _boxesAtPush[instance] = CanvasBox.Of(visual);
                if (HasSelectedParent(visual))
                {
                    _carried.Add(instance);
                }
            }
        }
        RecordValuesAtPush();
        RecordSharesAtPush();
    }

    private void RecordSharesAtPush()
    {
        _shares.Clear();
        // The handles were last fitted to the canvas as drawn, which may be rounded to whole pixels.
        _resizeHandlesVisual.Update();
        List<ElementWithState> elementStack = Context.SelectedState.GetTopLevelElementStack();
        foreach (InstanceSave instance in Context.SelectedState.SelectedInstances)
        {
            if (GetVisual(instance, elementStack) is { } visual)
            {
                _shares[GetKey(instance)] = GetShare(visual);
            }
        }
    }

    /// <summary>
    /// How much of a drag the object takes: all of it when it is the only one, and otherwise its part of the width and
    /// height the handles go around.
    /// </summary>
    private Vector2 GetShare(IPositionedSizedObject visual) => !AreSeveralSelected ? Vector2.One : new Vector2(
        _resizeHandlesVisual.HandlesWidth != 0 ? visual.Width / _resizeHandlesVisual.HandlesWidth : 1,
        _resizeHandlesVisual.HandlesHeight != 0 ? visual.Height / _resizeHandlesVisual.HandlesHeight : 1);

    private void RecordValuesAtPush()
    {
        if (!Context.SelectedState.SelectedInstances.Any())
        {
            Record(null, "X", "Y", "Width", "Height");
            return;
        }
        foreach (InstanceSave instance in _boxesAtPush.Keys)
        {
            Record(instance, "X", "Y", "Width", "Height");
        }
        // Resizing an object with a Ratio size changes the ratios next to it too.
        foreach (GraphicalUiElement sibling in _boxesAtPush.Keys
            .SelectMany(instance => Context.WireframeObjectManager.GetRepresentation(instance)?.Parent?.Children ?? Enumerable.Empty<IRenderableIpso>())
            .OfType<GraphicalUiElement>().Distinct())
        {
            if (sibling.Tag is InstanceSave instance && !_boxesAtPush.ContainsKey(instance))
            {
                if (sibling.WidthUnits == DimensionUnitType.Ratio)
                {
                    Record(instance, "Width");
                }
                if (sibling.HeightUnits == DimensionUnitType.Ratio)
                {
                    Record(instance, "Height");
                }
            }
        }

        void Record(InstanceSave? instance, params string[] names)
        {
            foreach (string name in names)
            {
                if (Context.ElementCommands.GetCurrentValueForVariable(name, instance) is float value)
                {
                    _valuesAtPush.Add((instance, name, value));
                }
            }
        }
    }

    /// <summary>
    /// Puts the objects back to where they were at the push, so that this frame gives them the whole drag so far the way
    /// the keys held now shape it.
    /// </summary>
    private void StartOver()
    {
        foreach ((InstanceSave? instance, string name, float atPush) in _valuesAtPush)
        {
            if (Context.ElementCommands.GetCurrentValueForVariable(name, instance) is not float value || value == atPush)
            {
                continue;
            }
            if (instance != null)
            {
                Context.ElementCommands.AddToVariable(name, atPush - value, instance);
            }
            else if (Context.SelectedState.SelectedElement is { } element)
            {
                Context.ElementCommands.AddToVariable(name, atPush - value, element);
            }
        }
        foreach (GraphicalUiElement visual in GetSelectedVisuals())
        {
            UpdateLayoutIfTurned(visual);
        }
        _sizeOffsets.Clear();
        _sizeAddedBySnap.Clear();
    }

    // The instance, or this when the element is resized itself.
    private object GetKey(InstanceSave? instance) => instance ?? (object)this;

    protected override void OnDrag()
    {
        if (_sideGrabbed == ResizeSide.None) return;

        float cursorXChange = GetCursorXChange();
        float cursorYChange = GetCursorYChange();

        (bool, bool) keys = (IsResizeFromCenter, IsKeepingAspectRatio);
        bool haveKeysChanged = _lastKeys != null && _lastKeys != keys;
        _lastKeys = keys;

        if (cursorXChange == 0 && cursorYChange == 0 && !haveKeysChanged) return;

        bool isStartingOver = haveKeysChanged && Context.HasChangedAnythingSinceLastPush;
        if (isStartingOver)
        {
            StartOver();
        }

        Context.GrabbedState.AccumulatedXOffset += cursorXChange;
        Context.GrabbedState.AccumulatedYOffset += cursorYChange;

        Matrix3x2 canvasToHandles = ParentRotationExtensions.GetCanvasToTurnedRotation(SelectionBox.GetSharedRotation(GetSelectedVisuals()));
        bool isWidthInPixels = Context.SelectionManager.SelectedGues.Any(item => item.WidthUnits.GetIsPixelBased());
        bool isHeightInPixels = Context.SelectionManager.SelectedGues.Any(item => item.HeightUnits.GetIsPixelBased());
        // Turned handles take part or all of each size from the other canvas axis.
        bool shouldSnapX = (isWidthInPixels && canvasToHandles.M11 != 0) || (isHeightInPixels && canvasToHandles.M12 != 0);
        bool shouldSnapY = (isWidthInPixels && canvasToHandles.M21 != 0) || (isHeightInPixels && canvasToHandles.M22 != 0);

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
        Vector2 change = Vector2.TransformNormal(new Vector2(effectiveXToMoveBy, effectiveYToMoveBy), canvasToHandles);
        List<CarriedResize> carried = StartCarriedResizes(change);
        bool hasChange = ApplySizeChange(change) || isStartingOver;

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
            Context.GuiCommands.RefreshChangedVariableValues();
            MarkAsChanged();
        }
    }

    private bool AreSeveralSelected => Context.SelectedState.SelectedInstances.Skip(1).Any();

    private bool IsResizeFromCenter => Context.HotkeyManager.IsPressedInControl(Context.HotkeyManager.ResizeFromCenter);

    private bool IsKeepingAspectRatio =>
        _sideGrabbed is ResizeSide.TopLeft or ResizeSide.TopRight or ResizeSide.BottomLeft or ResizeSide.BottomRight &&
        Context.HotkeyManager.IsPressedInControl(Context.HotkeyManager.LockMovementToAxis);

    private IEnumerable<GraphicalUiElement> GetSelectedVisuals()
    {
        if (!Context.SelectedState.SelectedInstances.Any())
        {
            return Context.SelectedState.SelectedElement is { } element && Context.WireframeObjectManager.GetRepresentation(element) is { } visual
                ? new[] { visual }
                : Enumerable.Empty<GraphicalUiElement>();
        }
        return Context.SelectedState.SelectedInstances
            .Select(instance => Context.WireframeObjectManager.GetRepresentation(instance))
            .OfType<GraphicalUiElement>();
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
        _shares.Clear();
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
                elementStack);
        }

        foreach (InstanceSave save in Context.SelectedState.SelectedInstances)
        {
            if (save.Locked || _carried.Contains(save))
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

            SnapInstanceToGrid(gue, save, gridSize,
                grabStartPosition, GetGrabStartSize(save, gue),
                elementStack);
        }
    }

    private Vector2 GetGrabStartSize(InstanceSave instance, IRenderableIpso visual) =>
        Context.GrabbedState.InstanceSizes.TryGetValue(instance, out Vector2 grabbedSize)
            ? grabbedSize
            : new Vector2(visual.Width, visual.Height);

    private void SnapInstanceToGrid(GraphicalUiElement? gue, InstanceSave? instanceSave, float gridSize,
        Vector2 grabStartPosition, Vector2 grabStartSize,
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

        // Everything is measured along the object's own axes, where its edges are upright, and turned back at the end.
        Vector2 direction = gue.GetPositionDirection();
        Matrix3x2 toObject = gue.GetCanvasToObjectRotation();
        Matrix3x2 toParent = gue.GetObjectToParentRotation();
        Matrix3x2 parentToObject = GetOpposite(toParent);
        grabStartPosition = Vector2.TransformNormal(grabStartPosition * direction, parentToObject);
        Vector2 livePosition = Vector2.TransformNormal(new Vector2(gue.X, gue.Y) * direction, parentToObject);
        Vector2 liveTopLeft = Vector2.TransformNormal(new Vector2(gue.AbsoluteLeft, gue.AbsoluteTop), toObject);
        (bool isXInPixels, bool isYInPixels) = IsTrueForPositionAlong(toParent, gue.XUnits.GetIsPixelBased(), gue.YUnits.GetIsPixelBased());

        bool isFromCenter = IsResizeFromCenter;
        object key = GetKey(instanceSave);
        _sizeOffsets.TryGetValue(key, out Vector2 trueSizeOffset);
        Vector2? snappedCorner = null;
        if (!IsRightAngle(toObject))
        {
            // The grid is not along the edges, so only a corner, which moves both ways, can be put on it.
            if (widthMultiplier == 0 || heightMultiplier == 0 || !isXInPixels || !isYInPixels ||
                !gue.WidthUnits.GetIsPixelBased() || !gue.HeightUnits.GetIsPixelBased())
            {
                return;
            }
            snappedCorner = SnapToGrid(new Vector2(
                GetDraggedEdge(grabStartPosition.X, grabStartSize.X, trueSizeOffset.X, widthMultiplier, xOriginRatio, isFromCenter,
                    liveTopLeft.X, livePosition.X, gue.AbsoluteWidth),
                GetDraggedEdge(grabStartPosition.Y, grabStartSize.Y, trueSizeOffset.Y, heightMultiplier, yOriginRatio, isFromCenter,
                    liveTopLeft.Y, livePosition.Y, gue.AbsoluteHeight)), toObject, gridSize);
        }

        _sizeAddedBySnap.TryGetValue(key, out Vector2 addedBySnap);

        GetDifferenceToGridForResizeAxis(gridSize,
            grabStartPosition.X, grabStartSize.X, trueSizeOffset.X, widthMultiplier, xOriginRatio,
            isXInPixels, gue.WidthUnits.GetIsPixelBased(),
            liveTopLeft.X, livePosition.X, gue.AbsoluteWidth,
            GetSizeFromStoredValue(gue.WidthUnits, gue.Width, grabStartSize.X + trueSizeOffset.X, addedBySnap.X),
            out float differenceToGridX, out float differenceToGridWidth, snappedCorner?.X, isFromCenter);

        GetDifferenceToGridForResizeAxis(gridSize,
            grabStartPosition.Y, grabStartSize.Y, trueSizeOffset.Y, heightMultiplier, yOriginRatio,
            isYInPixels, gue.HeightUnits.GetIsPixelBased(),
            liveTopLeft.Y, livePosition.Y, gue.AbsoluteHeight,
            GetSizeFromStoredValue(gue.HeightUnits, gue.Height, grabStartSize.Y + trueSizeOffset.Y, addedBySnap.Y),
            out float differenceToGridY, out float differenceToGridHeight, snappedCorner?.Y, isFromCenter);

        Vector2 reposition = Vector2.TransformNormal(new Vector2(differenceToGridX, differenceToGridY), toParent);
        _sizeAddedBySnap[key] = addedBySnap + new Vector2(differenceToGridWidth, differenceToGridHeight);

        if (reposition.X != 0)
        {
            gue.X = Modify("X", reposition.X);
        }
        if (reposition.Y != 0)
        {
            gue.Y = Modify("Y", reposition.Y);
        }
        if (differenceToGridWidth != 0)
        {
            gue.Width = Modify("Width", differenceToGridWidth);
        }
        if (differenceToGridHeight != 0)
        {
            gue.Height = Modify("Height", differenceToGridHeight);
        }
        UpdateLayoutIfTurned(gue);

        float Modify(string name, float difference) => instanceSave != null
            ? Context.ElementCommands.ModifyVariable(name, difference, instanceSave)
            : Context.ElementCommands.ModifyVariable(name, difference, selectedElement);
    }

    /// <summary>
    /// Whether <paramref name="x"/> or <paramref name="y"/>, facts about an object's X and Y, are true for every one of
    /// them that a movement along the object's own horizontal and vertical axis changes.
    /// </summary>
    private static (bool AlongWidth, bool AlongHeight) IsTrueForPositionAlong(Matrix3x2 objectToParent, bool x, bool y) =>
        ((x || objectToParent.M11 == 0) && (y || objectToParent.M12 == 0),
        (x || objectToParent.M21 == 0) && (y || objectToParent.M22 == 0));

    private static bool IsRightAngle(Matrix3x2 rotation) => rotation.M11 == 0 || rotation.M12 == 0;

    private static Matrix3x2 GetOpposite(Matrix3x2 rotation) => new Matrix3x2(rotation.M11, rotation.M21, rotation.M12, rotation.M22, 0, 0);

    /// <summary>Puts a point given along the axes of <paramref name="canvasToObject"/> on the nearest crossing of the canvas grid.</summary>
    private static Vector2 SnapToGrid(Vector2 point, Matrix3x2 canvasToObject, float gridSize)
    {
        Vector2 onCanvas = Vector2.TransformNormal(point, GetOpposite(canvasToObject));
        return Vector2.TransformNormal(
            new Vector2(GridSnapper.SnapRound(onCanvas.X, gridSize), GridSnapper.SnapRound(onCanvas.Y, gridSize)), canvasToObject);
    }

    // Changing one axis alone leaves an object that is turned in the wrong place until a full layout.
    private static void UpdateLayoutIfTurned(GraphicalUiElement visual)
    {
        if (visual.GetAbsoluteRotation() != 0 || visual.Rotation != 0)
        {
            visual.UpdateLayout();
        }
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
    /// <paramref name="snappedDraggedEdge"/> is where the dragged edge goes when the grid is not along this axis. With
    /// <paramref name="isFromCenter"/> the center stays where it was at the grab, so the other edge mirrors the snapped one
    /// and may be off the grid.
    /// </summary>
    internal static void GetDifferenceToGridForResizeAxis(float gridSize,
        float grabStartPositionAxis, float grabStartSizeAxis, float trueSizeOffsetSinceGrabAxis,
        float sizeMultiplier, float originRatio,
        bool positionIsPixelBased, bool sizeIsPixelBased,
        float liveAbsoluteMin, float livePositionAxis, float liveSizeAxis, float sizeFromStoredValueAxis,
        out float differenceToGridPosition, out float differenceToGridSize, float? snappedDraggedEdge = null,
        bool isFromCenter = false)
    {
        differenceToGridPosition = 0;
        differenceToGridSize = 0;

        if (sizeMultiplier == 0 || !positionIsPixelBased || !sizeIsPixelBased)
        {
            return;
        }

        float parentOffset = GetParentOffset(liveAbsoluteMin, livePositionAxis, liveSizeAxis, originRatio);

        GetAnchorAndDraggedLocal(grabStartPositionAxis, grabStartSizeAxis, trueSizeOffsetSinceGrabAxis,
            sizeMultiplier, originRatio, out float anchorLocal, out float trueDraggedLocal, isFromCenter);

        float snappedDraggedWorld = snappedDraggedEdge ?? GridSnapper.SnapRound(parentOffset + trueDraggedLocal, gridSize);
        float snappedDraggedLocal = snappedDraggedWorld - parentOffset;
        if (isFromCenter)
        {
            anchorLocal -= snappedDraggedLocal - trueDraggedLocal;
        }

        ResolveEdgesToPositionAndSize(anchorLocal, snappedDraggedLocal, originRatio,
            out float newPositionLocal, out float newSize);

        differenceToGridPosition = newPositionLocal - livePositionAxis;
        differenceToGridSize = newSize - sizeFromStoredValueAxis;
    }

    // Always exact: AbsoluteMin (AbsoluteLeft/Top) is, by definition, the parent offset plus
    // the local min edge (position minus the origin's share of the size) - solving for the
    // parent offset here means the drag's own past snap corrections (baked into the live
    // position/size) cancel out exactly, regardless of how they drifted.
    private static float GetParentOffset(float liveAbsoluteMin, float livePositionAxis, float liveSizeAxis, float originRatio) =>
        liveAbsoluteMin - (livePositionAxis - originRatio * liveSizeAxis);

    /// <summary>Where the dragged edge is with no snapping, in the space of <paramref name="liveAbsoluteMin"/>.</summary>
    private static float GetDraggedEdge(float grabStartPositionAxis, float grabStartSizeAxis, float trueSizeOffsetSinceGrabAxis,
        float sizeMultiplier, float originRatio, bool isFromCenter, float liveAbsoluteMin, float livePositionAxis, float liveSizeAxis)
    {
        GetAnchorAndDraggedLocal(grabStartPositionAxis, grabStartSizeAxis, trueSizeOffsetSinceGrabAxis,
            sizeMultiplier, originRatio, out _, out float draggedLocal, isFromCenter);
        return GetParentOffset(liveAbsoluteMin, livePositionAxis, liveSizeAxis, originRatio) + draggedLocal;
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
    /// a flip instead of a negative size. With <paramref name="isFromCenter"/> the two edges are the same distance from
    /// the grab-time center.
    /// </summary>
    private static void GetAnchorAndDraggedLocal(
        float grabStartPositionAxis, float grabStartSizeAxis, float trueSizeOffsetSinceGrabAxis,
        float sizeMultiplier, float originRatio,
        out float anchorLocal, out float draggedLocal, bool isFromCenter = false)
    {
        float grabStartMinLocal = grabStartPositionAxis - originRatio * grabStartSizeAxis;
        float grabStartMaxLocal = grabStartMinLocal + grabStartSizeAxis;

        bool draggedIsMin = sizeMultiplier < 0;
        anchorLocal = draggedIsMin ? grabStartMaxLocal : grabStartMinLocal;

        float trueSize = grabStartSizeAxis + trueSizeOffsetSinceGrabAxis;
        draggedLocal = draggedIsMin ? anchorLocal - trueSize : anchorLocal + trueSize;
        if (isFromCenter)
        {
            float shift = (draggedIsMin ? 1 : -1) * trueSizeOffsetSinceGrabAxis / 2;
            anchorLocal += shift;
            draggedLocal += shift;
        }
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

    // The change is along the handles' axes.
    private bool ApplySizeChange(Vector2 change)
    {
        bool hasChangeOccurred = false;
        var elementStack = Context.SelectedState.GetTopLevelElementStack();

        if (Context.SelectionManager.HasSelection &&
            Context.SelectedState.SelectedInstances.Count() == 0)
        {
            // That means we have the entire component selected
            hasChangeOccurred |= ApplySizeChangeForInstance(
                change, instanceSave: null, elementStack: elementStack);
        }

        foreach (InstanceSave save in Context.SelectedState.SelectedInstances)
        {
            if (save.Locked || _carried.Contains(save))
            {
                continue;
            }

            hasChangeOccurred |= ApplySizeChangeForInstance(
                change, instanceSave: save, elementStack: elementStack);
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
    private List<CarriedResize> StartCarriedResizes(Vector2 change)
    {
        List<CarriedResize> toReturn = new List<CarriedResize>();
        List<ElementWithState> elementStack = Context.SelectedState.GetTopLevelElementStack();
        foreach (InstanceSave instance in _carried)
        {
            if (Context.WireframeObjectManager.GetRepresentation(instance) is not { } visual)
            {
                continue;
            }
            GetEditableMultipliers(_sideGrabbed, instance, elementStack, out _, out _, out float widthMultiplier, out float heightMultiplier);
            (Vector2 offsetBefore, Vector2 offsetAfter) = AdvanceSizeOffset(change, instance, visual, widthMultiplier, heightMultiplier, elementStack);
            toReturn.Add(new CarriedResize(instance, visual, new Vector2(visual.AbsoluteWidth, visual.AbsoluteHeight),
                widthMultiplier, heightMultiplier, offsetBefore, offsetAfter,
                FollowsParentSize(visual, XOrY.X, elementStack), FollowsParentSize(visual, XOrY.Y, elementStack)));
        }
        return toReturn.OrderBy(resize => GetDepth(resize.Visual)).ToList();
    }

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
            if (!instance.Locked && !_carried.Contains(instance) &&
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
        CanvasBox atPush = _boxesAtPush[instance];
        bool isFromCenter = IsResizeFromCenter;

        Vector2 signedSize = SnapCarriedSize(resize, atPush, isFromCenter);
        (float anchorRatioX, float anchorRatioNowX, float widthChange) = GetCarriedAxisChange(resize.WidthMultiplier,
            isFromCenter, signedSize.X, atPush.Size.X, resize.OffsetBefore.X, resize.SizeBefore.X, visual.AbsoluteWidth,
            visual.Width, visual.WidthUnits, resize.FollowsWidth);
        // Before the height is read, which can depend on it.
        bool hasChange = ModifyCarried(instance, "Width", widthChange);
        (float anchorRatioY, float anchorRatioNowY, float heightChange) = GetCarriedAxisChange(resize.HeightMultiplier,
            isFromCenter, signedSize.Y, atPush.Size.Y, resize.OffsetBefore.Y, resize.SizeBefore.Y, visual.AbsoluteHeight,
            visual.Height, visual.HeightUnits, resize.FollowsHeight);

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
    /// The size the drag has given a carried instance, negative past zero, with its dragged edges on the grid when snap to
    /// grid is on and its units allow it.
    /// </summary>
    private Vector2 SnapCarriedSize(CarriedResize resize, CanvasBox atPush, bool isFromCenter)
    {
        GraphicalUiElement visual = resize.Visual;
        Vector2 signedSize = atPush.Size + resize.OffsetAfter;
        (bool isXInPixels, bool isYInPixels) = IsTrueForPositionAlong(
            visual.GetObjectToParentRotation(), visual.XUnits.GetIsPixelBased(), visual.YUnits.GetIsPixelBased());
        bool isWidthSnapped = Context.SnapToGrid && resize.WidthMultiplier != 0 && visual.WidthUnits == DimensionUnitType.Absolute && isXInPixels;
        bool isHeightSnapped = Context.SnapToGrid && resize.HeightMultiplier != 0 && visual.HeightUnits == DimensionUnitType.Absolute && isYInPixels;

        Matrix3x2 toObject = Matrix3x2.CreateRotation(atPush.Radians);
        if (!IsRightAngle(toObject))
        {
            isWidthSnapped = isHeightSnapped = isWidthSnapped && isHeightSnapped;
        }

        Vector2 direction = new Vector2(resize.WidthMultiplier < 0 ? -1 : 1, resize.HeightMultiplier < 0 ? -1 : 1);
        // The part of the size between the point that stays and the dragged edge.
        float share = isFromCenter ? .5f : 1;
        Vector2 anchor = Vector2.TransformNormal(atPush.TopLeft, toObject) + atPush.Size *
            new Vector2(GetAnchorRatio(resize.WidthMultiplier, isFromCenter), GetAnchorRatio(resize.HeightMultiplier, isFromCenter));
        Vector2 snapped = direction * (SnapToGrid(anchor + direction * signedSize * share, toObject, Context.GridSize) - anchor) / share;
        return new Vector2(isWidthSnapped ? snapped.X : signedSize.X, isHeightSnapped ? snapped.Y : signedSize.Y);
    }

    private static float GetAnchorRatio(float sizeMultiplier, bool isFromCenter) => isFromCenter ? .5f : sizeMultiplier < 0 ? 1 : 0;

    /// <summary>
    /// For one axis: the edge that stays (0 is left or top, 1 is right or bottom) at the push and now, which differ once
    /// the drag has gone past it, and how much to change the size by.
    /// </summary>
    private static (float AnchorRatio, float AnchorRatioNow, float SizeChange) GetCarriedAxisChange(float sizeMultiplier, bool isFromCenter,
        float signedSize, float sizeAtPush, float offsetBefore, float sizeBefore, float sizeNow,
        float storedSize, DimensionUnitType units, bool followsParent)
    {
        if (sizeMultiplier == 0)
        {
            return (0, 0, 0);
        }

        float anchorRatio = GetAnchorRatio(sizeMultiplier, isFromCenter);
        float sizeChange = followsParent ? 0
            : units == DimensionUnitType.Absolute ? Math.Abs(signedSize) - storedSize
            // The parent may have changed part of the size already.
            : Math.Abs(signedSize) - Math.Abs(sizeAtPush + offsetBefore) - (sizeNow - sizeBefore);
        return (anchorRatio, signedSize < 0 ? 1 - anchorRatio : anchorRatio, sizeChange);
    }

    #endregion

    private bool ApplySizeChangeForInstance(
        Vector2 change,
        InstanceSave? instanceSave,
        List<ElementWithState> elementStack)
    {
        GetEditableMultipliers(_sideGrabbed, instanceSave, elementStack,
            out _, out _, out float widthMultiplier, out float heightMultiplier);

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

        (Vector2 trueSizeOffsetBefore, Vector2 trueSizeOffsetAfter) =
            AdvanceSizeOffset(change, instanceSave, representation, widthMultiplier, heightMultiplier, elementStack);

        bool isResizeFromCenter = IsResizeFromCenter;

        float xOriginRatio = GetRatioXOverInSelection(representation, GetCurrentXOrigin(instanceSave));
        float yOriginRatio = GetRatioYDownInSelection(representation, GetCurrentYOrigin(instanceSave));

        Vector2 grabStartPosition = instanceSave == null
            ? Context.GrabbedState.ComponentPosition
            : Context.GrabbedState.InstancePositions.TryGetValue(instanceSave, out var grabbedPosition)
                ? new Vector2(grabbedPosition.AbsoluteX, grabbedPosition.AbsoluteY)
                : new Vector2(representation.X, representation.Y);
        Vector2 grabStartSize = instanceSave == null
            ? Context.GrabbedState.ComponentSize
            : GetGrabStartSize(instanceSave, representation);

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

        // Apply position changes. X and Y are along the parent's axes.
        Vector2 reposition = Vector2.TransformNormal(new Vector2(positionDeltaX, positionDeltaY), representation.GetObjectToParentRotation());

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

        if (hasChange)
        {
            UpdateLayoutIfTurned(representation);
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
        (bool canMoveAlongWidth, bool canMoveAlongHeight) = IsTrueForPositionAlong(
            GetVisual(instanceSave, elementStack)?.GetObjectToParentRotation() ?? Matrix3x2.Identity,
            Context.IsXMovementEnabled && locks?.IsLocked("X") != true, Context.IsYMovementEnabled && locks?.IsLocked("Y") != true);
        if ((changeXMultiplier != 0 && !canMoveAlongWidth) ||
            (widthMultiplier != 0 && (!Context.IsWidthChangeEnabled || locks?.IsLocked("Width") == true)))
        {
            changeXMultiplier = 0;
            widthMultiplier = 0;
        }
        if ((changeYMultiplier != 0 && !canMoveAlongHeight) ||
            (heightMultiplier != 0 && (!Context.IsHeightChangeEnabled || locks?.IsLocked("Height") == true)))
        {
            changeYMultiplier = 0;
            heightMultiplier = 0;
        }
    }

    // The selected element's when there is no instance.
    private GraphicalUiElement? GetVisual(InstanceSave? instance, List<ElementWithState> elementStack) => instance != null
        ? Context.WireframeObjectManager.GetRepresentation(instance, elementStack)
        : Context.SelectedState.SelectedElement is { } selectedElement
            ? Context.WireframeObjectManager.GetRepresentation(selectedElement)
            : null;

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

        GraphicalUiElement? ipso = GetVisual(instanceSave, elementStack);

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

        Vector2 share = _shares.TryGetValue(GetKey(instanceSave), out Vector2 atPush) ? atPush : GetShare(ipso);
        widthMultiplier *= share.X;
        heightMultiplier *= share.Y;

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

    /// <summary>
    /// Adds this frame's cursor movement to the object's drag, and returns the change of its size since the push, never
    /// clamped, as of the last frame and now. The one now comes from the whole drag and the keys held now alone, so it is
    /// the same whatever was held earlier.
    /// </summary>
    private (Vector2 Before, Vector2 After) AdvanceSizeOffset(Vector2 change, InstanceSave? instance, GraphicalUiElement visual,
        float widthMultiplier, float heightMultiplier, List<ElementWithState> elementStack)
    {
        // Without the locks, which can depend on the keys.
        CalculateMultipliers(_sideGrabbed, instance, elementStack, out _, out _, out float dragWidthMultiplier, out float dragHeightMultiplier);
        Context.GrabbedState.AccumulateTrueSizeOffset(instance, change.X * dragWidthMultiplier, change.Y * dragHeightMultiplier);

        Vector2 after = Context.GrabbedState.GetTrueSizeOffset(instance) * (IsResizeFromCenter ? 2 : 1);
        if (IsKeepingAspectRatio && instance != null && _boxesAtPush.TryGetValue(instance, out CanvasBox atPush) &&
            atPush.Size.X != 0 && atPush.Size.Y != 0)
        {
            // The cursor is at the corner of the box around several objects, not at a corner of each one.
            Vector2 dragged = AreSeveralSelected ? atPush.Size + after : GetSizeToCursor(atPush, visual.GetCanvasToObjectRotation());
            after = GrowToAspectRatio(dragged, atPush.Size.X / atPush.Size.Y) - atPush.Size;
        }
        after = new Vector2(widthMultiplier == 0 ? 0 : after.X, heightMultiplier == 0 ? 0 : after.Y);

        object key = GetKey(instance);
        _sizeOffsets.TryGetValue(key, out Vector2 before);
        _sizeOffsets[key] = after;
        return (before, after);
    }

    /// <summary>
    /// The size, negative past the point that stays, that puts both dragged edges on the cursor.
    /// </summary>
    private Vector2 GetSizeToCursor(CanvasBox atPush, Matrix3x2 canvasToObject)
    {
        Context.Camera.ScreenToWorld(Context.Cursor.X, Context.Cursor.Y, out float cursorX, out float cursorY);
        bool isFromCenter = IsResizeFromCenter;
        Vector2 direction = new Vector2(
            _sideGrabbed is ResizeSide.TopLeft or ResizeSide.BottomLeft ? -1 : 1,
            _sideGrabbed is ResizeSide.TopLeft or ResizeSide.TopRight ? -1 : 1);
        Vector2 anchor = Vector2.TransformNormal(atPush.TopLeft, canvasToObject) +
            atPush.Size * new Vector2(GetAnchorRatio(direction.X, isFromCenter), GetAnchorRatio(direction.Y, isFromCenter));
        return (Vector2.TransformNormal(new Vector2(cursorX, cursorY), canvasToObject) - anchor) * direction * (isFromCenter ? 2 : 1);
    }

    /// <summary>
    /// Grows the width or the height of <paramref name="signedSize"/> to give it the ratio, keeping both signs.
    /// </summary>
    private static Vector2 GrowToAspectRatio(Vector2 signedSize, float ratio)
    {
        Vector2 size = Vector2.Abs(signedSize);
        size = size.X / size.Y > ratio ? new Vector2(size.X, size.X / ratio) : new Vector2(size.Y * ratio, size.Y);
        return new Vector2(signedSize.X < 0 ? -size.X : size.X, signedSize.Y < 0 ? -size.Y : size.Y);
    }
}
