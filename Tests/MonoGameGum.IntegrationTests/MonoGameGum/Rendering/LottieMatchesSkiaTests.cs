using Gum.GueDeriving;
using Gum.Renderables;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using Shouldly;
using SkiaSharp;
using System;
using System.IO;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// Issue #9895: real Lottie files drawn by a <see cref="LottieAnimationRuntime"/> next to the same frames drawn by Skia.
/// Tests/Shared/LottieFiles/SOURCES.md says where the files come from.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class LottieMatchesSkiaTests : BaseTestClass
{
    private const int Width = 320;

    // Two rasterizers disagree a little on every edge pixel. A shape that is missing, moved or in the wrong color is off by
    // more, however small it is, so far fewer pixels may be.
    private const int SlightlyOff = 16;
    private const int ClearlyOff = 64;
    private const double AllowedClearlyOffPercent = 0.03;

    private static readonly float[] Moments = { 0.2f, 0.4f, 0.6f, 0.8f };
    private static readonly SKColor Backdrop = new SKColor(0xD8, 0xDC, 0xE2);

    private const string Red = """{"ty":"fl","c":{"k":[1,0,0,1]},"o":{"k":100}}""";
    private const string Circle = """{"ty":"el","p":{"k":[50,50]},"s":{"k":[70,70]}}""";
    private const string LineShape =
        """{"ty":"sh","ks":{"k":{"v":[[20,50],[80,50]],"i":[[0,0],[0,0]],"o":[[0,0],[0,0]],"c":false}}}""";
    private const string NoTangents = "\"i\":[[0,0],[0,0],[0,0],[0,0]],\"o\":[[0,0],[0,0],[0,0],[0,0]],\"c\":true}";
    private const string LeftHalf = """{"v":[[0,0],[50,0],[50,100],[0,100]],""" + NoTangents;
    private const string TopHalf = """{"v":[[0,0],[100,0],[100,50],[0,50]],""" + NoTangents;

    /// <param name="name">The file.</param>
    /// <param name="allowedPercent">How much of any one picture may differ visibly.</param>
    [Theory]
    [InlineData("HamburgerArrow", 0.6)]
    [InlineData("IconTransitions", 1.2)]
    [InlineData("LottieLogo1", 0.6)]
    [InlineData("pr_1734", 0.3)]
    [InlineData("adrock", 0.4)]
    public void Pictures_ShouldLookLikeSkia(string name, double allowedPercent)
    {
        ShouldLookLikeSkia(name, FilePath(name), allowedPercent);
    }

    // What the five files leave out, or show too little of to notice. Each is drawn at 3.2 times its size.
    [Theory]
    // The second dash starts just past the end of the line, where a round cap would show it.
    [InlineData("RoundDashPastTheEnd", LineShape + ","
        + """{"ty":"st","c":{"k":[1,0,0]},"w":{"k":16},"lc":2,"d":[{"n":"d","v":{"k":20}},{"n":"g","v":{"k":43}},{"n":"o","v":{"k":0}}]}""")]
    [InlineData("RoundDots", LineShape + ","
        + """{"ty":"st","c":{"k":[1,0,0]},"w":{"k":6},"lc":2,"d":[{"n":"d","v":{"k":0}},{"n":"g","v":{"k":12}},{"n":"o","v":{"k":5}}]}""")]
    [InlineData("ButtDashes", LineShape + ","
        + """{"ty":"st","c":{"k":[1,0,0]},"w":{"k":10},"lc":1,"d":[{"n":"d","v":{"k":8}},{"n":"g","v":{"k":5}},{"n":"o","v":{"k":3}}]}""")]
    [InlineData("SameOutlineTwice", Circle + "," + Circle + "," + Red)]
    [InlineData("OutlineOfUnevenGroup", """{"ty":"gr","it":[""" + Circle + "," + Red
        + "," + """{"ty":"tr","s":{"k":[100,40]},"r":{"k":30},"sk":{"k":20},"sa":{"k":0}}]}""")]
    [InlineData("LinearGradientWithThreeStops", Circle + ","
        + """{"ty":"gf","t":1,"s":{"k":[20,20]},"e":{"k":[80,80]},"g":{"p":3,"k":{"k":[0,1,0,0,0.3,0,1,0,1,0,0,1]}}}""")]
    [InlineData("RadialGradient", Circle + ","
        + """{"ty":"gf","t":2,"s":{"k":[50,50]},"e":{"k":[80,50]},"g":{"p":2,"k":{"k":[0,1,0,0,1,0,0,1]}}}""")]
    [InlineData("FadedGroup", """{"ty":"gr","it":[""" + LineShape + ","
        + """{"ty":"st","c":{"k":[0,0,1]},"w":{"k":20},"lc":1},""" + Circle + "," + Red + "," + """{"ty":"tr","o":{"k":50}}]}""")]
    [InlineData("SubtractedMask", Circle + "," + Red,
        "\"masksProperties\":[{\"mode\":\"a\",\"o\":{\"k\":100},\"pt\":{\"k\":" + LeftHalf + """}},"""
        + """{"mode":"s","o":{"k":60},"pt":{"k":""" + TopHalf + """}}]""")]
    [InlineData("RectangularMask", Circle + "," + Red,
        "\"masksProperties\":[{\"mode\":\"a\",\"o\":{\"k\":100},\"pt\":{\"k\":" + LeftHalf + """}}]""")]
    public void Feature_ShouldLookLikeSkia(string name, string shapes, string? layerMember = null)
    {
        string path = Path.Combine(Path.GetTempPath(), $"gum-lottie-{name}-{Guid.NewGuid():N}.json");
        File.WriteAllText(path,
            """{"v":"5.5.0","w":100,"h":100,"fr":30,"ip":0,"op":60,"layers":[{"ty":4,"ip":0,"op":60,"st":0,"ks":{},"""
            + (layerMember == null ? "" : layerMember + ",") + "\"shapes\":[" + shapes + "]}]}");
        try
        {
            ShouldLookLikeSkia(name, path, allowedPercent: 0.6);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string FilePath(string name) => Path.Combine(AppContext.BaseDirectory, "LottieFiles", name + ".json");

    private static void ShouldLookLikeSkia(string name, string path, double allowedPercent)
    {
        using SkiaSharp.Skottie.Animation reference =
            SkiaSharp.Skottie.Animation.Parse(OldLottieFile.UpgradeForSkia(File.ReadAllText(path)))!;
        int height = (int)MathF.Round(Width * reference.Size.Height / reference.Size.Width);
        SKBitmap[] expected = new SKBitmap[Moments.Length];
        SKBitmap[] actual = new SKBitmap[Moments.Length];
        double worst = 0;
        double worstClear = 0;
        using (ShapeGameLease game = new ShapeGameLease())
        {
            for (int i = 0; i < Moments.Length; i++)
            {
                double seconds = reference.Duration.TotalSeconds * Moments[i];
                expected[i] = DrawWithSkia(reference, seconds, height);
                actual[i] = DrawWithGum(game.GraphicsDevice, path, seconds, height);
                worst = Math.Max(worst, PercentDifferent(expected[i], actual[i], SlightlyOff));
                worstClear = Math.Max(worstClear, PercentDifferent(expected[i], actual[i], ClearlyOff));
            }
        }

        if (worst > allowedPercent || worstClear > AllowedClearlyOffPercent)
        {
            string sheet = Path.Combine(Path.GetTempPath(), $"lottie-{name}.png");
            WriteSheet(sheet, expected, actual);
            Assert.Fail(
                $"Of a picture of {name}, {worst:0.00}% differs from Skia (allowed: {allowedPercent}%) and {worstClear:0.000}% "
                + $"differs clearly (allowed: {AllowedClearlyOffPercent}%). See {sheet}");
        }
    }

    [Fact]
    public void Draw_ShouldBuildOnlyTheOutlinesThatChanged()
    {
        using ShapeGameLease game = new ShapeGameLease();
        LottieAnimationRuntime runtime = CreateRuntime(FilePath("HamburgerArrow"), 200);
        LottieAnimation renderable = (LottieAnimation)runtime.RenderableComponent!;
        runtime.AnimateSelf(0.5);

        Draw(game.GraphicsDevice, runtime, 200).Dispose();
        int first = renderable.RebuiltOutlines;
        Draw(game.GraphicsDevice, runtime, 200).Dispose();
        int whilePaused = renderable.RebuiltOutlines;
        runtime.AnimateSelf(0.2);
        Draw(game.GraphicsDevice, runtime, 200).Dispose();
        int afterMoving = renderable.RebuiltOutlines;

        first.ShouldBeGreaterThan(0);
        whilePaused.ShouldBe(0);
        afterMoving.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Draw_ShouldBuildNothingForAPausedAnimation_WhileItsClonePlays()
    {
        using ShapeGameLease game = new ShapeGameLease();
        LottieAnimationRuntime paused = CreateRuntime(FilePath("HamburgerArrow"), 200);
        paused.AnimateSelf(0.5);
        LottieAnimationRuntime playing = (LottieAnimationRuntime)paused.Clone();
        Draw(game.GraphicsDevice, paused, 200).Dispose();

        playing.AnimateSelf(0.2);
        Draw(game.GraphicsDevice, playing, 200).Dispose();
        Draw(game.GraphicsDevice, paused, 200).Dispose();

        ((LottieAnimation)paused.RenderableComponent!).RebuiltOutlines.ShouldBe(0);
    }

    [Fact]
    public void Draw_ShouldBuildNothing_OnceANonLoopingAnimationHasEnded()
    {
        using ShapeGameLease game = new ShapeGameLease();
        LottieAnimationRuntime runtime = CreateRuntime(FilePath("HamburgerArrow"), 200);
        LottieAnimation renderable = (LottieAnimation)runtime.RenderableComponent!;
        runtime.Loops = false;
        runtime.AnimateSelf(1000);
        using SKBitmap last = Draw(game.GraphicsDevice, runtime, 200);

        runtime.AnimateSelf(1);
        Draw(game.GraphicsDevice, runtime, 200).Dispose();

        renderable.RebuiltOutlines.ShouldBe(0);
        // The last picture stays, so the drawing is not empty.
        using SKBitmap empty = new SKBitmap(last.Width, last.Height);
        empty.Erase(Backdrop);
        PercentDifferent(empty, last, SlightlyOff).ShouldBeGreaterThan(0.5);
    }

    private static LottieAnimationRuntime CreateRuntime(string path, int height) => new LottieAnimationRuntime
    {
        Width = Width,
        Height = height,
        SourceFile = path,
    };

    private static SKBitmap DrawWithSkia(SkiaSharp.Skottie.Animation animation, double seconds, int height)
    {
        SKBitmap bitmap = new SKBitmap(new SKImageInfo(Width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        using SKCanvas canvas = new SKCanvas(bitmap);
        canvas.Clear(Backdrop);
        animation.SeekFrameTime(seconds);
        animation.Render(canvas, new SKRect(0, 0, Width, height));
        return bitmap;
    }

    private static SKBitmap DrawWithGum(GraphicsDevice device, string path, double seconds, int height)
    {
        LottieAnimationRuntime runtime = CreateRuntime(path, height);
        runtime.AnimateSelf(seconds);
        return Draw(device, runtime, height);
    }

    private static SKBitmap Draw(GraphicsDevice device, LottieAnimationRuntime runtime, int height)
    {
        SystemManagers managers = SystemManagers.Default;
        runtime.AddToManagers(managers, null);
        runtime.UpdateLayout();
        using RenderTarget2D capture = new RenderTarget2D(device, Width, height, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        device.SetRenderTarget(capture);
        device.Clear(new XnaColor(Backdrop.Red, Backdrop.Green, Backdrop.Blue));
        managers.Renderer.Draw(managers);
        device.SetRenderTarget(null);
        runtime.RemoveFromManagers();

        XnaColor[] pixels = new XnaColor[Width * height];
        capture.GetData(pixels);
        SKBitmap bitmap = new SKBitmap(new SKImageInfo(Width, height, SKColorType.Rgba8888, SKAlphaType.Premul));
        SKColor[] colors = new SKColor[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            colors[i] = new SKColor(pixels[i].R, pixels[i].G, pixels[i].B);
        }
        bitmap.Pixels = colors;
        return bitmap;
    }

    private static double PercentDifferent(SKBitmap expected, SKBitmap actual, int tolerance)
    {
        SKColor[] first = expected.Pixels;
        SKColor[] second = actual.Pixels;
        int count = 0;
        for (int i = 0; i < first.Length; i++)
        {
            if (Difference(first[i], second[i]) > tolerance)
            {
                count++;
            }
        }
        return 100.0 * count / first.Length;
    }

    private static int Difference(SKColor first, SKColor second) => Math.Max(
        Math.Abs(first.Red - second.Red),
        Math.Max(Math.Abs(first.Green - second.Green), Math.Abs(first.Blue - second.Blue)));

    // One row for each moment: Skia, Gum and where they differ.
    private static void WriteSheet(string path, SKBitmap[] expected, SKBitmap[] actual)
    {
        const int Gap = 8;
        const int LabelHeight = 26;
        int cellHeight = expected[0].Height;
        using SKBitmap sheet = new SKBitmap(
            Width * 3 + Gap * 2, expected.Length * (cellHeight + LabelHeight));
        using SKCanvas canvas = new SKCanvas(sheet);
        using SKFont font = new SKFont(SKTypeface.Default, 16);
        using SKPaint paint = new SKPaint { Color = SKColors.White, IsAntialias = true };
        canvas.Clear(new SKColor(30, 30, 34));
        for (int row = 0; row < expected.Length; row++)
        {
            using SKBitmap difference = new SKBitmap(Width, cellHeight);
            SKColor[] first = expected[row].Pixels;
            SKColor[] second = actual[row].Pixels;
            SKColor[] result = new SKColor[first.Length];
            for (int i = 0; i < result.Length; i++)
            {
                byte value = (byte)Difference(first[i], second[i]);
                result[i] = new SKColor(value, value, value);
            }
            difference.Pixels = result;

            int top = row * (cellHeight + LabelHeight);
            string percent = $"{PercentDifferent(expected[row], actual[row], SlightlyOff):0.00}%";
            string moment = $"at {Moments[row] * 100:0}%";
            (string Label, SKBitmap Picture)[] cells =
            {
                ($"SKIA {moment}", expected[row]),
                ($"MONOGAME {moment}", actual[row]),
                ($"DIFFERENCE {percent}", difference),
            };
            for (int column = 0; column < cells.Length; column++)
            {
                int left = column * (Width + Gap);
                canvas.DrawText(cells[column].Label, left + 4, top + 19, SKTextAlign.Left, font, paint);
                canvas.DrawBitmap(cells[column].Picture, left, top + LabelHeight);
            }
        }
        using FileStream stream = File.Create(path);
        sheet.Encode(stream, SKEncodedImageFormat.Png, 100);
    }
}
