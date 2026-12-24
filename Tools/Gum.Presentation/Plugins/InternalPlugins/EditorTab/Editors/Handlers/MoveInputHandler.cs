using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Input;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ToolCommands;
using Gum.ToolStates;
using RenderingLibrary;

namespace Gum.Wireframe.Editors.Handlers;

/// <summary>
/// Handles moving (dragging) the selected object(s) by their body.
/// </summary>
public class MoveInputHandler : InputHandlerBase
{
    private bool _hasGrabbed = false;

    // Movement since the push as if no axis were locked, and the part of it applied to the
    // selection since each axis was last held at its grab position.
    private Vector2 _unlockedMovement;
    private Vector2 _appliedMovement;

    // Where each selected instance was on the canvas at the push.
    private readonly Dictionary<InstanceSave, Vector2> _canvasPositionsAtPush;

    public override int Priority => 80; // Lower than resize/rotation

    public MoveInputHandler(EditorContext context) : base(context)
    {
        _canvasPositionsAtPush = new Dictionary<InstanceSave, Vector2>();
    }

    public override bool HasCursorOver(float worldX, float worldY)
    {
        return Context.SelectionManager.IsOverBody;
    }

    public override GumCursorKind? GetCursorToShow(float worldX, float worldY)
    {
        if (Context.SelectionManager.IsOverBody)
        {
            bool canX = IsMovementEnabledAlong(XOrY.X);
            bool canY = IsMovementEnabledAlong(XOrY.Y);

            if (canX && canY) return GumCursorKind.SizeAll;
            if (canX) return GumCursorKind.SizeWE;
            if (canY) return GumCursorKind.SizeNS;
            return null;
        }
        return null;
    }

    public override bool HandlePush(float worldX, float worldY)
    {
        // The multi-select key (Shift) is also the axis-lock key. On the body of an object that
        // is already selected it starts an axis-locked move; anywhere else the push is left to
        // the rectangle selector, which adds to the selection.
        if (Context.HotkeyManager.IsPressedInControl(Context.HotkeyManager.MultiSelect) &&
            !Context.SelectionManager.IsOverSelectedBody)
        {
            return false;
        }
        return base.HandlePush(worldX, worldY);
    }

    protected override void OnPush(float worldX, float worldY)
    {
        _hasGrabbed = Context.SelectionManager.HasSelection;
        _unlockedMovement = Vector2.Zero;
        _appliedMovement = Vector2.Zero;
        _canvasPositionsAtPush.Clear();

        if (_hasGrabbed)
        {
            Context.UpdateAspectRatioForGrabbedIpso();
            foreach (InstanceSave instance in Context.SelectedState.SelectedInstances)
            {
                if (Context.WireframeObjectManager.GetRepresentation(instance) is { } gue)
                {
                    _canvasPositionsAtPush[instance] = new Vector2(gue.AbsoluteX, gue.AbsoluteY);
                }
            }
        }
    }

    protected override void OnDrag()
    {
        if (!_hasGrabbed || !Context.SelectionManager.IsOverBody) return;

        ApplyCursorMovement();
    }

    protected override void OnRelease()
    {
        if (Context.HasChangedAnythingSinceLastPush)
        {
            // Drag frames already hold the axis, but the dominant axis can change after the last
            // one, for example when the cursor leaves the body.
            if (GetAxisHeldAtGrab() is { } axisHeldAtGrab && ReturnAxisToGrabPosition(axisHeldAtGrab))
            {
                Context.GuiCommands.RefreshVariables();
            }

            RoundSelectionToUnitValues(isMove: true);

            // The canvas edit and the move in the other elements are one undo step.
            using IDisposable undoLock = Context.UndoManager.RequestLock();
            using IDisposable saveBatch = Context.FileCommands.BeginAutoSaveBatch();
            MoveInstancesOffCanvas();
            SelectionEditLog.WriteMove("edit.drag", Context.SelectedState, Context.ElementCommands);
            Context.DoEndOfSettingValuesLogic();
        }

        _hasGrabbed = false;
    }

