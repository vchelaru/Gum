using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices.SvgExport;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using SkiaSharp;
using System;
using System.IO;
using ToolsUtilities;

namespace Gum.ProjectServices.SkiaGum;

/// <summary>
/// Renders a Gum element to an SVG file using SkiaGum and <see cref="SKSvgCanvas"/>.
/// </summary>
/// <remarks>
/// Shapes and text become SVG elements through SkiaSharp's SVG canvas. Bitmap content (sprites, nine-slices, render
/// targets) goes through <see cref="SvgRecorder"/>, which embeds each distinct image once as base64.
/// </remarks>
public class SkiaGumSvgExportService : ISvgExportService
{
    /// <inheritdoc/>
    public SvgExportResult ExportSvg(SvgExportRequest request)
    {
        // Initializing SkiaGum defaults MissingFileBehavior to ThrowException (#6889). An export still draws
        // the rest of an element whose image is missing, and the tool process keeps its own setting.
        // The raw value: restoring the resolved one would leave it assigned, and a later Initialize in this
        // process would no longer apply its ThrowException default (#7963).
        MissingFileBehavior? previousMissingFileBehavior = GraphicalUiElement.AssignedMissingFileBehavior;
        using SkiaContentLoaderScope contentLoader = new SkiaContentLoaderScope();
        try
        {
            string outputPath = request.PrepareOutputPath();

            // The project's canvas size is only known after loading, so initialize at 1x1 and resize.
            using (SKBitmap measureBitmap = new SKBitmap(1, 1))
            using (SKCanvas measureCanvas = new SKCanvas(measureBitmap))
            {
                GumService gumService = GumService.Default;
                gumService.Initialize(measureCanvas, request.ProjectPath);
                GraphicalUiElement.MissingFileBehavior = MissingFileBehavior.ConsumeSilently;

                GumProjectSave? project = ObjectFinder.Self.GumProjectSave;

                if (project == null)
                {
                    return SvgExportResult.Failed($"Failed to load project: {request.ProjectPath}");
                }

                ElementSave? elementSave = request.FindElement(project);

                if (elementSave == null)
                {
                    return SvgExportResult.Failed(
                        $"Element '{request.ElementName}' not found in project.");
                }

                (int width, int height) = request.ResolveSize(project);
                gumService.HandleResize(width, height);

                GraphicalUiElement element = elementSave.ToGraphicalUiElement(
                    SystemManagers.Default, addToManagers: false);
                element.AddToManagers(SystemManagers.Default);
                element.SnapLayoutToWholePixelsFromProject = project.SnapLayoutToWholePixels;
                element.UpdateLayout();

                if (elementSave is not ScreenSave && request.Width == null && request.Height == null)
                {
                    // A component's image is its actual laid-out size.
                    width = (int)Math.Ceiling(element.AbsoluteWidth);
                    height = (int)Math.Ceiling(element.AbsoluteHeight);
                }

                SKRect bounds = SKRect.Create(width, height);

                using (SvgRecorder recorder = new SvgRecorder(bounds))
                {
                    // Swap in the SVG canvas for rendering.
                    SystemManagers.Default.Canvas = recorder.Canvas;
                    SystemManagers.Default.SvgRecorder = recorder;
                    try
                    {
                        // For components, translate so the element renders at the SVG origin.
                        if (elementSave is not ScreenSave)
                        {
                            float offsetX = element.GetAbsoluteX();
                            float offsetY = element.GetAbsoluteY();
                            if (offsetX != 0 || offsetY != 0)
                            {
                                recorder.Canvas.Translate(-offsetX, -offsetY);
                            }
                        }

                        gumService.Draw();
                    }
                    finally
                    {
                        SystemManagers.Default.SvgRecorder = null;
                    }

                    using FileStream fileStream = File.Create(outputPath);
                    recorder.Save(fileStream);
                }
            }

            return SvgExportResult.Succeeded(outputPath);
        }
        catch (Exception ex)
        {
            return SvgExportResult.Failed(ex.ToString());
        }
        finally
        {
            GraphicalUiElement.AssignedMissingFileBehavior = previousMissingFileBehavior;
        }
    }
}
