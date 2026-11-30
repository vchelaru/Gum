#pragma warning disable CS0618 // obsolete MonoGameGum.GueDeriving runtimes are still the stock runtimes of their standards
using System.Reflection;
using Gum;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// Building with the cut standard default state (StandardDefaultDelta) gives the same tree as applying the whole
/// state: every value-typed public property of every runtime, renderable and renderable child, after layout.
/// </summary>
public class StandardDefaultDeltaEquivalenceTests : RegistrationIsolatedTest
{
    private static readonly string[] Types = { "Container", "Circle", "Rectangle", "Sprite", "NineSlice", "Text" };
    private readonly GumProjectSave? _previousProject = ObjectFinder.Self.GumProjectSave;

    public StandardDefaultDeltaEquivalenceTests()
    {
        ElementSaveExtensions.RegisterGueInstantiation("Container", () => new global::MonoGameGum.GueDeriving.ContainerRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Circle", () => new global::MonoGameGum.GueDeriving.CircleRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Rectangle", () => new global::MonoGameGum.GueDeriving.RectangleRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Sprite", () => new global::MonoGameGum.GueDeriving.SpriteRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("NineSlice", () => new global::MonoGameGum.GueDeriving.NineSliceRuntime());
        ElementSaveExtensions.RegisterGueInstantiation("Text", () => new global::MonoGameGum.GueDeriving.TextRuntime());
        StandardDefaultDelta.Invalidate();
    }

    public override void Dispose()
    {
        StandardDefaultDelta.IsEnabled = true;
        StandardDefaultDelta.Invalidate();
        ObjectFinder.Self.GumProjectSave = _previousProject;
        base.Dispose();
    }

    private static void Set(StateSave state, string name, string type, object value) =>
        state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });

    private static void AddRandomVariables(Random rng, StateSave state, string prefix, string type)
    {
        int count = rng.Next(0, 8);
        for (int i = 0; i < count; i++)
        {
            switch (rng.Next(14))
            {
                case 0: Set(state, prefix + "X", "float", (float)rng.Next(-50, 200)); break;
                case 1: Set(state, prefix + "Y", "float", (float)rng.Next(-50, 200)); break;
                case 2: Set(state, prefix + "Width", "float", (float)rng.Next(0, 120)); break;
                case 3: Set(state, prefix + "Height", "float", (float)rng.Next(0, 120)); break;
                case 4: Set(state, prefix + "WidthUnits", "DimensionUnitType", (DimensionUnitType)new[] { 0, 1, 2, 4 }[rng.Next(4)]); break;
                case 5: Set(state, prefix + "Visible", "bool", rng.Next(4) != 0); break;
                case 6: Set(state, prefix + "XOrigin", "HorizontalAlignment", (RenderingLibrary.Graphics.HorizontalAlignment)rng.Next(3)); break;
                case 7: Set(state, prefix + "Rotation", "float", (float)rng.Next(0, 90)); break;
                case 8: Set(state, prefix + (type is "Circle" or "Rectangle" ? "FillRed" : "Red"), "int", rng.Next(256)); break;
                case 9: Set(state, prefix + "IsFilled", "bool", rng.Next(2) == 0); break;
                case 10: Set(state, prefix + "StrokeWidth", "float", (float)rng.Next(1, 6)); break;
                case 11: Set(state, prefix + "UseGradient", "bool", rng.Next(2) == 0); break;
                case 12: Set(state, prefix + "Blend", "Blend", (Gum.RenderingLibrary.Blend)rng.Next(4)); break;
                case 13: Set(state, prefix + "Alpha", "int", rng.Next(256)); break;
            }
        }
    }

    private static GumProjectSave MakeProject(Random rng, bool editStandards)
    {
        var project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(project);
        if (editStandards)
        {
            void Edit(string element, string name, string type, object value)
            {
                if (rng.Next(2) != 0) return;
                StateSave state = project.StandardElements.First(e => e.Name == element).DefaultState!;
                VariableSave? existing = state.GetVariableSave(name);
                if (existing != null) existing.Value = value; else Set(state, name, type, value);
            }
            Edit("Circle", "Width", "float", 40f);
            Edit("Circle", "StrokeWidth", "float", 1f);
            Edit("Rectangle", "IsFilled", "bool", true);
            Edit("Rectangle", "Red2", "int", 0);
            Edit("Sprite", "Blend", "Blend", Gum.RenderingLibrary.Blend.Additive);
            Edit("Container", "ClipsChildren", "bool", true);
            Edit("NineSlice", "Width", "float", 100f);
            Edit("Text", "FontSize", "int", 18);
        }
        ObjectFinder.Self.GumProjectSave = project;
        return project;
    }

    private static ComponentSave MakeComponent(Random rng, GumProjectSave project, string name, ComponentSave? nested)
    {
        string baseType = rng.Next(4) == 0 ? "Circle" : "Container";
        var component = new ComponentSave { Name = name, BaseType = baseType };
        var state = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(state);
        AddRandomVariables(rng, state, "", baseType);
        int count = rng.Next(1, 9);
        var containers = new List<string>();
        for (int i = 0; i < count; i++)
        {
            string type = nested != null && rng.Next(5) == 0 ? nested.Name : Types[rng.Next(Types.Length)];
            string instanceName = "I" + i;
            component.Instances.Add(new InstanceSave { Name = instanceName, BaseType = type, ParentContainer = component });
            AddRandomVariables(rng, state, instanceName + ".", type);
            if (containers.Count > 0 && rng.Next(3) == 0)
            {
                Set(state, instanceName + ".Parent", "string", containers[rng.Next(containers.Count)]);
            }
            if (type == "Container") containers.Add(instanceName);
        }
        project.Components.Add(component);
        return component;
    }

    private static void Snapshot(object? target, string prefix, Dictionary<string, string> values, int depth)
    {
        if (target == null || depth > 3) return;
        foreach (PropertyInfo property in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            Type type = property.PropertyType;
            if (!property.CanRead || property.GetIndexParameters().Length > 0 || property.Name is "Name") continue;
            if (!(type.IsValueType || type == typeof(string))) continue;
            string value;
            try { value = property.GetValue(target)?.ToString() ?? "null"; }
            catch (TargetInvocationException e) { value = "throws " + e.InnerException?.GetType().Name; }
            values[prefix + property.Name] = value;
        }
        if (target is GraphicalUiElement gue)
        {
            Snapshot(gue.RenderableComponent, prefix + "R.", values, depth + 1);
        }
        else if (target is RenderingLibrary.Graphics.IRenderableIpso ipso)
        {
            int i = 0;
            foreach (var child in ipso.Children) Snapshot(child, prefix + $"C{i++}.", values, depth + 1);
        }
    }

    private static Dictionary<string, string> SnapshotTree(GraphicalUiElement root)
    {
        root.UpdateLayout();
        var values = new Dictionary<string, string>();
        void Walk(GraphicalUiElement gue, string path)
        {
            Snapshot(gue, path, values, 0);
            values[path + "#type"] = gue.GetType().FullName!;
            int i = 0;
            foreach (GraphicalUiElement child in gue.Children) Walk(child, path + $"/{i++}.");
        }
        Walk(root, "");
        return values;
    }

    private static List<string> Differences(Func<GraphicalUiElement> build)
    {
        StandardDefaultDelta.IsEnabled = false;
        Dictionary<string, string> whole = SnapshotTree(build());
        StandardDefaultDelta.IsEnabled = true;
        Dictionary<string, string> cut = SnapshotTree(build());
        return whole.Keys.Union(cut.Keys)
            .Where(key => !whole.TryGetValue(key, out string? a) | !cut.TryGetValue(key, out string? b) || a != b)
            .Select(key => $"{key}: whole={whole.GetValueOrDefault(key)} cut={cut.GetValueOrDefault(key)}")
            .ToList();
    }

    [Fact]
    public void RandomComponents_StockAndEditedStandards_MatchWholeStateApply()
    {
        var rng = new Random(8615);
        var differences = new List<string>();
        int deltaAppliesBefore = StandardDefaultDelta.DeltaApplies;
        for (int iteration = 0; iteration < 20; iteration++)
        {
            GumProjectSave project = MakeProject(rng, editStandards: iteration % 2 == 1);
            ComponentSave inner = MakeComponent(rng, project, "Inner", null);
            ComponentSave outer = MakeComponent(rng, project, "Outer", inner);
            foreach (ComponentSave component in new[] { inner, outer })
            {
                differences.AddRange(Differences(() => component.ToGraphicalUiElement())
                    .Select(item => $"iteration {iteration} {component.Name} {item}"));
            }
        }

        StandardDefaultDelta.DeltaApplies.ShouldBeGreaterThan(deltaAppliesBefore);
        differences.ShouldBeEmpty(string.Join("\n", differences.Take(20)));
    }

    [Fact]
    public async Task ConcurrentBuilds_WhileAStandardIsEdited_EndOnTheEditedValue()
    {
        GumProjectSave project = MakeProject(new Random(1), editStandards: false);
        var rng = new Random(2);
        ComponentSave first = MakeComponent(rng, project, "First", null);
        ComponentSave second = MakeComponent(rng, project, "Second", first);
        StandardElementSave circle = project.StandardElements.First(item => item.Name == "Circle");
        VariableSave x = circle.DefaultState!.GetVariableSave("X")!;

        Task Build(ComponentSave component) => Task.Run(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                component.ToGraphicalUiElement();
                circle.ToGraphicalUiElement();
            }
        });
        Task edit = Task.Run(() =>
        {
            for (int i = 0; i < 100; i++)
            {
                x.Value = (float)(i % 7);
            }
            x.Value = 3f;
        });

        await Task.WhenAll(Build(first), Build(second), Build(first), edit).WaitAsync(TimeSpan.FromSeconds(30));

        circle.ToGraphicalUiElement().X.ShouldBe(3);
        Differences(() => second.ToGraphicalUiElement()).ShouldBeEmpty();
    }
}
