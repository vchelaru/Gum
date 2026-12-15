using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace Gum.Avalonia.Shell;

/// <summary>
/// Menu icons as bitmaps, for the macOS menu bar (<see cref="NativeMenuItem.Icon"/> takes only a
/// bitmap). Avalonia does not mark the image as a template, so AppKit draws it as is; the icon is
/// drawn in the menu bar's text color for the system appearance and redrawn when that changes.
/// </summary>
public static class MenuIconBitmaps
{
    // AppKit scales the image to about 18 points tall whatever its size, so twice that keeps it sharp on Retina screens.
    private const int PixelSize = 36;

    /// <summary>
    /// The icon for <paramref name="key"/> (any key <see cref="AvaloniaContextMenus.CreateIcon"/>
    /// accepts), in the menu text color for a dark or light system appearance, or null when there is no icon.
    /// </summary>
    public static Bitmap? Render(string key, bool isDarkAppearance)
    {
        double size = PixelSize;
        if (AvaloniaContextMenus.CreateIcon(key, size) is not { } icon)
        {
            return null;
        }
        // The menu-bar text colors: white or black at macOS's label opacity.
        Color color = isDarkAppearance ? Color.FromArgb(0xE6, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0xD9, 0x00, 0x00, 0x00);
        // The icon follows the app zoom, which does not apply here; the Viewbox fits whatever size it takes.
        Viewbox box = new Viewbox { Width = size, Height = size, Child = icon };
        box.SetValue(TextElement.ForegroundProperty, new SolidColorBrush(color));
        box.Measure(new Size(size, size));
        box.Arrange(new Rect(0, 0, size, size));

        RenderTargetBitmap bitmap = new RenderTargetBitmap(new PixelSize(PixelSize, PixelSize));
        bitmap.Render(box);
        return bitmap;
    }
}
