using FlatRedBall.Glue.StateInterpolation;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.StateAnimation.Runtime;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// An animation made only of other animations keeps the same amount of memory however long it plays, and what it
/// keeps between ticks never shows an old value (#9638).
/// </summary>
public class SubAnimationPlaybackTests : BaseTestClass
{
    private static ContainerRuntime BuildElement(params (string Name, float X)[] states)
    {
        ContainerRuntime element = new ContainerRuntime();
        StateSaveCategory category = new StateSaveCategory { Name = "C" };
        element.Categories["C"] = category;
        foreach ((string name, float x) in states)
        {
            StateSave state = new StateSave { Name = name };
            state.Variables.Add(new VariableSave { Name = "X", Type = "float", Value = x, SetsValue = true });
            category.States.Add(state);
        }
        return element;
    }

    private static AnimationRuntime Playing(string name, params (float Time, string State)[] keyframes)
    {
        AnimationRuntime animation = new AnimationRuntime { Name = name };
        foreach ((float time, string state) in keyframes)
        {
            animation.Keyframes.Add(new KeyframeRuntime { Time = time, StateName = state, InterpolationType = InterpolationType.Linear });
        }
        return animation;
    }

    private static AnimationRuntime Containing(string name, params (float Time, AnimationRuntime Animation)[] subAnimations)
    {
        AnimationRuntime animation = new AnimationRuntime { Name = name };
        foreach ((float time, AnimationRuntime subAnimation) in subAnimations)
        {
            animation.Keyframes.Add(new KeyframeRuntime { Time = time, AnimationName = subAnimation.Name, SubAnimation = subAnimation });
        }
        return animation;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ApplyAtTimeTo_AnimationMadeOnlyOfAnimations_TracksEachKeyframeOnce(bool loops)
    {
        ContainerRuntime element = BuildElement(("Start", 0f), ("End", 100f));
        AnimationRuntime move = Playing("Move", (0, "C/Start"), (1, "C/End"));
        AnimationRuntime middle = Containing("Middle", (0, move));
        AnimationRuntime outer = Containing("Outer", (0, middle), (0.5f, move));
        move.Loops = middle.Loops = outer.Loops = loops;
        outer.RefreshCumulativeStates(element);

        for (int i = 0; i < 300; i++)
        {
            outer.ApplyAtTimeTo(i / 60.0, element);
        }

        move.TrackedKeyframeCount.ShouldBe(2);
        middle.TrackedKeyframeCount.ShouldBe(0);
        outer.TrackedKeyframeCount.ShouldBe(0);
    }

    [Fact]
    public void RefreshCumulativeStates_CalledAgain_PlaysTheCurrentKeyframesOnly()
    {
        ContainerRuntime element = BuildElement(("Start", 0f), ("End", 100f), ("Far", 500f));
        AnimationRuntime move = Playing("Move", (0, "C/Start"), (1, "C/End"));
        AnimationRuntime outer = Containing("Outer", (0, move));
        outer.RefreshCumulativeStates(element);
        outer.ApplyAtTimeTo(0.5, element);
        element.X.ShouldBe(50f);

        move.Keyframes.RemoveAt(1);
        move.Keyframes.Add(new KeyframeRuntime { Time = 1, StateName = "C/Far", InterpolationType = InterpolationType.Linear });
        outer.RefreshCumulativeStates(element);
        outer.ApplyAtTimeTo(0.5, element);

        element.X.ShouldBe(250f);
        move.TrackedKeyframeCount.ShouldBe(2);
    }

    [Fact]
    public void ApplyAtTimeTo_AfterTheSubAnimationChanged_ShowsTheChange()
    {
        ContainerRuntime element = BuildElement(("Start", 0f), ("End", 100f));
        AnimationRuntime move = Playing("Move", (0, "C/Start"));
        AnimationRuntime outer = Containing("Outer", (0, move));
        outer.RefreshCumulativeStates(element);
        outer.ApplyAtTimeTo(0.5, element);
        element.X.ShouldBe(0f);

        // A keyframe added without another RefreshCumulativeStates.
        move.Keyframes.Add(new KeyframeRuntime { Time = 1, StateName = "C/End" });
        outer.ApplyAtTimeTo(0.5, element);
        element.X.ShouldBe(50f);

        // A state whose value changed.
        element.Categories["C"].States[1].Variables[0].Value = 300f;
        outer.ApplyAtTimeTo(0.5, element);
        element.X.ShouldBe(150f);

        // A keyframe moved to another category.
        StateSaveCategory other = new StateSaveCategory { Name = "D" };
        StateSave state = new StateSave { Name = "End" };
        state.Variables.Add(new VariableSave { Name = "Y", Type = "float", Value = 40f, SetsValue = true });
        other.States.Add(state);
        element.Categories["D"] = other;
        move.Keyframes[1].StateName = "D/End";
        outer.ApplyAtTimeTo(0.5, element);
        element.X.ShouldBe(0f);
        element.Y.ShouldBe(40f);
    }

    [Fact]
    public void ApplyAtTimeTo_KeyframesAddedAndRemovedWithoutARefresh_PlaysTheCurrentKeyframes()
    {
        ContainerRuntime element = BuildElement(("Start", 0f), ("End", 100f), ("Far", 500f));
        AnimationRuntime move = Playing("Move", (0, "C/Start"), (1, "C/End"));
        move.RefreshCumulativeStates(element);
        move.ApplyAtTimeTo(2, element);
        element.X.ShouldBe(100f);

        move.Keyframes.Add(new KeyframeRuntime { Time = 2, StateName = "C/Far", InterpolationType = InterpolationType.Linear });
        move.ApplyAtTimeTo(2, element);
        element.X.ShouldBe(500f);

        move.Keyframes.RemoveRange(1, 2);
        move.ApplyAtTimeTo(2, element);
        element.X.ShouldBe(0f);
    }

    [Fact]
    public void ApplyAtTimeTo_OneSubAnimationInTwoAnimationsOnTwoElements_KeepsEachOnesValues()
    {
        ContainerRuntime first = BuildElement(("Start", 0f), ("End", 100f));
        ContainerRuntime second = BuildElement(("Start", 1000f), ("End", 2000f));
        AnimationRuntime move = Playing("Move", (0, "C/Start"), (1, "C/End"));
        AnimationRuntime now = Containing("Now", (0, move));
        AnimationRuntime later = Containing("Later", (0.5f, move));
        now.RefreshCumulativeStates(first);
        later.RefreshCumulativeStates(second);

        StateSave kept = now.GetStateToSet(0.25, first);
        now.ApplyAtTimeTo(0.75, first);
        later.ApplyAtTimeTo(0.75, second);
        first.X.ShouldBe(75f);
        second.X.ShouldBe(1250f);

        now.ApplyAtTimeTo(1, first);
        first.X.ShouldBe(100f);
        kept.GetValue("X").ShouldBe(25f);
    }
}
