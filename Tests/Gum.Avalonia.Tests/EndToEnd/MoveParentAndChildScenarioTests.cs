using Avalonia;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.Wireframe;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Moving a selection that holds a parent and what is inside it: the inner ones move with the parent, so their own
/// position stays. Deep is in Kid, which is in Panel.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class MoveParentAndChildScenarioTests
{
    /// <summary>The last selected is the one dragged. <paramref name="moved"/> is what gets the movement.</summary>
    [Theory]
    [InlineData("Panel,Kid", null, "Panel", true)]
    [InlineData("Panel,Kid", null, "Panel", false)]
    [InlineData("Kid,Panel", null, "Panel", true)]
    [InlineData("Panel,Deep", null, "Panel", true)]
    [InlineData("Panel,Deep", null, "Panel", false)]
    [InlineData("Panel,Kid,Deep", null, "Panel", true)]
    [InlineData("Panel,Kid", "Panel", "Kid", true)]
    [InlineData("Panel,Kid", "Panel", "Kid", false)]
    [InlineData("Panel,Kid,Deep", "Kid", "Panel", true)]
    public void Move_ChangesOnlyTheTopmostUnlockedOne_InOneUndoStep(string selection, string? locked, string moved, bool isDrag)
    {
        OnCanvas((canvas, card) =>
        {
            Parent(canvas, card);
            if (locked != null)
            {
                card.GetInstance(locked)!.Locked = true;
            }
            canvas.Tree.SaveAll();
            string[] names = selection.Split(',');
            Select(canvas, card, names);
            ProjectFileSnapshot start = canvas.Tree.SnapshotFiles();
            int steps = canvas.Tree.UndoManager.History.Actions.Count;
            Dictionary<string, float> expected = new[] { "Panel", "Kid", "Deep" }.ToDictionary(name => name, name => Saved(canvas, card, name + ".X"));
            GraphicalUiElement kid = canvas.Wireframe.GetRepresentation(card.GetInstance("Kid")!)!;
            float kidLeft = kid.AbsoluteX;

            float distance = isDrag ? 17 : 1;
            if (isDrag)
            {
                Drag(canvas, card, names.Last(), 17, 0);
            }
            else
            {
                canvas.Press(Key.Right, PhysicalKey.ArrowRight);
            }

            expected[moved] += distance;
            foreach ((string name, float x) in expected)
            {
                Saved(canvas, card, name + ".X").ShouldBe(x, name);
            }
            canvas.Wireframe.GetRepresentation(card.GetInstance("Kid")!)!.AbsoluteX.ShouldBe(kidLeft + distance);
            canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
            canvas.Undo();
            canvas.Tree.SnapshotFiles().ShouldMatch(start, "undo");
            canvas.AssertOracles();
        });
    }

    // Kid sits in the inner container of Panel's component, which stacks it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Move_InAParentThatStacksItsChildren_KeepsTheChildsOwnPosition(bool isDrag)
    {
        OnCanvas((canvas, card) =>
        {
            ComponentSave frame = AddFrame(canvas, card);
            canvas.AddInstance(frame, "Inner", "Container", 0, 0, 200, 150);
            StateSave state = frame.GetDefaultStateOrThrow();
            state.SetValue("Inner.ChildrenLayout", ChildrenLayout.TopToBottomStack, nameof(ChildrenLayout));
            state.SetValue("DefaultChildContainer", "Inner", "string");
            Parent(canvas, card);
            canvas.Wireframe.GetRepresentation(card.GetInstance("Kid")!)!.Parent!.Name.ShouldBe("Inner");
            Select(canvas, card, "Panel", "Kid");

            if (isDrag)
            {
                Drag(canvas, card, "Kid", 17, 9);
            }
            else
            {
                canvas.Press(Key.Down, PhysicalKey.ArrowDown);
            }

            Saved(canvas, card, "Panel.Y").ShouldBe(isDrag ? 49 : 41);
            Saved(canvas, card, "Kid.X").ShouldBe(80);
            Saved(canvas, card, "Kid.Y").ShouldBe(20);
        });
    }

    // A line in Panel's component locks its X, so Panel carries Kid along Y only.
    [Fact]
    public void Drag_WithTheParentsXLocked_MovesTheChildAlongX()
    {
        OnCanvas((canvas, card) =>
        {
            ComponentSave frame = AddFrame(canvas, card);
            canvas.AddInstance(frame, "Mark", "Container", 40, 0, 5, 5);
            frame.GetDefaultStateOrThrow().VariableLists.Add(new VariableListSave<string>
            {
                Name = "VariableReferences", Type = "string", Value = new List<string> { "X = Mark.X" }
            });
            Parent(canvas, card);
            Select(canvas, card, "Panel", "Kid");

            Drag(canvas, card, "Kid", 17, 9);

            Saved(canvas, card, "Panel.X").ShouldBe(40);
            Saved(canvas, card, "Panel.Y").ShouldBe(49);
            Saved(canvas, card, "Kid.X").ShouldBe(97);
            Saved(canvas, card, "Kid.Y").ShouldBe(20);
        });
    }

    // Kid is selected first, but Panel is what moves, and Panel's own parent is not rotated.
    [Fact]
    public void Drag_WithARotatedParent_FollowsTheCursor()
    {
        OnCanvas((canvas, card) =>
        {
            RotatePanel(canvas, card);
            Select(canvas, card, "Kid", "Panel");

            canvas.Drag(canvas.WindowPointOf(180, 200), canvas.WindowPointOf(197, 200), steps: 4);

            Saved(canvas, card, "Panel.X").ShouldBe(57);
            Saved(canvas, card, "Panel.Y").ShouldBe(240);
            Saved(canvas, card, "Kid.X").ShouldBe(80);
            Saved(canvas, card, "Kid.Y").ShouldBe(20);
        });
    }

    // Panel stays, so the drag is turned into its rotated space whichever is selected first.
    [Theory]
    [InlineData("Panel,Kid", false)]
    [InlineData("Kid,Panel", false)]
    [InlineData("Panel,Kid", true)]
    public void Drag_WithARotatedParentThatCannotMove_MovesTheChildWithTheCursor(string selection, bool isLockedByReferences)
    {
        OnCanvas((canvas, card) =>
        {
            if (isLockedByReferences)
            {
                ComponentSave frame = AddFrame(canvas, card);
                canvas.AddInstance(frame, "Mark", "Container", 40, 240, 5, 5);
                frame.GetDefaultStateOrThrow().VariableLists.Add(new VariableListSave<string>
                {
                    Name = "VariableReferences", Type = "string", Value = new List<string> { "X = Mark.X", "Y = Mark.Y" }
                });
            }
            Parent(canvas, card);
            card.GetInstance("Panel")!.Locked = !isLockedByReferences;
            card.GetDefaultStateOrThrow().SetValue("Panel.Y", 240f, "float");
            card.GetDefaultStateOrThrow().SetValue("Panel.Rotation", 90f, "float");
            canvas.Tree.SaveAll();
            canvas.Wireframe.RefreshAll(forceLayout: true);
            Select(canvas, card, selection.Split(','));
            GraphicalUiElement kid = canvas.Wireframe.GetRepresentation(card.GetInstance("Kid")!)!;
            (float x, float y) = (kid.AbsoluteX, kid.AbsoluteY);

            // Kid spans 60..120 by 100..160 on the canvas.
            canvas.Drag(canvas.WindowPointOf(105, 115), canvas.WindowPointOf(145, 139), steps: 4);

            kid = canvas.Wireframe.GetRepresentation(card.GetInstance("Kid")!)!;
            kid.AbsoluteX.ShouldBe(x + 40, tolerance: 1);
            kid.AbsoluteY.ShouldBe(y + 24, tolerance: 1);
            Saved(canvas, card, "Panel.X").ShouldBe(40);
            Saved(canvas, card, "Panel.Y").ShouldBe(240);
        });
    }

    // A line in Panel's component locks its X. Panel is turned, so Kid's Y is what makes up for it.
    [Theory]
    [InlineData("Panel,Kid")]
    [InlineData("Kid,Panel")]
    public void Drag_WithARotatedParentWhoseXIsLocked_KeepsTheChildUnderTheCursor(string selection)
    {
        OnCanvas((canvas, card) =>
        {
            ComponentSave frame = AddFrame(canvas, card);
            canvas.AddInstance(frame, "Mark", "Container", 40, 0, 5, 5);
            frame.GetDefaultStateOrThrow().VariableLists.Add(new VariableListSave<string>
            {
                Name = "VariableReferences", Type = "string", Value = new List<string> { "X = Mark.X" }
            });
            RotatePanel(canvas, card);
            Select(canvas, card, selection.Split(','));

            // Kid spans 60..120 by 100..160 on the canvas.
            canvas.Drag(canvas.WindowPointOf(105, 115), canvas.WindowPointOf(122, 124), steps: 4);

            Saved(canvas, card, "Panel.X").ShouldBe(40);
            Saved(canvas, card, "Panel.Y").ShouldBe(249);
            Saved(canvas, card, "Kid.X").ShouldBe(80);
            Saved(canvas, card, "Kid.Y").ShouldBe(37);
        });
    }

    [Fact]
    public void ArrowKey_InARotatedParent_FollowsTheScreen_InOneUndoStep()
    {
        OnCanvas((canvas, card) =>
        {
            RotatePanel(canvas, card);
            Select(canvas, card, "Kid");
            ProjectFileSnapshot start = canvas.Tree.SnapshotFiles();
            float left = canvas.Wireframe.GetRepresentation(card.GetInstance("Kid")!)!.AbsoluteX;

            canvas.Press(Key.Right, PhysicalKey.ArrowRight);

            canvas.Wireframe.GetRepresentation(card.GetInstance("Kid")!)!.AbsoluteX.ShouldBe(left + 1);
            Saved(canvas, card, "Kid.X").ShouldBe(80);
            Saved(canvas, card, "Kid.Y").ShouldBe(21);
            canvas.Undo();
            canvas.Tree.SnapshotFiles().ShouldMatch(start, "undo");
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Drag_WithSnapping_LeavesTheCarriedChildAlone(bool isGrid)
    {
        OnCanvas((canvas, card) =>
        {
            Parent(canvas, card);
            card.GetDefaultStateOrThrow().SetValue("Kid.X", 80.4f, "float");
            card.GetDefaultStateOrThrow().SetValue("Panel.X", 40.4f, "float");
            canvas.Tree.SaveAll();
            canvas.Wireframe.RefreshAll(forceLayout: true);
            Select(canvas, card, "Panel", "Kid");
            bool snap = canvas.Editor.SnapToGrid;
            try
            {
                canvas.Editor.SnapToGrid = isGrid;
                SetRestrictToUnitValues(canvas, !isGrid);

                Drag(canvas, card, "Kid", 37, 0);

                float panel = Saved(canvas, card, "Panel.X");
                panel.ShouldBe(MathF.Round(panel));
                panel.ShouldBeGreaterThan(45);
                Saved(canvas, card, "Kid.X").ShouldBe(80.4f);
            }
            finally
            {
                canvas.Editor.SnapToGrid = snap;
            }
        });
    }

    // A resize changes the child's own size too, so it is rounded like any other.
    [Fact]
    public void Resize_RoundsTheChildToo()
    {
        OnCanvas((canvas, card) =>
        {
            Parent(canvas, card);
            card.GetDefaultStateOrThrow().SetValue("Kid.X", 80.4f, "float");
            card.GetDefaultStateOrThrow().SetValue("Kid.Width", 60.4f, "float");
            canvas.Tree.SaveAll();
            canvas.Wireframe.RefreshAll(forceLayout: true);
            SetRestrictToUnitValues(canvas, true);
            Select(canvas, card, "Panel", "Kid");

            canvas.Drag(canvas.WindowPointOf(246, 196), canvas.WindowPointOf(266, 206), steps: 4);

            Saved(canvas, card, "Panel.Width").ShouldBeGreaterThan(210);
            Saved(canvas, card, "Kid.X").ShouldBe(80);
            float width = Saved(canvas, card, "Kid.Width");
            width.ShouldBe(MathF.Round(width));
        });
    }

    private static void SetRestrictToUnitValues(CanvasHarness canvas, bool value)
    {
        canvas.Project.Project.RestrictToUnitValues = value;
        TestAppBuilder.Services.GetRequiredService<IPluginManager>().ProjectPropertySet(nameof(GumProjectSave.RestrictToUnitValues));
    }

    private static float Saved(CanvasHarness canvas, ElementSave card, string name) => (float)canvas.SavedValue(card, name)!;

    // Pressed in the lower right part, which nothing inside covers.
    private static void Drag(CanvasHarness canvas, ElementSave card, string name, float x, float y)
    {
        GraphicalUiElement visual = canvas.Wireframe.GetRepresentation(card.GetInstance(name)!)!;
        Point start = canvas.WindowPointOf(visual.AbsoluteX + visual.AbsoluteWidth * .7f, visual.AbsoluteY + visual.AbsoluteHeight * .7f);
        canvas.Drag(start, start + new Point(x, y), steps: 4);
    }

    private static void Select(CanvasHarness canvas, ElementSave card, params string[] names)
    {
        for (int i = 0; i < names.Length; i++)
        {
            canvas.Tree.Click(canvas.Tree.NodeFor(card.GetInstance(names[i])!), i == 0 ? RawInputModifiers.None : RawInputModifiers.Control);
        }
        canvas.Frame();
    }

    // Drops Kid on Panel and Deep on Kid in the tree.
    private static void Parent(CanvasHarness canvas, ElementSave card)
    {
        canvas.Tree.SaveAll();
        canvas.Tree.TreeManager.RefreshUi();
        canvas.Tree.Click(canvas.Tree.NodeFor(card));
        canvas.Tree.Drag(canvas.Tree.NodeFor(card.GetInstance("Kid")!), canvas.Tree.NodeFor(card.GetInstance("Panel")!)).ShouldBe(DragDropEffects.Move);
        canvas.Tree.Drag(canvas.Tree.NodeFor(card.GetInstance("Deep")!), canvas.Tree.NodeFor(card.GetInstance("Kid")!)).ShouldBe(DragDropEffects.Move);
        canvas.Wireframe.RefreshAll(forceLayout: true);
        canvas.Frame();
    }

    // Parent, with Panel turned a quarter and lowered so it stays on the canvas.
    private static void RotatePanel(CanvasHarness canvas, ElementSave card)
    {
        Parent(canvas, card);
        card.GetDefaultStateOrThrow().SetValue("Panel.Y", 240f, "float");
        card.GetDefaultStateOrThrow().SetValue("Panel.Rotation", 90f, "float");
        canvas.Tree.SaveAll();
        canvas.Wireframe.RefreshAll(forceLayout: true);
    }

    private static ComponentSave AddFrame(CanvasHarness canvas, ElementSave card)
    {
        ComponentSave frame = canvas.Project.AddComponent("Frame");
        card.GetInstance("Panel")!.BaseType = "Frame";
        return frame;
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
