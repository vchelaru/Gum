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

/// <summary>
/// Generated classes of a component that sets a value next to a state it picks through an exposed variable that the
/// instance's component inherits. The value wins (#9580).
/// </summary>
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class GeneratedInheritedExposedStateTests : GeneratedFormsConstructionHarness
{
    private static readonly string[] CardNames = { "CardMid", "CardDerived", "CardDerived2", "CardOuter", "CardRenamed" };

    public GeneratedInheritedExposedStateTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    private static void Expose(ComponentSave component, string name, string type, string exposedAs) =>
        component.DefaultState!.Variables.Add(new VariableSave { Name = name, Type = type, ExposedAsName = exposedAs, SetsValue = false });

    private static void AddCard(GumProjectSave project, string name, string type, string height, string style)
    {
        ComponentSave card = AddComponent(project, "Picks/" + name, "Container", ("One", "Picks/" + type));
        SetValue(card, "One." + height, "float", 5f);
        SetValue(card, "One." + style, "Style", "Big");
        AddCategory(card, "Mode", ("On", new (string, string, object)[] { ("One." + height, "float", 6f), ("One." + style, "Style", "Big") }));
    }

    // Icon's Big sets Height to 44. Mid exposes the pick and the height of its Icon, and the others inherit or expose those.
    private static void AddPicks(GumProjectSave project)
    {
        ComponentSave icon = AddComponent(project, "Picks/Icon", "Container", ("Child", "Container"));
        AddCategory(icon, "Style", ("Big", new (string, string, object)[] { ("Height", "float", 44f) }));
        ComponentSave mid = AddComponent(project, "Picks/Mid", "Container", ("Inner", "Picks/Icon"));
        Expose(mid, "Inner.StyleState", "Style", "InnerStyle");
        Expose(mid, "Inner.Height", "float", "InnerHeight");
        AddComponent(project, "Picks/Derived", "Picks/Mid", ("Extra", "Container"));
        AddComponent(project, "Picks/Derived2", "Picks/Derived", ("Extra2", "Container"));
        ComponentSave renamed = AddComponent(project, "Picks/Renamed", "Picks/Mid", ("Extra", "Container"));
        Expose(renamed, "Inner.Height", "float", "ATall");
        ComponentSave outer = AddComponent(project, "Picks/Outer", "Container", ("Middle", "Picks/Derived"));
        Expose(outer, "Middle.InnerStyle", "Style", "OuterStyle");
        Expose(outer, "Middle.InnerHeight", "float", "OuterHeight");
        AddComponent(project, "Picks/OuterDerived", "Picks/Outer", ("Extra", "Container"));

        AddCard(project, "CardMid", "Mid", "InnerHeight", "InnerStyle");
        AddCard(project, "CardDerived", "Derived", "InnerHeight", "InnerStyle");
        AddCard(project, "CardDerived2", "Derived2", "InnerHeight", "InnerStyle");
        AddCard(project, "CardOuter", "OuterDerived", "OuterHeight", "OuterStyle");
        AddCard(project, "CardRenamed", "Renamed", "ATall", "InnerStyle");
    }

    private static float InnerHeight(GraphicalUiElement visual)
    {
        GraphicalUiElement one = visual.GetGraphicalUiElementByName("One")!;
        GraphicalUiElement holder = one.GetGraphicalUiElementByName("Middle") ?? one;
        return holder.GetGraphicalUiElementByName("Inner")!.Height;
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode)]
    [InlineData(OutputLibrary.GumForms, ObjectInstantiationType.FindByName)]
    [InlineData(OutputLibrary.MonoGame, ObjectInstantiationType.FullyInCode)]
    public void GeneratedClass_ValueNextToAnInheritedExposedStatePick_ShowsTheValue(OutputLibrary outputLibrary, ObjectInstantiationType instantiationType)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, instantiationType, editProject: AddPicks);
        LoadProjectForFindByName();
        List<string> heights = new List<string>();
        foreach (string name in CardNames)
        {
            Type type = generated.GetTypes().Single(item => item.Name == name + (outputLibrary == OutputLibrary.GumForms ? "" : "Runtime"));
            ConstructorInfo constructor = type.GetConstructors().First(item => item.GetParameters().All(parameter => parameter.IsOptional));
            object card = constructor.Invoke(constructor.GetParameters().Select(parameter => parameter.DefaultValue).ToArray());
            float atDefault = InnerHeight(RootVisual(card));
            SetGeneratedState(card, "Mode", "On").ShouldBeNull();
            heights.Add($"{name} {atDefault} {InnerHeight(RootVisual(card))}");
        }

        heights.ShouldBe(CardNames.Select(name => $"{name} 5 6"));
    }

    // The category state picks one of the component's own states, which sets the same variable of the instance.
    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void GeneratedClass_InstanceValueNextToAPickOfTheComponentsOwnState_MatchesByName(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            ComponentSave card = AddComponent(project, "Picks/OwnPick", "Container", ("Arm", "Container"));
            AddCategory(card, "Look", ("Big", new (string, string, object)[] { ("Arm.Height", "float", 44f) }));
            AddCategory(card, "Mode", ("On", new (string, string, object)[] { ("Arm.Height", "float", 6f), ("LookState", "Look", "Big") }));
        }, element => element.Name == "Picks/OwnPick");

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }
}
