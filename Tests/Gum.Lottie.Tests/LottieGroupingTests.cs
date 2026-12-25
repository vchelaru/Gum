using Shouldly;
using static Gum.Lottie.DrawOperationKind;

namespace Gum.Lottie.Tests;

/// <summary>Masks, clips and layers: what is drawn into what.</summary>
public class LottieGroupingTests
{
    private const string Shapes = LottieJsonFile.Square + "," + LottieJsonFile.RedFill;

    private static string Mask(string mode, bool isInverted = false, string extras = "") =>
        "{\"mode\":\"" + mode + "\",\"inv\":" + (isInverted ? "true" : "false")
        + ",\"pt\":{\"k\":{\"v\":[[0,0],[9,0],[9,9]],\"i\":[[0,0],[0,0],[0,0]],\"o\":[[0,0],[0,0],[0,0]],\"c\":true}},\"o\":{\"k\":50}"
        + extras + "}";

    private static LottieFile WithMasks(params string[] masks) =>
        LottieJsonFile.WithShapes(Shapes, "\"masksProperties\":[" + string.Join(",", masks) + "]");

    [Fact]
    public void Mask_ShouldBeDrawnBeforeWhatItCuts()
    {
        DrawOperation[] operations = WithMasks(Mask("a")).Evaluate(0);

        operations.Select(operation => operation.Kind).ShouldBe(new[] { PushMask, Fill, ApplyMask, Fill, PopMask });
        operations[1].Opacity.ShouldBe(0.5f);
        operations[3].Color.X.ShouldBe(1);
    }

    [Theory]
    [InlineData("a", false, PushMask)]
    [InlineData("s", false, PushInvertedMask)]
    [InlineData("s", true, PushMask)]
    [InlineData("i", false, PushMask)]
    [InlineData("i", true, PushInvertedMask)]
    internal void SingleMask_ShouldKeepTheInsideOrTheOutside(string mode, bool isInverted, DrawOperationKind expected)
    {
        WithMasks(Mask(mode, isInverted)).Kinds().ShouldBe(new[] { expected, Fill, ApplyMask, Fill, PopMask });
    }

    // The first two keep the inside of an upright rectangle. The others are not upright, not solid or keep the outside.
    [Theory]
    [InlineData("a", "[[10,20],[40,20],[40,60],[10,60]]", 100, PushClip)]
    [InlineData("i", "[[40,60],[40,20],[10,20],[10,60]]", 100, PushClip)]
    [InlineData("a", "[[10,20],[40,21],[40,60],[10,60]]", 100, PushMask)]
    [InlineData("a", "[[10,20],[40,20],[40,60],[10,60]]", 50, PushMask)]
    [InlineData("s", "[[10,20],[40,20],[40,60],[10,60]]", 100, PushInvertedMask)]
    internal void RectangularMask_ShouldBeAClip(string mode, string vertices, int opacity, DrawOperationKind expected)
    {
        const string NoTangents = "[[0,0],[0,0],[0,0],[0,0]]";
        LottieFile file = WithMasks(
            "{\"mode\":\"" + mode + "\",\"pt\":{\"k\":{\"v\":" + vertices + ",\"i\":" + NoTangents + ",\"o\":" + NoTangents
            + ",\"c\":true}},\"o\":{\"k\":" + opacity + "}}");

        DrawOperation[] operations = file.Evaluate(0);

        operations[0].Kind.ShouldBe(expected);
        operations[^1].Kind.ShouldBe(expected == PushClip ? PopClip : PopMask);
        if (expected == PushClip)
        {
            operations.Length.ShouldBe(3);
            operations[0].ClipSize.ShouldBe(new System.Numerics.Vector2(30, 40));
            operations[0].Transform.Translation.ShouldBe(new System.Numerics.Vector2(10, 20));
        }
    }

    [Fact]
    public void AddedMasks_ShouldBeDrawnTogether()
    {
        WithMasks(Mask("a"), Mask("a")).Kinds().ShouldBe(new[] { PushMask, Fill, Fill, ApplyMask, Fill, PopMask });
    }

