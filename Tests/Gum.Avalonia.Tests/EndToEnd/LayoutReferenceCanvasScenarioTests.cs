using Avalonia.Input;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Services.Dialogs;
using Gum.Wireframe;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A reference line that reads a layout result (AbsoluteTop, AbsoluteWidth, AbsoluteRight) stores and shows what the
/// finished layout gives, after a typed edit, an undo, a redo and at every step of a drag.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class LayoutReferenceCanvasScenarioTests
{
    [Theory]
    [InlineData("Y", "AbsoluteTop")]
    [InlineData("Height", "AbsoluteHeight")]
    [InlineData("Width", "AbsoluteRight")]
    public void TypedEdit_UndoAndRedo_GiveTheFinishedLayout(string edited, string read) => OnCard((canvas, card) =>
    {
        // At X = 0, so AbsoluteRight is the width.
        canvas.AddInstance(card, "A", "Container", x: 0, y: 40, width: 40, height: 40);
        canvas.AddInstance(card, "F", "Container", x: 100, y: 100, width: 10, height: 10);
        TypeLines(canvas, "F", $"X = A.{read}");
        Expect(canvas, ("F.X", 40f));

        Select(canvas, "A");
        EditUndoRedo(canvas, () => canvas.Tree.Grid.TypeAndEnter(edited, "62"),
            before: [("F.X", 40f)], after: [("F.X", 62f)]);
    });

    /// <summary>C reads where B ends, and B's own line moves B.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TypedEdit_UndoAndRedo_ReachTheEndOfAChain(bool isEndFirst) => OnCard((canvas, card) =>
    {
        AddChain(canvas, card, isEndFirst);

        Select(canvas, "A");
        EditUndoRedo(canvas, () => canvas.Tree.Grid.TypeAndEnter("Width", "62"),
            before: [("B.X", 44f), ("C.X", 68f)], after: [("B.X", 66f), ("C.X", 90f)]);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Drag_ReachesTheEndOfAChainAtEachStep(bool isEndFirst) => OnCard((canvas, card) =>
    {
        AddChain(canvas, card, isEndFirst);
        Select(canvas, "A");
        GraphicalUiElement? root = canvas.Wireframe.RootGue;

        canvas.PressButton(canvas.WindowPointOf(20, 60));
        for (int step = 1; step <= 3; step++)
        {
            canvas.DragTo(canvas.WindowPointOf(20 + step * 15, 60), steps: 1);
            float x = Stored("A.X");
            x.ShouldBeGreaterThan(0f);
            Expect(canvas, ("B.X", x + 44f), ("C.X", x + 68f));
        }
        canvas.ReleaseButton();

        canvas.Wireframe.RootGue.ShouldBeSameAs(root, "the canvas already shows what was dragged");
        float end = Stored("A.X");
        Expect(canvas, ("B.X", end + 44f), ("C.X", end + 68f));
        canvas.Undo();
        Expect(canvas, ("B.X", 44f), ("C.X", 68f));
        canvas.Redo();
        Expect(canvas, ("B.X", end + 44f), ("C.X", end + 68f));
    });

    [Fact]
    public void TypedElementSize_UndoAndRedo_GiveTheFinishedLayout() => OnCard((canvas, card) =>
    {
        canvas.AddInstance(card, "D", "Container", x: 10, y: 10, width: 10, height: 10);
        TypeLines(canvas, "D", "Width = AbsoluteWidth / 4");
        canvas.Tree.Click(canvas.Tree.NodeFor(Card));
        canvas.Frame();

        EditUndoRedo(canvas, () => canvas.Tree.Grid.TypeAndEnter("Width", "441"),
            before: [("D.Width", 100f)], after: [("D.Width", 110.25f)]);
    });

    [Fact]
    public void ElementResize_UndoAndRedo_GiveTheFinishedLayout() => OnCard((canvas, card) =>
    {
        canvas.AddInstance(card, "D", "Container", x: 10, y: 10, width: 10, height: 10);
        TypeLines(canvas, "D", "Width = AbsoluteWidth / 4");
        Expect(canvas, ("D.Width", 100f));
        canvas.Tree.Click(canvas.Tree.NodeFor(Card));
        canvas.Frame();

        canvas.Drag(canvas.WindowPointOf(406, 306), canvas.WindowPointOf(447, 306));

        float width = Stored("Width");
        width.ShouldBeGreaterThan(400f);
        Expect(canvas, ("D.Width", width / 4));
        canvas.Undo();
        Expect(canvas, ("D.Width", 100f));
        canvas.Redo();
        Expect(canvas, ("D.Width", width / 4));
    });

    /// <summary>Second follows First in a stack, so deleting First moves it.</summary>
    [Fact]
    public void Delete_UndoAndRedo_GiveTheFinishedLayout() => OnCard((canvas, card) =>
    {
        card.DefaultState!.SetValue("ChildrenLayout", ChildrenLayout.LeftToRightStack, "ChildrenLayout");
        canvas.AddInstance(card, "First", "Container", x: 0, y: 0, width: 30, height: 30);
        canvas.AddInstance(card, "Second", "Container", x: 0, y: 0, width: 30, height: 30);
        canvas.AddInstance(card, "F", "Container", x: 0, y: 0, width: 10, height: 10);
        TypeLines(canvas, "F", "Width = Second.AbsoluteRight");
        Expect(canvas, ("F.Width", 60f));

        Select(canvas, "First");
        canvas.Tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
        EditUndoRedo(canvas, () => canvas.Tree.Press(Key.Delete, PhysicalKey.Delete),
            before: [("F.Width", 60f)], after: [("F.Width", 30f)]);
    });

    [Fact]
    public void Reorder_UndoAndRedo_GiveTheFinishedLayout() => OnCard((canvas, card) =>
    {
        card.DefaultState!.SetValue("ChildrenLayout", ChildrenLayout.LeftToRightStack, "ChildrenLayout");
        canvas.AddInstance(card, "First", "Container", x: 0, y: 0, width: 30, height: 30);
        canvas.AddInstance(card, "Second", "Container", x: 0, y: 0, width: 50, height: 30);
        canvas.AddInstance(card, "F", "Container", x: 0, y: 0, width: 10, height: 10);
        TypeLines(canvas, "F", "Width = Second.AbsoluteRight");

        Select(canvas, "Second");
        EditUndoRedo(canvas, () => canvas.Tree.Press(Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Alt),
            before: [("F.Width", 80f)], after: [("F.Width", 50f)]);
    });

    /// <summary>Stack is as wide as its children, so another child makes it wider.</summary>
    [Fact]
    public void AddToAStack_UndoAndRedo_GiveTheFinishedLayout() => OnCard((canvas, card) =>
    {
        canvas.AddInstance(card, "Stack", "Container", x: 10, y: 0, width: 0, height: 40);
        card.DefaultState!.SetValue("Stack.ChildrenLayout", ChildrenLayout.LeftToRightStack, "ChildrenLayout");
        card.DefaultState.SetValue("Stack.WidthUnits", DimensionUnitType.RelativeToChildren, "DimensionUnitType");
        canvas.Project.ElementCommands.AddInstance(card, "First", "Container", "Stack");
        canvas.AddInstance(card, "F", "Container", x: 0, y: 100, width: 10, height: 10);
        TypeLines(canvas, "F", "Width = Stack.AbsoluteRight");
        float childWidth = Drawn(canvas, "First.Width");

        EditUndoRedo(canvas, () => canvas.Project.ElementCommands.AddInstance(card, "Second", "Container", "Stack"),
            before: [("F.Width", 10 + childWidth)], after: [("F.Width", 10 + childWidth * 2)]);
    });

    /// <summary>The canvas cannot show this edit without being built again.</summary>
    [Fact]
    public void TypedChildrenLayout_UndoAndRedo_GiveTheFinishedLayout() => OnCard((canvas, card) =>
    {
        canvas.AddInstance(card, "A", "Container", x: 0, y: 0, width: 40, height: 30);
        canvas.AddInstance(card, "B", "Container", x: 0, y: 0, width: 20, height: 30);
        canvas.AddInstance(card, "F", "Container", x: 0, y: 0, width: 10, height: 10);
        TypeLines(canvas, "F", "Width = B.AbsoluteRight");
        canvas.Tree.Click(canvas.Tree.NodeFor(Card));
        canvas.Frame();

        EditUndoRedo(canvas, () => canvas.Tree.Grid.PressToggle("ChildrenLayout", ChildrenLayout.LeftToRightStack),
            before: [("F.Width", 20f)], after: [("F.Width", 60f)]);
    });

    [Fact]
    public void AnotherElementReadingTheResult_StoresIt_AndIsSaved() => OnCard((canvas, card) =>
    {
        AddChain(canvas, card, isEndFirst: false);
        ComponentSave reader = canvas.Project.AddComponent("Reader");
        canvas.AddInstance(reader, "R", "Container", x: 0, y: 0, width: 10, height: 10);
        canvas.Tree.Click(canvas.Tree.NodeFor(reader.Instances.Single()));
        canvas.Tree.Grid.TypeLinesAndApply("VariableReferences", "Width = Components/Card.C.X");
        canvas.SavedValue(reader, "R.Width").ShouldBe(68f);

        Select(canvas, "A");
        canvas.Tree.Grid.TypeAndEnter("Width", "62");
        canvas.SavedValue(reader, "R.Width").ShouldBe(90f);
        canvas.Undo();
        canvas.SavedValue(reader, "R.Width").ShouldBe(68f);
        canvas.Redo();
        canvas.SavedValue(reader, "R.Width").ShouldBe(90f);
    });

    [Fact]
    public void TypedEdit_InACategoryState_GivesThatStatesLayout() => OnCard((canvas, card) =>
    {
        canvas.AddInstance(card, "A", "Container", x: 0, y: 40, width: 40, height: 40);
        canvas.AddInstance(card, "F", "Container", x: 100, y: 100, width: 10, height: 10);
        StateSave big = canvas.Project.AddState(card, canvas.Project.AddCategory(card, "Size"), "Big");
        Select(canvas, "F");
        canvas.Tree.Grid.Select(big);
        canvas.Tree.Grid.TypeLinesAndApply("VariableReferences", "X = A.AbsoluteRight");
        Select(canvas, "A");
        canvas.Tree.Grid.Select(big);
        canvas.Frame();

        canvas.Tree.Grid.TypeAndEnter("Width", "62");
        canvas.Frame();

        big.GetValue("F.X").ShouldBe(62f);
        Drawn(canvas, "F.X").ShouldBe(62f);
        Stored("F.X").ShouldBe(100f);
    });

    [Fact]
    public void Drag_InACategoryState_GivesThatStatesLayout_InOneUndoStep() => OnCard((canvas, card) =>
    {
        canvas.AddInstance(card, "A", "Container", x: 0, y: 40, width: 40, height: 40);
        canvas.AddInstance(card, "F", "Container", x: 100, y: 100, width: 10, height: 10);
        StateSave big = canvas.Project.AddState(card, canvas.Project.AddCategory(card, "Size"), "Big");
        Select(canvas, "F");
        canvas.Tree.Grid.Select(big);
        canvas.Tree.Grid.TypeLinesAndApply("VariableReferences", "X = A.AbsoluteRight");
        Select(canvas, "A");
        canvas.Tree.Grid.Select(big);
        canvas.Frame();
        ProjectFileSnapshot before = canvas.Tree.SnapshotFiles();
        int steps = canvas.Tree.UndoManager.History.Actions.Count;

        canvas.Drag(canvas.WindowPointOf(20, 60), canvas.WindowPointOf(50, 60));

        float x = big.GetValue("A.X").ShouldBeOfType<float>();
        x.ShouldBeGreaterThan(0f);
        big.GetValue("F.X").ShouldBe(x + 40);
        Drawn(canvas, "F.X").ShouldBe(x + 40);
        (Stored("A.X"), Stored("F.X")).ShouldBe((0f, 100f));
        canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
        canvas.Undo();
        canvas.Tree.SnapshotFiles().ShouldMatch(before, "one undo takes the drag back");
    });

    [Fact]
    public void TypedEdit_InADerivedComponent_StoresItsOwnResults() => OnCard((canvas, card) =>
    {
        AddChain(canvas, card, isEndFirst: true);
        canvas.Tree.SaveAll();
        canvas.Project.AddComponent("Derived", "Card");
        canvas.Project.SaveAndReload();
        canvas.Tree.TreeManager.RefreshUi();
        ElementSave derived = ObjectFinder.Self.GetElementSave("Derived")!;
        canvas.Tree.Click(canvas.Tree.NodeFor(derived.Instances.Single(instance => instance.Name == "A")));
        canvas.Frame();

        canvas.Tree.Grid.TypeAndEnter("Width", "62");
        canvas.Frame();

        derived.DefaultState!.GetValue("B.X").ShouldBe(66f);
        derived.DefaultState!.GetValue("C.X").ShouldBe(90f);
        Expect(canvas, isDrawn: false, ("B.X", 44f), ("C.X", 68f));
    });

    /// <summary>
    /// A line that feeds itself has no final value: an edit evaluates it once for the file. The canvas evaluates it for each
    /// of its own layouts, here for the edit and for the lines that follow it. Settling the others must not add to that.
    /// </summary>
    [Theory]
    [InlineData("+ 10")]
    [InlineData("* 10")]
    public void ALineThatFeedsItself_IsEvaluatedOnce_AndTheOthersSettle(string change) => OnCard((canvas, card) =>
    {
        float Change(float value) => change == "+ 10" ? value + 10 : value * 10;
        AddFollowers(canvas, card, count: 20);
        AddChain(canvas, card, isEndFirst: true);
        canvas.AddInstance(card, "D", "Container", x: 300, y: 200, width: 20, height: 20);
        TypeLines(canvas, "D", $"Width = D.AbsoluteWidth {change}");
        float stored = Stored("D.Width");
        Select(canvas, "A");

        foreach (float width in new[] { 62f, 70f })
        {
            float drawn = Drawn(canvas, "D.Width");
            canvas.Tree.Grid.TypeAndEnter("Width", width.ToString());
            canvas.Frame();

            Stored("D.Width").ShouldBe(Change(drawn));
            Drawn(canvas, "D.Width").ShouldBe(Change(Change(Change(drawn))));
            Expect(canvas, ("B.X", width + 4), ("C.X", width + 28), ("F20.X", width));
        }

        canvas.Undo();
        canvas.Undo();
        Stored("D.Width").ShouldBe(stored);
        Expect(canvas, ("B.X", 44f), ("C.X", 68f), ("F20.X", 40f));
    });

    [Fact]
    public void LinesThatFeedEachOther_AreEvaluatedOnce() => OnCard((canvas, card) =>
    {
        canvas.AddInstance(card, "A", "Container", x: 0, y: 40, width: 40, height: 40);
        canvas.AddInstance(card, "B", "Container", x: 0, y: 100, width: 40, height: 40);
        TypeLines(canvas, "A", "Width = B.AbsoluteWidth + 1");
        TypeLines(canvas, "B", "Width = A.AbsoluteWidth + 1");
        float a = Drawn(canvas, "A.Width");
        float b = Drawn(canvas, "B.Width");

        canvas.Tree.Grid.TypeAndEnter("Y", "110");
        canvas.Frame();

        (Stored("A.Width"), Stored("B.Width")).ShouldBe((b + 1, a + 1));
        (Drawn(canvas, "A.Width"), Drawn(canvas, "B.Width")).ShouldBe((b + 1, b + 2));
    });

    /// <summary>Twice the lines take about twice the evaluations, not four times.</summary>
    [Fact]
    public void TypedEdit_EvaluationsGrowWithTheNumberOfLines()
    {
        int CountFor(int lines)
        {
            int evaluations = 0;
            OnCard((canvas, card) =>
            {
                canvas.AddInstance(card, "A", "Container", x: 0, y: 40, width: 40, height: 40);
                AddFollowers(canvas, card, lines, "Width");
                Select(canvas, "A");
                evaluations = LayoutReferenceScenarioTests.CountEvaluations(_ => canvas.Tree.Grid.TypeAndEnter("Width", "62"));
                Expect(canvas, ("F1.Width", 62f), ($"F{lines}.Width", 62f));
            });
            return evaluations;
        }

        int few = CountFor(20);
        CountFor(40).ShouldBeLessThan(few * 3);
    }

    [Theory]
    [InlineData("A.Width")]
    [InlineData("A.AbsoluteRight")]
    public void TypedSize_DoesNotRebuildTheCanvas(string read) => OnCard((canvas, card) =>
    {
        canvas.AddInstance(card, "A", "Container", x: 0, y: 40, width: 40, height: 40);
        canvas.AddInstance(card, "F", "Container", x: 100, y: 100, width: 10, height: 10);
        TypeLines(canvas, "F", $"X = {read}");
        Select(canvas, "A");
        GraphicalUiElement? root = canvas.Wireframe.RootGue;

        canvas.Tree.Grid.TypeAndEnter("Width", "62");
        canvas.Frame();

        Expect(canvas, ("F.X", 62f));
        canvas.Wireframe.RootGue.ShouldBeSameAs(root);
    });

    private static ElementSave Card => ObjectFinder.Self.GetElementSave("Card")!;

    // A ends at 40, B starts 4 after it and is 20 wide, C starts 4 after B.
    private static void AddChain(CanvasHarness canvas, ComponentSave card, bool isEndFirst)
    {
        canvas.AddInstance(card, "A", "Container", x: 0, y: 40, width: 40, height: 40);
        canvas.AddInstance(card, "B", "Container", x: 100, y: 40, width: 20, height: 40);
        canvas.AddInstance(card, "C", "Container", x: 200, y: 40, width: 20, height: 40);
        TypeLines(canvas, isEndFirst ? "C" : "B", isEndFirst ? "X = B.AbsoluteRight + 4" : "X = A.AbsoluteRight + 4");
        TypeLines(canvas, isEndFirst ? "B" : "C", isEndFirst ? "X = A.AbsoluteRight + 4" : "X = B.AbsoluteRight + 4");
    }

    // F1, F2 and so on start where A ends, or are as wide.
    private static void AddFollowers(CanvasHarness canvas, ComponentSave card, int count, string member = "X")
    {
        for (int i = 1; i <= count; i++)
        {
            canvas.AddInstance(card, "F" + i, "Container", x: 40, y: 250, width: 5, height: 5);
            DerivedLineDragScenarioTests.AddLine(card.DefaultState!, "F" + i, $"{member} = A.AbsoluteRight");
        }
    }

    private static void TypeLines(CanvasHarness canvas, string instance, params string[] lines)
    {
        Select(canvas, instance);
        canvas.Tree.Grid.TypeLinesAndApply("VariableReferences", lines);
        canvas.Frame();
    }

    private static void EditUndoRedo(CanvasHarness canvas, Action edit, (string Name, float Value)[] before, (string Name, float Value)[] after)
    {
        edit();
        canvas.Frame();
        Expect(canvas, after);
        canvas.Undo();
        Expect(canvas, before);
        canvas.Redo();
        Expect(canvas, after);
    }

    private static void Expect(CanvasHarness canvas, params (string Name, float Value)[] expected) => Expect(canvas, isDrawn: true, expected);

    private static void Expect(CanvasHarness canvas, bool isDrawn, params (string Name, float Value)[] expected)
    {
        string Describe(Func<string, float> read) => string.Join(", ", expected.Select(item => $"{item.Name}={read(item.Name)}"));
        string wanted = string.Join(", ", expected.Select(item => $"{item.Name}={item.Value}"));
        Describe(Stored).ShouldBe(wanted, "stored");
        if (isDrawn)
        {
            Describe(name => Drawn(canvas, name)).ShouldBe(wanted, "drawn");
        }
    }

    private static float Stored(string name) => (float)Card.DefaultState!.GetValue(name)!;

    private static float Drawn(CanvasHarness canvas, string name)
    {
        string[] parts = name.Split('.');
        GraphicalUiElement visual = canvas.Wireframe.RootGue!.GetGraphicalUiElementByName(parts[0])!;
        return parts[1] == "X" ? visual.X : visual.Width;
    }

    private static void Select(CanvasHarness canvas, string instanceName)
    {
        canvas.Tree.Click(canvas.Tree.NodeFor(Card.Instances.Single(instance => instance.Name == instanceName)));
        canvas.Frame();
    }

    private static void OnCard(Action<CanvasHarness, ComponentSave> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            card.DefaultState!.SetValue("Width", 400f, "float");
            card.DefaultState!.SetValue("Height", 300f, "float");
            scenario(canvas, card);
            canvas.AssertOracles();
        });
    }
}
