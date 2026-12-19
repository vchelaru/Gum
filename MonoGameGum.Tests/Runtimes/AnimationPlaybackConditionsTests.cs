using FlatRedBall.Glue.StateInterpolation;
using System.Collections.Generic;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Forms.Controls;
using Gum.Graphics.Animation;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.StateAnimation.Runtime;
using Gum.StateAnimation.SaveClasses;
using Gum.Wireframe;
using GumRuntime;
using Microsoft.Xna.Framework;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Whether a playing animation keeps advancing under the conditions a game puts its elements in:
/// hidden, detached, layout suspended, disabled, clipped, rendered to a target, or in the popup and modal roots.
/// Each state-animation case runs for every way an animation reaches the element.
/// </summary>
public class AnimationPlaybackConditionsTests : BaseTestClass
{
    public enum Driver
    {
        // PlayAnimation(AnimationRuntime) on an element built in code.
        Runtime,
        // PlayAnimation("Move") on a visual a Fully In Code generated class builds.
        Generated,
        // PlayAnimation("Move") on a visual built from the save data.
        SaveBuilt
    }

    #region Helpers

    private static void AddMoveCategory(GraphicalUiElement target)
    {
        StateSaveCategory category = new() { Name = "Move" };
        StateSave from = new() { Name = "From" };
        from.Variables.Add(new VariableSave { Name = "X", Value = 0f });
        category.States.Add(from);
        StateSave to = new() { Name = "To" };
        to.Variables.Add(new VariableSave { Name = "X", Value = 100f });
        category.States.Add(to);
        target.Categories["Move"] = category;
    }

    // X goes 0 to 100 over one second.
    private static AnimationRuntime CreateMoveAnimation(GraphicalUiElement target)
    {
        AddMoveCategory(target);
        AnimationRuntime animation = new() { Name = "Move" };
        animation.Keyframes.Add(new KeyframeRuntime
        {
            Time = 0,
            StateName = "Move/From",
            InterpolationType = InterpolationType.Linear
        });
        animation.Keyframes.Add(new KeyframeRuntime { Time = 1, StateName = "Move/To" });
        return animation;
    }

