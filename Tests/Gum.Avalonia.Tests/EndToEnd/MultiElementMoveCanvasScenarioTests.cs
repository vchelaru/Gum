using Avalonia.Input;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Presentation.Tests;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Arrow keys and canvas drags with instances of two components selected (#9548). The canvas shows only
/// Card; Panel's instance moves by the same amount, in Panel.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class MultiElementMoveCanvasScenarioTests
{
    [Fact]
    public void ArrowKeys_MoveEachInstanceInItsOwnElement_AsOneStepAndOneSavePerFile()
    {
        OnCanvas((canvas, front, back) =>
        {
            Select(canvas, front, back);
            ProjectFileSnapshot start = canvas.Tree.SnapshotFiles();
            int steps = Steps(canvas);
            int output = canvas.Tree.OutputWritten.Length;

            canvas.Press(Key.Right, PhysicalKey.ArrowRight);

            ShouldBeAt(canvas, front, 41, 40);
            ShouldBeAt(canvas, back, 21, 30);
            front.ParentContainer!.GetDefaultStateOrThrow().Variables.ShouldNotContain(variable => variable.SourceObject == "Back");
            string written = canvas.Tree.OutputWritten.Substring(output);
            Saves(written, "Card").ShouldBe(1);
            Saves(written, "Panel").ShouldBe(1);
            ShouldUndoAndRedo(canvas, start, steps);
        });
    }

    // A tenth of Panel's 200 pixels is 10 percent there; the canvas's Card is 400 wide.
    [Fact]
    public void ArrowKeys_ConvertUnits_WithTheParentOfTheInstancesOwnElement()
    {
        OnCanvas((canvas, front, back) =>
        {
            foreach (InstanceSave instance in new[] { front, back })
            {
                instance.ParentContainer!.GetDefaultStateOrThrow().SetValue(instance.Name + ".XUnits", PositionUnitType.PercentageWidth, "PositionUnitType");
            }
            canvas.Tree.SaveAll();
            canvas.Wireframe.RefreshAll(forceLayout: true);
            Select(canvas, front, back);

            canvas.Press(Key.Right, PhysicalKey.ArrowRight, RawInputModifiers.Shift);

            ShouldBeAt(canvas, front, 41.25f, 40);
            ShouldBeAt(canvas, back, 22.5f, 30);
            canvas.AssertOracles();
        });
    }

    [Fact]
    public void ArrowKeys_WithACategoryStateSelected_WriteTheOtherElementsDefaultState()
    {
        OnCanvas((canvas, front, back) =>
        {
            StateSave big = canvas.Project.AddState(front.ParentContainer!, canvas.Project.AddCategory(front.ParentContainer!, "Sizes"), "Big");
            canvas.Tree.Grid.Select(front);
            canvas.Tree.Grid.Select(big);
            canvas.Tree.Grid.Select(front, back);
            canvas.Tree.SelectedState.SelectedStateSave.ShouldBe(big);

            canvas.Press(Key.Down, PhysicalKey.ArrowDown);

            VariableGridHarness.StoredValue(front.ParentContainer!, "Front.Y", big).ShouldBe(41f);
            big.Variables.ShouldNotContain(variable => variable.SourceObject == "Back");
            VariableGridHarness.StoredValue(front.ParentContainer!, "Front.Y").ShouldBe(40f);
            ShouldBeAt(canvas, back, 20, 31);
        });
    }

    [Fact]
    public void ArrowKeys_WithTheFirstInstanceLocked_StillMoveTheOther()
    {
        OnCanvas((canvas, front, back) =>
        {
            front.Locked = true;
            canvas.Tree.SaveAll();
            Select(canvas, front, back);
            int output = canvas.Tree.OutputWritten.Length;
            using CapturedToolLog log = new CapturedToolLog();

            canvas.Press(Key.Right, PhysicalKey.ArrowRight);

            string line = log.Lines("edit.nudge").ShouldHaveSingleItem();
            line.ShouldContain("skipped Front (locked)");
            line.ShouldContain("Panel/Default: Back");
            ShouldBeAt(canvas, front, 40, 40);
            ShouldBeAt(canvas, back, 21, 30);
            string written = canvas.Tree.OutputWritten.Substring(output);
            Saves(written, "Card").ShouldBe(0);
            Saves(written, "Panel").ShouldBe(1);
            canvas.AssertOracles();
        });
    }

    // A child moves with its selected parent, so it keeps its own position.
    [Fact]
    public void ArrowKeys_WithAParentAndItsChildOfTheOtherElementSelected_MoveOnlyTheParent()
    {
        OnCanvas((canvas, front, back) =>
        {
            InstanceSave kid = canvas.AddInstance(back.ParentContainer!, "Kid", "Container", x: 5, y: 6, width: 10, height: 10);
            back.ParentContainer!.GetDefaultStateOrThrow().SetValue("Kid.Parent", "Back", "string");
            InstanceSave grandkid = canvas.AddInstance(back.ParentContainer!, "Grandkid", "Container", x: 2, y: 3, width: 5, height: 5);
            back.ParentContainer!.GetDefaultStateOrThrow().SetValue("Grandkid.Parent", "Kid", "string");
            canvas.Tree.SaveAll();
            canvas.Tree.TreeManager.RefreshUi();
            Select(canvas, front, back, grandkid);
            canvas.Press(Key.Right, PhysicalKey.ArrowRight);
            ShouldBeAt(canvas, back, 21, 30);
            ShouldBeAt(canvas, grandkid, 2, 3);
            canvas.Undo();
            Select(canvas, front, back, kid);

            canvas.Press(Key.Right, PhysicalKey.ArrowRight);

            ShouldBeAt(canvas, back, 21, 30);
            ShouldBeAt(canvas, kid, 5, 6);
            canvas.AssertOracles();
        });
    }

    [Fact]
    public void DraggingOnTheCanvas_MovesEachInstanceInItsOwnElement_AsOneStepAndOneSavePerFile()
    {
        OnCanvas((canvas, front, back) =>
        {
            Select(canvas, front, back);
            ProjectFileSnapshot start = canvas.Tree.SnapshotFiles();
            int steps = Steps(canvas);
            int output = canvas.Tree.OutputWritten.Length;
            using CapturedToolLog log = new CapturedToolLog();

            canvas.Drag(canvas.WindowPointOf(70, 60), canvas.WindowPointOf(90, 70), steps: 5);

            log.Lines("edit.drag").ShouldHaveSingleItem().ShouldContain("Card/Default: Front; Panel/Default: Back");
            ShouldBeAt(canvas, front, 60, 50);
            ShouldBeAt(canvas, back, 40, 40);
            front.ParentContainer!.GetDefaultStateOrThrow().Variables.ShouldNotContain(variable => variable.SourceObject == "Back");
            string written = canvas.Tree.OutputWritten.Substring(output);
            Saves(written, "Card").ShouldBe(1);
            Saves(written, "Panel").ShouldBe(1);
            canvas.Tree.SelectedState.SelectedInstances.ShouldBe(new[] { front, back }, ignoreOrder: true);
            ShouldUndoAndRedo(canvas, start, steps);
        });
    }

    [Fact]
    public void DraggingOnTheCanvas_WithTheOtherElementsInstanceLocked_DoesNotSaveThatElement()
    {
        OnCanvas((canvas, front, back) =>
        {
            back.Locked = true;
            canvas.Tree.SaveAll();
            Select(canvas, front, back);
            int output = canvas.Tree.OutputWritten.Length;

            canvas.Drag(canvas.WindowPointOf(70, 60), canvas.WindowPointOf(90, 70), steps: 5);

            ShouldBeAt(canvas, front, 60, 50);
            string written = canvas.Tree.OutputWritten.Substring(output);
            Saves(written, "Card").ShouldBe(1);
            Saves(written, "Panel").ShouldBe(0);
            canvas.AssertOracles();
        });
    }

    [Fact]
    public void DraggingOnTheCanvas_WithSnapToGrid_SnapsEachInstanceToTheGridOfItsOwnElement()
    {
        OnCanvas((canvas, front, back) =>
        {
            bool snap = canvas.Editor.SnapToGrid;
            try
            {
                canvas.Editor.SnapToGrid = true;
                float grid = canvas.Editor.GridSize;
                Select(canvas, front, back);

                canvas.Drag(canvas.WindowPointOf(70, 60), canvas.WindowPointOf(110, 60), steps: 5);

                ((float)canvas.SavedValue(front.ParentContainer!, "Front.X")! % grid).ShouldBe(0f);
                float backX = (float)canvas.SavedValue(back.ParentContainer!, "Back.X")!;
                (backX % grid).ShouldBe(0f);
                backX.ShouldBeInRange(60 - grid, 60);
            }
            finally
            {
                canvas.Editor.SnapToGrid = snap;
            }
        });
    }

    // Holding Shift locks the drag to the axis moved furthest along.
    [Fact]
    public void DraggingOnTheCanvas_LockedToAnAxis_KeepsTheOtherAxisOfBothInstances()
    {
        OnCanvas((canvas, front, back) =>
        {
            Select(canvas, front, back);

            canvas.HoldKey(Key.LeftShift, PhysicalKey.ShiftLeft, RawInputModifiers.Shift);
            canvas.Drag(canvas.WindowPointOf(70, 60), canvas.WindowPointOf(100, 70), RawInputModifiers.Shift, steps: 5);
            canvas.ReleaseKey(Key.LeftShift, PhysicalKey.ShiftLeft);

            ShouldBeAt(canvas, front, 70, 40);
            ShouldBeAt(canvas, back, 50, 30);
        });
    }

    private static void ShouldUndoAndRedo(CanvasHarness canvas, ProjectFileSnapshot start, int steps)
    {
        Steps(canvas).ShouldBe(steps + 1);
        ProjectFileSnapshot after = canvas.Tree.SnapshotFiles();
        canvas.Undo();
        canvas.Tree.SnapshotFiles().ShouldMatch(start, "undo restores both files");
        canvas.Redo();
        canvas.Tree.SnapshotFiles().ShouldMatch(after, "redo writes both files again");
        canvas.AssertOracles();
    }

    private static void ShouldBeAt(CanvasHarness canvas, InstanceSave instance, float x, float y)
    {
        canvas.SavedValue(instance.ParentContainer!, instance.Name + ".X").ShouldBe(x, instance.Name + ".X");
        canvas.SavedValue(instance.ParentContainer!, instance.Name + ".Y").ShouldBe(y, instance.Name + ".Y");
    }

    private static int Steps(CanvasHarness canvas) => canvas.Tree.UndoManager.History.Actions.Count;

    private static int Saves(string output, string name) => output.Split('\n').Count(line => line.Contains("Saved " + name + " "));

    private static void Select(CanvasHarness canvas, params InstanceSave[] instances)
    {
        canvas.Tree.Click(canvas.Tree.NodeFor(instances[0]));
        foreach (InstanceSave instance in instances.Skip(1))
        {
            canvas.Tree.Click(canvas.Tree.NodeFor(instance), RawInputModifiers.Control);
        }
        canvas.Frame();
    }

    private static void OnCanvas(Action<CanvasHarness, InstanceSave, InstanceSave> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            card.GetDefaultStateOrThrow().SetValue("Width", 400f, "float");
            InstanceSave front = canvas.AddInstance(card, "Front", "Container", x: 40, y: 40, width: 60, height: 40);
            ComponentSave panel = canvas.Project.AddComponent("Panel");
            panel.GetDefaultStateOrThrow().SetValue("Width", 200f, "float");
            InstanceSave back = canvas.AddInstance(panel, "Back", "Container", x: 20, y: 30, width: 60, height: 40);
            scenario(canvas, front, back);
        });
    }
}