    /// <summary>
    /// Moves the selected instances of elements the canvas does not show by the drag's whole movement, each
    /// in its own element. During the drag only what is on the canvas moves.
    /// </summary>
    private void MoveInstancesOffCanvas()
    {
        List<InstanceSave> instances = Context.SelectedState.GetSelectedInstancesOffCanvas();
        if (instances.Count == 0)
        {
            return;
        }

        Dictionary<ElementSave, StateSave> statesBefore = instances
            .Select(instance => instance.ParentContainer!)
            .Distinct()
            .Where(element => element.DefaultState != null)
            .ToDictionary(element => element, element => element.GetDefaultStateOrThrow().Clone());

        if (Context.SnapToGrid)
        {
            using OffCanvasElements unmoved = new OffCanvasElements(Context.PluginManager);
            foreach (GraphicalUiElement gue in instances.Select(unmoved.GetRepresentation).OfType<GraphicalUiElement>())
            {
                Context.GrabbedState.InstancePositions[(InstanceSave)gue.Tag!] =
                    new StateAndAbsoluteVector2 { AbsoluteX = gue.X, AbsoluteY = gue.Y };
            }
            Vector2 movement = Context.GrabbedState.TrueComponentPositionOffset;
            foreach (InstanceSave instance in instances)
            {
                AccumulateTrueOffset(instance, movement.X, movement.Y);
            }
        }

        XOrY? heldAxis = GetAxisHeldAtGrab();
        Context.ElementCommands.MoveSelectedInstancesOffCanvasBy(
            heldAxis == XOrY.X ? 0 : _unlockedMovement.X,
            heldAxis == XOrY.Y ? 0 : _unlockedMovement.Y);

        if (Context.SnapToGrid || Context.RestrictToUnitValues)
        {
            using IDisposable unsnapped = Context.WireframeObjectManager.LayoutWithoutSnapping();
            using OffCanvasElements offCanvas = new OffCanvasElements(Context.PluginManager);
            List<GraphicalUiElement> gues = instances.Select(offCanvas.GetRepresentation).OfType<GraphicalUiElement>().ToList();
            if (Context.SnapToGrid)
            {
                SnapInstancesToGrid(gues, heldAxis);
            }
            if (Context.RestrictToUnitValues)
            {
                RoundInstancesToUnitValues(gues, isMove: true);
            }
        }

        foreach ((ElementSave element, StateSave before) in statesBefore)
        {
            Context.SetVariableLogic.ReactToChangedVariables(element, element.GetDefaultStateOrThrow(), before, refresh: false);
        }
    }

