using FlatRedBall.Glue.StateInterpolation;
using Gum.ToolStates;
using Gum.Wireframe;
using Moq;
using Shouldly;
using StateAnimationPlugin.ViewModels;

namespace Gum.Presentation.Tests;

/// <summary>
/// Pins which keyframe a state keyframe's easing runs toward: the next keyframe in the same category
/// track, as <c>AnimationRuntime</c> builds its tracks.
/// </summary>
public class AnimationViewModelTransitionTests
{
    private readonly ISelectedState _selectedState = Mock.Of<ISelectedState>();
    private readonly IWireframeObjectManager _wireframeObjectManager = Mock.Of<IWireframeObjectManager>();

    [Fact]
    public void TransitionTarget_IsTheNextKeyframeInTheSameCategory_AcrossInterleavedTracks()
    {
        AnimatedKeyframeViewModel offScreen = State("Slide/OffScreen", 0);
        AnimatedKeyframeViewModel dim = State("Tint/Dim", 1);
        AnimatedKeyframeViewModel playSound = new AnimatedKeyframeViewModel { EventName = "PlaySound", Time = 1.5f };
        AnimatedKeyframeViewModel onScreen = State("Slide/OnScreen", 2);
        AnimatedKeyframeViewModel bright = State("Tint/Bright", 3);

        CreateAnimation(offScreen, dim, playSound, onScreen, bright);

        offScreen.TransitionTarget.ShouldBe(onScreen);
        offScreen.TransitionText.ShouldBe("Slide/OnScreen");
        offScreen.HasTransition.ShouldBeTrue();
        dim.TransitionTarget.ShouldBe(bright);
        onScreen.TransitionTarget.ShouldBeNull();
        onScreen.TransitionText.ShouldBe("None (last keyframe)");
        onScreen.HasTransition.ShouldBeFalse();
        playSound.HasTransition.ShouldBeFalse();
    }

    [Fact]
    public void TransitionTarget_IsNone_ForAnUncategorizedState_WhichNoTrackPlays()
    {
        AnimatedKeyframeViewModel defaultState = State("Default", 0);
        AnimatedKeyframeViewModel later = State("Default", 1);

        CreateAnimation(defaultState, later);

        defaultState.TransitionTarget.ShouldBeNull();
        defaultState.HasTransition.ShouldBeFalse();
        defaultState.TransitionText.ShouldBe("None (uncategorized states are not animated)");
    }

    [Fact]
    public void TransitionTarget_Follows_WhenAKeyframeMovesOrChangesCategory()
    {
        AnimatedKeyframeViewModel first = State("Slide/OffScreen", 0);
        AnimatedKeyframeViewModel second = State("Slide/OnScreen", 1);
        AnimatedKeyframeViewModel third = State("Slide/OffScreen", 2);
        AnimationViewModel animation = CreateAnimation(first, second, third);
        first.TransitionTarget.ShouldBe(second);

        second.Time = 3;
        first.TransitionTarget.ShouldBe(third);
        third.TransitionTarget.ShouldBe(second);

        third.StateName = "Tint/Dim";
        first.TransitionTarget.ShouldBe(second);
        third.TransitionTarget.ShouldBeNull();

        animation.Keyframes.Remove(second);
        first.TransitionTarget.ShouldBeNull();
    }

    [Fact]
    public void EasingOptions_ListEveryTypeOnce_AndOnlyCurvedTypesTakeADirection()
    {
        EasingOptions.InterpolationTypes.ShouldBe(Enum.GetValues<InterpolationType>(), ignoreOrder: true);
        EasingOptions.InterpolationTypes.Take(2).ShouldBe(new[] { InterpolationType.Instant, InterpolationType.Linear });
        EasingOptions.Directions.ShouldBe(new[] { Easing.In, Easing.Out, Easing.InOut });
        EasingOptions.DirectionName(Easing.InOut).ShouldBe("In-Out");

        AnimatedKeyframeViewModel keyframe = State("Slide/OffScreen", 0);
        keyframe.InterpolationType = InterpolationType.Quadratic;
        keyframe.IsDirectionEnabled.ShouldBeTrue();
        keyframe.InterpolationType = InterpolationType.Linear;
        keyframe.IsDirectionEnabled.ShouldBeFalse();
        keyframe.InterpolationType = InterpolationType.Instant;
        keyframe.IsDirectionEnabled.ShouldBeFalse();
    }

    [Fact]
    public void StatePickerRows_ListUncategorizedStatesFirst_ThenEachCategoryUnderAHeader()
    {
        List<string> available = new List<string> { "Default", "Slide/OffScreen", "Slide/OnScreen", "Tint/Dim", "Slide/Gone" };

        IReadOnlyList<StatePickerRow> rows = StatePickerRow.Build(available);

        rows.Select(row => (row.Text, row.StateName, row.IsHeader)).ShouldBe(new (string, string?, bool)[]
        {
            ("Default", "Default", false),
            ("Slide", null, true),
            ("OffScreen", "Slide/OffScreen", false),
            ("OnScreen", "Slide/OnScreen", false),
            ("Gone", "Slide/Gone", false),
            ("Tint", null, true),
            ("Dim", "Tint/Dim", false),
        });
    }

    private static AnimatedKeyframeViewModel State(string stateName, float time) =>
        new AnimatedKeyframeViewModel { StateName = stateName, Time = time, HasValidState = true };

    private AnimationViewModel CreateAnimation(params AnimatedKeyframeViewModel[] keyframes)
    {
        AnimationViewModel animation = new AnimationViewModel(_selectedState, _wireframeObjectManager);
        foreach (AnimatedKeyframeViewModel keyframe in keyframes)
        {
            animation.Keyframes.Add(keyframe);
        }
        return animation;
    }
}
