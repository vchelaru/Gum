using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// Issue #6066: ToGraphicalUiElement sets the thread-wide GraphicalUiElement.IsAllLayoutSuspended
// for the whole build and used to clear it only on the success path. A build that threw (a
// component constructor, a custom variable setter) left it stuck at true, so every later build
// skipped its own layout flush and no layout was ever applied again.
public class ToGraphicalUiElementLayoutSuspensionTests : BaseTestClass
{
    private class ThrowingRuntime : GraphicalUiElement
    {
        public ThrowingRuntime() : base(new InvisibleRenderable(), null)
        {
            throw new InvalidOperationException("Component construction failed.");
        }
    }

    // Counts the real layouts its own constructor runs, the way a runtime's constructor sets sizes.
    private class LayoutCountingRuntime : GraphicalUiElement
    {
        public int ConstructorLayouts;

        public LayoutCountingRuntime() : base(new InvisibleRenderable(), null)
        {
            int before = UpdateLayoutCallCount;
            Width = 10;
            UpdateLayout();
            ConstructorLayouts = UpdateLayoutCallCount - before;
        }
    }

    public override void Dispose()
    {
        ElementSaveExtensions.Reset();
        base.Dispose();
    }

    private static StandardElementSave CreateStandard(string name)
    {
        StandardElementSave standard = new() { Name = name };
        standard.States.Add(new StateSave { Name = "Default", ParentContainer = standard });
        return standard;
    }

