using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.ProjectServices.Screenshot;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using ToolsUtilities;

namespace Gum.ProjectServices.SkiaGum;

/// <summary>
/// Renders a Gum element to a PNG using SkiaGum on a CPU raster surface.
/// </summary>
/// <remarks>
/// For games that draw Gum with Skia (#7965). Follows the same steps as the MonoGame and raylib
/// services: load the project, instantiate the element, run layout at the requested canvas size,
/// draw once.
/// </remarks>
public class SkiaGumScreenshotService : IScreenshotService
{
    private static IReadOnlyList<System.Numerics.Vector2>? GetPolygonPoints(GraphicalUiElement element) =>
        element is PolygonRuntime polygon ? Enumerable.Range(0, polygon.PointCount).Select(polygon.GetPointAt).ToList() : null;

    /// <inheritdoc/>
    public ScreenshotResult TakeScreenshot(ScreenshotRequest request)
    {
        // Initializing SkiaGum defaults MissingFileBehavior to ThrowException (#6889). Like the SVG export,
        // a screenshot still draws the rest of an element whose image is missing.
        // The raw value: restoring the resolved one would leave it assigned, and a later Initialize in this
        // process would no longer apply its ThrowException default (#7963).
        MissingFileBehavior? previousMissingFileBehavior = GraphicalUiElement.AssignedMissingFileBehavior;
        using SkiaContentLoaderScope contentLoader = new SkiaContentLoaderScope();
        GumService gumService = GumService.Default;
        try
        {
            // The project's canvas size is only known after loading, so initialize at 1x1 and resize.
            using SKBitmap measureBitmap = new SKBitmap(1, 1);
            using SKCanvas measureCanvas = new SKCanvas(measureBitmap);
            gumService.Initialize(measureCanvas, request.ProjectPath);
            GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ConsumeSilently;

            GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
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

            (int width, int height) = request.ResolveSize(project);
            gumService.HandleResize(width, height);
            (gumService.SystemManagers.Renderer.Camera.Zoom, gumService.CanvasWidth, gumService.CanvasHeight) = request.ResolveView(project);

            GraphicalUiElement element = elementSave.ToGraphicalUiElement(
                SystemManagers.Default, addToManagers: false);
            element.AddToManagers(SystemManagers.Default);
            if (request.PrepareElement(project, elementSave, element) is { } overrideError)
            {
                return ScreenshotResult.Failed(overrideError);
            }

            SKImageInfo info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
            using SKBitmap bitmap = new SKBitmap(info);
            SKImageInfo straightInfo = info.WithAlphaType(SKAlphaType.Unpremul);
            return ScreenshotFrameWriter.Write(request, element, width, height, GetPolygonPoints, () =>
            {
                using (SKCanvas canvas = new SKCanvas(bitmap))
                {
                    canvas.Clear(request.BackgroundColor is { } background
                        ? new SKColor(background.R, background.G, background.B, background.A)
                        : SKColors.Transparent);

                    gumService.Draw(canvas);
                }

                if (request.BackgroundColor.HasValue)
                {
                    ScreenshotAlphaFlattener.FlattenToOpaque(bitmap.GetPixelSpan());
                }

                // Skia's own conversion to straight alpha, the one its PNG encoder applied before frames were shared.
                byte[] pixels = new byte[width * height * 4];
                GCHandle handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                try
                {
                    using SKPixmap pixmap = bitmap.PeekPixels();
                    pixmap.ReadPixels(straightInfo, handle.AddrOfPinnedObject(), width * 4);
                }
                finally
                {
                    handle.Free();
                }
                return pixels;
            });
        }
        catch (Exception ex)
        {
            return ScreenshotResult.Failed(ex.ToString());
        }
        finally
        {
            try
            {
                gumService.Uninitialize();
            }
            catch
            {
                // best-effort cleanup
            }

            GraphicalUiElement.AssignedMissingFileBehavior = previousMissingFileBehavior;
        }
    }
}
