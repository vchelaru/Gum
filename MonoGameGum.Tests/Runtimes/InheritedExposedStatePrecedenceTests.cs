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
/// An instance sets a value next to a state it picks through an exposed variable that its component inherits. The value
/// wins, as it does when the component exposes the state itself (#9580).
/// </summary>
public class InheritedExposedStatePrecedenceTests : BaseTestClass
{
    private readonly GumProjectSave _project;

    public InheritedExposedStatePrecedenceTests()
    {
        _project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(_project);
        ObjectFinder.Self.GumProjectSave = _project;
    }

    private ComponentSave AddComponent(string name, string baseType, string? instanceName = null, string? instanceType = null)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        foreach (InstanceSave inherited in _project.Components.FirstOrDefault(item => item.Name == baseType)?.Instances ?? new())
        {
            component.Instances.Add(new InstanceSave { Name = inherited.Name, BaseType = inherited.BaseType, DefinedByBase = true, ParentContainer = component });
        }
        if (instanceName != null)
        {
            component.Instances.Add(new InstanceSave { Name = instanceName, BaseType = instanceType!, ParentContainer = component });
        }
        _project.Components.Add(component);
        return component;
    }

    private static void Expose(ComponentSave component, string name, string type, string exposedAs) =>
        component.DefaultState!.Variables.Add(new VariableSave { Name = name, Type = type, ExposedAsName = exposedAs, SetsValue = false });

    private static void Set(StateSave state, string name, string type, object value) =>
        state.Variables.Add(new VariableSave { Name = name, Type = type, Value = value, SetsValue = true });

    // Icon's Style category has Big, which sets Height to 44. Mid exposes both from its Icon, and Derived and Derived2
    // inherit them.
    private void AddIconAndMids()
    {
        ComponentSave icon = AddComponent("Icon", "Container");
        StateSaveCategory style = new StateSaveCategory { Name = "Style" };
        StateSave big = new StateSave { Name = "Big", ParentContainer = icon };
        Set(big, "Height", "float", 44f);
        style.States.Add(big);
        icon.Categories.Add(style);

        ComponentSave mid = AddComponent("Mid", "Container", "Inner", "Icon");
        Expose(mid, "Inner.StyleState", "Style", "InnerStyle");
        Expose(mid, "Inner.Height", "float", "InnerHeight");
        AddComponent("Derived", "Mid");
        AddComponent("Derived2", "Derived");
    }

    private static float BuiltHeight(ComponentSave card, string path, StateSave? applied = null)
    {
        GraphicalUiElement visual = card.ToGraphicalUiElement();
        if (applied != null)
        {
            visual.ApplyState(applied);
        }
        foreach (string name in path.Split('.'))
        {
            visual = visual.GetGraphicalUiElementByName(name)!;
        }
        return visual.Height;
    }

    [Theory]
    [InlineData("Mid")]
    [InlineData("Derived")]
    [InlineData("Derived2")]
    public void ToGraphicalUiElement_ValueNextToAnExposedStatePick_ShowsTheValue(string type)
    {
        AddIconAndMids();
        ComponentSave card = AddComponent("Card", "Container", "One", type);
        Set(card.DefaultState!, "One.InnerHeight", "float", 5f);
        Set(card.DefaultState!, "One.InnerStyle", "Style", "Big");

        BuiltHeight(card, "One.Inner").ShouldBe(5f);
        card.DefaultState!.GetValueRecursive("One.InnerHeight").ShouldBe(5f);
    }

    [Theory]
    [InlineData("Outer")]
    [InlineData("OuterDerived")]
    public void ToGraphicalUiElement_StateExposedThroughTwoComponents_ShowsTheValue(string type)
    {
        AddIconAndMids();
        ComponentSave outer = AddComponent("Outer", "Container", "Middle", "Derived");
        Expose(outer, "Middle.InnerStyle", "Style", "OuterStyle");
        Expose(outer, "Middle.InnerHeight", "float", "OuterHeight");
        AddComponent("OuterDerived", "Outer");
        ComponentSave card = AddComponent("Card", "Container", "One", type);
        Set(card.DefaultState!, "One.OuterHeight", "float", 5f);
        Set(card.DefaultState!, "One.OuterStyle", "Style", "Big");

        BuiltHeight(card, "One.Middle.Inner").ShouldBe(5f);
    }

    // The derived component exposes the same variables again, under the same names or new ones. The base's names still work.
    [Theory]
    [InlineData("InnerStyle", "InnerHeight", "InnerStyle", "InnerHeight")]
    [InlineData("Look", "Tall", "Look", "Tall")]
    [InlineData("ZLook", "ATall", "InnerStyle", "InnerHeight")]
    [InlineData("ZLook", "ATall", "InnerStyle", "ATall")]
    public void ToGraphicalUiElement_DerivedComponentExposesTheStateAgain_ShowsTheValue(string styleName, string heightName, string pickedAs, string setAs)
    {
        AddIconAndMids();
        ComponentSave renamed = AddComponent("Renamed", "Mid");
        Expose(renamed, "Inner.StyleState", "Style", styleName);
        Expose(renamed, "Inner.Height", "float", heightName);
        ComponentSave card = AddComponent("Card", "Container", "One", "Renamed");
        Set(card.DefaultState!, "One." + setAs, "float", 5f);
        Set(card.DefaultState!, "One." + pickedAs, "Style", "Big");

        BuiltHeight(card, "One.Inner").ShouldBe(5f);
    }

    [Fact]
    public void ApplyState_CategoryStateWithAValueNextToAnInheritedExposedStatePick_ShowsTheValue()
    {
        AddIconAndMids();
        ComponentSave card = AddComponent("Card", "Container", "One", "Derived");
        StateSave on = new StateSave { Name = "On", ParentContainer = card };
        Set(on, "One.InnerHeight", "float", 5f);
        Set(on, "One.InnerStyle", "Style", "Big");
        StateSaveCategory mode = new StateSaveCategory { Name = "Mode" };
        mode.States.Add(on);
        card.Categories.Add(mode);

        BuiltHeight(card, "One.Inner", on).ShouldBe(5f);
    }

    [Fact]
    public void ToGraphicalUiElement_InheritedExposedStatePickAlone_ShowsTheStatesValue()
    {
        AddIconAndMids();
        ComponentSave card = AddComponent("Card", "Container", "One", "Derived");
        Set(card.DefaultState!, "One.InnerStyle", "Style", "Big");

        BuiltHeight(card, "One.Inner").ShouldBe(44f);
    }

    [Fact]
    public void IsState_ExposedNameInheritedFromABase_GivesTheInnerCategory()
    {
        AddIconAndMids();
        ComponentSave card = AddComponent("Card", "Container", "One", "Derived2");
        VariableSave pick = new VariableSave { Name = "One.InnerStyle", Type = "Style" };
        VariableSave height = new VariableSave { Name = "One.InnerHeight", Type = "float" };

        pick.IsState(card, out ElementSave? container, out StateSaveCategory? category).ShouldBeTrue();
        container!.Name.ShouldBe("Icon");
        category!.Name.ShouldBe("Style");
        height.IsState(card).ShouldBeFalse();
    }

    // A nearer exposure of the name decides, even when it is not a state.
    [Fact]
    public void IsState_DerivedComponentExposesAPlainVariableUnderTheBasesName_IsFalse()
    {
        AddIconAndMids();
        ComponentSave renamed = AddComponent("Renamed", "Mid");
        Expose(renamed, "Inner.Width", "float", "InnerStyle");
        ComponentSave card = AddComponent("Card", "Container", "One", "Renamed");

        new VariableSave { Name = "One.InnerStyle" }.IsState(card).ShouldBeFalse();
    }

    // Files edited by hand or merged can loop: a base type that leads back to the component, or a component that holds
    // one derived from itself and exposes the name through it.
    [Fact]
    public void IsState_ComponentsThatLeadBackToThemselves_Ends()
    {
        AddIconAndMids();
        ComponentSave first = AddComponent("First", "Second", "Inner", "Icon");
        ComponentSave second = AddComponent("Second", "First");
        Expose(second, "Inner.StyleState", "Style", "InnerStyle");
        ComponentSave tail = AddComponent("Tail", "First");
        ComponentSave holder = AddComponent("Holder", "Container", "Self", "HolderDerived");
        Expose(holder, "Self.Look", "Style", "Look");
        AddComponent("HolderDerived", "Holder");
        ComponentSave card = AddComponent("Card", "Container", "InLoop", first.Name);
        card.Instances.Add(new InstanceSave { Name = "OnTail", BaseType = tail.Name, ParentContainer = card });
        card.Instances.Add(new InstanceSave { Name = "Holding", BaseType = "HolderDerived", ParentContainer = card });

        new VariableSave { Name = "InLoop.Missing" }.IsState(card).ShouldBeFalse();
        new VariableSave { Name = "OnTail.Missing" }.IsState(card).ShouldBeFalse();
        new VariableSave { Name = "Holding.Look" }.IsState(card).ShouldBeFalse();
    }
}
