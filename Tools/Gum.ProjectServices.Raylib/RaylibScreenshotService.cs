using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.ProjectServices.Screenshot;
using Gum.Wireframe;
using KernSmith.Gum;
using Raylib_cs;
using RaylibGum.Renderables;
using RenderingLibrary;
using RenderingLibrary.Content;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Raylib;

/// <summary>
/// Renders a Gum element to a PNG using raylib (OpenGL).
/// </summary>
/// <remarks>
/// Mirrors <c>MonoGameScreenshotService</c>'s render pipeline (load project, instantiate the
/// element, run layout, draw once) so the two backends can be diffed pixel-for-pixel against the
/// same project — the whole point of adding this backend (#4174).
///
/// <para>Creates and closes its own hidden window on every call rather than reusing one already
/// open in the process. An earlier version reused an existing window (matching RaylibGum.Tests'
/// persistent-window design), but <c>gumcli diff-screenshots</c> (#4174) calls this and
/// <c>MonoGameScreenshotService</c> back-to-back for every element — MonoGame's DesktopGL
/// teardown between calls left the reused raylib window's OpenGL context no longer valid, so a
/// second raylib render in the same process silently produced a corrupt image
/// (<c>ExportImage</c> failing). Owning a fresh window per call sidesteps that: it matches what a
/// real one-shot <c>gumcli screenshot --backend raylib</c> process already does (open, render,
/// process exits) with no added cost there, and gives every render its own valid GL context
/// regardless of what other graphics backends ran earlier in the process.</para>
/// </remarks>
public class RaylibScreenshotService : IScreenshotService
{
    private static IReadOnlyList<System.Numerics.Vector2>? GetPolygonPoints(GraphicalUiElement element) =>
        element is PolygonRuntime polygon ? Enumerable.Range(0, polygon.PointCount).Select(polygon.GetPointAt).ToList() : null;

    /// <inheritdoc/>
    public ScreenshotResult TakeScreenshot(ScreenshotRequest request)
    {
        // raylib logs to stdout, where a layout's JSON goes.
        Raylib_cs.Raylib.SetTraceLogLevel(request.LayoutOnly ? TraceLogLevel.None : TraceLogLevel.Info);
        Raylib_cs.Raylib.SetConfigFlags(ConfigFlags.HiddenWindow);
        Raylib_cs.Raylib.InitWindow(1, 1, "Gum Screenshot");
        IRaylibFontCreator? previousFontCreator = CustomSetPropertyOnRenderable.InMemoryFontCreator;
        try
        {
            var gumService = GumService.Default;
            GumProjectSave? project = gumService.Initialize(request.ProjectPath);

            if (project == null)
            {
                return ScreenshotResult.Failed($"Failed to load project: {request.ProjectPath}");
            }

            request.LoadAnimations(gumService.CurrentProjectResolution);

            ElementSave? elementSave = request.FindElement(project);

            if (elementSave == null)
            {
                return ScreenshotResult.ElementNotFound(request.ElementName);
            }

            // Same resolution as MonoGameScreenshotService, so the two backends stay diffable.
            (int width, int height) = request.ResolveSize(project);

            // Must be set before UpdateLayout: a parentless element's PixelsFromMiddle/Percentage
            // positioning resolves against these, not against the render texture's actual size.
            // MonoGameScreenshotService gets this for free because its GraphicsDeviceManager backs
            // straight onto the real backbuffer; raylib always renders into an explicitly-sized
            // off-screen RenderTexture2D below, so nothing else tells the layout engine that size.
            (gumService.SystemManagers.Renderer.Camera.Zoom, gumService.CanvasWidth, gumService.CanvasHeight) = request.ResolveView(project);

            var element = elementSave.ToGraphicalUiElement(SystemManagers.Default);
            element.AddToManagers(SystemManagers.Default);
            if (request.PrepareElement(project, elementSave, element) is { } overrideError)
            {
                return ScreenshotResult.Failed(overrideError);
            }

            // Only now, so a font missing from the project is still reported instead of being made here.
            if (request.NeedsZoomedFonts(project))
            {
                CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();
            }

            Color clearColor = request.BackgroundColor is { } background
                ? new Color(background.R, background.G, background.B, background.A)
                : new Color((byte)0, (byte)0, (byte)0, (byte)0);

            RenderTexture2D renderTexture = Raylib_cs.Raylib.LoadRenderTexture(width, height);
            try
            {
                ScreenshotResult result = ScreenshotFrameWriter.Write(request, element, width, height, GetPolygonPoints, () =>
                {
                    Raylib_cs.Raylib.BeginTextureMode(renderTexture);
                    Raylib_cs.Raylib.ClearBackground(clearColor);
                    // Draw in the render-target premultiply pass so translucent content keeps its alpha
                    // over a transparent clear (#7992); the pixels are un-premultiplied below.
                    SystemManagers.Default.Renderer.IsDrawingToTransparentTarget = true;
                    try
                    {
                        gumService.Draw();
                    }
                    finally
                    {
                        SystemManagers.Default.Renderer.IsDrawingToTransparentTarget = false;
                    }
                    Raylib_cs.Raylib.EndTextureMode();

                    Image image = Raylib_cs.Raylib.LoadImageFromTexture(renderTexture.Texture);
                    try
                    {
                        // Render textures are stored bottom-up in GL; flip so the frame reads
                        // right-side-up like any other screenshot.
                        Raylib_cs.Raylib.ImageFlipVertical(ref image);

                        unsafe
                        {
                            Span<byte> pixelBytes = new Span<byte>((void*)image.Data, image.Width * image.Height * 4);
                            // The image stores straight alpha; the texture holds premultiplied pixels.
                            RgbaPixels.Unpremultiply(pixelBytes);

                            if (request.BackgroundColor.HasValue)
                            {
                                // Translucent content blended onto the opaque clear color above does not
                                // itself flatten the render target's own alpha channel back to 255 - force
                                // it so the exported image is genuinely opaque, not just visually opaque
                                // against the background it happened to be rendered with.
                                ScreenshotAlphaFlattener.FlattenToOpaque(pixelBytes);
                            }
                            return pixelBytes.ToArray();
                        }
                    }
                    finally
                    {
                        Raylib_cs.Raylib.UnloadImage(image);
                    }
                });
                result.Note = request.GetZoomedFontNote(project);
                return result;
            }
            finally
            {
                Raylib_cs.Raylib.UnloadRenderTexture(renderTexture);
            }
        }
        catch (Exception ex)
        {
            return ScreenshotResult.Failed(ex.ToString());
        }
        finally
        {
            CustomSetPropertyOnRenderable.InMemoryFontCreator = previousFontCreator;
            try
            {
                GumService.Default.Uninitialize();
            }
            catch
            {
                // best-effort cleanup
            }

            Raylib_cs.Raylib.CloseWindow();
        }
    }
}
