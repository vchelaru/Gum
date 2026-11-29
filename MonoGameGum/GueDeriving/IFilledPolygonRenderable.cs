#if XNALIKE
using Microsoft.Xna.Framework;
using RenderingLibrary.Graphics;
using System.Collections.Generic;

namespace Gum.GueDeriving;

/// <summary>
/// Fill slot of <see cref="PolygonRuntime"/> (issue #8598). Core ships no implementation: the
/// optional MonoGameGumShapes (Apos.Shapes) package registers one with <see cref="RenderableRegistry"/>.
/// Without it the polygon draws only its outline and <see cref="PolygonRuntime.FillColor"/> has no
/// visible effect.
/// </summary>
public interface IFilledPolygonRenderable : IRenderable
{
    /// <summary>
    /// Color the inside is painted with. Transparent while <see cref="PolygonRuntime.IsFilled"/> is false.
    /// </summary>
    Color Color { get; set; }

    /// <summary>
    /// Replaces the points, relative to the polygon's origin, in the same order as the outline's.
    /// </summary>
    void SetPoints(IReadOnlyList<System.Numerics.Vector2> points);
}
#endif
