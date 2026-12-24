using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A Forms component whose behavior forces a category state on top of Default (Enabled, from IsEnabled):
/// a Variables-tab edit leaves the canvas showing what reselecting shows (#9222), and a row the forced state sets is read-only in Default. Runs where
/// <see cref="CanvasHarness"/> can.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class ForcedCategoryStateCanvasScenarioTests
{
    [Fact]
    public void DefaultSelected_VariableTheForcedStateSets_IsReadOnly_AndTheCanvasShowsTheForcedValue()
    {
        OnCanvas(enabledRingX: 50, (canvas, button) =>
        {
            ProjectTreeHarness tree = canvas.Tree;
            InstanceSave ring = button.Instances.Single();
            tree.Click(tree.NodeFor(ring));
            canvas.Frame();

            // An edit here could never show, so the row is disabled.
            tree.Grid.Member("X").IsReadOnly.ShouldBeTrue();
            ShownX(canvas).ShouldBe(50f, "Enabled sits on top of Default and sets Ring.X");
        });
    }

    [Fact]
    public void EditInDefault_OfAVariableTheForcedStateDoesNotSet_KeepsTheForcedValues_AsReselectShows()
    {
        OnCanvas(enabledRingX: 50, (canvas, button) =>
        {
            ProjectTreeHarness tree = canvas.Tree;
            InstanceSave ring = button.Instances.Single();
            tree.Click(tree.NodeFor(ring));

            tree.Grid.TypeAndEnter("Y", "30");
            canvas.Frame();

            ShownGue(canvas).Y.ShouldBe(30f);
            ShownX(canvas).ShouldBe(50f, "the edit re-applies Enabled, which sets Ring.X");

            tree.Click(tree.NodeFor(button));
            tree.Click(tree.NodeFor(ring));
            canvas.Frame();
            ShownX(canvas).ShouldBe(50f);
            ShownGue(canvas).Y.ShouldBe(30f);
        });
    }

    [Fact]
    public void EditInDefault_OfAVariableTheForcedStateDoesNotSet_AndEditInTheForcedState_ShowOnTheCanvas()
    {
        OnCanvas(enabledRingX: 50, (canvas, button) =>
        {
            ProjectTreeHarness tree = canvas.Tree;
            InstanceSave ring = button.Instances.Single();
            tree.Click(tree.NodeFor(ring));

            tree.Grid.TypeAndEnter("Y", "30");
            canvas.Frame();
            ShownGue(canvas).Y.ShouldBe(30f);

            tree.States.Click(tree.States.ItemFor("ButtonCategory", "Enabled"));
            tree.Click(tree.NodeFor(ring));
            tree.Grid.TypeAndEnter("X", "70");
            canvas.Frame();
            ShownX(canvas).ShouldBe(70f);
        });
    }

    private static GraphicalUiElement ShownGue(CanvasHarness canvas) =>
        canvas.Wireframe.AllIpsos.OfType<GraphicalUiElement>().Single(gue => gue.Tag is InstanceSave { Name: "Ring" });

    private static float ShownX(CanvasHarness canvas) => ShownGue(canvas).X;

    /// <summary>
    /// A Button component with a ButtonBehavior whose tool-only line picks ButtonCategory's state from IsEnabled
    /// (declared true), a Rectangle instance named Ring, and an Enabled state setting Ring.X.
    /// </summary>
    private static void OnCanvas(float enabledRingX, Action<CanvasHarness, ComponentSave> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            BehaviorSave behavior = new BehaviorSave { Name = "ButtonBehavior" };
            behavior.FormsProperties.Add(new VariableSave { Type = "bool", Name = "IsEnabled", Value = true });
            behavior.ToolOnlyVariableReferences.Add("ButtonCategoryState = IsEnabled ? \"Enabled\" : \"Disabled\"");
            canvas.Project.Project.Behaviors.Add(behavior);

            ComponentSave button = canvas.Project.AddComponent("Button");
            button.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ButtonBehavior" });
            InstanceSave ring = canvas.AddInstance(button, "Ring", "Rectangle", x: 0, y: 0, width: 20, height: 20);
            StateSaveCategory category = canvas.Project.AddCategory(button, "ButtonCategory");
            StateSave enabled = canvas.Project.AddState(button, category, "Enabled");
            canvas.Project.AddState(button, category, "Disabled");
            enabled.SetValue("Ring.X", enabledRingX, ring, "float");

            canvas.Tree.Click(canvas.Tree.NodeFor(button));
            scenario(canvas, button);
        });
    }
}
