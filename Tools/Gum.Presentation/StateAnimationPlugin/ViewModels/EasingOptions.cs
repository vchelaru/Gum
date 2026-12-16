using FlatRedBall.Glue.StateInterpolation;
using System.Collections.Generic;

namespace StateAnimationPlugin.ViewModels;

/// <summary>What the keyframe Easing row offers: the interpolation types in picker order, and the directions.</summary>
public static class EasingOptions
{
    /// <summary>
    /// Every interpolation type, in picker order: the two without a direction, then the curves from
    /// gentlest to strongest, then the ones that overshoot.
    /// </summary>
    public static IReadOnlyList<InterpolationType> InterpolationTypes { get; } = new[]
    {
        InterpolationType.Instant,
        InterpolationType.Linear,
        InterpolationType.Sinusoidal,
        InterpolationType.Quadratic,
        InterpolationType.Cubic,
        InterpolationType.Quartic,
        InterpolationType.Quintic,
        InterpolationType.Exponential,
        InterpolationType.Circular,
        InterpolationType.Back,
        InterpolationType.Elastic,
        InterpolationType.Bounce,
    };

    /// <summary>The directions, in toggle order.</summary>
    public static IReadOnlyList<Easing> Directions { get; } = new[] { Easing.In, Easing.Out, Easing.InOut };

    /// <summary>True when <paramref name="type"/> uses a direction; Instant and Linear ignore it.</summary>
    public static bool HasDirection(InterpolationType type) =>
        type != InterpolationType.Instant && type != InterpolationType.Linear;

    /// <summary>The toggle text for <paramref name="easing"/>.</summary>
    public static string DirectionName(Easing easing) => easing == Easing.InOut ? "In-Out" : easing.ToString();
}
