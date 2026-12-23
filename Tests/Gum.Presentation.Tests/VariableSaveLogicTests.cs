using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Managers;
using Gum.Plugins;
using Gum.ToolStates;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

public class VariableSaveLogicTests : BaseTestClass
{
    private readonly Mock<ISelectedState> _mockSelectedState;
    private readonly Mock<IPluginManager> _mockPluginManager;
    private readonly Mock<IVariableTypeConverterProvider> _mockVariableTypeConverterProvider;
    private readonly VariableSaveLogic _logic;

    public VariableSaveLogicTests()
    {
        _mockSelectedState = new Mock<ISelectedState>();
        _mockPluginManager = new Mock<IPluginManager>();
        _mockPluginManager.Setup(p => p.ShouldExclude(It.IsAny<VariableSave>(), It.IsAny<RecursiveVariableFinder>()))
            .Returns(false);
        _mockVariableTypeConverterProvider = new Mock<IVariableTypeConverterProvider>();
        _logic = new VariableSaveLogic(_mockSelectedState.Object, _mockPluginManager.Object,
            _mockVariableTypeConverterProvider.Object);

        ObjectFinder.Self.GumProjectSave = new GumProjectSave();
    }

    private ComponentSave BuildContainerWithDefaultState()
    {
        ComponentSave container = new ComponentSave();
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = container };
        container.States.Add(defaultState);

        _mockSelectedState.Setup(s => s.SelectedElement).Returns(container);
        _mockSelectedState.Setup(s => s.SelectedStateSave).Returns(container.DefaultState);
        _mockSelectedState.Setup(s => s.SelectedInstance).Returns((InstanceSave?)null);
        _mockSelectedState.Setup(s => s.SelectedScreen).Returns((ScreenSave?)null);

