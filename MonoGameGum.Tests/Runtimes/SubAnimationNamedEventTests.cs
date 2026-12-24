using Gum.GueDeriving;
using Gum.StateAnimation.Runtime;
using MonoGameGum.TestsCommon;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// Named events of the animations an animation plays are raised with its own, in time order (#9749). Each event is
/// written as Name@Time, the time being the one on the played animation's timeline.
/// </summary>
public class SubAnimationNamedEventTests : BaseTestClass
{
    private readonly ContainerRuntime _element = new ContainerRuntime { Name = "Root" };

    public SubAnimationNamedEventTests()
    {
        _element.AddChild(new ContainerRuntime { Name = "Box" });
    }

    // The outer animation is 1 second long with Outer at 0.75. The inner one is 0.5 seconds with Inner at 0.25.
    [Theory]
    [InlineData("Move")]
    [InlineData("Box.Move")]
    public void Update_LoopingAnimationWithASubAnimation_RaisesBothOncePerLoop(string subAnimationName)
    {
        AnimationRuntime outer = Create(1f, loops: true, ("Outer", 0.75f));
        Add(outer, 0f, subAnimationName, Create(0.5f, loops: false, ("Inner", 0.25f)));

        foreach (double step in new[] { 0.1, 0.25, 0.7, 3 })
        {
            Play(outer, seconds: 3, step).ShouldBe("Inner@0.25 Outer@0.75 Inner@0.25 Outer@0.75 Inner@0.25 Outer@0.75", "step " + step);
        }
    }

    [Fact]
    public void Update_SubAnimationThatStartsPartway_RaisesItsEventAtTheTimeOfThePlayedAnimation()
    {
        AnimationRuntime outer = Create(1f, loops: false);
        Add(outer, 0.5f, "Move", Create(0.5f, loops: false, ("Inner", 0.25f)));

        Play(outer, seconds: 0.7, step: 0.1).ShouldBe("");
        Play(outer, seconds: 1, step: 0.1).ShouldBe("Inner@0.75");
    }

    [Fact]
    public void Update_TwoLevelsDeep_RaisesTheInnermostEvent()
    {
        AnimationRuntime middle = Create(0.5f, loops: false, ("Middle", 0.125f));
        Add(middle, 0.125f, "Move", Create(0.25f, loops: false, ("Inner", 0.125f)));
        AnimationRuntime outer = Create(1f, loops: true);
        Add(outer, 0.25f, "Middle", middle);

        Play(outer, seconds: 2, step: 0.1).ShouldBe("Middle@0.375 Inner@0.5 Middle@0.375 Inner@0.5");
        Play(outer, seconds: 2, step: 2).ShouldBe("Middle@0.375 Inner@0.5 Middle@0.375 Inner@0.5");
    }

    [Fact]
    public void Update_LoopingSubAnimation_RaisesItsEventOnEachOfItsLoopsAndStartsOverWithTheOuterOne()
    {
        // 0.4 seconds fits two and a half times, so the last loop is cut before its event at 0.3.
        AnimationRuntime outer = Create(1f, loops: true);
        Add(outer, 0f, "Move", Create(0.4f, loops: true, ("Inner", 0.3f)));

        foreach (double step in new[] { 0.05, 2 })
        {
            Play(outer, seconds: 2, step).ShouldBe("Inner@0.3 Inner@0.7 Inner@0.3 Inner@0.7", "step " + step);
        }
    }

