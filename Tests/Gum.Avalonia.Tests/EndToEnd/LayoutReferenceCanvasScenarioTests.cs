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
        card.DefaultState!.SetValue("ChildrenLayout", Gum.Managers.ChildrenLayout.LeftToRightStack, "ChildrenLayout");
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

    /// <summary>A line that feeds itself has no final value: an edit and an undo end, and do not make it grow.</summary>
    [Fact]
    public void ALoopThroughTheLayout_Ends() => OnCard((canvas, card) =>
    {
        canvas.AddInstance(card, "A", "Container", x: 0, y: 40, width: 40, height: 40);
        TypeLines(canvas, "A", "Width = A.AbsoluteWidth + 10");
        float typed = Stored("A.Width");

        canvas.Tree.Grid.TypeAndEnter("Y", "60");
        canvas.Frame();
        float edited = Stored("A.Width");
        canvas.Undo();

        $"{typed} {edited} {Stored("A.Width")}".ShouldBe("50 50 50");
    });

    [Fact]
    public void WithoutSuchALine_AnEditDoesNotRebuildTheCanvas() => OnCard((canvas, card) =>
    {
        canvas.AddInstance(card, "A", "Container", x: 0, y: 40, width: 40, height: 40);
        canvas.AddInstance(card, "F", "Container", x: 100, y: 100, width: 10, height: 10);
        TypeLines(canvas, "F", "X = A.Width");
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

    private static void Expect(CanvasHarness canvas, params (string Name, float Value)[] expected)
    {
        string Describe(Func<string, float> read) => string.Join(", ", expected.Select(item => $"{item.Name}={read(item.Name)}"));
        string wanted = string.Join(", ", expected.Select(item => $"{item.Name}={item.Value}"));
        $"stored {Describe(Stored)}; drawn {Describe(name => Drawn(canvas, name))}".ShouldBe($"stored {wanted}; drawn {wanted}");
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
