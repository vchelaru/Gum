using System;
using System.Globalization;

namespace Gum.Wireframe;

/// <summary>
/// The rule that hot reload and RefreshStyles share: a value that code or the player set stays until the project's
/// value under it changes.
/// </summary>
internal static class ProjectValueRule
{
    /// <summary>
    /// The Forms properties RefreshStyles keeps, in the order they are written (a Maximum limits a Value). A hot reload
    /// keeps every variable the project did not change.
    /// </summary>
    public static readonly string[] KeptFormsProperties =
        { "IsEnabled", "Minimum", "Maximum", "Value", "IsChecked", "IsExpanded", "IsSelected", "SelectedIndex", "Password" };

    /// <summary>Whether the project gives another value now than it did last.</summary>
    public static bool DidChange(object? last, object? now)
    {
        if (Equals(last, now))
        {
            return false;
        }
        if (last == null || now == null || last is string || now is string)
        {
            return true;
        }
        // A number read back from a file can arrive as another numeric type.
        return last is not IConvertible || now is not IConvertible
            || !string.Equals(
                Convert.ToString(last, CultureInfo.InvariantCulture),
                Convert.ToString(now, CultureInfo.InvariantCulture),
                StringComparison.Ordinal);
    }
}
