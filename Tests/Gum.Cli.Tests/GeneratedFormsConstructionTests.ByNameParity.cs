using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Gum.Cli.Tests;

// #8631: a component or screen built by its FullyInCode class ends with the same value in every public property
// both builds have, down its whole tree, as a by-name build of it, at its default state and after each of its
// category states. A property only one build has (a generated class's typed state or exposed-variable property)
// is API surface, not a value, so it is not compared.
public partial class GeneratedFormsConstructionTests
{
    private static void AddByNameParityElements(GumProjectSave project)
    {
        // One instance of every standard type.
        ComponentSave standards = AddComponent(project, "Sweep/EveryStandard", "Container", ("Holder", "Container"));
        foreach (StandardElementSave standard in project.StandardElements.Where(item => item.Name != "Component" && item.Name != "Screen"))
        {
            standards.Instances.Add(new InstanceSave { Name = "Std" + standard.Name.Replace("/", ""), BaseType = standard.Name, ParentContainer = standards });
        }

        // Two categories whose states set root and child values, and an exposed variable.
        ComponentSave states = AddComponent(project, "Sweep/WithStates", "Container", ("Label", "Text"));
        states.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Rectangle", ParentContainer = states });
        states.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Container", ParentContainer = states });
        SetValue(states, "ChildrenLayout", "ChildrenLayout", ChildrenLayout.TopToBottomStack);
        SetValue(states, "Width", "float", 120f);
        states.DefaultState!.Variables.Add(new VariableSave { Name = "Label.Text", Type = "string", Value = "Default", SetsValue = true, ExposedAsName = "LabelText" });
        SetValue(states, "Box.Width", "float", 30f);
        SetValue(states, "Inner.Height", "float", 12f);
        StateSaveCategory look = new StateSaveCategory { Name = "Look" };
        foreach ((string name, float width, string text, bool visible) in new[]
        {
            ("Big", 220f, "Big", true),
            ("Hidden", 60f, "Hidden", false),
        })
        {
            StateSave state = new StateSave { Name = name, ParentContainer = states };
            state.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = width, SetsValue = true });
            state.Variables.Add(new VariableSave { Name = "Label.Text", Type = "string", Value = text, SetsValue = true });
            state.Variables.Add(new VariableSave { Name = "Inner.Visible", Type = "bool", Value = visible, SetsValue = true });
            look.States.Add(state);
        }
        states.Categories.Add(look);
        StateSaveCategory size = new StateSaveCategory { Name = "Size" };
        StateSave tall = new StateSave { Name = "Tall", ParentContainer = states };
        tall.Variables.Add(new VariableSave { Name = "Inner.Height", Type = "float", Value = 40f, SetsValue = true });
        tall.Variables.Add(new VariableSave { Name = "Box.HeightUnits", Type = "DimensionUnitType", Value = DimensionUnitType.RelativeToParent, SetsValue = true });
        size.States.Add(tall);
        states.Categories.Add(size);

        // Variable references, including one that reads a laid-out value.
        ComponentSave references = AddComponent(project, "Sweep/WithReferences", "Container", ("Source", "Container"));
        references.Instances.Add(new InstanceSave { Name = "Target", BaseType = "Container", ParentContainer = references });
        references.Instances.Add(new InstanceSave { Name = "Caption", BaseType = "Text", ParentContainer = references });
        SetValue(references, "Source.Width", "float", 44f);
        SetValue(references, "Source.X", "float", 9f);
        SetValue(references, "Caption.Text", "string", "Ref");
        VariableListSave<string> targetRows = new VariableListSave<string> { Name = "Target.VariableReferences", Type = "string" };
        targetRows.Value.Add("Width = Source.Width");
        targetRows.Value.Add("X = Source.AbsoluteX");
        references.DefaultState!.VariableLists.Add(targetRows);
        VariableListSave<string> rootRows = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
        rootRows.Value.Add("Height = Source.Width");
        rootRows.Value.Add("Caption.Width = Source.AbsoluteWidth");
        references.DefaultState.VariableLists.Add(rootRows);

        // Nesting: an instance of WithStates with its exposed variable and a category state set.
        ComponentSave nested = AddComponent(project, "Sweep/WithNested", "Container", ("Child", "Sweep/WithStates"));
        nested.Instances.Add(new InstanceSave { Name = "Refs", BaseType = "Sweep/WithReferences", ParentContainer = nested });
        SetValue(nested, "Child.LabelText", "string", "From outer");
        SetValue(nested, "Child.LookState", "Look", "Big");
        SetValue(nested, "Child.X", "float", 15f);

        // Inheritance: a derived level overriding a base value and adding a child.
        ComponentSave derived = AddComponent(project, "Sweep/DerivedStates", "Sweep/WithStates", ("Extra", "Sprite"));
        SetValue(derived, "Box.Width", "float", 50f);
        SetValue(derived, "Extra.Width", "float", 8f);

        // A screen holding the above.
        ScreenSave screen = AddScreen(project, "Screens/SweepScreen", null, ("Nested", "Sweep/WithNested"));
        screen.Instances.Add(new InstanceSave { Name = "Derived", BaseType = "Sweep/DerivedStates", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Title", BaseType = "Text", ParentContainer = screen });
        SetValue(screen, "Derived.Y", "float", 100f);
        SetValue(screen, "Title.Text", "string", "Screen");
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void FullyInCode_EveryElementAndCategoryState_MatchesAByNameBuild(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, AddByNameParityElements,
            element => element.Name.StartsWith("Sweep/") || element.Name == "Screens/SweepScreen");

        differences.ShouldBeEmpty($"{differences.Count} differences:\n" + string.Join("\n", differences.Take(200)));
    }

    // Generates the project, then compares each element the filter picks at its default state and after each of its
    // category states. Every case runs: generating and compiling dominates, so each case costs little.
    private List<string> CompareElementsWithByName(OutputLibrary outputLibrary, Action<GumProjectSave> editProject,
        Func<ElementSave, bool> includeElement)
    {
        List<string> differences = new List<string>();
        WithGumExpressions(() =>
        {
            Assembly generated = GenerateAndCompile(outputLibrary, editProject: editProject);
            LoadProjectForFindByName();
            List<ElementSave> elements = ObjectFinder.Self.GumProjectSave!.Components.Cast<ElementSave>()
                .Concat(ObjectFinder.Self.GumProjectSave.Screens).Where(includeElement).ToList();
            elements.ShouldNotBeEmpty();
            foreach (ElementSave element in elements)
            {
                List<(string? Category, string? State)> cases = new List<(string?, string?)> { (null, null) };
                cases.AddRange(element.Categories.SelectMany(category => category.States.Select(state => ((string?)category.Name, (string?)state.Name))));
                foreach ((string? category, string? state) in cases)
                {
                    differences.AddRange(CompareElementWithByName(generated, outputLibrary, element,
                        state == null ? Array.Empty<(string, string)>() : new[] { (category!, state) }));
                }
            }
        });
        return differences;
    }

    // Compares the element after applying the category states in order, starting from its default state.
    private static List<string> CompareElementWithByName(Assembly generated, OutputLibrary outputLibrary, ElementSave element,
        params (string Category, string State)[] states)
    {
        string label = element.Name + string.Concat(states.Select(item => $"[{item.Category}.{item.State}]"));
        string typeName = element.Name.Substring(element.Name.LastIndexOf('/') + 1) + (outputLibrary == OutputLibrary.GumForms ? "" : "Runtime");
        List<Type> matches = generated.GetTypes().Where(item => item.Name == typeName && !item.IsNested).ToList();
        if (matches.Count != 1)
        {
            return new List<string> { $"{label}: {matches.Count} generated types named {typeName}" };
        }

        GraphicalUiElement fullyInCode;
        GraphicalUiElement byName;
        try
        {
            ConstructorInfo constructor = matches[0].GetConstructors().First(item => item.GetParameters().All(parameter => parameter.IsOptional));
            object generatedObject = constructor.Invoke(constructor.GetParameters().Select(parameter => parameter.DefaultValue).ToArray());
            fullyInCode = RootVisual(generatedObject);
            byName = BuildByNameWithoutGeneratedClasses(generated, element.Name);
            foreach ((string category, string state) in states)
            {
                // The generated side goes through the generated state property, so its emitted switch is what runs;
                // GraphicalUiElement.ApplyState would apply the loaded StateSave and test nothing generated.
                string? missing = SetGeneratedState(generatedObject, category, state);
                if (missing != null)
                {
                    return new List<string> { $"{label}: {missing}" };
                }
                byName.ApplyState(category, state);
            }
        }
        catch (Exception exception)
        {
            Exception inner = exception is TargetInvocationException { InnerException: not null } ? exception.InnerException! : exception;
            return new List<string> { $"{label}: build throws {inner.GetType().Name} {inner.Message}" };
        }
        fullyInCode.UpdateLayout();
        byName.UpdateLayout();

        List<string> differences = new List<string>();
        CompareTrees(label, byName, fullyInCode, differences, isRoot: true);
        return differences;
    }

    // Sets the generated <Category>State property, declared on the Gum Forms class or the legacy runtime, to the
    // state. Returns why it could not, or null.
    private static string? SetGeneratedState(object generatedObject, string category, string state)
    {
        string propertyName = category + "State";
        PropertyInfo? property = null;
        for (Type? type = generatedObject.GetType(); type != null && property == null; type = type.BaseType)
        {
            property = type.GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        }
        // The property is typed Category? (null until a state is set).
        Type? enumType = property == null ? null : Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
        if (property == null || !property.CanWrite || enumType?.IsEnum != true)
        {
            return $"no generated settable enum property {propertyName}";
        }
        string? member = Enum.GetNames(enumType).FirstOrDefault(item => item == state || item == state.Replace(" ", "_"));
        if (member == null)
        {
            return $"{enumType.Name} has no member for state {state}";
        }
        property.SetValue(generatedObject, Enum.Parse(enumType, member));
        return null;
    }

    private static void CompareTrees(string label, GraphicalUiElement expected, GraphicalUiElement actual, List<string> differences, bool isRoot)
    {
        Dictionary<string, string> expectedValues = SnapshotValues(expected);
        Dictionary<string, string> actualValues = SnapshotValues(actual);
        foreach (string key in expectedValues.Keys.Except(actualValues.Keys).Concat(actualValues.Keys.Except(expectedValues.Keys)).ToList())
        {
            expectedValues.Remove(key);
            actualValues.Remove(key);
        }
        differences.AddRange(FindSnapshotDifferences(label, expectedValues, actualValues,
            isRoot ? expected.Categories.Keys : Array.Empty<string>()));
        List<GraphicalUiElement> expectedChildren = expected.Children.OfType<GraphicalUiElement>().ToList();
        List<GraphicalUiElement> actualChildren = actual.Children.OfType<GraphicalUiElement>().ToList();
        string expectedNames = string.Join(",", expectedChildren.Select(item => item.Name));
        string actualNames = string.Join(",", actualChildren.Select(item => item.Name));
        if (expectedNames != actualNames)
        {
            differences.Add($"{label} children: by-name={expectedNames} generated={actualNames}");
            return;
        }
        for (int i = 0; i < expectedChildren.Count; i++)
        {
            CompareTrees(label + "/" + expectedChildren[i].Name, expectedChildren[i], actualChildren[i], differences, isRoot: false);
        }
    }
}
