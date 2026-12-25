using System.Numerics;
using Shouldly;

namespace Gum.Lottie.Tests;

public class LottieShapeTests
{
    [Fact]
    public void Evaluate_ShouldApplyParentTransformAfterLayerTransform()
    {
        // The parent turns a quarter and doubles; the child sits 10 to its right, so it lands 20 below the parent.
        LottieFile file = LottieJsonFile.WithLayers(
            LottieJsonFile.ShapeLayer(
                LottieJsonFile.Square + "," + LottieJsonFile.RedFill, "\"ind\":1,\"parent\":2", """{"p":{"k":[10,0]}}""")
            + """,{"ty":3,"ind":2,"ip":0,"op":60,"st":0,"ks":{"p":{"k":[50,30]},"r":{"k":90},"s":{"k":[200,200]}}}""");

        DrawOperation operation = file.Evaluate(0).ShouldHaveSingleItem();

        Vector2 center = Vector2.Transform(Vector2.Zero, operation.Transform);
        center.X.ShouldBe(50, 0.001f);
        center.Y.ShouldBe(50, 0.001f);
        Vector2 right = Vector2.TransformNormal(Vector2.UnitX, operation.Transform);
        right.X.ShouldBe(0, 0.001f);
        right.Y.ShouldBe(2, 0.001f);
    }

    [Fact]
    public void Evaluate_ShouldDrawTheFirstShapeAndLayerOnTop()
    {
        LottieFile file = LottieJsonFile.WithLayers(
            LottieJsonFile.ShapeLayer(
                LottieJsonFile.Square + ""","""
                + """{"ty":"fl","c":{"k":[0.1,0,0,1]}},{"ty":"fl","c":{"k":[0.2,0,0,1]}}""")
            + "," + LottieJsonFile.ShapeLayer(LottieJsonFile.Square + """,{"ty":"fl","c":{"k":[0.3,0,0,1]}}"""));

        file.Evaluate(0).Select(operation => operation.Color.X).ShouldBe(new[] { 0.3f, 0.2f, 0.1f });
    }

    [Fact]
    public void Evaluate_ShouldFillThePathsOfTheGroupsAboveAPaint()
    {
        LottieFile file = LottieJsonFile.WithShapes(
            "{\"ty\":\"gr\",\"it\":[" + LottieJsonFile.Square + ",{\"ty\":\"tr\",\"p\":{\"k\":[20,0]}}]}," + LottieJsonFile.RedFill);

        DrawOperation operation = file.Evaluate(0).ShouldHaveSingleItem();

        operation.Path.ShouldHaveSingleItem().Points[0].ShouldBe(new Vector2(25, -5));
    }

    [Fact]
    public void Trim_ShouldCutByLength_WhenControlPointsAreUneven()
    {
        // The controls sit on the ends' left half, so half the curve's parameter is not half its length.
        Contour line = new Contour(new Vector2[] { new(0, 0), new(0, 0), new(10, 0), new(100, 0) }, false);

        Contour trimmed = PathTrimmer.Trim(new[] { line }, 0.25f, 0.5f, 0).ShouldHaveSingleItem();

        trimmed.Points[0].X.ShouldBe(25, 0.05f);
        trimmed.Points[^1].X.ShouldBe(50, 0.05f);
    }

    [Fact]
    public void Trim_ShouldJoinAcrossTheStart_WhenOffsetWrapsAClosedPath()
    {
        Contour square = Contour.Rectangle(new Vector2(50, 50), new Vector2(100, 100), 0, false);

        Contour trimmed = PathTrimmer.Trim(new[] { square }, 0, 0.25f, 0.875f).ShouldHaveSingleItem();

        // The square starts at its top right corner and goes clockwise, so this is half an edge on each side of it.
        trimmed.Length.ShouldBe(100, 0.05f);
        trimmed.Points[0].X.ShouldBe(50, 0.05f);
        trimmed.Points[0].Y.ShouldBe(0, 0.05f);
        trimmed.Points[^1].X.ShouldBe(100, 0.05f);
        trimmed.Points[^1].Y.ShouldBe(50, 0.05f);
    }

