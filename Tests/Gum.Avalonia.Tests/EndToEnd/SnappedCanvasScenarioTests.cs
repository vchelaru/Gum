using Avalonia;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Gum.DataTypes;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Editing on a canvas that lays out on whole pixels (#9455): the rounding is only drawn, so every gesture saves
/// what it saves on an unsnapped canvas, and the selection is drawn around the rounded element.
/// </summary>
[Trait("Category", "EndToEnd")]
public class SnappedCanvasScenarioTests
{
    public enum Gesture
    {
        Drag,
        SmallDrags,
        ArrowKey,
        ResizeBottomRight,
        ResizeTopLeft,
        ResizeRightPastTheLeftEdge,
        ResizeKeepingAspectRatio,
        DragOnGrid,
        ResizeBottomRightOnGrid,
        ResizeTopLeftOnGrid,
    }

    [Theory]
    [InlineData(Gesture.Drag, false)]
    [InlineData(Gesture.SmallDrags, false)]
    [InlineData(Gesture.ArrowKey, false)]
    [InlineData(Gesture.ResizeBottomRight, false)]
    [InlineData(Gesture.ResizeTopLeft, false)]
    [InlineData(Gesture.ResizeRightPastTheLeftEdge, false)]
    [InlineData(Gesture.ResizeKeepingAspectRatio, false)]
    [InlineData(Gesture.DragOnGrid, false)]
    [InlineData(Gesture.ResizeBottomRightOnGrid, false)]
    [InlineData(Gesture.ResizeTopLeftOnGrid, false)]
    [InlineData(Gesture.Drag, true)]
    [InlineData(Gesture.ArrowKey, true)]
    [InlineData(Gesture.ResizeKeepingAspectRatio, true)]
    [InlineData(Gesture.ResizeBottomRight, true)]
    [InlineData(Gesture.ResizeTopLeft, true)]
    [InlineData(Gesture.DragOnGrid, true)]
    [InlineData(Gesture.ResizeBottomRightOnGrid, true)]
    [InlineData(Gesture.ResizeTopLeftOnGrid, true)]
    public void Gesture_SavesTheSameValuesAsOnAnUnsnappedCanvas(Gesture gesture, bool centerOrigin)
    {
        OnCanvas(canvas =>
        {
            float[] unsnapped = SavedAfter(canvas, "Unsnapped", snap: false, gesture, centerOrigin);
            float[] snapped = SavedAfter(canvas, "Snapped", snap: true, gesture, centerOrigin);

            for (int i = 0; i < unsnapped.Length; i++)
            {
                snapped[i].ShouldBe(unsnapped[i], tolerance: 0.01f,
                    $"X, Y, Width, Height unsnapped [{string.Join(", ", unsnapped)}], snapped [{string.Join(", ", snapped)}]");
            }
        });
    }

    [Theory]
    [InlineData(100)]
    [InlineData(200)]
    [InlineData(150)]
    public void Selection_IsDrawnAsAroundAnElementWithWholeValues(int percentZoom)
    {
        OnCanvas(canvas =>
        {
            ComponentSave whole = canvas.Project.AddComponent("Whole");
            canvas.AddInstance(whole, "Box", "Rectangle", x: 40, y: 41, width: 80, height: 41);
            ComponentSave fractional = canvas.Project.AddComponent("Fractional");
            canvas.AddInstance(fractional, "Box", "Rectangle", x: 40.4f, y: 40.6f, width: 80.3f, height: 40.7f);
            canvas.Editor.PercentZoom = percentZoom;

            canvas.Tree.Click(canvas.Tree.NodeFor(whole.GetInstance("Box")!));
            global::Avalonia.Media.Color[,] expected = canvas.PixelsIn(canvas.WindowPointOf(20, 20), 300, 200);
            canvas.Project.Project.SnapLayoutToWholePixels = true;
            canvas.Tree.Click(canvas.Tree.NodeFor(fractional.GetInstance("Box")!));
            global::Avalonia.Media.Color[,] snapped = canvas.PixelsIn(canvas.WindowPointOf(20, 20), 300, 200);

            expected.Cast<global::Avalonia.Media.Color>().Distinct().Count().ShouldBeGreaterThan(2, "the box and its handles are in view");
            int different = 0;
            for (int x = 0; x < 300; x++)
            {
                for (int y = 0; y < 200; y++)
                {
                    different += expected[x, y] == snapped[x, y] ? 0 : 1;
                }
            }
            different.ShouldBe(0);
        });
    }

    // Box starts on fractions of a pixel, so its drawn edges (40, 41, 120 and 82) are not its saved ones.
    private static float[] SavedAfter(CanvasHarness canvas, string componentName, bool snap, Gesture gesture, bool centerOrigin)
    {
        ComponentSave component = canvas.Project.AddComponent(componentName);
        canvas.Project.Project.RestrictToUnitValues = false;
        canvas.Project.Project.SnapLayoutToWholePixels = snap;
        InstanceSave box = canvas.AddInstance(component, "Box", "Rectangle",
            x: centerOrigin ? 80.4f : 40.4f, y: centerOrigin ? 60.6f : 40.6f, width: 80.3f, height: 40.7f);
        if (centerOrigin)
        {
            component.DefaultState!.SetValue("Box.XOrigin", HorizontalAlignment.Center, nameof(HorizontalAlignment));
            component.DefaultState!.SetValue("Box.YOrigin", VerticalAlignment.Center, nameof(VerticalAlignment));
        }
        canvas.Tree.Click(canvas.Tree.NodeFor(box));
        canvas.Wireframe.RefreshAll(forceLayout: true);
        canvas.Frame();
        canvas.Wireframe.GetRepresentation(box)!.EffectiveSnapLayoutToWholePixels.ShouldBe(snap);

        bool onGrid = gesture is Gesture.DragOnGrid or Gesture.ResizeBottomRightOnGrid or Gesture.ResizeTopLeftOnGrid;
        if (onGrid)
        {
            canvas.Input.Click(canvas.SnapToGridCheckBox);
        }
        try
        {
            Perform(canvas, gesture);
        }
        finally
        {
            if (onGrid)
            {
                canvas.Input.Click(canvas.SnapToGridCheckBox);
            }
        }
        return new[] { "X", "Y", "Width", "Height" }
            .Select(name => (float)canvas.SavedValue(component, "Box." + name)!)
            .ToArray();
    }

    private static void Perform(CanvasHarness canvas, Gesture gesture)
    {
        Point center = canvas.WindowPointOf(80, 61);
        Point topLeftHandle = canvas.WindowPointOf(34, 35);
        Point bottomRightHandle = canvas.WindowPointOf(126, 87);
        Point rightHandle = canvas.WindowPointOf(126, 61);
        switch (gesture)
        {
            case Gesture.Drag:
            case Gesture.DragOnGrid:
                canvas.Drag(center, center + new Point(37, 23));
                break;
            case Gesture.SmallDrags:
                for (int i = 0; i < 3; i++)
                {
                    canvas.Drag(center + new Point(7 * i, 0), center + new Point(7 * (i + 1), 0), steps: 7);
                }
                break;
            case Gesture.ArrowKey:
                canvas.Press(Key.Right, PhysicalKey.ArrowRight);
                canvas.Press(Key.Down, PhysicalKey.ArrowDown);
                break;
            case Gesture.ResizeBottomRight:
            case Gesture.ResizeBottomRightOnGrid:
                canvas.Drag(bottomRightHandle, bottomRightHandle + new Point(37, 23));
                break;
            case Gesture.ResizeTopLeft:
            case Gesture.ResizeTopLeftOnGrid:
                canvas.Drag(topLeftHandle, topLeftHandle + new Point(-17, -13));
                break;
            case Gesture.ResizeRightPastTheLeftEdge:
                canvas.Drag(rightHandle, rightHandle + new Point(-110, 0));
                break;
            case Gesture.ResizeKeepingAspectRatio:
                canvas.HoldKey(Key.LeftShift, PhysicalKey.ShiftLeft, RawInputModifiers.Shift);
                canvas.Drag(bottomRightHandle, bottomRightHandle + new Point(40, 4), RawInputModifiers.Shift);
                canvas.ReleaseKey(Key.LeftShift, PhysicalKey.ShiftLeft);
                break;
        }
    }

    private static void OnCanvas(Action<CanvasHarness> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            scenario(canvas);
        });
    }
}
