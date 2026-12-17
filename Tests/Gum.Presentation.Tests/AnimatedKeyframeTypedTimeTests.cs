using System.Globalization;
using Shouldly;
using StateAnimationPlugin.ViewModels;

namespace Gum.Presentation.Tests;

/// <summary>Reading a time typed into the keyframe's Time box (#9313).</summary>
public class AnimatedKeyframeTypedTimeTests
{
    [Theory]
    [InlineData("1,000", 1000f)]
    [InlineData("2.5", 2.5f)]
    [InlineData("-5", 0f)]
    public void TryParseTypedTime_AcceptsAFiniteNumber_RaisingANegativeToZero(string text, float expected)
    {
        AnimatedKeyframeViewModel.TryParseTypedTime(text, CultureInfo.InvariantCulture, out float time).ShouldBeTrue();

        time.ShouldBe(expected);
    }

    [Theory]
    [InlineData("1e40")]
    [InlineData("NaN")]
    [InlineData("abc")]
    public void TryParseTypedTime_RefusesTextThatIsNotAFiniteNumber(string text)
    {
        AnimatedKeyframeViewModel.TryParseTypedTime(text, CultureInfo.InvariantCulture, out _).ShouldBeFalse();
    }
}
