using Shouldly;

namespace Gum.Lottie.Tests;

public class LottieSkippedFeatureTests
{
    private const string Shapes = LottieJsonFile.Square + "," + LottieJsonFile.RedFill;
    private const string MaskPath = "\"pt\":{\"k\":{\"v\":[[0,0]],\"i\":[[0,0]],\"o\":[[0,0]],\"c\":true}}";

    [Theory]
    [InlineData("\"tt\":1", "matte")]
    [InlineData("\"ef\":[{}]", "layer effect")]
    [InlineData("\"sy\":[{}]", "layer style")]
    [InlineData("\"bm\":1", "blend mode")]
    [InlineData("\"ddd\":1", "3D layer")]
    [InlineData("\"ao\":1", "auto-orient")]
    [InlineData("\"masksProperties\":[{\"mode\":\"l\"}]", "mask mode: lighten")]
    [InlineData("\"masksProperties\":[{\"mode\":\"d\"}]", "mask mode: darken")]
    [InlineData("\"masksProperties\":[{\"mode\":\"f\"}]", "mask mode: difference")]
    [InlineData("\"masksProperties\":[{\"mode\":\"a\",\"x\":{\"k\":5}," + MaskPath + "}]", "mask expansion")]
    [InlineData("\"masksProperties\":[{\"mode\":\"a\",\"f\":{\"k\":[5,5]}," + MaskPath + "}]", "mask feather")]
    public void LayerFeature_ShouldBeNamed(string layerMember, string expected)
    {
        LottieFile file = LottieJsonFile.WithShapes(Shapes, layerMember);

        file.SkippedFeatures.ShouldBe(new[] { expected });
        file.Evaluate(0).ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData("{\"ty\":\"sr\"}", "star or polygon")]
    [InlineData("{\"ty\":\"rp\"}", "repeater")]
    [InlineData("{\"ty\":\"rd\"}", "rounded corners")]
    [InlineData("{\"ty\":\"zz\"}", "shape \"zz\"")]
    [InlineData(LottieJsonFile.Square + ",{\"ty\":\"mm\",\"mm\":2}", "merge paths: add")]
    [InlineData(LottieJsonFile.Square + ",{\"ty\":\"mm\",\"mm\":3}", "merge paths: subtract")]
    [InlineData(LottieJsonFile.Square + ",{\"ty\":\"mm\",\"mm\":4}", "merge paths: intersect")]
    [InlineData(LottieJsonFile.Square + ",{\"ty\":\"mm\",\"mm\":5}", "merge paths: exclude")]
    [InlineData("{\"ty\":\"fl\",\"bm\":1}", "blend mode")]
    [InlineData("{\"ty\":\"fl\",\"o\":{\"k\":100,\"x\":\"var $bm_rt;\"}}", "expression")]
    [InlineData("{\"ty\":\"st\",\"w\":{\"k\":1},\"d\":[{\"n\":\"d\",\"v\":{\"k\":1}},{\"n\":\"g\",\"v\":{\"k\":1}},{\"n\":\"d\",\"v\":{\"k\":2}}]}", "dash pattern with several dashes")]
    [InlineData("{\"ty\":\"gf\",\"t\":2,\"h\":{\"k\":50},\"g\":{\"p\":1,\"k\":{\"k\":[0,0,0,0]}}}", "radial gradient highlight")]
    public void ShapeFeature_ShouldBeNamed(string shape, string expected)
    {
        LottieFile file = LottieJsonFile.WithShapes(Shapes + "," + shape);

        file.SkippedFeatures.ShouldBe(new[] { expected });
        file.Evaluate(0).ShouldNotBeEmpty();
    }

    [Theory]
    [InlineData(2, "image layer")]
    [InlineData(5, "text layer")]
    [InlineData(6, "audio layer")]
    [InlineData(13, "camera layer")]
    [InlineData(99, "layer type 99")]
    public void LayerType_ShouldBeNamed(int type, string expected)
    {
        LottieFile file = LottieJsonFile.WithLayers(
            $$"""{"ty":{{type}},"ip":0,"op":60,"ks":{} },{{LottieJsonFile.ShapeLayer(Shapes)}}""");

        file.SkippedFeatures.ShouldBe(new[] { expected });
        file.Evaluate(0).Length.ShouldBe(1);
    }

    [Fact]
    public void Feature_ShouldBeNamedOnce_HoweverOftenItIsUsed()
    {
        LottieFile file = LottieJsonFile.WithShapes(Shapes + ",{\"ty\":\"sr\"},{\"ty\":\"sr\"}");

        file.SkippedFeatures.Count.ShouldBe(1);
    }

    [Fact]
    public void HiddenLayer_ShouldNotBeReported()
    {
        LottieJsonFile.WithShapes(Shapes, "\"hd\":true,\"tt\":1").SkippedFeatures.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("HamburgerArrow")]
    [InlineData("IconTransitions")]
    [InlineData("LottieLogo1")]
    [InlineData("pr_1734")]
    [InlineData("adrock")]
    public void RealFile_ShouldUseNothingThatIsSkipped(string name)
    {
        using FileStream stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "LottieFiles", name + ".json"));

        LottieFile.Load(stream).SkippedFeatures.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"w":10,"h":10,"fr":30,"ip":0,"op":0,"layers":[]}""")]
    public void Parse_ShouldThrow_WhenTheContentIsNotAnAnimation(string content)
    {
        Should.Throw<Exception>(() => LottieFile.Parse(content));
    }
}
