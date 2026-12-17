using Gum.Cli.Tests.EndToEnd;
using Shouldly;
using SkiaSharp;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>gumcli screenshot --animation</c> (#9230), rendered through the headless skia backend as its own process.
/// </summary>
public class ScreenshotAnimationTests : BaseTestClass
{
    [Theory]
    [InlineData(true, 10)]
    // A non-looping animation also gets a frame at its end, so the GIF shows where it stops.
    [InlineData(false, 11)]
    public void Screenshot_WithAnimationToGif_WritesOneFramePerStep(bool loops, int expectedFrames)
    {
        string projectPath = CreateGrowProject(loops);
        string outputPath = Path.Combine(TempDirectory, "Grow.gif");

        GumCliProcess result = Render(projectPath, outputPath, "--fps", "10");

        result.ExitCode.ShouldBe(0, result.Transcript);
        using SKCodec codec = SKCodec.Create(outputPath);
        codec.EncodedFormat.ShouldBe(SKEncodedImageFormat.Gif);
        codec.FrameCount.ShouldBe(expectedFrames);
        codec.FrameInfo[0].Duration.ShouldBe(100);
        using SKBitmap first = DecodeFrame(codec, 0);
        using SKBitmap middle = DecodeFrame(codec, 5);
        first.GetPixel(10, 8).ShouldBe(SKColors.Black);
        middle.GetPixel(10, 8).ShouldBe(SKColors.White);
        middle.GetPixel(30, 8).ShouldBe(SKColors.Black);
    }

    [Fact]
    public void Screenshot_WithAnimationToFolder_WritesNumberedPngs()
    {
        string projectPath = CreateGrowProject(loops: true);
        string outputFolder = Path.Combine(TempDirectory, "frames");

        GumCliProcess result = Render(projectPath, outputFolder, "--fps", "4", "--scale", "2");

        result.ExitCode.ShouldBe(0, result.Transcript);
        Directory.GetFiles(outputFolder).Select(Path.GetFileName).Order()
            .ShouldBe(new[] { "Grow_000.png", "Grow_001.png", "Grow_002.png", "Grow_003.png" });
        using SKBitmap first = SKBitmap.Decode(Path.Combine(outputFolder, "Grow_000.png"));
        using SKBitmap third = SKBitmap.Decode(Path.Combine(outputFolder, "Grow_002.png"));
        first.Width.ShouldBe(80);
        // Half way through, the fill is 16 wide: 32 output pixels at scale 2.
        first.GetPixel(20, 16).ShouldBe(SKColors.Black);
        third.GetPixel(30, 16).ShouldBe(SKColors.White);
        third.GetPixel(34, 16).ShouldBe(SKColors.Black);
    }

    [Fact]
    public void Screenshot_WithAnimationAndSet_AppliesTheOverrideToEveryFrame()
    {
        string projectPath = CreateGrowProject(loops: true);
        string outputFolder = Path.Combine(TempDirectory, "frames");

        GumCliProcess result = Render(projectPath, outputFolder, "--fps", "4", "--set", "Fill.Height=8");

        result.ExitCode.ShouldBe(0, result.Transcript);
        foreach (string name in new[] { "Grow_001.png", "Grow_002.png", "Grow_003.png" })
        {
            using SKBitmap frame = SKBitmap.Decode(Path.Combine(outputFolder, name));
            frame.GetPixel(2, 4).ShouldBe(SKColors.White, name);
            frame.GetPixel(2, 12).ShouldBe(SKColors.Black, name);
        }
    }

    [Fact]
    public void Screenshot_WithUnknownAnimation_NamesTheAnimationsTheElementHas()
    {
        string projectPath = CreateGrowProject(loops: true);

        GumCliProcess result = GumCliProcess.Run(TempDirectory,
            "screenshot", projectPath, "Bar", "--output", Path.Combine(TempDirectory, "Out.gif"),
            "--backend", "skia", "--animation", "Shrink");

        result.ExitCode.ShouldBe(1, result.Transcript);
        result.StandardError.ShouldContain("\"Bar\" has no animation named \"Shrink\". Its animations: Grow.");
    }

    [Theory]
    [InlineData("--output", "Out.png", "--animation writes a .gif file or a folder of PNGs")]
    [InlineData("--fps", "0", "Invalid --fps value '0'")]
    [InlineData("--fps", "51", "Invalid --fps value '51'")]
    public void Screenshot_WithBadAnimationOption_ReturnsExitCode2(string option, string value, string expectedError)
    {
        string projectPath = CreateGrowProject(loops: true);

        CliTestHelper result = option == "--output"
            ? CliTestHelper.Run("screenshot", projectPath, "Bar", "--backend", "skia", "--animation", "Grow",
                option, Path.Combine(TempDirectory, value))
            : CliTestHelper.Run("screenshot", projectPath, "Bar", "--backend", "skia", "--animation", "Grow",
                "--output", Path.Combine(TempDirectory, "Out.gif"), option, value);

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain(expectedError);
    }

    private GumCliProcess Render(string projectPath, string output, params string[] extra) =>
        GumCliProcess.Run(TempDirectory, new[]
        {
            "screenshot", projectPath, "Bar", "--output", output, "--backend", "skia",
            "--background", "000000", "--width", "40", "--height", "16", "--animation", "Grow",
        }.Concat(extra).ToArray());

    private static SKBitmap DecodeFrame(SKCodec codec, int frame)
    {
        SKImageInfo info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        SKBitmap bitmap = new SKBitmap(info);
        codec.GetPixels(info, bitmap.GetPixels(), new SKCodecOptions(frame)).ShouldBe(SKCodecResult.Success);
        return bitmap;
    }

    /// <summary>
    /// Builds component Bar (32x16) holding a filled white Rectangle Fill, 16 tall, and animation Grow that takes
    /// Fill.Width from 0 (state Size/Short at 0 s) to 32 (state Size/Long at 1 s).
    /// </summary>
    private string CreateGrowProject(bool loops)
    {
        string projectPath = Path.Combine(TempDirectory, "Project", "Project.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        string operations = $$"""
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Bar" },
              { "op": "setVariable", "element": "Bar", "name": "Width", "value": 32 },
              { "op": "setVariable", "element": "Bar", "name": "Height", "value": 16 },
              { "op": "addInstance", "element": "Bar", "name": "Fill", "type": "Rectangle" },
              { "op": "setVariable", "element": "Bar", "name": "Fill.IsFilled", "value": true },
              { "op": "setVariable", "element": "Bar", "name": "Fill.Height", "value": 16 },
              { "op": "setVariable", "element": "Bar", "name": "Fill.Width", "value": 0 },
              { "op": "addCategory", "element": "Bar", "name": "Size" },
              { "op": "addState", "element": "Bar", "category": "Size", "name": "Short" },
              { "op": "addState", "element": "Bar", "category": "Size", "name": "Long" },
              { "op": "setVariable", "element": "Bar", "category": "Size", "state": "Short", "name": "Fill.Width", "value": 0 },
              { "op": "setVariable", "element": "Bar", "category": "Size", "state": "Long", "name": "Fill.Width", "value": 32 },
              { "op": "addAnimation", "element": "Bar", "name": "Grow", "loops": {{(loops ? "true" : "false")}} },
              { "op": "addKeyframe", "element": "Bar", "animation": "Grow", "state": "Size/Short", "time": 0 },
              { "op": "addKeyframe", "element": "Bar", "animation": "Grow", "state": "Size/Long", "time": 1 }
            ] }
            """;
        string operationsPath = Path.Combine(TempDirectory, "ops.json");
        File.WriteAllText(operationsPath, operations);
        CliTestHelper edit = CliTestHelper.Run("edit", projectPath, operationsPath);
        edit.ExitCode.ShouldBe(0, edit.StandardOutput + edit.StandardError);
        return projectPath;
    }
}
