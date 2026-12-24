using FlatRedBall.Glue.StateInterpolation;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.StateAnimation.Runtime;
using MonoGameGum.TestsCommon;
using Shouldly;
using System;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>A looping animation plays its sub-animations again on every loop (#9744).</summary>
public class SubAnimationLoopTests : BaseTestClass
{
    private readonly ContainerRuntime _element;
    private readonly ContainerRuntime _box;

    public SubAnimationLoopTests()
    {
        _element = new ContainerRuntime { Name = "Root" };
        _box = new ContainerRuntime { Name = "Box" };
        _element.AddChild(_box);
        AddStates(_element, "Move", "X");
        AddStates(_element, "Own", "Y");
        AddStates(_box, "Move", "X");
    }

    // The sub-animation moves X from 0 to 100. The outer animation moves Y from 0 to 100 over ownLength.
    [Theory]
    // Shorter than the loop: plays, then stays at its end until the loop ends.
    [InlineData(1f, 0f, 0.5f, false, 1.25, 50f)]
    [InlineData(1f, 0f, 0.5f, false, 1.75, 100f)]
    // Longer than the outer animation's own keyframes, so the loop is as long as the sub-animation.
    [InlineData(1f, 0f, 2f, false, 2.5, 25f)]
    // Loops by itself, and starts over with the outer loop.
    [InlineData(1f, 0f, 0.4f, true, 0.5, 25f)]
    [InlineData(1f, 0f, 0.4f, true, 1.1, 25f)]
    // Starts partway through the loop.
    [InlineData(1f, 0.5f, 0.5f, false, 1.75, 50f)]
    // Exactly at the end of a loop, which is the start of the next one.
    [InlineData(1f, 0f, 0.5f, false, 1.0, 0f)]
    [InlineData(1f, 0f, 0.5f, false, 2.0, 0f)]
    // Several loops in one step.
    [InlineData(1f, 0f, 0.5f, false, 7.25, 50f)]
    public void ApplyAtTimeTo_LoopingAnimation_PlaysTheSubAnimationOnEachLoop(
        float ownLength, float start, float subLength, bool subLoops, double time, float expectedX)
    {
        AnimationRuntime outer = Outer(ownLength, start, "Move", Move(subLength, subLoops));

        outer.ApplyAtTimeTo(time, _element);

        _element.X.ShouldBe(expectedX, 0.01f);
        _element.Y.ShouldBe((float)Math.Min(time % outer.Length / ownLength, 1) * 100f, 0.01f);
    }

    [Fact]
    public void ApplyAtTimeTo_SecondLoopBeforeTheSubAnimationStarts_KeepsItsLastValue()
    {
        AnimationRuntime outer = Outer(1f, 0.5f, "Move", Move(0.5f));

        outer.ApplyAtTimeTo(0.9, _element);
        outer.ApplyAtTimeTo(1.25, _element);

        _element.X.ShouldBe(80f, 0.01f);
    }

    [Fact]
    public void ApplyAtTimeTo_TwoLevelsDeep_PlaysTheInnermostOnEachLoop()
    {
        AnimationRuntime middle = new AnimationRuntime { Name = "Middle" };
        middle.Keyframes.Add(new KeyframeRuntime { Time = 0.25f, AnimationName = "Move", SubAnimation = Move(0.5f) });
        AnimationRuntime outer = Outer(1f, 0f, "Middle", middle);

        outer.ApplyAtTimeTo(1.5, _element);

        _element.X.ShouldBe(50f, 0.01f);
    }

    [Fact]
    public void ApplyAtTimeTo_SubAnimationOfAnInstance_PlaysOnEachLoop()
    {
        AnimationRuntime outer = Outer(1f, 0f, "Box.Move", Move(0.5f));

        outer.ApplyAtTimeTo(1.25, _element);

        _box.X.ShouldBe(50f, 0.01f);
        _element.X.ShouldBe(0f);
    }

    [Fact]
    public void ApplyAtTimeTo_AnimationThatDoesNotLoop_LeavesTheSubAnimationAtItsEnd()
    {
        AnimationRuntime outer = Outer(1f, 0f, "Move", Move(0.5f));
        outer.Loops = false;

        outer.ApplyAtTimeTo(1.25, _element);

        _element.X.ShouldBe(100f);
    }

    [Fact]
    public void Update_LargeForwardStepThenBackwards_ShowsTheTimeInTheLoop()
    {
        AnimationController controller = new AnimationController();
        controller.Play(Outer(1f, 0f, "Move", Move(0.5f)));

        controller.Update(5.25, _element);
        _element.X.ShouldBe(50f, 0.01f);
        controller.Update(-0.125, _element);
        _element.X.ShouldBe(25f, 0.01f);
        controller.Update(-1, _element);
        _element.X.ShouldBe(25f, 0.01f);
    }

    [Fact]
    public void ApplyAtTimeTo_LoopingAnimation_AllocatesTheSameOnALaterLoop()
    {
        AnimationRuntime outer = Outer(1f, 0f, "Move", Move(0.5f));

        double firstLoop = AllocationMeasurer.Measure(() => outer.ApplyAtTimeTo(0.25, _element),
            warmupIterations: 50, measuredIterations: 200).BytesPerIteration;
        double laterLoop = AllocationMeasurer.Measure(() => outer.ApplyAtTimeTo(3.25, _element),
            warmupIterations: 50, measuredIterations: 200).BytesPerIteration;

        laterLoop.ShouldBe(firstLoop);
    }

    private static void AddStates(ContainerRuntime element, string category, string variable)
    {
        StateSaveCategory states = new StateSaveCategory { Name = category };
        foreach ((string name, float value) in new[] { ("Start", 0f), ("End", 100f) })
        {
            StateSave state = new StateSave { Name = name };
            state.Variables.Add(new VariableSave { Name = variable, Type = "float", Value = value, SetsValue = true });
            states.States.Add(state);
        }
        element.Categories[category] = states;
    }

    private static AnimationRuntime Move(float length, bool loops = false) => Playing("Move", length, loops);

    private static AnimationRuntime Playing(string category, float length, bool loops)
    {
        AnimationRuntime animation = new AnimationRuntime { Name = category, Loops = loops };
        animation.Keyframes.Add(new KeyframeRuntime { Time = 0, StateName = category + "/Start", InterpolationType = InterpolationType.Linear });
        animation.Keyframes.Add(new KeyframeRuntime { Time = length, StateName = category + "/End", InterpolationType = InterpolationType.Linear });
        return animation;
    }

    private static AnimationRuntime Outer(float ownLength, float start, string subAnimationName, AnimationRuntime subAnimation)
    {
        AnimationRuntime outer = Playing("Own", ownLength, loops: true);
        outer.Keyframes.Add(new KeyframeRuntime { Time = start, AnimationName = subAnimationName, SubAnimation = subAnimation });
        return outer;
    }
}