    // Everything here is movement on the canvas. ElementCommands turns it into the rotated space of each object's parent.
    private void ApplyCursorMovement()
    {
        float xToMoveBy = IsMovementEnabledAlong(XOrY.X)
            ? GetCursorXChange()
            : 0;
        float yToMoveBy = IsMovementEnabledAlong(XOrY.Y)
            ? GetCursorYChange()
            : 0;

        Context.GrabbedState.AccumulatedXOffset += xToMoveBy;
        Context.GrabbedState.AccumulatedYOffset += yToMoveBy;

        if (Context.SnapToGrid)
        {
            AccumulateTrueOffsetForGridSnap(xToMoveBy, yToMoveBy);
        }

        var shouldSnapX = Context.SelectionManager.SelectedGues.Any(item => ChangesAlong(item, XOrY.X,
            item.XUnits.GetIsPixelBased(), item.YUnits.GetIsPixelBased()));
        var shouldSnapY = Context.SelectionManager.SelectedGues.Any(item => ChangesAlong(item, XOrY.Y,
            item.XUnits.GetIsPixelBased(), item.YUnits.GetIsPixelBased()));

        var effectiveXToMoveBy = xToMoveBy;
        var effectiveYToMoveBy = yToMoveBy;

        if (shouldSnapX)
        {
            var accumulatedXAsInt = GetWholePixels(Context.GrabbedState.AccumulatedXOffset);
            effectiveXToMoveBy = 0;
            if (accumulatedXAsInt != 0)
            {
                effectiveXToMoveBy = accumulatedXAsInt;
                Context.GrabbedState.AccumulatedXOffset -= accumulatedXAsInt;
            }
        }

        if (shouldSnapY)
        {
            var accumulatedYAsInt = GetWholePixels(Context.GrabbedState.AccumulatedYOffset);
            effectiveYToMoveBy = 0;
            if (accumulatedYAsInt != 0)
            {
                effectiveYToMoveBy = accumulatedYAsInt;
                Context.GrabbedState.AccumulatedYOffset -= accumulatedYAsInt;
            }
        }

        XOrY? axisHeldAtGrab = GetAxisHeldAtGrab();
        effectiveXToMoveBy = GetMovementAfterAxisLock(effectiveXToMoveBy, axisHeldAtGrab == XOrY.X,
            ref _unlockedMovement.X, ref _appliedMovement.X);
        effectiveYToMoveBy = GetMovementAfterAxisLock(effectiveYToMoveBy, axisHeldAtGrab == XOrY.Y,
            ref _unlockedMovement.Y, ref _appliedMovement.Y);

        var didMove = Context.ElementCommands.MoveSelectedObjectsOnCanvasBy(effectiveXToMoveBy, effectiveYToMoveBy);

        // Only changes anything after the dominant axis switches mid-drag.
        if (axisHeldAtGrab is { } heldAxis && ReturnAxisToGrabPosition(heldAxis))
        {
            didMove = true;
            Context.GuiCommands.RefreshChangedVariableValues();
        }

        if (didMove)
        {
            // Snap to grid live, as the object is dragged - not deferred to release, so the user
            // sees exactly where it will land instead of having to guess and re-grab.
            if (Context.SnapToGrid)
            {
                SnapSelectedToGrid(axisHeldAtGrab);
            }

            MarkAsChanged();
        }
    }

    // The steps of a drag on a zoomed canvas add up to slightly less than a whole pixel.
    private static int GetWholePixels(float offset) => (int)(offset + MathF.CopySign(.001f, offset));

    /// <summary>
    /// Whether a movement along <paramref name="canvasAxis"/> changes X and <paramref name="x"/> is true, or changes Y and
    /// <paramref name="y"/> is true. Inside a rotated parent it can change the other variable or both.
    /// </summary>
    private static bool ChangesAlong(GraphicalUiElement gue, XOrY canvasAxis, bool x, bool y)
    {
        Vector2 change = Vector2.TransformNormal(canvasAxis == XOrY.X ? Vector2.UnitX : Vector2.UnitY, gue.GetCanvasToParentRotation());
        return (x && change.X != 0) || (y && change.Y != 0);
    }

    private bool IsMovementEnabledAlong(XOrY canvasAxis)
    {
        List<GraphicalUiElement>? gues = Context.SelectionManager.SelectedGues;
        return gues is { Count: > 0 }
            ? gues.Any(gue => ChangesAlong(gue, canvasAxis, Context.IsXMovementEnabled, Context.IsYMovementEnabled))
            : canvasAxis == XOrY.X ? Context.IsXMovementEnabled : Context.IsYMovementEnabled;
    }

    private void AccumulateTrueOffsetForGridSnap(float deltaX, float deltaY)
    {
        // The movement on the canvas, which is also the change of a selected element's own position.
        Context.GrabbedState.AccumulateTruePositionOffset(instance: null, deltaX, deltaY);
        // MoveInstancesOffCanvas does the others when the drag ends, because it has to build their elements.
        foreach (InstanceSave instance in Context.SelectedState.SelectedInstances.Except(Context.SelectedState.GetSelectedInstancesOffCanvas()))
        {
            AccumulateTrueOffset(instance, deltaX, deltaY);
        }
    }

    private void AccumulateTrueOffset(InstanceSave instance, float deltaX, float deltaY)
    {
        Vector2 change = Context.ElementCommands.GetPositionChange(instance, deltaX, deltaY);
        Context.GrabbedState.AccumulateTruePositionOffset(instance, change.X, change.Y);
    }

