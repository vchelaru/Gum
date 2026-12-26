using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.Services;
using Gum.ToolStates;
using Moq;
using Moq.AutoMock;
using Shouldly;

namespace Gum.Presentation.Tests.Logic;

/// <summary>
/// A copy in the same element has the source's values in every state (#9912). Card has Panel, which holds Label, and the
/// categories Size (Small, Big) and Look (Big).
/// </summary>
public class CopyPasteCategoryStateValuesTests : BaseTestClass
{
    private readonly ComponentSave _card;
    private readonly StateSave _default;
    private readonly StateSave _small;
    private readonly StateSave _big;
    private readonly StateSave _lookBig;
    private readonly Mock<ISelectedState> _selectedState;
    private readonly CopyPasteLogic _copyPasteLogic;

    public CopyPasteCategoryStateValuesTests()
    {
        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
        _card = AddComponent("Card");
        _default = _card.DefaultState!;
        InstanceSave panel = AddInstance("Panel");
        AddInstance("Label");
        _default.SetValue("Label.Parent", "Panel", "string");
        _default.SetValue("Panel.Width", 200f, "float");
        // Before Size, so a state found by name alone would be this one.
        _lookBig = AddState("Look", "Big");
        _lookBig.SetValue("Panel.Height", 7f, "float");
        _small = AddState("Size", "Small");
        _small.SetValue("Panel.Width", 100f, "float");
        _small.SetValue("Label.X", 1f, "float");
        _big = AddState("Size", "Big");
        _big.SetValue("Panel.Width", 400f, "float");
        _big.SetValue("Label.X", 4f, "float");

        AutoMocker mocker = new AutoMocker();
        _selectedState = mocker.GetMock<ISelectedState>();
        _selectedState.Setup(x => x.SelectedElement).Returns(_card);
        _selectedState.Setup(x => x.SelectedInstances).Returns(new List<InstanceSave> { panel });
        _selectedState.Setup(x => x.SelectedInstance).Returns(panel);
        _selectedState.Setup(x => x.SelectedStateSave).Returns(_default);
        // A mocked manager would refuse every paste as circular.
        mocker.Use<ICircularReferenceManager>(new CircularReferenceManager(ObjectFinder.Self));
        mocker.Use(new Lazy<IElementTreeRoots>(() => mocker.GetMock<IElementTreeRoots>().Object));
        _copyPasteLogic = mocker.CreateInstance<CopyPasteLogic>();
    }

    [Fact]
    public void Duplicate_WithDefaultSelected_KeepsTheValuesOfEveryState()
    {
        _copyPasteLogic.OnDuplicate(CopyType.InstanceOrElement);

        ShouldHaveEveryValueOfPanel();
    }

    [Fact]
    public void Duplicate_WithACategoryStateSelected_KeepsTheValuesOfTheOtherStatesToo()
    {
        SelectBig();

        _copyPasteLogic.OnDuplicate(CopyType.InstanceOrElement);

        ShouldHaveEveryValueOfPanel();
    }

