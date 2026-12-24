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
}
