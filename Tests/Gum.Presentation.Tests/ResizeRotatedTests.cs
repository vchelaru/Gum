using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Gum.Converters;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Wireframe;
using Gum.Wireframe.Editors.Visuals;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// Resizes objects that are turned on the canvas, by themselves, a parent or a grandparent: the dragged corner follows
/// the cursor and the opposite one stays, in canvas pixels (#9757).
/// </summary>
public class ResizeRotatedTests : ResizeDragTestBase
{
    private const float Grid = 16;
    private static readonly ResizeSide[] Sides =
    {
        ResizeSide.TopLeft, ResizeSide.Top, ResizeSide.TopRight, ResizeSide.Right,
        ResizeSide.BottomRight, ResizeSide.Bottom, ResizeSide.BottomLeft, ResizeSide.Left,
    };
#pragma warning disable CS0618 // PixelsFromCenterYInverted is obsolete but still loads from older projects
    private static readonly PositionUnitType[] YUnits =
    {
        PositionUnitType.PixelsFromTop, PositionUnitType.PixelsFromCenterY, PositionUnitType.PixelsFromBottom,
        PositionUnitType.PercentageHeight, PositionUnitType.PixelsFromCenterYInverted,
    };
#pragma warning restore CS0618
    private static readonly PositionUnitType[] XUnits =
    {
        PositionUnitType.PixelsFromLeft, PositionUnitType.PixelsFromCenterX, PositionUnitType.PixelsFromRight, PositionUnitType.PercentageWidth,
    };
    private static readonly DimensionUnitType[] SizeUnits =
    {
        DimensionUnitType.Absolute, DimensionUnitType.RelativeToParent, DimensionUnitType.PercentageOfParent,
        DimensionUnitType.RelativeToChildren, DimensionUnitType.AbsoluteMultipliedByFontScale, DimensionUnitType.ScreenPixel,
    };

    [Flags]
    public enum DragMode { Free = 0, FromCenter = 1, KeepAspectRatio = 2, SnapToGrid = 4, WholeNumbers = 8 }

    private static readonly DragMode[] Modes =
    {
        DragMode.Free, DragMode.FromCenter, DragMode.KeepAspectRatio, DragMode.SnapToGrid, DragMode.WholeNumbers,
        DragMode.FromCenter | DragMode.SnapToGrid,
        DragMode.FromCenter | DragMode.SnapToGrid | DragMode.WholeNumbers,
        DragMode.FromCenter | DragMode.SnapToGrid | DragMode.KeepAspectRatio,
    };

