using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// A component based on Circle can declare a variable of its own named Radius. It is not the Circle's old Radius, so it
/// does not resize the component (#9955).
/// </summary>
/// <remarks>Square sizes, because MonoGame's line circle has one size for both directions.</remarks>
public class CustomRadiusVariableTests : BaseTestClass
{
    public override void Dispose()
    {
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    [Theory]
    [InlineData("Badge")]
    [InlineData("SpecialBadge")]
    public void InstanceSettingTheComponentsOwnRadius_KeepsItsSize(string component)
    {
        GraphicalUiElement instance = BuildInstance(component, ownRadius: true);

        instance.ShouldBeAssignableTo<CircleRuntime>();
        SizeOf(instance).ShouldBe((40, 40));

        instance.SetProperty("Radius", 9f);

        SizeOf(instance).ShouldBe((40, 40));
    }

    [Theory]
    [InlineData("Circle")]
    [InlineData("Badge")]
    [InlineData("SpecialBadge")]
    public void RadiusOfTheCircle_StillResizes(string type)
    {
        GraphicalUiElement instance = BuildInstance(type, ownRadius: false);

        instance.SetProperty("Radius", 9f);

        SizeOf(instance).ShouldBe((18, 18));
    }

    [Theory]
    [InlineData(typeof(FloatRadiusBadge))]
    [InlineData(typeof(IntRadiusBadge))]
    public void ComponentsOwnRadius_IsSetOnTheGeneratedClass(Type generatedClass)
    {
        CreateProject(ownRadius: true);
        CircleRuntime badge = (CircleRuntime)Activator.CreateInstance(generatedClass)!;
        badge.ElementSave = ObjectFinder.Self.GetElementSave("Badge");
        badge.Width = 40;
        badge.Height = 40;

        badge.SetProperty("Radius", 7f);

        SizeOf(badge).ShouldBe((40, 40));
        (badge is FloatRadiusBadge floatBadge ? floatBadge.Radius : ((IntRadiusBadge)badge).Radius).ShouldBe(7);
    }

    // A component with a Forms behavior is a plain element that holds the circle, not a CircleRuntime.
    [Theory]
    [InlineData(true, 40, 40)]
    [InlineData(false, 14, 14)]
    public void PlainElementHoldingACircle_ResizesTheCircleOnlyWithoutItsOwnRadius(bool ownRadius, float width, float height)
    {
        CreateProject(ownRadius);
        IRenderableIpso circle = (IRenderableIpso)new CircleRuntime().RenderableComponent!;
        GraphicalUiElement element = new(circle);
        element.ElementSave = ObjectFinder.Self.GetElementSave("Badge");
        element.Width = 40;
        element.Height = 40;

        element.SetProperty("Radius", 7f);

        (circle.Width, circle.Height).ShouldBe((width, height));
    }

    private static GraphicalUiElement BuildInstance(string type, bool ownRadius)
    {
        GumProjectSave project = CreateProject(ownRadius);
        ScreenSave screen = new() { Name = "Main" };
        StateSave state = AddDefaultState(screen);
        screen.Instances.Add(new InstanceSave { Name = "Item", BaseType = type, ParentContainer = screen });
        state.Variables.Add(new VariableSave { Name = "Item.Width", Type = "float", Value = 40f, SetsValue = true });
        state.Variables.Add(new VariableSave { Name = "Item.Height", Type = "float", Value = 40f, SetsValue = true });
        if (ownRadius)
        {
            state.Variables.Add(new VariableSave { Name = "Item.Radius", Type = "float", Value = 7f, SetsValue = true });
        }
        project.Screens.Add(screen);

        GraphicalUiElement root = screen.ToGraphicalUiElement(SystemManagers.Default, addToManagers: false);
        return root.GetGraphicalUiElementByName("Item")!;
    }

    // SpecialBadge is based on Badge, which is based on Circle.
    private static GumProjectSave CreateProject(bool ownRadius)
    {
        typeof(SystemManagers).GetMethod("RegisterComponentRuntimeInstantiations", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(new SystemManagers(), new object[] { true });

        GumProjectSave project = new();
        StandardElementSave circle = new() { Name = "Circle" };
        AddDefaultState(circle);
        project.StandardElements.Add(circle);

        ComponentSave badge = new() { Name = "Badge", BaseType = "Circle" };
        StateSave badgeState = AddDefaultState(badge);
        if (ownRadius)
        {
            badgeState.Variables.Add(new VariableSave { Name = "Radius", Type = "float", Value = 5f, SetsValue = true, IsCustomVariable = true });
        }
        project.Components.Add(badge);

        ComponentSave specialBadge = new() { Name = "SpecialBadge", BaseType = "Badge" };
        AddDefaultState(specialBadge);
        project.Components.Add(specialBadge);

        ObjectFinder.Self.GumProjectSave = project;
        return project;
    }

    private static StateSave AddDefaultState(ElementSave element)
    {
        StateSave state = new() { Name = "Default", ParentContainer = element };
        element.States.Add(state);
        return state;
    }

    private static (float Width, float Height) SizeOf(GraphicalUiElement element) =>
        (element.AbsoluteWidth, element.AbsoluteHeight);

    // The property the code generator writes for a component's own variable.
    private class FloatRadiusBadge : CircleRuntime
    {
        public new float Radius { get; set; }
    }

    private class IntRadiusBadge : CircleRuntime
    {
        public new int Radius { get; set; }
    }
}
