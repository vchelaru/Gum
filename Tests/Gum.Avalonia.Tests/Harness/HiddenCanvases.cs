using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Gum.Avalonia.Canvas;

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// Hides the canvases of a window whose test does not need them, so it creates no graphics device. The canvases are
/// the shared head's, so each one is shown again when it leaves the window: a canvas left hidden draws nothing and
/// takes no input in every later test of the process.
/// </summary>
internal static class HiddenCanvases
{
    /// <summary>Hides every canvas in <paramref name="window"/> until the window closes or something else hosts the canvas.</summary>
    public static void HideUntilDetached(Window window)
    {
        foreach (AvaloniaGraphicsDeviceControl canvas in window.GetVisualDescendants().OfType<AvaloniaGraphicsDeviceControl>().ToList())
        {
            canvas.IsVisible = false;
            canvas.DetachedFromVisualTree += Show;
        }
    }

    private static void Show(object? sender, VisualTreeAttachmentEventArgs e)
    {
        AvaloniaGraphicsDeviceControl canvas = (AvaloniaGraphicsDeviceControl)sender!;
        canvas.DetachedFromVisualTree -= Show;
        canvas.IsVisible = true;
    }
}