    [Fact]
    public void Update_LoopingSubAnimationOfOneThatEnds_StopsWithThePlayedAnimation()
    {
        AnimationRuntime outer = Create(1f, loops: false);
        Add(outer, 0f, "Move", Create(0.25f, loops: true, ("Inner", 0.125f)));

        Play(outer, seconds: 3, step: 3).ShouldBe("Inner@0.125 Inner@0.375 Inner@0.625 Inner@0.875");
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.25)]
    [InlineData(2.0)]
    public void Update_EventsAtTheStartAndTheEnd_AreRaisedOnEachLoop(double step)
    {
        AnimationRuntime outer = Create(1f, loops: true, ("Start", 0f), ("End", 1f));
        Add(outer, 0f, "Move", Create(1f, loops: false, ("InnerStart", 0f), ("InnerEnd", 1f)));

        // The start of the third loop is reached at 2 seconds.
        Play(outer, seconds: 2, step).ShouldBe(
            "Start@0 InnerStart@0 End@1 InnerEnd@1 Start@0 InnerStart@0 End@1 InnerEnd@1 Start@0 InnerStart@0");
    }

    [Fact]
    public void Update_LoopingSubAnimationWithAnEventAtItsStart_RaisesItOnceWhereTheOuterLoopRestarts()
    {
        AnimationRuntime outer = Create(1f, loops: true);
        Add(outer, 0f, "Move", Create(0.5f, loops: true, ("Inner", 0f)));

        Play(outer, seconds: 1.75, step: 0.25).ShouldBe("Inner@0 Inner@0.5 Inner@0 Inner@0.5");
        Play(outer, seconds: 1.75, step: 1.75).ShouldBe("Inner@0 Inner@0.5 Inner@0 Inner@0.5");
    }

    // Times that have no exact float, whose sums differ from the length by a rounding error.
    [Theory]
    [InlineData(0.1f, 0.2f)]
    [InlineData(0.3f, 0.4f)]
    [InlineData(0.7f, 0.1f)]
    [InlineData(1.1f, 2.2f)]
    [InlineData(33.3f, 0.7f)]
    public void Update_EventAtTheEndOfASubAnimationThatEndsTheOuterOne_IsRaisedOnce(float start, float length)
    {
        foreach (bool loops in new[] { false, true })
        {
            AnimationRuntime outer = new AnimationRuntime { Name = "Outer", Loops = loops };
            Add(outer, start, "Move", Create(length, loops: false, ("End", length)));

            Play(outer, seconds: outer.Length, step: outer.Length).ShouldStartWith("End@");
            Play(outer, seconds: outer.Length * 1.01, step: outer.Length / 7).Split(' ').Length.ShouldBe(1);
        }
    }

    [Fact]
    public void Update_LoopingSubAnimationThatFillsTheOuterOne_DoesNotStartAnExtraLoop()
    {
        foreach (float length in new[] { 0.1f, 0.3f, 0.7f, 1.1f })
        {
            AnimationRuntime outer = Create(length * 3, loops: true);
            Add(outer, 0f, "Move", Create(length, loops: true, ("Start", 0f)));

            Play(outer, seconds: outer.Length * 1.9, step: length / 3).Split(' ').Length.ShouldBe(6, "length " + length);
        }
    }

    [Fact]
    public void Update_SeveralEventsInOneTick_AreRaisedInTimeOrder()
    {
        AnimationRuntime outer = Create(1f, loops: false, ("D", 0.9f), ("B", 0.3f));
        AnimationRuntime move = Create(0.5f, loops: false, ("Hit", 0.125f));
        Add(outer, 0.5f, "Move", move);
        Add(outer, 0f, "Move", move);

        Play(outer, seconds: 1, step: 1).ShouldBe("Hit@0.125 B@0.3 Hit@0.625 D@0.9");
    }

    [Fact]
    public void Update_SubAnimationThatWasNotFound_RaisesOnlyTheOuterEvents()
    {
        AnimationRuntime outer = Create(1f, loops: false, ("Outer", 0.5f));
        outer.Keyframes.Add(new KeyframeRuntime { Time = 0, AnimationName = "Gone.Move" });

        Play(outer, seconds: 1, step: 0.1).ShouldBe("Outer@0.5");
    }

    [Fact]
    public void Restart_AnimationWithAnEventAtItsStart_RaisesItAgain()
    {
        AnimationController controller = new AnimationController();
        List<string> raised = Listen(controller);
        controller.Play(Create(1f, loops: false, ("Start", 0f)));
        controller.Update(0, _element);
        controller.Update(0, _element);
        controller.Update(0.5, _element);
        raised.Count.ShouldBe(1);

        controller.Restart();
        controller.Update(0.1, _element);

        raised.Count.ShouldBe(2);
    }

    [Fact]
    public void Update_HandlerPlaysAnotherAnimation_StillRaisesTheRestAndStartsTheNewOne()
    {
        AnimationController controller = new AnimationController();
        AnimationRuntime next = Create(1f, loops: false, ("Next", 0f));
        AnimationRuntime first = Create(1f, loops: false, ("A", 0.25f), ("B", 0.5f));
        List<string> raised = Listen(controller);
        controller.NamedEventOccurred += args =>
        {
            if (args.Name == "A")
            {
                controller.Play(next);
                controller.Update(0.1, _element);
            }
        };
        controller.Play(first);

        controller.Update(0.75, _element);

        raised.ShouldBe(new[] { "A@0.25", "Next@0", "B@0.5" });
        controller.CurrentAnimation.ShouldBeSameAs(next);
        controller.CurrentTime.ShouldBe(0.1, 0.0001);
    }

    [Fact]
    public void Update_NoEventDueInTheTick_AllocatesTheSameWithAndWithoutAListener()
    {
        AnimationRuntime outer = Create(1f, loops: true, ("Outer", 0.75f));
        Add(outer, 0f, "Move", Create(0.5f, loops: true, ("Inner", 0.25f)));
        AnimationController silent = new AnimationController();
        AnimationController heard = new AnimationController();
        int raised = 0;
        heard.NamedEventOccurred += _ => raised++;

        double without = MeasureTicks(silent, outer);
        double with = MeasureTicks(heard, outer);

        raised.ShouldBe(0);
        with.ShouldBe(without);
    }

    private double MeasureTicks(AnimationController controller, AnimationRuntime animation)
    {
        controller.Play(animation);
        return AllocationMeasurer.Measure(() => controller.Update(0.0001, _element),
            warmupIterations: 50, measuredIterations: 200).BytesPerIteration;
    }

    // Plays for exactly the given seconds in steps, the last one shorter when they do not divide.
    private string Play(AnimationRuntime animation, double seconds, double step)
    {
        AnimationController controller = new AnimationController();
        List<string> raised = Listen(controller);
        controller.Play(animation);
        for (int i = 1; controller.IsPlaying && controller.CurrentTime < seconds; i++)
        {
            controller.Update(Math.Min(i * step, seconds) - controller.CurrentTime, _element);
        }
        return string.Join(" ", raised);
    }

    private static List<string> Listen(AnimationController controller)
    {
        List<string> raised = new List<string>();
        controller.NamedEventOccurred += args =>
            raised.Add(args.Name + "@" + Math.Round(args.Time, 4).ToString(CultureInfo.InvariantCulture));
        return raised;
    }

    // An animation of the given length with events and no states.
    private static AnimationRuntime Create(float length, bool loops, params (string Name, float Time)[] events)
    {
        AnimationRuntime animation = new AnimationRuntime { Name = "Move", Loops = loops };
        animation.Keyframes.AddRange(events.Select(item => new KeyframeRuntime { EventName = item.Name, Time = item.Time }));
        animation.Keyframes.Add(new KeyframeRuntime { StateName = "Missing/End", Time = length });
        return animation;
    }

    private static void Add(AnimationRuntime outer, float time, string name, AnimationRuntime subAnimation) =>
        outer.Keyframes.Add(new KeyframeRuntime { Time = time, AnimationName = name, SubAnimation = subAnimation });
}
