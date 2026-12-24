using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Picking a state of an inherited category on an instance in a component shows on the canvas, and undo takes it
/// back (#9633). Runs where <see cref="CanvasHarness"/> can.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class InheritedCategoryRowCanvasScenarioTests
{
    [Fact]
    public void PickingAnInheritedState_OnAnInstanceInAComponent_ShowsOnTheCanvas_AndUndoTakesItBack()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave toggle = canvas.Project.AddComponent("Toggle");
            toggle.DefaultState!.SetValue("Width", 40f, "float");
            StateSaveCategory looks = canvas.Project.AddCategory(toggle, "Looks");
            canvas.Project.AddState(toggle, looks, "Big").SetValue("Width", 90f, "float");
            canvas.Project.AddComponent("IconToggle", "Toggle");
            canvas.Project.AddComponent("LeafToggle", "IconToggle");
            ComponentSave menu = canvas.Project.AddComponent("Menu");
            InstanceSave item = canvas.Project.AddInstance(menu, "Item", "LeafToggle");
            canvas.Tree.Click(canvas.Tree.NodeFor(menu));
            canvas.Tree.Click(canvas.Tree.NodeFor(item));
            canvas.Frame();
            ShownWidth(canvas).ShouldBe(40f);

            canvas.Tree.Grid.PickComboItem("LooksState", "Big");
            canvas.Frame();
            ShownWidth(canvas).ShouldBe(90f);

            canvas.Tree.Undo();
            canvas.Frame();
            ShownWidth(canvas).ShouldBe(40f);
        });
    }

    private static float ShownWidth(CanvasHarness canvas) =>
        canvas.Wireframe.AllIpsos.OfType<GraphicalUiElement>()
            .Single(gue => gue.Tag is InstanceSave { Name: "Item" }).GetAbsoluteWidth();
}