    /// <summary>
    /// The axis an axis-locked drag holds at its grab position, which is the one the cursor has
    /// moved less along. Null when axis lock is not held or the cursor is back at the push point.
    /// </summary>
    private XOrY? GetAxisHeldAtGrab()
    {
        if (!Context.HotkeyManager.IsPressedInControl(Context.HotkeyManager.LockMovementToAxis))
        {
            return null;
        }
        return Context.GrabbedState.AxisMovedFurthestAlong switch
        {
            XOrY.X => XOrY.Y,
            XOrY.Y => XOrY.X,
            _ => null
        };
    }

    /// <summary>
    /// Returns the amount to move an axis by this frame. A held axis does not move; the movement
    /// it skipped is applied once it stops being held, so it catches up to the cursor.
    /// </summary>
    private static float GetMovementAfterAxisLock(float movement, bool isHeld,
        ref float unlockedMovement, ref float appliedMovement)
    {
        float heldBackMovement = unlockedMovement - appliedMovement;
        unlockedMovement += movement;

        if (isHeld)
        {
            // ReturnAxisToGrabPosition puts the selection back at its grab position on this axis.
            appliedMovement = 0;
            return 0;
        }

        movement += heldBackMovement;
        appliedMovement += movement;
        return movement;
    }

    /// <summary>
    /// Puts the selection back where it was when grabbed along <paramref name="axis"/> of the canvas, in the state and
    /// the visual. Returns whether anything changed.
    /// </summary>
    private bool ReturnAxisToGrabPosition(XOrY axis)
    {
        // HandlePush only starts a move while a state is selected.
        if (Context.SelectedState.SelectedStateSave is not { } stateSave)
        {
            return false;
        }

        bool didChange = false;

        if (Context.SelectedState.SelectedInstances.Count() == 0 &&
            (Context.SelectedState.SelectedComponent != null || Context.SelectedState.SelectedStandardElement != null))
        {
            if (Context.SelectedState.SelectedElement is { } selectedElement &&
                Context.WireframeObjectManager.GetRepresentation(selectedElement) is { } gue)
            {
                float grabbedValue = axis == XOrY.X
                    ? Context.GrabbedState.ComponentPosition.X
                    : Context.GrabbedState.ComponentPosition.Y;
                didChange = SetAxisValue(gue, axis, stateSave, null, grabbedValue, grabbedValue);
            }
        }
        else
        {
            foreach (InstanceSave instance in Context.SelectedState.SelectedInstances)
            {
                if (instance.Locked ||
                    !Context.GrabbedState.InstancePositions.TryGetValue(instance, out StateAndAbsoluteVector2 grabbed) ||
                    Context.WireframeObjectManager.GetRepresentation(instance) is not { } gue)
                {
                    continue;
                }

                bool changesX = ChangesAlong(gue, axis, x: true, y: false);
                if (changesX && ChangesAlong(gue, axis, x: false, y: true))
                {
                    didChange |= ReturnToGrabPositionOnCanvas(instance, gue, axis);
                    continue;
                }

                // Despite the field names, AbsoluteX/Y are the local X/Y at grab.
                didChange |= changesX
                    ? SetAxisValue(gue, XOrY.X, stateSave, instance, grabbed.AbsoluteX, grabbed.StateX)
                    : SetAxisValue(gue, XOrY.Y, stateSave, instance, grabbed.AbsoluteY, grabbed.StateY);
            }
        }

        return didChange;
    }

    // In a parent that is not at a right angle, both X and Y hold part of the movement along each canvas axis.
    private bool ReturnToGrabPositionOnCanvas(InstanceSave instance, GraphicalUiElement gue, XOrY axis)
    {
        if (!_canvasPositionsAtPush.TryGetValue(instance, out Vector2 grabbed))
        {
            return false;
        }
        float difference = axis == XOrY.X ? grabbed.X - gue.AbsoluteX : grabbed.Y - gue.AbsoluteY;
        // Less than this is rounding, which would write the values again on every frame.
        if (Math.Abs(difference) < .001f)
        {
            return false;
        }
        Vector2 change = Context.ElementCommands.GetPositionChange(instance,
            axis == XOrY.X ? difference : 0, axis == XOrY.Y ? difference : 0);
        if (change.X != 0)
        {
            Context.ElementCommands.ModifyVariable("X", change.X, instance);
        }
        if (change.Y != 0)
        {
            Context.ElementCommands.ModifyVariable("Y", change.Y, instance);
        }
        return change != Vector2.Zero;
    }

