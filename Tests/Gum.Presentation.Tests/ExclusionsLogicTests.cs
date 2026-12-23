using Gum.Wireframe;
using System.Collections.Generic;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ToolStates;
using Moq;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

public class ExclusionsLogicTests : BaseTestClass
{
    private readonly Mock<ISelectedState> _selectedState = new();
    private readonly Mock<IGuiCommands> _guiCommands = new();
    private readonly ExclusionsLogic _logic;

    public ExclusionsLogicTests()
    {
        _logic = new ExclusionsLogic(_selectedState.Object, _guiCommands.Object);
    }

    [Fact]
    public void AutoGridHorizontalCells_HiddenWhenChildrenLayoutIsNotAutoGrid()
    {
        RecursiveVariableFinder finder = MakeFinder(("ChildrenLayout", ChildrenLayout.Regular));
        VariableSave variable = new() { Name = "AutoGridHorizontalCells" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeTrue();
    }

    [Fact]
    public void AutoGridHorizontalCells_ShownWhenChildrenLayoutIsAutoGridHorizontal()
    {
        RecursiveVariableFinder finder = MakeFinder(("ChildrenLayout", ChildrenLayout.AutoGridHorizontal));
        VariableSave variable = new() { Name = "AutoGridHorizontalCells" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeFalse();
    }

    [Fact]
    public void BaseType_HiddenOnlyWhenSingleEmptyScreenAndNoInstanceSelected()
    {
        GumProjectSave project = new();
        ScreenSave screen = new() { Name = "ScreenOnly", BaseType = "" };
        project.Screens.Add(screen);
        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            _selectedState.Setup(s => s.SelectedScreen).Returns(screen);
            _selectedState.Setup(s => s.SelectedInstance).Returns((InstanceSave?)null);
            RecursiveVariableFinder finder = MakeFinder();
            VariableSave variable = new() { Name = "BaseType" };

            _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeTrue();
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void BaseType_ShownWhenMultipleScreensExist()
    {
        GumProjectSave project = new();
        ScreenSave screen = new() { Name = "ScreenOne", BaseType = "" };
        project.Screens.Add(screen);
        project.Screens.Add(new ScreenSave { Name = "ScreenTwo" });
        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            _selectedState.Setup(s => s.SelectedScreen).Returns(screen);
            _selectedState.Setup(s => s.SelectedInstance).Returns((InstanceSave?)null);
            RecursiveVariableFinder finder = MakeFinder();
            VariableSave variable = new() { Name = "BaseType" };

            _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeFalse();
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }

    [Fact]
    public void GetIfVariableIsExcluded_ReturnsFalse_ForUnrecognizedVariable()
    {
        RecursiveVariableFinder finder = MakeFinder();
        VariableSave variable = new() { Name = "SomeUnrecognizedVariable" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeFalse();
    }

    [Fact]
    public void HandleVariableSet_ChildrenLayoutChanged_ForcesVariableRefresh()
    {
        ElementSave element = new ScreenSave { Name = "Screen1" };

        _logic.HandleVariableSet(element, null, "ChildrenLayout", oldValue: null);

        _guiCommands.Verify(g => g.RefreshVariables(true), Times.Once);
    }

    [Fact]
    public void HandleVariableSet_OtherVariableChanged_DoesNotRefresh()
    {
        ElementSave element = new ScreenSave { Name = "Screen1" };

        _logic.HandleVariableSet(element, null, "X", oldValue: null);

        _guiCommands.Verify(g => g.RefreshVariables(It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public void RenderTargetOnlyVariable_HiddenOnNonRenderTargetContainer()
    {
        _selectedState.Setup(s => s.SelectedElement).Returns(new StandardElementSave { Name = "Container" });
        _selectedState.Setup(s => s.SelectedInstance).Returns((InstanceSave?)null);
        RecursiveVariableFinder finder = MakeFinder(("IsRenderTarget", false));
        VariableSave variable = new() { Name = "Alpha" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeTrue();
    }

    // #9518: with a behavior's instance selected first there is no selected element, and another element's instance still
    // gets its own rows.
    [Fact]
    public void RenderTargetOnlyVariable_IsDecidedByTheInstanceRead_NotTheSelection()
    {
        StandardElementSave container = new() { Name = "Container" };
        container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
        ComponentSave card = new() { Name = "Card" };
        StateSave cardDefault = new() { Name = "Default", ParentContainer = card };
        cardDefault.Variables.Add(new VariableSave { Name = "Front.IsRenderTarget", Type = "bool", Value = false, SetsValue = true });
        card.States.Add(cardDefault);
        InstanceSave front = new() { Name = "Front", BaseType = "Container", ParentContainer = card };
        card.Instances.Add(front);
        GumProjectSave project = new();
        project.StandardElements.Add(container);
        project.Components.Add(card);
        ObjectFinder.Self.GumProjectSave = project;
        _selectedState.Setup(s => s.SelectedElement).Returns((ElementSave?)null);
        RecursiveVariableFinder finder = new RecursiveVariableFinder(front, card);

        _logic.GetIfVariableIsExcluded(new VariableSave { Name = "Alpha" }, finder).ShouldBeTrue();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void ShaderParameters_IsHiddenUnlessTheContainerIsARenderTarget(bool isRenderTarget, bool expectedExcluded)
    {
        _selectedState.Setup(s => s.SelectedElement).Returns(new StandardElementSave { Name = "Container" });
        _selectedState.Setup(s => s.SelectedInstance).Returns((InstanceSave?)null);
        RecursiveVariableFinder finder = MakeFinder(("IsRenderTarget", isRenderTarget));
        VariableSave variable = new() { Name = "ShaderParameters" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBe(expectedExcluded);
    }

    [Fact]
    public void RenderTargetOnlyVariable_ShownOnRenderTargetContainer()
    {
        _selectedState.Setup(s => s.SelectedElement).Returns(new StandardElementSave { Name = "Container" });
        _selectedState.Setup(s => s.SelectedInstance).Returns((InstanceSave?)null);
        RecursiveVariableFinder finder = MakeFinder(("IsRenderTarget", true));
        VariableSave variable = new() { Name = "Alpha" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeFalse();
    }

    [Fact]
    public void RenderTargetOnlyVariable_ShownWhenSelectionIsNotAContainer()
    {
        _selectedState.Setup(s => s.SelectedElement).Returns(new StandardElementSave { Name = "Sprite" });
        _selectedState.Setup(s => s.SelectedInstance).Returns((InstanceSave?)null);
        RecursiveVariableFinder finder = MakeFinder(("IsRenderTarget", false));
        VariableSave variable = new() { Name = "Blend" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeFalse();
    }

    [Fact]
    public void ShapeExclusion_DelegatesToShapeVariableExclusionLogic()
    {
        _selectedState.Setup(s => s.SelectedElement).Returns(new StandardElementSave { Name = "Circle" });
        _selectedState.Setup(s => s.SelectedInstance).Returns((InstanceSave?)null);
        RecursiveVariableFinder finder = MakeFinder(("StrokeWidth", 0f));
        VariableSave variable = new() { Name = "StrokeDashLength" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeTrue();
    }

    [Fact]
    public void SpriteTextureTop_HiddenWhenTextureAddressIsEntireTexture()
    {
        _selectedState.Setup(s => s.SelectedElement).Returns((ElementSave?)null);
        RecursiveVariableFinder finder = MakeFinder(("TextureAddress", TextureAddress.EntireTexture));
        VariableSave variable = new() { Name = "TextureTop" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeTrue();
    }

    [Theory]
    [InlineData(ChildrenLayout.Regular, true)]
    [InlineData(ChildrenLayout.TopToBottomStack, false)]
    [InlineData(ChildrenLayout.LeftToRightStack, false)]
    [InlineData(ChildrenLayout.AutoGridHorizontal, false)]
    [InlineData(ChildrenLayout.AutoGridVertical, false)]
    public void ReversesChildren_ShownOnlyWhenChildrenLayoutPlacesChildren(ChildrenLayout layout, bool isExcluded)
    {
        RecursiveVariableFinder finder = MakeFinder(("ChildrenLayout", layout));
        VariableSave variable = new() { Name = "ReversesChildren" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBe(isExcluded);
    }

    [Fact]
    public void StackSpacing_HiddenWhenChildrenLayoutIsRegular()
    {
        RecursiveVariableFinder finder = MakeFinder(("ChildrenLayout", ChildrenLayout.Regular));
        VariableSave variable = new() { Name = "StackSpacing" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeTrue();
    }

    [Fact]
    public void StackSpacing_ShownWhenChildrenLayoutIsLeftToRightStack()
    {
        RecursiveVariableFinder finder = MakeFinder(("ChildrenLayout", ChildrenLayout.LeftToRightStack));
        VariableSave variable = new() { Name = "StackSpacing" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeFalse();
    }

    [Fact]
    public void TextFont_HiddenWhenUseCustomFontIsTrue()
    {
        _selectedState.Setup(s => s.SelectedElement).Returns((ElementSave?)null);
        RecursiveVariableFinder finder = MakeFinder(("UseCustomFont", true));
        VariableSave variable = new() { Name = "Font" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeTrue();
    }

    [Fact]
    public void TextOverflowHorizontalMode_HiddenWhenVerticalModeIsSpillOver()
    {
        RecursiveVariableFinder finder = MakeFinder(("TextOverflowVerticalMode", TextOverflowVerticalMode.SpillOver));
        VariableSave variable = new() { Name = "TextOverflowHorizontalMode" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeTrue();
    }

    [Fact]
    public void Wrap_HiddenWhenTextureAddressIsEntireTexture()
    {
        RecursiveVariableFinder finder = MakeFinder(("TextureAddress", TextureAddress.EntireTexture));
        VariableSave variable = new() { Name = "Wrap" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeTrue();
    }

    [Fact]
    public void WrapsChildren_HiddenWhenChildrenLayoutIsRegular()
    {
        RecursiveVariableFinder finder = MakeFinder(("ChildrenLayout", ChildrenLayout.Regular));
        VariableSave variable = new() { Name = "WrapsChildren" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeTrue();
    }

    [Fact]
    public void WrapsChildren_ShownWhenChildrenLayoutIsTopToBottomStack()
    {
        RecursiveVariableFinder finder = MakeFinder(("ChildrenLayout", ChildrenLayout.TopToBottomStack));
        VariableSave variable = new() { Name = "WrapsChildren" };

        _logic.GetIfVariableIsExcluded(variable, finder).ShouldBeFalse();
    }

    public static TheoryData<string, string, string, object, object> ExposedRules => new()
    {
        // Type of the inner instance, variable, the variable that decides, its value that hides, its value that shows.
        { "Sprite", "TextureLeft", "TextureAddress", TextureAddress.EntireTexture, TextureAddress.Custom },
        { "Sprite", "TextureWidth", "TextureAddress", TextureAddress.DimensionsBased, TextureAddress.Custom },
        { "Sprite", "TextureWidthScale", "TextureAddress", TextureAddress.Custom, TextureAddress.DimensionsBased },
        { "Sprite", "Wrap", "TextureAddress", TextureAddress.EntireTexture, TextureAddress.Custom },
        { "Container", "StackSpacing", "ChildrenLayout", ChildrenLayout.Regular, ChildrenLayout.TopToBottomStack },
        { "Container", "WrapsChildren", "ChildrenLayout", ChildrenLayout.Regular, ChildrenLayout.TopToBottomStack },
        { "Container", "ReversesChildren", "ChildrenLayout", ChildrenLayout.Regular, ChildrenLayout.TopToBottomStack },
        { "Container", "AutoGridVerticalCells", "ChildrenLayout", ChildrenLayout.Regular, ChildrenLayout.AutoGridVertical },
        { "Container", "Alpha", "IsRenderTarget", false, true },
        { "Container", "ClipMode", "ClipsChildren", false, true },
        { "Text", "FontSize", "UseCustomFont", true, false },
        { "Text", "CustomFontFile", "UseCustomFont", false, true },
        { "Text", "TextOverflowHorizontalMode", "TextOverflowVerticalMode", TextOverflowVerticalMode.SpillOver, TextOverflowVerticalMode.TruncateLine },
        { "Rectangle", "GradientType", "UseGradient", false, true },
        { "Rectangle", "DropshadowBlur", "HasDropshadow", false, true },
        { "Rectangle", "StrokeRed", "StrokeWidth", 0f, 2f },
    };

    [Theory]
    [MemberData(nameof(ExposedRules))]
    public void AnExposedRow_IsDecidedByTheInstanceItIsShownFor(string type, string variable, string decider, object hides, object shows)
    {
        foreach (int levels in new[] { 1, 2 })
        {
            foreach (bool isShown in new[] { true, false })
            {
                (ComponentSave card, InstanceSave front, ComponentSave owner) = BuildExposed(type, variable, decider,
                    componentValue: isShown ? hides : shows, isDeciderExposed: true, levels);
                card.DefaultState!.SetValue("Front." + ExposedName(decider, levels), isShown ? shows : hides);
                _selectedState.Setup(s => s.SelectedElement).Returns(card);
                _selectedState.Setup(s => s.SelectedInstance).Returns(front);
                VariableSave row = owner.DefaultState!.Variables.Single(item => item.ExposedAsName == ExposedName(variable, levels));

                _logic.GetIfVariableIsExcluded(row, new RecursiveVariableFinder(front, card))
                    .ShouldBe(!isShown, $"{variable} with {decider} {(isShown ? shows : hides)}, {levels} level(s)");
            }
        }
    }

    [Theory]
    [MemberData(nameof(ExposedRules))]
    public void AnExposedRow_IsDecidedByTheComponent_WhenTheDeciderIsNotExposedOrTheComponentIsSelected(string type, string variable,
        string decider, object hides, object shows)
    {
        foreach (bool isShown in new[] { true, false })
        {
            (ComponentSave card, InstanceSave front, ComponentSave badge) = BuildExposed(type, variable, decider,
                componentValue: isShown ? shows : hides, isDeciderExposed: false, levels: 1);
            VariableSave row = badge.DefaultState!.Variables.Single(item => item.ExposedAsName == ExposedName(variable, 1));

            _selectedState.Setup(s => s.SelectedElement).Returns(card);
            _selectedState.Setup(s => s.SelectedInstance).Returns(front);
            _logic.GetIfVariableIsExcluded(row, new RecursiveVariableFinder(front, card)).ShouldBe(!isShown, "on the instance");

            _selectedState.Setup(s => s.SelectedElement).Returns(badge);
            _selectedState.Setup(s => s.SelectedInstance).Returns((InstanceSave?)null);
            _logic.GetIfVariableIsExcluded(row, new RecursiveVariableFinder(badge.DefaultState!)).ShouldBe(!isShown, "on the component");
        }
    }

    [Theory]
    [MemberData(nameof(ExposedRules))]
    public void AnExposedRow_InACategoryState_IsDecidedByTheComponentStatePickedInDefault(string type, string variable,
        string decider, object hides, object shows)
    {
        foreach (bool isDeciderExposed in new[] { true, false })
        {
            foreach (bool isShown in new[] { true, false })
            {
                (ComponentSave card, InstanceSave front, ComponentSave badge) = BuildExposed(type, variable, decider,
                    componentValue: isShown ? hides : shows, isDeciderExposed, levels: 1);
                StateSave on = AddState(badge, "Mode", "On");
                on.Variables.Add(new VariableSave
                {
                    Name = "Content." + decider, Value = isShown ? shows : hides, SetsValue = true,
                    ExposedAsName = isDeciderExposed ? ExposedName(decider, 1) : null
                });
                card.DefaultState!.Variables.Add(new VariableSave { Name = "Front.ModeState", Type = "Mode", Value = "On", SetsValue = true });
                AddState(card, "Size", "Big");
                _selectedState.Setup(s => s.SelectedElement).Returns(card);
                _selectedState.Setup(s => s.SelectedInstance).Returns(front);
                VariableSave row = badge.DefaultState!.Variables.Single(item => item.ExposedAsName == ExposedName(variable, 1));

                foreach (string selectedState in new[] { "Default", "Big" })
                {
                    ElementWithState shown = new(card) { InstanceName = front.Name, StateName = selectedState };
                    _logic.GetIfVariableIsExcluded(row, new RecursiveVariableFinder(front, new List<ElementWithState> { shown }))
                        .ShouldBe(!isShown, $"{variable} in {selectedState}, {decider} {(isDeciderExposed ? "exposed" : "not exposed")}");
                }
            }
        }
    }

    [Fact]
    public void HandleVariableSet_ExposedChildrenLayoutChanged_ForcesVariableRefresh()
    {
        (ComponentSave card, InstanceSave front, _) = BuildExposed("Container", "StackSpacing", "ChildrenLayout",
            ChildrenLayout.Regular, isDeciderExposed: true, levels: 1);

        _logic.HandleVariableSet(card, front, ExposedName("ChildrenLayout", 1), oldValue: null);

        _guiCommands.Verify(g => g.RefreshVariables(true), Times.Once);
    }

    private static string ExposedName(string variable, int levels) => (levels == 2 ? "O" : "") + "C" + variable;

    // Card holds Front, a Badge (one level) or an Outer that holds the Badge Mid (two levels). Badge holds Content.
    private static (ComponentSave Card, InstanceSave Front, ComponentSave Owner) BuildExposed(string type, string variable, string decider,
        object componentValue, bool isDeciderExposed, int levels)
    {
        GumProjectSave project = new();
        ObjectFinder.Self.GumProjectSave = project;
        foreach (string standardName in new[] { "Container", type }.Distinct())
        {
            StandardElementSave standard = new() { Name = standardName };
            standard.States.Add(new StateSave { Name = "Default", ParentContainer = standard });
            project.StandardElements.Add(standard);
        }
        ComponentSave badge = AddComponent(project, "Badge", "Content", type);
        badge.DefaultState!.Variables.Add(new VariableSave { Name = "Content." + variable, ExposedAsName = ExposedName(variable, 1) });
        badge.DefaultState.Variables.Add(new VariableSave
        {
            Name = "Content." + decider, Value = componentValue, SetsValue = true,
            ExposedAsName = isDeciderExposed ? ExposedName(decider, 1) : null
        });
        ComponentSave owner = badge;
        if (levels == 2)
        {
            owner = AddComponent(project, "Outer", "Mid", "Badge");
            foreach (string name in new[] { variable, decider })
            {
                owner.DefaultState!.Variables.Add(new VariableSave { Name = "Mid." + ExposedName(name, 1), ExposedAsName = ExposedName(name, 2) });
            }
        }
        ComponentSave card = AddComponent(project, "Card", "Front", owner.Name);
        return (card, card.Instances[0], owner);
    }

    private static StateSave AddState(ComponentSave component, string categoryName, string stateName)
    {
        StateSave state = new() { Name = stateName, ParentContainer = component };
        StateSaveCategory category = new() { Name = categoryName };
        category.States.Add(state);
        component.Categories.Add(category);
        return state;
    }

    private static ComponentSave AddComponent(GumProjectSave project, string name, string instanceName, string instanceType)
    {
        ComponentSave component = new() { Name = name, BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Instances.Add(new InstanceSave { Name = instanceName, BaseType = instanceType, ParentContainer = component });
        project.Components.Add(component);
        return component;
    }

    private static RecursiveVariableFinder MakeFinder(params (string name, object value)[] variables)
    {
        ComponentSave element = new() { Name = "Test" };
        StateSave state = new() { Name = "Default", ParentContainer = element };
        foreach ((string name, object value) in variables)
        {
            state.Variables.Add(new VariableSave { Name = name, Value = value, SetsValue = true });
        }
        return new RecursiveVariableFinder(state);
    }
}