    private static ComponentSave CreateMoverComponentInProject()
    {
        ComponentSave component = new() { Name = "Mover", BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        StateSaveCategory category = new() { Name = "Move" };
        StateSave from = new() { Name = "From", ParentContainer = component };
        from.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 0f, SetsValue = true });
        category.States.Add(from);
        StateSave to = new() { Name = "To", ParentContainer = component };
        to.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = 100f, SetsValue = true });
        category.States.Add(to);
        component.Categories.Add(category);

        GumProjectSave project = new();
        project.Components.Add(component);
        project.ComponentReferences.Add(new ElementReference { Name = component.Name, ElementType = ElementType.Component });

        AnimationSave move = new() { Name = "Move" };
        move.States.Add(new AnimatedStateSave { StateName = "Move/From", Time = 0, InterpolationType = InterpolationType.Linear });
        move.States.Add(new AnimatedStateSave { StateName = "Move/To", Time = 1 });
        ElementAnimationsSave animations = new() { ElementName = component.Name };
        animations.Animations.Add(move);
        project.ElementAnimations.Add(animations);

        ObjectFinder.Self.GumProjectSave = project;
        project.Initialize();
        return component;
    }

    // The element and the call that starts its Move animation.
    private static (GraphicalUiElement Element, Action Play) CreateMover(Driver driver)
    {
        switch (driver)
        {
            case Driver.Runtime:
                {
                    ContainerRuntime element = new();
                    AnimationRuntime animation = CreateMoveAnimation(element);
                    return (element, () => element.PlayAnimation(animation));
                }
            case Driver.Generated:
                {
                    ComponentSave component = CreateMoverComponentInProject();
                    // What a Fully In Code generated constructor does with its root visual.
                    ContainerRuntime element = new();
                    element.Tag = component;
                    element.ElementSave = component;
                    element.AddStatesAndCategoriesRecursivelyToGue(component);
                    return (element, () => element.PlayAnimation("Move"));
                }
            default:
                {
                    ComponentSave component = CreateMoverComponentInProject();
                    GraphicalUiElement element = component.ToGraphicalUiElement();
                    return (element, () => element.PlayAnimation("Move"));
                }
        }
    }

    private static void RunFrames(GraphicalUiElement root, int frameCount, double secondDifference)
    {
        for (int i = 0; i < frameCount; i++)
        {
            root.AnimateSelf(secondDifference);
        }
    }

    private static double s_totalSeconds;

    // One GumService frame that advances by the given number of seconds.
    private static void UpdateGumService(double secondDifference)
    {
        s_totalSeconds += secondDifference;
        Gum.GumService.Default.Update(new GameTime(
            TimeSpan.FromSeconds(s_totalSeconds), TimeSpan.FromSeconds(secondDifference)));
    }

    private static Sprite CreateAnimatingSprite()
    {
        AnimationChain chain = new() { Name = "Chain", Loop = true };
        chain.Add(new AnimationFrame { FrameLength = 10 });
        AnimationChainList chains = new() { chain };
        Sprite sprite = new(null);
        sprite.AnimationLogic.AnimationChains = chains;
        sprite.Animate = true;
        return sprite;
    }

    #endregion

    #region Visibility

    [Theory]
    [InlineData(Driver.Runtime)]
    [InlineData(Driver.Generated)]
    [InlineData(Driver.SaveBuilt)]
    public void StateAnimation_ShouldAdvance_WhenElementIsHiddenBeforePlaying(Driver driver)
    {
        ContainerRuntime root = new();
        (GraphicalUiElement element, Action play) = CreateMover(driver);
        root.AddChild(element);
        element.Visible = false;
        RunFrames(root, 2, 0.1);

        play();
        RunFrames(root, 1, 0.5);

        element.X.ShouldBe(50, 0.01f);
    }

    [Theory]
    [InlineData(Driver.Runtime)]
    [InlineData(Driver.Generated)]
    [InlineData(Driver.SaveBuilt)]
    public void StateAnimation_ShouldAdvance_WhenElementIsHiddenWhilePlaying(Driver driver)
    {
        ContainerRuntime root = new();
        (GraphicalUiElement element, Action play) = CreateMover(driver);
        root.AddChild(element);
        play();
        RunFrames(root, 1, 0.25);

        element.Visible = false;
        RunFrames(root, 1, 0.25);

        element.X.ShouldBe(50, 0.01f);
    }

    [Theory]
    [InlineData(Driver.Runtime)]
    [InlineData(Driver.Generated)]
    [InlineData(Driver.SaveBuilt)]
    public void StateAnimation_ShouldAdvance_WhenGrandparentIsHidden(Driver driver)
    {
        ContainerRuntime root = new();
        ContainerRuntime grandparent = new();
        ContainerRuntime parent = new();
        (GraphicalUiElement element, Action play) = CreateMover(driver);
        root.AddChild(grandparent);
        grandparent.AddChild(parent);
        parent.AddChild(element);
        grandparent.Visible = false;
        RunFrames(root, 2, 0.1);

        play();
        RunFrames(root, 1, 0.5);

        element.X.ShouldBe(50, 0.01f);
    }

    [Fact]
    public void StateAnimation_ShouldPlayASecondAnimation_WhenTheFirstFinishedWhileHidden()
    {
        ContainerRuntime root = new();
        ContainerRuntime element = new();
        root.AddChild(element);
        AnimationRuntime animation = CreateMoveAnimation(element);
        element.Visible = false;
        element.PlayAnimation(animation);
        RunFrames(root, 3, 0.5);
        element.AnimationController.IsStopped.ShouldBeTrue();
        RunFrames(root, 2, 0.1);

        element.PlayAnimation(animation);
        RunFrames(root, 1, 0.25);

        element.X.ShouldBe(25, 0.01f);
    }

    [Fact]
    public void StateAnimation_ShouldRaiseNamedEvent_WhenElementIsHidden()
    {
        ContainerRuntime root = new();
        ContainerRuntime element = new();
        root.AddChild(element);
        AnimationRuntime animation = CreateMoveAnimation(element);
        animation.Keyframes.Add(new KeyframeRuntime { Time = 0.25f, EventName = "Halfway" });
        List<string> raised = new();
        element.AnimationController.NamedEventOccurred += args => raised.Add(args.Name);
        element.Visible = false;

        element.PlayAnimation(animation);
        RunFrames(root, 2, 0.25);

        raised.ShouldBe(new[] { "Halfway" });
    }

    [Fact]
    public void Chain_ShouldAdvance_WhenAHiddenParentsStateAnimationShowsIt()
    {
        ContainerRuntime root = new();
        ContainerRuntime parent = new();
        Sprite sprite = CreateAnimatingSprite();
        GraphicalUiElement child = new(sprite) { Name = "Child" };
        root.AddChild(parent);
        parent.AddChild(child);
        child.Visible = false;
        StateSaveCategory category = new() { Name = "Reveal" };
        StateSave shown = new() { Name = "Shown" };
        shown.Variables.Add(new VariableSave { Name = "Child.Visible", Value = true });
        category.States.Add(shown);
        parent.Categories["Reveal"] = category;
        AnimationRuntime reveal = new() { Name = "Reveal" };
        reveal.Keyframes.Add(new KeyframeRuntime { Time = 0, StateName = "Reveal/Shown" });
        reveal.Keyframes.Add(new KeyframeRuntime { Time = 1, StateName = "Reveal/Shown" });
        parent.Visible = false;
        RunFrames(root, 2, 0.1);

        parent.PlayAnimation(reveal);
        RunFrames(root, 1, 0.1);
        child.Visible.ShouldBeTrue();
        parent.Visible = true;
        RunFrames(root, 2, 0.1);

        sprite.AnimationLogic.TimeIntoAnimation.ShouldBeGreaterThan(0);
    }

    #endregion

    #region Tree membership

    [Theory]
    [InlineData(Driver.Runtime)]
    [InlineData(Driver.Generated)]
    [InlineData(Driver.SaveBuilt)]
    public void StateAnimation_ShouldAdvance_WhenPlayedBeforeTheElementIsInTheTree(Driver driver)
    {
        ContainerRuntime root = new();
        RunFrames(root, 2, 0.1);
        (GraphicalUiElement element, Action play) = CreateMover(driver);

        play();
        root.AddChild(element);
        RunFrames(root, 1, 0.5);

        element.X.ShouldBe(50, 0.01f);
    }

    [Theory]
    [InlineData(Driver.Runtime)]
    [InlineData(Driver.Generated)]
    [InlineData(Driver.SaveBuilt)]
    public void StateAnimation_ShouldResume_WhenElementIsRemovedAndAddedBack(Driver driver)
    {
        ContainerRuntime root = new();
        ContainerRuntime parent = new();
        root.AddChild(parent);
        (GraphicalUiElement element, Action play) = CreateMover(driver);
        parent.AddChild(element);
        play();
        RunFrames(root, 1, 0.25);
        parent.RemoveChild(element);
        RunFrames(root, 3, 0.25);

        parent.AddChild(element);
        RunFrames(root, 1, 0.25);

        element.X.ShouldBe(50, 0.01f);
    }

    [Fact]
    public void StateAnimation_ShouldResume_WhenParentIsRemovedAndAddedBack()
    {
        ContainerRuntime root = new();
        ContainerRuntime parent = new();
        ContainerRuntime element = new();
        root.AddChild(parent);
        parent.AddChild(element);
        element.PlayAnimation(CreateMoveAnimation(element));
        RunFrames(root, 1, 0.25);
        root.RemoveChild(parent);
        RunFrames(root, 3, 0.25);

        root.AddChild(parent);
        RunFrames(root, 1, 0.25);

        element.X.ShouldBe(50, 0.01f);
    }

    #endregion

    #region Layout, enabled state and rendering containers

    [Fact]
    public void StateAnimation_ShouldAdvance_WhenParentLayoutIsSuspended()
    {
        ContainerRuntime root = new();
        ContainerRuntime parent = new();
        ContainerRuntime element = new();
        root.AddChild(parent);
        parent.AddChild(element);
        parent.SuspendLayout(recursive: true);

        element.PlayAnimation(CreateMoveAnimation(element));
        RunFrames(root, 1, 0.5);

        element.X.ShouldBe(50, 0.01f);
    }

    [Fact]
    public void StateAnimation_ShouldAdvance_WhenAllLayoutIsSuspended()
    {
        ContainerRuntime root = new();
        ContainerRuntime element = new();
        root.AddChild(element);
        GraphicalUiElement.IsAllLayoutSuspended = true;

        element.PlayAnimation(CreateMoveAnimation(element));
        RunFrames(root, 1, 0.5);

        element.X.ShouldBe(50, 0.01f);
    }

    [Fact]
    public void StateAnimation_ShouldAdvance_WhenParentIsDisabled()
    {
        ContainerRuntime root = new();
        InteractiveGue parent = new(new InvisibleRenderable());
        ContainerRuntime element = new();
        root.AddChild(parent);
        parent.AddChild(element);
        parent.IsEnabled = false;

        element.PlayAnimation(CreateMoveAnimation(element));
        RunFrames(root, 1, 0.5);

        element.X.ShouldBe(50, 0.01f);
    }

    [Fact]
    public void StateAnimation_ShouldAdvance_WhenItsFormsControlIsDisabled()
    {
        ContainerRuntime root = new();
        Button button = new();
        root.AddChild(button.Visual);
        button.IsEnabled = false;

        button.Visual.PlayAnimation(CreateMoveAnimation(button.Visual));
        RunFrames(root, 1, 0.5);

        button.Visual.X.ShouldBe(50, 0.01f);
    }

    [Fact]
    public void StateAnimation_ShouldAdvance_WhenParentClipsChildren()
    {
        ContainerRuntime root = new();
        ContainerRuntime parent = new() { ClipsChildren = true };
        ContainerRuntime element = new();
        root.AddChild(parent);
        parent.AddChild(element);

        element.PlayAnimation(CreateMoveAnimation(element));
        RunFrames(root, 1, 0.5);

        element.X.ShouldBe(50, 0.01f);
    }

    [Fact]
    public void StateAnimation_ShouldAdvance_WhenParentIsARenderTarget()
    {
        ContainerRuntime root = new();
        ContainerRuntime parent = new() { IsRenderTarget = true };
        ContainerRuntime element = new();
        root.AddChild(parent);
        parent.AddChild(element);

        element.PlayAnimation(CreateMoveAnimation(element));
        RunFrames(root, 1, 0.5);

        element.X.ShouldBe(50, 0.01f);
    }

    [Fact]
    public void Chain_ShouldAdvance_WhenParentIsARenderTarget()
    {
        ContainerRuntime root = new();
        ContainerRuntime parent = new() { IsRenderTarget = true };
        Sprite sprite = CreateAnimatingSprite();
        root.AddChild(parent);
        parent.AddChild(new GraphicalUiElement(sprite));

        RunFrames(root, 2, 0.1);

        sprite.AnimationLogic.TimeIntoAnimation.ShouldBe(0.2, 0.0001);
    }

    #endregion

    #region GumService roots

    [Theory]
    [InlineData(Driver.Runtime)]
    [InlineData(Driver.Generated)]
    [InlineData(Driver.SaveBuilt)]
    public void StateAnimation_ShouldAdvance_WhenHiddenUnderRootAndGumServiceUpdates(Driver driver)
    {
        (GraphicalUiElement element, Action play) = CreateMover(driver);
        Gum.GumService.Default.Root.AddChild(element);
        element.Visible = false;

        play();
        UpdateGumService(0.5);

        element.X.ShouldBe(50, 0.01f);
    }

    [Theory]
    [InlineData(Driver.Runtime)]
    [InlineData(Driver.Generated)]
    [InlineData(Driver.SaveBuilt)]
    public void StateAnimation_ShouldAdvance_WhenInPopupRootAndGumServiceUpdates(Driver driver)
    {
        (GraphicalUiElement element, Action play) = CreateMover(driver);
        Gum.GumService.Default.PopupRoot.AddChild(element);

        play();
        UpdateGumService(0.5);

        element.X.ShouldBe(50, 0.01f);
    }

    [Theory]
    [InlineData(Driver.Runtime)]
    [InlineData(Driver.Generated)]
    [InlineData(Driver.SaveBuilt)]
    public void StateAnimation_ShouldAdvance_WhenInModalRootAndGumServiceUpdates(Driver driver)
    {
        (GraphicalUiElement element, Action play) = CreateMover(driver);
        Gum.GumService.Default.ModalRoot.AddChild(element);

        play();
        UpdateGumService(0.5);

        element.X.ShouldBe(50, 0.01f);
    }

    [Fact]
    public void Chain_ShouldAdvance_WhenInPopupRootAndGumServiceUpdates()
    {
        Sprite sprite = CreateAnimatingSprite();
        Gum.GumService.Default.PopupRoot.AddChild(new GraphicalUiElement(sprite));

        UpdateGumService(0.1);
        UpdateGumService(0.1);

        sprite.AnimationLogic.TimeIntoAnimation.ShouldBe(0.2, 0.0001);
    }

    [Fact]
    public void Chain_ShouldAdvance_WhenInModalRootAndGumServiceUpdates()
    {
        Sprite sprite = CreateAnimatingSprite();
        Gum.GumService.Default.ModalRoot.AddChild(new GraphicalUiElement(sprite));

        UpdateGumService(0.1);
        UpdateGumService(0.1);

        sprite.AnimationLogic.TimeIntoAnimation.ShouldBe(0.2, 0.0001);
    }

    #endregion
}
