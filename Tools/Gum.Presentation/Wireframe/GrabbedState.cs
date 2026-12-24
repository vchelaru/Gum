using System;
using System.Collections.Generic;
using System.Linq;
using Gum.Converters;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Input;
using Gum.Services;
using Gum.ToolStates;
using Vector2 = System.Numerics.Vector2;

namespace Gum.Wireframe;

public struct StateAndAbsoluteVector2
{
    public float? StateX;
    public float AbsoluteX;
    public float? StateY;
    public float AbsoluteY;
}

public class GrabbedState
{

    private readonly ISelectedState _selectedState;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly IGumCursorState _cursor;
    private readonly ICanvasDisplayScale _displayScale;

    private GestureStartState? _startState;

    /// <summary>A copy of the selected state at the last push, or null if no state was selected yet.</summary>
    public StateSave? StateSave => _startState?.Before;

    public XOrY? AxisMovedFurthestAlong
    {
        get
        {
            var cursor = _cursor;

            if (cursor.X == CursorPushScreenX && cursor.Y == CursorPushScreenY)
            {
                return null;
            }
            else if (System.Math.Abs( cursor.X - CursorPushScreenX) >
                System.Math.Abs( cursor.Y - CursorPushScreenY))
            {
                return XOrY.X;
            }
            else
            {
                return XOrY.Y;
            }
        }
    }

    public float CursorPushScreenX
    {
        get;
        set;
    }

    public float CursorPushScreenY
    {
        get;
        set;
    }

    public float AccumulatedXOffset { get; set; }
    public float AccumulatedYOffset { get; set; }

    /// <summary>
    /// The X and Y of the selected component when grabbed. This is the effective position as opposed to the value stored in the selected state
    /// </summary>
    public Vector2 ComponentPosition
    {
        get;
        private set;
    }
    public Vector2 ComponentSize
    {
        get;
        private set;
    }

    public Dictionary<InstanceSave, StateAndAbsoluteVector2> InstancePositions
    {
        get;
        private set;
    } = new Dictionary<InstanceSave, StateAndAbsoluteVector2>();

    public Dictionary<InstanceSave, Vector2> InstanceSizes
    {
        get;
        private set;
    } = new Dictionary<InstanceSave, Vector2>();

    /// <summary>
    /// Grid-snap needs to know where an object would be with NO snapping applied, tracked
    /// continuously across the whole drag - reading the live (already-snapped) X/Y/Width/Height
    /// every frame causes each small move to be immediately reverted back to the same grid line
    /// it was already snapped to, so the object only visibly moves once a single frame's raw
    /// delta is big enough to land in a different grid cell. These accumulate the raw, unsnapped
    /// per-frame deltas since grab (added to <see cref="ComponentPosition"/>/<see cref="ComponentSize"/>
    /// or the per-instance grab position/size to get the "true" value) and are never touched by
    /// the snap correction itself.
    /// </summary>
    /// <remarks>
    /// The position offset is the movement on the canvas, kept for every selection. An instance's is along its parent's axes.
    /// </remarks>
    public Vector2 TrueComponentPositionOffset { get; set; }
    public Vector2 TrueComponentSizeOffset { get; set; }
    public Dictionary<InstanceSave, Vector2> TrueInstancePositionOffsets { get; } = new Dictionary<InstanceSave, Vector2>();
    public Dictionary<InstanceSave, Vector2> TrueInstanceSizeOffsets { get; } = new Dictionary<InstanceSave, Vector2>();

    public void AccumulateTruePositionOffset(InstanceSave? instance, float deltaX, float deltaY)
    {
        if (instance == null)
        {
            TrueComponentPositionOffset += new Vector2(deltaX, deltaY);
        }
        else
        {
            TrueInstancePositionOffsets.TryGetValue(instance, out Vector2 current);
            TrueInstancePositionOffsets[instance] = current + new Vector2(deltaX, deltaY);
        }
    }

    public void AccumulateTrueSizeOffset(InstanceSave? instance, float deltaWidth, float deltaHeight)
    {
        if (instance == null)
        {
            TrueComponentSizeOffset += new Vector2(deltaWidth, deltaHeight);
        }
        else
        {
            TrueInstanceSizeOffsets.TryGetValue(instance, out Vector2 current);
            TrueInstanceSizeOffsets[instance] = current + new Vector2(deltaWidth, deltaHeight);
        }
    }

    public Vector2 GetTruePositionOffset(InstanceSave? instance)
    {
        if (instance == null)
        {
            return TrueComponentPositionOffset;
        }
        TrueInstancePositionOffsets.TryGetValue(instance, out Vector2 current);
        return current;
    }

    public Vector2 GetTrueSizeOffset(InstanceSave? instance)
    {
        if (instance == null)
        {
            return TrueComponentSizeOffset;
        }
        TrueInstanceSizeOffsets.TryGetValue(instance, out Vector2 current);
        return current;
    }

    /// <summary>
    /// How far, in device-independent pixels on either axis, the cursor may move from the push
    /// before the gesture becomes a drag. A release inside this dead zone is a click. Multiply by
    /// the canvas display scale to get screen pixels.
    /// </summary>
    public const float PixelsToMoveBeforeDrag = 6;

