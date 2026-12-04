using Gum;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests.Renderer;

/// <summary>
/// A scissor nested in a ClipMode.Bounds clip is kept inside the Bounds rectangle rounded to screen pixels,
/// half away from zero, the way the camera rounds scissor rectangles on MonoGame and raylib (#8853).
/// </summary>
public class BoundsClipZoomTests
{
    public BoundsClipZoomTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    // At zoom 2 the Bounds container's left edge is at 20.6 or 21.4 screen pixels; both round to 21.
    [Theory]
    [InlineData(10.3f, 21)]
    [InlineData(10.7f, 21)]
    public void Draw_ScissorInBoundsClipAtZoom2_CutsAtScreenPixelEdge(float containerX, int expectedLeft)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(120, 120));
        GumService.Default.Initialize(surface.Canvas, 120, 120);
        SystemManagers.Default.Renderer.Camera.Zoom = 2f;
        ContainerRuntime bounds = new() { X = containerX, Y = 0, Width = 20, Height = 20, ClipsChildren = true, ClipMode = ClipMode.Bounds };
        ContainerRuntime scissor = new() { X = -5, Y = 0, Width = 40, Height = 20, ClipsChildren = true };
        scissor.Children.Add(new RectangleRuntime { X = 0, Y = 0, Width = 40, Height = 20, IsFilled = true, FillColor = SKColors.Red });
        bounds.Children.Add(scissor);
        GumService.Default.Root.Children.Add(bounds);
        try
        {
            surface.Canvas.Clear(SKColors.Black);
            GumService.Default.Draw();

            using SKImage image = surface.Snapshot();
            using SKBitmap bitmap = SKBitmap.FromImage(image);
            int left = -1;
            for (int x = 0; x < bitmap.Width && left < 0; x++)
            {
                if (bitmap.GetPixel(x, 10).Red > 128)
                {
                    left = x;
                }
            }
            left.ShouldBe(expectedLeft);
        }
        finally
        {
            GumService.Default.Root.Children.Remove(bounds);
            SystemManagers.Default.Renderer.Camera.Zoom = 1f;
        }
    }
}
