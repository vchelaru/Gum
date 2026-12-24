using Avalonia;
using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins;
using Gum.Wireframe;
using Microsoft.Extensions.DependencyInjection;
using RenderingLibrary;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Drags the real resize handles of an object that is turned on the canvas, by its parent, itself or both: the grabbed
/// handle stays under the cursor and the opposite side stays where it was, in canvas pixels (#9757).
/// </summary>
[Trait("Category", "EndToEnd")]
public class ResizeRotatedCanvasScenarioTests
{
    [Theory]
    [NeedsDisplay]
    [InlineData(0, 30)]
    [InlineData(0, 90)]
    [InlineData(30, 0)]
    [InlineData(90, 0)]
    [InlineData(50, 25)]
    public void Handle_StaysUnderTheCursor_AndTheOppositeSideStays(float parentRotation, float rotation)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            canvas.AddInstance(card, "Panel", "Container", x: 200, y: 300, width: 300, height: 250);
            canvas.AddInstance(card, "Box", "Container", x: 40, y: 30, width: 100, height: 60);
            StateSave state = card.GetDefaultStateOrThrow();
            using (canvas.Project.UndoManager.RequestLock(card))
            {
                state.SetValue("Box.Parent", "Panel", "string");
                state.SetValue("Panel.Rotation", parentRotation, "float");
                state.SetValue("Box.Rotation", rotation, "float");
            }
            canvas.Tree.SaveAll();
            canvas.Tree.TreeManager.RefreshUi();
            canvas.Wireframe.RefreshAll(forceLayout: true);
            canvas.Frame();
            // Whole numbers for X, Y, Width and Height would put a turned object up to a pixel away.
            canvas.Project.Project.RestrictToUnitValues = false;
            TestAppBuilder.Services.GetRequiredService<IPluginManager>().ProjectPropertySet(nameof(GumProjectSave.RestrictToUnitValues));

