using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.Screenshot;

/// <summary>
/// Result of a <see cref="ScreenshotDiffService"/> run across every Screen and Component in a project.
/// </summary>
public class ScreenshotDiffResult
{
    /// <summary>One entry per Screen/Component in the project, in enumeration order.</summary>
    public required IReadOnlyList<ElementScreenshotDiff> ElementDiffs { get; init; }

    /// <summary>
    /// Directory the rendered PNGs were written to (the request's <c>OutputDirectory</c>, or the
    /// temp directory generated when it was omitted).
    /// </summary>
    public required string OutputDirectory { get; init; }

    /// <summary>The largest per-channel pixel difference (0-255) that counted as a match.</summary>
    public byte Tolerance { get; init; }

    /// <summary>How many pixels away a matching color still counted as a match.</summary>
    public int ProximityRadius { get; init; }

    /// <summary>How the images were compared, in one line for a person.</summary>
    public string ComparisonDescription => $"Tolerance: {Tolerance} per color channel, proximity: {ProximityRadius} px";

    /// <summary>True when at least one element failed to render or differs beyond tolerance.</summary>
    public bool HasMismatch => ElementDiffs.Any(d => !d.Matches);
}
