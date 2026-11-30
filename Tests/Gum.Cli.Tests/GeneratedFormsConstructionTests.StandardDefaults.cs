using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Gum.Cli.Tests;

// #8615: a FullyInCode constructor sets each standard child's default-state values itself instead of applying the
// standard's whole default state by name, so the child must end with every value a by-name build gives it, from
// stock and from edited standards.
public partial class GeneratedFormsConstructionTests
{
    private const string ShapeCardName = "Elements/ShapeCard";

    private static readonly string[] ShapeCardChildren = { "Box", "Ring", "Panel", "Plate", "Picture", "Label" };

    private static void AddShapeCard(GumProjectSave project)
    {
        ComponentSave card = AddComponent(project, ShapeCardName, "Container", ("Box", "Container"));
        card.Instances.Add(new InstanceSave { Name = "Ring", BaseType = "Circle", ParentContainer = card });
        card.Instances.Add(new InstanceSave { Name = "Panel", BaseType = "Rectangle", ParentContainer = card });
        card.Instances.Add(new InstanceSave { Name = "Plate", BaseType = "NineSlice", ParentContainer = card });
        card.Instances.Add(new InstanceSave { Name = "Picture", BaseType = "Sprite", ParentContainer = card });
        card.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = card });
        SetValue(card, "Ring.X", "float", 12f);

        // Edited standard defaults: names the constructors already set (Width, ClipsChildren, StrokeWidth,
        // Blend), a gradient value the constructor does not set (Red2), and a value turning gradients on.
        void EditStandard(string standard, string name, string type, object value)
        {
            StateSave state = project.StandardElements.Single(item => item.Name == standard).DefaultState!;
            VariableSave? existing = state.GetVariableSave(name);
            if (existing != null)
            {
                existing.Value = value;
            }
            else
            {
                state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });
            }
        }
        EditStandard("Circle", "Width", "float", 40f);
        EditStandard("Circle", "StrokeWidth", "float", 1f);
        EditStandard("Container", "ClipsChildren", "bool", true);
        EditStandard("Rectangle", "Red2", "int", 0);
        EditStandard("Rectangle", "UseGradient", "bool", true);
        EditStandard("Sprite", "Blend", "Blend", Gum.RenderingLibrary.Blend.Additive);
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_StandardChildren_EndWithEveryValueOfAByNameBuild(OutputLibrary outputLibrary)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, editProject: AddShapeCard);
        LoadProjectForFindByName();
        GraphicalUiElement fullyInCode = RootVisual(ConstructWithDefaults(generated,
            outputLibrary == OutputLibrary.GumForms ? "ShapeCard" : "ShapeCardRuntime"));
        GraphicalUiElement byName = BuildByNameWithoutGeneratedClasses(generated, ShapeCardName);
        fullyInCode.UpdateLayout();
        byName.UpdateLayout();

        // The stock gradient second stop comes only from the standard's default state, not the constructor.
        SnapshotValues(Child(fullyInCode, "Ring"))["Red2"].ShouldBe("255");
        var differences = new List<string>();
        foreach (string name in ShapeCardChildren)
        {
            Dictionary<string, string> expected = SnapshotValues(Child(byName, name));
            Dictionary<string, string> actual = SnapshotValues(Child(fullyInCode, name));
            differences.AddRange(expected.Keys.Union(actual.Keys)
                .Where(key => expected.GetValueOrDefault(key) != actual.GetValueOrDefault(key))
                .Select(key => $"{name}.{key}: by-name={expected.GetValueOrDefault(key)} generated={actual.GetValueOrDefault(key)}"));
        }
        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // Every readable value-typed or string property of the runtime, its renderable and the renderable's children.
    private static Dictionary<string, string> SnapshotValues(GraphicalUiElement visual)
    {
        var values = new Dictionary<string, string>();
        AddValues(visual, "", values);
        if (visual.RenderableComponent is global::RenderingLibrary.Graphics.IRenderableIpso renderable)
        {
            AddValues(renderable, "R.", values);
            int index = 0;
            foreach (global::RenderingLibrary.Graphics.IRenderableIpso child in renderable.Children)
            {
                AddValues(child, $"R.C{index++}.", values);
            }
        }
        return values;
    }

    private static void AddValues(object target, string prefix, Dictionary<string, string> values)
    {
        foreach (PropertyInfo property in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            Type type = property.PropertyType;
            if (!property.CanRead || property.GetIndexParameters().Length > 0 || !(type.IsValueType || type == typeof(string)))
            {
                continue;
            }
            string value;
            try
            {
                value = property.GetValue(target)?.ToString() ?? "null";
            }
            catch (TargetInvocationException exception)
            {
                value = "throws " + exception.InnerException?.GetType().Name;
            }
            values[prefix + property.Name] = value;
        }
    }
}
