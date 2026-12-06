using Apos.Shapes;
using Microsoft.Xna.Framework;
using RenderingLibrary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using NumericsVector2 = System.Numerics.Vector2;

namespace Gum.Renderables;

/// <summary>
/// The inside of a <see cref="Gum.GueDeriving.PolygonRuntime"/>, drawn under the
/// runtime's <c>LinePolygon</c> outline.
/// </summary>
/// <remarks>
/// Apos.Shapes fills only regular polygons and triangles, so an arbitrary point list goes through its
/// SVG path fill instead: the points become a one-path <see cref="ShapeSvg"/> painted with
/// <see cref="Color"/>. That keeps concave shapes and anti-aliased edges exact, where splitting the
/// polygon into triangles would leave a visible seam along every shared edge. The document is rebuilt
/// only when the points change. The fill rule is even-odd, matching <c>LinePolygon.IsPointInside</c>.
/// </remarks>
internal class FilledPolygon : RenderableShapeBase, Gum.GueDeriving.IFilledPolygonRenderable, System.ICloneable
{
    List<NumericsVector2> _points = new();
    ShapeSvg? _document;
    Vector2 _documentCorner;
    bool _isDocumentDirty = true;

    /// <summary>
    /// The points, relative to the polygon's origin.
    /// </summary>
    public IReadOnlyList<NumericsVector2> Points => _points;

    /// <inheritdoc/>
    public void SetPoints(IReadOnlyList<NumericsVector2> points)
    {
        _points.Clear();
        for (int i = 0; i < points.Count; i++)
        {
            _points.Add(points[i]);
        }
        _isDocumentDirty = true;
    }

    /// <summary>
    /// Copies the points so the clone's can change on their own. The children, parent and
    /// <c>OnPreRender</c> hook are reset; <c>PolygonRuntime.Clone</c> wires the clone's own.
    /// </summary>
    public object Clone()
    {
        FilledPolygon clone = (FilledPolygon)MemberwiseClone();
        clone._points = new List<NumericsVector2>(_points);
        clone._children = new();
        clone._parent = null;
        clone.OnPreRender = null;
        clone.PreRenderOwner = null;
        return clone;
    }

    public override bool RendersNothing => DrawsNoPixels || _points.Count < 3;

    // Where the points sit relative to the layout box is up to the user, so where the fill draws is
    // unknown and it keeps its place against every other draw.
    public override bool TryGetLocalDrawnBounds(out float left, out float top, out float right, out float bottom)
    {
        left = top = right = bottom = 0;
        return false;
    }

    public override void Render(ISystemManagers managers)
    {
        if (RendersNothing)
        {
            return;
        }

        if (_isDocumentDirty)
        {
            _document = BuildDocument(_points, out _documentCorner);
            _isDocumentDirty = false;
        }
        if (_document == null)
        {
            return;
        }

        ShapeRenderer.EnsureBlend(this);

        var origin = new Vector2(this.GetAbsoluteLeft(), this.GetAbsoluteTop());
        var rotationRadians = MathHelper.ToRadians(-this.GetAbsoluteRotation());

        // DrawSvg places the viewBox corner at position - origin and turns around position, so
        // passing the polygon's origin as position and the corner's offset as -origin keeps the
        // points where the outline draws them and turns the fill about the same point.
        // One em is the viewBox height, which keeps the scale at one world unit per point unit.
        ShapeRenderer.ShapeBatch.DrawSvg(
            _document,
            origin,
            _document.Height,
            (Gradient)ApplyContainerAlpha(Color),
            rotation: rotationRadians,
            origin: -_documentCorner,
            aaSize: IsAntialiased ? 1 : 0);
    }

    /// <summary>
    /// The points as a one-path SVG whose viewBox is their bounds, or null when they enclose no area.
    /// </summary>
    internal static ShapeSvg? BuildDocument(IReadOnlyList<NumericsVector2> points, out Vector2 corner)
    {
        corner = Vector2.Zero;
        if (points.Count < 3)
        {
            return null;
        }

        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;
        for (int i = 0; i < points.Count; i++)
        {
            minX = System.Math.Min(minX, points[i].X);
            minY = System.Math.Min(minY, points[i].Y);
            maxX = System.Math.Max(maxX, points[i].X);
            maxY = System.Math.Max(maxY, points[i].Y);
        }
        float width = maxX - minX;
        float height = maxY - minY;
        if (width <= 0 || height <= 0)
        {
            return null;
        }

        var markup = new StringBuilder();
        markup.Append("<svg xmlns=\"http://www.w3.org/2000/svg\" overflow=\"visible\" viewBox=\"");
        AppendNumbers(markup, minX, minY);
        markup.Append(' ');
        AppendNumbers(markup, width, height);
        markup.Append("\"><path fill-rule=\"evenodd\" d=\"");
        for (int i = 0; i < points.Count; i++)
        {
            markup.Append(i == 0 ? "M" : " L");
            AppendNumbers(markup, points[i].X, points[i].Y);
        }
        markup.Append(" Z\"/></svg>");

        corner = new Vector2(minX, minY);
        return new ShapeSvg(markup.ToString());
    }

    static void AppendNumbers(StringBuilder builder, float x, float y)
    {
        builder.Append(x.ToString("R", CultureInfo.InvariantCulture));
        builder.Append(' ');
        builder.Append(y.ToString("R", CultureInfo.InvariantCulture));
    }
}
