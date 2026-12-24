using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Gum.DataTypes;
using Gum.Wireframe;
using Gum.Wireframe.Editors;
using Gum.Wireframe.Editors.Visuals;
using RenderingLibrary;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>Shift while dragging a corner of the handles around several selected objects (#9832).</summary>
public class ResizeSeveralKeepingAspectRatioTests : ResizeDragTestBase
{
    private const float Grid = 16;
    private static readonly ResizeSide[] Corners = { ResizeSide.TopLeft, ResizeSide.TopRight, ResizeSide.BottomRight, ResizeSide.BottomLeft };

    /// <summary>How the objects are arranged, and which rotations they have.</summary>
    public enum Setup { Two, Three, ThreeTurnedAlike, ThreeTurnedDifferently, ThreeWithOneLocked, ChildOfSelectedParent }

    public static TheoryData<Setup, bool, bool, bool> Cases()
    {
        TheoryData<Setup, bool, bool, bool> cases = new TheoryData<Setup, bool, bool, bool>();
        foreach (Setup setup in Enum.GetValues<Setup>())
        {
            foreach (bool snapToGrid in new[] { false, true })
            {
                foreach (bool isFromCenter in new[] { false, true })
                {
                    cases.Add(setup, snapToGrid, isFromCenter, false);
                    cases.Add(setup, snapToGrid, isFromCenter, true);
                }
            }
        }
        return cases;
    }

    /// <summary>
    /// Every object grows by the same factor, the larger of the two that the drag gives its width and height without Shift.
    /// With snap to grid each dragged edge then goes to the nearest line.
    /// </summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public void EachObject_KeepsItsOwnRatio_AndGrowsAsFarAsWithoutShift(Setup setup, bool snapToGrid, bool isFromCenter, bool isShiftPressedMidway)
    {
        // A dragged edge goes half a grid step at most, and a turned corner half the diagonal of a grid square.
        float toGrid = Grid / 2 * (setup is Setup.ThreeTurnedAlike or Setup.ThreeTurnedDifferently ? MathF.Sqrt(2) : 1);
        float tolerance = .05f + (snapToGrid ? toGrid * (isFromCenter ? 2 : 1) : 0);
        foreach (ResizeSide corner in Corners)
        {
            foreach ((float X, float Y) drag in new[] { (70f, 45f), (6f, 50f), (-30f, -12f), (9f, -21f) })
            {
                (List<Vector2> before, List<Vector2> without) = DragOnce(false, corner, drag, _ => false);
                (_, List<Vector2> with) = DragOnce(snapToGrid, corner, drag, step => !isShiftPressedMidway || step >= 2);

                for (int i = 0; i < before.Count; i++)
                {
                    Vector2 factors = without[i] / before[i];
                    Vector2 expected = _instances[i].Locked ? before[i] : before[i] * MathF.Max(factors.X, factors.Y);
                    string description = $"{corner} by {drag}: {_instances[i].Name} {before[i]} became {with[i]} instead of {expected}, without Shift {without[i]}";
                    MathF.Abs(with[i].X - expected.X).ShouldBeLessThanOrEqualTo(tolerance, description);
                    MathF.Abs(with[i].Y - expected.Y).ShouldBeLessThanOrEqualTo(tolerance, description);
                }
            }
        }

        (List<Vector2> Before, List<Vector2> After) DragOnce(bool snaps, ResizeSide corner, (float X, float Y) drag, Func<int, bool> isShiftHeld)
        {
            Arrange(setup);
            _isResizeFromCenterHeld = isFromCenter;
            List<Vector2> before = GetSizes();
            int step = 0;
            _isKeepAspectRatioHeld = isShiftHeld(step);
            // The last step rests, so a key pressed before it acts without a movement.
            Drag(snaps, corner, new[] { (drag.X / 2, drag.Y / 2), drag, drag }, () => _isKeepAspectRatioHeld = isShiftHeld(++step), startX: 300, startY: 250);
            return (before, GetSizes());
        }
    }

    /// <summary>The corner opposite the dragged one stays where it was.</summary>
    [Fact]
    public void TheOppositeCornerOfEachObject_Stays()
    {
        foreach (ResizeSide corner in Corners)
        {
            Arrange(Setup.Three);
            _isKeepAspectRatioHeld = true;
            List<Vector2> before = GetOppositeCorners(corner);

            Drag(snapToGrid: false, corner, new[] { (20f, 9f), (31f, 14f) }, () => { }, startX: 300, startY: 250);

            GetOppositeCorners(corner).Zip(before).ShouldAllBe(pair => (pair.First - pair.Second).Length() < .01f, corner.ToString());
        }

        List<Vector2> GetOppositeCorners(ResizeSide corner) => _visuals.Select(visual => new Vector2(
            corner is ResizeSide.TopLeft or ResizeSide.BottomLeft ? visual.AbsoluteRight : visual.AbsoluteLeft,
            corner is ResizeSide.TopLeft or ResizeSide.TopRight ? visual.AbsoluteBottom : visual.AbsoluteTop)).ToList();
    }

    private List<Vector2> GetSizes() => _visuals.Select(visual => new Vector2(visual.AbsoluteWidth, visual.AbsoluteHeight)).ToList();

    private void Arrange(Setup setup)
    {
        Clear();
        _haveHandlesSize = true;
        Add("One", DimensionUnitType.Absolute, 32, 32, 96, 64, 5, 5);
        Add("Two", DimensionUnitType.Absolute, 176, 80, 128, 96, 5, 5);
        if (setup == Setup.ChildOfSelectedParent)
        {
            Add("Child", DimensionUnitType.Absolute, 16, 24, 40, 60, 5, 5, parent: _visuals[1]);
        }
        else if (setup != Setup.Two)
        {
            Add("Three", DimensionUnitType.Absolute, 336, 48, 64, 160, 5, 5);
        }
        if (setup is Setup.ThreeTurnedAlike or Setup.ThreeTurnedDifferently)
        {
            SetRotation("One", 30);
            SetRotation("Two", setup == Setup.ThreeTurnedAlike ? 30 : 90);
            SetRotation("Three", setup == Setup.ThreeTurnedAlike ? 30 : 0);
        }
        _instances[1].Locked = setup == Setup.ThreeWithOneLocked;
        _root.UpdateLayout();
    }
}
