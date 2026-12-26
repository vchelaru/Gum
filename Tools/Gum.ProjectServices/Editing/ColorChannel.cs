using System;
using System.Linq;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The color channels of the standard elements and the values they take. The Variables tab's sliders and
/// <c>gumcli edit</c> use it. A channel is drawn as a byte, so a value outside the range wraps.
/// </summary>
public static class ColorChannel
{
    /// <summary>The lowest value of a channel.</summary>
    public const int Minimum = 0;

    /// <summary>The highest value of a channel.</summary>
    public const int Maximum = 255;

    private static readonly string[] Names = new[] { "Red", "Green", "Blue", "Alpha" }
        .SelectMany(channel => new[] { channel, channel + "1", channel + "2", "Fill" + channel, "Stroke" + channel, "Dropshadow" + channel })
        .ToArray();

    /// <summary>Whether a standard element's variable <paramref name="variableName"/> is a channel, such as <c>FillRed</c>.</summary>
    public static bool IsChannel(string variableName) => Array.IndexOf(Names, variableName) >= 0;
}
