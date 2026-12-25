using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.ProjectServices.Editing;
using GumRuntime;
using MonoGameGum.Tests;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

/// <summary>
/// Random projects with lines, exposed names, inheritance, instances of components and a category state. After an edit,
/// applying every line again changes nothing: the edit reached all of them.
/// </summary>
public class ReferenceCascadeSweepTests : BaseTestClass
{
    // A line reads only variables before the one it writes, in every component it runs in, so no project has a loop.
    private static readonly string[] _variables = { "A.X", "A.Height", "B.X", "B.Height", "C.X", "C.Height", "D.X", "D.Height" };
    private const string LeafVariable = "L.LeafName";

    private readonly Dictionary<ComponentSave, ComponentSave?> _bases = new Dictionary<ComponentSave, ComponentSave?>();

    public ReferenceCascadeSweepTests()
    {
        GumExpressionService.Initialize();
    }

    public override void Dispose()
    {
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomResolveDesignTokens = null;
        base.Dispose();
    }

    [Fact]
    public void RandomEdits_LeaveNoLineWithAnOldResult()
    {
        List<string> failures = new List<string>();
        int edits = 0;
        for (int seed = 1; seed <= SweepScale.Cases(1000); seed++)
        {
            System.Random random = new System.Random(seed);
            BuildProject(random);
            ApplyAllLines();
            for (int index = 0; index < 5; index++)
            {
                ComponentSave component = Pick(random, Project.Components);
                List<string> options = FindVariablesNoLineWrites(component);
                if (options.Count == 0)
                {
                    continue;
                }
                string name = Pick(random, options);
                Edit(component, name, random.Next(1, 1000));
                edits++;

                Dictionary<string, object?> afterEdit = GetValues();
                ApplyAllLines();
                Dictionary<string, object?> settled = GetValues();
                string[] old = settled.Keys.Union(afterEdit.Keys)
                    .Where(key => !Equals(afterEdit.GetValueOrDefault(key), settled.GetValueOrDefault(key))).ToArray();
                if (old.Length > 0)
                {
                    failures.Add($"seed {seed}, edit {index}, {component.Name} {name}: {string.Join(", ", old)}");
                }
            }
        }

        edits.ShouldBeGreaterThan(0);
        failures.ShouldBeEmpty();
    }

    private void BuildProject(System.Random random)
    {
        Project.Components.Clear();
        Project.Screens.Clear();
        _bases.Clear();
        ComponentSave leaf = AddComponent("Leaf", null);
        ComponentSave root = AddComponent("Root", null);
        EditingTestProject.AddInstance(root, "L", "Leaf");
        ComponentSave one = AddComponent("One", root);
        ComponentSave two = AddComponent("Two", one);
        ComponentSave side = AddComponent("Side", root);
        foreach (string variable in _variables)
        {
            leaf.DefaultState!.SetValue(variable, (float)random.Next(1, 100), "float");
            root.DefaultState!.SetValue(variable, (float)random.Next(1, 100), "float");
        }
        Expose(leaf, "B.Height", "LeafName");

        foreach (ComponentSave component in new[] { root, one, two, side })
        {
            bool isRoot = component == root;
            foreach (string variable in _variables)
            {
                if (!isRoot && random.Next(6) == 0)
                {
                    component.DefaultState!.SetValue(variable, (float)random.Next(1, 100), "float");
                }
                if (random.Next(isRoot ? 2 : 8) == 0 && !GetNames(component).ContainsValue(variable))
                {
                    Expose(component, variable, variable.Replace(".", ""));
                }
            }
            // A derived component can use a base's name for another variable.
            string reused = Pick(random, _variables);
            List<string> baseNames = GetNames(component).Keys
                .Where(name => component.DefaultState!.Variables.All(item => item.ExposedAsName != name)).ToList();
            if (!isRoot && random.Next(5) == 0 && baseNames.Count > 0 && !GetNames(component).ContainsValue(reused))
            {
                Expose(component, reused, Pick(random, baseNames));
            }
        }
        if (random.Next(2) == 0)
        {
            Expose(root, LeafVariable, "RootLeafName");
        }

        foreach (ComponentSave component in Project.Components)
        {
            AddLines(random, component);
        }
        AddScreen(random, two);
    }

    private void AddLines(System.Random random, ComponentSave component)
    {
        ComponentSave[] runsIn = Project.Components.Where(item => GetChain(item).Contains(component)).ToArray();
        foreach (string variable in _variables.OrderBy(_ => random.Next()).ToArray())
        {
            if (random.Next(3) != 0)
            {
                continue;
            }
            int rank = Array.IndexOf(_variables, variable);
            List<string> reads = _variables.Take(rank).ToList();
            // LeafVariable is not in the list, so it comes before every variable.
            IEnumerable<string> names = GetNames(component).Keys
                .Where(name => runsIn.All(item => Array.IndexOf(_variables, GetNames(item)[name]) < rank));
            reads.AddRange(names.SelectMany(name => Enumerable.Repeat(name, 3)));
            if (component.Name != "Leaf")
            {
                reads.Add(LeafVariable);
                reads.Add("Components/Leaf.B.Height");
            }
            if (reads.Count == 0)
            {
                continue;
            }

            string right = Pick(random, reads);
            if (random.Next(3) == 0)
            {
                right += " + " + Pick(random, reads);
            }
            StateSave state = component.DefaultState!;
            if (random.Next(5) == 0)
            {
                state = component.Categories.FirstOrDefault()?.States[0] ?? EditingTestProject.AddCategory(component, "Sizes", "Wide").States[0];
                state.SetValue(variable, 1f, "float");
            }
            AddLine(state, variable, right);
        }
    }

