using Avalonia.Input;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A canvas edit leaves the selected state, and the other states of its category, with only the
/// variables whose value it changed, so it never adds an override the user did not make. Runs where
/// <see cref="CanvasHarness"/> can.
/// </summary>
[Trait("Category", "EndToEnd")]
public class CanvasEditWritesChangedVariablesScenarioTests
{
    [Fact]
    [Trait("Feature", "CANV-006")]
    public void ShiftDragThatStartsSideways_InACategoryState_AddsNoX()
    {
        OnCategoryState((canvas, button, up, down) =>
        {
            ProjectFileSnapshot start = canvas.Tree.SnapshotFiles();

            // The first frame leans sideways, so X moves before Y takes over as the dominant axis.
            canvas.HoldKey(Key.LeftShift, PhysicalKey.ShiftLeft, RawInputModifiers.Shift);
            canvas.PressButton(canvas.WindowPointOf(70, 60), RawInputModifiers.Shift);
            canvas.DragTo(canvas.WindowPointOf(82, 57), RawInputModifiers.Shift, steps: 2);
            canvas.DragTo(canvas.WindowPointOf(74, 20), RawInputModifiers.Shift, steps: 4);
            canvas.ReleaseButton(RawInputModifiers.Shift);
            canvas.ReleaseKey(Key.LeftShift, PhysicalKey.ShiftLeft);

            up.GetValue("Box.Y").ShouldBe(0f, canvas.Describe());
            up.GetVariableSave("Box.X").ShouldBeNull("the drag left X where it was");
            down.GetVariableSave("Box.X").ShouldBeNull("X was never changed, so it is not propagated");
            canvas.SavedElement(button).Categories[0].States.SelectMany(state => state.Variables)
                .Select(variable => variable.Name).ShouldNotContain("Box.X");

            canvas.Undo();
            canvas.Tree.SnapshotFiles().ShouldMatch(start, "undoing the drag should restore the files");
            canvas.AssertOracles();
        });
    }

    [Fact]
    [Trait("Feature", "CANV-005")]
    public void DragThatEndsWhereItStarted_AddsNoVariable_AndRecordsNoUndo()
    {
        OnCategoryState((canvas, button, up, down) =>
        {
            int actionsBefore = canvas.Project.UndoManager.CurrentElementHistory!.Actions.Count;

            canvas.PressButton(canvas.WindowPointOf(70, 60));
            canvas.DragTo(canvas.WindowPointOf(100, 80));
            canvas.DragTo(canvas.WindowPointOf(70, 60));
            canvas.ReleaseButton();

            up.Variables.Select(variable => variable.Name).ShouldBe(new[] { "Box.Y" }, canvas.Describe());
            up.GetValue("Box.Y").ShouldBe(40f);
            down.Variables.Select(variable => variable.Name).ShouldBe(new[] { "Box.Y" });
            canvas.Project.UndoManager.CurrentElementHistory!.Actions.Count.ShouldBe(actionsBefore);
            canvas.AssertOracles();
        });
    }

    [Fact]
    [Trait("Feature", "CANV-007")]
    public void RightEdgeResize_InACategoryState_WritesOnlyWidth()
    {
        OnCategoryState((canvas, button, up, down) =>
        {
            // The right edge's middle handle of the 60x40 Box at (40, 40).
            canvas.Drag(canvas.WindowPointOf(100, 60), canvas.WindowPointOf(130, 64));

            up.Variables.Select(variable => variable.Name).ShouldBe(new[] { "Box.Width", "Box.Y" }, ignoreOrder: true, canvas.Describe());
            up.GetValue("Box.Width").ShouldBe(90f);
            down.Variables.Select(variable => variable.Name).ShouldBe(new[] { "Box.Width", "Box.Y" }, ignoreOrder: true);
            canvas.AssertOracles();
        });
    }

    [Fact]
    [Trait("Feature", "CANV-012")]
    public void Rotation_InACategoryState_WritesOnlyRotation()
    {
        OnCategoryState((canvas, button, up, down) =>
        {
            // The handle sits 24 pixels right of the box, level with its origin (40, 40).
            canvas.Drag(canvas.WindowPointOf(124, 40), canvas.WindowPointOf(40, -60), steps: 6);

            up.Variables.Select(variable => variable.Name).ShouldBe(new[] { "Box.Rotation", "Box.Y" }, ignoreOrder: true, canvas.Describe());
            ((float)up.GetValue("Box.Rotation")!).ShouldBeGreaterThan(45f);
            down.Variables.Select(variable => variable.Name).ShouldBe(new[] { "Box.Rotation", "Box.Y" }, ignoreOrder: true);
            canvas.AssertOracles();
        });
    }

