using System.Numerics;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A category whose states do not all set the same variables, as a file edited outside the tool can have:
/// selecting changes nothing, and an edit of one of its states sets everything that is missing, in the edit's
/// own save and undo step (#9464).
/// </summary>
[Trait("Category", "EndToEnd")]
public class IncompleteCategoryScenarioTests
{
    [AvaloniaFact]
    public void SelectingStatesAndTheCategory_ChangesNothing()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = AddButtonWithIncompleteCategory(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        int stepsAtStart = tree.UndoManager.History.Actions.Count;

        tree.States.Click(tree.States.ItemFor("Looks", "Pressed"));
        tree.States.Click(tree.States.ItemFor("Looks", "Hover"));
        tree.States.Click(tree.States.ItemFor("Looks"));

        AssertIncomplete(button);
        tree.UndoManager.History.Actions.Count.ShouldBe(stepsAtStart);
        tree.SaveAll();
        tree.SnapshotFiles().ShouldMatch(start, "selecting should leave nothing to save");
    }

    [AvaloniaFact]
    public void TypingOneValue_SetsEveryMissingVariableAndList_InOneSaveAndOneUndoStep()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = AddButtonWithIncompleteCategory(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        tree.States.Click(tree.States.ItemFor("Looks", "Hover"));
        int stepsAtStart = tree.UndoManager.History.Actions.Count;

        tree.Grid.TypeAndEnter("X", "30");

        tree.UndoManager.History.Actions.Count.ShouldBe(stepsAtStart + 1);
        AssertComplete(button, hoverX: 30f);
        AssertComplete(tree.Grid.ReadSaved(button), hoverX: 30f);

        tree.Undo();
        AssertIncomplete(button);
        tree.SnapshotFiles().ShouldMatch(start, "one undo should take back the edit and everything it set");

        tree.Redo();
        AssertComplete(button, hoverX: 30f);
        AssertComplete(tree.Grid.ReadSaved(button), hoverX: 30f);
        tree.AssertOracles();
    }

