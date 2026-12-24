using Avalonia.Input;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A canvas edit made while a category state is selected changes that state alone, and undo and redo restore both states
/// on disk and on the canvas (#9614). Front sits at 100, 100 in both, 80 by 40.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class CategoryStateCanvasEditScenarioTests
{
    [Fact]
    public void Drag() => ShouldChangeOnlyTheState("X", 120f, canvas =>
        canvas.Drag(canvas.WindowPointOf(140, 120), canvas.WindowPointOf(160, 130), steps: 5));

    [Fact]
    public void Drag_OfAValueOnlyTheDefaultStateSets() => ShouldChangeOnlyTheState("X", 120f, canvas =>
        canvas.Drag(canvas.WindowPointOf(140, 120), canvas.WindowPointOf(160, 130), steps: 5), stateSetsValues: false);

    [Fact]
    public void Nudge() => ShouldChangeOnlyTheState("X", 101f, canvas => canvas.Press(Key.Right, PhysicalKey.ArrowRight));

    [Fact]
    public void Resize() => ShouldChangeOnlyTheState("Width", 100f, canvas =>
        canvas.Drag(canvas.WindowPointOf(183, 143), canvas.WindowPointOf(203, 153), steps: 5));

    [Fact]
    public void Rotate() => ShouldChangeOnlyTheState("Rotation", null, canvas =>
        canvas.Drag(canvas.WindowPointOf(204, 100), canvas.WindowPointOf(100, 0), steps: 6));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Drag_WithALineInTheState_MovesWhatReadsIt(bool byMouse)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            card.GetDefaultStateOrThrow().SetValue("Width", 400f, "float");
            InstanceSave front = canvas.AddInstance(card, "Front", "Container", x: 100, y: 100, width: 80, height: 40);
            canvas.AddInstance(card, "Back", "Container", x: 5, y: 300, width: 80, height: 40);
            StateSave on = canvas.Project.AddState(card, canvas.Project.AddCategory(card, "Mode"), "On");
            on.SetValue("Front.X", 100f, "float");
            on.SetValue("Back.X", 100f, "float");
            on.VariableLists.Add(new VariableListSave<string> { Name = "Back.VariableReferences", Type = "string", Value = { "X = Front.X" } });
            canvas.Tree.SaveAll();
            canvas.Tree.TreeManager.RefreshUi();
            canvas.Tree.Click(canvas.Tree.NodeFor(front));
            canvas.Tree.Grid.Select(on);
            canvas.Tree.Grid.Select(front);
            canvas.Frame();
            ProjectFileSnapshot before = canvas.Tree.SnapshotFiles();

            if (byMouse)
            {
                canvas.Drag(canvas.WindowPointOf(140, 120), canvas.WindowPointOf(160, 120), steps: 5);
            }
            else
            {
                canvas.Press(Key.Right, PhysicalKey.ArrowRight);
            }

            object? moved = SavedState(canvas, card, "On").GetValue("Front.X");
            moved.ShouldBe(byMouse ? 120f : 101f);
            SavedState(canvas, card, "On").GetValue("Back.X").ShouldBe(moved);
            canvas.SavedValue(card, "Back.X").ShouldBe(5f);
            ProjectFileSnapshot after = canvas.Tree.SnapshotFiles();
            canvas.Undo();
            canvas.Tree.SnapshotFiles().ShouldMatch(before, "the undo");
            canvas.Redo();
            canvas.Tree.SnapshotFiles().ShouldMatch(after, "the redo");
        });
    }

    private static void ShouldChangeOnlyTheState(string variable, float? expected, Action<CanvasHarness> edit, bool stateSetsValues = true)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            card.GetDefaultStateOrThrow().SetValue("Width", 400f, "float");
            InstanceSave front = canvas.AddInstance(card, "Front", "Container", x: 100, y: 100, width: 80, height: 40);
            card.GetDefaultStateOrThrow().SetValue("Front.Rotation", 0f, "float");
            StateSave on = canvas.Project.AddState(card, canvas.Project.AddCategory(card, "Mode"), "On");
            if (stateSetsValues)
            {
                foreach ((string name, float value) in new[] { ("X", 100f), ("Y", 100f), ("Width", 80f), ("Height", 40f), ("Rotation", 0f) })
                {
                    on.SetValue("Front." + name, value, "float");
                }
            }
            canvas.Tree.SaveAll();
            canvas.Tree.TreeManager.RefreshUi();
            canvas.Tree.Click(canvas.Tree.NodeFor(front));
            canvas.Tree.Grid.Select(on);
            canvas.Tree.Grid.Select(front);
            canvas.Frame();
            string name2 = "Front." + variable;
            Dictionary<string, object?> defaultBefore = ValuesOf(card.GetDefaultStateOrThrow());
            ProjectFileSnapshot before = canvas.Tree.SnapshotFiles();
            float shownBefore = Shown(canvas, front, variable);
            int steps = canvas.Tree.UndoManager.History.Actions.Count;

            edit(canvas);

            ValuesOf(card.GetDefaultStateOrThrow()).ShouldBe(defaultBefore, "the edit");
            float edited = SavedState(canvas, card, "On").GetValue(name2).ShouldBeOfType<float>();
            edited.ShouldNotBe(shownBefore);
            if (expected != null)
            {
                edited.ShouldBe(expected.Value);
            }
            Shown(canvas, front, variable).ShouldBe(edited);
            canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
            ProjectFileSnapshot after = canvas.Tree.SnapshotFiles();
            for (int round = 1; round <= 2; round++)
            {
                canvas.Undo();
                canvas.Tree.SnapshotFiles().ShouldMatch(before, "undo " + round);
                ValuesOf(card.GetDefaultStateOrThrow()).ShouldBe(defaultBefore, "undo " + round);
                Shown(canvas, front, variable).ShouldBe(shownBefore, "undo " + round);
                canvas.Redo();
                canvas.Tree.SnapshotFiles().ShouldMatch(after, "redo " + round);
                ValuesOf(card.GetDefaultStateOrThrow()).ShouldBe(defaultBefore, "redo " + round);
                Shown(canvas, front, variable).ShouldBe(edited, "redo " + round);
            }
            canvas.AssertOracles();
        });
    }

    private static StateSave SavedState(CanvasHarness canvas, ElementSave element, string name) =>
        canvas.SavedElement(element).AllStates.Single(state => state.Name == name);

    private static Dictionary<string, object?> ValuesOf(StateSave state) =>
        state.Variables.ToDictionary(variable => variable.Name, variable => (object?)variable.Value);

    private static float Shown(CanvasHarness canvas, InstanceSave instance, string variable)
    {
        GraphicalUiElement shown = canvas.Wireframe.AllIpsos.Single(ipso => ipso.Name == instance.Name);
        return variable switch
        {
            "X" => shown.X,
            "Width" => shown.Width,
            _ => shown.Rotation,
        };
    }
}
