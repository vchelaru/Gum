using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9608 on the canvas. CI runs the canvas tests by class name, so they are apart from <see cref="InheritedReferenceScenarioTests"/>.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class InheritedReferenceCanvasScenarioTests
{
    // Lid's Y follows Cap's X, which the drag changes. Card owns the line and Big inherits it; both behave the same.
    [Theory]
    [InlineData("Card")]
    [InlineData("Big")]
    public void CanvasDrag_IsFollowedDuringTheDrag_AndIsOneStep(string dragged)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ProjectTreeHarness tree = canvas.Tree;
            ComponentSave card = canvas.Project.AddComponent("Card");
            card.DefaultState!.SetValue("Width", 400f, "float");
            canvas.AddInstance(card, "Cap", "Container", x: 40, y: 40, width: 60, height: 40);
            InstanceSave lid = canvas.AddInstance(card, "Lid", "Container", x: 200, y: 0, width: 20, height: 20);
            tree.Click(tree.NodeFor(lid));
            tree.Grid.TypeLinesAndApply("VariableReferences", "Y = Cap.X");
            InheritedReferenceScenarioTests.AddDerived(tree, "Big", "Card");
            tree.SaveAll();
            ComponentSave edited = InheritedReferenceScenarioTests.Find(tree, dragged);
            ProjectFileSnapshot before = tree.SnapshotFiles();
            tree.Click(tree.NodeFor(edited.GetInstance("Cap")!));
            // AddDerived adds the inherited instances past the canvas.
            canvas.Wireframe.RefreshAll(forceLayout: true);
            canvas.Frame();
            int steps = tree.UndoManager.History.Actions.Count;

            canvas.PressButton(canvas.WindowPointOf(70, 60));
            canvas.DragTo(canvas.WindowPointOf(80, 60), steps: 3);
            Shown("Cap").X.ShouldBe(50f);
            Shown("Lid").Y.ShouldBe(50f);
            canvas.DragTo(canvas.WindowPointOf(90, 60), steps: 3);
            canvas.ReleaseButton();

            Shown("Lid").Y.ShouldBe(60f);
            canvas.SavedValue(edited, "Cap.X").ShouldBe(60f);
            canvas.SavedValue(edited, "Lid.Y").ShouldBe(60f);
            canvas.SavedValue(card, "Lid.Y").ShouldBe(dragged == "Card" ? 60f : 40f);
            tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
            canvas.Undo();
            tree.SnapshotFiles().ShouldMatch(before, "one undo takes the drag back");
            canvas.AssertOracles();

            GraphicalUiElement Shown(string name) => canvas.Wireframe.GetRepresentation(edited.GetInstance(name)!)!;
        });
    }

    // Cap's own Height and Lid's Y both follow Cap's X.
    [Fact]
    public void MakeDefault_TheCanvasFollows()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ProjectTreeHarness tree = canvas.Tree;
            ComponentSave card = canvas.Project.AddComponent("Card");
            InstanceSave cap = canvas.AddInstance(card, "Cap", "Container", x: 45, y: 0, width: 60, height: 40);
            InstanceSave lid = canvas.AddInstance(card, "Lid", "Container", x: 0, y: 0, width: 20, height: 20);
            tree.Click(tree.NodeFor(lid));
            tree.Grid.TypeLinesAndApply("VariableReferences", "Y = Cap.X");
            tree.Click(tree.NodeFor(cap));
            tree.Grid.TypeLinesAndApply("VariableReferences", "Height = @Width + @X");
            Shown().ShouldBe((45f, 105f, 45f));

            tree.Grid.PickRowMenuItem("X", "Make Default");

            Shown().ShouldBe((0f, 60f, 0f));
            canvas.Undo();
            Shown().ShouldBe((45f, 105f, 45f));

            (float X, float Height, float LidY) Shown()
            {
                GraphicalUiElement shownCap = canvas.Wireframe.GetRepresentation(cap)!;
                return (shownCap.X, shownCap.Height, canvas.Wireframe.GetRepresentation(lid)!.Y);
            }
        });
    }
}