    [AvaloniaFact]
    public void AddingAState_SetsEveryMissingVariableAndList_InOneUndoStep()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = AddButtonWithIncompleteCategory(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();

        tree.Dialogs.AnswerNext<AddStateDialogViewModel>(dialog => { dialog.Value = "Disabled"; return true; });
        tree.States.ClickAddState(tree.States.ItemFor("Looks"));

        foreach (StateSave state in tree.Grid.ReadSaved(button).Categories.Single().States)
        {
            state.Variables.Select(variable => variable.Name).ShouldBe(new[] { "Height", "Width" }, ignoreOrder: true, state.Name);
            state.VariableLists.Select(list => list.Name).ShouldBe(new[] { "Shape.Points" }, state.Name);
        }

        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "one undo should take back the state and everything it set");
    }

    [AvaloniaFact]
    public void MakeDefault_SetsEveryMissingVariableAndList_InOneUndoStep()
    {
        // Records its undo step before it saves, where a typed value saves first.
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = AddButtonWithIncompleteCategory(tree);
        ProjectFileSnapshot start = tree.SnapshotFiles();
        tree.States.Click(tree.States.ItemFor("Looks", "Pressed"));
        int stepsAtStart = tree.UndoManager.History.Actions.Count;

        tree.Grid.PickSetMarkerMenuItem("Width", "Make Default");

        tree.UndoManager.History.Actions.Count.ShouldBe(stepsAtStart + 1);
        StateSaveCategory saved = tree.Grid.ReadSaved(button).Categories.Single();
        saved.States[0].GetValue("Height").ShouldBe(20f);
        saved.States[1].GetVariableListSave("Shape.Points").ShouldNotBeNull();

        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "one undo should take back the reset and everything it set");
    }

    [Fact]
    public void CanvasDragAndNudge_SetEveryMissingVariableAndList_InOneUndoStepEach()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave button = canvas.Project.AddComponent("Button");
            InstanceSave box = canvas.AddInstance(button, "Box", "Rectangle", x: 40, y: 40, width: 60, height: 40);
            AddIncompleteCategory(canvas.Tree, button);
            canvas.Tree.Click(canvas.Tree.NodeFor(box));
            canvas.Tree.States.Click(canvas.Tree.States.ItemFor("Looks", "Hover"));
            canvas.Tree.Click(canvas.Tree.NodeFor(box));
            canvas.Click(canvas.WindowPointOf(70, 60));
            AssertIncomplete(button);
            ProjectFileSnapshot start = canvas.Tree.SnapshotFiles();

            canvas.Drag(canvas.WindowPointOf(70, 60), canvas.WindowPointOf(110, 90));
            canvas.SavedElement(button).Categories.Single().States[1].GetValue("Box.X").ShouldBe(80f, canvas.Describe());
            AssertGapsFilled(canvas.SavedElement(button));
            canvas.Undo();
            canvas.Tree.SnapshotFiles().ShouldMatch(start, "one undo should take back the drag and everything it set");

            canvas.Press(Key.Right, PhysicalKey.ArrowRight);
            canvas.SavedElement(button).Categories.Single().States[1].GetValue("Box.X").ShouldBe(41f, canvas.Describe());
            AssertGapsFilled(canvas.SavedElement(button));
            canvas.Undo();
            canvas.Tree.SnapshotFiles().ShouldMatch(start, "one undo should take back the nudge and everything it set");
        });
    }

    // Looks: Pressed sets Width and the polygon's points, Hover sets Height, so each misses what the other sets.
    private static ComponentSave AddButtonWithIncompleteCategory(ProjectTreeHarness tree)
    {
        ComponentSave button = tree.Project.AddComponent("Button");
        AddIncompleteCategory(tree, button);
        tree.Click(tree.NodeFor(button));
        return button;
    }

    private static void AddIncompleteCategory(ProjectTreeHarness tree, ComponentSave button)
    {
        tree.Project.AddInstance(button, "Shape", "Polygon");
        StateSaveCategory looks = tree.Project.AddCategory(button, "Looks");
        StateSave pressed = tree.Project.AddState(button, looks, "Pressed");
        StateSave hover = tree.Project.AddState(button, looks, "Hover");
        button.GetDefaultStateOrThrow().SetValue("Width", 10f, "float");
        button.GetDefaultStateOrThrow().SetValue("Height", 20f, "float");
        pressed.SetValue("Width", 200f, "float");
        VariableListSave<Vector2> points = new VariableListSave<Vector2> { Name = "Shape.Points", Type = "Vector2" };
        points.Value.AddRange(new[] { new Vector2(0, 0), new Vector2(9, 0), new Vector2(0, 9), new Vector2(0, 0) });
        pressed.VariableLists.Add(points);
        hover.SetValue("Height", 50f, "float");
        tree.SaveAll();
    }

    private static void AssertIncomplete(ComponentSave button)
    {
        List<StateSave> states = button.Categories.Single().States;
        states[0].Variables.Select(variable => variable.Name).ShouldBe(new[] { "Width" });
        states[1].Variables.Select(variable => variable.Name).ShouldBe(new[] { "Height" });
        states[1].VariableLists.ShouldBeEmpty();
    }

    // The gaps hold the Default state's values, and the values the states already set are the same as before.
    private static void AssertGapsFilled(ElementSave button)
    {
        List<StateSave> states = button.Categories.Single().States;
        states[0].GetValue("Width").ShouldBe(200f);
        states[0].GetValue("Height").ShouldBe(20f);
        states[1].GetValue("Width").ShouldBe(10f);
        states[1].GetValue("Height").ShouldBe(50f);
        states[0].GetVariableListSave("Shape.Points").ShouldNotBeNull().ValueAsIList.Count.ShouldBe(4);
        states[1].GetVariableListSave("Shape.Points").ShouldNotBeNull();
    }

    private static void AssertComplete(ElementSave button, float hoverX)
    {
        AssertGapsFilled(button);
        List<StateSave> states = button.Categories.Single().States;
        VariableGridHarness.StoredValue(button, "X", states[0]).ShouldBe(0f);
        VariableGridHarness.StoredValue(button, "X", states[1]).ShouldBe(hoverX);
    }
}
