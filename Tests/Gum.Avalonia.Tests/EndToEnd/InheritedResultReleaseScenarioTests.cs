using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9850 on the canvas: a nudge or a drag ends, by itself or by something else, after it made an inherited line give the
/// inherited value, which removes the line's stored result. The state Wide reads that result.
/// <see cref="DerivedLineDragScenarioTests"/> has the kinds of drag.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class InheritedResultReleaseScenarioTests
{
    [Fact]
    public void Nudge() => ShouldBeFollowed(start: 49, canvas => canvas.Press(Key.Right, PhysicalKey.ArrowRight));

    [Fact]
    public void Drag_EndedByAClickElsewhere() => ShouldBeFollowed(start: 30, canvas =>
    {
        HoldDrag(canvas);
        canvas.Tree.Click(canvas.Tree.NodeFor(canvas.Tree.SelectedState.SelectedElement!.GetInstance("End")!));
        canvas.ReleaseButton();
    });

    // First is 50 by 50 at start, 50.
    private static void HoldDrag(CanvasHarness canvas)
    {
        canvas.PressButton(canvas.WindowPointOf(60, 70));
        canvas.DragTo(canvas.WindowPointOf(95, 70), steps: 5);
    }

    private static void ShouldBeFollowed(float start, Action<CanvasHarness> edit)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ProjectTreeHarness tree = canvas.Tree;
            ComponentSave derived = DerivedLineDragScenarioTests.AddDerivedWithAStateReadingAnInheritedResult(tree, "X", start);
            // Out of the way of First.
            foreach (string name in new[] { "Middle", "End", "Other" })
            {
                derived.DefaultState!.SetValue(name + ".X", 300f, "float");
            }
            StateSave wide = derived.Categories[0].States[0];
            tree.SaveAll();
            tree.TreeManager.RefreshUi();
            tree.Click(tree.NodeFor(derived.GetInstance("First")!));
            canvas.Wireframe.RefreshAll(forceLayout: true);
            canvas.Frame();
            ProjectFileSnapshot before = tree.SnapshotFiles();
            int steps = tree.UndoManager.History.Actions.Count;

            edit(canvas);

            derived.DefaultState!.GetValue("First.X").ShouldBeOfType<float>().ShouldBeGreaterThanOrEqualTo(50f);
            derived.DefaultState.GetValue("Other.Height").ShouldBeNull();
            wide.GetValue("Middle.Height").ShouldBe(50f);
            canvas.SavedElement(derived).AllStates.Single(state => state.Name == "Wide").GetValue("Middle.Height").ShouldBe(50f);
            tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
            canvas.Undo();
            tree.SnapshotFiles().ShouldMatch(before, "one undo takes the edit back");
        });
    }
}
