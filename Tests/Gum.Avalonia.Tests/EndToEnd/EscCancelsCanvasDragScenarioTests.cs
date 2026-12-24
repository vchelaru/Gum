using Avalonia;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Services.Dialogs;
using Gum.Wireframe;
using RenderingLibrary.Math.Geometry;
using Shouldly;
using ToolsUtilities;
using Color = System.Drawing.Color;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Esc while a canvas drag's button is down puts everything back as it was before the press: the project in memory, the
/// canvas and the Variables tab. The release then saves nothing and adds no undo step, and the same drag made again works.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class EscCancelsCanvasDragScenarioTests
{
    [Fact]
    public void Move_OfAParentAndItsChild() => OnCard((canvas, card) =>
    {
        InstanceSave panel = canvas.AddInstance(card, "Panel", "Container", x: 40, y: 40, width: 200, height: 150);
        InstanceSave kid = canvas.AddInstance(card, "Kid", "Container", x: 40, y: 20, width: 60, height: 60);
        card.GetDefaultStateOrThrow().SetValue("Kid.Parent", "Panel", "string");
        Select(canvas, panel, kid);

        ShouldCancel(canvas, card, "X", canvas.WindowPointOf(60, 170), new Vector(37, 21));
    });

    [Fact]
    public void Resize_OfAParentAndItsChild() => OnCard((canvas, card) =>
    {
        InstanceSave panel = canvas.AddInstance(card, "Panel", "Container", x: 40, y: 40, width: 200, height: 150);
        InstanceSave kid = canvas.AddInstance(card, "Kid", "Container", x: 80, y: 20, width: 60, height: 60);
        card.GetDefaultStateOrThrow().SetValue("Kid.Parent", "Panel", "string");
        Select(canvas, panel, kid);

        ShouldCancel(canvas, card, null, canvas.WindowPointOf(246, 196), new Vector(20, 15));
    });

    // Shift snaps the angle, and Esc has to work while it is held.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rotate(bool holdsShift) => OnCard((canvas, card) =>
    {
        InstanceSave box = canvas.AddInstance(card, "Box", "Rectangle", x: 100, y: 100, width: 80, height: 40);
        Select(canvas, box);

        ShouldCancel(canvas, card, "Rotation", canvas.WindowPointOf(204, 100), new Vector(-104, -100), holdsShift);
    });

    [Fact]
    public void PolygonPoint_Move() => OnCard((canvas, card) =>
    {
        Select(canvas, canvas.AddInstance(card, "Shape", "Polygon", x: 100, y: 100));

        ShouldCancel(canvas, card, null, canvas.WindowPointOf(132, 132), new Vector(20, 10));
    });

    // The press on an edge's middle adds the point, before any movement.
    [Theory]
    [InlineData(0)]
    [InlineData(-20)]
    public void PolygonPoint_Add(double dragY) => OnCard((canvas, card) =>
    {
        Select(canvas, canvas.AddInstance(card, "Shape", "Polygon", x: 100, y: 100));

        ShouldCancel(canvas, card, null, canvas.WindowPointOf(116, 100), new Vector(0, dragY));
    });

    // The added point was selected, and Delete takes a selected point before the instance.
    [Fact]
    public void PolygonPoint_Add_LeavesNoPointSelected() => OnCard((canvas, card) =>
    {
        Select(canvas, canvas.AddInstance(card, "Shape", "Polygon", x: 100, y: 100));

        canvas.PressButton(canvas.WindowPointOf(116, 100));
        PressEsc(canvas, RawInputModifiers.None);
        canvas.ReleaseButton();
        canvas.Tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
        canvas.Press(Key.Delete, PhysicalKey.Delete);

        card.GetInstance("Shape").ShouldBeNull();
    });

    // The left handle changes the points and X.
    [Fact]
    public void PolygonScale() => OnCard((canvas, card) =>
    {
        Select(canvas, canvas.AddInstance(card, "Shape", "Polygon", x: 100, y: 100));

        ShouldCancel(canvas, card, "X", canvas.WindowPointOf(90, 116), new Vector(-16, 0));
    });

    // The drag adds X and Y to On, copies them into Off, where X is there but not set, and moves Back through its line.
    [Fact]
    public void Move_InACategoryStateWithALine() => OnCard((canvas, card) =>
    {
        InstanceSave front = canvas.AddInstance(card, "Front", "Container", x: 100, y: 100, width: 80, height: 40);
        canvas.AddInstance(card, "Back", "Container", x: 5, y: 200, width: 80, height: 40);
        StateSaveCategory category = canvas.Project.AddCategory(card, "Mode");
        StateSave on = canvas.Project.AddState(card, category, "On");
        StateSave off = canvas.Project.AddState(card, category, "Off");
        on.SetValue("Back.X", 100f, "float");
        off.SetValue("Back.X", 5f, "float");
        on.VariableLists.Add(new VariableListSave<string> { Name = "Back.VariableReferences", Type = "string", Value = { "X = Front.X" } });
        off.VariableLists.Add(new VariableListSave<string> { Name = "Back.VariableReferences", Type = "string" });
        off.Variables.Add(new VariableSave { Name = "Front.X", Type = "float", Value = null, SetsValue = false });
        canvas.Tree.SaveAll();
        canvas.Tree.TreeManager.RefreshUi();
        canvas.Tree.Click(canvas.Tree.NodeFor(front));
        canvas.Tree.Grid.Select(on);
        canvas.Tree.Grid.Select(front);
        canvas.Frame();

        ShouldCancel(canvas, card, "X", canvas.WindowPointOf(140, 120), new Vector(20, 10));
    });

    // Below the card, whose body would be moved instead.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Marquee_KeepsTheSelection(bool holdsShift) => OnCard((canvas, card) =>
    {
        InstanceSave first = canvas.AddInstance(card, "First", "Rectangle", x: 200, y: 350, width: 40, height: 40);
        InstanceSave second = canvas.AddInstance(card, "Second", "Rectangle", x: 300, y: 350, width: 40, height: 40);
        Select(canvas, first);
        ProjectFileSnapshot files = canvas.Tree.SnapshotFiles();
        RawInputModifiers modifiers = HoldShift(canvas, holdsShift);

        canvas.PressButton(canvas.WindowPointOf(280, 330), modifiers);
        canvas.DragTo(canvas.WindowPointOf(350, 370), modifiers);
        IsMarqueeShowing().ShouldBeTrue();
        PressEsc(canvas, modifiers);

        IsMarqueeShowing().ShouldBeFalse();
        canvas.DragTo(canvas.WindowPointOf(360, 410), modifiers);
        IsMarqueeShowing().ShouldBeFalse();
        canvas.ReleaseButton(modifiers);
        canvas.Frame();
        canvas.Tree.SelectedState.SelectedInstances.ShouldBe(new[] { first });
        canvas.Tree.SnapshotFiles().ShouldMatch(files, "the canceled marquee");

        canvas.Drag(canvas.WindowPointOf(280, 330), canvas.WindowPointOf(350, 370), modifiers);
        canvas.Tree.SelectedState.SelectedInstances.ShouldBe(holdsShift ? new[] { first, second } : new[] { second }, ignoreOrder: true);
        ReleaseShift(canvas, holdsShift);
        canvas.AssertOracles();
    });

    // field is a row of the Variables tab that shows the drag's change.
    private static void ShouldCancel(CanvasHarness canvas, ComponentSave card, string? field, Point from, Vector by, bool holdsShift = false)
    {
        ProjectFileSnapshot files = canvas.Tree.SnapshotFiles();
        int steps = canvas.Tree.UndoManager.History.Actions.Count;
        List<InstanceSave> selected = canvas.Tree.SelectedState.SelectedInstances.ToList();
        string memory = Memory(card);
        string shown = Shown(canvas);
        string? fieldText = FieldText();
        RawInputModifiers modifiers = HoldShift(canvas, holdsShift);

        canvas.PressButton(from, modifiers);
        canvas.DragTo(from + by, modifiers, steps: 5);
        canvas.Canvas.IsFocused.ShouldBeTrue("the press gives the canvas the keyboard");
        Shown(canvas).ShouldNotBe(shown, "the drag changed nothing");
        if (field != null)
        {
            FieldText().ShouldNotBe(fieldText);
        }
        PressEsc(canvas, modifiers);
        ShouldBeAsBefore("after Esc");

        canvas.DragTo(from + by * 2, modifiers, steps: 5);
        ShouldBeAsBefore("after moving on with the button down");
        canvas.ReleaseButton(modifiers);
        canvas.Frame();
        ShouldBeAsBefore("after the release");

        canvas.Drag(from, from + by, modifiers, steps: 5);
        ReleaseShift(canvas, holdsShift);
        Shown(canvas).ShouldNotBe(shown, "the next drag");
        canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1, "the next drag");
        canvas.Undo();
        canvas.Tree.SnapshotFiles().ShouldMatch(files, "undoing the next drag");
        canvas.AssertOracles();

        void ShouldBeAsBefore(string when)
        {
            Memory(card).ShouldBe(memory, when);
            Shown(canvas).ShouldBe(shown, when);
            FieldText().ShouldBe(fieldText, when);
            canvas.Tree.SnapshotFiles().ShouldMatch(files, when);
            canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(steps, when);
            canvas.Tree.SelectedState.SelectedInstances.ShouldBe(selected, when);
        }

        string? FieldText()
        {
            if (field == null)
            {
                return null;
            }
            canvas.Tree.Grid.Settle();
            string row = canvas.Tree.Grid.ShownMemberNames().First(name => name == field || name.EndsWith("." + field));
            return canvas.Tree.Grid.FieldText(row);
        }
    }

    private static string Memory(ComponentSave card)
    {
        FileManager.XmlSerialize(card, out string text);
        return text;
    }

    private static string Shown(CanvasHarness canvas) => string.Join("\n", canvas.Wireframe.AllIpsos.Select(ipso =>
        $"{ipso.Name}: {ipso.AbsoluteX}, {ipso.AbsoluteY}, {ipso.AbsoluteWidth}, {ipso.AbsoluteHeight}, {ipso.Rotation} {Points(ipso)}"));

    private static string Points(GraphicalUiElement ipso) => ipso.GetOutlinePolygon() is { } polygon
        ? string.Join(" ", Enumerable.Range(0, polygon.PointCount).Select(polygon.PointAt))
        : "";

    private static bool IsMarqueeShowing() => ShapeManager.Self.Rectangles.Any(rectangle => rectangle.Visible && rectangle.Color.ToArgb() == Color.DodgerBlue.ToArgb());

    private static void PressEsc(CanvasHarness canvas, RawInputModifiers modifiers) => canvas.Press(Key.Escape, PhysicalKey.Escape, modifiers);

    private static RawInputModifiers HoldShift(CanvasHarness canvas, bool holdsShift)
    {
        if (!holdsShift)
        {
            return RawInputModifiers.None;
        }
        canvas.HoldKey(Key.LeftShift, PhysicalKey.ShiftLeft, RawInputModifiers.Shift);
        return RawInputModifiers.Shift;
    }

    private static void ReleaseShift(CanvasHarness canvas, bool holdsShift)
    {
        if (holdsShift)
        {
            canvas.ReleaseKey(Key.LeftShift, PhysicalKey.ShiftLeft);
        }
    }

    private static void Select(CanvasHarness canvas, params InstanceSave[] instances)
    {
        canvas.Tree.SaveAll();
        canvas.Tree.TreeManager.RefreshUi();
        canvas.Wireframe.RefreshAll(forceLayout: true);
        for (int i = 0; i < instances.Length; i++)
        {
            canvas.Tree.Click(canvas.Tree.NodeFor(instances[i]), i == 0 ? RawInputModifiers.None : RawInputModifiers.Control);
        }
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
