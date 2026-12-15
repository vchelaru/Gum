namespace Gum.Avalonia.Themes;

/// <summary>
/// The ink chrome icons draw in (menu items, tool buttons, the Variables tab's option toggles): the
/// muted ink, a step dimmer than the text, so icons recede behind their labels, and the full text color
/// when the icon's menu item or button is highlighted. Icons whose color means something (tree type
/// icons, the error overlay, warnings, category color dots) set their own colors and are not affected.
/// </summary>
public static class ChromeIconInk
{
    /// <summary>The highlighted icon ink, the text color.</summary>
    public const string Key = "Frb.Brushes.IconInk";

    /// <summary>The resting icon ink, one step dimmer than the text.</summary>
    public const string MutedKey = "Frb.Brushes.IconInk.Muted";
}
