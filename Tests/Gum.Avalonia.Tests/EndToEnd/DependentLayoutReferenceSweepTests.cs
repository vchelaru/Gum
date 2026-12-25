using System.Globalization;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Extensions.DependencyInjection;
using MonoGameGum.Tests;
using RenderingLibrary;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// #9863: Derived inherits from Card and Second from Derived, each with random values of its own, and the screen Main has an
/// instance of all three. Random lines in Card and Main read layout results and do not loop. After every random edit each
/// element already stores what it would store when it is opened and settled, and what its lines give on a newly built tree.
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class DependentLayoutReferenceSweepTests
{
    private const int FirstSeed = 98630;
    private const int EditsPerProject = 5;

    private static readonly string[] _elements = { "Card", "Derived", "Second", "Main" };

    // A line reads only what comes before the instance it writes. Stack is as wide as S1 and S2.
    private static readonly string[] _cardInstances = { "A", "B", "S1", "S2", "Stack", "C", "D" };
    private static readonly string[] _screenInstances = { "Card1", "Derived1", "Second1", "F", "G", "H" };
    private static readonly string[] _sizesAndPlaces = { "X", "Y", "Width", "Height" };

    // One axis, so that most edits move what a line reads.
    private static readonly string[] _editedVariables = { "X", "Width" };
    private static readonly string[] _layoutResults = { "AbsoluteLeft", "AbsoluteRight", "AbsoluteWidth" };

    [Fact]
    public void RandomEdits_StoreInEveryElementWhatOpeningItWould()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        List<string> failures = new List<string>();
        int changedElsewhere = 0;
        int edits = SweepScale.Cases(40);
        for (int seed = FirstSeed; seed < FirstSeed + edits / EditsPerProject; seed++)
        {
            CanvasHarness.OnUiThread(() =>
            {
                using CanvasHarness canvas = new CanvasHarness();
                System.Random random = new System.Random(seed);
                (List<string> cardResults, List<string> screenResults, List<string> sources) = Build(canvas, random);
                Check(canvas, cardResults, screenResults, $"seed {seed}, start", failures);
                for (int index = 0; index < EditsPerProject; index++)
                {
                    changedElsewhere += EditUndoAndRedo(canvas, cardResults, screenResults, sources, random, $"seed {seed}, edit {index}", failures);
                }
            });
        }

        failures.ShouldBeEmpty();
        changedElsewhere.ShouldBeGreaterThan(edits / 4);
    }

    // Returns 1 when the edit changed another element than the edited one.
    private static int EditUndoAndRedo(CanvasHarness canvas, List<string> cardResults, List<string> screenResults, List<string> sources,
        System.Random random, string where, List<string> failures)
    {
        // Mostly the base.
        ElementSave element = Element(random.Next(4) == 0 ? "Derived" : "Card");
        string owner = random.Next(4) == 0 ? "" : DragReferenceSweepTests.Pick(random, sources);
        string prefix = owner == "" ? "" : owner + ".";
        string variable = DragReferenceSweepTests.Pick(random, _editedVariables.Where(name => !cardResults.Contains(prefix + name)).ToList());
        float value = random.Next(10, 90) + random.Next(2) * 0.5f;
        where += $", {element.Name}.{prefix}{variable} = {value}";

        canvas.Tree.Click(canvas.Tree.NodeFor(element));
        if (owner != "")
        {
            canvas.Tree.Click(canvas.Tree.NodeFor(element.GetInstance(owner)!));
        }
        canvas.Frame();
        ProjectFileSnapshot before = canvas.Tree.SnapshotFiles();
        Dictionary<string, object?> othersBefore = StoredOutside(element);
        int steps = canvas.Tree.UndoManager.History.Actions.Count;

        canvas.Tree.Grid.TypeAndEnter(variable, value.ToString(CultureInfo.InvariantCulture));
        canvas.Frame();

        bool changesOthers = Differences(othersBefore, StoredOutside(element)).Any();
        ProjectFileSnapshot after = canvas.Tree.SnapshotFiles();
        int made = canvas.Tree.UndoManager.History.Actions.Count - steps;
        Check(canvas, cardResults, screenResults, where, failures);
        if (made > 1)
        {
            failures.Add($"{where}: {made} undo steps");
        }
        // Slower than the edit itself.
        if (made == 1 && random.Next(2) == 0)
        {
            canvas.Undo();
            DragReferenceSweepTests.Compare(canvas.Tree, before, where + ", undo", failures);
            canvas.Redo();
            DragReferenceSweepTests.Compare(canvas.Tree, after, where + ", redo", failures);
        }
        return changesOthers ? 1 : 0;
    }

    // Returns the variables that the lines of Card and of Main write, and the instances that the lines of Card read.
    private static (List<string> CardResults, List<string> ScreenResults, List<string> Sources) Build(CanvasHarness canvas, System.Random random)
    {
        ComponentSave card = canvas.Project.AddComponent("Card");
        SetSizesAndPlaces(card, "", random, 1);
        foreach (string name in _cardInstances)
        {
            card.Instances.Add(new InstanceSave { Name = name, BaseType = "Container", ParentContainer = card });
            SetSizesAndPlaces(card, name + ".", random, 1);
        }
        StateSave state = card.DefaultState!;
        state.SetValue("S1.Parent", "Stack", "string");
        state.SetValue("S2.Parent", "Stack", "string");
        state.SetValue("Stack.ChildrenLayout", ChildrenLayout.LeftToRightStack, "ChildrenLayout");
        state.SetValue("Stack.WidthUnits", DimensionUnitType.RelativeToChildren, "DimensionUnitType");
        (List<string> cardResults, List<string> sources) = AddLines(state, _cardInstances.Where(name => name != "Stack"), _cardInstances, random);

        foreach ((string name, string baseType) in new[] { ("Derived", "Card"), ("Second", "Derived") })
        {
            ComponentSave derived = canvas.Project.AddComponent(name, baseType);
            foreach (string instance in _cardInstances.Prepend(""))
            {
                SetSizesAndPlaces(derived, instance == "" ? "" : instance + ".", random, 0.35, cardResults);
            }
        }

        ScreenSave screen = canvas.Project.AddScreen("Main");
        foreach (string name in _screenInstances)
        {
            string type = name.EndsWith('1') ? name.TrimEnd('1') : "Container";
            screen.Instances.Add(new InstanceSave { Name = name, BaseType = type, ParentContainer = screen });
            SetSizesAndPlaces(screen, name + ".", random, type == "Container" ? 1 : 0.2);
        }
        (List<string> screenResults, _) = AddLines(screen.DefaultState!, new[] { "F", "G", "H" }, _screenInstances, random);

        canvas.Project.SaveAndReload();
        canvas.Tree.TreeManager.RefreshUi();
        // Opening each one, bases first, gives it its stored results.
        foreach (string name in _elements)
        {
            Settle(canvas, name);
        }
        canvas.Tree.SaveAll();
        return (cardResults, screenResults, sources);
    }

    private static void SetSizesAndPlaces(ElementSave element, string prefix, System.Random random, double chance, List<string>? except = null)
    {
        foreach (string variable in _sizesAndPlaces)
        {
            if (random.NextDouble() < chance && except?.Contains(prefix + variable) != true)
            {
                element.DefaultState!.SetValue(prefix + variable, (float)random.Next(20, 60), "float");
            }
        }
    }

    private static (List<string> Results, List<string> Sources) AddLines(StateSave state, IEnumerable<string> owners, string[] instances, System.Random random)
    {
        List<string> results = new List<string>();
        List<string> sources = new List<string> { instances[0] };
        // In any order in the file, so the end of a chain can come first.
        foreach (string owner in owners.Where(name => name != instances[0] && random.Next(4) != 0).OrderBy(_ => random.Next()).ToList())
        {
            string result = DragReferenceSweepTests.Pick(random, _sizesAndPlaces);
            string read = instances[random.Next(Array.IndexOf(instances, owner))];
            DerivedLineDragScenarioTests.AddLine(state, owner, $"{result} = {read}.{DragReferenceSweepTests.Pick(random, _layoutResults)}" +
                DragReferenceSweepTests.Pick(random, new[] { "", " + 7", " / 2 + 5" }));
            results.Add($"{owner}.{result}");
            sources.Add(read);
        }
        return (results, sources);
    }

    private static void Check(CanvasHarness canvas, List<string> cardResults, List<string> screenResults, string where, List<string> failures)
    {
        ElementSave? selected = canvas.Tree.SelectedState.SelectedElement;
        foreach (string name in _elements)
        {
            ElementSave element = Element(name);
            GraphicalUiElement tree = element.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
            tree.UpdateLayout();
            foreach (string result in name == "Main" ? screenResults : cardResults)
            {
                float stored = (float)element.DefaultState!.GetValueRecursive(result)!;
                float given = Read(tree, result);
                if (Math.Abs(stored - given) > 0.01f)
                {
                    failures.Add($"{where}: {name}.{result} stored {stored}, a new tree gives {given}");
                }
            }

            Dictionary<string, object?> before = Stored(element);
            Settle(canvas, name);
            failures.AddRange(Differences(before, Stored(element)).Select(difference => $"{where}: opening {name} changes {difference}"));
        }
        canvas.Tree.SelectedState.SelectedElement = selected;
    }

    private static void Settle(CanvasHarness canvas, string name)
    {
        ElementSave element = Element(name);
        canvas.Tree.SelectedState.SelectedElement = element;
        TestAppBuilder.Services.GetRequiredService<IVariableReferenceLogic>().SettleLayoutReferences(element);
    }

    private static Dictionary<string, object?> StoredOutside(ElementSave element) =>
        _elements.Where(name => name != element.Name).SelectMany(name => Stored(Element(name))).ToDictionary(item => item.Key, item => item.Value);

    private static Dictionary<string, object?> Stored(ElementSave element) =>
        element.DefaultState!.Variables.Where(variable => variable.Value != null)
            .ToDictionary(variable => $"{element.Name}.{variable.Name}", variable => (object?)variable.Value);

    private static List<string> Differences(Dictionary<string, object?> first, Dictionary<string, object?> second) =>
        first.Keys.Union(second.Keys).Where(key => !Equals(first.GetValueOrDefault(key), second.GetValueOrDefault(key)))
            .Select(key => $"{key} from {first.GetValueOrDefault(key) ?? "none"} to {second.GetValueOrDefault(key) ?? "none"}").ToList();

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

    private static ElementSave Element(string name) => ObjectFinder.Self.GetElementSave(name)!;
}
