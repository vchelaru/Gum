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
        EditStandard(project, "Circle", "Width", "float", 40f);
        EditStandard(project, "Circle", "StrokeWidth", "float", 1f);
        EditStandard(project, "Container", "ClipsChildren", "bool", true);
        EditStandard(project, "Rectangle", "Red2", "int", 0);
        EditStandard(project, "Rectangle", "UseGradient", "bool", true);
        EditStandard(project, "Sprite", "Blend", "Blend", Gum.RenderingLibrary.Blend.Additive);
    }

    // Text font, size, color, text and dropshadow, and NineSlice and Container values their constructors also set.
    private static void AddShapeCardWithEditedTextNineSliceAndContainer(GumProjectSave project)
    {
        AddShapeCard(project);
        EditStandard(project, "Text", "Font", "string", "Arial");
        EditStandard(project, "Text", "FontSize", "int", 24);
        EditStandard(project, "Text", "Red", "int", 10);
        EditStandard(project, "Text", "Green", "int", 20);
        EditStandard(project, "Text", "Text", "string", "Edited");
        EditStandard(project, "Text", "HasDropshadow", "bool", true);
        EditStandard(project, "Text", "DropshadowOffsetX", "float", 5f);
        EditStandard(project, "Text", "DropshadowRed", "int", 200);
        EditStandard(project, "NineSlice", "Width", "float", 77f);
        EditStandard(project, "NineSlice", "Alpha", "int", 128);
        EditStandard(project, "NineSlice", "XUnits", "PositionUnitType", global::Gum.Managers.PositionUnitType.PixelsFromCenterX);
        EditStandard(project, "Container", "StackSpacing", "float", 4f);
    }

    private static void EditStandard(GumProjectSave project, string standard, string name, string type, object value)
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

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_StandardChildren_EndWithEveryValueOfAByNameBuild(OutputLibrary outputLibrary)
    {
        (GraphicalUiElement fullyInCode, List<string> differences) = BuildShapeCardBothWays(outputLibrary, AddShapeCard);

        // The stock gradient second stop comes only from the standard's default state, not the constructor.
        SnapshotValues(Child(fullyInCode, "Ring"))["Red2"].ShouldBe("255");
        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_EditedTextNineSliceAndContainerDefaults_EndWithEveryValueOfAByNameBuild(OutputLibrary outputLibrary)
    {
        (GraphicalUiElement fullyInCode, List<string> differences) =
            BuildShapeCardBothWays(outputLibrary, AddShapeCardWithEditedTextNineSliceAndContainer);

        SnapshotValues(Child(fullyInCode, "Label"))["Text"].ShouldBe("Edited");
        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // One generated build per test: a second GenerateAndCompile in the same test reuses its temp directory.
    private (GraphicalUiElement FullyInCode, List<string> Differences) BuildShapeCardBothWays(
        OutputLibrary outputLibrary, Action<GumProjectSave> editProject)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, editProject: editProject);
        LoadProjectForFindByName();
        GraphicalUiElement fullyInCode = RootVisual(ConstructWithDefaults(generated,
            outputLibrary == OutputLibrary.GumForms ? "ShapeCard" : "ShapeCardRuntime"));
        GraphicalUiElement byName = BuildByNameWithoutGeneratedClasses(generated, ShapeCardName);
        fullyInCode.UpdateLayout();
        byName.UpdateLayout();

        var differences = new List<string>();
        foreach (string name in ShapeCardChildren)
        {
            Dictionary<string, string> expected = SnapshotValues(Child(byName, name));
            Dictionary<string, string> actual = SnapshotValues(Child(fullyInCode, name));
            differences.AddRange(expected.Keys.Union(actual.Keys)
                .Where(key => expected.GetValueOrDefault(key) != actual.GetValueOrDefault(key))
                .Select(key => $"{name}.{key}: by-name={expected.GetValueOrDefault(key)} generated={actual.GetValueOrDefault(key)}"));
        }
        return (fullyInCode, differences);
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
