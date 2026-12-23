using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests.Editing;

/// <summary>
/// In a component that inherits instances, a move puts the instance past the sibling it is asked
/// to pass, or changes nothing and says what to do instead (#9615).
/// </summary>
public class InstanceMoverTests : BaseTestClass
{
    private readonly InstanceMover _mover = new InstanceMover();
    private readonly GumProjectSave _project;

    public InstanceMoverTests()
    {
        _project = new GumProjectSave();
        ObjectFinder.Self.GumProjectSave = _project;
    }

    private ComponentSave Add(string name, ComponentSave? baseComponent, params string[] ownInstances)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseComponent?.Name ?? "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        foreach (InstanceSave inherited in baseComponent?.Instances ?? new List<InstanceSave>())
        {
            component.Instances.Add(new InstanceSave { Name = inherited.Name, BaseType = inherited.BaseType, DefinedByBase = true, ParentContainer = component });
        }
        foreach (string instance in ownInstances)
        {
            component.Instances.Add(new InstanceSave { Name = instance, BaseType = "Container", ParentContainer = component });
        }
        _project.Components.Add(component);
        return component;
    }

    private static void SetParent(ComponentSave component, string name, string? parent) =>
        component.DefaultState!.SetValue(name + ".Parent", parent, "string");

    private static string Siblings(ComponentSave component, string name) =>
        string.Join(" ", component.GetInstance(name)!.GetSiblingsIncludingThis().Select(item => item.Name));

    private static string List(ComponentSave component) => string.Join(" ", component.Instances.Select(item => item.Name));

    private string? Move(ComponentSave component, string name, ReorderPlacement placement, string? anchor = null) =>
        _mover.Move(component.GetInstance(name)!, placement, component.GetInstance(anchor));

    // Page: Box(Label Second) Tail Last. PageDerived takes Label and Second out of Box.
    private (ComponentSave Page, ComponentSave Derived) AddPages()
    {
        ComponentSave page = Add("Page", null, "Box", "Label", "Second", "Tail", "Last");
        SetParent(page, "Label", "Box");
        SetParent(page, "Second", "Box");
        ComponentSave derived = Add("PageDerived", page);
        SetParent(derived, "Label", "");
        SetParent(derived, "Second", "");
        return (page, derived);
    }

    [Theory]
    [InlineData("Label", ReorderPlacement.After, "Second", "Box Tail Last Second Label")]
    [InlineData("Second", ReorderPlacement.Before, "Label", "Box Tail Last Second Label")]
    [InlineData("Tail", ReorderPlacement.After, "Last", "Box Last Tail Label Second")]
    [InlineData("Box", ReorderPlacement.Before, "Label", "Tail Last Box Label Second")]
    [InlineData("Second", ReorderPlacement.After, "Last", "Box Tail Last Second Label")]
    [InlineData("Box", ReorderPlacement.ToEnd, null, "Tail Last Box Label Second")]
    [InlineData("Second", ReorderPlacement.ToStart, null, "Box Tail Last Second Label")]
    public void Move_WhereTheListDecidesTheOrder_PutsTheInstanceThere(string name, ReorderPlacement placement, string? anchor, string expected)
    {
        (_, ComponentSave derived) = AddPages();
        Siblings(derived, "Label").ShouldBe("Box Tail Last Label Second");

        Move(derived, name, placement, anchor).ShouldBeNull();

        Siblings(derived, "Label").ShouldBe(expected);
    }

    [Theory]
    [InlineData("Label", ReorderPlacement.Before, "Last", "\"Label\" cannot be moved behind \"Last\"")]
    [InlineData("Last", ReorderPlacement.After, "Label", "\"Last\" cannot be moved in front of \"Label\"")]
    [InlineData("Last", ReorderPlacement.ToEnd, null, "\"Last\" cannot be moved in front of \"Label\"")]
    [InlineData("Label", ReorderPlacement.ToStart, null, "\"Label\" cannot be moved behind \"Last\"")]
    public void Move_PastWhereTheListReaches_ChangesNothing_AndTheAdviceMakesItWork(
        string name, ReorderPlacement placement, string? anchor, string expectedStart)
    {
        (ComponentSave page, ComponentSave derived) = AddPages();
        string listBefore = List(derived);

        Move(derived, name, placement, anchor).ShouldBe(
            expectedStart + " in \"PageDerived\". \"PageDerived\" sets \"Label\"'s Parent, which draws it in front of the instances already there. "
            + "To order them, clear \"Label\"'s Parent in \"Page\".");
        List(derived).ShouldBe(listBefore);

        SetParent(page, "Label", null);
        Move(derived, "Label", ReorderPlacement.Before, "Last").ShouldBeNull();
        Siblings(derived, "Label").ShouldBe("Box Tail Label Last Second");
    }

    [Fact]
    public void Move_UnderTheParentAnInheritedInstanceMovedTo_IsRefused_AndTheAdviceMakesItWork()
    {
        ComponentSave page = Add("Page", null, "Host", "Label", "Inside");
        SetParent(page, "Inside", "Host");
        ComponentSave derived = Add("PageDerived", page);
        SetParent(derived, "Label", "Host");

        Move(derived, "Label", ReorderPlacement.Before, "Inside")!
            .ShouldEndWith("To order them, set \"Label\"'s Parent to \"Host\" in \"Page\".");

        SetParent(page, "Label", "Host");
        Move(derived, "Label", ReorderPlacement.After, "Inside").ShouldBeNull();
        Siblings(derived, "Label").ShouldBe("Inside Label");
    }

    [Fact]
    public void Move_OfAnInstanceTheDerivedComponentAdds_PastAnInheritedOne_IsRefused_AndSaysToAddItToTheBase()
    {
        ComponentSave page = Add("Page", null, "Host", "Label", "Inside");
        SetParent(page, "Inside", "Host");
        ComponentSave derived = Add("PageDerived", page, "Own");
        SetParent(derived, "Label", "Host");
        SetParent(derived, "Own", "Host");

        Move(derived, "Own", ReorderPlacement.Before, "Label").ShouldBeNull();
        Siblings(derived, "Own").ShouldBe("Inside Own Label");
        Move(derived, "Own", ReorderPlacement.Before, "Inside")!
            .ShouldEndWith("To order them, add \"Own\" to \"Page\" instead.");
    }

    [Fact]
    public void Move_BetweenDifferentPartsOfTheParent_IsRefused_AndNamesBothParents()
    {
        ComponentSave holder = Add("Holder", null, "Other");
        ComponentSave page = Add("Page", null, "Host", "Label", "Inside");
        page.GetInstance("Host")!.BaseType = holder.Name;
        SetParent(page, "Inside", "Host.Other");
        ComponentSave derived = Add("PageDerived", page);
        derived.GetInstance("Host")!.BaseType = holder.Name;
        SetParent(derived, "Label", "Host");
        Siblings(derived, "Label").ShouldBe("Inside Label");

        Move(derived, "Label", ReorderPlacement.Before, "Inside").ShouldBe(
            "\"Label\" cannot be moved behind \"Inside\" in \"PageDerived\". Their Parents are \"Host\" and \"Host.Other\", "
            + "and only instances with the same Parent can be ordered.");
    }

    [Fact]
    public void Move_OfAnOwnInstancePastAnInheritedOne_WhenNoInheritedInstanceMoves_IsRefusedInTheSameParent_AndWorksAtTheRoot()
    {
        ComponentSave page = Add("Page", null, "Box", "Label", "Tail");
        SetParent(page, "Label", "Box");
        ComponentSave derived = Add("PageDerived", page, "Own", "Free");
        SetParent(derived, "Own", "Box");

        Move(derived, "Own", ReorderPlacement.Before, "Label").ShouldBe(
            "\"Own\" cannot be moved behind \"Label\" in \"PageDerived\". \"PageDerived\" sets \"Own\"'s Parent, which draws it in front of "
            + "the instances already there. To order them, add \"Own\" to \"Page\" instead.");
        List(derived).ShouldBe("Box Label Tail Own Free");
        Move(derived, "Free", ReorderPlacement.Before, "Tail").ShouldBeNull();
        List(derived).ShouldBe("Box Label Free Tail Own");
        Move(derived, "Tail", ReorderPlacement.ToEnd).ShouldBeNull();
        List(derived).ShouldBe("Box Label Free Own Tail");
    }

    [Fact]
    public void Move_InAnElementThatInheritsNone_ChangesTheListAsAsked()
    {
        ComponentSave holder = Add("Holder", null, "Other");
        ComponentSave page = Add("Page", null, "Host", "InOther", "InHost", "Tail");
        page.GetInstance("Host")!.BaseType = holder.Name;
        SetParent(page, "InOther", "Host.Other");
        SetParent(page, "InHost", "Host");

        Move(page, "InHost", ReorderPlacement.Before, "InOther").ShouldBeNull();
        List(page).ShouldBe("Host InHost InOther Tail");
        Move(page, "Host", ReorderPlacement.ToEnd).ShouldBeNull();
        List(page).ShouldBe("InHost InOther Tail Host");
    }
}