    private bool SetAxisValue(GraphicalUiElement gue, XOrY axis, StateSave stateSave,
        InstanceSave? instance, float visualValue, float? stateValue)
    {
        string baseVariableName = axis == XOrY.X ? "X" : "Y";
        string variableName = instance == null ? baseVariableName : instance.Name + "." + baseVariableName;
        float currentVisualValue = axis == XOrY.X ? gue.X : gue.Y;
        if (currentVisualValue == visualValue && stateSave.GetValue(variableName) as float? == stateValue)
        {
            return false;
        }

        stateSave.SetValue(variableName, stateValue, "float");
        if (axis == XOrY.X)
        {
            gue.X = visualValue;
        }
        else
        {
            gue.Y = visualValue;
        }
        Context.ElementCommands.ApplyReferencesAfterChange(baseVariableName, instance);
        return true;
    }

    private void SnapSelectedToGrid(XOrY? axisHeldAtGrab)
    {
        bool wasAnythingModified = false;
        float gridSize = Context.GridSize;

        // A selected component or standard element is the selected element, shown as the selected elementGue.
        if (Context.SelectedState.SelectedInstances.Count() == 0 &&
            (Context.SelectedState.SelectedComponent != null || Context.SelectedState.SelectedStandardElement != null) &&
            Context.SelectedState.SelectedElement is { } selectedElement &&
            Context.SelectionManager.SelectedGue is { } elementGue)
        {

            GetDifferenceToGrid(elementGue, gridSize,
                Context.GrabbedState.ComponentPosition, Context.GrabbedState.TrueComponentPositionOffset,
                out float differenceToGridX, out float differenceToGridY, axisHeldAtGrab);

            if (differenceToGridX != 0)
            {
                elementGue.X = Context.ElementCommands.ModifyVariable("X", differenceToGridX, selectedElement);
                wasAnythingModified = true;
            }
            if (differenceToGridY != 0)
            {
                elementGue.Y = Context.ElementCommands.ModifyVariable("Y", differenceToGridY, selectedElement);
                wasAnythingModified = true;
            }
        }
        else if (Context.SelectedState.SelectedInstances.Count() != 0)
        {
            wasAnythingModified = SnapInstancesToGrid(Context.SelectionManager.SelectedGues.ToArray(), axisHeldAtGrab);
        }

        if (wasAnythingModified)
        {
            Context.GuiCommands.RefreshChangedVariableValues();
        }
    }

    private bool SnapInstancesToGrid(IReadOnlyCollection<GraphicalUiElement> gues, XOrY? axisHeldAtGrab)
    {
        bool wasAnythingModified = false;
        float gridSize = Context.GridSize;
        foreach (GraphicalUiElement gue in gues)
        {
            InstanceSave? instanceSave = gue.Tag as InstanceSave;

            if (instanceSave != null && !instanceSave.Locked)
            {
                Vector2 grabStartLocal = Context.GrabbedState.InstancePositions.TryGetValue(instanceSave, out var grabbedPosition)
                    ? new Vector2(grabbedPosition.AbsoluteX, grabbedPosition.AbsoluteY) // despite the field name, these are local X/Y at grab
                    : new Vector2(gue.X, gue.Y);
                Vector2 trueOffset = Context.GrabbedState.GetTruePositionOffset(instanceSave);

                GetDifferenceToGrid(gue, gridSize, grabStartLocal, trueOffset,
                    out float differenceToGridX, out float differenceToGridY, axisHeldAtGrab);

                if (differenceToGridX != 0 && !Context.ElementCommands.ShouldSkipDraggingMovementOn(instanceSave, "X"))
                {
                    gue.X = Context.ElementCommands.ModifyVariable("X", differenceToGridX, instanceSave);
                    wasAnythingModified = true;
                }
                if (differenceToGridY != 0 && !Context.ElementCommands.ShouldSkipDraggingMovementOn(instanceSave, "Y"))
                {
                    gue.Y = Context.ElementCommands.ModifyVariable("Y", differenceToGridY, instanceSave);
                    wasAnythingModified = true;
                }
            }
        }

        return wasAnythingModified;
    }

