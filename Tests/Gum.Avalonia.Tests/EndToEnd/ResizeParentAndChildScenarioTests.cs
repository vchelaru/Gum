using Avalonia;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.Wireframe;
using Microsoft.Extensions.DependencyInjection;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Resizing a selection that holds a parent and what is inside it does to each object on the canvas what it does to the
/// same objects without a parent: each gets its share of the drag, and its edge opposite the handle stays.
/// Deep is in Kid, which is in Panel.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class ResizeParentAndChildScenarioTests
{
    private static readonly string[] Names = { "Panel", "Kid", "Deep" };

    // Which side of the selection each of the eight handles is on.
    private static readonly (int X, int Y)[] Handles = { (-1, -1), (0, -1), (1, -1), (1, 0), (1, 1), (0, 1), (-1, 1), (-1, 0) };

    /// <summary>An undo after each drag puts everything back for the next handle.</summary>
    [Theory]
    [InlineData("pixels")]
    [InlineData("percent size")]
    [InlineData("percent position")]
    [InlineData("right and bottom units")]
    [InlineData("center origin")]
    [InlineData("size relative to parent")]
    [InlineData("parents sized by their children")]
    [InlineData("parents sized by their children, past zero and back")]
    [InlineData("parents sized by their children, center origin")]
    [InlineData("parents sized by their children, bottom right origin")]
    [InlineData("parents sized by their children, whole numbers")]
    [InlineData("height is a percent of the width")]
    [InlineData("height is a percent of the width, past zero and back")]
    [InlineData("child selected first")]
    [InlineData("middle not selected")]
    [InlineData("locked parent")]
    [InlineData("locked middle")]
    [InlineData("whole numbers")]
    [InlineData("grid")]
    [InlineData("past the other edge")]
    [InlineData("from the center")]
    [InlineData("keep aspect ratio")]
    [InlineData("rotated")]
    public void EveryHandle_ResizesLikeObjectsWithoutAParent(string kind)
    {
        float[][] start = Array.Empty<float[]>();
        List<float[][]> parented = new List<float[][]>();
        List<float[][]> separate = new List<float[][]>();
        OnCanvas((canvas, card) =>
        {
            Parent(canvas, card, kind);
            start = Boxes(canvas, card);
            parented = DragEveryHandle(canvas, card, kind);
        });
        OnCanvas((canvas, card) =>
        {
            PlaceWithoutParents(canvas, card, kind, start);
            separate = DragEveryHandle(canvas, card, kind);
        });

        // Whole numbers: the padding of an object sized by its children is rounded apart from the child's size.
        double tolerance = kind == "parents sized by their children, whole numbers" ? 1.02 : .02;
        for (int handle = 0; handle < Handles.Length; handle++)
        {
            if (kind.StartsWith("height is a percent of the width") && Handles[handle].Y == 0)
            {
                // Only the width is dragged, and the height goes with it.
                separate[handle][1][3] = separate[handle][1][2] * .75f;
            }
            for (int i = 0; i < Names.Length; i++)
            {
                if ((kind == "middle not selected" || kind == "locked middle") && Names[i] == "Kid")
                {
                    // It is not resized: its parent carries it.
                    continue;
                }
                for (int j = 0; j < 4; j++)
                {
                    parented[handle][i][j].ShouldBe(separate[handle][i][j], tolerance: tolerance,
                        $"{kind}, handle {Handles[handle]}: {Names[i]} {new[] { "left", "top", "width", "height" }[j]}");
                }
            }
        }
    }

    [Fact]
    public void LeftHandle_SavesTheChildsNewPosition_InOneUndoStep()
    {
        OnCanvas((canvas, card) =>
        {
            Parent(canvas, card, "pixels");
            Select(canvas, card, "Panel", "Kid");
            ProjectFileSnapshot start = canvas.Tree.SnapshotFiles();
            int steps = canvas.Tree.UndoManager.History.Actions.Count;

            canvas.Drag(canvas.WindowPointOf(34, 115), canvas.WindowPointOf(54, 115), steps: 4);

            Saved(canvas, card, "Panel.X").ShouldBe(60);
            Saved(canvas, card, "Panel.Width").ShouldBe(180);
            Saved(canvas, card, "Kid.X").ShouldBe(66, tolerance: .01);
            Saved(canvas, card, "Kid.Width").ShouldBe(54, tolerance: .01);
            Saved(canvas, card, "Kid.Y").ShouldBe(20);
            canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
            canvas.Undo();
            canvas.Tree.SnapshotFiles().ShouldMatch(start, "undo");
            canvas.AssertOracles();
        });
    }

    [Theory]
    [InlineData(34, 34, false)]
    [InlineData(246, 196, false)]
    [InlineData(34, 34, true)]
    [InlineData(246, 196, true)]
    public void APercentSize_StaysAsItWas(float handleX, float handleY, bool snapToGrid)
    {
        OnCanvas((canvas, card) =>
        {
            Parent(canvas, card, "percent size");
            bool snap = canvas.Editor.SnapToGrid;
            try
            {
                canvas.Editor.SnapToGrid = snapToGrid;
                Select(canvas, card, "Panel", "Kid");
                canvas.Drag(canvas.WindowPointOf(handleX, handleY), canvas.WindowPointOf(handleX + 63, handleY + 51), steps: 4);
            }
            finally
            {
                canvas.Editor.SnapToGrid = snap;
            }

            Saved(canvas, card, "Panel.Width").ShouldNotBe(200);
            Saved(canvas, card, "Kid.Width").ShouldBe(30);
            Saved(canvas, card, "Kid.Height").ShouldBe(40);
        });
    }

    // The child's share changes the parent's content on every step, and the parent takes it back out of its padding.
    [Fact]
    public void AContentSizedParent_WithItsChildSelected_SnapsItsEdgesToTheGrid()
    {
        OnCanvas((canvas, card) =>
        {
            Parent(canvas, card, "parents sized by their children");
            Select(canvas, card, "Panel", "Kid");

            // Panel is 140 by 80 at 40, 40: its far corner goes from 180, 120 to 210, 145, next to 208, 144.
            DragOnGrid(canvas, canvas.WindowPointOf(186, 126), new Vector(30, 25));

            float[][] after = Boxes(canvas, card);
            after[0].ShouldBe(new[] { 40f, 40f, 168f, 104f }, tolerance: .02);
            after[1].Take(2).ShouldBe(new[] { 120f, 60f }, tolerance: .02);
        });
    }

    [Fact]
    public void AContentSizedElement_ResizedItself_ChangesItsPaddingByTheSnappedDrag()
    {
        OnCanvas((canvas, card) =>
        {
            StateSave state = card.GetDefaultStateOrThrow();
            state.SetValue("Width", 20f, "float");
            state.SetValue("Height", 18f, "float");
            state.SetValue("WidthUnits", DimensionUnitType.RelativeToChildren, nameof(DimensionUnitType));
            state.SetValue("HeightUnits", DimensionUnitType.RelativeToChildren, nameof(DimensionUnitType));
            Refresh(canvas);
            canvas.Tree.Click(canvas.Tree.NodeFor(card));
            canvas.Frame();

            // Panel ends at 240, 190, so the far corner goes from 260, 208 to 290, 233, next to 288, 240.
            DragOnGrid(canvas, canvas.WindowPointOf(266, 214), new Vector(30, 25));

            Saved(canvas, card, "Width").ShouldBe(48);
            Saved(canvas, card, "Height").ShouldBe(50);
        });
    }

    // The stack places the child along Y, so only X is written.
    [Fact]
    public void InAParentThatStacksItsChildren_TheStackKeepsPlacingTheChild()
    {
        OnCanvas((canvas, card) =>
        {
            card.GetDefaultStateOrThrow().SetValue("Panel.ChildrenLayout", ChildrenLayout.TopToBottomStack, nameof(ChildrenLayout));
            Parent(canvas, card, "pixels");
            Select(canvas, card, "Panel", "Kid");

            canvas.Drag(canvas.WindowPointOf(34, 34), canvas.WindowPointOf(54, 49), steps: 4);

            Saved(canvas, card, "Kid.X").ShouldBe(66, tolerance: .01);
            Saved(canvas, card, "Kid.Y").ShouldBe(20);
            Saved(canvas, card, "Kid.Height").ShouldBe(54, tolerance: .01);
        });
    }

    // A line in Kid's component locks its X.
    [Fact]
    public void AChildWhoseXIsLocked_KeepsItsWidthAndMovesWithTheParent()
    {
        OnCanvas((canvas, card) =>
        {
            ComponentSave frame = canvas.Project.AddComponent("Frame");
            canvas.AddInstance(frame, "Mark", "Container", 80, 0, 5, 5);
            frame.GetDefaultStateOrThrow().VariableLists.Add(new VariableListSave<string>
            {
                Name = "VariableReferences", Type = "string", Value = new List<string> { "X = Mark.X" }
            });
            card.GetInstance("Kid")!.BaseType = "Frame";
            Parent(canvas, card, "pixels");
            Select(canvas, card, "Panel", "Kid");

            canvas.Drag(canvas.WindowPointOf(34, 34), canvas.WindowPointOf(54, 49), steps: 4);

            Saved(canvas, card, "Panel.X").ShouldBe(60);
            Saved(canvas, card, "Kid.X").ShouldBe(80);
            Saved(canvas, card, "Kid.Width").ShouldBe(60);
            Saved(canvas, card, "Kid.Height").ShouldBe(54, tolerance: .01);
        });
    }

    private static List<float[][]> DragEveryHandle(CanvasHarness canvas, ComponentSave card, string kind)
    {
        (RawInputModifiers modifiers, Key key, PhysicalKey physicalKey) = kind switch
        {
            "from the center" => (RawInputModifiers.Alt, Key.LeftAlt, PhysicalKey.AltLeft),
            "keep aspect ratio" => (RawInputModifiers.Shift, Key.LeftShift, PhysicalKey.ShiftLeft),
            _ => (RawInputModifiers.None, Key.None, PhysicalKey.None)
        };
        card.GetInstance("Panel")!.Locked = kind == "locked parent";
        card.GetInstance("Kid")!.Locked = kind == "locked middle";
        canvas.Project.Project.RestrictToUnitValues = kind.EndsWith("whole numbers");
        TestAppBuilder.Services.GetRequiredService<IPluginManager>().ProjectPropertySet(nameof(GumProjectSave.RestrictToUnitValues));
        canvas.Tree.SaveAll();
        bool snap = canvas.Editor.SnapToGrid;
        try
        {
            canvas.Editor.SnapToGrid = kind == "grid";
            List<float[][]> toReturn = new List<float[][]>();
            float[][] start = Boxes(canvas, card);
            foreach ((int handleX, int handleY) in Handles)
            {
                Select(canvas, card, kind switch
                {
                    "child selected first" => new[] { "Deep", "Kid", "Panel" },
                    "middle not selected" => new[] { "Panel", "Deep" },
                    _ => Names
                });
                // The handles sit just outside of the objects' boxes. When they are rotated, that is Panel's box, which the
                // others are in, turned about its top left corner.
                float[][] outer = kind == "rotated" ? start.Take(1).ToArray() : start;
                float left = outer.Min(box => box[0]);
                float top = outer.Min(box => box[1]);
                float width = outer.Max(box => box[0] + box[2]) - left;
                float height = outer.Max(box => box[1] + box[3]) - top;
                float x = width / 2 + handleX * (width / 2 + 6);
                float y = height / 2 + handleY * (height / 2 + 6);
                Point from = kind == "rotated" ? canvas.WindowPointOf(left + y, top - x) : canvas.WindowPointOf(left + x, top + y);
                Vector by = kind == "past the other edge" ? new Vector(-handleX * 330, -handleY * 260) : new Vector(20, 15);

                if (modifiers != RawInputModifiers.None)
                {
                    canvas.HoldKey(key, physicalKey, modifiers);
                }
                if (kind.EndsWith("past zero and back"))
                {
                    Vector past = new Vector(-handleX * 330, -handleY * 260);
                    canvas.PressButton(from, modifiers);
                    canvas.DragTo(from + past, modifiers, steps: 4);
                    canvas.DragTo(from + by, modifiers, steps: 4);
                    canvas.ReleaseButton(modifiers);
                }
                else
                {
                    canvas.Drag(from, from + by, modifiers, steps: 4);
                }
                if (modifiers != RawInputModifiers.None)
                {
                    canvas.ReleaseKey(key, physicalKey);
                }

                float[][] after = Boxes(canvas, card);
                after.SelectMany(box => box.Skip(2)).ShouldNotBe(start.SelectMany(box => box.Skip(2)), $"{kind}, handle {(handleX, handleY)} resized nothing");
                toReturn.Add(after);
                canvas.Undo();
                Boxes(canvas, card).SelectMany(box => box).ShouldBe(start.SelectMany(box => box), $"{kind}, handle {(handleX, handleY)} undone");
            }
            return toReturn;
        }
        finally
        {
            canvas.Editor.SnapToGrid = snap;
        }
    }

    private static void Parent(CanvasHarness canvas, ComponentSave card, string kind)
    {
        StateSave state = card.GetDefaultStateOrThrow();
        state.SetValue("Kid.Parent", "Panel", "string");
        state.SetValue("Deep.Parent", "Kid", "string");
        if (kind.StartsWith("parents sized by their children"))
        {
            SetSize("Panel", 20, 20, DimensionUnitType.RelativeToChildren);
            SetSize("Kid", 10, 10, DimensionUnitType.RelativeToChildren);
            // Panel is 140 by 80 and Kid 40 by 40; they stay where they are.
            if (kind.EndsWith("center origin"))
            {
                SetOrigin("Panel", 110, 80, HorizontalAlignment.Center, VerticalAlignment.Center);
                SetOrigin("Kid", 100, 40, HorizontalAlignment.Center, VerticalAlignment.Center);
            }
            else if (kind.EndsWith("bottom right origin"))
            {
                SetOrigin("Panel", 180, 120, HorizontalAlignment.Right, VerticalAlignment.Bottom);
                SetOrigin("Kid", 120, 60, HorizontalAlignment.Right, VerticalAlignment.Bottom);
            }
        }
        else if (kind.StartsWith("height is a percent of the width"))
        {
            state.SetValue("Kid.Height", 75f, "float");
            state.SetValue("Kid.HeightUnits", DimensionUnitType.PercentageOfOtherDimension, nameof(DimensionUnitType));
        }
        switch (kind)
        {
            case "rotated":
                state.SetValue("Panel.Y", 300f, "float");
                state.SetValue("Panel.Rotation", 90f, "float");
                break;
            case "percent size":
                SetSize("Kid", 30, 40, DimensionUnitType.PercentageOfParent);
                SetSize("Deep", 50, 25, DimensionUnitType.PercentageOfParent);
                break;
            case "size relative to parent":
                SetSize("Kid", -140, -90, DimensionUnitType.RelativeToParent);
                SetSize("Deep", -40, -40, DimensionUnitType.RelativeToParent);
                break;
            case "percent position":
                SetPosition("Kid", 40, 20, PositionUnitType.PercentageWidth, PositionUnitType.PercentageHeight);
                SetPosition("Deep", 10, 10, PositionUnitType.PercentageWidth, PositionUnitType.PercentageHeight);
                break;
            case "right and bottom units":
                SetPosition("Kid", -120, -110, PositionUnitType.PixelsFromRight, PositionUnitType.PixelsFromBottom);
                SetPosition("Deep", -30, -40, PositionUnitType.PixelsFromRight, PositionUnitType.PixelsFromBottom);
                break;
            case "center origin":
                SetPosition("Kid", 10, -5, PositionUnitType.PixelsFromCenterX, PositionUnitType.PixelsFromCenterY);
                SetPosition("Deep", -5, 5, PositionUnitType.PixelsFromCenterX, PositionUnitType.PixelsFromCenterY);
                foreach (string name in new[] { "Kid", "Deep" })
                {
                    state.SetValue(name + ".XOrigin", HorizontalAlignment.Center, nameof(HorizontalAlignment));
                    state.SetValue(name + ".YOrigin", VerticalAlignment.Center, nameof(VerticalAlignment));
                }
                break;
        }
        Refresh(canvas);

        void SetSize(string name, float width, float height, DimensionUnitType units)
        {
            state.SetValue(name + ".Width", width, "float");
            state.SetValue(name + ".Height", height, "float");
            state.SetValue(name + ".WidthUnits", units, nameof(DimensionUnitType));
            state.SetValue(name + ".HeightUnits", units, nameof(DimensionUnitType));
        }

        void SetOrigin(string name, float x, float y, HorizontalAlignment xOrigin, VerticalAlignment yOrigin)
        {
            state.SetValue(name + ".X", x, "float");
            state.SetValue(name + ".Y", y, "float");
            state.SetValue(name + ".XOrigin", xOrigin, nameof(HorizontalAlignment));
            state.SetValue(name + ".YOrigin", yOrigin, nameof(VerticalAlignment));
        }

        void SetPosition(string name, float x, float y, PositionUnitType xUnits, PositionUnitType yUnits)
        {
            state.SetValue(name + ".X", x, "float");
            state.SetValue(name + ".Y", y, "float");
            state.SetValue(name + ".XUnits", xUnits, nameof(PositionUnitType));
            state.SetValue(name + ".YUnits", yUnits, nameof(PositionUnitType));
        }
    }

    private static void PlaceWithoutParents(CanvasHarness canvas, ComponentSave card, string kind, float[][] boxes)
    {
        StateSave state = card.GetDefaultStateOrThrow();
        for (int i = 0; i < Names.Length; i++)
        {
            state.SetValue(Names[i] + ".X", boxes[i][0], "float");
            state.SetValue(Names[i] + ".Y", boxes[i][1], "float");
            state.SetValue(Names[i] + ".Width", boxes[i][2], "float");
            state.SetValue(Names[i] + ".Height", boxes[i][3], "float");
            state.SetValue(Names[i] + ".Rotation", kind == "rotated" ? 90f : 0f, "float");
        }
        Refresh(canvas);
    }

    private static void Refresh(CanvasHarness canvas)
    {
        canvas.Tree.SaveAll();
        canvas.Tree.TreeManager.RefreshUi();
        canvas.Wireframe.RefreshAll(forceLayout: true);
        canvas.Frame();
    }

    private static void DragOnGrid(CanvasHarness canvas, Point from, Vector by)
    {
        (bool snap, int gridSize) = (canvas.Editor.SnapToGrid, canvas.Editor.GridSize);
        try
        {
            canvas.Editor.SnapToGrid = true;
            canvas.Editor.GridSize = 16;
            canvas.Drag(from, from + by, steps: 4);
        }
        finally
        {
            canvas.Editor.SnapToGrid = snap;
            canvas.Editor.GridSize = gridSize;
        }
    }

    // Left, top, width and height on the canvas.
    private static float[][] Boxes(CanvasHarness canvas, ComponentSave card) => Names
        .Select(name => canvas.Wireframe.GetRepresentation(card.GetInstance(name)!)!)
        .Select(visual => new[] { visual.GetAbsoluteLeft(), visual.GetAbsoluteTop(), visual.AbsoluteWidth, visual.AbsoluteHeight })
        .ToArray();

    private static double Saved(CanvasHarness canvas, ElementSave card, string name) => (float)canvas.SavedValue(card, name)!;

    private static void Select(CanvasHarness canvas, ElementSave card, params string[] names)
    {
        for (int i = 0; i < names.Length; i++)
        {
            canvas.Tree.Click(canvas.Tree.NodeFor(card.GetInstance(names[i])!), i == 0 ? RawInputModifiers.None : RawInputModifiers.Control);
        }
        canvas.Frame();
    }

    private static void OnCanvas(Action<CanvasHarness, ComponentSave> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            card.GetDefaultStateOrThrow().SetValue("Width", 400f, "float");
            card.GetDefaultStateOrThrow().SetValue("Height", 300f, "float");
            canvas.AddInstance(card, "Panel", "Container", x: 40, y: 40, width: 200, height: 150);
            canvas.AddInstance(card, "Kid", "Container", x: 80, y: 20, width: 60, height: 60);
            canvas.AddInstance(card, "Deep", "Container", x: 10, y: 10, width: 20, height: 20);
            scenario(canvas, card);
        });
    }
}
