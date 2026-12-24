using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// An edit that also removes a stored line mode leaves the canvas as a fresh build shows it (#9747). Runs where
/// <see cref="CanvasHarness"/> can.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class SetterStateEditCanvasScenarioTests
{
    [Fact]
    public void EditUndoRedo_OfXOnATextBoxWithAStoredLineMode_ShowWhatAFreshBuildShows()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            FormsTemplateInstanceVariablesScenarioTests.LoadStandardTemplate(canvas.Project);
            ComponentSave row = canvas.Project.AddComponent("ModeRow");
            ComponentSave derived = canvas.Project.AddComponent("DerivedModeRow", "ModeRow");
            // Adding it after the derived component gives that one its Box too.
            canvas.Project.AddInstance(row, "Box", "Controls/TextBox");
            using (canvas.Project.UndoManager.RequestLock(derived))
            {
                derived.DefaultState!.SetValue("Box.LineModeCategoryState", "MultiNoWrap", "LineModeCategory");
            }
            ProjectTreeHarness tree = canvas.Tree;
            tree.Click(tree.NodeFor(row));
            tree.Click(tree.NodeFor(derived));
            tree.Click(tree.NodeFor(derived.Instances.Single(instance => instance.Name == "Box")));
            canvas.Frame();
            ShownLineMode(canvas).ShouldBe("MultiNoWrap");

            tree.Grid.TypeAndEnter("X", "37");
            canvas.Frame();
            derived.DefaultState!.GetValue("Box.LineModeCategoryState").ShouldBeNull("the edit removes the stored state");
            ShouldShowWhatAFreshBuildShows(canvas, "Single");

            tree.Undo();
            canvas.Frame();
            ShouldShowWhatAFreshBuildShows(canvas, "MultiNoWrap");

            tree.Redo();
            canvas.Frame();
            ShouldShowWhatAFreshBuildShows(canvas, "Single");
        });
    }

    private static void ShouldShowWhatAFreshBuildShows(CanvasHarness canvas, string expected)
    {
        string? shown = ShownLineMode(canvas);
        canvas.Wireframe.RefreshAll(forceLayout: true);
        ShownLineMode(canvas).ShouldBe(expected);
        shown.ShouldBe(expected);
    }

    private static string? ShownLineMode(CanvasHarness canvas) =>
        canvas.Wireframe.RootGue!.GetGraphicalUiElementByName("Box")!.GetAppliedState("LineModeCategory");
}
