using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>Draws one frame of the default service at a camera zoom over a solid color and reads every pixel back.</summary>
internal static class ZoomedCapture
{
    // Divides evenly by zoom 1 to 5.
    public const int Width = 480;
    public const int Height = 240;

    public static XnaColor[] Draw(GraphicsDevice graphicsDevice, int zoom, XnaColor background)
    {
        SystemManagers managers = SystemManagers.Default;
        Camera camera = managers.Renderer.Camera;
        float zoomBefore = camera.Zoom;
        using RenderTarget2D capture = new(graphicsDevice, Width, Height, false, SurfaceFormat.Color,
            DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        try
        {
            camera.Zoom = zoom;
            graphicsDevice.SetRenderTarget(capture);
            graphicsDevice.Clear(background);
            managers.Renderer.Draw(managers);
        }
        finally
        {
            graphicsDevice.SetRenderTarget(null);
            camera.Zoom = zoomBefore;
        }

        XnaColor[] pixels = new XnaColor[Width * Height];
        capture.GetData(pixels);
        return pixels;
    }
}
