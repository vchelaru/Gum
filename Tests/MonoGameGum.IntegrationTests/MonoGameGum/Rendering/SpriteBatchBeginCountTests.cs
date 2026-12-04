using Gum.GueDeriving;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// Issue #8844: SpriteBatch is begun once per real state change (layer start, clip enter, clip exit),
/// and a shape drawn while the SpriteBatch stays begun does not break the sprite drawn after it.
/// </summary>
[Collection(SharedGame.CollectionName)]
public class SpriteBatchBeginCountTests : BaseTestClass
{
    private const int CaptureSize = 100;

    [Fact]
    public void SingleLayerWithoutClip_BeginsOnce()
    {
        using ShapeGameLease game = new();
        ContainerRuntime root = new() { Width = CaptureSize, Height = CaptureSize };
        root.AddChild(new ColoredRectangleRuntime { Width = 10, Height = 10, Color = XnaColor.Red });
        root.AddChild(new ColoredRectangleRuntime { X = 20, Width = 10, Height = 10, Color = XnaColor.Green });

        DrawStateSummary summary = DrawAndSummarize(game, root);

        summary.BeginCount.ShouldBe(1);
    }

    [Fact]
    public void ClipContainer_AddsOneBeginOnEntryAndOneOnExit()
    {
        using ShapeGameLease game = new();
        ContainerRuntime root = new() { Width = CaptureSize, Height = CaptureSize };
        root.AddChild(new ColoredRectangleRuntime { Width = 10, Height = 10, Color = XnaColor.Red });
        ContainerRuntime clip = new() { Y = 20, Width = 30, Height = 30, ClipsChildren = true };
        // Crosses the clip's right edge, so the scissor cuts something and is not skipped (#8673).
        clip.AddChild(new ColoredRectangleRuntime { Width = 40, Height = 10, Color = XnaColor.Blue });
        root.AddChild(clip);
        root.AddChild(new ColoredRectangleRuntime { X = 50, Width = 10, Height = 10, Color = XnaColor.Green });

        DrawStateSummary summary = DrawAndSummarize(game, root);

        summary.BeginCount.ShouldBe(3);
        summary.InitialBeginCount.ShouldBe(1);
        summary.ClipChangeBeginCount.ShouldBe(2);
    }

    // The shape is the first draw after the layer start (or clip entry), so its ShapeBatch runs while the
    // SpriteBatch begun for that state change is still open. The sprite after it must still draw on top.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ShapeDrawnWhileSpriteBatchBegun_ThenSprite_DrawsBothInOrder(bool insideClip)
    {
        using ShapeGameLease game = new();
        ContainerRuntime root = new() { Width = CaptureSize, Height = CaptureSize };
        ContainerRuntime parent = root;
        if (insideClip)
        {
            parent = new ContainerRuntime { Width = 80, Height = 80, ClipsChildren = true };
            root.AddChild(parent);
        }
#pragma warning disable CS0618 // Obsolete runtime is the Apos-backed shape under test.
        parent.AddChild(new RoundedRectangleRuntime { X = 10, Y = 10, Width = 40, Height = 40, CornerRadius = 0, Color = XnaColor.Red });
#pragma warning restore CS0618
        parent.AddChild(new ColoredRectangleRuntime { X = 30, Y = 30, Width = 40, Height = 40, Color = XnaColor.Lime });

        // Pins the clip Begins from before #8673, when the cull margin was a constant 15: the children sit
        // 10px inside the clip, so at margin 0 the scissor would be skipped.
        SystemManagers.Default.Renderer.OffscreenCullMarginInPixels = 15;
        XnaColor[] pixels;
        DrawStateSummary summary;
        try
        {
            pixels = DrawAndCapture(game, root, out summary);
        }
        finally
        {
            SystemManagers.Default.Renderer.OffscreenCullMarginInPixels = 0;
        }

        Pixel(pixels, 20, 20).ShouldBe(XnaColor.Red, "shape only");
        Pixel(pixels, 40, 40).ShouldBe(XnaColor.Lime, "overlap: the sprite draws over the shape");
        Pixel(pixels, 60, 60).ShouldBe(XnaColor.Lime, "sprite only");
        Pixel(pixels, 90, 5).ShouldBe(XnaColor.Black, "background");
        summary.BeginCount.ShouldBe(insideClip ? 3 : 1);
    }

    private static XnaColor Pixel(XnaColor[] pixels, int x, int y) => pixels[y * CaptureSize + x];

    private static DrawStateSummary DrawAndSummarize(ShapeGameLease game, ContainerRuntime root)
    {
        DrawAndCapture(game, root, out DrawStateSummary summary);
        return summary;
    }

    private static XnaColor[] DrawAndCapture(ShapeGameLease game, ContainerRuntime root, out DrawStateSummary summary)
    {
        GraphicsDevice gd = game.GraphicsDevice;
        SystemManagers managers = SystemManagers.Default;
        root.AddToManagers(managers, null);
        root.UpdateLayout();

        using RenderTarget2D capture = new(gd, CaptureSize, CaptureSize, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        for (int i = 0; i < 2; i++)
        {
            gd.SetRenderTarget(capture);
            gd.Clear(XnaColor.Black);
            managers.Renderer.Draw(managers);
        }
        gd.SetRenderTarget(null);
        summary = managers.Renderer.GetDrawStateSummary();

        XnaColor[] pixels = new XnaColor[CaptureSize * CaptureSize];
        capture.GetData(pixels);
        root.RemoveFromManagers();
        return pixels;
    }
}
