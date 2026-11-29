using Gum.GueDeriving;
using RenderingLibrary.Math.Geometry;

namespace Gum.Wireframe;

/// <summary>
/// Finds the <see cref="LinePolygon"/> whose points the polygon editors read and move.
/// </summary>
public static class PolygonOutline
{
    /// <summary>
    /// The polygon's outline, or null when <paramref name="element"/> is not a polygon. A
    /// <see cref="PolygonRuntime"/> with a fill contains the fill, not the outline (#8598), so its
    /// outline is not the <see cref="GraphicalUiElement.RenderableComponent"/>.
    /// </summary>
    public static LinePolygon? GetOutlinePolygon(this GraphicalUiElement? element) => element switch
    {
        PolygonRuntime polygon => polygon.OutlinePolygon,
        null => null,
        _ => element.RenderableComponent as LinePolygon,
    };
}