    [Fact]
    public void Paste_AfterAStateWasRemoved_DropsItsValues()
    {
        _copyPasteLogic.OnCopy(CopyType.InstanceOrElement);
        _card.Categories.Single(item => item.Name == "Look").States.Clear();

        _copyPasteLogic.OnPaste(CopyType.InstanceOrElement);

        _default.GetValue("Panel1.Height").ShouldBeNull();
        _big.GetValue("Panel1.Height").ShouldBeNull();
        _big.GetValue("Panel1.Width").ShouldBe(400f);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Paste_IntoAnotherElement_TakesOnlyTheDefaultValues(bool isBigSelected)
    {
        // Same names, but these are the states of another element.
        ComponentSave other = AddComponent("Other");
        StateSave otherBig = AddState("Size", "Big", other);
        if (isBigSelected)
        {
            SelectBig();
        }
        _copyPasteLogic.OnCopy(CopyType.InstanceOrElement);
        _selectedState.Setup(x => x.SelectedElement).Returns(other);
        _selectedState.Setup(x => x.SelectedInstances).Returns(new List<InstanceSave>());
        _selectedState.Setup(x => x.SelectedInstance).Returns((InstanceSave?)null);

        _copyPasteLogic.OnPaste(CopyType.InstanceOrElement);

        other.Instances.Select(item => item.Name).ShouldBe(new[] { "Panel", "Label" });
        other.DefaultState!.GetValue("Panel.Width").ShouldBe(200f);
        other.DefaultState.GetValue("Panel.Height").ShouldBeNull();
        otherBig.Variables.ShouldBeEmpty();
    }

    [Fact]
    public void Paste_IntoAnotherElement_WithACategoryStateNamedDefaultSelected_TakesOnlyTheDefaultValues()
    {
        SelectStateNamedDefault();
        ComponentSave other = AddComponent("Other");
        _copyPasteLogic.OnCopy(CopyType.InstanceOrElement);
        _selectedState.Setup(x => x.SelectedElement).Returns(other);
        _selectedState.Setup(x => x.SelectedInstances).Returns(new List<InstanceSave>());
        _selectedState.Setup(x => x.SelectedInstance).Returns((InstanceSave?)null);

        _copyPasteLogic.OnPaste(CopyType.InstanceOrElement);

        other.DefaultState!.GetValue("Panel.Width").ShouldBe(200f);
        other.DefaultState.GetValue("Panel.Rotation").ShouldBeNull();
    }

    [Fact]
    public void Duplicate_WithACategoryStateNamedDefaultSelected_KeepsItsValuesInThatState()
    {
        StateSave named = SelectStateNamedDefault();

        _copyPasteLogic.OnDuplicate(CopyType.InstanceOrElement);

        named.GetValue("Panel1.Rotation").ShouldBe(45f);
        _default.GetValue("Panel1.Rotation").ShouldBeNull();
        ShouldHaveEveryValueOfPanel();
    }

    [Fact]
    public void Paste_AfterTheSelectedStateNamedDefaultWasRemoved_DropsItsValues()
    {
        SelectStateNamedDefault();
        _copyPasteLogic.OnCopy(CopyType.InstanceOrElement);
        _card.Categories.Single(item => item.Name == "One").States.Clear();

        _copyPasteLogic.OnPaste(CopyType.InstanceOrElement);

        _default.GetValue("Panel1.Rotation").ShouldBeNull();
        _default.GetValue("Panel1.Width").ShouldBe(200f);
        _default.GetValue("Label1.Parent").ShouldBe("Panel1");
    }

    [Fact]
    public void Duplicate_OfAnInheritedInstance_PutsTheBaseValuesInTheDefaultState()
    {
        ComponentSave baseCard = AddComponent("BaseCard");
        baseCard.DefaultState!.Name = "Big";
        baseCard.DefaultState.SetValue("Panel.Rotation", 30f, "float");
        _card.BaseType = "BaseCard";

        _copyPasteLogic.OnDuplicate(CopyType.InstanceOrElement);

        _default.GetValue("Panel1.Rotation").ShouldBe(30f);
        _lookBig.GetValue("Panel1.Rotation").ShouldBeNull();
    }

    private StateSave SelectStateNamedDefault()
    {
        StateSave state = AddState("One", "Default");
        state.SetValue("Panel.Rotation", 45f, "float");
        _selectedState.Setup(x => x.SelectedStateSave).Returns(state);
        _selectedState.Setup(x => x.SelectedStateCategorySave).Returns(_card.Categories.Single(item => item.Name == "One"));
        return state;
    }

    private void ShouldHaveEveryValueOfPanel()
    {
        _card.Instances.Select(item => item.Name).ShouldBe(new[] { "Panel", "Label", "Panel1", "Label1" }, ignoreOrder: true);
        _default.GetValue("Panel1.Width").ShouldBe(200f);
        _default.GetValue("Panel1.Height").ShouldBeNull();
        _default.GetValue("Label1.Parent").ShouldBe("Panel1");
        _small.GetValue("Panel1.Width").ShouldBe(100f);
        _small.GetValue("Label1.X").ShouldBe(1f);
        _big.GetValue("Panel1.Width").ShouldBe(400f);
        _big.GetValue("Label1.X").ShouldBe(4f);
        _lookBig.GetValue("Panel1.Height").ShouldBe(7f);
        _lookBig.GetValue("Panel1.Width").ShouldBeNull();
    }

    private void SelectBig()
    {
        _selectedState.Setup(x => x.SelectedStateSave).Returns(_big);
        _selectedState.Setup(x => x.SelectedStateCategorySave).Returns(_card.Categories.Single(item => item.Name == "Size"));
    }

    private static ComponentSave AddComponent(string name)
    {
        ComponentSave component = new ComponentSave { Name = name };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        ObjectFinder.Self.GumProjectSave!.Components.Add(component);
        return component;
    }

    private InstanceSave AddInstance(string name)
    {
        InstanceSave instance = new InstanceSave { Name = name, BaseType = "Container", ParentContainer = _card };
        _card.Instances.Add(instance);
        return instance;
    }

    private StateSave AddState(string categoryName, string stateName, ComponentSave? component = null)
    {
        component ??= _card;
        StateSaveCategory? category = component.Categories.FirstOrDefault(item => item.Name == categoryName);
        if (category == null)
        {
            category = new StateSaveCategory { Name = categoryName };
            component.Categories.Add(category);
        }
        StateSave state = new StateSave { Name = stateName, ParentContainer = component };
        category.States.Add(state);
        return state;
    }
}
