using Gum.Lottie;
using Gum.Wireframe;

namespace Gum.Content;

/// <summary>
/// Loads and caches Lottie files for the Apos.Shapes-backed <see cref="Gum.GueDeriving.LottieAnimationRuntime"/>.
/// </summary>
internal static class LottieFileLoader
{
    /// <summary>
    /// Returns the parsed file, shared by everything that plays it. A file that uses features Gum does not draw still
    /// loads, and the features are reported through <c>PropertyAssignmentError</c> when the file is first parsed.
    /// </summary>
    public static LottieFile? Load(string? fileName, GraphicalUiElement? owner) =>
        DocumentLoader.Load(fileName, owner, "LottieAnimation", "a Lottie animation", LottieFile.Load,
            file => ReportSkippedFeatures(fileName, file));

    private static void ReportSkippedFeatures(string? fileName, LottieFile file)
    {
        if (file.SkippedFeatures.Count > 0)
        {
            Gum.Wireframe.CustomSetPropertyOnRenderable.RaisePropertyAssignmentError(
                $"The Lottie file \"{fileName}\" plays without the features Gum does not draw: "
                + string.Join(", ", file.SkippedFeatures));
        }
    }
}
