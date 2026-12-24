using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.StateAnimation.Runtime;
using Gum.StateAnimation.SaveClasses;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// A derived element's visual has its base chain's animations plus its own, and its own win a name clash (#9387).
// Base has Grow and Pulse keyed on its Look category; Mid derives from Base and has its own Pulse, keyed on Base's
// category; Leaf derives from Mid and has no animations.
public class DerivedElementAnimationTests : BaseTestClass
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PlayAnimation_TwoLevelDerivedElement_PlaysTheBaseAnimation(bool isCodeBuilt)
    {
        GraphicalUiElement leaf = Build(CreateProject("Leaf"), isCodeBuilt);

        leaf.PlayAnimation("Grow");
        leaf.AnimationController.Update(0.5, leaf);

        leaf.Width.ShouldBe(77);
    }

    [Theory]
    [InlineData("Mid", false)]
    [InlineData("Mid", true)]
    [InlineData("Leaf", false)]
    [InlineData("Leaf", true)]
    public void PlayAnimation_NameInBaseAndDerived_PlaysTheNearestElementsAnimation(string elementName, bool isCodeBuilt)
    {
        GraphicalUiElement visual = Build(CreateProject(elementName), isCodeBuilt);

        visual.PlayAnimation("Pulse");
        visual.AnimationController.Update(0.5, visual);

        visual.Width.ShouldBe(5);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Animations_DerivedElement_HasOwnAnimationsFirstWithoutDuplicates(bool isCodeBuilt)
    {
        GraphicalUiElement mid = Build(CreateProject("Mid"), isCodeBuilt);

        mid.Animations.ShouldNotBeNull().Select(item => item.Name).ShouldBe(new[] { "Pulse", "Grow" });
    }

    [Fact]
    public void Animations_AssignedInCodeBeforeTheElementIsApplied_AreKeptWhenTheProjectHasNone()
    {
        GumProjectSave project = new GumProjectSave();
        ComponentSave plain = AddComponent(project, "Plain", "Container");
        ObjectFinder.Self.GumProjectSave = project;
        project.Initialize();
        AnimationRuntime coded = new AnimationRuntime { Name = "Coded" };
        ContainerRuntime visual = new ContainerRuntime { Animations = new List<AnimationRuntime> { coded } };

        visual.AddStatesAndCategoriesRecursivelyToGue(plain);

        visual.Animations.ShouldBe(new[] { coded });
    }

    [Fact]
    public void Animations_TakenFromAnotherVisualBeforeTheElementIsApplied_AreKeptWhenTheProjectHasNone()
    {
        GraphicalUiElement baseVisual = CreateProject("Base").ToGraphicalUiElement();
        ComponentSave plain = AddComponent(ObjectFinder.Self.GumProjectSave!, "Plain", "Container");
        AnimationRuntime grow = baseVisual.GetAnimation("Grow")!;
        ContainerRuntime visual = new ContainerRuntime { Animations = new List<AnimationRuntime> { grow } };

        visual.AddStatesAndCategoriesRecursivelyToGue(plain);

        visual.Animations.ShouldBe(new[] { grow });
    }

    [Fact]
    public void Animations_OfAClone_AreRemovedWhenTheProjectNoLongerHasThem()
    {
        ComponentSave component = CreateProject("Base");
        AnimationRuntime coded = new AnimationRuntime { Name = "Coded" };
        GraphicalUiElement source = component.ToGraphicalUiElement();
        GraphicalUiElement clone = source.Clone();
        clone.Animations!.Add(coded);
        ObjectFinder.Self.GumProjectSave!.ElementAnimations.Clear();

        clone.AddStatesAndCategoriesRecursivelyToGue(component);

        clone.Animations.ShouldBe(new[] { coded });
        source.Animations!.Count.ShouldBe(2, "the clone's list is its own");
    }

    private static GraphicalUiElement Build(ElementSave element, bool isCodeBuilt)
    {
        if (!isCodeBuilt)
        {
            return element.ToGraphicalUiElement();
        }
        // What a Fully In Code generated constructor does with its root visual.
        ContainerRuntime visual = new ContainerRuntime();
        visual.Tag = element;
        visual.ElementSave = element;
        visual.AddStatesAndCategoriesRecursivelyToGue(element);
        return visual;
    }

    // Loads the Base, Mid, Leaf project and returns the named component.
    private static ComponentSave CreateProject(string elementName)
    {
        GumProjectSave project = new GumProjectSave();

        ComponentSave baseComponent = AddComponent(project, "Base", "Container");
        StateSaveCategory look = new StateSaveCategory { Name = "Look" };
        look.States.Add(CreateWidthState(baseComponent, "Wide", 77));
        look.States.Add(CreateWidthState(baseComponent, "Narrow", 5));
        baseComponent.Categories.Add(look);
        AddAnimations(project, baseComponent, ("Grow", "Look/Wide"), ("Pulse", "Look/Wide"));

        ComponentSave mid = AddComponent(project, "Mid", "Base");
        AddAnimations(project, mid, ("Pulse", "Look/Narrow"));

        AddComponent(project, "Leaf", "Mid");

        ObjectFinder.Self.GumProjectSave = project;
        project.Initialize();
        return ObjectFinder.Self.GetComponent(elementName)!;
    }

    private static ComponentSave AddComponent(GumProjectSave project, string name, string baseType)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = baseType };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        project.Components.Add(component);
        project.ComponentReferences.Add(new ElementReference { Name = name, ElementType = ElementType.Component });
        return component;
    }

    private static StateSave CreateWidthState(ElementSave element, string name, float width)
    {
        StateSave state = new StateSave { Name = name, ParentContainer = element };
        state.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = width, SetsValue = true });
        return state;
    }

    private static void AddAnimations(GumProjectSave project, ElementSave element, params (string Name, string State)[] animations)
    {
        ElementAnimationsSave elementAnimations = new ElementAnimationsSave { ElementName = element.Name };
        foreach ((string name, string state) in animations)
        {
            AnimationSave animation = new AnimationSave { Name = name };
            animation.States.Add(new AnimatedStateSave { StateName = state, Time = 0 });
            animation.States.Add(new AnimatedStateSave { StateName = state, Time = 1 });
            elementAnimations.Animations.Add(animation);
        }
        project.ElementAnimations.Add(elementAnimations);
    }
}
