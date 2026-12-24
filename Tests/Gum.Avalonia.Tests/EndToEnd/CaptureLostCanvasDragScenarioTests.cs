using Avalonia;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Presentation.Tests;
using Gum.Wireframe;
using RenderingLibrary.Math.Geometry;
using Shouldly;
using Color = System.Drawing.Color;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A canvas gesture whose button is still held when the canvas loses the pointer capture ends as if the button was
/// released there: with the canvas still focused, and without focus as after Alt+Tab, when no click is seen (#9724).
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class CaptureLostCanvasDragScenarioTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Move(bool keepsFocus) => OnCard((canvas, card) =>
    {
        InstanceSave box = canvas.AddInstance(card, "Box", "Container", x: 40, y: 40, width: 80, height: 60);
        Select(canvas, box);
        using CapturedToolLog log = new CapturedToolLog();

        ShouldEndAsOneUndoStep(canvas, canvas.WindowPointOf(80, 70), new Vector(37, 21), keepsFocus);

        log.Lines("gesture.captureLost").ShouldHaveSingleItem().ShouldContain("left True");

        canvas.SavedValue(card, "Box.X").ShouldBe(77f);
        canvas.SavedValue(card, "Box.Y").ShouldBe(61f);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Resize(bool keepsFocus) => OnCard((canvas, card) =>
    {
        InstanceSave box = canvas.AddInstance(card, "Box", "Container", x: 40, y: 40, width: 200, height: 150);
        Select(canvas, box);

        ShouldEndAsOneUndoStep(canvas, canvas.WindowPointOf(246, 196), new Vector(20, 15), keepsFocus);

        canvas.SavedValue(card, "Box.Width").ShouldBe(220f);
    });

    [Fact]
    public void Rotate() => OnCard((canvas, card) =>
    {
        InstanceSave box = canvas.AddInstance(card, "Box", "Rectangle", x: 100, y: 100, width: 80, height: 40);
        Select(canvas, box);

        ShouldEndAsOneUndoStep(canvas, canvas.WindowPointOf(204, 100), new Vector(-104, -100), keepsFocus: false);
    });

    [Fact]
    public void PolygonPoint() => OnCard((canvas, card) =>
    {
        Select(canvas, canvas.AddInstance(card, "Shape", "Polygon", x: 100, y: 100));

        ShouldEndAsOneUndoStep(canvas, canvas.WindowPointOf(132, 132), new Vector(20, 10), keepsFocus: false);
    });

    [Fact]
    public void PolygonScale() => OnCard((canvas, card) =>
    {
        Select(canvas, canvas.AddInstance(card, "Shape", "Polygon", x: 100, y: 100));

        ShouldEndAsOneUndoStep(canvas, canvas.WindowPointOf(90, 116), new Vector(-16, 0), keepsFocus: false);
    });

    // Below the card, whose body would be moved instead.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Marquee_SelectsWhatItCovers_AndTheNextClickIsAnOrdinaryOne(bool keepsFocus) => OnCard((canvas, card) =>
    {
        InstanceSave first = canvas.AddInstance(card, "First", "Rectangle", x: 200, y: 350, width: 40, height: 40);
        InstanceSave second = canvas.AddInstance(card, "Second", "Rectangle", x: 300, y: 350, width: 40, height: 40);
        Select(canvas, first);

        canvas.PressButton(canvas.WindowPointOf(280, 330));
        canvas.DragTo(canvas.WindowPointOf(350, 370));
        IsMarqueeShowing().ShouldBeTrue();
        LoseCapture(canvas, keepsFocus);

        IsMarqueeShowing().ShouldBeFalse();
        canvas.Tree.SelectedState.SelectedInstances.ShouldBe(new[] { second });
        canvas.Canvas.Focus();
        canvas.DragTo(canvas.WindowPointOf(210, 400));
        IsMarqueeShowing().ShouldBeFalse("the button is still held, but the canvas let go of it");
        canvas.ReleaseButton();
        canvas.Tree.SelectedState.SelectedInstances.ShouldBe(new[] { second });

        canvas.Click(canvas.WindowPointOf(200, 370));
        canvas.Tree.SelectedState.SelectedInstances.ShouldBe(new[] { first });
        canvas.AssertOracles();
    });

    [Fact]
    public void MiddleButtonPan_StopsWhereItIs() => OnCard((canvas, card) =>
    {
        Point from = canvas.WindowPointOf(300, 200);
        float start = canvas.Camera.X;
        canvas.PressButton(from, button: MouseButton.Middle);
        canvas.DragTo(from + new Vector(-40, -20), button: MouseButton.Middle);
        LoseCapture(canvas, keepsFocus: true);
        float panned = canvas.Camera.X;
        panned.ShouldBe(start + 40, tolerance: .5f);

        canvas.DragTo(from + new Vector(-90, -20), button: MouseButton.Middle);

        canvas.Camera.X.ShouldBe(panned);
        canvas.ReleaseButton(button: MouseButton.Middle);
        canvas.Drag(from, from + new Vector(-40, 0), button: MouseButton.Middle);
        canvas.Camera.X.ShouldBe(panned + 40, tolerance: .5f);
    });

    [Fact]
    public void RulerGuide_StaysWhereItIs() => OnCard((canvas, card) =>
    {
        Point from = canvas.WindowPointOf(100, 100);
        canvas.TopRuler.GuideValues = [100];
        canvas.PressButton(from);
        canvas.DragTo(from + new Vector(30, 0));
        float moved = canvas.TopRuler.GuideValues.Single();
        moved.ShouldBeGreaterThan(110);
        LoseCapture(canvas, keepsFocus: true);

        canvas.DragTo(from + new Vector(70, 0));
        canvas.ReleaseButton();

        canvas.TopRuler.GuideValues.Single().ShouldBe(moved);
    });

    private static void ShouldEndAsOneUndoStep(CanvasHarness canvas, Point from, Vector by, bool keepsFocus)
    {
        ProjectFileSnapshot files = canvas.Tree.SnapshotFiles();
        int steps = canvas.Tree.UndoManager.History.Actions.Count;
        List<InstanceSave> selected = canvas.Tree.SelectedState.SelectedInstances.ToList();
        string start = Shown(canvas);

        canvas.PressButton(from);
        canvas.DragTo(from + by, steps: 5);
        string dragged = Shown(canvas);
        dragged.ShouldNotBe(start, "the drag changed nothing");
        LoseCapture(canvas, keepsFocus);
        ShouldBeDone("after the capture was lost");

        canvas.Canvas.Focus();
        canvas.DragTo(from + by * 2, steps: 5);
        ShouldBeDone("after moving on with the button down");
        canvas.ReleaseButton();
        canvas.Frame();
        ShouldBeDone("after the release");

        ProjectFileSnapshot saved = canvas.Tree.SnapshotFiles();
        canvas.Undo();
        Shown(canvas).ShouldBe(start, "after undo");
        canvas.Tree.SnapshotFiles().ShouldMatch(files, "after undo");
        canvas.Redo();
        canvas.Tree.SnapshotFiles().ShouldMatch(saved, "after redo");
        canvas.AssertOracles();

        void ShouldBeDone(string when)
        {
            Shown(canvas).ShouldBe(dragged, when);
            canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1, when);
            canvas.Tree.SelectedState.SelectedInstances.ShouldBe(selected, when);
        }
    }

    private static void LoseCapture(CanvasHarness canvas, bool keepsFocus)
    {
        if (!keepsFocus)
        {
            canvas.SnapToGridCheckBox.Focus();
            canvas.Canvas.IsFocused.ShouldBeFalse();
        }
        canvas.Input.LosePointerCapture();
        canvas.Frame();
    }

    private static string Shown(CanvasHarness canvas) => string.Join("\n", canvas.Wireframe.AllIpsos.Select(ipso =>
        $"{ipso.Name}: {ipso.AbsoluteX}, {ipso.AbsoluteY}, {ipso.AbsoluteWidth}, {ipso.AbsoluteHeight}, {ipso.Rotation} {Points(ipso)}"));

    private static string Points(GraphicalUiElement ipso) => ipso.GetOutlinePolygon() is { } polygon
        ? string.Join(" ", Enumerable.Range(0, polygon.PointCount).Select(polygon.PointAt))
        : "";

    private static bool IsMarqueeShowing() => ShapeManager.Self.Rectangles.Any(rectangle => rectangle.Visible && rectangle.Color.ToArgb() == Color.DodgerBlue.ToArgb());

    private static void Select(CanvasHarness canvas, InstanceSave instance)
    {
        canvas.Tree.Click(canvas.Tree.NodeFor(instance));
        canvas.Frame();
    }

    private static void OnCard(Action<CanvasHarness, ComponentSave> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            card.GetDefaultStateOrThrow().SetValue("Width", 400f, "float");
            card.GetDefaultStateOrThrow().SetValue("Height", 300f, "float");
            scenario(canvas, card);
        });
    }
}