    /// <summary>
    /// Computes the delta to apply to <paramref name="gue"/>'s local X/Y so its world-space anchor
    /// lands on the nearest grid line at or below where it would be with NO snapping ever applied
    /// this drag (<paramref name="grabStartLocal"/> + <paramref name="trueOffsetSinceGrab"/>).
    /// Snapping from the live <c>gue.X</c>/<c>gue.Y</c> instead would read back whatever the
    /// previous frame's snap already wrote, silently reverting every small drag back to the same
    /// grid line instead of letting the true position accumulate - the object would only move once
    /// a single frame's raw delta was big enough to cross into the next grid cell (issue #4137
    /// review: "movement fights you"). The live value is still what the returned delta is relative
    /// to, since that's what the caller applies via <c>ModifyVariable</c>. Axes using non-pixel
    /// units are left untouched (0 difference) - grid snap only applies to pixel-based positioning.
    /// The grid is on the canvas and X/Y are along the parent's axes, so inside a rotated parent the
    /// positions are turned to the canvas and the difference is turned back. Offsets and differences are positive to the
    /// right and down even where a larger X or Y moves the object the other way, as <c>ModifyVariable</c> takes them.
    /// </summary>
    internal static void GetDifferenceToGrid(GraphicalUiElement gue, float gridSize,
        Vector2 grabStartLocal, Vector2 trueOffsetSinceGrab,
        out float differenceToGridX, out float differenceToGridY, XOrY? axisHeldAtGrab = null)
    {
        differenceToGridX = 0;
        differenceToGridY = 0;

        bool isXPixelBased = gue.XUnits.GetIsPixelBased();
        bool isYPixelBased = gue.YUnits.GetIsPixelBased();
        Matrix3x2 toCanvas = gue.GetParentToCanvasRotation();
        Vector2 direction = gue.GetPositionDirection();

        // The parent's own absolute offset doesn't change during this drag (only this object
        // moves), so live AbsoluteX/Y minus live X/Y always yields the current parent offset -
        // valid at any point in the drag, not just at grab time.
        Vector2 livePosition = Vector2.TransformNormal(new Vector2(gue.X, gue.Y) * direction, toCanvas);
        Vector2 truePosition = Vector2.TransformNormal(grabStartLocal * direction + trueOffsetSinceGrab, toCanvas);
        float parentOffsetX = gue.AbsoluteX - livePosition.X;
        float parentOffsetY = gue.AbsoluteY - livePosition.Y;

        // An axis-locked drag leaves the held axis where it was grabbed, even off the grid.
        Vector2 differenceOnCanvas = Vector2.Zero;
        if (axisHeldAtGrab != XOrY.X && ChangesAlong(gue, XOrY.X, isXPixelBased, isYPixelBased))
        {
            differenceOnCanvas.X = GridSnapper.Snap(truePosition.X + parentOffsetX, gridSize) - gue.AbsoluteX;
        }
        if (axisHeldAtGrab != XOrY.Y && ChangesAlong(gue, XOrY.Y, isXPixelBased, isYPixelBased))
        {
            differenceOnCanvas.Y = GridSnapper.Snap(truePosition.Y + parentOffsetY, gridSize) - gue.AbsoluteY;
        }

        Vector2 difference = Vector2.TransformNormal(differenceOnCanvas, gue.GetCanvasToParentRotation());
        differenceToGridX = isXPixelBased ? difference.X : 0;
        differenceToGridY = isYPixelBased ? difference.Y : 0;
    }
}
