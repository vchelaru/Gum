using System.Diagnostics;
using Avalonia.Input;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Services.Dialogs;
using Gum.Wireframe;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9863: an edit of a component also stores the new layout results in the components that inherit from it and in the elements
/// that have an instance of it, while the canvas shows only the edited one.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class DependentLayoutReferenceScenarioTests
{
    [Fact]
    public void EditOfTheBase_IsStoredInTheDerivedComponent() => OnCard((canvas, card) =>
    {
        AddB(canvas, card);
        ComponentSave derived = AddDerived(canvas, "Derived", "Card");
        derived.DefaultState!.SetValue("A.X", 10f, "float");
        derived.DefaultState.SetValue("B.X", 54f, "float");

        EditUndoRedo(canvas, "A", "Width", "62", ("Derived", "B.X", 54f, 76f));
    });

    /// <summary>Derived stores nothing for B, which inherits 44, until the base's new width makes A end elsewhere than in Card.</summary>
    [Fact]
    public void EditOfTheBase_AddsAResultThatStartsToDiffer_AndUndoRemovesIt() => OnCard((canvas, card) =>
    {
        AddB(canvas, card);
        ComponentSave derived = AddDerived(canvas, "Derived", "Card");
        // The same end as in Card.
        derived.DefaultState!.SetValue("A.X", 10f, "float");
        derived.DefaultState.SetValue("A.Width", 30f, "float");

        EditUndoRedo(canvas, "A", "Width", "62", ("Derived", "B.X", null, 44f));
    });

    [Fact]
    public void EditOfTheBase_IsStoredInAComponentDerivedFromADerivedOne_AndInWhatReadsIt() => OnCard((canvas, card) =>
    {
        AddB(canvas, card);
        AddDerived(canvas, "Derived", "Card");
        ComponentSave second = AddDerived(canvas, "Second", "Derived");
        second.DefaultState!.SetValue("A.X", 10f, "float");
        second.DefaultState.SetValue("B.X", 54f, "float");
        ComponentSave reader = canvas.Project.AddComponent("Reader");
        canvas.AddInstance(reader, "R", "Container", x: 0, y: 0, width: 54, height: 10);
        DerivedLineDragScenarioTests.AddLine(reader.DefaultState!, "R", "Width = Components/Second.B.X");

        EditUndoRedo(canvas, "A", "Width", "62", ("Second", "B.X", 54f, 76f), ("Reader", "R.Width", 54f, 76f));
    });

    /// <summary>A project saved before #9863 can hold an old result, 300 here. Undo gives back exactly what was there.</summary>
    [Theory]
    [InlineData(405f)]
    [InlineData(300f)]
    public void EditOfAComponentsSize_IsStoredInAScreenThatReadsItsInstance(float stored) => OnCard((canvas, card) =>
    {
        AddScreenWithCard(canvas, "Card1.AbsoluteRight", stored);

        EditUndoRedo(canvas, "", "Width", "441", ("Main", "F.X", stored, 446f));
    });

    /// <summary>The panel's own size changes, though nothing stored in it does.</summary>
    [Fact]
    public void EditOfAComponentsSize_ReachesAScreenThroughAPanelAroundIt() => OnCard((canvas, card) =>
    {
        ComponentSave panel = canvas.Project.AddComponent("Panel");
        panel.DefaultState!.SetValue("Width", 0f, "float");
        panel.DefaultState.SetValue("WidthUnits", DimensionUnitType.RelativeToChildren, "DimensionUnitType");
        canvas.AddInstance(panel, "Inner", "Card", x: 0, y: 0);
        ScreenSave screen = canvas.Project.AddScreen("Main");
        canvas.AddInstance(screen, "Panel1", "Panel", x: 0, y: 0);
        canvas.AddInstance(screen, "F", "Container", x: 400, y: 0, width: 10, height: 10);
        DerivedLineDragScenarioTests.AddLine(screen.DefaultState!, "F", "X = Panel1.AbsoluteRight");

        EditUndoRedo(canvas, "", "Width", "441", ("Main", "F.X", 400f, 441f));
    });

    /// <summary>The card is as wide as its children in a row.</summary>
    [Fact]
    public void AnAddedInstance_IsFollowedByAScreen() => OnCard((canvas, card) =>
    {
        MakeRow(card, isAsWideAsChildren: true);
        AddScreenWithCard(canvas, "Card1.AbsoluteRight", 45f);

        CommandUndoRedo(canvas, "", () => Services.GetRequiredService<IAddInstanceLogic>()
                .AddInstance(ObjectFinder.Self.GetElementSave("Container")!, Element("Card"), "Second"),
            "Main", "F.X", value => value > 45f);
    });

    [Fact]
    public void ADeletedInstance_IsFollowedByAScreen() => OnCard((canvas, card) =>
    {
        MakeRow(card, isAsWideAsChildren: true);
        canvas.AddInstance(card, "Second", "Container", x: 0, y: 0, width: 50, height: 40);
        AddScreenWithCard(canvas, "Card1.AbsoluteRight", 95f);

        CommandUndoRedo(canvas, "Second", () =>
        {
            canvas.Tree.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(_ => true);
            canvas.Tree.Press(Key.Delete, PhysicalKey.Delete);
        }, "Main", "F.X", value => value == 45f);
    });

    /// <summary>Second follows A until it moves before it. It is wider in Derived, which stores its own result.</summary>
    [Fact]
    public void AReorderedInstance_IsFollowedByADerivedComponent() => OnCard((canvas, card) =>
    {
        MakeRow(card, isAsWideAsChildren: false);
        canvas.AddInstance(card, "Second", "Container", x: 0, y: 0, width: 50, height: 40);
        canvas.AddInstance(card, "F", "Container", x: 0, y: 0, width: 90, height: 10);
        DerivedLineDragScenarioTests.AddLine(card.DefaultState!, "F", "Width = Second.AbsoluteRight");
        ComponentSave derived = AddDerived(canvas, "Derived", "Card");
        derived.DefaultState!.SetValue("Second.Width", 60f, "float");
        derived.DefaultState.SetValue("F.Width", 100f, "float");

        CommandUndoRedo(canvas, "Second", () => canvas.Tree.Press(Key.Up, PhysicalKey.ArrowUp, RawInputModifiers.Alt),
            "Derived", "F.Width", value => value == 60f);
    });

    /// <summary>The save of the screen is the tool's own, so the file watcher does not load it again.</summary>
    [Theory]
    [InlineData("Card")]
    [InlineData("Main")]
    public void AComponentFileChangedOutsideTheTool_IsFollowedByAScreen(string shown) => OnCard((canvas, card) =>
    {
        AddScreenWithCard(canvas, "Card1.AbsoluteRight", 405f);
        Start(canvas);
        canvas.Tree.Click(canvas.Tree.NodeFor(Element(shown)));
        canvas.Frame();
        int steps = canvas.Tree.UndoManager.History.Actions.Count;
        ElementSave main = Element("Main");
        string folder = canvas.Project.ProjectFolder;
        FilePath cardFile = new FilePath(Path.Combine(folder, "Components", "Card.gucx"));
        FilePath mainFile = new FilePath(Path.Combine(folder, "Screens", "Main.gusx"));
        IFileWatchManager fileWatch = Services.GetRequiredService<IFileWatchManager>();
        IFileWatchIgnoreList ignored = Services.GetRequiredService<IFileWatchIgnoreList>();
        canvas.Tree.WaitUntil(() => !ignored.TryGetIgnoreFileChange(cardFile), TimeSpan.FromSeconds(15), "the tool's own save of Card to stop being ignored");
        string saved = File.ReadAllText(cardFile.FullPath);
        saved.ShouldContain(">400</Value>");

        File.WriteAllText(cardFile.FullPath, saved.Replace(">400</Value>", ">441</Value>"));
        canvas.Tree.WaitUntil(() =>
        {
            fileWatch.Flush();
            return Element("Card").DefaultState!.GetValue("Width") is 441f;
        }, TimeSpan.FromSeconds(20), "the tool to reload Card");

        Element("Main").DefaultState!.GetValue("F.X").ShouldBe(446f);
        canvas.SavedValue(Element("Main"), "F.X").ShouldBe(446f);
        ignored.TryGetIgnoreFileChange(mainFile).ShouldBeTrue("the save of Main is the tool's own");
        DateTime written = File.GetLastWriteTimeUtc(mainFile.FullPath);
        // Longer than the watcher waits after a change. A reload replaces the element.
        Stopwatch waited = Stopwatch.StartNew();
        canvas.Tree.WaitUntil(() =>
        {
            fileWatch.Flush();
            return waited.ElapsedMilliseconds > 1200;
        }, TimeSpan.FromSeconds(20), "another flush");
        Element("Main").ShouldBeSameAs(main);
        File.GetLastWriteTimeUtc(mainFile.FullPath).ShouldBe(written);
        canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(steps);
    });

    /// <summary>
    /// Hud.Height reads the width of its label, which Label reads back from Hud.Height. Such a line is never applied, or every
    /// edit would store another value.
    /// </summary>
    [Fact]
    public void ALineInALoopThroughAnInstancesType_KeepsItsValue() => OnCard((canvas, card) =>
    {
        ComponentSave label = canvas.Project.AddComponent("Label");
        label.DefaultState!.SetValue("Width", 30f, "float");
        ComponentSave hud = canvas.Project.AddComponent("Hud");
        hud.DefaultState!.SetValue("Height", 30f, "float");
        canvas.AddInstance(hud, "L", "Label", x: 0, y: 0);
        canvas.AddInstance(hud, "Card1", "Card", x: 0, y: 0);
        canvas.AddInstance(hud, "F", "Container", x: 400, y: 0, width: 10, height: 10);
        AddOwnLine(label, "Width = Components/Hud.Height");
        AddOwnLine(hud, "Height = L.Width + L.AbsoluteWidth");
        DerivedLineDragScenarioTests.AddLine(hud.DefaultState, "F", "X = Card1.AbsoluteRight");

        EditUndoRedo(canvas, "", "Width", "441", ("Hud", "F.X", 400f, 441f), ("Hud", "Height", 30f, 30f));

        static void AddOwnLine(ElementSave element, string line) => element.DefaultState!.VariableLists.Add(
            new VariableListSave<string> { Name = "VariableReferences", Type = "string", Value = new List<string> { line } });
    });

    [Fact]
    public void Drag_IsStoredInTheDerivedComponent_InOneUndoStep() => OnCard((canvas, card) =>
    {
        AddB(canvas, card);
        ComponentSave derived = AddDerived(canvas, "Derived", "Card");
        derived.DefaultState!.SetValue("A.Width", 50f, "float");
        derived.DefaultState.SetValue("B.X", 54f, "float");
        Start(canvas);
        ProjectFileSnapshot before = canvas.Tree.SnapshotFiles();
        int steps = canvas.Tree.UndoManager.History.Actions.Count;
        canvas.Tree.Click(canvas.Tree.NodeFor(Element("Card").GetInstance("A")!));
        canvas.Frame();

        canvas.Drag(canvas.WindowPointOf(20, 60), canvas.WindowPointOf(50, 60));

        float x = (float)Element("Card").DefaultState!.GetValue("A.X")!;
        x.ShouldBeGreaterThan(0f);
        canvas.SavedValue(Element("Derived"), "B.X").ShouldBe(x + 54);
        canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
        canvas.Undo();
        canvas.Tree.SnapshotFiles().ShouldMatch(before, "undo");
    });

    private static void MakeRow(ComponentSave card, bool isAsWideAsChildren)
    {
        card.DefaultState!.SetValue("ChildrenLayout", ChildrenLayout.LeftToRightStack, "ChildrenLayout");
        if (isAsWideAsChildren)
        {
            card.DefaultState.SetValue("Width", 0f, "float");
            card.DefaultState.SetValue("WidthUnits", DimensionUnitType.RelativeToChildren, "DimensionUnitType");
        }
    }

    // Runs a command on Card or its instance, and checks a value of another element and every file.
    private static void CommandUndoRedo(CanvasHarness canvas, string instance, Action command, string element, string name, Func<float, bool> isExpected)
    {
        Start(canvas);
        if (instance != "")
        {
            canvas.Tree.Click(canvas.Tree.NodeFor(Element("Card").GetInstance(instance)!));
            canvas.Frame();
        }
        ProjectFileSnapshot before = canvas.Tree.SnapshotFiles();
        int steps = canvas.Tree.UndoManager.History.Actions.Count;

        command();
        canvas.Frame();

        float value = canvas.SavedValue(Element(element), name).ShouldBeOfType<float>();
        isExpected(value).ShouldBeTrue($"{element}.{name} is {value}");
        Element(element).DefaultState!.GetValue(name).ShouldBe(value);
        ProjectFileSnapshot after = canvas.Tree.SnapshotFiles();
        canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
        canvas.Undo();
        canvas.Tree.SnapshotFiles().ShouldMatch(before, "undo");
        canvas.Redo();
        canvas.Tree.SnapshotFiles().ShouldMatch(after, "redo");
    }

    // A ends at 40 and B starts 4 after it.
    private static void AddB(CanvasHarness canvas, ComponentSave card)
    {
        canvas.AddInstance(card, "B", "Container", x: 44, y: 40, width: 20, height: 40);
        DerivedLineDragScenarioTests.AddLine(card.DefaultState!, "B", "X = A.AbsoluteRight + 4");
    }

    private static ComponentSave AddDerived(CanvasHarness canvas, string name, string baseType) => canvas.Project.AddComponent(name, baseType);

    private static void AddScreenWithCard(CanvasHarness canvas, string read, float x)
    {
        ScreenSave screen = canvas.Project.AddScreen("Main");
        canvas.AddInstance(screen, "Card1", "Card", x: 5, y: 0);
        canvas.AddInstance(screen, "F", "Container", x: x, y: 0, width: 10, height: 10);
        DerivedLineDragScenarioTests.AddLine(screen.DefaultState!, "F", "X = " + read);
    }

    private static IServiceProvider Services => TestAppBuilder.Services;

    private static ElementSave Element(string name) => ObjectFinder.Self.GetElementSave(name)!;

    private static void Start(CanvasHarness canvas)
    {
        // The load gives a derived component the instances of its base.
        canvas.Tree.SaveAll();
        canvas.Project.SaveAndReload();
        canvas.Tree.TreeManager.RefreshUi();
        canvas.Tree.Click(canvas.Tree.NodeFor(Element("Card")));
        canvas.Wireframe.RefreshAll(forceLayout: true);
        canvas.Frame();
    }

    // Types a value in Card, on an instance or on Card itself, and checks what the files of the other elements hold.
    private static void EditUndoRedo(CanvasHarness canvas, string instance, string variable, string value,
        params (string Element, string Name, float? Before, float? After)[] expected)
    {
        Start(canvas);
        if (instance != "")
        {
            canvas.Tree.Click(canvas.Tree.NodeFor(Element("Card").GetInstance(instance)!));
            canvas.Frame();
        }
        ProjectFileSnapshot before = canvas.Tree.SnapshotFiles();
        int steps = canvas.Tree.UndoManager.History.Actions.Count;

        canvas.Tree.Grid.TypeAndEnter(variable, value);
        canvas.Frame();

        Check(item => item.After, "edit");
        ProjectFileSnapshot after = canvas.Tree.SnapshotFiles();
        canvas.Tree.UndoManager.History.Actions.Count.ShouldBe(steps + 1);
        canvas.Undo();
        Check(item => item.Before, "undo");
        canvas.Tree.SnapshotFiles().ShouldMatch(before, "undo");
        canvas.Redo();
        Check(item => item.After, "redo");
        canvas.Tree.SnapshotFiles().ShouldMatch(after, "redo");

        void Check(Func<(string Element, string Name, float? Before, float? After), float?> get, string where)
        {
            foreach ((string Element, string Name, float? Before, float? After) item in expected)
            {
                Element(item.Element).DefaultState!.GetValue(item.Name).ShouldBe(get(item), $"{where}, {item.Element}.{item.Name}");
                canvas.SavedValue(Element(item.Element), item.Name).ShouldBe(get(item), $"{where}, {item.Element}.{item.Name} in the file");
            }
        }
    }

    // Card is 400 by 300 with A, 40 wide.
    private static void OnCard(Action<CanvasHarness, ComponentSave> scenario)
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave card = canvas.Project.AddComponent("Card");
            card.DefaultState!.SetValue("Width", 400f, "float");
            card.DefaultState!.SetValue("Height", 300f, "float");
            canvas.AddInstance(card, "A", "Container", x: 0, y: 40, width: 40, height: 40);
            scenario(canvas, card);
            canvas.AssertOracles();
        });
    }
}