    private void AddScreen(System.Random random, ComponentSave type)
    {
        ScreenSave screen = EditingTestProject.AddScreen(Project, "Screen");
        EditingTestProject.AddInstance(screen, "In", type.Name);
        EditingTestProject.AddInstance(screen, "Target", "Container");
        if (GetNames(type) is { Count: > 0 } names)
        {
            AddLine(screen.DefaultState!, "Target.Height", "In." + Pick(random, names.Keys.ToList()));
        }
    }

    private ComponentSave AddComponent(string name, ComponentSave? baseComponent)
    {
        ComponentSave component = EditingTestProject.AddComponent(Project, name, baseComponent?.Name ?? "Container");
        _bases[component] = baseComponent;
        // Every loaded or added component has it.
        component.DefaultState!.Variables.Add(new VariableSave { Name = "State", Type = "State", Value = "Default" });
        foreach (string instance in baseComponent?.Instances.Select(item => item.Name) ?? new[] { "A", "B", "C", "D" })
        {
            EditingTestProject.AddInstance(component, instance, instance == "L" ? "Leaf" : "Container").DefinedByBase = baseComponent != null;
        }
        return component;
    }

    private static void Expose(ElementSave element, string variable, string name)
    {
        VariableSave? stored = element.DefaultState!.GetVariableSave(variable);
        if (stored == null)
        {
            stored = new VariableSave { Name = variable, Type = "float" };
            element.DefaultState.Variables.Add(stored);
        }
        stored.ExposedAsName = name;
    }

    private static void AddLine(StateSave state, string variable, string right)
    {
        string listName = VariableSave.GetSourceObject(variable) + ".VariableReferences";
        string line = VariableSave.GetRootName(variable) + " = " + right;
        if (state.GetVariableListSave(listName) is VariableListSave<string> list)
        {
            list.Value.Add(line);
            return;
        }
        state.VariableLists.Add(new VariableListSave<string> { Name = listName, Type = "string", Value = new List<string> { line } });
    }

    // The component, then its bases.
    private IEnumerable<ComponentSave> GetChain(ComponentSave component)
    {
        for (ComponentSave? current = component; current != null; current = _bases[current])
        {
            yield return current;
        }
    }

    // The variable behind each exposed name; the closest component's wins.
    private Dictionary<string, string> GetNames(ComponentSave component)
    {
        Dictionary<string, string> names = new Dictionary<string, string>();
        foreach (VariableSave variable in GetChain(component).SelectMany(item => item.DefaultState!.Variables)
            .Where(item => !string.IsNullOrEmpty(item.ExposedAsName)))
        {
            names.TryAdd(variable.ExposedAsName!, variable.Name);
        }
        return names;
    }

    private List<string> FindVariablesNoLineWrites(ComponentSave component)
    {
        HashSet<string> written = GetChain(component).SelectMany(item => item.DefaultState!.VariableLists.OfType<VariableListSave<string>>())
            .SelectMany(list => list.Value.Select(line => list.SourceObject + "." + line.Split('=')[0].Trim())).ToHashSet();
        return _variables.Where(variable => !written.Contains(variable)).ToList();
    }

    private static void Edit(ElementSave element, string name, float value)
    {
        StateSave state = element.DefaultState!;
        Dictionary<string, object?> before = VariableReferenceCascade.SnapshotValues(state);
        state.SetValue(name, value, "float");
        EditedMember edit = new EditedMember(element.GetInstance(VariableSave.GetSourceObject(name)!), VariableSave.GetRootName(name), name);
        new VariableReferenceCascade().ReactToEdit(element, state, before, new[] { edit }, _ => null);
    }

    private IEnumerable<ElementSave> AllElements => Project.Components.Concat<ElementSave>(Project.Screens);

    // Every line of every state, until nothing changes.
    private void ApplyAllLines()
    {
        VariableReferenceCascade cascade = new VariableReferenceCascade();
        for (int pass = 0; pass < 30; pass++)
        {
            Dictionary<string, object?> before = GetValues();
            foreach (ElementSave element in AllElements)
            {
                foreach (StateSave state in element.AllStates.ToArray())
                {
                    cascade.ApplyRows(element, state, liveRoot: null);
                }
            }
            Dictionary<string, object?> after = GetValues();
            if (after.Count == before.Count && after.All(item => Equals(item.Value, before.GetValueOrDefault(item.Key))))
            {
                return;
            }
        }
        throw new InvalidOperationException("The lines do not settle.");
    }

    private Dictionary<string, object?> GetValues()
    {
        Dictionary<string, object?> values = new Dictionary<string, object?>();
        foreach (ElementSave element in AllElements)
        {
            foreach (StateSave state in element.AllStates)
            {
                foreach (VariableSave variable in state.Variables.Where(item => item.Value != null))
                {
                    values[$"{element.Name}/{state.Name}/{variable.Name}"] = variable.Value;
                }
            }
        }
        return values;
    }

    private static T Pick<T>(System.Random random, IReadOnlyList<T> items) => items[random.Next(items.Count)];
}
