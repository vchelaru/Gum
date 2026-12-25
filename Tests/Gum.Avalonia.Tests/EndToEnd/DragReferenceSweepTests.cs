using System.Globalization;
using Avalonia.Headless.XUnit;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using MonoGameGum.Tests;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Random components that inherit from each other, with lines, exposed names, category states and a screen. A drag ends with
/// the stored values and files that the same edit gives when typed, in one undo step that undoes and redoes.
/// </summary>
[Trait("Category", "EndToEnd")]
public class DragReferenceSweepTests
{
    private const int FirstSeed = 70000;
    private const int DragsPerProject = 6;

    // The instances of DerivedLineDragScenarioTests.AddBaseCard. A line reads only an instance before the one it writes.
    private static readonly string[] _instances = { "First", "Middle", "End", "Other" };

    [AvaloniaFact]
    public void RandomDrags_GiveWhatTheSameEditGivesTyped()
    {
        List<string> failures = new List<string>();
        int removed = 0;
        int drags = SweepScale.Cases(40);
        for (int seed = FirstSeed; seed < FirstSeed + (drags + DragsPerProject - 1) / DragsPerProject; seed++)
        {
            using ProjectTreeHarness tree = new ProjectTreeHarness();
            System.Random random = new System.Random(seed);
            List<ElementSave> elements = Build(tree, random);
            ApplyAllLines(elements);
            tree.SaveAll();
            for (int index = 0; index < DragsPerProject; index++)
            {
                removed += DragAndType(tree, elements, random, $"seed {seed}, drag {index}", failures);
            }
        }

        failures.ShouldBeEmpty();
        removed.ShouldBeGreaterThan(0);
    }

    // Returns how many stored values the drag removed.
    private static int DragAndType(ProjectTreeHarness tree, List<ElementSave> elements, System.Random random, string where, List<string> failures)
    {
        // Mostly a derived component, never the screen, which is last.
        ComponentSave edited = (ComponentSave)elements[random.Next(random.Next(4) == 0 ? 0 : 1, elements.Count - 1)];
        string instanceName = _instances[random.Next(3) == 0 ? random.Next(_instances.Length) : 0];
        bool isInCategory = edited.Categories.Count > 0 && random.Next(3) == 0;
        Select(tree, edited, instanceName, isInCategory);
        StateSave state = tree.SelectedState.SelectedStateSave!;
        Dictionary<string, object?> before = GetValues(elements);
        ProjectFileSnapshot filesBefore = tree.SnapshotFiles();
        int steps = tree.UndoManager.History.Actions.Count;
        bool isResize = random.Next(4) == 0;
        using (HandlerDrag drag = new HandlerDrag())
        {
            (float, float)[] offsets = Enumerable.Range(0, 3).Select(_ => ((float)random.Next(-15, 60), (float)random.Next(-35, 45))).ToArray();
            if (isResize)
            {
                drag.Resize(ResizeSide.Bottom, offsets);
            }
            else
            {
                drag.Move(offsets);
            }
        }

        Dictionary<string, object?> dragged = GetValues(elements);
        string prefix = $"{edited.Name}/{state.Name}/{instanceName}.";
        where += $", {prefix} {(isResize ? "resize" : "move")}: ";
        int made = tree.UndoManager.History.Actions.Count - steps;
        if (made == 0)
        {
            AddDifferences(before, dragged, where + "no undo step", failures);
            return 0;
        }
        if (made > 1)
        {
            failures.Add($"{where}{made} undo steps");
        }
        AddDifferences(dragged, GetValues(elements.Select(element => ReadSaved(tree, element))), where + "dragged / saved", failures);
        ProjectFileSnapshot filesAfter = tree.SnapshotFiles();
        tree.Grid.Undo();
        Compare(tree, filesBefore, where + "undo", failures);
        tree.Grid.Redo();
        Compare(tree, filesAfter, where + "redo", failures);
        tree.Grid.Undo();

        Select(tree, edited, instanceName, isInCategory);
        foreach (string name in isResize ? new[] { "Height", "Y" } : new[] { "X", "Y" })
        {
            if (dragged.GetValueOrDefault(prefix + name) is float value && !Equals(before.GetValueOrDefault(prefix + name), value))
            {
                tree.Grid.TypeAndEnter(name, value.ToString(CultureInfo.InvariantCulture));
            }
        }
        AddDifferences(dragged, GetValues(elements), where + "dragged / typed", failures);
        return before.Keys.Except(dragged.Keys).Count();
    }

    private static void Select(ProjectTreeHarness tree, ComponentSave component, string instanceName, bool isInCategory)
    {
        tree.Grid.Select(component.Instances.Single(instance => instance.Name == instanceName));
        if (isInCategory)
        {
            tree.Grid.Select(component.Categories[0].States[0]);
        }
    }

