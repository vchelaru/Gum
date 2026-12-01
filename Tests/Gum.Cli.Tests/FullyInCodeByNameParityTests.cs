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
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class FullyInCodeByNameParityTests : GeneratedFormsConstructionHarness
{
    public FullyInCodeByNameParityTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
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
}
