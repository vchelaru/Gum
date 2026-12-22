using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A screen loaded from file fills its parent whether or not it has a base screen (#9519).
/// </summary>
public class DerivedScreenSizeTests : BaseTestClass
{
    private readonly GumProjectSave _project;

    public DerivedScreenSizeTests()
    {
        _project = new GumProjectSave();
        StandardElementsManager.Self.PopulateProjectWithDefaultStandards(_project);
        ObjectFinder.Self.GumProjectSave = _project;
        StandardRuntimeRegistrations.Register();
    }

    private ScreenSave AddScreen(string name, string? baseType)
    {
        ScreenSave screen = new ScreenSave { Name = name, BaseType = baseType };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        _project.Screens.Add(screen);
        return screen;
    }

    private ComponentSave AddComponent(string name, string baseType)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        _project.Components.Add(component);
        return component;
    }

    private static void AddFillingContainer(ScreenSave screen, string name, float margin)
    {
        screen.Instances.Add(new InstanceSave { Name = name, BaseType = "Container", ParentContainer = screen });
        StateSave state = screen.DefaultState!;
        state.SetValue(name + ".Width", -margin, "float");
        state.SetValue(name + ".WidthUnits", DimensionUnitType.RelativeToParent, nameof(DimensionUnitType));
        state.SetValue(name + ".Height", -margin, "float");
        state.SetValue(name + ".HeightUnits", DimensionUnitType.RelativeToParent, nameof(DimensionUnitType));
    }

    private static void AddInheritedContainer(ScreenSave derived, string name) => derived.Instances.Add(
        new InstanceSave { Name = name, BaseType = "Container", DefinedByBase = true, ParentContainer = derived });

    private static void ShouldFill(GraphicalUiElement screen, float width, float height)
    {
        screen.RenderableComponent.ShouldBeOfType<InvisibleRenderable>();
        screen.Width.ShouldBe(0);
        screen.Height.ShouldBe(0);
        screen.WidthUnits.ShouldBe(DimensionUnitType.RelativeToParent);
        screen.HeightUnits.ShouldBe(DimensionUnitType.RelativeToParent);
        screen.AbsoluteWidth.ShouldBe(width);
        screen.AbsoluteHeight.ShouldBe(height);
    }

    [Theory]
    [InlineData("Level0")]
    [InlineData("Level1")]
    [InlineData("Level2")]
    public void ToGraphicalUiElement_ScreenAtAnyInheritanceDepth_FillsCanvas(string screenName)
    {
        AddScreen("Level0", baseType: null);
        AddScreen("Level1", baseType: "Level0");
        AddScreen("Level2", baseType: "Level1");

        GraphicalUiElement built = ObjectFinder.Self.GetScreen(screenName)!.ToGraphicalUiElement();

        ShouldFill(built, 800, 600);
    }

    [Fact]
    public void ToGraphicalUiElement_DerivedScreenWithOwnInstanceAndOverride_ChildrenAreRelativeToCanvas()
    {
        ScreenSave baseScreen = AddScreen("BaseScreen", baseType: null);
        AddFillingContainer(baseScreen, "Inherited", margin: 0);
        ScreenSave derived = AddScreen("DerivedScreen", baseType: "BaseScreen");
        AddInheritedContainer(derived, "Inherited");
        derived.DefaultState!.SetValue("Inherited.Width", -100f, "float");
        AddFillingContainer(derived, "Own", margin: 20);

        GraphicalUiElement built = derived.ToGraphicalUiElement();

        ShouldFill(built, 800, 600);
        GraphicalUiElement inherited = built.GetGraphicalUiElementByName("Inherited")!;
        inherited.AbsoluteWidth.ShouldBe(700);
        inherited.AbsoluteHeight.ShouldBe(600);
        GraphicalUiElement own = built.GetGraphicalUiElementByName("Own")!;
        own.AbsoluteWidth.ShouldBe(780);
        own.AbsoluteHeight.ShouldBe(580);
    }

    [Fact]
    public void UpdateLayout_DerivedScreenAfterCanvasResize_FillsNewCanvas()
    {
        AddFillingContainer(AddScreen("BaseScreen", baseType: null), "Inherited", margin: 0);
        ScreenSave derived = AddScreen("DerivedScreen", baseType: "BaseScreen");
        AddInheritedContainer(derived, "Inherited");
        GraphicalUiElement built = derived.ToGraphicalUiElement();

        GraphicalUiElement.CanvasWidth = 1024;
        GraphicalUiElement.CanvasHeight = 768;
        built.UpdateLayout();

        ShouldFill(built, 1024, 768);
        built.GetGraphicalUiElementByName("Inherited")!.AbsoluteWidth.ShouldBe(1024);
    }

    [Fact]
    public void ToGraphicalUiElement_ScreenWithUnresolvedBase_FillsCanvas()
    {
        GraphicalUiElement built = AddScreen("Orphan", baseType: "DeletedScreen").ToGraphicalUiElement();

        ShouldFill(built, 800, 600);
    }

    [Theory]
    [InlineData("ContainerComponent")]
    [InlineData("DerivedComponent")]
    public void ToGraphicalUiElement_Component_KeepsItsContainerSizeAndRenderable(string componentName)
    {
        AddComponent("ContainerComponent", baseType: "Container").DefaultState!.SetValue("Width", 210f, "float");
        AddComponent("DerivedComponent", baseType: "ContainerComponent");

        GraphicalUiElement built = ObjectFinder.Self.GetComponent(componentName)!.ToGraphicalUiElement();

        built.RenderableComponent.ShouldBeOfType<InvisibleRenderable>();
        built.WidthUnits.ShouldBe(DimensionUnitType.Absolute);
        built.AbsoluteWidth.ShouldBe(210);
        built.AbsoluteHeight.ShouldBe(150);
    }

    [Fact]
    public void ToGraphicalUiElement_ComponentWithUnresolvedBase_KeepsPlaceholder()
    {
        GraphicalUiElement built = AddComponent("Orphan", baseType: "DeletedComponent").ToGraphicalUiElement();

        built.RenderableComponent.ShouldBeOfType<InvisibleRenderable>();
        built.AbsoluteWidth.ShouldBe(32);
        built.AbsoluteHeight.ShouldBe(32);
    }
}