    private static List<ElementSave> Build(ProjectTreeHarness tree, System.Random random)
    {
        List<ElementSave> levels = new List<ElementSave>();
        int depth = random.Next(1, 5);
        for (int level = 0; level <= depth; level++)
        {
            ComponentSave component = level == 0
                ? DerivedLineDragScenarioTests.AddBaseCard(tree)
                : DerivedLineDragScenarioTests.AddDerived(tree, (ComponentSave)levels[level - 1], "Level" + level);
            levels.Add(component);
            string exposed = Pick(random, _instances) + (random.Next(2) == 0 ? ".X" : ".Height");
            if (random.Next(2) == 0 && levels.SelectMany(item => item.DefaultState!.Variables)
                .All(item => item.Name != exposed || string.IsNullOrEmpty(item.ExposedAsName)))
            {
                Expose(component.DefaultState!, exposed, "Name" + level);
            }
            if (level > 0 && random.Next(3) != 0)
            {
                component.DefaultState!.SetValue("First.X", (float)random.Next(20, 50), "float");
            }
            for (int target = 1; target < _instances.Length; target++)
            {
                if (level == 0 && random.Next(4) != 0)
                {
                    // At most the inherited 50, so a drag past it removes a derived component's stored result.
                    string read = random.Next(3) == 0 ? PickRead(random, levels, target) : "First.X";
                    DerivedLineDragScenarioTests.AddLine(component.DefaultState!, _instances[target], $"Height = Min({read}, 50)");
                }
                else if (random.Next(4) == 0)
                {
                    DerivedLineDragScenarioTests.AddLine(component.DefaultState!, _instances[target], "Height = " + PickRead(random, levels, target));
                }
            }
            if (random.Next(3) != 0)
            {
                StateSave state = new StateSave { Name = "Wide", ParentContainer = component };
                StateSaveCategory category = new StateSaveCategory { Name = "Sizes" + level };
                category.States.Add(state);
                component.Categories.Add(category);
                int target = random.Next(1, _instances.Length);
                Follow(state, _instances[target], PickRead(random, levels, target));
                if (random.Next(2) == 0)
                {
                    state.SetValue("First.X", (float)random.Next(20, 90), "float");
                }
            }
        }
        ScreenSave screen = tree.Project.AddScreen("Main");
        screen.Instances.Add(new InstanceSave { Name = "Card", BaseType = levels[depth].Name, ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Target", BaseType = "Rectangle", ParentContainer = screen });
        Follow(screen.DefaultState!, "Target", "Card.Other.Height");
        levels.Add(screen);
        return levels;
    }

    private static void Expose(StateSave state, string variable, string name)
    {
        VariableSave? stored = state.GetVariableSave(variable);
        if (stored == null)
        {
            stored = new VariableSave { Name = variable, Type = "float", SetsValue = false };
            state.Variables.Add(stored);
        }
        stored.ExposedAsName = name;
    }

    private static string PickRead(System.Random random, List<ElementSave> levels, int target)
    {
        List<string> reads = _instances.Take(target).SelectMany(name => new[] { name + ".X", name + ".Height" }).ToList();
        reads.AddRange(levels.SelectMany(item => item.DefaultState!.Variables)
            .Where(item => !string.IsNullOrEmpty(item.ExposedAsName) && Array.IndexOf(_instances, item.SourceObject) < target)
            .Select(item => item.ExposedAsName!));
        return Pick(random, reads);
    }

    private static void Follow(StateSave state, string owner, string read)
    {
        state.SetValue(owner + ".Height", 30f, "float");
        DerivedLineDragScenarioTests.AddLine(state, owner, "Height = " + read);
    }

    // Until nothing changes.
    private static void ApplyAllLines(List<ElementSave> elements)
    {
        VariableReferenceCascade cascade = new VariableReferenceCascade();
        for (int pass = 0; pass < 20; pass++)
        {
            Dictionary<string, object?> before = GetValues(elements);
            foreach (ElementSave element in elements)
            {
                foreach (StateSave state in element.AllStates.ToList())
                {
                    cascade.ApplyRows(element, state, liveRoot: null);
                }
            }
            List<string> changes = new List<string>();
            AddDifferences(before, GetValues(elements), "", changes);
            if (changes.Count == 0)
            {
                return;
            }
        }
        throw new InvalidOperationException("The lines do not settle.");
    }

    private static ElementSave ReadSaved(ProjectTreeHarness tree, ElementSave element) =>
        element is ScreenSave screen ? tree.Grid.ReadSaved(screen) : tree.Grid.ReadSaved((ComponentSave)element);

    internal static void Compare(ProjectTreeHarness tree, ProjectFileSnapshot expected, string where, List<string> failures)
    {
        try
        {
            tree.SnapshotFiles().ShouldMatch(expected, where);
        }
        catch (ShouldAssertException exception)
        {
            failures.Add(exception.Message);
        }
    }

    private static void AddDifferences(Dictionary<string, object?> first, Dictionary<string, object?> second, string where, List<string> failures)
    {
        List<string> differences = first.Keys.Union(second.Keys)
            .Where(key => !Equals(first.GetValueOrDefault(key), second.GetValueOrDefault(key)))
            .Select(key => $"{key} {first.GetValueOrDefault(key) ?? "none"} / {second.GetValueOrDefault(key) ?? "none"}").ToList();
        if (differences.Count > 0)
        {
            failures.Add($"{where} {string.Join("; ", differences)}");
        }
    }

    private static Dictionary<string, object?> GetValues(IEnumerable<ElementSave> elements) =>
        (from element in elements
         from state in element.AllStates
         from variable in state.Variables
         where variable.Value != null
         select (Key: $"{element.Name}/{state.Name}/{variable.Name}", variable.Value)).ToDictionary(item => item.Key, item => (object?)item.Value);

    internal static T Pick<T>(System.Random random, IReadOnlyList<T> items) => items[random.Next(items.Count)];
}
