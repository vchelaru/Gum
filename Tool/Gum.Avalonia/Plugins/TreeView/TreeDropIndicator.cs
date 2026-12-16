using Avalonia;
using Avalonia.Controls;
using Gum.Avalonia.Themes;

namespace Gum.Avalonia.Plugins.TreeView;

/// <summary>
/// The drop feedback a tree draws while rows are dragged over it: a line between rows for an insert,
/// an outline around a row for a drop onto it. The Project tree and the States tab share it, so both
/// draw the same thing. Place it on a non-hit-testable <see cref="global::Avalonia.Controls.Canvas"/>
/// over the tree; coordinates are in that canvas.
/// </summary>
public sealed class TreeDropIndicator : Border
{
    /// <summary>The line's (and the outline's) thickness in pixels.</summary>
    public const double LineThickness = 2;

    /// <summary>Creates a hidden indicator in the theme's primary color.</summary>
    public TreeDropIndicator()
    {
        IsVisible = false;
        IsHitTestVisible = false;
        this.WithThemeResource(BorderBrushProperty, "Frb.Brushes.Primary");
    }

    /// <summary>Shows a line from <paramref name="left"/> across <paramref name="width"/>, centered on <paramref name="y"/>.</summary>
    public void ShowLine(double left, double y, double width)
    {
        BorderThickness = new Thickness(0, LineThickness, 0, 0);
        Place(left, y - LineThickness / 2, width, LineThickness);
    }

    /// <summary>Shows an outline around the given rectangle.</summary>
    public void ShowOutline(double left, double top, double width, double height)
    {
        BorderThickness = new Thickness(LineThickness);
        Place(left, top, width, height);
    }

    /// <summary>Hides the indicator.</summary>
    public void Hide() => IsVisible = false;

    private void Place(double left, double top, double width, double height)
    {
        global::Avalonia.Controls.Canvas.SetLeft(this, left);
        global::Avalonia.Controls.Canvas.SetTop(this, top);
        Width = System.Math.Max(0, width);
        Height = height;
        IsVisible = true;
    }
}
