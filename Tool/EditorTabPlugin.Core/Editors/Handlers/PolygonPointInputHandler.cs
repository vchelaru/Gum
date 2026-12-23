using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Gum.DataTypes.Variables;
using Gum.Input;
using Gum.Wireframe.Editors.Visuals;
using RenderingLibrary;
using RenderingLibrary.Math;
using RenderingLibrary.Math.Geometry;
using Matrix = System.Numerics.Matrix4x4;

namespace Gum.Wireframe.Editors.Handlers;

/// <summary>
/// Handles input for polygon point manipulation (selecting, dragging, adding, deleting points).
/// Stays tool-side (unlike the rest of the input-handler family, relocated to headless
/// Gum.Presentation, part of #3846): it directly reads/writes the selected object's
/// <see cref="LinePolygon"/> geometry (PointAt/SetPointAt/InsertPointAt/RemovePointAtIndex),
/// which is XNALIKE-only (draws via SpriteBatch) — a deeper blocker than the visual-overlay
/// dependencies the other handlers had, and one a narrow interface can't paper over without
/// its own dedicated seam (e.g. an ILinePolygon abstraction) design, which is follow-up work.
/// </summary>
public class PolygonPointInputHandler : InputHandlerBase
{
    private readonly PolygonPointNodesVisual _pointNodesVisual;
    private readonly AddPointSpriteVisual _addPointSpriteVisual;
    private readonly SelectedPointHighlightVisual _selectedPointHighlightVisual;

    private int? _grabbedIndex = null;
    private PolygonPointDrag? _drag = null;
    // Whether the push added the grabbed point.
    private bool _addedGrabbedPoint = false;
    private int? _selectedIndex = null;
    // The selected polygon's instance or element. Its visual is rebuilt after every edit, so the
    // visual itself cannot say whether the selection moved to another polygon.
    private object? _lastSelectedObject = null;

    public override int Priority => 95; // Higher than move, lower than resize

    /// <summary>
    /// Gets the currently selected point index and polygon.
    /// </summary>
    private LinePolygon? SelectedLinePolygon => Context.SelectedObjects
        .FirstOrDefault().GetOutlinePolygon();

    public PolygonPointInputHandler(
        EditorContext context,
        PolygonPointNodesVisual pointNodesVisual,
        AddPointSpriteVisual addPointSpriteVisual,
        SelectedPointHighlightVisual selectedPointHighlightVisual)
        : base(context)
    {
        _pointNodesVisual = pointNodesVisual;
        _addPointSpriteVisual = addPointSpriteVisual;
        _selectedPointHighlightVisual = selectedPointHighlightVisual;
    }

    public override bool HasCursorOver(float worldX, float worldY)
    {
        // Check if cursor is over an existing point node
        var pointIndexOver = _pointNodesVisual.GetIndexOver(worldX, worldY);
        if (pointIndexOver != null)
        {
            return true;
        }

        // Check if cursor is over the add point sprite
        if (_addPointSpriteVisual.IsPointOver(worldX, worldY))
        {
            return true;
        }

        return false;
    }

    public override GumCursorKind? GetCursorToShow(float worldX, float worldY)
    {
        var pointOver = _pointNodesVisual.GetIndexOver(worldX, worldY);
        if (pointOver != null)
        {
            return GumCursorKind.SizeAll;
        }

        if (_addPointSpriteVisual.IsPointOver(worldX, worldY))
        {
            return GumCursorKind.Cross;
        }

        return null;
    }

