using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// An empty Parent puts an instance directly in the element that contains it, over a parent set below it. A null Parent
/// sets nothing (#9574).
/// </summary>
public class EmptyParentTests : BaseTestClass
{
    private readonly GumProjectSave _project;

    public EmptyParentTests()
    {
        _project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(_project);
        ObjectFinder.Self.GumProjectSave = _project;

        // Badge has Icon in Box. Derived inherits from it, and Outer holds one and exposes its exposed Parent again.
        ComponentSave badge = AddComponent("Badge", "Container", ("Icon", "Sprite"), ("Box", "Container"), ("Last", "Container"));
        badge.DefaultState!.Variables.Add(new VariableSave
        {
            Name = "Icon.Parent", Type = "string", Value = "Box", SetsValue = true, ExposedAsName = "IconParent"
        });
        AddComponent("Derived", "Badge");
        ComponentSave outer = AddComponent("Outer", "Container", ("Mid", "Badge"));
        outer.DefaultState!.Variables.Add(new VariableSave { Name = "Mid.IconParent", Type = "string", ExposedAsName = "OuterParent" });
    }

    private ComponentSave AddComponent(string name, string baseType, params (string Name, string Type)[] instances)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        foreach (InstanceSave inherited in _project.Components.FirstOrDefault(item => item.Name == baseType)?.Instances ?? new())
        {
            component.Instances.Add(new InstanceSave { Name = inherited.Name, BaseType = inherited.BaseType, DefinedByBase = true, ParentContainer = component });
        }
        foreach ((string instanceName, string type) in instances)
        {
            component.Instances.Add(new InstanceSave { Name = instanceName, BaseType = type, ParentContainer = component });
        }
        _project.Components.Add(component);
        return component;
    }

    private static StateSave AddState(ElementSave element, string name, string variable, object? value)
    {
        StateSaveCategory? category = element.Categories.FirstOrDefault();
        if (category == null)
        {
            category = new StateSaveCategory { Name = "Place" };
            element.Categories.Add(category);
        }
        StateSave state = new StateSave { Name = name, ParentContainer = element };
        SetParent(state, variable, value);
        category.States.Add(state);
        return state;
    }

    private static void SetParent(StateSave state, string variable, object? value) =>
        state.Variables.Add(new VariableSave { Name = variable, Type = "string", Value = value, SetsValue = true });

    // "Holder: its children in order", so the place is checked and not only the parent.
    private static string PlaceOfIcon(GraphicalUiElement holder)
    {
        GraphicalUiElement icon = holder.GetGraphicalUiElementByName("Icon")!;
        GraphicalUiElement parent = icon.Parent!;
        string children = string.Join(",", parent.Children.Select(child => child.Name));
        return (parent == holder ? "root" : parent.Name) + ":" + children;
    }

    private static GraphicalUiElement HolderIn(GraphicalUiElement card, string type)
    {
        GraphicalUiElement front = card.GetGraphicalUiElementByName("Front")!;
        return type == "Outer" ? front.GetGraphicalUiElementByName("Mid")! : front;
    }

    [Theory]
    [InlineData("Badge", "IconParent", "", "root:Box,Last,Icon")]
    [InlineData("Derived", "IconParent", "", "root:Box,Last,Icon")]
    [InlineData("Outer", "OuterParent", "", "root:Box,Last,Icon")]
    [InlineData("Badge", "IconParent", null, "Box:Icon")]
    [InlineData("Outer", "OuterParent", null, "Box:Icon")]
    public void ExposedParent_SetOnAnInstance_EmptyLeavesTheComponentsParentAndNullDoesNot(
        string type, string exposedName, string? value, string expected)
    {
        ComponentSave card = AddComponent("Card", "Container", ("Front", type));
        SetParent(card.DefaultState!, "Front." + exposedName, value);

        PlaceOfIcon(HolderIn(card.ToGraphicalUiElement(), type)).ShouldBe(expected);
    }

    [Theory]
    [InlineData("", "root:Box,Last,Icon")]
    [InlineData(null, "Box:Icon")]
    public void Parent_OfAnInheritedInstance_EmptyLeavesTheBasesParentAndNullDoesNot(string? value, string expected)
    {
        ComponentSave card = AddComponent("Card", "Badge");
        SetParent(card.DefaultState!, "Icon.Parent", value);

        PlaceOfIcon(card.ToGraphicalUiElement()).ShouldBe(expected);
    }

    // An element does not decide where the one that holds it puts it.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OwnEmptyParent_InAnElementsState_LeavesItWhereItsUserPutsIt(bool interpolates)
    {
        ComponentSave badge = _project.Components.Single(item => item.Name == "Badge");
        StateSave on = AddState(badge, "On", "Parent", "");
        StateSave off = AddState(badge, "Off", "Parent", "");
        ComponentSave card = AddComponent("Card", "Container", ("Front", "Badge"), ("Holder", "Container"));
        SetParent(card.DefaultState!, "Front.Parent", "Holder");
        AddState(card, "Use", "Front.PlaceState", "On");
        GraphicalUiElement visual = card.ToGraphicalUiElement();
        GraphicalUiElement front = visual.GetGraphicalUiElementByName("Front")!;

        if (interpolates)
        {
            front.InterpolateBetween(on, off, 0.5f);
        }
        else
        {
            visual.ApplyState("Place", "Use");
        }

        front.Parent!.Name.ShouldBe("Holder");
    }

    // The default slot is only where the tool puts an instance added to a component's instance. The component's own
    // instances with no Parent are next to it, so an empty Parent goes there too.
    [Fact]
    public void EmptyParent_InAComponentWithADefaultSlot_IsWhereAnUnsetParentIs()
    {
        _project.Components.Single(item => item.Name == "Badge").DefaultState!.Variables.Add(
            new VariableSave { Name = "DefaultChildContainer", Type = "string", Value = "Box", SetsValue = true });
        ComponentSave card = AddComponent("Card", "Container", ("Front", "Badge"));
        SetParent(card.DefaultState!, "Front.IconParent", "");

        GraphicalUiElement front = HolderIn(card.ToGraphicalUiElement(), "Badge");

        front.GetGraphicalUiElementByName("Last")!.Parent.ShouldBe(front);
        front.GetGraphicalUiElementByName("Icon")!.Parent.ShouldBe(front);
    }

    [Theory]
    [InlineData("Badge", "IconParent")]
    [InlineData("Outer", "OuterParent")]
    public void ExposedParent_EmptyInACategoryState_FollowsTheStatesBackAndForth(string type, string exposedName)
    {
        ComponentSave card = AddComponent("Card", "Container", ("Front", type));
        SetParent(card.DefaultState!, "Front." + exposedName, "Box");
        AddState(card, "Out", "Front." + exposedName, "");
        AddState(card, "In", "Front." + exposedName, "Box");
        GraphicalUiElement visual = card.ToGraphicalUiElement();

        string[] places = new[] { "Out", "In", "Out", "Out", "In" }.Select(state =>
        {
            visual.ApplyState("Place", state);
            return PlaceOfIcon(HolderIn(visual, type));
        }).ToArray();

        places.ShouldBe(new[] { "root:Box,Last,Icon", "Box:Icon", "root:Box,Last,Icon", "root:Box,Last,Icon", "Box:Icon" });
    }

    [Fact]
    public void Parent_EmptyInAScreensCategoryState_PutsTheInstanceInTheScreen()
    {
        ScreenSave screen = new ScreenSave { Name = "Screen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Icon", BaseType = "Sprite", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = screen });
        SetParent(screen.DefaultState!, "Icon.Parent", "Box");
        AddState(screen, "Out", "Icon.Parent", "");
        AddState(screen, "In", "Icon.Parent", "Box");
        _project.Screens.Add(screen);
        GraphicalUiElement visual = screen.ToGraphicalUiElement();

        visual.ApplyState("Place", "Out");
        PlaceOfIcon(visual).ShouldBe("root:Box,Icon");
        visual.ApplyState("Place", "In");
        PlaceOfIcon(visual).ShouldBe("Box:Icon");
    }

    // Box goes into Icon in the same state that takes Icon out of Box, listed first, so it waits for Icon to leave.
    [Fact]
    public void EmptyParent_InAStateThatSwapsParentAndChild_LetsTheParentGoInside()
    {
        ComponentSave badge = _project.Components.Single(item => item.Name == "Badge");
        badge.Instances.Reverse();
        StateSave swapped = AddState(badge, "Swapped", "Box.Parent", "Icon");
        SetParent(swapped, "Icon.Parent", "");
        GraphicalUiElement visual = badge.ToGraphicalUiElement();

        visual.ApplyState("Place", "Swapped");

        PlaceOfIcon(visual).ShouldBe("root:Last,Icon");
        visual.GetGraphicalUiElementByName("Box")!.Parent!.Name.ShouldBe("Icon");
    }
}
