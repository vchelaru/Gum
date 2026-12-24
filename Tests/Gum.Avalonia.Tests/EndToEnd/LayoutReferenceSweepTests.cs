using System.Globalization;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using MonoGameGum.Tests;
using RenderingLibrary;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Random components with lines that read layout results and do not loop. After every typed edit, drag, undo and redo each
/// stored result is what its line gives on a newly built tree, and what the canvas shows.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class LayoutReferenceSweepTests
{
    private const int FirstSeed = 71000;
    private const int EditsPerProject = 5;

    // A line reads only the component and what comes before the one it writes. Stack is as wide as S1 to S3, so it comes
    // after them, and no line moves it.
    private static readonly string[] _instances = { "A", "B", "Child", "S1", "S2", "S3", "Stack", "C", "D", "E" };

    private static readonly string[] _sizesAndPlaces = { "X", "Y", "Width", "Height" };

    [Fact]
    public void RandomEdits_StoreWhatTheLinesGiveOnANewTree()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        List<string> failures = new List<string>();
        int recorded = 0;
        int edits = SweepScale.Cases(80);
        for (int seed = FirstSeed; seed < FirstSeed + edits / EditsPerProject; seed++)
        {
            CanvasHarness.OnUiThread(() =>
            {
                using CanvasHarness canvas = new CanvasHarness();
                System.Random random = new System.Random(seed);
                (List<string> results, List<string> sources) = Build(canvas, random);
                Check(canvas, results, $"seed {seed}, start", failures);
                for (int index = 0; index < EditsPerProject; index++)
                {
                    recorded += EditUndoAndRedo(canvas, results, sources, random, $"seed {seed}, edit {index}", failures);
                }
            });
        }

        failures.ShouldBeEmpty();
        recorded.ShouldBeGreaterThan(edits / 2);
    }

    // Returns how many undo steps the edit made.
    private static int EditUndoAndRedo(CanvasHarness canvas, List<string> results, List<string> sources, System.Random random, string where,
        List<string> failures)
    {
        string instance = DragReferenceSweepTests.Pick<string>(random, random.Next(5) == 0 ? _instances : sources);
        canvas.Tree.Click(canvas.Tree.NodeFor(Card.GetInstance(instance)!));
        canvas.Frame();
        ProjectFileSnapshot before = canvas.Tree.SnapshotFiles();
        int steps = canvas.Tree.UndoManager.History.Actions.Count;
        if (random.Next(2) == 0)
        {
            string variable = DragReferenceSweepTests.Pick(random, _sizesAndPlaces.Where(name => !results.Contains($"{instance}.{name}")).ToList());
            float value = random.Next(10, 90) + random.Next(2) * 0.5f;
            where += $", {instance}.{variable} = {value}";
            canvas.Tree.Grid.TypeAndEnter(variable, value.ToString(CultureInfo.InvariantCulture));
            canvas.Frame();
        }
        else
        {
            // Inside the instance, or on the handle at its lower right corner.
            float offset = random.Next(3) == 0 ? 5 : -5;
            GraphicalUiElement visual = canvas.Wireframe.RootGue!.GetGraphicalUiElementByName(instance)!;
            (float x, float y) = (visual.AbsoluteRight + offset, visual.AbsoluteBottom + offset);
            (float moveX, float moveY) = (random.Next(5, 40), random.Next(5, 30));
            where += $", {instance} {(offset > 0 ? "resized" : "moved")} by {moveX}, {moveY}";
            canvas.PressButton(canvas.WindowPointOf(x, y));
            canvas.DragTo(canvas.WindowPointOf(x + moveX, y + moveY));
            Check(canvas, results, where + " before the release", failures);
            canvas.ReleaseButton();
        }

        Check(canvas, results, where, failures);
        int made = canvas.Tree.UndoManager.History.Actions.Count - steps;
        if (made == 0)
        {
            DragReferenceSweepTests.Compare(canvas.Tree, before, where + ", no undo step", failures);
            return 0;
        }
        if (made > 1)
        {
            failures.Add($"{where}: {made} undo steps");
        }
        ProjectFileSnapshot after = canvas.Tree.SnapshotFiles();
        canvas.Undo();
        DragReferenceSweepTests.Compare(canvas.Tree, before, where + ", undo", failures);
        Check(canvas, results, where + ", undo", failures);
        canvas.Redo();
        DragReferenceSweepTests.Compare(canvas.Tree, after, where + ", redo", failures);
        Check(canvas, results, where + ", redo", failures);
        return made;
    }

    // Returns the variables that the lines write, and the instances that they read.
    private static (List<string> Results, List<string> Sources) Build(CanvasHarness canvas, System.Random random)
    {
        ComponentSave card = canvas.Project.AddComponent("Card");
        StateSave state = card.DefaultState!;
        state.SetValue("Width", 400f, "float");
        state.SetValue("Height", 300f, "float");
        foreach (string name in _instances)
        {
            card.Instances.Add(new InstanceSave { Name = name, BaseType = "Container", ParentContainer = card });
            foreach (string variable in _sizesAndPlaces)
            {
                state.SetValue($"{name}.{variable}", (float)random.Next(20, 60), "float");
            }
        }
        state.SetValue("Child.Parent", "B", "string");
        foreach (string name in new[] { "S1", "S2", "S3" })
        {
            state.SetValue(name + ".Parent", "Stack", "string");
        }
        state.SetValue("Stack.ChildrenLayout", ChildrenLayout.LeftToRightStack, "ChildrenLayout");
        state.SetValue("Stack.WidthUnits", DimensionUnitType.RelativeToChildren, "DimensionUnitType");

        List<string> results = new List<string>();
        List<string> sources = new List<string> { _instances[0] };
        // In any order in the file, so the end of a chain can come first.
        foreach (string name in _instances.Where(name => name != "Stack" && random.Next(4) != 0).OrderBy(_ => random.Next()).ToList())
        {
            string result = DragReferenceSweepTests.Pick(random, _sizesAndPlaces);
            string read = PickRead(random, name);
            DerivedLineDragScenarioTests.AddLine(state, name, $"{result} = {read}{DragReferenceSweepTests.Pick(random, new[] { "", " + 7", " / 2 + 5" })}");
            results.Add($"{name}.{result}");
            sources.AddRange(read.Split('.').SkipLast(1));
        }
        StoreResults(card, results);
        canvas.Project.SaveAndReload();
        canvas.Tree.TreeManager.RefreshUi();
        canvas.Tree.Click(canvas.Tree.NodeFor(Card));
        canvas.Frame();
        return (results, sources);
    }

    private static string PickRead(System.Random random, string owner)
    {
        int index = random.Next(-1, Array.IndexOf(_instances, owner));
        // Of the component only its size: nothing moves it.
        return index < 0
            ? DragReferenceSweepTests.Pick(random, new[] { "AbsoluteWidth", "AbsoluteHeight" })
            : _instances[index] + "." + DragReferenceSweepTests.Pick(random,
                new[] { "AbsoluteLeft", "AbsoluteTop", "AbsoluteRight", "AbsoluteBottom", "AbsoluteWidth", "AbsoluteHeight" });
    }

    private static void StoreResults(ElementSave card, List<string> results)
    {
        for (int pass = 0; pass <= results.Count; pass++)
        {
            GraphicalUiElement tree = NewTree(card);
            foreach (string result in results)
            {
                card.DefaultState!.SetValue(result, Read(tree, result), "float");
            }
        }
    }

    private static void Check(CanvasHarness canvas, List<string> results, string where, List<string> failures)
    {
        GraphicalUiElement tree = NewTree(Card);
        foreach (string result in results)
        {
            float stored = (float)Card.DefaultState!.GetValue(result)!;
            (float given, float drawn) = (Read(tree, result), Read(canvas.Wireframe.RootGue!, result));
            if (Math.Abs(stored - given) > 0.01f || Math.Abs(stored - drawn) > 0.01f)
            {
                failures.Add($"{where}: {result} stored {stored}, a new tree gives {given}, drawn {drawn}");
            }
        }
    }

    // It evaluates its lines after each layout.
    private static GraphicalUiElement NewTree(ElementSave card)
    {
        GraphicalUiElement tree = card.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
        tree.UpdateLayout();
        return tree;
    }

    private static float Read(GraphicalUiElement root, string variable)
    {
        string[] parts = variable.Split('.');
        GraphicalUiElement visual = root.GetGraphicalUiElementByName(parts[0])!;
        return parts[1] switch
        {
            "X" => visual.X,
            "Y" => visual.Y,
            "Width" => visual.Width,
            _ => visual.Height,
        };
    }

    private static ElementSave Card => ObjectFinder.Self.GetElementSave("Card")!;
}