    private static ScreenSave CreateScreenWithInstance(string screenName, string instanceName, string baseType)
    {
        ScreenSave screen = new() { Name = screenName };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave
        {
            Name = instanceName,
            BaseType = baseType,
            ParentContainer = screen
        });
        return screen;
    }

    [Fact]
    public void ToGraphicalUiElement_ShouldNotLeaveLayoutSuspended_WhenBuildThrows()
    {
        ComponentSave thrower = new() { Name = "Thrower" };
        thrower.States.Add(new StateSave { Name = "Default", ParentContainer = thrower });
        ElementSaveExtensions.RegisterGueInstantiation("Thrower", () => new ThrowingRuntime());

        GumProjectSave gumProject = new();
        gumProject.StandardElements.Add(CreateStandard("Container"));
        gumProject.Components.Add(thrower);
        ScreenSave screen = CreateScreenWithInstance("BrokenScreen", "Bad", "Thrower");
        gumProject.Screens.Add(screen);
        ObjectFinder.Self.GumProjectSave = gumProject;

        Should.Throw<Exception>(() => screen.ToGraphicalUiElement());

        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
    }

    [Fact]
    public void ToGraphicalUiElement_ShouldApplyLayout_WhenPreviousBuildThrew()
    {
        ComponentSave thrower = new() { Name = "Thrower" };
        thrower.States.Add(new StateSave { Name = "Default", ParentContainer = thrower });
        ElementSaveExtensions.RegisterGueInstantiation("Thrower", () => new ThrowingRuntime());

        GumProjectSave gumProject = new();
        StandardElementSave container = CreateStandard("Container");
        gumProject.StandardElements.Add(container);
        gumProject.Components.Add(thrower);
        ScreenSave brokenScreen = CreateScreenWithInstance("BrokenScreen", "Bad", "Thrower");
        gumProject.Screens.Add(brokenScreen);

        ScreenSave goodScreen = CreateScreenWithInstance("GoodScreen", "Outer", "Container");
        goodScreen.Instances.Add(new InstanceSave
        {
            Name = "Box",
            BaseType = "Container",
            ParentContainer = goodScreen
        });
        List<VariableSave> variables = goodScreen.DefaultState.Variables;
        variables.Add(new VariableSave { Name = "Outer.Width", Type = "float", Value = 200f });
        variables.Add(new VariableSave { Name = "Box.Parent", Type = "string", Value = "Outer" });
        variables.Add(new VariableSave { Name = "Box.WidthUnits", Type = "DimensionUnitType", Value = DimensionUnitType.PercentageOfParent });
        variables.Add(new VariableSave { Name = "Box.Width", Type = "float", Value = 50f });
        gumProject.Screens.Add(goodScreen);
        ObjectFinder.Self.GumProjectSave = gumProject;

        Should.Throw<Exception>(() => brokenScreen.ToGraphicalUiElement());

        GraphicalUiElement built = goodScreen.ToGraphicalUiElement();

        built.GetGraphicalUiElementByName("Box")!.AbsoluteWidth.ShouldBe(100);
    }

    // #8615: a by-name build creates a standard's runtime with layout suspended, so the root's constructor runs no layout.
    [Fact]
    public void ToGraphicalUiElement_RootConstructor_RunsNoLayout()
    {
        ComponentSave probe = new() { Name = "Probe", BaseType = "Container" };
        probe.States.Add(new StateSave { Name = "Default", ParentContainer = probe });
        probe.DefaultState.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 200f });
        ElementSaveExtensions.RegisterGueInstantiation("Container", () => new LayoutCountingRuntime());

        GumProjectSave gumProject = new();
        gumProject.StandardElements.Add(CreateStandard("Container"));
        gumProject.Components.Add(probe);
        ObjectFinder.Self.GumProjectSave = gumProject;

        LayoutCountingRuntime built = (LayoutCountingRuntime)probe.ToGraphicalUiElement();

        built.ConstructorLayouts.ShouldBe(0);
        built.AbsoluteWidth.ShouldBe(200);
        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
    }

    // #8615: a standard runtime whose constructor throws, created under that suspension, restores the flag.
    [Fact]
    public void ToGraphicalUiElement_ShouldNotLeaveLayoutSuspended_WhenRootCreationThrows()
    {
        ComponentSave thrower = new() { Name = "Thrower", BaseType = "Container" };
        thrower.States.Add(new StateSave { Name = "Default", ParentContainer = thrower });
        ElementSaveExtensions.RegisterGueInstantiation("Container", () => new ThrowingRuntime());

        GumProjectSave gumProject = new();
        gumProject.StandardElements.Add(CreateStandard("Container"));
        gumProject.Components.Add(thrower);
        ObjectFinder.Self.GumProjectSave = gumProject;

        Should.Throw<InvalidOperationException>(() => thrower.ToGraphicalUiElement());

        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
    }

    // #8615: a component's registered factory that builds the whole element (as Forms codegen's does) runs with
    // layout live, so code it runs after its own build (CustomInitialize) reads laid-out values.
    [Fact]
    public void ToGraphicalUiElement_FactoryBuildsWholeElement_CodeAfterItsBuildReadsLaidOutValues()
    {
        GumProjectSave gumProject = new();
        gumProject.StandardElements.Add(CreateStandard("Container"));
        ComponentSave card = new() { Name = "Card" };
        card.States.Add(new StateSave { Name = "Default", ParentContainer = card });
        card.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = card });
        List<VariableSave> variables = card.DefaultState.Variables;
        variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 300f });
        variables.Add(new VariableSave { Name = "Box.WidthUnits", Type = "DimensionUnitType", Value = DimensionUnitType.PercentageOfParent });
        variables.Add(new VariableSave { Name = "Box.Width", Type = "float", Value = 50f });
        gumProject.Components.Add(card);
        ObjectFinder.Self.GumProjectSave = gumProject;
        float widthAfterFactoryBuild = -1;
        ElementSaveExtensions.RegisterGueInstantiation("Card", () =>
        {
            GraphicalUiElement visual = new GraphicalUiElement(new InvisibleRenderable());
            card.SetGraphicalUiElement(visual, null!);
            widthAfterFactoryBuild = visual.GetGraphicalUiElementByName("Box")!.AbsoluteWidth;
            return visual;
        });

        GraphicalUiElement built = card.ToGraphicalUiElement();

        widthAfterFactoryBuild.ShouldBe(150);
        built.IsFullyCreated.ShouldBeTrue();
        built.GetGraphicalUiElementByName("Box")!.AbsoluteWidth.ShouldBe(150);
        GraphicalUiElement.IsAllLayoutSuspended.ShouldBeFalse();
    }
}