    public override bool HandlePush(float worldX, float worldY)
    {
        var existingPointIndexOver = _pointNodesVisual.GetIndexOver(worldX, worldY);

        if (Context.IsFirstSelectedLocked())
        {
            // Consume the push if the cursor is over a vert so the rectangle selector
            // doesn't activate, but leave _grabbedIndex null so nothing actually moves.
            if (existingPointIndexOver != null)
            {
                IsActive = true;
                return true;
            }
            return false;
        }

        Context.HasChangedAnythingSinceLastPush = false;
        var isAddPointSpriteVisible = _addPointSpriteVisual.IsPointOver(worldX, worldY);

        if (existingPointIndexOver != null)
        {
            // Grabbing an existing point
            Context.GrabbedState.HandlePush();
            _grabbedIndex = existingPointIndexOver;
            _addedGrabbedPoint = false;
            _selectedIndex = _grabbedIndex;
            _drag = CreateDrag(existingPointIndexOver.Value);
            UpdateVisualState();
            IsActive = true;
            return true;
        }
        else if (isAddPointSpriteVisible)
        {
            // Adding a new point
            int newIndex = AddPointAt(worldX, worldY);
            _grabbedIndex = newIndex;
            _addedGrabbedPoint = true;
            _selectedIndex = newIndex;
            _drag = CreateDrag(newIndex);
            UpdateVisualState();
            IsActive = true;
            return true;
        }

        return false;
    }

    protected override void OnDrag()
    {
        if (_grabbedIndex == null) return;

        float xChange = Context.GrabbedState.DragXChange;
        float yChange = Context.GrabbedState.DragYChange;
        if (xChange == 0 && yChange == 0) return;

        MoveGrabbedPoint(xChange, yChange);
    }

    protected override void OnRelease()
    {
        _grabbedIndex = null;
        _drag = null;
        _addPointSpriteVisual.IsEnabled = true;

        if (Context.HasChangedAnythingSinceLastPush)
        {
            ApplyVertexValues();
            if (Context.SelectedState.SelectedStateSave is { } stateSave)
            {
                Context.RemoveVariablesAddedWithoutChange(stateSave);
            }
            DoEndOfSettingValuesLogic();
        }
        else if (_addedGrabbedPoint)
        {
            // Adding is a change, so this drag was dropped and the point goes away.
            _selectedIndex = null;
        }

        UpdateVisualState();
    }

    public override void UpdateHover(float worldX, float worldY)
    {
        // Update which point is highlighted
        int? indexOver = _grabbedIndex ?? _pointNodesVisual.GetIndexOver(worldX, worldY);
        _pointNodesVisual.HighlightedIndex = indexOver;
        _pointNodesVisual.GrabbedIndex = _grabbedIndex;

        // Disable add point sprite while any drag is in progress, including one owned by another
        // handler (moving the whole polygon).
        _addPointSpriteVisual.IsEnabled = _grabbedIndex == null && !IsActive &&
            !Context.Cursor.PrimaryDownIgnoringIsInWindow && !Context.IsFirstSelectedLocked();

        // Hide add point sprite when over existing point
        if (indexOver != null && _addPointSpriteVisual.IsEnabled)
        {
            _addPointSpriteVisual.IsEnabled = false;
        }
    }

    public override void OnSelectionChanged()
    {
        _grabbedIndex = null;
        _drag = null;

        var currentSelection = Context.SelectedObjects.FirstOrDefault()?.Tag;

        // Only clear point selection if we switched to a different polygon, or its points no
        // longer include the selected one (an edit in the Variables tab, say).
        if (currentSelection != _lastSelectedObject ||
            _selectedIndex >= (SelectedLinePolygon?.PointCount ?? 0))
        {
            _selectedIndex = null;
        }

        _lastSelectedObject = currentSelection;
        UpdateVisualState();
    }