        return container;
    }

    // -----------------------------------------------------------------------
    // GetIfVariableIsActive
    // -----------------------------------------------------------------------

    [Fact]
    public void GetIfVariableIsActive_CustomVariable_ExcludeFromInstances_ReturnsFalse()
    {
        ComponentSave container = BuildContainerWithDefaultState();

        VariableSave variable = new VariableSave
        {
            Name = "MyVar",
            IsCustomVariable = true,
            ExcludeFromInstances = true
        };
        InstanceSave instance = new InstanceSave { Name = "Instance1", DefinedByBase = false };

        bool result = _logic.GetIfVariableIsActive(variable, container, instance);

        result.ShouldBeFalse();
    }

    [Fact]
    public void GetIfVariableIsActive_CustomVariable_ExcludeFromInstances_NullInstance_ReturnsTrue()
    {
        ComponentSave container = BuildContainerWithDefaultState();

        VariableSave variable = new VariableSave
        {
            Name = "MyVar",
            IsCustomVariable = true,
            ExcludeFromInstances = true
        };

        bool result = _logic.GetIfVariableIsActive(variable, container, currentInstance: null);

        result.ShouldBeTrue();
    }

    // A category's selector is listed wherever along the instance type's base chain the category is; a leftover
    // name that only looks like a selector stays hidden.
    [Theory]
    [InlineData("LooksState", true)]
    [InlineData("GoneState", false)]
    public void GetIfVariableIsActive_InstanceInAComponent_IncludesAnInheritedCategoryOnly(string name, bool expected)
    {
        ComponentSave container = BuildContainerWithDefaultState();
        ComponentSave toggle = new ComponentSave { Name = "Toggle" };
        toggle.States.Add(new StateSave { Name = "Default", ParentContainer = toggle });
        toggle.Categories.Add(new StateSaveCategory { Name = "Looks" });
        ComponentSave iconToggle = new ComponentSave { Name = "IconToggle", BaseType = "Toggle" };
        iconToggle.States.Add(new StateSave { Name = "Default", ParentContainer = iconToggle });
        ObjectFinder.Self.GumProjectSave!.Components.AddRange(new[] { toggle, iconToggle });
        InstanceSave instance = new InstanceSave { Name = "Item", BaseType = "IconToggle", ParentContainer = container };

        bool result = _logic.GetIfVariableIsActive(new VariableSave { Name = name }, container, instance);

        result.ShouldBe(expected);
    }

    // The selected state belongs to the selected element, so a state of the same name in another element is not used.
    [Fact]
    public void GetIfVariableIsActive_InstanceOfAnotherElement_ReadsThatElementsDefaultState()
    {
        ComponentSave selected = BuildContainerWithDefaultState();
        StateSave selectedBig = new StateSave { Name = "Big", ParentContainer = selected };
        _mockSelectedState.Setup(s => s.SelectedStateSave).Returns(selectedBig);
        ComponentSave other = new ComponentSave { Name = "Other" };
        other.States.Add(new StateSave { Name = "Default", ParentContainer = other });
        StateSaveCategory sizes = new StateSaveCategory { Name = "Sizes" };
        sizes.States.Add(new StateSave { Name = "Big", ParentContainer = other });
        other.Categories.Add(sizes);
        InstanceSave instance = new InstanceSave { Name = "Instance1", ParentContainer = other };
        RecursiveVariableFinder? finder = null;
        _mockPluginManager.Setup(p => p.ShouldExclude(It.IsAny<VariableSave>(), It.IsAny<RecursiveVariableFinder>()))
            .Callback<VariableSave, RecursiveVariableFinder>((_, used) => finder = used)
            .Returns(false);

        _logic.GetIfVariableIsActive(new VariableSave { Name = "MyVar", IsCustomVariable = true }, other, instance);

        finder.ShouldNotBeNull().ElementStack.Single().StateSave.ShouldBe(other.DefaultState);
    }

    // -----------------------------------------------------------------------
    // GetShouldIncludeBasedOnBaseType (VariableListSave overload)
    // -----------------------------------------------------------------------

    [Fact]
    public void GetShouldIncludeBasedOnBaseType_ScreenContainer_ReturnsTrue()
    {
        ScreenSave screen = new ScreenSave();
        VariableListSave variableList = new VariableListSave<string> { Name = "SomeList" };

        bool result = _logic.GetShouldIncludeBasedOnBaseType(variableList, screen, rootElementSave: null);

        result.ShouldBeTrue();
    }

    [Fact]
    public void GetShouldIncludeBasedOnBaseType_ComponentWithSourceObject_NoSelectedInstance_ReturnsFalse()
    {
        ComponentSave container = new ComponentSave();
        // SourceObject is derived from the part of Name before the dot
        VariableListSave variableList = new VariableListSave<string> { Name = "ListInstance.Items" };
        _mockSelectedState.Setup(s => s.SelectedInstance).Returns((InstanceSave?)null);

        bool result = _logic.GetShouldIncludeBasedOnBaseType(variableList, container, rootElementSave: null);

        result.ShouldBeFalse();
    }

    // -----------------------------------------------------------------------
    // GetTypeConverter
    // -----------------------------------------------------------------------

    [Fact]
    public void GetTypeConverter_DelegatesToInjectedVariableTypeConverterProvider()
    {
        VariableSave variable = new VariableSave { Name = "MyVar" };
        ComponentSave container = new ComponentSave();
        System.ComponentModel.TypeConverter expectedConverter = new System.ComponentModel.TypeConverter();
        _mockVariableTypeConverterProvider
            .Setup(p => p.GetTypeConverter(variable, container))
            .Returns(expectedConverter);

        System.ComponentModel.TypeConverter result = _logic.GetTypeConverter(variable, container);

        result.ShouldBeSameAs(expectedConverter);
    }

    // -----------------------------------------------------------------------
    // IsVariableHiddenForInstance
    // -----------------------------------------------------------------------

    [Fact]
    public void IsVariableHiddenForInstance_HiddenListEmpty_ReturnsFalse()
    {
        ComponentSave component = new ComponentSave { Name = "Button" };
        ObjectFinder.Self.GumProjectSave!.Components.Add(component);

        InstanceSave instance = new InstanceSave { Name = "ButtonInstance", BaseType = "Button" };

        bool result = _logic.IsVariableHiddenForInstance("ButtonCategoryState", instance);

        result.ShouldBeFalse();
    }

    [Fact]
    public void IsVariableHiddenForInstance_VariableInHiddenList_ReturnsTrue()
    {
        ComponentSave component = new ComponentSave { Name = "Button" };
        component.VariablesHiddenFromInstances.Add("ButtonCategoryState");
        ObjectFinder.Self.GumProjectSave!.Components.Add(component);

        InstanceSave instance = new InstanceSave { Name = "ButtonInstance", BaseType = "Button" };

        bool result = _logic.IsVariableHiddenForInstance("ButtonCategoryState", instance);

        result.ShouldBeTrue();
    }

    [Fact]
    public void IsVariableHiddenForInstance_NullElement_ReturnsFalse()
    {
        // Instance whose BaseType doesn't exist in the project
        InstanceSave instance = new InstanceSave { Name = "OrphanInstance", BaseType = "NonExistentComponent" };

        bool result = _logic.IsVariableHiddenForInstance("SomeVar", instance);

        result.ShouldBeFalse();
    }
}
