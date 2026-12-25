using System.Numerics;
using Shouldly;

namespace Gum.Lottie.Tests;

public class LottieTimingTests
{
    // Expected values are the CSS "ease", "ease-in" and "ease-in-out" curves.
    [Theory]
    [InlineData(0.25f, 0.1f, 0.25f, 1f, 0.5f, 0.8024f)]
    [InlineData(0.42f, 0f, 1f, 1f, 0.5f, 0.3154f)]
    [InlineData(0.42f, 0f, 0.58f, 1f, 0.25f, 0.1292f)]
    public void Ease_ShouldMatchCssCurves(float x1, float y1, float x2, float y2, float x, float expected)
    {
        Bezier.Ease(x1, y1, x2, y2, x).ShouldBe(expected, 0.0005f);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(10, 20)]
    [InlineData(19.9f, 20)]
    [InlineData(20, 50)]
    [InlineData(40, 50)]
    public void Position_ShouldStayPutUntilTheNextKeyframe_WhenItHolds(float frame, float expected)
    {
        LottieFile file = LottieJsonFile.WithShapes(
            LottieJsonFile.Square + "," + LottieJsonFile.RedFill,
            transform: """{"p":{"k":[{"t":0,"s":[10,0],"h":1},{"t":10,"s":[20,0],"h":1},{"t":20,"s":[50,0]}]}}""");

        file.Evaluate(frame).ShouldHaveSingleItem().Transform.M31.ShouldBe(expected);
    }

    [Fact]
    public void Position_ShouldFollowTheEasingOfItsKeyframe()
    {
        LottieFile file = LottieJsonFile.WithShapes(
            LottieJsonFile.Square + "," + LottieJsonFile.RedFill,
            transform: """
                {"p":{"k":[{"t":0,"s":[0,0],"o":{"x":0.42,"y":0},"i":{"x":1,"y":1}},{"t":40,"s":[100,0]}]}}
                """);

        file.Evaluate(20).ShouldHaveSingleItem().Transform.M31.ShouldBe(31.54f, 0.05f);
    }

    [Fact]
    public void Position_ShouldFollowItsMotionPathAtEvenSpeed()
    {
        // Tangents that put the path on a half circle's bulge: at half its length it is at the top, not on the straight line.
        LottieFile file = LottieJsonFile.WithShapes(
            LottieJsonFile.Square + "," + LottieJsonFile.RedFill,
            transform: """{"p":{"k":[{"t":0,"s":[0,0],"to":[0,-40],"ti":[0,-40]},{"t":40,"s":[60,0]}]}}""");

        Matrix3x2 transform = file.Evaluate(20).ShouldHaveSingleItem().Transform;

        transform.M31.ShouldBe(30, 0.1f);
        transform.M32.ShouldBe(-30, 0.1f);
    }

    [Fact]
    public void Evaluate_ShouldShowTheLastPicture_WhenTheFrameIsTheEndOrLater()
    {
        LottiePlayer player = new LottiePlayer(
            LottieJsonFile.WithShapes(LottieJsonFile.Square + "," + LottieJsonFile.RedFill));

        player.Evaluate(60).Count.ShouldBe(1);
        player.Evaluate(1000).Count.ShouldBe(1);
    }

    [Fact]
    public void Evaluate_ShouldLeaveOutLayersOutsideTheirTime()
    {
        LottieFile file = LottieJsonFile.WithLayers(
            """{"ty":1,"ip":10,"op":20,"ks":{},"sw":10,"sh":10,"sc":"#ff0000"}""");

        file.Evaluate(9).ShouldBeEmpty();
        file.Evaluate(10).Length.ShouldBe(1);
        file.Evaluate(20).ShouldBeEmpty();
    }

    [Fact]
    public void Evaluate_ShouldPlayACompositionFromItsStartTimeAndSpeed()
    {
        LottieFile file = LottieJsonFile.WithLayers(
            """{"ty":0,"refId":"inner","ip":0,"op":60,"st":10,"sr":2,"w":100,"h":100,"ks":{}}""",
            assets: """{"id":"inner","layers":[{"ty":1,"ip":0,"op":60,"sw":9,"sh":9,"ks":{"p":{"k":[{"t":0,"s":[0,0]},{"t":10,"s":[10,0]}]}}}]}""");

        file.Evaluate(20).ShouldHaveSingleItem().Transform.M31.ShouldBe(5, 0.001f);
    }
}