    public override bool TryHandleDelete()
    {
        if (Context.IsFirstSelectedLocked()) return false;

        if (_selectedIndex == null) return false;

        var selectedPolygon = SelectedLinePolygon;
        if (selectedPolygon == null) return false;

        // Can't delete if 4 points or less (3 visible + 1 dupe = 4)
        var canDelete = selectedPolygon.PointCount > 4;

        if (!canDelete)
        {
            Context.GuiCommands.PrintOutput("Cannot delete point, polygon requires at least 3 points");
            return true; // Handled, but didn't delete
        }

        var isDuplicatePoint = _selectedIndex == 0 ||
            _selectedIndex == selectedPolygon.PointCount - 1;

        if (!isDuplicatePoint)
        {
            selectedPolygon.RemovePointAtIndex(_selectedIndex.Value);
        }
        else
        {
            selectedPolygon.RemovePointAtIndex(0);
            var new0Position = selectedPolygon.PointAt(0);
            selectedPolygon.SetPointAt(new0Position, selectedPolygon.PointCount - 1);
        }

        // Adjust indices
        if (_selectedIndex >= selectedPolygon.PointCount)
        {
            _selectedIndex--;
        }
        if (_grabbedIndex >= selectedPolygon.PointCount)
        {
            _grabbedIndex--;
        }
        _drag = _grabbedIndex is { } grabbedIndex ? CreateDrag(grabbedIndex) : null;

        ApplyVertexValues();
        DoEndOfSettingValuesLogic();
        UpdateVisualState();

        return true;
    }

    private int AddPointAt(float x, float y)
    {
        var insertAfterIndex = _addPointSpriteVisual.InsertAfterIndex;
        var newIndex = insertAfterIndex + 1;

        var selectedPoly = SelectedLinePolygon!;
        var newPoint = (selectedPoly.PointAt(newIndex - 1) + selectedPoly.PointAt(newIndex)) / 2.0f;

        selectedPoly.InsertPointAt(newPoint, newIndex);

        Context.GrabbedState.HandlePush();
        _addPointSpriteVisual.IsEnabled = false;
        Context.HasChangedAnythingSinceLastPush = true;

        Context.GuiCommands.RefreshVariables();

        return newIndex;
    }

    private PolygonPointDrag CreateDrag(int pointIndex) =>
        new PolygonPointDrag(SelectedLinePolygon!, pointIndex, Context.SnapToGrid, Context.GridSize);

    // xChange/yChange are in screen pixels.
    private void MoveGrabbedPoint(float xChange, float yChange)
    {
        if (_drag == null) return;

        Context.HasChangedAnythingSinceLastPush = true;

        _drag.Apply(xChange, yChange, Context.Camera.Zoom);

        Context.GuiCommands.RefreshVariables();
    }

    private void ApplyVertexValues()
    {
        var linePolygon = SelectedLinePolygon;
        if (linePolygon == null) return;

        List<Vector2> vectors = new List<Vector2>(linePolygon.PointCount);

        for (int i = 0; i < linePolygon.PointCount; i++)
        {
            vectors.Add(linePolygon.PointAt(i));
        }

        PolygonPointsStateWriter.Write(Context, vectors);
    }

    private void UpdateVisualState()
    {
        _pointNodesVisual.SelectedIndex = _selectedIndex;
        _pointNodesVisual.GrabbedIndex = _grabbedIndex;
        _selectedPointHighlightVisual.SelectedIndex = _selectedIndex;
    }

    private void DoEndOfSettingValuesLogic()
    {
        var selectedElement = Context.SelectedState.SelectedElement;
        var stateSave = Context.SelectedState.SelectedStateSave;
        if (stateSave == null) return;

        // Copied before the save, which sets the category's missing lists: the edit did not change those.
        List<VariableListSave> editedVariableLists = new List<VariableListSave>(stateSave.VariableLists);

        Context.FileCommands.TryAutoSaveElement(selectedElement);

        using var undoLock = Context.UndoManager.RequestLock();

        Context.GuiCommands.RefreshVariables();

        // Notify plugins of variable changes
        foreach (var possiblyChangedVariableList in editedVariableLists)
        {
            var oldValue = Context.GrabbedState.StateSave?.GetVariableListSave(possiblyChangedVariableList.Name);
            if (StateValueComparer.DoValuesDiffer(oldValue?.ValueAsIList, possiblyChangedVariableList.ValueAsIList))
            {
                var instance = selectedElement?.GetInstance(possiblyChangedVariableList.SourceObject);
                Context.PluginManager.VariableSet(selectedElement, instance,
                    possiblyChangedVariableList.GetRootName(), oldValue);
            }
        }

        Context.HasChangedAnythingSinceLastPush = false;
    }
}