    [Fact]
    public void SubtractedMask_ShouldCutWhatTheFirstLeft()
    {
        WithMasks(Mask("a"), Mask("s")).Kinds().ShouldBe(new[]
        {
            PushInvertedMask, Fill, ApplyMask,
            PushMask, Fill, ApplyMask,
            Fill,
            PopMask, PopMask,
        });
    }

    [Fact]
    public void MaskAddedAfterASubtraction_ShouldAddToWhatIsLeft()
    {
        // The first mask cuts from everything, so the coverage starts as the whole canvas.
        WithMasks(Mask("s"), Mask("a")).Kinds().ShouldBe(new[]
        {
            PushMask,
            PushInvertedMask, Fill, ApplyMask, Fill, PopMask,
            Fill,
            ApplyMask, Fill, PopMask,
        });
    }

    [Fact]
    public void DisabledMask_ShouldChangeNothing()
    {
        WithMasks(Mask("n")).Kinds().ShouldBe(new[] { Fill });
    }

    [Fact]
    public void LayerOpacity_ShouldGoIntoASinglePaint()
    {
        LottieFile file = LottieJsonFile.WithShapes(Shapes, transform: """{"o":{"k":25}}""");

        DrawOperation operation = file.Evaluate(0).ShouldHaveSingleItem();

        operation.Kind.ShouldBe(Fill);
        operation.Opacity.ShouldBe(0.25f);
    }

    [Fact]
    public void LayerOpacity_ShouldFadeSeveralPaintsAsOnePicture()
    {
        LottieFile file = LottieJsonFile.WithShapes(Shapes + "," + LottieJsonFile.RedFill, transform: """{"o":{"k":25}}""");

        DrawOperation[] operations = file.Evaluate(0);

        operations.Select(operation => operation.Kind).ShouldBe(new[] { PushLayer, Fill, Fill, PopLayer });
        operations[0].Opacity.ShouldBe(0.25f);
        operations[1].Opacity.ShouldBe(1);
    }

    [Fact]
    public void GroupOpacity_ShouldFadeSeveralPaintsAsOnePicture()
    {
        LottieFile file = LottieJsonFile.WithShapes(
            "{\"ty\":\"gr\",\"it\":[" + Shapes + "," + LottieJsonFile.RedFill + ",{\"ty\":\"tr\",\"o\":{\"k\":50}}]}," + Shapes);

        file.Kinds().ShouldBe(new[] { Fill, PushLayer, Fill, Fill, PopLayer });
    }

    [Fact]
    public void Composition_ShouldBeClipped_OnlyWhenItIsSmallerThanTheCanvas()
    {
        const string Assets = """{"id":"inner","layers":[{"ty":1,"ip":0,"op":60,"sw":9,"sh":9,"ks":{}}]}""";

        LottieJsonFile.WithLayers("""{"ty":0,"refId":"inner","ip":0,"op":60,"w":50,"h":100,"ks":{}}""", Assets)
            .Kinds().ShouldBe(new[] { PushClip, Fill, PopClip });
        LottieJsonFile.WithLayers("""{"ty":0,"refId":"inner","ip":0,"op":60,"w":100,"h":100,"ks":{}}""", Assets)
            .Kinds().ShouldBe(new[] { Fill });
    }

    [Fact]
    public void CompositionThatPlaysItself_ShouldEnd()
    {
        LottieFile file = LottieJsonFile.WithLayers(
            """{"ty":0,"refId":"inner","ip":0,"op":60,"w":100,"h":100,"ks":{}}""",
            """
            {"id":"inner","layers":[{"ty":0,"refId":"inner","ip":0,"op":60,"w":100,"h":100,"ks":{}},{"ty":1,"ip":0,"op":60,"sw":9,"sh":9,"ks":{}}]}
            """);

        file.Kinds().ShouldBe(new[] { Fill });
    }
}
