using System.Globalization;

namespace Gum.Cli.Commands;

/// <summary>
/// A size typed on the command line as WIDTHxHEIGHT, such as 1280x720.
/// </summary>
internal static class PixelSize
{
    /// <summary>The size, or null when <paramref name="text"/> is not two positive whole numbers with an x between.</summary>
    public static (int Width, int Height)? Parse(string text)
    {
        string[] parts = text.Split('x', 'X');
        if (parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int width)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int height)
            && width > 0 && height > 0)
        {
            return (width, height);
        }
        return null;
    }
}
