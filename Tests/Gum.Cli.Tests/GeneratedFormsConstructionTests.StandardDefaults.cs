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

    // Event flags are set typed where the child's runtime has them (Container, NineSlice, Text) and skipped where
    // it never does (Sprite; Circle and Rectangle outside Skia), so edited flags must still match a by-name build.
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_EditedEventFlags_EndWithEveryValueOfAByNameBuild(OutputLibrary outputLibrary)
    {
        (GraphicalUiElement fullyInCode, List<string> differences) = BuildShapeCardBothWays(outputLibrary, project =>
        {
            AddShapeCard(project);
            EditStandard(project, "Container", "HasEvents", "bool", false);
            EditStandard(project, "Container", "ExposeChildrenEvents", "bool", false);
            EditStandard(project, "NineSlice", "RaiseChildrenEventsOutsideOfBounds", "bool", true);
            EditStandard(project, "Text", "HasEvents", "bool", true);
            EditStandard(project, "Circle", "HasEvents", "bool", true);
            EditStandard(project, "Sprite", "HasEvents", "bool", true);
        });

        ((InteractiveGue)Child(fullyInCode, "Box")).HasEvents.ShouldBeFalse();
        ((InteractiveGue)Child(fullyInCode, "Label")).HasEvents.ShouldBeTrue();
        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // #8646: a generated root starts from its base standard's edited default values, as a by-name root does. The
    // ShapeCard's Plate is centered (edited NineSlice XUnits), so its position also follows the root's width.
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_RootOfAnEditedContainerStandard_EndsWithEveryValueOfAByNameBuild(OutputLibrary outputLibrary)
    {
        (GraphicalUiElement fullyInCode, List<string> differences) = BuildShapeCardBothWays(outputLibrary, project =>
        {
            AddShapeCardWithEditedTextNineSliceAndContainer(project);
            EditStandard(project, "Container", "Width", "float", 150f);
            EditStandard(project, "Container", "Height", "float", 90f);
        }, includeRoot: true);

        fullyInCode.Width.ShouldBe(150f);
        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // #8646: the same for a component on a non-Container standard (the Forms template's Label, on Text), for a
    // screen, which by name gets no standard default state, and (legacy runtime classes only, Gum Forms has no base
    // class for it) for a component on Polygon, a standard with no constructor baseline, which gets the state applied by name.
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_TextScreenAndPolygonRoots_EndWithEveryValueOfAByNameBuild(OutputLibrary outputLibrary)
    {
        bool forms = outputLibrary == OutputLibrary.GumForms;
        Assembly generated = GenerateAndCompile(outputLibrary, editProject: project =>
        {
            EditStandard(project, "Text", "X", "float", 7f);
            EditStandard(project, "Text", "Alpha", "int", 128);
            EditStandard(project, "Container", "Width", "float", 150f);
            AddScreen(project, "Screens/EditedScreen", null, ("Box", "Container"));
            if (!forms)
            {
                EditStandard(project, "Polygon", "X", "float", 33f);
                AddComponent(project, "Elements/Swatch", "Polygon", ("Inner", "Container"));
            }
        });
        LoadProjectForFindByName();
        GraphicalUiElement label = RootVisual(ConstructWithDefaults(generated, forms ? "Label" : "LabelRuntime"));
        GraphicalUiElement screen = RootVisual(ConstructWithDefaults(generated, forms ? "EditedScreen" : "EditedScreenRuntime"));
        GraphicalUiElement? swatch = forms ? null : RootVisual(ConstructWithDefaults(generated, "SwatchRuntime"));

        List<string> differences = CompareWithByName(generated, "Controls/Label", label, includeRoot: true, Array.Empty<string>());
        differences.AddRange(CompareWithByName(generated, "Screens/EditedScreen", screen, includeRoot: true, new[] { "Box" }));
        if (swatch != null)
        {
            differences.AddRange(CompareWithByName(generated, "Elements/Swatch", swatch, includeRoot: true, new[] { "Inner" }));
            swatch.X.ShouldBe(33f);
        }

        label.X.ShouldBe(7f);
        differences.ShouldBeEmpty(string.Join("\n", differences));
    }

    // One generated build per test: a second GenerateAndCompile in the same test reuses its temp directory.
    private (GraphicalUiElement FullyInCode, List<string> Differences) BuildShapeCardBothWays(
        OutputLibrary outputLibrary, Action<GumProjectSave> editProject, bool includeRoot = false)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, editProject: editProject);
        LoadProjectForFindByName();
        GraphicalUiElement fullyInCode = RootVisual(ConstructWithDefaults(generated,
            outputLibrary == OutputLibrary.GumForms ? "ShapeCard" : "ShapeCardRuntime"));
        return (fullyInCode, CompareWithByName(generated, ShapeCardName, fullyInCode, includeRoot, ShapeCardChildren));
    }

    // Builds the element by name without generated classes and lists every snapshot value that differs.
    private static List<string> CompareWithByName(Assembly generated, string elementName, GraphicalUiElement fullyInCode,
        bool includeRoot, IEnumerable<string> childNames)
    {
        GraphicalUiElement byName = BuildByNameWithoutGeneratedClasses(generated, elementName);
        fullyInCode.UpdateLayout();
        byName.UpdateLayout();

        var pairs = childNames.Select(name => (Label: name, Expected: Child(byName, name), Actual: Child(fullyInCode, name)));
        if (includeRoot)
        {
            pairs = pairs.Prepend(("(root " + elementName + ")", byName, fullyInCode));
        }
        var differences = new List<string>();
        foreach ((string label, GraphicalUiElement expectedVisual, GraphicalUiElement actualVisual) in pairs)
        {
            differences.AddRange(FindSnapshotDifferences(label, SnapshotValues(expectedVisual),
                WithoutRuntimeMembersByNameLacks(SnapshotValues(actualVisual), expectedVisual, actualVisual, generated),
                expectedVisual.Categories.Keys));
        }
        return differences;
    }

    // A by-name screen root is a plain GraphicalUiElement, while a generated Gum Forms root must be an InteractiveGue,
    // so the generated side has runtime members the by-name type lacks. Those have nothing to compare against; a member
    // only the by-name side has, or one the generated code declares, is still compared.
    private static Dictionary<string, string> WithoutRuntimeMembersByNameLacks(Dictionary<string, string> actual,
        GraphicalUiElement expectedVisual, GraphicalUiElement actualVisual, Assembly generated)
    {
        static PropertyInfo? Member(object? target, string name) =>
            target?.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        return actual.Where(pair =>
        {
            bool isRenderable = pair.Key.StartsWith("R.");
            string name = isRenderable ? pair.Key.Substring(2) : pair.Key;
            object? expectedTarget = isRenderable ? expectedVisual.RenderableComponent : expectedVisual;
            object? actualTarget = isRenderable ? actualVisual.RenderableComponent : actualVisual;
            PropertyInfo? actualMember = Member(actualTarget, name);
            bool generatedOnlyRuntimeMember = !name.Contains('.') && Member(expectedTarget, name) == null &&
                actualMember != null && actualMember.DeclaringType!.Assembly != generated;
            return !generatedOnlyRuntimeMember;
        }).ToDictionary(pair => pair.Key, pair => pair.Value);
    }

    private static IEnumerable<string> FindSnapshotDifferences(string label, Dictionary<string, string> expected,
        Dictionary<string, string> actual, IEnumerable<string> categoryNames)
    {
        // A by-name build exposes no category-state property, so the generated class's unset one (e.g. Label's
        // TextCategoryState, null until a state is picked) has nothing to compare against.
        HashSet<string> unsetCategoryStates = categoryNames.Select(name => name + "State")
            .Where(key => !expected.ContainsKey(key) && actual.GetValueOrDefault(key) == "null")
            .ToHashSet();
        return expected.Keys.Union(actual.Keys)
            .Where(key => !unsetCategoryStates.Contains(key))
            .Where(key => expected.GetValueOrDefault(key) != actual.GetValueOrDefault(key))
            .Select(key => $"{label}.{key}: by-name={expected.GetValueOrDefault(key)} generated={actual.GetValueOrDefault(key)}");
    }

    // The category-state exemption above covers only an unset state property of a category the element has.
    [Fact]
    public void FindSnapshotDifferences_ShouldReportGeneratedOnlyKeysOtherThanAnUnsetCategoryState()
    {
        var byName = new Dictionary<string, string> { ["X"] = "7" };
        var generated = new Dictionary<string, string>
        {
            ["X"] = "7",
            ["TextCategoryState"] = "null",
            ["SizingCategoryState"] = "Small",
            ["OtherCategoryState"] = "null",
            ["Extra"] = "null",
        };

        FindSnapshotDifferences("root", byName, generated, new[] { "TextCategory", "SizingCategory" })
            .ShouldBe(new[]
            {
                "root.SizingCategoryState: by-name= generated=Small",
                "root.OtherCategoryState: by-name= generated=null",
                "root.Extra: by-name= generated=null",
            });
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