    [Fact]
    [Trait("Feature", "CANV-006")]
    public void ShiftDragThatStartsSideways_InDefault_AddsNoXWhereNoneWasSet()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave button = canvas.Project.AddComponent("Button");
            InstanceSave box = canvas.AddInstance(button, "Box", "Rectangle", x: 0, y: 40, width: 60, height: 40);
            using (canvas.Project.UndoManager.RequestLock(button))
            {
                button.DefaultState.Variables.RemoveAll(variable => variable.Name == "Box.X");
            }
            TestAppBuilder.Services.GetRequiredService<IFileCommands>().TryAutoSaveElement(button);
            canvas.Tree.Click(canvas.Tree.NodeFor(box));

            canvas.HoldKey(Key.LeftShift, PhysicalKey.ShiftLeft, RawInputModifiers.Shift);
            canvas.PressButton(canvas.WindowPointOf(30, 60), RawInputModifiers.Shift);
            canvas.DragTo(canvas.WindowPointOf(42, 57), RawInputModifiers.Shift, steps: 2);
            canvas.DragTo(canvas.WindowPointOf(34, 20), RawInputModifiers.Shift, steps: 4);
            canvas.ReleaseButton(RawInputModifiers.Shift);
            canvas.ReleaseKey(Key.LeftShift, PhysicalKey.ShiftLeft);

            canvas.SavedValue(button, "Box.Y").ShouldBe(0f, canvas.Describe());
            button.DefaultState.GetVariableSave("Box.X").ShouldBeNull("the drag left X where it was");
            canvas.AssertOracles();
        });
    }

    [Fact]
    [Trait("Feature", "CANV-014")]
    public void PolygonPointDragThatEndsWhereItStarted_AddsNoPoints()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave button = canvas.Project.AddComponent("Button");
            InstanceSave shape = canvas.AddInstance(button, "Shape", "Polygon", x: 100, y: 100);
            canvas.Tree.Click(canvas.Tree.NodeFor(shape));
            button.DefaultState.GetVariableListSave("Shape.Points").ShouldBeNull();

            // The standard polygon is the square (0,0) (32,0) (32,32) (0,32), closed.
            canvas.PressButton(canvas.WindowPointOf(132, 132));
            canvas.DragTo(canvas.WindowPointOf(152, 142));
            canvas.DragTo(canvas.WindowPointOf(132, 132));
            canvas.ReleaseButton();

            button.DefaultState.GetVariableListSave("Shape.Points").ShouldBeNull(canvas.Describe());
            canvas.AssertOracles();
        });
    }

    /// <summary>
    /// A Button with a Rectangle Box at (40, 40), 60x40, and a Position category with an Up state
    /// that sets Box.Y to 40 and a Down state that sets it to 80. Up and Box are selected.
    /// </summary>
    private static void OnCategoryState(Action<CanvasHarness, ComponentSave, StateSave, StateSave> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave button = canvas.Project.AddComponent("Button");
            InstanceSave box = canvas.AddInstance(button, "Box", "Rectangle", x: 40, y: 40, width: 60, height: 40);
            StateSaveCategory category = canvas.Project.AddCategory(button, "Position");
            StateSave up = canvas.Project.AddState(button, category, "Up");
            StateSave down = canvas.Project.AddState(button, category, "Down");
            using (canvas.Project.UndoManager.RequestLock(button))
            {
                up.SetValue("Box.Y", 40f, box, "float");
                down.SetValue("Box.Y", 80f, box, "float");
            }
            TestAppBuilder.Services.GetRequiredService<IFileCommands>().TryAutoSaveElement(button);

            ProjectTreeHarness tree = canvas.Tree;
            tree.Click(tree.NodeFor(button));
            tree.States.Click(tree.States.ItemFor("Position", "Up"));
            tree.Click(tree.NodeFor(box));
            canvas.Project.SelectedState.SelectedStateSave.ShouldBeSameAs(up);

            scenario(canvas, button, up, down);
        });
    }
}