    // Two lines of 10 trimmed to their first half: each on its own keeps 5 of both, as one it keeps all of the first.
    [Theory]
    [InlineData(1, new[] { 5f, 5f })]
    [InlineData(2, new[] { 10f })]
    public void Trim_ShouldApplyToThePaintAboveIt(int mode, float[] expected)
    {
        const string Line = """{"ty":"sh","ks":{"k":{"v":[[0,0],[10,0]],"i":[[0,0],[0,0]],"o":[[0,0],[0,0]],"c":false}}}""";
        LottieFile file = LottieJsonFile.WithShapes(
            $$"""{{Line}},{{Line}},{"ty":"st","c":{"k":[1,0,0]},"w":{"k":2} },{"ty":"tm","s":{"k":0},"e":{"k":50},"m":{{mode}} }""");

        float[] lengths = file.Evaluate(0).ShouldHaveSingleItem().Path.Select(contour => contour.Length).ToArray();

        lengths.Length.ShouldBe(expected.Length);
        for (int i = 0; i < lengths.Length; i++)
        {
            lengths[i].ShouldBe(expected[i], 0.01f);
        }
    }

    [Fact]
    public void GradientStops_ShouldCombineColorsAndOpacitiesAtDifferentPositions()
    {
        LottieFile file = LottieJsonFile.WithShapes(
            LottieJsonFile.Square
            + """,{"ty":"gf","t":1,"s":{"k":[0,0]},"e":{"k":[10,0]},"g":{"p":2,"k":{"k":[0,0,0,0, 1,1,1,1, 0,0, 0.5,1]}}}""");

        GradientStop[] stops = file.Evaluate(0).ShouldHaveSingleItem().Gradient!.Stops;

        stops.ShouldBe(new[]
        {
            new GradientStop(0, new Vector4(0, 0, 0, 0)),
            new GradientStop(0.5f, new Vector4(0.5f, 0.5f, 0.5f, 1)),
            new GradientStop(1, new Vector4(1, 1, 1, 1)),
        });
    }

    [Fact]
    public void Colors_ShouldBeReadAsBytes_WhenTheExporterIsOld()
    {
        LottieFile file = LottieJsonFile.WithLayers(
            LottieJsonFile.ShapeLayer(LottieJsonFile.Square + """,{"ty":"fl","c":{"k":[255,51,0]}}"""), version: "4.0.0");

        Vector4 color = file.Evaluate(0).ShouldHaveSingleItem().Color;

        color.X.ShouldBe(1, 0.001f);
        color.Y.ShouldBe(0.2f, 0.001f);
        color.Z.ShouldBe(0);
    }

    [Fact]
    public void Evaluate_ShouldReturnTheSameOutlines_WhileNothingAboutThemChanges()
    {
        LottieFile file = LottieJsonFile.WithShapes(
            LottieJsonFile.Square + "," + LottieJsonFile.RedFill,
            transform: """{"p":{"k":[{"t":0,"s":[0,0]},{"t":40,"s":[60,0]}]}}""");
        LottiePlayer player = new LottiePlayer(file);
        DrawOperation first = player.Evaluate(0)[0];
        Contour outline = first.Path[0];

        DrawOperation second = player.Evaluate(20)[0];

        second.ShouldBeSameAs(first);
        second.Path[0].ShouldBeSameAs(outline);
        second.Transform.M31.ShouldBe(30, 0.001f);
    }

    [Fact]
    public void Players_ShouldKeepTheirOwnTime_WhenTheyShareAFile()
    {
        LottieFile file = LottieJsonFile.WithShapes(
            LottieJsonFile.Square + "," + LottieJsonFile.RedFill,
            transform: """{"p":{"k":[{"t":0,"s":[0,0]},{"t":40,"s":[40,0]}]}}""");
        LottiePlayer first = new LottiePlayer(file);
        LottiePlayer second = new LottiePlayer(file);

        IReadOnlyList<DrawOperation> firstPicture = first.Evaluate(10);
        IReadOnlyList<DrawOperation> secondPicture = second.Evaluate(30);

        firstPicture[0].Transform.M31.ShouldBe(10, 0.001f);
        secondPicture[0].Transform.M31.ShouldBe(30, 0.001f);
    }
}
