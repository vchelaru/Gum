using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins;
using Gum.Wireframe;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// With "Snap to whole numbers" (<see cref="GumProjectSave.RestrictToUnitValues"/>) on, releasing a resize rounds the
/// X, Y, Width and Height of every resized object, as releasing a move does.
/// </summary>
[Trait("Category", "EndToEnd")]
public class ResizeToWholeNumbersTests
{
    private static readonly string[] Variables = { "X", "Y", "Width", "Height" };

    /// <summary>Drags by 7, 5 from 10.4, 10.6, 80.3 by 40.7, with a second object selected.</summary>
    [AvaloniaTheory]
    [InlineData(ResizeSide.TopLeft, 17, 16, 73, 36)]
    [InlineData(ResizeSide.Top, 10, 16, 80, 36)]
    [InlineData(ResizeSide.TopRight, 10, 16, 87, 36)]
    [InlineData(ResizeSide.Right, 10, 11, 87, 41)]
    [InlineData(ResizeSide.BottomRight, 10, 11, 87, 46)]
    [InlineData(ResizeSide.Bottom, 10, 11, 80, 46)]
    [InlineData(ResizeSide.BottomLeft, 17, 11, 73, 46)]
    [InlineData(ResizeSide.Left, 17, 11, 73, 41)]
    public void Resize_RoundsEverySelectedObject_InOneUndoStep(ResizeSide side, float x, float y, float width, float height)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave box = AddBox(tree, card, "Box", 10.4f, 10.6f, 80.3f, 40.7f);
        InstanceSave other = AddBox(tree, card, "Other", 200.4f, 100.6f, 60.3f, 50.7f);
        tree.SaveAll();
        tree.Grid.Select(box, other);
        tree.UndoManager.RecordState();
        int stepsBefore = tree.UndoManager.History.Actions.Count;
        ProjectFileSnapshot before = tree.SnapshotFiles();

        using (HandlerDrag drag = new HandlerDrag(restrictToUnitValues: true))
        {
            drag.Resize(side, (7, 5));
        }

        Values(card.DefaultState!, "Box").ShouldBe(new[] { x, y, width, height });
        // It is resized in proportion to the first.
        Values(card.DefaultState!, "Other").ShouldAllBe(value => value == MathF.Round(value));
        (tree.UndoManager.History.Actions.Count - stepsBefore).ShouldBe(1);
        ProjectFileSnapshot after = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(before, "the undo");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(after, "the redo");
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void Resize_InACategoryState_RoundsOnlyThatState()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave box = AddBox(tree, card, "Box", 10.4f, 10.6f, 80.3f, 40.7f);
        StateSave on = tree.Project.AddState(card, tree.Project.AddCategory(card, "Mode"), "On");
        tree.SaveAll();
        tree.Grid.Select(box);
        tree.SelectedState.SelectedStateSave = on;
        tree.Grid.Select(box);
        tree.SelectedState.SelectedStateSave.ShouldBe(on);

        using (HandlerDrag drag = new HandlerDrag(restrictToUnitValues: true))
        {
            drag.Resize(ResizeSide.TopLeft, (7, 5));
        }