    public static TheoryData<float, float, float, bool, DragMode> Cases()
    {
        TheoryData<float, float, float, bool, DragMode> cases = new TheoryData<float, float, float, bool, DragMode>();
        foreach ((float grandparent, float parent, float own, bool isFlipped) in new[]
        {
            (0f, 0f, 0f, false), (0, 90, 0, false), (0, 30, 0, false), (30, 0, 0, false), (0, 0, 90, false), (0, 0, 30, false),
            (0, 0, 180, false), (0, 90, 30, false), (30, 20, 15, false), (60, 30, 0, false),
            (0, 0, 0, true), (0, 90, 0, true), (0, 0, 90, true), (0, 30, 20, true),
        })
        {
            foreach (DragMode mode in Modes)
            {
                cases.Add(grandparent, parent, own, isFlipped, mode);
            }
        }
        return cases;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void DraggedCornerFollowsTheCursor_AndTheOppositeOneStays(float grandparentRotation, float parentRotation, float rotation, bool isFlipped, DragMode mode)
    {
        Random random = new Random(GetSeed(grandparentRotation, parentRotation, rotation, isFlipped, mode));
        List<string> wrong = new List<string>();
        for (int i = 0; i < 16; i++)
        {
            Clear();
            _camera.Zoom = i / Sides.Length + 1;
            GraphicalUiElement.GlobalFontScale = 2;
            GraphicalUiElement grandparent = AddParent(_root, 100, 80, 400, 320, grandparentRotation);
            GraphicalUiElement parent = AddParent(grandparent, 40, 20, 240, 200, parentRotation, isFlipped);
            ResizeSide side = Sides[i % Sides.Length];
            string description = $"{side} at zoom {_camera.Zoom}";
            int count = random.Next(1, 3);
            for (int box = 0; box < count; box++)
            {
                description += AddRandomBox("Box" + box, parent, rotation, random);
            }
            _root.UpdateLayout();
            List<Box> before = _visuals.Select(Box.Of).ToList();
            // Whole canvas pixels, with a last step that goes past zero in some of them.
            Vector2 drag = new Vector2(random.Next(-140, 141), random.Next(-140, 141));
            if (mode.HasFlag(DragMode.KeepAspectRatio))
            {
                drag = new Vector2(random.Next(-25, 26), random.Next(-25, 26));
            }
            _isResizeFromCenterHeld = mode.HasFlag(DragMode.FromCenter);
            _isKeepAspectRatioHeld = mode.HasFlag(DragMode.KeepAspectRatio);
            _restrictToUnitValues = mode.HasFlag(DragMode.WholeNumbers);

            (int sideX, int sideY) = GetDirection(side);
            Vector2 start = before[0].GetCorner(sideX, sideY);
            // A mouse position is a whole number.
            _camera.WorldToScreen(start.X, start.Y, out float startX, out float startY);
            Vector2 screenDrag = drag * _camera.Zoom;
            Drag(mode.HasFlag(DragMode.SnapToGrid), side, new[] { (20f, 14f), (-34f, 26f), (screenDrag.X, screenDrag.Y) }, () => { }, MathF.Round(startX), MathF.Round(startY));

            for (int box = 0; box < count; box++)
            {
                string? problem = GetProblem(before[box], _visuals[box], sideX, sideY, drag, mode, isMainBox: box == 0);
                if (problem != null)
                {
                    wrong.Add($"{description}, dragged by {drag}, {_visuals[box].Name}: {problem}");
                }
            }
        }
        wrong.ShouldBeEmpty($"{wrong.Count} wrong\n{string.Join("\n", wrong.Take(12))}");
    }

    private static int GetSeed(float grandparentRotation, float parentRotation, float rotation, bool isFlipped, DragMode mode) =>
        (int)(grandparentRotation * 7 + parentRotation * 11 + rotation * 13) + (isFlipped ? 5 : 0) + (int)mode * 10000;

    [Fact]
    public void ObjectsWithDifferentRotations_EachTakeTheCanvasDrag()
    {
        // Their handles are upright, so the drag is along the canvas and each grows by it along its own axes.
        GraphicalUiElement parent = AddParent(_root, 100, 80, 240, 200, rotation: 90);
        Add("Upright", DimensionUnitType.Absolute, 10, 10, 50, 40, 5, 5);
        Add("Turned", DimensionUnitType.Absolute, 10, 10, 50, 40, 5, 5, parent: parent);
        List<Box> before = _visuals.Select(Box.Of).ToList();

        Drag(snapToGrid: false, ResizeSide.TopLeft, (-12, -8));

        foreach ((Box start, GraphicalUiElement visual) in before.Zip(_visuals))
        {
            Box after = Box.Of(visual);
            after.Size.ShouldBe(new Vector2(62, 48));
            (after.GetCorner(1, 1) - start.GetCorner(1, 1)).Length().ShouldBeLessThan(.01f, visual.Name);
        }
    }

    [Theory]
    [InlineData(0, DragMode.Free)]
    [InlineData(90, DragMode.Free)]
    [InlineData(30, DragMode.Free)]
    [InlineData(0, DragMode.FromCenter | DragMode.SnapToGrid)]
    [InlineData(90, DragMode.FromCenter | DragMode.SnapToGrid)]
    [InlineData(30, DragMode.FromCenter | DragMode.SnapToGrid)]
    public void ParentAndChildSelected_BothCornersFollowTheCursor_AndBothOppositeOnesStay(float rotation, DragMode mode)
    {
        GraphicalUiElement outer = AddParent(_root, 100, 80, 400, 320, rotation);
        Add("Panel", DimensionUnitType.Absolute, 10, 10, 150, 140, 5, 5, parent: outer);
        Add("Child", DimensionUnitType.Absolute, 20, 30, 50, 40, 5, 5, parent: _visuals[0]);
        _root.UpdateLayout();
        List<Box> before = _visuals.Select(Box.Of).ToList();

        _isResizeFromCenterHeld = mode.HasFlag(DragMode.FromCenter);
        Drag(mode.HasFlag(DragMode.SnapToGrid), ResizeSide.TopLeft, (-10, 4), (-24, 16));

        foreach ((Box start, GraphicalUiElement visual) in before.Zip(_visuals))
        {
            GetProblem(start, visual, -1, -1, new Vector2(-24, 16), mode, isMainBox: true).ShouldBeNull(visual.Name);
        }
    }

    [Theory]
    [InlineData("X", ResizeSide.Left, true)]
    [InlineData("X", ResizeSide.Top, false)]
    [InlineData("Y", ResizeSide.Left, false)]
    [InlineData("Y", ResizeSide.Top, true)]
    public void LockedPosition_OnAnObjectTurnedBy90_StopsTheHandleThatWouldMoveIt(string locked, ResizeSide side, bool canResize)
    {
        Add("Box", DimensionUnitType.Absolute, 10, 100, 50, 40, 5, 5);
        SetRotation("Box", 90);
        _isXMovementEnabled = locked != "X";
        _isYMovementEnabled = locked != "Y";
        Box before = Box.Of(_visuals[0]);

        // Left of a box turned by 90 degrees faces down, and its top faces left.
        Drag(snapToGrid: false, side, (-12, 12));

        Box after = Box.Of(_visuals[0]);
        (after.Size != before.Size).ShouldBe(canResize);
        (after.GetCorner(1, 1) - before.GetCorner(1, 1)).Length().ShouldBeLessThan(.01f);
    }

    [Fact]
    public void FromCenterOnTheGrid_KeepingTheAspectRatio_StaysPutWhileTheCursorRests()
    {
        Add("Box", DimensionUnitType.Absolute, 48, 48, 100, 60, 5, 5);
        _isResizeFromCenterHeld = true;
        _isKeepAspectRatioHeld = true;
        List<float> widths = new List<float>();

        // The cursor moves by one pixel at a time, far from where the snap changes to the next line.
        Drag(snapToGrid: true, ResizeSide.BottomRight, new[] { (30f, 18f), (31, 18), (32, 18), (31, 18), (30, 18) },
            () => widths.Add(_visuals[0].AbsoluteWidth), startX: 148, startY: 108);

        // The center is at 98 and the edge at 176.
        widths.ShouldAllBe(width => width == 156);
    }

    private string AddRandomBox(string name, GraphicalUiElement parent, float rotation, Random random)
    {
        DimensionUnitType units = SizeUnits[random.Next(SizeUnits.Length)];
        float width = units switch
        {
            DimensionUnitType.RelativeToParent => -150,
            DimensionUnitType.PercentageOfParent => 40,
            DimensionUnitType.RelativeToChildren => 12,
            _ => random.Next(30, 90),
        };
        float height = units == DimensionUnitType.PercentageOfParent ? 30 : units == DimensionUnitType.RelativeToParent ? -140 : width + 7;
        PositionUnitType xUnits = XUnits[random.Next(XUnits.Length)];
        PositionUnitType yUnits = YUnits[random.Next(YUnits.Length)];
        HorizontalAlignment xOrigin = (HorizontalAlignment)random.Next(3);
        VerticalAlignment yOrigin = (VerticalAlignment)random.Next(3);
        Add(name, units, random.Next(-20, 60), random.Next(-20, 60), width, height, contentWidth: 60, contentHeight: 40, xOrigin, yOrigin, parent);
        SetPositionUnits(name, xUnits, yUnits);
        SetRotation(name, rotation);
        return $", {name} {units} {xUnits} {yUnits} {xOrigin} {yOrigin}";
    }

    private string? GetProblem(Box before, GraphicalUiElement visual, int sideX, int sideY, Vector2 drag, DragMode mode, bool isMainBox)
    {
        Box after = Box.Of(visual);
        bool isCorner = sideX != 0 && sideY != 0;
        Vector2 opposite = before.GetCorner(-sideX, -sideY);
        Vector2 cursor = before.GetCorner(sideX, sideY) + drag;

        if (mode.HasFlag(DragMode.KeepAspectRatio) && isCorner)
        {
            if (mode.HasFlag(DragMode.FromCenter))
            {
                return GetProblemFromCenterWithAspectRatio(before, after, visual, sideX, sideY, cursor, isMainBox);
            }
            // The cursor starts up to half a pixel off the corner on each axis.
            // Every object measures the cursor from its own corner, so only the first one's is known here.
            float ratioChange = MathF.Abs(after.Size.X / after.Size.Y - before.Size.X / before.Size.Y);
            Vector2 distance = Vector2.Abs(after.ToAxes(after.GetCorner(sideX, sideY) - cursor));
            return !isMainBox ? null
                : (after.GetCorner(-sideX, -sideY) - opposite).Length() > .05f ? "the opposite corner moved"
                : ratioChange > .01f ? $"the ratio is {after.Size.X / after.Size.Y} and was {before.Size.X / before.Size.Y}"
                : MathF.Min(distance.X, distance.Y) > .75f ? $"the corner is {distance} from the cursor" : null;
        }

        bool isRightAngle = MathF.Abs(before.Rotation % 90) < .001f;
        bool isSnapped = mode.HasFlag(DragMode.SnapToGrid);
        // The unsnapped corner, from the one that stays, along the object's axes.
        Vector2 fromOpposite = before.ToAxes(cursor - opposite) * new Vector2(MathF.Abs(sideX), MathF.Abs(sideY));
        if (isSnapped)
        {
            Vector2 snapped = before.ToAxes(RoundToGrid(cursor) - opposite);
            (bool canSnapX, bool canSnapY) = CanSnap(visual);
            if (isRightAngle)
            {
                fromOpposite = new Vector2(
                    sideX != 0 && canSnapX ? snapped.X : fromOpposite.X, sideY != 0 && canSnapY ? snapped.Y : fromOpposite.Y);
            }
            else if (isCorner && canSnapX && canSnapY)
            {
                fromOpposite = snapped;
            }
        }

        Vector2 center = before.GetCorner(0, 0);
        Vector2 first = Vector2.Zero;
        Vector2 second = fromOpposite;
        if (mode.HasFlag(DragMode.FromCenter))
        {
            opposite = center;
            second = fromOpposite - before.ToAxes(center - before.GetCorner(-sideX, -sideY));
            first = -second;
        }
        // The axis a side handle leaves alone keeps its extent.
        Vector2 half = before.Size / 2;
        (first.X, second.X) = sideX == 0 ? (-half.X, half.X) : (first.X, second.X);
        (first.Y, second.Y) = sideY == 0 ? (-half.Y, half.Y) : (first.Y, second.Y);
        Vector2 expectedTopLeft = opposite + before.ToCanvas(Vector2.Min(first, second));
        Vector2 expectedSize = Vector2.Abs(second - first);

        // Rounding X, Y, Width and Height to whole numbers moves a corner by up to half of each.
        float tolerance = mode.HasFlag(DragMode.WholeNumbers) ? 1.5f : .06f;
        return (after.TopLeft - expectedTopLeft).Length() > tolerance || (after.Size - expectedSize).Length() > tolerance
            ? $"{after.TopLeft} {after.Size} instead of {expectedTopLeft} {expectedSize}" : null;
    }

    /// <summary>The center stays, and the dragged edges are where the ones with the same ratio, through the cursor on one axis, snap to.</summary>
    private static string? GetProblemFromCenterWithAspectRatio(
        Box before, Box after, GraphicalUiElement visual, int sideX, int sideY, Vector2 cursor, bool isMainBox)
    {
        if ((after.GetCorner(0, 0) - before.GetCorner(0, 0)).Length() > .06f)
        {
            return $"the center moved from {before.GetCorner(0, 0)} to {after.GetCorner(0, 0)}";
        }
        (bool canSnapX, bool canSnapY) = CanSnap(visual);
        if (!isMainBox || !canSnapX || !canSnapY)
        {
            return null;
        }
        Vector2 corner = after.GetCorner(sideX, sideY);
        Vector2 onGrid = RoundToGrid(corner);
        // Past the center, the dragged corner is another one.
        Vector2 fromCenter = before.ToAxes(cursor - before.GetCorner(0, 0)) * new Vector2(sideX, sideY);
        if (fromCenter.X < 0 || fromCenter.Y < 0)
        {
            return null;
        }
        if ((corner - onGrid).Length() > .06f)
        {
            return $"the dragged corner {corner} is off the grid";
        }
        // The snap moves the corner by up to half a grid cell each way, on the canvas.
        float ratio = before.Size.X / before.Size.Y;
        float height = MathF.Max(fromCenter.X / ratio, fromCenter.Y);
        float heightInstead = MathF.Min(fromCenter.X / ratio, fromCenter.Y);
        return new[] { height, heightInstead }.Any(half =>
                Vector2.Abs(corner - before.GetCorner(0, 0) - before.ToCanvas(new Vector2(sideX * half * ratio, sideY * half))) is { } distance &&
                distance.X < Grid / 2 + 2 && distance.Y < Grid / 2 + 2)
            ? null : $"the dragged corner {corner} is too far from the cursor {cursor}";
    }

    private static Vector2 RoundToGrid(Vector2 point) =>
        new Vector2(MathF.Round(point.X / Grid, MidpointRounding.AwayFromZero), MathF.Round(point.Y / Grid, MidpointRounding.AwayFromZero)) * Grid;

    /// <summary>Whether the edges along each of the object's axes can be put on the grid: all the values that place them are in pixels.</summary>
    private static (bool X, bool Y) CanSnap(GraphicalUiElement visual)
    {
        bool isSizeInPixels = visual.WidthUnits.GetIsPixelBased();
        bool isXInPixels = visual.XUnits.GetIsPixelBased();
        bool isYInPixels = visual.YUnits.GetIsPixelBased();
        float quarterTurns = visual.Rotation / 90;
        if (quarterTurns != MathF.Round(quarterTurns))
        {
            return (isSizeInPixels && isXInPixels && isYInPixels, isSizeInPixels && isXInPixels && isYInPixels);
        }
        return MathF.Round(quarterTurns) % 2 == 0
            ? (isSizeInPixels && isXInPixels, isSizeInPixels && isYInPixels)
            : (isSizeInPixels && isYInPixels, isSizeInPixels && isXInPixels);
    }

    private static (int X, int Y) GetDirection(ResizeSide side) => side switch
    {
        ResizeSide.TopLeft => (-1, -1),
        ResizeSide.Top => (0, -1),
        ResizeSide.TopRight => (1, -1),
        ResizeSide.Right => (1, 0),
        ResizeSide.BottomRight => (1, 1),
        ResizeSide.Bottom => (0, 1),
        ResizeSide.BottomLeft => (-1, 1),
        _ => (-1, 0),
    };

    private readonly record struct Box(Vector2 TopLeft, Vector2 Size, float Rotation)
    {
        public static Box Of(GraphicalUiElement visual) => new Box(
            new Vector2(visual.AbsoluteLeft, visual.AbsoluteTop), new Vector2(visual.AbsoluteWidth, visual.AbsoluteHeight), visual.GetAbsoluteRotation());

        /// <summary>-1 is left or top, 0 the middle and 1 right or bottom.</summary>
        public Vector2 GetCorner(int sideX, int sideY) => TopLeft + ToCanvas(new Vector2((sideX + 1) * Size.X / 2, (sideY + 1) * Size.Y / 2));

        // Counterclockwise, with Y down.
        public Vector2 ToCanvas(Vector2 vector) => Turn(vector, Rotation);

        public Vector2 ToAxes(Vector2 vector) => Turn(vector, -Rotation);

        private static Vector2 Turn(Vector2 vector, float degrees)
        {
            (float sin, float cos) = MathF.SinCos(degrees * MathF.PI / 180);
            return new Vector2(vector.X * cos + vector.Y * sin, vector.Y * cos - vector.X * sin);
        }
    }
}
