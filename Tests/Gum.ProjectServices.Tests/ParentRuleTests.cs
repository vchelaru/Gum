using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>A parent is checked against the values the instances in the component end up with (#9563).</summary>
public class ParentRuleTests : BaseTestClass
{
    private readonly ComponentSave _badge;
    private readonly ComponentSave _page;

    // Badge has the Sprite Icon, the Texts container for Text, and Box and Inner for anything. Outer has a Badge named
    // Mid, and Page has the Badge "Front" and the Outer "Deep".
    public ParentRuleTests()
    {
        ObjectFinder.Self.GumProjectSave = Project;
        _badge = AddComponent("Badge", ("Icon", "Sprite"), ("Texts", "Container"), ("Box", "Container"), ("Inner", "Container"));
        Set(_badge.DefaultState!, "Texts.ContainedType", "Text");
        Expose(_badge, "Icon.Parent", "IconParent");
        Expose(_badge, "Texts.ContainedType", "TextsType");
        Expose(_badge, "Box.ContainedType", "BoxType");
        Expose(_badge, "Box.Parent", "BoxParent");
        AddCategory(_badge, "Kind", ("Sprites", "Texts.ContainedType", "Sprite"), ("TextBox", "Box.ContainedType", "Text"), ("BoxInIcon", "Box.Parent", "Icon"));

        ComponentSave outer = AddComponent("Outer", ("Mid", "Badge"));
        Expose(outer, "Mid.IconParent", "DeepIconParent");
        Expose(outer, "Mid.TextsType", "DeepTextsType");
        Expose(outer, "Mid.KindState", "DeepKind");

        _page = AddComponent("Page", ("Front", "Badge"), ("Deep", "Outer"));
        AddCategory(_page, "Size", ("Big", "Front.TextsType", "Sprite"));
    }

    [Theory]
    [InlineData("Front.IconParent", "Texts", null, null, "Text")]
    [InlineData("Front.IconParent", "Texts", "Front.TextsType", "Sprite", null)]
    [InlineData("Front.IconParent", "Box", null, null, null)]
    [InlineData("Front.IconParent", "Box", "Front.BoxType", "Text", "Text")]
    [InlineData("Front.IconParent", "Texts", "Front.KindState", "Sprites", null)]
    [InlineData("Front.IconParent", "Box", "Front.KindState", "TextBox", "Text")]
    [InlineData("Deep.DeepIconParent", "Texts", null, null, "Text")]
    [InlineData("Deep.DeepIconParent", "Texts", "Deep.DeepTextsType", "Sprite", null)]
    [InlineData("Deep.DeepIconParent", "Texts", "Deep.DeepKind", "Sprites", null)]
    [InlineData("Deep.DeepIconParent", "Box", "Deep.DeepKind", "TextBox", "Text")]
    public void GetWhyCannotContain_ReadsTheTypeTheInstanceEndsUpWith(string parentVariable, string parent, string? setVariable, string? value, string? restriction)
    {
        if (setVariable != null)
        {
            Set(_page.DefaultState!, setVariable, value!);
        }

        string? whyNot = GetWhyNot(_page.DefaultState!, parentVariable, parent);

        ShouldBeRestrictedTo(whyNot, restriction);
    }

    [Fact]
    public void GetWhyCannotContain_AnExplicitValueBeatsASelectedState()
    {
        Set(_page.DefaultState!, "Front.TextsType", "Sprite");
        Set(_page.DefaultState!, "Front.KindState", "TextBox");

        GetWhyNot(_page.DefaultState!, "Front.IconParent", "Texts").ShouldBeNull();
        ShouldBeRestrictedTo(GetWhyNot(_page.DefaultState!, "Front.IconParent", "Box"), "Text");
    }

    [Fact]
    public void GetWhyCannotContain_ReadsTheEditedState()
    {
        ShouldBeRestrictedTo(GetWhyNot(_page.DefaultState!, "Front.IconParent", "Texts"), "Text");
        GetWhyNot(_page.Categories.Single().States.Single(), "Front.IconParent", "Texts").ShouldBeNull();
    }

    [Fact]
    public void GetWhyCannotContain_ReadsAnInheritedExposure()
    {
        ComponentSave derived = AddComponent("Derived", ("Icon", "Sprite"), ("Texts", "Container"));
        derived.BaseType = "Badge";
        _page.Instances.Add(new InstanceSave { Name = "Last", BaseType = "Derived", ParentContainer = _page });

        ShouldBeRestrictedTo(GetWhyNot(_page.DefaultState!, "Last.IconParent", "Texts"), "Text");
        Set(_page.DefaultState!, "Last.TextsType", "Sprite");
        GetWhyNot(_page.DefaultState!, "Last.IconParent", "Texts").ShouldBeNull();
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData("Front.BoxParent", "Icon", true)]
    [InlineData("Front.KindState", "BoxInIcon", true)]
    public void GetLoop_ReadsTheParentsTheInstanceEndsUpWith(string? setVariable, string? value, bool loops)
    {
        if (setVariable != null)
        {
            Set(_page.DefaultState!, setVariable, value!);
        }
        InstanceSave front = _page.GetInstance("Front")!;
        ParentRule rule = new ParentRule();

        List<string>? loop = rule.GetLoop(rule.FindExposed("IconParent", front)!, front, _page.DefaultState!, "Box");

        loop.ShouldBe(loops ? new List<string> { "Icon", "Box", "Icon" } : null);
    }

    // An ordinary Parent with a path into a component reads that component's instance the same way.
    [Theory]
    [InlineData(null, null, "Text")]
    [InlineData("Front.TextsType", "Sprite", null)]
    [InlineData("Front.KindState", "Sprites", null)]
    public void ContainedTypeRule_ReadsTheTypeASlotEndsUpWith(string? setVariable, string? value, string? restriction)
    {
        if (setVariable != null)
        {
            Set(_page.DefaultState!, setVariable, value!);
        }

        ShouldBeRestrictedTo(new ContainedTypeRule().GetWhyCannotContain(_page, _page.DefaultState!, "Front.Texts", "Picture", "Sprite"), restriction);
    }

    private string? GetWhyNot(StateSave state, string parentVariable, string parent)
    {
        InstanceSave instance = _page.GetInstance(VariableSave.GetSourceObject(parentVariable)!)!;
        ParentRule rule = new ParentRule();
        return rule.GetWhyCannotContain(instance, VariableSave.GetRootName(parentVariable), state, parent);
    }

    private static void ShouldBeRestrictedTo(string? whyNot, string? restriction)
    {
        if (restriction == null)
        {
            whyNot.ShouldBeNull();
        }
        else
        {
            whyNot.ShouldNotBeNull().ShouldContain($"type restriction of {restriction} ");
        }
    }

    private ComponentSave AddComponent(string name, params (string Name, string Type)[] instances)
    {
        ComponentSave component = new ComponentSave { Name = name };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        foreach ((string instanceName, string type) in instances)
        {
            component.Instances.Add(new InstanceSave { Name = instanceName, BaseType = type, ParentContainer = component });
        }
        Project.Components.Add(component);
        return component;
    }

    private static void AddCategory(ComponentSave component, string name, params (string State, string Variable, string Value)[] states)
    {
        StateSaveCategory category = new StateSaveCategory { Name = name };
        foreach ((string stateName, string variable, string value) in states)
        {
            StateSave state = new StateSave { Name = stateName, ParentContainer = component };
            Set(state, variable, value);
            category.States.Add(state);
        }
        component.Categories.Add(category);
    }

    private static void Set(StateSave state, string variable, string value)
    {
        VariableSave? existing = state.GetVariableSave(variable);
        if (existing == null)
        {
            existing = new VariableSave { Name = variable, Type = "string" };
            state.Variables.Add(existing);
        }
        existing.Value = value;
        existing.SetsValue = true;
    }

    private static void Expose(ComponentSave component, string variable, string exposedName)
    {
        VariableSave? existing = component.DefaultState!.GetVariableSave(variable);
        if (existing == null)
        {
            existing = new VariableSave { Name = variable, Type = "string", SetsValue = false };
            component.DefaultState!.Variables.Add(existing);
        }
        existing.ExposedAsName = exposedName;
    }
}