        Values(on, "Box").ShouldBe(new[] { 17f, 16f, 73f, 36f });
        Values(card.DefaultState!, "Box").ShouldBe(new[] { 10.4f, 10.6f, 80.3f, 40.7f });
    }

    /// <summary>Canvas movement is negated or scaled to reach these stored values; the rounding must not be.</summary>
    [AvaloniaTheory]
    [InlineData("flipped parent", false, 3, 11, 87, 41)]
    [InlineData("flipped parent", true, 3, 16, 80, 41)]
    [InlineData("font scale width", false, 10, 11, 84, 41)]
    [InlineData("font scale width", true, 17, 16, 80, 41)]
    public void Release_RoundsTheStoredValue(string kind, bool isMove, float x, float y, float width, float height)
    {
        float fontScale = GraphicalUiElement.GlobalFontScale;
        try
        {
            using ProjectTreeHarness tree = new ProjectTreeHarness();
            ComponentSave card = tree.Project.AddComponent("Card");
            InstanceSave box = AddBox(tree, card, "Box", 10.4f, 10.6f, 80.3f, 40.7f);
            if (kind == "font scale width")
            {
                GraphicalUiElement.GlobalFontScale = 2;
                card.DefaultState!.SetValue("Box.WidthUnits", DimensionUnitType.AbsoluteMultipliedByFontScale, nameof(DimensionUnitType));
            }
            tree.SaveAll();
            tree.Grid.Select(box);

            using (HandlerDrag drag = new HandlerDrag(restrictToUnitValues: true, isParentFlipped: kind == "flipped parent"))
            {
                if (isMove)
                {
                    drag.Move((7, 5));
                }
                else
                {
                    drag.Resize(ResizeSide.Right, (7, 5));
                }
            }

            Values(card.DefaultState!, "Box").ShouldBe(new[] { x, y, width, height });
        }
        finally
        {
            GraphicalUiElement.GlobalFontScale = fontScale;
        }
    }

    [AvaloniaFact]
    public void Resize_WithTheSettingOff_KeepsTheFractions()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave card = tree.Project.AddComponent("Card");
        InstanceSave box = AddBox(tree, card, "Box", 10.4f, 10.6f, 80.3f, 40.7f);
        tree.SaveAll();
        tree.Grid.Select(box);

        using (HandlerDrag drag = new HandlerDrag(restrictToUnitValues: false))
        {
            drag.Resize(ResizeSide.TopLeft, (7, 5));
        }

        float[] expected = { 17.4f, 15.6f, 73.3f, 35.7f };
        float[] actual = Values(card.DefaultState!, "Box");
        for (int i = 0; i < expected.Length; i++)
        {
            actual[i].ShouldBe(expected[i], tolerance: 0.001f, Variables[i]);
        }
    }

    /// <summary>On the real canvas. Values in units other than pixels are left alone, as after a move.</summary>
    [Theory]
    [NeedsDisplay]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void CanvasResize_SavesWholeNumbers_ForPixelUnits(bool keepAspectRatio, bool percentWidth)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            canvas.Project.Project.RestrictToUnitValues = true;
            TestAppBuilder.Services.GetRequiredService<IPluginManager>().ProjectPropertySet(nameof(GumProjectSave.RestrictToUnitValues));
            ComponentSave card = canvas.Project.AddComponent("Card");
            card.DefaultState!.SetValue("Width", 400f, "float");
            // 80.3 wide either way.
            InstanceSave box = canvas.AddInstance(card, "Box", "Rectangle", 40.4f, 40.6f, percentWidth ? 20.075f : 80.3f, 40.7f);
            if (percentWidth)
            {
                card.DefaultState.SetValue("Box.WidthUnits", DimensionUnitType.PercentageOfParent, nameof(DimensionUnitType));
            }
            canvas.Tree.Click(canvas.Tree.NodeFor(box));
            canvas.Wireframe.RefreshAll(forceLayout: true);
            canvas.Frame();

            Point handle = canvas.WindowPointOf(126, 87);
            if (keepAspectRatio)
            {
                canvas.HoldKey(Key.LeftShift, PhysicalKey.ShiftLeft, RawInputModifiers.Shift);
            }
            canvas.Drag(handle, handle + new Point(37, 23), keepAspectRatio ? RawInputModifiers.Shift : RawInputModifiers.None);
            if (keepAspectRatio)
            {
                canvas.ReleaseKey(Key.LeftShift, PhysicalKey.ShiftLeft);
            }

            float[] saved = Values(canvas.SavedElement(card).DefaultState!, "Box");
            saved[0].ShouldBe(40);
            saved[1].ShouldBe(41);
            saved[3].ShouldBe(MathF.Round(saved[3]));
            saved[3].ShouldBeGreaterThan(41);
            if (percentWidth)
            {
                saved[2].ShouldBe(117.3f / 4, tolerance: 0.01f);
            }
            else
            {
                saved[2].ShouldBe(MathF.Round(saved[2]));
                saved[2].ShouldBeGreaterThan(80);
            }
        });
    }

    private static float[] Values(StateSave state, string instance) =>
        Variables.Select(name => (float)state.GetValue($"{instance}.{name}")!).ToArray();

    private static InstanceSave AddBox(ProjectTreeHarness tree, ComponentSave owner, string name, float x, float y, float width, float height)
    {
        InstanceSave box = tree.Project.AddInstance(owner, name, "Rectangle");
        StateSave state = owner.DefaultState!;
        state.SetValue($"{name}.X", x, "float");
        state.SetValue($"{name}.Y", y, "float");
        state.SetValue($"{name}.Width", width, "float");
        state.SetValue($"{name}.Height", height, "float");
        return box;
    }
}
