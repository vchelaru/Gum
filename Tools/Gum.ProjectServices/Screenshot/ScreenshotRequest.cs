using Gum.Bundle;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Wireframe;
using System;
using System.Collections.Generic;

namespace Gum.ProjectServices.Screenshot;

/// <summary>
/// Parameters for a screenshot render operation.
/// </summary>
public class ScreenshotRequest : ElementRenderRequest
{
    /// <summary>
    /// Background color to clear to before rendering. Defaults to fully transparent when null.
    /// </summary>
    public ScreenshotColor? BackgroundColor { get; init; }

    /// <summary>
    /// Variable values set on the rendered element after it loads and before it is laid out and drawn. Nothing is
    /// saved to the project.
    /// </summary>
    public IReadOnlyList<ScreenshotVariableOverride> VariableOverrides { get; init; } = Array.Empty<ScreenshotVariableOverride>();

    /// <summary>
    /// Whole number (1 or more) to enlarge the finished image by, with nearest-neighbor sampling. The element still
    /// lays out at <see cref="ElementRenderRequest.ResolveSize"/>.
    /// </summary>
    public int Scale { get; init; } = 1;

    /// <summary>
    /// True to draw the element the way a game that called <c>EnableZoomToWindow</c> at the project's canvas size shows it
    /// in a window of <see cref="ElementRenderRequest.ResolveSize"/>, instead of laying it out in a canvas of that size.
    /// </summary>
    public bool ZoomToSize { get; init; }

    /// <summary>
    /// True to only lay the element out: nothing is drawn or written, and the result has
    /// <see cref="ScreenshotResult.Layout"/>.
    /// </summary>
    public bool LayoutOnly { get; init; }

    /// <summary>
    /// Name of one of the element's animations to render frame by frame, or null to render one still image. With an
    /// animation, <see cref="ElementRenderRequest.OutputPath"/> is a .gif file or a folder that receives numbered PNGs.
    /// </summary>
    public string? AnimationName { get; init; }

    /// <summary>
    /// How many frames to render per second of <see cref="AnimationName"/>.
    /// </summary>
    public int FramesPerSecond { get; init; } = ScreenshotFrameWriter.DefaultFramesPerSecond;

    /// <summary>
    /// The camera zoom and the canvas size to lay out in for a picture of <see cref="ElementRenderRequest.ResolveSize"/>.
    /// The zoom is 1 and the canvas is the picture unless <see cref="ZoomToSize"/> is set.
    /// </summary>
    public (float Zoom, float CanvasWidth, float CanvasHeight) ResolveView(GumProjectSave project)
    {
        (int width, int height) size = ResolveSize(project);
        (float Zoom, float CanvasWidth, float CanvasHeight) view = (1, size.width, size.height);
        if (ZoomToSize)
        {
            // What the game's service does: the policy starts in a window of the project's size, which then resizes.
            (int width, int height) window = GetProjectCanvasSize(project);
            WindowFitController fit = new WindowFitController(
                () => window, (zoom, canvasWidth, canvasHeight) => view = (zoom, canvasWidth, canvasHeight));
            fit.EnableZoomToWindow();
            window = size;
            fit.PollAndApplyFit();
        }
        return view;
    }

    /// <summary>
    /// Whether the picture draws zoomed text from fonts made at its size on screen, as a game with KernSmith does.
    /// </summary>
    public bool NeedsZoomedFonts(GumProjectSave project) => ZoomToSize && !LayoutOnly && project.AppliesFontOversampling;

    /// <summary>
    /// What to say about a zoomed picture of <paramref name="project"/> whose text stays at the project's font size
    /// although the project asks for more, or null.
    /// </summary>
    public string? GetZoomedFontNote(GumProjectSave project) => ZoomToSize && !LayoutOnly ? FontOversamplingNote.Get(project) : null;

    /// <summary>
    /// Applies <paramref name="project"/>'s whole-pixel layout and <see cref="VariableOverrides"/> to
    /// <paramref name="element"/>, built from <paramref name="elementSave"/> with no parent, and lays it out.
    /// Returns why an override could not apply, or null when all applied.
    /// </summary>
    public string? PrepareElement(GumProjectSave? project, ElementSave elementSave, GraphicalUiElement element)
    {
        element.SnapLayoutToWholePixelsFromProject = project?.SnapLayoutToWholePixels ?? false;
        if (ScreenshotVariableOverride.ApplyAll(VariableOverrides, elementSave, element) is { } overrideError)
        {
            return overrideError;
        }
        element.UpdateLayout();
        return null;
    }

    /// <summary>
    /// <see cref="PrepareElement"/> for the project <see cref="ObjectFinder"/> holds.
    /// </summary>
    public string? ApplyVariableOverrides(ElementSave elementSave, GraphicalUiElement element) =>
        PrepareElement(ObjectFinder.Self.GumProjectSave, elementSave, element);

    /// <summary>
    /// Loads the animations of a project older than version 11, which a host's <c>Initialize</c> does not load, when
    /// <see cref="AnimationName"/> is set. Call it after <c>Initialize</c> and before creating the element. Does nothing
    /// for a newer project, whose animations <c>Initialize</c> already loaded.
    /// </summary>
    public void LoadAnimations(ProjectResolution? resolution)
    {
        if (AnimationName != null)
        {
            GumAnimationLoader.LoadAnimations(resolution?.FileProvider, resolution?.UsedBundle ?? false);
        }
    }
}
