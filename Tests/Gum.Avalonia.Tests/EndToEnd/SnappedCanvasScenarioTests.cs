using Avalonia;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.PropertyGridHelpers;
using Gum.Wireframe;
using Microsoft.Extensions.DependencyInjection;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Editing on a canvas that lays out on whole pixels (#9455): the rounding is only drawn, so every gesture saves
/// what it saves on an unsnapped canvas, and the selection is drawn around the rounded element.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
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
        PolygonPointOnGrid,
        PolygonScaleLeftOnGrid,
    }

    public enum Placement
    {
        TopLevel,
        CenterOrigin,
        InFractionalParent,
        PercentOfFractionalParent,
    }

    [Theory]
    [InlineData(Gesture.Drag, Placement.TopLevel)]
    [InlineData(Gesture.SmallDrags, Placement.TopLevel)]
    [InlineData(Gesture.ArrowKey, Placement.TopLevel)]
    [InlineData(Gesture.ResizeBottomRight, Placement.TopLevel)]
    [InlineData(Gesture.ResizeTopLeft, Placement.TopLevel)]
    [InlineData(Gesture.ResizeRightPastTheLeftEdge, Placement.TopLevel)]
    [InlineData(Gesture.ResizeKeepingAspectRatio, Placement.TopLevel)]
    [InlineData(Gesture.DragOnGrid, Placement.TopLevel)]
    [InlineData(Gesture.ResizeBottomRightOnGrid, Placement.TopLevel)]
    [InlineData(Gesture.ResizeTopLeftOnGrid, Placement.TopLevel)]
    [InlineData(Gesture.Drag, Placement.CenterOrigin)]
    [InlineData(Gesture.ArrowKey, Placement.CenterOrigin)]
    [InlineData(Gesture.ResizeKeepingAspectRatio, Placement.CenterOrigin)]
    [InlineData(Gesture.ResizeBottomRight, Placement.CenterOrigin)]
    [InlineData(Gesture.ResizeTopLeft, Placement.CenterOrigin)]
    [InlineData(Gesture.DragOnGrid, Placement.CenterOrigin)]
    [InlineData(Gesture.ResizeBottomRightOnGrid, Placement.CenterOrigin)]
    [InlineData(Gesture.ResizeTopLeftOnGrid, Placement.CenterOrigin)]
    [InlineData(Gesture.Drag, Placement.InFractionalParent)]
    [InlineData(Gesture.ArrowKey, Placement.InFractionalParent)]
    [InlineData(Gesture.ResizeBottomRight, Placement.InFractionalParent)]
    [InlineData(Gesture.ResizeTopLeft, Placement.InFractionalParent)]
    [InlineData(Gesture.ResizeKeepingAspectRatio, Placement.InFractionalParent)]
    [InlineData(Gesture.DragOnGrid, Placement.InFractionalParent)]
    [InlineData(Gesture.ResizeBottomRightOnGrid, Placement.InFractionalParent)]
    [InlineData(Gesture.ResizeTopLeftOnGrid, Placement.InFractionalParent)]
    [InlineData(Gesture.ResizeBottomRight, Placement.PercentOfFractionalParent)]
    [InlineData(Gesture.ResizeTopLeft, Placement.PercentOfFractionalParent)]
    [InlineData(Gesture.ResizeKeepingAspectRatio, Placement.PercentOfFractionalParent)]
    public void Gesture_SavesTheSameValuesAsOnAnUnsnappedCanvas(Gesture gesture, Placement placement)
    {
        OnCanvas(canvas =>
        {
            float[] unsnapped = SavedAfter(canvas, "Unsnapped", snap: false, gesture, placement);
            float[] snapped = SavedAfter(canvas, "Snapped", snap: true, gesture, placement);

            ShouldMatch(snapped, unsnapped);
        });
    }

    [Theory]
    [InlineData(Gesture.PolygonPointOnGrid)]
    [InlineData(Gesture.PolygonScaleLeftOnGrid)]
    public void PolygonGesture_SavesTheSameValuesAsOnAnUnsnappedCanvas(Gesture gesture)
    {
        OnCanvas(canvas =>
        {
            float[] unsnapped = SavedPolygonAfter(canvas, "Unsnapped", snap: false, gesture);
            float[] snapped = SavedPolygonAfter(canvas, "Snapped", snap: true, gesture);

            ShouldMatch(snapped, unsnapped);
        });
    }

    [Fact]
    public void ChangingUnits_SavesTheSameConvertedValuesAsOnAnUnsnappedCanvas()
    {
        OnCanvas(canvas =>
        {
            canvas.Project.Project.ConvertVariablesOnUnitTypeChange = true;

            ShouldMatch(SavedAfterEdit(canvas, "Snapped", snap: true, ChangeUnits),
                SavedAfterEdit(canvas, "Unsnapped", snap: false, ChangeUnits));
        });

        static void ChangeUnits(ComponentSave component, InstanceSave box)
        {
            ISetVariableLogic logic = TestAppBuilder.Services.GetRequiredService<ISetVariableLogic>();
            StateSave state = component.DefaultState!;
            object? oldXUnits = state.GetValueRecursive("Box.XUnits");
            state.SetValue("Box.XUnits", PositionUnitType.PixelsFromRight, nameof(PositionUnitType));
            logic.PropertyValueChanged("XUnits", oldXUnits, box, state);
            object? oldWidthUnits = state.GetValueRecursive("Box.WidthUnits");
            state.SetValue("Box.WidthUnits", DimensionUnitType.PercentageOfParent, nameof(DimensionUnitType));
            logic.PropertyValueChanged("WidthUnits", oldWidthUnits, box, state);
        }
    }

    [Fact]
    public void ReferenceToAnAbsoluteValue_SavesTheSameValueAsOnAnUnsnappedCanvas()
    {
        OnCanvas(canvas =>
        {
            ShouldMatch(SavedAfterEdit(canvas, "Snapped", snap: true, AddReference),
                SavedAfterEdit(canvas, "Unsnapped", snap: false, AddReference));
        });

        static void AddReference(ComponentSave component, InstanceSave box)
        {
            StateSave state = component.DefaultState!;
            state.VariableLists.Add(new VariableListSave<string>
            {
                Name = "Box.VariableReferences",
                Type = "string",
                Value = new List<string> { "Width = Panel.AbsoluteWidth" },
            });
            TestAppBuilder.Services.GetRequiredService<IVariableReferenceLogic>()
                .DoVariableReferenceReaction(component, box, "VariableReferences", state, "Box.VariableReferences", trySave: true);
            state.GetValue("Box.Width").ShouldNotBe(80.3f, "the reference should apply");
        }
    }

    [Fact]
    public void DropIntoAParent_SavesTheSamePositionAsOnAnUnsnappedCanvas()
    {
        OnCanvas(canvas =>
        {
            ComponentSave icon = canvas.Project.AddComponent("Icon");

            ShouldMatch(DropInPanel(canvas, icon, "Snapped", snap: true), DropInPanel(canvas, icon, "Unsnapped", snap: false));
        });

        static float[] DropInPanel(CanvasHarness canvas, ComponentSave icon, string componentName, bool snap)
        {
            ComponentSave component = AddComponentWithPanel(canvas, componentName, snap);
            Select(canvas, component.GetInstance("Panel")!, snap);
            canvas.Tree.BeginDrag(canvas.Tree.NodeFor(icon));
            canvas.DropOnCanvas(canvas.WindowPointOf(60, 70), canvas.Tree.CurrentDrag);
            canvas.Tree.EndDrag(DragDropEffects.Copy);
            InstanceSave dropped = component.Instances.Single(instance => instance.BaseType == "Icon");
            canvas.SavedValue(component, $"{dropped.Name}.Parent").ShouldBe("Panel");
            return SavedFloats(canvas, component, $"{dropped.Name}.X", $"{dropped.Name}.Y");
        }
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

    private static void ShouldMatch(float[] snapped, float[] unsnapped)
    {
        snapped.Length.ShouldBe(unsnapped.Length);
        for (int i = 0; i < unsnapped.Length; i++)
        {
            snapped[i].ShouldBe(unsnapped[i], tolerance: 0.001f,
                $"unsnapped [{string.Join(", ", unsnapped)}], snapped [{string.Join(", ", snapped)}]");
        }
    }

    private static float[] SavedFloats(CanvasHarness canvas, ComponentSave component, params string[] names) =>
        names.Select(name => (float)canvas.SavedValue(component, name)!).ToArray();

    private static ComponentSave AddComponentWithPanel(CanvasHarness canvas, string componentName, bool snap)
    {
        ComponentSave component = canvas.Project.AddComponent(componentName);
        canvas.Project.Project.RestrictToUnitValues = false;
        // The canvas took the setting when the project loaded.
        TestAppBuilder.Services.GetRequiredService<IPluginManager>().ProjectPropertySet(nameof(GumProjectSave.RestrictToUnitValues));
        canvas.Project.Project.SnapLayoutToWholePixels = snap;
        canvas.AddInstance(component, "Panel", "Container", x: 10.4f, y: 10.6f, width: 200.6f, height: 150.6f);
        return component;
    }

    // Box starts on fractions of a pixel, so its drawn edges (40, 41, 120 and 82) are not its saved ones.
    private static InstanceSave AddBox(CanvasHarness canvas, ComponentSave component, bool snap, Placement placement)
    {
        bool inPanel = placement is Placement.InFractionalParent or Placement.PercentOfFractionalParent;
        bool centerOrigin = placement == Placement.CenterOrigin;
        bool percent = placement == Placement.PercentOfFractionalParent;
        InstanceSave box = canvas.AddInstance(component, "Box", "Rectangle",
            x: inPanel ? 30 : centerOrigin ? 80.4f : 40.4f, y: inPanel ? 30 : centerOrigin ? 60.6f : 40.6f,
            width: percent ? 40 : 80.3f, height: percent ? 27 : 40.7f);
        StateSave state = component.DefaultState!;
        if (inPanel)
        {
            state.SetValue("Box.Parent", "Panel", "string");
        }
        if (percent)
        {
            state.SetValue("Box.WidthUnits", DimensionUnitType.PercentageOfParent, nameof(DimensionUnitType));
            state.SetValue("Box.HeightUnits", DimensionUnitType.PercentageOfParent, nameof(DimensionUnitType));
        }
        if (centerOrigin)
        {
            state.SetValue("Box.XOrigin", HorizontalAlignment.Center, nameof(HorizontalAlignment));
            state.SetValue("Box.YOrigin", VerticalAlignment.Center, nameof(VerticalAlignment));
        }
        Select(canvas, box, snap);
        return box;
    }

    private static void Select(CanvasHarness canvas, InstanceSave instance, bool snap)
    {
        canvas.Tree.Click(canvas.Tree.NodeFor(instance));
        canvas.Wireframe.RefreshAll(forceLayout: true);
        canvas.Frame();
        canvas.Wireframe.GetRepresentation(instance)!.EffectiveSnapLayoutToWholePixels.ShouldBe(snap);
    }

    private static float[] SavedAfter(CanvasHarness canvas, string componentName, bool snap, Gesture gesture, Placement placement)
    {
        ComponentSave component = AddComponentWithPanel(canvas, componentName, snap);
        InstanceSave box = AddBox(canvas, component, snap, placement);
        PerformOnGridIfNeeded(canvas, gesture);
        canvas.Wireframe.GetRepresentation(box)!.EffectiveSnapLayoutToWholePixels.ShouldBe(snap, "the canvas snaps again after the gesture");
        return SavedFloats(canvas, component, "Box.X", "Box.Y", "Box.Width", "Box.Height");
    }

    private static float[] SavedAfterEdit(CanvasHarness canvas, string componentName, bool snap, Action<ComponentSave, InstanceSave> edit)
    {
        ComponentSave component = AddComponentWithPanel(canvas, componentName, snap);
        InstanceSave box = AddBox(canvas, component, snap, Placement.InFractionalParent);
        edit(component, box);
        canvas.Tree.SaveAll();
        return SavedFloats(canvas, component, "Box.X", "Box.Y", "Box.Width", "Box.Height");
    }

    private static float[] SavedPolygonAfter(CanvasHarness canvas, string componentName, bool snap, Gesture gesture)
    {
        ComponentSave component = AddComponentWithPanel(canvas, componentName, snap);
        // The standard polygon is the square (0,0) (32,0) (32,32) (0,32), closed.
        InstanceSave shape = canvas.AddInstance(component, "Shape", "Polygon", x: 40.4f, y: 40.6f);
        Select(canvas, shape, snap);
        PerformOnGridIfNeeded(canvas, gesture);
        IEnumerable<System.Numerics.Vector2> points = canvas.SavedElement(component).DefaultState!
            .GetVariableListSave("Shape.Points")!.ValueAsIList.Cast<System.Numerics.Vector2>();
        return SavedFloats(canvas, component, "Shape.X", "Shape.Y")
            .Concat(points.SelectMany(point => new[] { point.X, point.Y })).ToArray();
    }

    private static void PerformOnGridIfNeeded(CanvasHarness canvas, Gesture gesture)
    {
        bool onGrid = gesture is Gesture.DragOnGrid or Gesture.ResizeBottomRightOnGrid or Gesture.ResizeTopLeftOnGrid
            or Gesture.PolygonPointOnGrid or Gesture.PolygonScaleLeftOnGrid;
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
            case Gesture.PolygonPointOnGrid:
                canvas.Drag(canvas.WindowPointOf(72.4f, 72.6f), canvas.WindowPointOf(72.4f, 72.6f) + new Point(37, 23));
                break;
            case Gesture.PolygonScaleLeftOnGrid:
                canvas.Drag(canvas.WindowPointOf(31, 57), canvas.WindowPointOf(31, 57) + new Point(-37, 0));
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
