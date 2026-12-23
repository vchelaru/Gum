using System;
using System.Numerics;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.Avalonia.Tests.Animations;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Dialogs;
using Gum.Services.Dialogs;
using GumRuntime;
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

    [AvaloniaTheory]
    [InlineData("trash can")]
    [InlineData("make default")]
    [InlineData("rename instance")]
    [InlineData("rename component")]
    [InlineData("rename state")]
    [InlineData("delete instance")]
    [InlineData("save all, then edit the default state")]
    public void AnEditThatSetsNoValueInTheCategory_FillsNoGap_AlsoAfterUndoAndRedo(string edit)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        AddIncompleteCategory(tree, button);
        InstanceSave shape = button.GetInstance("Shape")!;
        StateSave pressed = button.Categories.Single().States[0];
        pressed.SetValue("Shape.X", 5f, "float");
        pressed.SetValue("Height", 60f, "float");
        tree.SaveAll();
        if (edit == "save all, then edit the default state")
        {
            // Unsorted in memory, as an edit can leave it. The save sorts, which must not count as an edit.
            pressed.Variables.Reverse();
        }
        tree.Click(tree.NodeFor(button));
        ProjectFileSnapshot start = tree.SnapshotFiles();
        List<string> expected = NamesPerState(button);

        switch (edit)
        {
            case "trash can":
                tree.States.Click(tree.States.ItemFor("Looks"));
                tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
                ((VariableRemoveButton)tree.Grid.Row("Width").Displayer!).Remove();
                tree.Grid.Settle();
                expected.Remove("Pressed.Width");
                break;
            case "make default":
                tree.States.Click(tree.States.ItemFor("Looks", "Hover"));
                tree.Grid.PickSetMarkerMenuItem("Height", "Make Default");
                button.Categories.Single().States[1].GetValue("Height").ShouldBe(20f);
                break;
            case "rename instance":
                tree.Click(tree.NodeFor(shape));
                tree.Grid.TypeAndEnter("Name", "Crate");
                expected = expected.Select(name => name.Replace("Shape", "Crate")).ToList();
                break;
            case "rename component":
                tree.Dialogs.AnswerNext<RenameElementDialogViewModel>(dialog => { dialog.Value = "Panel"; return true; });
                tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
                tree.Press(Key.F2, PhysicalKey.F2);
                button.Name.ShouldBe("Panel");
                break;
            case "rename state":
                tree.States.RightClick(tree.States.ItemFor("Looks", "Hover"));
                tree.Dialogs.AnswerNextUserString("Over");
                tree.States.PickMenu("Rename \"Hover\"");
                expected = expected.Select(name => name.Replace("Hover", "Over")).ToList();
                break;
            case "delete instance":
                tree.Click(tree.NodeFor(shape));
                tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
                tree.Press(Key.Delete, PhysicalKey.Delete);
                expected.RemoveAll(name => name.Contains("Shape"));
                break;
            case "save all, then edit the default state":
                tree.SaveAll();
                tree.Grid.TypeAndEnter("X", "30");
                break;
        }

        NamesPerState(button).ShouldBe(expected, ignoreOrder: true);
        NamesPerState(tree.Grid.ReadSaved(button)).ShouldBe(expected, ignoreOrder: true);

        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "one undo should take back the edit");
        tree.Redo();
        NamesPerState(tree.Grid.ReadSaved(button)).ShouldBe(expected, ignoreOrder: true);
    }

    // gumcli edit does the same (EditIncompleteCategoryTests.ClearedReferenceLines_StayCleared...).
    [AvaloniaFact]
    public void ReferenceLinesTypedAway_StayAway_AndLaterEditsKeepTheStatesValues()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = AddButtonWithIncompleteCategory(tree);
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = Width");
        tree.States.Click(tree.States.ItemFor("Looks", "Hover"));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Y = Width");

        tree.Grid.TypeLinesAndApply("VariableReferences");
        tree.Grid.TypeAndEnter("X", "30");
        tree.Grid.TypeAndEnter("Width", "70");

        AssertHoverHasNoLines(tree.Grid.ReadSaved(button), width: 70f);

        tree.Undo();
        AssertHoverHasNoLines(tree.Grid.ReadSaved(button), width: 10f);
        tree.Undo();
        tree.Undo();
        tree.Grid.ReadSaved(button).Categories.Single().States[1].GetVariableListSave("VariableReferences")
            .ShouldNotBeNull().ValueAsIList.ShouldBe(new[] { "Y = Width" });

        tree.Redo();
        tree.Redo();
        tree.Redo();
        AssertHoverHasNoLines(tree.Grid.ReadSaved(button), width: 70f);
    }

    [AvaloniaFact]
    public void MakeDefaultOnAStatesReferenceLines_LeavesNoLines_AndLaterEditsKeepTheStatesValues()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = AddButtonWithIncompleteCategory(tree);
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = Width");
        tree.States.Click(tree.States.ItemFor("Looks", "Hover"));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Y = Width");

        tree.Grid.PickSetMarkerMenuItem("VariableReferences", "Make Default");
        tree.Grid.TypeAndEnter("Width", "70");

        AssertHoverHasNoLines(tree.Grid.ReadSaved(button), width: 70f);
    }

    // gumcli edit does the same (EditIncompleteCategoryTests.FilledReferenceLines_StoreTheValuesTheyGive_InEveryState).
    // With no state setting Height, the default state's line stays there and no state stores a Height.
    [AvaloniaTheory]
    [InlineData("Height = Width * 1", false, true, false)]
    [InlineData("Height = Width * 1", false, true, true)]
    [InlineData("Y = X", true, true, false)]
    [InlineData("Y = X", true, true, true)]
    [InlineData("Y = X", false, false, false)]
    [InlineData("Y = X", false, false, true)]
    public void FilledReferenceLines_StoreTheValuesTheyGive_AndChangeNoShownSize(string pressedLine, bool wideHasItsOwnLine, bool storesHeight, bool onCanvas)
    {
        using IDisposable harness = OpenTree(onCanvas, out ProjectTreeHarness tree, out CanvasHarness? canvas);
        ComponentSave button = tree.Project.AddComponent("Button");
        StateSaveCategory looks = tree.Project.AddCategory(button, "Looks");
        button.GetDefaultStateOrThrow().SetValue("Width", 10f, "float");
        tree.Project.AddState(button, looks, "Pressed").SetValue("Width", 100f, "float");
        tree.Project.AddState(button, looks, "Hover").SetValue("Width", 200f, "float");
        StateSave wide = tree.Project.AddState(button, looks, "Wide");
        wide.SetValue("Width", 300f, "float");
        wide.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string",
            Value = wideHasItsOwnLine ? new List<string> { "Height = Width" } : new List<string>()
        });
        tree.SaveAll();
        tree.Click(tree.NodeFor(button));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = Width");
        List<float> shownBefore = ShownHeights();
        tree.States.Click(tree.States.ItemFor("Looks", "Pressed"));
        ProjectFileSnapshot start = tree.SnapshotFiles();

        tree.Grid.TypeLinesAndApply("VariableReferences", pressedLine);

        AssertStored();
        ProjectFileSnapshot result = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "one undo should take back the lines and every value they gave");
        tree.Redo();
        AssertStored();
        tree.SnapshotFiles().ShouldMatch(result, "redo should give exactly what the edit gave");
        ShownHeights().ShouldBe(shownBefore);

        void AssertStored()
        {
            ElementSave saved = tree.Grid.ReadSaved(button);
            saved.Categories.Single().States.Select(state => state.GetVariableSave("Height")?.Value)
                .ShouldBe(storesHeight ? new object?[] { 100f, 200f, 300f } : new object?[] { null, null, null });
            button.GetStatesWithUnpropagatedReferences().ShouldBeEmpty();
        }

        List<float> ShownHeights()
        {
            List<float> heights = new List<float>();
            if (canvas == null)
            {
                return heights;
            }
            foreach (string state in new[] { "Pressed", "Hover", "Wide" })
            {
                tree.States.Click(tree.States.ItemFor("Looks", state));
                heights.Add(canvas.Wireframe.RootGue!.Height);
            }
            return heights;
        }
    }

    // The new state keeps following the style: a copied value alone would freeze it.
    // gumcli edit does the same (EditIncompleteCategoryTests.AStateGivenAValueByAFill_KeepsFollowingTheDefaultStatesLine).
    [AvaloniaTheory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void AStateGivenAValueByAFill_KeepsFollowingTheDefaultStatesLine_ButAClearedLineStaysOut(bool pressedGetsALine, bool onCanvas)
    {
        using IDisposable harness = OpenTree(onCanvas, out ProjectTreeHarness tree, out CanvasHarness? canvas);
        ComponentSave styles = tree.Project.AddComponent("Styles");
        InstanceSave primary = tree.Project.AddInstance(styles, "Primary", "Container");
        styles.GetDefaultStateOrThrow().SetValue("Primary.Height", 20f, "float");
        ComponentSave button = tree.Project.AddComponent("Button", "Container");
        StateSaveCategory looks = tree.Project.AddCategory(button, "Looks");
        tree.Project.AddState(button, looks, "Pressed");
        tree.Project.AddState(button, looks, "Fresh");
        StateSave hover = tree.Project.AddState(button, looks, "Hover");
        hover.SetValue("Height", 50f, "float");
        foreach (StateSave state in looks.States)
        {
            state.VariableLists.Add(new VariableListSave<string> { Name = "VariableReferences", Type = "string" });
        }
        tree.SaveAll();
        tree.Click(tree.NodeFor(button));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = Components/Styles.Primary.Height");
        // Clearing Hover's line leaves the value the line gave.
        tree.States.Click(tree.States.ItemFor("Looks", "Hover"));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = 25 * 2");
        tree.Grid.TypeLinesAndApply("VariableReferences");
        looks.States[1].Variables.RemoveAll(variable => variable.Name == "Height");
        looks.States[1].VariableLists.Single().ValueAsIList.Clear();
        looks.States[0].Variables.RemoveAll(variable => variable.Name == "Height");
        looks.States[0].VariableLists.Single().ValueAsIList.Clear();
        tree.SaveAll();
        tree.Click(tree.NodeFor(primary));
        tree.Click(tree.NodeFor(button));
        tree.States.Click(tree.States.ItemFor("Looks", "Pressed"));
        ProjectFileSnapshot start = tree.SnapshotFiles();

        if (pressedGetsALine)
        {
            tree.Grid.TypeLinesAndApply("VariableReferences", "Height = Width * 1");
        }
        else
        {
            tree.Grid.TypeAndEnter("Height", "66");
        }

        ProjectFileSnapshot result = tree.SnapshotFiles();
        tree.Undo();
        tree.SnapshotFiles().ShouldMatch(start, "one undo should take back the edit and everything it filled");
        tree.Redo();
        tree.SnapshotFiles().ShouldMatch(result, "redo should give exactly what the edit gave");

        tree.Click(tree.NodeFor(primary));
        tree.Grid.TypeAndEnter("Height", "77");

        List<StateSave> saved = tree.Grid.ReadSaved(button).Categories.Single().States;
        saved[1].GetVariableSave("Height").ShouldNotBeNull().Value.ShouldBe(77f);
        saved[1].GetVariableListSave("VariableReferences")!.ValueAsIList.ShouldBe(new[] { "Height = Components/Styles.Primary.Height" });
        saved[2].GetVariableSave("Height").ShouldNotBeNull().Value.ShouldBe(50f);
        saved[2].GetVariableListSave("VariableReferences")!.ValueAsIList.Count.ShouldBe(0);
        if (canvas == null)
        {
            return;
        }
        tree.Click(tree.NodeFor(button));
        tree.States.Click(tree.States.ItemFor("Looks", "Fresh"));
        canvas.Wireframe.RootGue!.Height.ShouldBe(77f);
        tree.States.Click(tree.States.ItemFor("Looks", "Hover"));
        canvas.Wireframe.RootGue!.Height.ShouldBe(50f);
    }

    // The Variables tab doesn't let X be typed, because Label's line sets it, but the canvas can move Caption. Moving it in
    // Big stores an X in Normal too, with Label's line, so Normal still follows the source (#9534).
    [Theory]
    [InlineData("Components/Styles.Strong.X", "Components/Styles.Strong.X")]
    [InlineData("Y", "@Y")]
    public void AStateThatFollowsALineOfTheInstancesType_KeepsFollowing_WhenASiblingIsMovedOnTheCanvas(string typeSource, string normalSource)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ProjectTreeHarness tree = canvas.Tree;
            ComponentSave styles = tree.Project.AddComponent("Styles");
            InstanceSave strong = tree.Project.AddInstance(styles, "Strong", "Container");
            styles.GetDefaultStateOrThrow().SetValue("Strong.X", 18f, "float");
            ComponentSave label = tree.Project.AddComponent("Label", "Container");
            label.GetDefaultStateOrThrow().SetValue("Y", 18f, "float");
            label.GetDefaultStateOrThrow().SetValue("Width", 60f, "float");
            label.GetDefaultStateOrThrow().SetValue("Height", 40f, "float");
            ComponentSave button = tree.Project.AddComponent("Button", "Container");
            InstanceSave caption = tree.Project.AddInstance(button, "Caption", "Label");
            StateSaveCategory looks = tree.Project.AddCategory(button, "Looks");
            tree.Project.AddState(button, looks, "Normal");
            tree.Project.AddState(button, looks, "Big");
            tree.SaveAll();
            tree.Click(tree.NodeFor(label));
            tree.Grid.TypeLinesAndApply("VariableReferences", "X = " + typeSource);
            tree.Click(tree.NodeFor(button));
            tree.States.Click(tree.States.ItemFor("Looks", "Big"));
            tree.Click(tree.NodeFor(caption));
            canvas.Click(canvas.WindowPointOf(40, 40));
            ProjectFileSnapshot start = tree.SnapshotFiles();

            canvas.Press(Key.Right, PhysicalKey.ArrowRight);

            AssertStates(18f);
            canvas.Undo();
            tree.SnapshotFiles().ShouldMatch(start, "one undo should take back the move and the line");
            canvas.Redo();
            AssertStates(18f);

            // Coming from another component selects the Default state.
            tree.Click(tree.NodeFor(strong));
            if (typeSource == "Y")
            {
                tree.Click(tree.NodeFor(button));
                tree.Click(tree.NodeFor(caption));
            }
            tree.Grid.TypeAndEnter(typeSource == "Y" ? "Y" : "X", "77");
            AssertStates(77f);
            foreach ((string state, float x) in new[] { ("Normal", 77f), ("Big", 19f) })
            {
                tree.Click(tree.NodeFor(button));
                tree.States.Click(tree.States.ItemFor("Looks", state));
                canvas.Wireframe.RootGue!.GetGraphicalUiElementByName("Caption")!.X.ShouldBe(x);
            }

            // A move in Normal wins over the line that the fill gave it.
            tree.Click(tree.NodeFor(button));
            tree.States.Click(tree.States.ItemFor("Looks", "Normal"));
            tree.Click(tree.NodeFor(caption));
            canvas.Click(canvas.WindowPointOf(100, typeSource == "Y" ? 97 : 38));
            canvas.Press(Key.Right, PhysicalKey.ArrowRight);
            StateSave normal = canvas.SavedElement(button).Categories.Single().States[0];
            normal.GetValue("Caption.X").ShouldBe(78f, canvas.Describe());
            normal.GetVariableListSave("Caption.VariableReferences").ShouldNotBeNull().ValueAsIList.Count.ShouldBe(0);
            canvas.Wireframe.RootGue!.GetGraphicalUiElementByName("Caption")!.X.ShouldBe(78f);

            void AssertStates(float normalX)
            {
                List<StateSave> saved = canvas.SavedElement(button).Categories.Single().States;
                saved[0].GetVariableSave("Caption.X").ShouldNotBeNull().Value.ShouldBe(normalX);
                saved[0].GetVariableListSave("Caption.VariableReferences").ShouldNotBeNull().ValueAsIList.ShouldBe(new[] { "X = " + normalSource });
                saved[1].GetVariableSave("Caption.X").ShouldNotBeNull(canvas.Describe()).Value.ShouldBe(19f);
            }
        });
    }

    // gumcli edit does the same (EditIncompleteCategoryTests.AStateThatFollowsALineOfTheInstancesType_IsFilledOnlyForAPlainValue).
    [AvaloniaTheory]
    [InlineData("Components/Styles.Strong.Height", false)]
    [InlineData("Components/Styles.Strong.Height", true)]
    [InlineData("Width", false)]
    [InlineData("Width", true)]
    public void AStateThatFollowsALineOfTheInstancesType_KeepsFollowing_WhenASiblingGetsALine(string typeSource, bool onCanvas)
    {
        using IDisposable harness = OpenTree(onCanvas, out ProjectTreeHarness tree, out CanvasHarness? canvas);
        ComponentSave styles = tree.Project.AddComponent("Styles");
        InstanceSave strong = tree.Project.AddInstance(styles, "Strong", "Container");
        styles.GetDefaultStateOrThrow().SetValue("Strong.Height", 18f, "float");
        ComponentSave label = tree.Project.AddComponent("Label", "Container");
        label.GetDefaultStateOrThrow().SetValue("Width", 18f, "float");
        ComponentSave button = tree.Project.AddComponent("Button", "Container");
        InstanceSave caption = tree.Project.AddInstance(button, "Caption", "Label");
        StateSaveCategory looks = tree.Project.AddCategory(button, "Looks");
        tree.Project.AddState(button, looks, "Normal");
        tree.Project.AddState(button, looks, "Big");
        tree.SaveAll();
        tree.Click(tree.NodeFor(label));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = " + typeSource);
        tree.Click(tree.NodeFor(button));
        tree.States.Click(tree.States.ItemFor("Looks", "Big"));
        tree.Click(tree.NodeFor(caption));

        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = 15 * 2");

        foreach (float value in new[] { 18f, 77f, 99f })
        {
            tree.Click(typeSource == "Width" ? tree.NodeFor(label) : tree.NodeFor(strong));
            tree.Grid.TypeAndEnter(typeSource == "Width" ? "Width" : "Height", value.ToString());
            List<StateSave> saved = tree.Grid.ReadSaved(button).Categories.Single().States;
            // Without a stored value the state shows its type's.
            (saved[0].GetVariableSave("Caption.Height")?.Value ?? value).ShouldBe(value);
            tree.Grid.ReadSaved(label).GetDefaultStateOrThrow().GetValue("Height").ShouldBe(value);
            saved[1].GetVariableSave("Caption.Height").ShouldNotBeNull().Value.ShouldBe(30f);
            if (canvas == null)
            {
                continue;
            }
            tree.Click(tree.NodeFor(button));
            tree.States.Click(tree.States.ItemFor("Looks", "Normal"));
            canvas.Wireframe.RootGue!.GetGraphicalUiElementByName("Caption")!.Height.ShouldBe(value);
            tree.States.Click(tree.States.ItemFor("Looks", "Big"));
            canvas.Wireframe.RootGue!.GetGraphicalUiElementByName("Caption")!.Height.ShouldBe(30f);
        }
    }

    // gumcli edit does the same (EditIncompleteCategoryTests.AStateThatSelectsAStateOfTheInstancesType_IsFilledWithTheValueItShows).
    [AvaloniaTheory]
    [InlineData("value", false)]
    [InlineData("value", true)]
    [InlineData("value, and the Default state has one", false)]
    [InlineData("value, and the Default state has one", true)]
    [InlineData("line", false)]
    [InlineData("line", true)]
    [InlineData("line, and the type state has one", false)]
    [InlineData("line, and the type state has one", true)]
    public void AStateThatSelectsAStateOfTheInstancesType_KeepsShowingItsValue_WhenASiblingIsEdited(string edit, bool onCanvas)
    {
        using IDisposable harness = OpenTree(onCanvas, out ProjectTreeHarness tree, out CanvasHarness? canvas);
        ComponentSave label = tree.Project.AddComponent("Label", "Container");
        label.GetDefaultStateOrThrow().SetValue("Height", 150f, "float");
        StateSaveCategory style = tree.Project.AddCategory(label, "Style");
        tree.Project.AddState(label, style, "Plain").SetValue("Height", 60f, "float");
        StateSave tall = tree.Project.AddState(label, style, "Tall");
        tall.SetValue("Height", 44f, "float");
        bool typeStateHasALine = edit.Contains("type state");
        if (typeStateHasALine)
        {
            tall.VariableLists.Add(new VariableListSave<string> { Name = "VariableReferences", Type = "string", Value = { "Height = 11 * 4" } });
        }
        ComponentSave button = tree.Project.AddComponent("Button", "Container");
        InstanceSave caption = tree.Project.AddInstance(button, "Caption", "Label");
        StateSaveCategory looks = tree.Project.AddCategory(button, "Looks");
        if (edit.Contains("Default state"))
        {
            button.GetDefaultStateOrThrow().SetValue("Caption.Height", 50f, "float");
        }
        tree.Project.AddState(button, looks, "Normal").SetValue("Caption.StyleState", "Tall", "Style");
        tree.Project.AddState(button, looks, "Big").SetValue("Caption.StyleState", "Plain", "Style");
        tree.SaveAll();
        tree.Click(tree.NodeFor(button));
        AssertNormalShows44();
        tree.States.Click(tree.States.ItemFor("Looks", "Big"));
        tree.Click(tree.NodeFor(caption));

        if (edit.StartsWith("value"))
        {
            tree.Grid.TypeAndEnter("Height", "30");
        }
        else
        {
            tree.Grid.TypeLinesAndApply("VariableReferences", "Height = 15 * 2");
        }

        List<StateSave> saved = tree.Grid.ReadSaved(button).Categories.Single().States;
        saved[0].GetVariableSave("Caption.Height")?.Value.ShouldBe(typeStateHasALine ? null : 44f);
        (saved[0].GetVariableSave("Caption.Height") == null).ShouldBe(typeStateHasALine);
        saved[1].GetVariableSave("Caption.Height").ShouldNotBeNull().Value.ShouldBe(30f);
        tree.Click(tree.NodeFor(button));
        AssertNormalShows44();

        void AssertNormalShows44()
        {
            tree.States.Click(tree.States.ItemFor("Looks", "Normal"));
            canvas?.Wireframe.RootGue!.GetGraphicalUiElementByName("Caption")!.Height.ShouldBe(44f);
        }
    }

    // Without a Height in the category the line is not copied, and the state follows the default state's line.
    [AvaloniaTheory]
    [InlineData("Height = Components/Styles.Dark.Height", 77f, 30f, false)]
    [InlineData("Height = Components/Styles.Dark.Height", 77f, 30f, true)]
    [InlineData("Y = X", null, 77f, false)]
    [InlineData("Y = X", null, 77f, true)]
    public void AnAddedState_FollowsTheSourceOfTheDefaultStatesLines(string pressedLine, object? storedHeight, float pressedShows, bool onCanvas)
    {
        using IDisposable harness = OpenTree(onCanvas, out ProjectTreeHarness tree, out CanvasHarness? canvas);
        ComponentSave styles = tree.Project.AddComponent("Styles");
        InstanceSave primary = tree.Project.AddInstance(styles, "Primary", "Container");
        InstanceSave dark = tree.Project.AddInstance(styles, "Dark", "Container");
        styles.GetDefaultStateOrThrow().SetValue("Primary.Height", 20f, "float");
        styles.GetDefaultStateOrThrow().SetValue("Dark.Height", 30f, "float");
        ComponentSave button = tree.Project.AddComponent("Button", "Container");
        StateSaveCategory looks = tree.Project.AddCategory(button, "Looks");
        tree.Project.AddState(button, looks, "Pressed");
        tree.SaveAll();
        tree.Click(tree.NodeFor(button));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = Components/Styles.Primary.Height");
        tree.States.Click(tree.States.ItemFor("Looks", "Pressed"));
        tree.Grid.TypeLinesAndApply("VariableReferences", pressedLine);

        tree.Dialogs.AnswerNext<AddStateDialogViewModel>(dialog => { dialog.Value = "Disabled"; return true; });
        tree.States.ClickAddState(tree.States.ItemFor("Looks"));
        tree.Click(tree.NodeFor(primary));
        tree.Grid.TypeAndEnter("Height", "77");

        ElementSave saved = tree.Grid.ReadSaved(button);
        saved.GetDefaultStateOrThrow().GetValue("Height").ShouldBe(77f);
        saved.Categories.Single().States[1].GetVariableSave("Height")?.Value.ShouldBe(storedHeight);
        if (canvas == null)
        {
            return;
        }
        tree.Click(tree.NodeFor(button));
        tree.States.Click(tree.States.ItemFor("Looks", "Disabled"));
        canvas.Wireframe.RootGue!.Height.ShouldBe(77f);
        tree.States.Click(tree.States.ItemFor("Looks", "Pressed"));
        canvas.Wireframe.RootGue!.Height.ShouldBe(pressedShows);
    }

    // The canvas needs a graphics device, which CI's Linux job lacks, so each case also runs without one.
    // gumcli edit does the same (EditIncompleteCategoryTests.AddState_FillsEveryUnsetSelectorOfAnInstance).
    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddingAState_FillsEveryUnsetSelectorOfAnInstance(bool onCanvas)
    {
        using IDisposable harness = OpenTree(onCanvas, out ProjectTreeHarness tree, out CanvasHarness? canvas);
        ComponentSave leaf = tree.Project.AddComponent("Leaf", "Container");
        StateSaveCategory mode = tree.Project.AddCategory(leaf, "Mode");
        tree.Project.AddState(leaf, mode, "Bright").SetValue("Height", 50f, "float");
        tree.Project.AddState(leaf, mode, "Dim").SetValue("Height", 60f, "float");
        StateSaveCategory style = tree.Project.AddCategory(leaf, "Style");
        tree.Project.AddState(leaf, style, "On").SetValue("Width", 100f, "float");
        tree.Project.AddState(leaf, style, "Off").SetValue("Width", 400f, "float");
        foreach (StateSaveCategory category in leaf.Categories)
        {
            leaf.GetDefaultStateOrThrow().Variables.Add(new VariableSave { Name = category.Name + "State", Type = category.Name, SetsValue = true });
        }
        ComponentSave host = tree.Project.AddComponent("Host", "Container");
        tree.Project.AddInstance(host, "Two", "Leaf");
        StateSaveCategory looks = tree.Project.AddCategory(host, "Looks");
        tree.Project.AddState(host, looks, "A");
        StateSave b = tree.Project.AddState(host, looks, "B");
        b.SetValue("Two.ModeState", "Dim", "Mode");
        b.SetValue("Two.StyleState", "Off", "Style");
        tree.SaveAll();

        tree.Project.AddState(host, looks, "C");

        looks.States.Select(state => state.GetVariableSave("Two.ModeState")?.Value).ShouldBe(new object?[] { "Bright", "Dim", "Bright" });
        looks.States.Select(state => state.GetVariableSave("Two.StyleState")?.Value).ShouldBe(new object?[] { "On", "Off", "On" });
        tree.Click(tree.NodeFor(host));
        AssertShows("A", 100f);
        AssertShows("B", 400f);
        AssertShows("A", 100f);

        void AssertShows(string state, float width)
        {
            tree.States.Click(tree.States.ItemFor("Looks", state));
            canvas?.Wireframe.RootGue!.GetGraphicalUiElementByName("Two")!.Width.ShouldBe(width);
        }
    }

    // gumcli edit does the same (EditIncompleteCategoryTests.ASelectorSetByAnEdit_ShowsItsInnerValue_WhenASiblingSetsTheVariable).
    [AvaloniaTheory]
    [InlineData("A", "B", false)]
    [InlineData("A", "B", true)]
    [InlineData("B", "A", false)]
    [InlineData("B", "A", true)]
    public void ASelectorSetByAnEdit_ShowsItsInnerValue_WhenASiblingSetsTheVariable(string editedState, string sibling, bool onCanvas)
    {
        using IDisposable harness = OpenTree(onCanvas, out ProjectTreeHarness tree, out CanvasHarness? canvas);
        ComponentSave leaf = tree.Project.AddComponent("Leaf", "Container");
        tree.Project.AddState(leaf, tree.Project.AddCategory(leaf, "Style"), "Off").SetValue("Height", 158f, "float");
        ComponentSave mid = tree.Project.AddComponent("Mid", "Container");
        tree.Project.AddInstance(mid, "Inner", "Leaf");
        mid.GetDefaultStateOrThrow().Variables.Add(new VariableSave { Name = "Inner.Height", ExposedAsName = "InnerHeight", Type = "float" });
        StateSaveCategory tone = tree.Project.AddCategory(mid, "Tone");
        tree.Project.AddState(mid, tone, "On");
        tree.Project.AddState(mid, tone, "Low").SetValue("Inner.StyleState", "Off", "Style");
        ComponentSave host = tree.Project.AddComponent("Host", "Container");
        InstanceSave one = tree.Project.AddInstance(host, "One", "Mid");
        host.GetDefaultStateOrThrow().SetValue("One.InnerHeight", 484f, "float");
        StateSaveCategory looks = tree.Project.AddCategory(host, "Looks");
        tree.Project.AddState(host, looks, "A");
        tree.Project.AddState(host, looks, "B");
        // Set last, because adding a state would fill it.
        looks.States.Single(state => state.Name == sibling).SetValue("One.InnerHeight", 970f, "float");
        tree.SaveAll();
        tree.Click(tree.NodeFor(host));
        AssertShows(editedState, 484f);
        tree.Click(tree.NodeFor(one));

        tree.Grid.PickComboItem("ToneState", "Low");

        List<StateSave> saved = tree.Grid.ReadSaved(host).Categories.Single().States;
        saved.Single(state => state.Name == editedState).GetVariableSave("One.InnerHeight").ShouldNotBeNull().Value.ShouldBe(158f);
        tree.Click(tree.NodeFor(host));
        AssertShows(editedState, 158f);
        AssertShows(sibling, 970f);

        void AssertShows(string state, float height)
        {
            tree.States.Click(tree.States.ItemFor("Looks", state));
            canvas?.Wireframe.RootGue!.GetGraphicalUiElementByName("One")!.GetGraphicalUiElementByName("Inner")!.Height.ShouldBe(height);
        }
    }

    // gumcli edit does the same (EditIncompleteCategoryTests.AFilledSelector_KeepsTheValuesTheStateShows).
    [AvaloniaTheory]
    [InlineData("A", "Width", false)]
    [InlineData("A", "Width", true)]
    [InlineData("B", "Width", false)]
    [InlineData("B", "Width", true)]
    [InlineData("B", "ModeState", false)]
    [InlineData("B", "ModeState", true)]
    public void AFilledSelector_KeepsTheValuesTheStateShows(string editedState, string variable, bool onCanvas)
    {
        using IDisposable harness = OpenTree(onCanvas, out ProjectTreeHarness tree, out CanvasHarness? canvas);
        ComponentSave leaf = tree.Project.AddComponent("Leaf", "Container");
        StateSaveCategory mode = tree.Project.AddCategory(leaf, "Mode");
        tree.Project.AddState(leaf, mode, "Bright");
        tree.Project.AddState(leaf, mode, "Dim").SetValue("Width", 372f, "float");
        StateSaveCategory style = tree.Project.AddCategory(leaf, "Style");
        tree.Project.AddState(leaf, style, "Off");
        tree.Project.AddState(leaf, style, "On").SetValue("Width", 349f, "float");
        ComponentSave host = tree.Project.AddComponent("Host", "Container");
        InstanceSave one = tree.Project.AddInstance(host, "One", "Leaf");
        InstanceSave two = tree.Project.AddInstance(host, "Two", "Leaf");
        host.GetDefaultStateOrThrow().SetValue("Two.StyleState", "On", "Style");
        bool setsSelector = variable == "ModeState";
        if (!setsSelector)
        {
            host.GetDefaultStateOrThrow().SetValue("Two.Width", 439f, "float");
        }
        StateSaveCategory looks = tree.Project.AddCategory(host, "Looks");
        StateSave a = tree.Project.AddState(host, looks, "A");
        tree.Project.AddState(host, looks, "B");
        // Set last, because adding a state would fill it.
        a.SetValue("Two.StyleState", "Off", "Style");
        tree.SaveAll();
        tree.Click(tree.NodeFor(host));
        AssertBShows(setsSelector ? 349f : 439f);
        tree.States.Click(tree.States.ItemFor("Looks", editedState));
        tree.Click(tree.NodeFor(setsSelector ? two : one));

        if (setsSelector)
        {
            tree.Grid.PickComboItem("ModeState", "Dim");
        }
        else
        {
            tree.Grid.TypeAndEnter("Width", "829");
        }

        float expected = setsSelector ? 372f : 439f;
        StateSave b = tree.Grid.ReadSaved(host).Categories.Single().States[1];
        b.GetVariableSave("Two.StyleState").ShouldNotBeNull().Value.ShouldBe("On");
        b.GetVariableSave("Two.Width").ShouldNotBeNull().Value.ShouldBe(expected);
        tree.Click(tree.NodeFor(host));
        AssertBShows(expected);

        void AssertBShows(float width)
        {
            tree.States.Click(tree.States.ItemFor("Looks", "B"));
            canvas?.Wireframe.RootGue!.GetGraphicalUiElementByName("Two")!.Width.ShouldBe(width);
        }
    }

    private static IDisposable OpenTree(bool onCanvas, out ProjectTreeHarness tree, out CanvasHarness? canvas)
    {
        if (!onCanvas)
        {
            canvas = null;
            tree = new ProjectTreeHarness();
            return tree;
        }
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        canvas = new CanvasHarness();
        tree = canvas.Tree;
        return canvas;
    }

    // Pressed's line leaves Hover without a list. The default state's line would overwrite Hover's Height.
    [AvaloniaFact]
    public void AStateWithoutReferenceLines_KeepsItsValues_WhenASiblingGetsLines_AndAnAddedStateShowsTheDefaultValues()
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = AddButtonWithIncompleteCategory(tree);
        tree.Grid.TypeLinesAndApply("VariableReferences", "Height = Width");
        tree.States.Click(tree.States.ItemFor("Looks", "Pressed"));
        tree.Grid.TypeLinesAndApply("VariableReferences", "Y = Width");
        tree.States.Click(tree.States.ItemFor("Looks", "Hover"));

        tree.Grid.TypeAndEnter("X", "30");
        tree.Grid.TypeAndEnter("Width", "70");

        AssertHoverHasNoLines(tree.Grid.ReadSaved(button), width: 70f);
        tree.Undo();
        AssertHoverHasNoLines(tree.Grid.ReadSaved(button), width: 10f);
        tree.Redo();
        AssertHoverHasNoLines(tree.Grid.ReadSaved(button), width: 70f);

        tree.Dialogs.AnswerNext<AddStateDialogViewModel>(dialog => { dialog.Value = "Disabled"; return true; });
        tree.States.ClickAddState(tree.States.ItemFor("Looks"));

        ElementSave saved = tree.Grid.ReadSaved(button);
        StateSave defaultState = saved.GetDefaultStateOrThrow();
        StateSave added = saved.Categories.Single().States[2];
        added.GetVariableListSave("VariableReferences").ShouldNotBeNull().ValueAsIList.ShouldBe(new[] { "Height = Width" });
        added.GetValue("Width").ShouldBe(defaultState.GetValue("Width"));
        added.GetValue("Height").ShouldBe(defaultState.GetValue("Height"));
    }

    // The default state's line would make Height follow Width.
    private static void AssertHoverHasNoLines(ElementSave button, float width)
    {
        StateSave hover = button.Categories.Single().States[1];
        hover.GetVariableListSave("VariableReferences").ShouldNotBeNull().ValueAsIList.Count.ShouldBe(0);
        hover.GetValue("Width").ShouldBe(width);
        hover.GetValue("Height").ShouldBe(50f);
    }

    [AvaloniaFact]
    public void AddingAStateDuringAnAnimationPreview_FillsFromTheDefaultState_NotFromThePreview()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", "Looks", "Pressed", "Hover");
        List<StateSave> states = button.Categories.Single().States;
        states.ForEach(state => state.Variables.Clear());
        button.GetDefaultStateOrThrow().SetValue("Width", 10f, "float");
        button.GetDefaultStateOrThrow().SetValue("Height", 20f, "float");
        states[0].SetValue("Width", 200f, "float");
        states[1].SetValue("Width", 100f, "float");
        states[1].SetValue("Height", 50f, "float");
        editor.Select(button);
        editor.AddAnimation("Blink");
        editor.AddStateKeyframe("Looks/Pressed");
        editor.AddStateKeyframe("Looks/Hover");
        editor.TypeAndEnter(editor.TimelineTimeBox, "0.5");
        editor.SelectedState.CustomCurrentStateSave.ShouldNotBeNull();
        NamesPerState(button).ShouldBe(new[] { "Pressed.Width", "Hover.Width", "Hover.Height" }, ignoreOrder: true);

        using StatesTabHarness statesTab = new StatesTabHarness(editor.ThrowIfPluginFailed);
        editor.Dialogs.AnswerNext<AddStateDialogViewModel>(dialog => { dialog.Value = "Disabled"; return true; });
        statesTab.ClickAddState(statesTab.ItemFor("Looks"));

        ValuesPerState(button).ShouldBe(new[] { "Pressed 200 20", "Hover 100 50", "Disabled 10 20" });
        editor.Undo();
        NamesPerState(button).ShouldBe(new[] { "Pressed.Width", "Hover.Width", "Hover.Height" }, ignoreOrder: true);
    }

    private static List<string> ValuesPerState(ElementSave button) =>
        button.Categories.Single().States.Select(state => $"{state.Name} {state.GetVariableSave("Width")?.Value} {state.GetVariableSave("Height")?.Value}").ToList();

    [AvaloniaFact]
    public void AddingAnAnimation_FillsNoGap()
    {
        using AnimationEditorHarness editor = new AnimationEditorHarness();
        ComponentSave button = editor.AddComponent("Button", "Looks", "Pressed", "Hover");
        StateSaveCategory looks = button.Categories.Single();
        looks.States[0].SetValue("Width", 200f, "float");
        looks.States[1].SetValue("Height", 50f, "float");
        editor.Select(button);
        List<string> before = NamesPerState(button);

        editor.AddAnimation("Blink");

        editor.ReadSavedAnimations(button).ShouldNotBeNull().Animations.Count.ShouldBe(1);
        NamesPerState(button).ShouldBe(before, ignoreOrder: true);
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

    [Fact]
    public void DraggingAPolygonPoint_FillsTheOtherPolygonsPoints_ButAnnouncesOnlyTheDraggedOne()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave button = canvas.Project.AddComponent("Button");
            InstanceSave dragged = canvas.AddInstance(button, "Dragged", "Polygon", x: 100, y: 100);
            canvas.AddInstance(button, "Other", "Polygon", x: 300, y: 300);
            StateSaveCategory looks = canvas.Project.AddCategory(button, "Looks");
            StateSave pressed = canvas.Project.AddState(button, looks, "Pressed");
            canvas.Project.AddState(button, looks, "Hover");
            VariableListSave<Vector2> points = new VariableListSave<Vector2> { Name = "Other.Points", Type = "Vector2" };
            points.Value.AddRange(new[] { new Vector2(0, 0), new Vector2(9, 0), new Vector2(0, 9), new Vector2(0, 0) });
            pressed.VariableLists.Add(points);
            canvas.Tree.SaveAll();
            canvas.Tree.Click(canvas.Tree.NodeFor(dragged));
            canvas.Tree.States.Click(canvas.Tree.States.ItemFor("Looks", "Hover"));
            canvas.Tree.Click(canvas.Tree.NodeFor(dragged));
            List<string> announced = new List<string>();
            void Record(ElementSave? element, InstanceSave? instance, string name, object? oldValue, bool isFullCommit) =>
                announced.Add($"{instance?.Name}.{name}");
            canvas.Plugin.VariableSet += Record;
            try
            {
                // The standard polygon is a 32 pixel square; this is its bottom right corner.
                canvas.Drag(canvas.WindowPointOf(132, 132), canvas.WindowPointOf(152, 142));
            }
            finally
            {
                canvas.Plugin.VariableSet -= Record;
            }

            StateSave hover = canvas.SavedElement(button).Categories.Single().States[1];
            hover.VariableLists.Select(list => list.Name).ShouldBe(new[] { "Dragged.Points", "Other.Points" }, ignoreOrder: true, canvas.Describe());
            announced.Distinct().ShouldBe(new[] { "Dragged.Points" });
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

    private static List<string> NamesPerState(ElementSave button) =>
        button.Categories.Single().States.SelectMany(state => state.Variables.Select(variable => $"{state.Name}.{variable.Name}")
            .Concat(state.VariableLists.Select(list => $"{state.Name}.{list.Name}"))).ToList();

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