            List<string> wrong = new List<string>();
            foreach ((int sideX, int sideY) in new[] { (1, 1), (-1, -1), (1, -1), (1, 0), (0, -1), (-1, 0) })
            {
                canvas.Tree.Click(canvas.Tree.NodeFor(card.GetInstance("Box")!));
                canvas.Frame();
                (Point handleBefore, Point oppositeBefore) = GetSides();
                // The handles sit 6 pixels outside of the box.
                Vector outward = Turn(new Vector(sideX * 6, sideY * 6));
                Vector drag = new Vector(24, 17);
                Point from = canvas.WindowPointOf((float)(handleBefore.X + outward.X), (float)(handleBefore.Y + outward.Y));
                canvas.Drag(from, from + drag, steps: 4);
                (Point handleAfter, Point oppositeAfter) = GetSides();

                // A side handle only follows the cursor along the direction it resizes in.
                Vector expected = drag;
                if (sideX == 0 || sideY == 0)
                {
                    Vector axis = Turn(new Vector(Math.Abs(sideX), Math.Abs(sideY)));
                    expected = axis * (drag.X * axis.X + drag.Y * axis.Y);
                }
                Vector handleMoved = handleAfter - handleBefore;
                Vector oppositeMoved = oppositeAfter - oppositeBefore;
                if ((handleMoved - expected).Length > .05 || oppositeMoved.Length > .05)
                {
                    wrong.Add($"handle ({sideX}, {sideY}) moved {handleMoved:0.0} instead of {expected:0.0}, the opposite side moved {oppositeMoved:0.0}");
                }
                canvas.Undo();

                (Point Handle, Point Opposite) GetSides()
                {
                    GraphicalUiElement visual = canvas.Wireframe.GetRepresentation(card.GetInstance("Box")!)!;
                    return (GetPoint(visual, sideX, sideY), GetPoint(visual, -sideX, -sideY));
                }
            }
            wrong.ShouldBeEmpty(string.Join("\n", wrong));
            canvas.AssertOracles();
        });

        Point GetPoint(GraphicalUiElement visual, int sideX, int sideY) =>
            new Point(visual.GetAbsoluteLeft(), visual.GetAbsoluteTop()) +
            Turn(new Vector((sideX + 1) * visual.AbsoluteWidth / 2, (sideY + 1) * visual.AbsoluteHeight / 2));

        // Counterclockwise, with Y down.
        Vector Turn(Vector vector)
        {
            double radians = (parentRotation + rotation) * Math.PI / 180;
            return new Vector(vector.X * Math.Cos(radians) + vector.Y * Math.Sin(radians), vector.Y * Math.Cos(radians) - vector.X * Math.Sin(radians));
        }
    }

    /// <summary>With Alt, the dragged corner goes to the grid and the center stays (#9772).</summary>
    [Fact]
    [NeedsDisplay]
    public void AltDrag_WithSnapToGrid_GrowsAroundTheCenter()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            InstanceSave box = canvas.AddInstance(card, "Box", "Container", x: 50, y: 50, width: 100, height: 60);
            canvas.Tree.SaveAll();
            canvas.Tree.Click(canvas.Tree.NodeFor(box));
            canvas.Frame();
            (bool snap, int gridSize) = (canvas.Editor.SnapToGrid, canvas.Editor.GridSize);
            try
            {
                canvas.Editor.SnapToGrid = true;
                canvas.Editor.GridSize = 16;
                Point from = canvas.WindowPointOf(156, 116);
                canvas.HoldKey(Key.LeftAlt, PhysicalKey.AltLeft, RawInputModifiers.Alt);
                canvas.Drag(from, from + new Vector(24, 18), RawInputModifiers.Alt, steps: 4);
                canvas.ReleaseKey(Key.LeftAlt, PhysicalKey.AltLeft);
            }
            finally
            {
                canvas.Editor.SnapToGrid = snap;
                canvas.Editor.GridSize = gridSize;
            }

            // The corner goes from 150, 110 to 174, 128, next to 176, 128. The center is 100, 80.
            GraphicalUiElement visual = canvas.Wireframe.GetRepresentation(card.GetInstance("Box")!)!;
            new[] { visual.AbsoluteLeft, visual.AbsoluteTop, visual.AbsoluteWidth, visual.AbsoluteHeight }.ShouldBe(new[] { 24f, 32f, 152f, 96f });
            canvas.AssertOracles();
        });
    }
    /// <summary>
    /// Letting go of Alt or Shift during a drag, with the cursor at rest, gives the size a drag without it gives (#9779). It stays
    /// one undo step, and Esc takes all of it back.
    /// </summary>
    [Theory]
    [NeedsDisplay]
    [InlineData(false)]
    [InlineData(true)]
    public void ChangingTheKeysDuringADrag_IsStillOneUndoStep_AndEscTakesAllOfItBack(bool snapToGrid)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            InstanceSave box = canvas.AddInstance(card, "Box", "Container", x: 50, y: 50, width: 100, height: 60);
            canvas.Tree.SaveAll();
            canvas.Tree.Click(canvas.Tree.NodeFor(box));
            canvas.Frame();
            int steps = canvas.Tree.UndoManager.History.Actions.Count;
            (bool snap, int gridSize) = (canvas.Editor.SnapToGrid, canvas.Editor.GridSize);
            try
            {
                canvas.Editor.SnapToGrid = snapToGrid;
                canvas.Editor.GridSize = 16;
                // The project file holds the grid settings.
                canvas.Tree.SaveAll();
                ProjectFileSnapshot files = canvas.Tree.SnapshotFiles();
                float[] before = { 50, 50, 100, 60 };
                // The corner goes from 150, 110 to 174, 128, next to 176, 128 on the grid.
                float[] plain = snapToGrid ? new[] { 50f, 50, 126, 78 } : new[] { 50f, 50, 124, 78 };
                float[] fromCenter = snapToGrid ? new[] { 24f, 32, 152, 96 } : new[] { 26f, 32, 148, 96 };

                DragWithKeyChanges();
                canvas.Press(Key.Escape, PhysicalKey.Escape);
                Shown().ShouldBe(before);
                canvas.ReleaseButton();
                canvas.Frame();
                Shown().ShouldBe(before);
                canvas.Tree.SnapshotFiles().ShouldMatch(files, "after Esc");
                canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(steps);

                DragWithKeyChanges();
                canvas.ReleaseButton();
                canvas.Frame();
                Shown().ShouldBe(plain);
                canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
                canvas.Undo();
                Shown().ShouldBe(before);
                canvas.Tree.SnapshotFiles().ShouldMatch(files, "after the undo");

                void DragWithKeyChanges()
                {
                    // The handles sit 6 pixels outside of the box.
                    Point from = canvas.WindowPointOf(156, 116);
                    canvas.HoldKey(Key.LeftAlt, PhysicalKey.AltLeft, RawInputModifiers.Alt);
                    canvas.PressButton(from, RawInputModifiers.Alt);
                    canvas.DragTo(from + new Vector(24, 18), RawInputModifiers.Alt, steps: 4);
                    Shown().ShouldBe(fromCenter);
                    canvas.ReleaseKey(Key.LeftAlt, PhysicalKey.AltLeft);
                    canvas.Frame();
                    Shown().ShouldBe(plain);
                    canvas.HoldKey(Key.LeftShift, PhysicalKey.ShiftLeft, RawInputModifiers.Shift);
                    canvas.Frame();
                    Shown().ShouldNotBe(plain);
                    canvas.ReleaseKey(Key.LeftShift, PhysicalKey.ShiftLeft);
                    canvas.Frame();
                    Shown().ShouldBe(plain);
                }
            }
            finally
            {
                canvas.Editor.SnapToGrid = snap;
                canvas.Editor.GridSize = gridSize;
            }
            canvas.AssertOracles();

            float[] Shown()
            {
                GraphicalUiElement visual = canvas.Wireframe.GetRepresentation(card.GetInstance("Box")!)!;
                return new[] { visual.AbsoluteLeft, visual.AbsoluteTop, visual.AbsoluteWidth, visual.AbsoluteHeight };
            }
        });
    }

    /// <summary>Several objects share a drag by their sizes, also with Shift (#9832) and after a key change.</summary>
    [Fact]
    [NeedsDisplay]
    public void Shift_WithSeveralObjects_KeepsEachRatio_AndReleasingItGivesWhatADragWithoutItGives()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            InstanceSave wide = canvas.AddInstance(card, "Wide", "Container", x: 50, y: 50, width: 100, height: 60);
            InstanceSave tall = canvas.AddInstance(card, "Tall", "Container", x: 170, y: 70, width: 60, height: 80);
            canvas.Tree.SaveAll();
            canvas.Tree.Click(canvas.Tree.NodeFor(wide));
            canvas.Tree.Click(canvas.Tree.NodeFor(tall), RawInputModifiers.Control);
            canvas.Frame();

            float[] without = Drag(holdsShiftAtFirst: false);
            canvas.Undo();
            float[] withKeyChange = Drag(holdsShiftAtFirst: true);

            withKeyChange.ShouldBe(without);
            canvas.Undo();
            float[] held = Drag(holdsShiftAtFirst: true, releasesShift: false);
            // The box around both is 180 by 100, so 44 pixels down is the larger part. The release rounds to whole numbers.
            foreach ((int index, float expected) in new[] { (2, 144f), (3, 86.4f), (6, 86.4f), (7, 115.2f) })
            {
                held[index].ShouldBe(expected, 1.01f);
            }
            canvas.AssertOracles();

            float[] Drag(bool holdsShiftAtFirst, bool releasesShift = true)
            {
                // The handles sit 6 pixels outside of the box around both.
                Point from = canvas.WindowPointOf(236, 156);
                RawInputModifiers modifiers = RawInputModifiers.None;
                if (holdsShiftAtFirst)
                {
                    modifiers = RawInputModifiers.Shift;
                    canvas.HoldKey(Key.LeftShift, PhysicalKey.ShiftLeft, modifiers);
                }
                canvas.PressButton(from, modifiers);
                canvas.DragTo(from + new Vector(40, 30), modifiers, steps: 8);
                if (holdsShiftAtFirst && releasesShift)
                {
                    canvas.ReleaseKey(Key.LeftShift, PhysicalKey.ShiftLeft);
                    modifiers = RawInputModifiers.None;
                }
                canvas.DragTo(from + new Vector(60, 44), modifiers, steps: 4);
                canvas.ReleaseButton();
                canvas.Frame();
                if (holdsShiftAtFirst && !releasesShift)
                {
                    canvas.ReleaseKey(Key.LeftShift, PhysicalKey.ShiftLeft);
                }
                return new[] { wide, tall }.Select(instance => canvas.Wireframe.GetRepresentation(instance)!)
                    .SelectMany(visual => new[] { visual.AbsoluteLeft, visual.AbsoluteTop, visual.AbsoluteWidth, visual.AbsoluteHeight }).ToArray();
            }
        });
    }
}
