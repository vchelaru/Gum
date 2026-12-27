#if XNALIKE
using Microsoft.Xna.Framework;
using RenderingLibrary.Graphics;

namespace Gum.GueDeriving;

/// <summary>
/// Contract for the renderable that draws an arc: a band inside the box's edge, swept from
/// <see cref="StartAngle"/> by <see cref="SweepAngle"/>. A box that is not square gives an ellipse.
/// The core implementation is <see cref="Gum.Renderables.DefaultArcRenderable"/>.
/// </summary>
public interface IArcRenderable : IRenderable
{
    /// <summary>
    /// Color of the band.
    /// </summary>
    Color Color { get; set; }

    /// <summary>
    /// Where the arc starts, in degrees counterclockwise from the right.
    /// </summary>
    float StartAngle { get; set; }

    /// <summary>
    /// How far the arc runs from <see cref="StartAngle"/>, in degrees. Positive is counterclockwise,
    /// negative is clockwise.
    /// </summary>
    float SweepAngle { get; set; }

    /// <summary>
    /// Thickness of the band in world units, measured inward from the box's edge. Implementors should
    /// not divide by camera zoom.
    /// </summary>
    float StrokeWidth { get; set; }

    /// <summary>
    /// Whether the two ends are rounded instead of cut straight.
    /// </summary>
    bool IsEndRounded { get; set; }
}
#endif
