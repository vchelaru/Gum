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
/// Generated classes put an instance whose Parent is empty directly in the component, over a parent the component, a base
/// or the default state gives (#9574).
/// </summary>
[Collection(GeneratedFormsConstructionHarness.CollectionName)]
public class GeneratedEmptyParentTests : GeneratedFormsConstructionHarness
{
    public GeneratedEmptyParentTests(SharedBuilds sharedBuilds) : base(sharedBuilds)
    {
    }

    private static void Expose(ComponentSave component, string name, string exposedAs, string? value)
    {
        VariableSave variable = component.DefaultState!.Variables.FirstOrDefault(item => item.Name == name) ?? new VariableSave { Name = name, Type = "string" };
        component.DefaultState.Variables.Remove(variable);
        variable.ExposedAsName = exposedAs;
        variable.Value = value;
        variable.SetsValue = value != null;
        component.DefaultState.Variables.Add(variable);
    }

    private static ComponentSave AddCard(GumProjectSave project, string name, string type, string exposedName, string? parent)
    {
        ComponentSave card = AddComponent(project, "Places/" + name, "Container", ("Front", "Places/" + type));
        if (parent != null)
        {
            SetValue(card, "Front." + exposedName, "string", parent);
        }
        AddCategory(card, "Place",
            ("Out", new (string, string, object)[] { ("Front." + exposedName, "string", "") }),
            ("In", new (string, string, object)[] { ("Front." + exposedName, "string", "Box") }));
        return card;
    }

    // Badge has Icon in Box, and exposes its Parent. Outer holds a Badge and exposes that again.
    private static void AddPlaces(GumProjectSave project)
    {
        ComponentSave badge = AddComponent(project, "Places/Badge", "Container", ("Icon", "Container"));
        foreach (string name in new[] { "Box", "Other", "Last" })
        {
            badge.Instances.Add(new InstanceSave { Name = name, BaseType = "Container", ParentContainer = badge });
        }
        Expose(badge, "Icon.Parent", "IconParent", "Box");
        AddComponent(project, "Places/Derived", "Places/Badge", ("Extra", "Container"));
        ComponentSave outer = AddComponent(project, "Places/Outer", "Container", ("Mid", "Places/Badge"));
        Expose(outer, "Mid.IconParent", "OuterParent", null);

        AddCard(project, "BadgeUnset", "Badge", "IconParent", null);
        AddCard(project, "BadgeEmpty", "Badge", "IconParent", "");
        AddCard(project, "BadgeOther", "Badge", "IconParent", "Other");
        AddCard(project, "DerivedEmpty", "Derived", "IconParent", "");
        AddCard(project, "OuterUnset", "Outer", "OuterParent", null);
        AddCard(project, "OuterEmpty", "Outer", "OuterParent", "");
    }

    private static string PlaceOfIcon(GraphicalUiElement visual)
    {
        GraphicalUiElement front = Child(visual, "Front");
        GraphicalUiElement holder = front.GetGraphicalUiElementByName("Mid") ?? front;
        GraphicalUiElement parent = (GraphicalUiElement)Child(holder, "Icon").Parent!;
        return parent == holder ? "root" : parent.Name!;
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode)]
    [InlineData(OutputLibrary.GumForms, ObjectInstantiationType.FindByName)]
    [InlineData(OutputLibrary.MonoGame, ObjectInstantiationType.FullyInCode)]
    public void GeneratedClass_ExposedParentOnAnInstance_FollowsTheDefaultAndTheStates(OutputLibrary outputLibrary, ObjectInstantiationType instantiationType)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, instantiationType, editProject: AddPlaces);
        LoadProjectForFindByName();
        List<string> places = new List<string>();
        foreach (string name in new[] { "BadgeUnset", "BadgeEmpty", "BadgeOther", "DerivedEmpty", "OuterUnset", "OuterEmpty" })
        {
            Type type = generated.GetTypes().Single(item => item.Name == name + (outputLibrary == OutputLibrary.GumForms ? "" : "Runtime"));
            ConstructorInfo constructor = type.GetConstructors().First(item => item.GetParameters().All(parameter => parameter.IsOptional));
            object card = constructor.Invoke(constructor.GetParameters().Select(parameter => parameter.DefaultValue).ToArray());
            string place = name + " " + PlaceOfIcon(RootVisual(card));
            foreach (string state in new[] { "Out", "In", "Out" })
            {
                SetGeneratedState(card, "Place", state).ShouldBeNull();
                place += " " + PlaceOfIcon(RootVisual(card));
            }
            places.Add(place);
        }

        places.ShouldBe(new[]
        {
            "BadgeUnset Box root Box root",
            "BadgeEmpty root root Box root",
            "BadgeOther Other root Box root",
            "DerivedEmpty root root Box root",
            "OuterUnset Box root Box root",
            "OuterEmpty root root Box root",
        });
    }

    // Mover's state On stores an empty Parent of its own. Where Mover sits is up to the component that holds it.
    [Theory]
    [InlineData(OutputLibrary.GumForms, ObjectInstantiationType.FullyInCode)]
    [InlineData(OutputLibrary.GumForms, ObjectInstantiationType.FindByName)]
    [InlineData(OutputLibrary.MonoGame, ObjectInstantiationType.FullyInCode)]
    public void GeneratedClass_AComponentsOwnEmptyParent_LeavesItWhereItsUserPutsIt(OutputLibrary outputLibrary, ObjectInstantiationType instantiationType)
    {
        Assembly generated = GenerateAndCompile(outputLibrary, instantiationType, editProject: project =>
        {
            ComponentSave mover = AddComponent(project, "Places/Mover", "Container", ("Child", "Container"));
            AddCategory(mover, "Move", ("On", new (string, string, object)[] { ("Parent", "string", ""), ("X", "float", 3f) }));
            ComponentSave card = AddComponent(project, "Places/MoverCard", "Container", ("Front", "Places/Mover"));
            card.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = card });
            SetValue(card, "Front.Parent", "string", "Box");
            AddCategory(card, "Use", ("On", new (string, string, object)[] { ("Front.MoveState", "Move", "On") }));
        });
        LoadProjectForFindByName();
        object card = ConstructWithDefaults(generated, "MoverCard" + (outputLibrary == OutputLibrary.GumForms ? "" : "Runtime"));

        SetGeneratedState(card, "Use", "On").ShouldBeNull();

        GraphicalUiElement front = Child(RootVisual(card), "Front");
        front.X.ShouldBe(3f);
        ((GraphicalUiElement)front.Parent!).Name.ShouldBe("Box");
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void GeneratedClass_EmptyParentOfAnInheritedInstance_MatchesByName(OutputLibrary outputLibrary)
    {
        List<string> differences = CompareElementsWithByName(outputLibrary, project =>
        {
            AddPlaces(project);
            ComponentSave inherits = AddComponent(project, "Places/Inherits", "Places/Badge", ("Extra", "Container"));
            SetValue(inherits, "Icon.Parent", "string", "");
        }, element => element.Name.StartsWith("Places/"));

        differences.ShouldBeEmpty(string.Join("\n", differences));
    }
}