    /// <summary>
    /// Returns whether the cursor has moved enough from the initial grab point to start applying movement/sizing.
    /// This is initially false to prevent accidental movement when clicking on an object, and stays
    /// true once the drag has started, even if the cursor comes back near the grab point.
    /// </summary>
    public bool HasMovedEnough
    {
        get
        {
            var cursor = _cursor;

            if (!cursor.PrimaryDown)
            {
                return false;
            }

            float threshold = PixelsToMoveBeforeDrag * _displayScale.DisplayScale;
            return _hasDragStarted ||
                Math.Abs(cursor.X - CursorPushScreenX) > threshold ||
                Math.Abs(cursor.Y - CursorPushScreenY) > threshold;
        }
    }

    /// <summary>
    /// The cursor movement, in screen pixels, a drag applies this frame. Set by
    /// <see cref="BeginDragFrame"/>.
    /// </summary>
    public float DragXChange { get; private set; }
    public float DragYChange { get; private set; }

    // Set once the drag leaves the dead zone and cleared on push, so the dead zone only
    // applies before the drag starts.
    private bool _hasDragStarted;

    /// <summary>
    /// Sets <see cref="DragXChange"/>/<see cref="DragYChange"/> for this drag frame. The first
    /// frame gets the whole offset since the push, including the movement inside the dead zone
    /// that was not applied, so the grabbed point stays under the cursor.
    /// </summary>
    public void BeginDragFrame()
    {
        if (_hasDragStarted)
        {
            DragXChange = _cursor.XChange;
            DragYChange = _cursor.YChange;
        }
        else
        {
            DragXChange = _cursor.X - CursorPushScreenX;
            DragYChange = _cursor.Y - CursorPushScreenY;
            _hasDragStarted = true;
        }
    }

    public GrabbedState(ISelectedState selectedState,
        IWireframeObjectManager wireframeObjectManager,
        IGumCursorState cursor,
        ICanvasDisplayScale displayScale)
    {
        _selectedState = selectedState;
        _wireframeObjectManager = wireframeObjectManager;
        _cursor = cursor;
        _displayScale = displayScale;
    }

    public void HandlePush()
    {
        var cursor = _cursor;

        CursorPushScreenX = cursor.X;
        CursorPushScreenY = cursor.Y;

        AccumulatedXOffset = 0;
        AccumulatedYOffset = 0;

        _hasDragStarted = false;
        DragXChange = 0;
        DragYChange = 0;

        TrueComponentPositionOffset = Vector2.Zero;
        TrueComponentSizeOffset = Vector2.Zero;
        TrueInstancePositionOffsets.Clear();
        TrueInstanceSizeOffsets.Clear();

        if(_selectedState.SelectedStateSave is { } selectedStateSave)
        {
            RecordInitialPositions(selectedStateSave);
        }
    }

    /// <summary>
    /// Takes back what the gesture since the last push added to <paramref name="selectedStateSave"/> and its category
    /// without changing a value (see <see cref="GestureStartState.RemoveVariablesAddedWithoutChange"/>).
    /// </summary>
    public bool RemoveVariablesAddedWithoutChange(StateSave selectedStateSave, StateSaveCategory? category) =>
        _startState?.RemoveVariablesAddedWithoutChange(selectedStateSave, category) == true;

    /// <summary>Puts back what the states the gesture writes to held at the last push.</summary>
    public void RestoreStates() => _startState?.Restore();

    private void RecordInitialPositions(StateSave selectedStateSave)
    {
        using IDisposable unsnapped = _wireframeObjectManager.LayoutWithoutSnapping();

        InstancePositions.Clear();
        InstanceSizes.Clear();

        _startState = new GestureStartState(selectedStateSave, _selectedState.SelectedStateCategorySave);

        if (_selectedState.SelectedInstances.Count() == 0 && _selectedState.SelectedElement != null &&
            _wireframeObjectManager.GetRepresentation(_selectedState.SelectedElement) is { } graphicalUiElement)
        {
            ComponentPosition = new Vector2(graphicalUiElement.X, graphicalUiElement.Y);
            // AbsoluteWidth/Height (not Width/Height) - the resize math below mixes this against
            // cursor pixel deltas, so it must be in the same (pixel) space. Width/Height is the raw
            // unit-specific stored value (e.g. a Ratio weight like 1, or a percentage), which is not
            // pixels for most unit types - using it made the resize "flip" (see ResolveResizeAxis)
            // trigger as soon as that small raw number was exceeded by real cursor pixel movement,
            // long before the object's actual rendered size reached zero (#4395 follow-up).
            ComponentSize = new Vector2(graphicalUiElement.AbsoluteWidth, graphicalUiElement.AbsoluteHeight);
        }
        else if(_selectedState.SelectedInstances.Count() != 0)
        {
            var stateSave = selectedStateSave;
            foreach(var instance in _selectedState.SelectedInstances)
            {
                var instanceGue = _wireframeObjectManager.GetRepresentation(instance);

                if(instanceGue != null)
                {
                    float? instanceStateX = stateSave.GetValue($"{instance.Name}.X") as float?;
                    float? instanceStateY = stateSave.GetValue($"{instance.Name}.Y") as float?;

                    var stateAndAbsolutePositions = new StateAndAbsoluteVector2
                    {
                        AbsoluteX = instanceGue.X,
                        AbsoluteY = instanceGue.Y,
                        StateX = instanceStateX,
                        StateY = instanceStateY
                    };
                    InstancePositions.Add(instance, stateAndAbsolutePositions);
                    // AbsoluteWidth/Height, not Width/Height - see the ComponentSize comment above.
                    InstanceSizes.Add(instance,
                        new Vector2(instanceGue.AbsoluteWidth, instanceGue.AbsoluteHeight));
                }

            }
        }
    }
}
