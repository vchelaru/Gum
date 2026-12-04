using Gum;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests.Renderer;

/// <summary>
/// Skia culls with the shared orderer's rule (#8853): inside a clipping container, a renderable
/// whose bounds lie past the clip by more than the shared margin is skipped, as on MonoGame and raylib.
/// </summary>
public class RendererOffscreenCullTests
{
    public RendererOffscreenCullTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    private sealed class CountingRenderable : InvisibleRenderable
    {
        public int RenderCount { get; private set; }

        public override void Render(ISystemManagers managers) => RenderCount++;
    }

    // The clip ends at 30 and the margin is 15 pixels, so a child starting at 45 still renders and one at 46 does not.
    [Theory]
    [InlineData(45f, 1)]
    [InlineData(46f, 0)]
    public void Draw_ChildPastClipperByMoreThanMargin_IsNotRendered(float childX, int expectedRenderCount)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(100, 100));
        GumService.Default.Initialize(surface.Canvas, 100, 100);
        // Pins the behavior from before #8673, when the cull margin was a constant 15.
        SystemManagers.Default.Renderer.OffscreenCullMarginInPixels = 15;

        ContainerRuntime clipper = new() { X = 0, Y = 0, Width = 30, Height = 30, ClipsChildren = true };
        CountingRenderable counting = new();
        GraphicalUiElement child = new(counting) { X = childX, Y = 0, Width = 10, Height = 10 };
        clipper.Children.Add(child);
        GumService.Default.Root.Children.Add(clipper);

        try
        {
            GumService.Default.Draw();

            counting.RenderCount.ShouldBe(expectedRenderCount);
        }
        finally
        {
            SystemManagers.Default.Renderer.OffscreenCullMarginInPixels = 0;
            GumService.Default.Root.Children.Remove(clipper);
        }
    }
}
