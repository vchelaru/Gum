namespace Gum.ProjectServices.Screenshot;

/// <summary>
/// Result of a screenshot render operation.
/// </summary>
public class ScreenshotResult
{
    /// <summary>Gets whether the screenshot was written successfully.</summary>
    public bool Success { get; private init; }

    /// <summary>Gets the error message if <see cref="Success"/> is <c>false</c>.</summary>
    public string? ErrorMessage { get; private init; }

    /// <summary>Gets the path the PNG was written to if <see cref="Success"/> is <c>true</c>.</summary>
    public string? OutputPath { get; private init; }

    /// <summary>Gets where everything is, for a successful request with <see cref="ScreenshotRequest.LayoutOnly"/>.</summary>
    public ElementLayout? Layout { get; private init; }

    /// <summary>Gets or sets what the caller should tell the user about the picture, or null.</summary>
    public string? Note { get; set; }

    /// <summary>
    /// Creates a successful result that wrote no file, with the element's layout.
    /// </summary>
    public static ScreenshotResult LaidOut(ElementLayout layout) =>
        new() { Success = true, Layout = layout };

    /// <summary>
    /// Creates a successful result with the given output path.
    /// </summary>
    public static ScreenshotResult Succeeded(string outputPath) =>
        new() { Success = true, OutputPath = outputPath };

    /// <summary>
    /// Creates a failed result with the given error message.
    /// </summary>
    public static ScreenshotResult Failed(string errorMessage) =>
        new() { Success = false, ErrorMessage = errorMessage };

    /// <summary>
    /// Creates the failed result for a project that has no element named <paramref name="elementName"/>.
    /// </summary>
    public static ScreenshotResult ElementNotFound(string elementName) =>
        Failed($"Element \"{elementName}\" not found in project.");
}
