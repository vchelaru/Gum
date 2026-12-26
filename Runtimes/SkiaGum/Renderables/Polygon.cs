using Gum.Converters;
using RenderingLibrary;
using SkiaSharp;
using System;
using System.Collections.Generic;
using Vector2 = System.Numerics.Vector2;

namespace SkiaGum.Renderables;

public class Polygon : RenderableShapeBase
{
    public bool IsClosed { get; set; } = true;

    public List<SKPoint> Points
    {
        get; set;
    }

    GeneralUnitType _pointXUnits = GeneralUnitType.PixelsFromSmall;
    GeneralUnitType _pointYUnits = GeneralUnitType.PixelsFromSmall;

    /// <summary>
    /// How point X values are measured against the polygon's width: PixelsFromSmall (from the left), PixelsFromLarge
    /// (from the right), PixelsFromMiddle or Percentage. Any other unit throws
    /// an <see cref="ArgumentException"/>; PolygonRuntime reports it instead.
    /// </summary>
    public GeneralUnitType PointXUnits
    {
        get => _pointXUnits;
        set
        {
            ThrowIfUnsupportedPointUnit(value, nameof(PointXUnits));
            _pointXUnits = value;
        }
    }

    /// <summary>
    /// How point Y values are measured against the polygon's height: PixelsFromSmall (from the top), PixelsFromLarge
    /// (from the bottom), PixelsFromMiddle or Percentage. Any other unit throws
    /// an <see cref="ArgumentException"/>; PolygonRuntime reports it instead.
    /// </summary>
    public GeneralUnitType PointYUnits
    {
        get => _pointYUnits;
        set
        {
            ThrowIfUnsupportedPointUnit(value, nameof(PointYUnits));
            _pointYUnits = value;
        }
    }

    public Polygon()
    {
        // set up some default triangle:

        Points = new List<SKPoint>();
        Points.Add(new SKPoint(0, -4));
        Points.Add(new SKPoint(16, 0));
        Points.Add(new SKPoint(0, 4));

    }

    /// <inheritdoc/>
    public override object Clone()
    {
        Polygon clone = (Polygon)base.Clone();
        clone.Points = new List<SKPoint>(Points);
        // The copied path and its point snapshot belong to the source.
        clone._cachedPath = null;
        clone._cachedInsideStroke = null;
        clone._cachedPathPoints = new List<SKPoint>();
        return clone;
    }

    /// <summary>
    /// Replaces the current points with the supplied collection. Vector2-based overload
    /// added in issue #2757 so the shared <see cref="Gum.GueDeriving.PolygonRuntime"/>
    /// can call a uniform API across Skia / MonoGame / Raylib.
    /// </summary>
    public void SetPoints(ICollection<Vector2> points)
    {
        Points.Clear();
        if (points != null)
        {
            foreach (var p in points)
            {
                Points.Add(new SKPoint(p.X, p.Y));
            }
        }
    }

    public void InsertPointAt(Vector2 point, int index) =>
        Points.Insert(index, new SKPoint(point.X, point.Y));

    public int PointCount => Points.Count;

    public Vector2 PointAt(int index)
    {
        SKPoint point = Points[index];
        return new Vector2(point.X, point.Y);
    }

    public void RemovePointAtIndex(int index) => Points.RemoveAt(index);

    public void SetPointAt(Vector2 point, int index) =>
        Points[index] = new SKPoint(point.X, point.Y);

    /// <summary>
    /// Ray-cast hit test in world space. Mirrors the same-named method on the MG/Raylib
    /// <c>LinePolygon</c> renderables so <see cref="Gum.GueDeriving.PolygonRuntime"/>
    /// can override <see cref="Gum.Wireframe.GraphicalUiElement.IsPointInside"/> uniformly.
    /// Inverse-rotates the world point into local space, applies the point unit
    /// conversion used by <see cref="DrawBound"/>, then runs the
    /// standard even-odd ray cast against the polygon's edges.
    /// </summary>
    public bool IsPointInside(float worldX, float worldY)
    {
        if (Points == null || Points.Count < 3)
        {
            return false;
        }

        float ox = this.GetAbsoluteLeft();
        float oy = this.GetAbsoluteTop();

        float rotRad = this.GetAbsoluteRotation() * MathF.PI / 180f;
        float cos = MathF.Cos(rotRad);
        float sin = MathF.Sin(rotRad);

        // Inverse-rotate the world point into local space.
        float relX = worldX - ox;
        float relY = worldY - oy;
        float localX = relX * cos - relY * sin;
        float localY = relX * sin + relY * cos;

        float width = this.Width;
        float height = this.Height;

        int count = Points.Count;
        bool inside = false;

        for (int i = 0, j = count - 1; i < count; j = i++)
        {
            ScalePoint(Points[i], width, height, out float xi, out float yi);
            ScalePoint(Points[j], width, height, out float xj, out float yj);

            if (((yi > localY) != (yj > localY)) &&
                (localX < (xj - xi) * (localY - yi) / (yj - yi) + xi))
            {
                inside = !inside;
            }
        }

        return inside;
    }

    // Points are measured against the polygon's own size, the way a position is measured against its parent.
    void ScalePoint(SKPoint point, float width, float height, out float x, out float y) =>
        UnitConverter.Self.ConvertToPixelCoordinates(point.X, point.Y, PointXUnits, PointYUnits, width, height, 0, 0, out x, out y);

    // Units that compare a point to a file, a baseline or the other coordinate have no meaning for a polygon point.
    internal static bool IsSupportedPointUnit(GeneralUnitType unit) =>
        unit == GeneralUnitType.PixelsFromSmall
        || unit == GeneralUnitType.PixelsFromLarge
        || unit == GeneralUnitType.PixelsFromMiddle
        || unit == GeneralUnitType.Percentage;

    static void ThrowIfUnsupportedPointUnit(GeneralUnitType unit, string propertyName)
    {
        if (!IsSupportedPointUnit(unit))
        {
            throw new ArgumentException($"A polygon point cannot use {propertyName} {unit}.", propertyName);
        }
    }

    // The path is rebuilt only when something it is made from differs from the last build. Points is a
    // public list that can change in place, so a copy of it is compared instead of watching for writes.
    SKPath? _cachedPath;
    SKRect _cachedPathBounds;
    bool _cachedPathIsClosed;
    GeneralUnitType _cachedPathXUnits;
    GeneralUnitType _cachedPathYUnits;
    List<SKPoint> _cachedPathPoints = new List<SKPoint>();

    bool IsCachedPathCurrent(SKRect boundingRect)
    {
        if (_cachedPath == null
            || _cachedPathBounds != boundingRect
            || _cachedPathIsClosed != IsClosed
            || _cachedPathXUnits != PointXUnits
            || _cachedPathYUnits != PointYUnits
            || _cachedPathPoints.Count != Points.Count)
        {
            return false;
        }

        for (int i = 0; i < Points.Count; i++)
        {
            if (_cachedPathPoints[i] != Points[i])
            {
                return false;
            }
        }

        return true;
    }

    public override void DrawBound(SKRect boundingRect, SKCanvas canvas, float absoluteRotation)
    {
        // There is no line to draw, as on MonoGame and raylib.
        if (Points.Count < 2)
        {
            return;
        }

        var paint = GetCachedPaint(boundingRect, absoluteRotation);

        // A closed outline sits inside its edge like Rectangle's and Circle's. The bounds arrive moved in by half
        // the stroke, which suits a rectangle but would move a polygon's points instead of insetting them, so
        // the path uses the shape's own bounds and the stroke is drawn as the inner half of one twice as wide.
        bool strokesInside = !IsFilled && IsClosed && IsOffsetAppliedForStroke && StrokeWidth > 0;
        SKRect pathBounds = boundingRect;
        if (strokesInside)
        {
            pathBounds.Inflate(StrokeWidth / 2, StrokeWidth / 2);
        }

        if (!IsCachedPathCurrent(pathBounds))
        {
            _cachedPath?.Dispose();
            _cachedPath = BuildPath(pathBounds);
            _cachedPathBounds = pathBounds;
            _cachedPathIsClosed = IsClosed;
            _cachedPathXUnits = PointXUnits;
            _cachedPathYUnits = PointYUnits;
            _cachedPathPoints.Clear();
            _cachedPathPoints.AddRange(Points);
            _cachedInsideStroke?.Dispose();
            _cachedInsideStroke = null;
        }

        SKPath? insideStroke = strokesInside ? GetInsideStroke(paint) : null;
        if (insideStroke == null)
        {
            canvas.DrawPath(_cachedPath, paint);
            return;
        }

        // The inside stroke is already the outline's shape, so it is filled; a dash is already cut into it.
        SKPathEffect? pathEffect = paint.PathEffect;
        paint.Style = SKPaintStyle.Fill;
        paint.PathEffect = null;
        canvas.DrawPath(insideStroke, paint);
        paint.Style = SKPaintStyle.Stroke;
        paint.PathEffect = pathEffect;
    }

    SKPath? _cachedInsideStroke;
    float _cachedInsideStrokeWidth;
    float _cachedInsideStrokeDash;
    float _cachedInsideStrokeGap;

    // The part of a stroke twice as wide (dashed like the paint) that lies inside the path. Null if Skia
    // cannot intersect the two, in which case the plain stroke draws.
    SKPath? GetInsideStroke(SKPaint paint)
    {
        if (_cachedInsideStroke == null
            || _cachedInsideStrokeWidth != StrokeWidth
            || _cachedInsideStrokeDash != StrokeDashLength
            || _cachedInsideStrokeGap != StrokeGapLength)
        {
            _cachedInsideStroke?.Dispose();
            using SKPaint doubled = new SKPaint
            {
                Style = SKPaintStyle.Stroke,
                StrokeWidth = StrokeWidth * 2,
                StrokeJoin = paint.StrokeJoin,
                StrokeMiter = paint.StrokeMiter,
                StrokeCap = paint.StrokeCap,
                PathEffect = paint.PathEffect,
            };
            using SKPath doubledStroke = doubled.GetFillPath(_cachedPath!);
            _cachedInsideStroke = doubledStroke.Op(_cachedPath, SKPathOp.Intersect);
            _cachedInsideStrokeWidth = StrokeWidth;
            _cachedInsideStrokeDash = StrokeDashLength;
            _cachedInsideStrokeGap = StrokeGapLength;
        }
        return _cachedInsideStroke;
    }

    /// <inheritdoc/>
    public override void Dispose()
    {
        _cachedPath?.Dispose();
        _cachedPath = null;
        _cachedInsideStroke?.Dispose();
        _cachedInsideStroke = null;
        base.Dispose();
    }

    SKPath BuildPath(SKRect boundingRect)
    {
        using var builder = new SKPathBuilder();

        var thisPosition = new SKPoint(boundingRect.Left, boundingRect.Top);

        ScalePoint(Points[0], boundingRect.Width, boundingRect.Height, out float firstX, out float firstY);
        SKPoint first = new SKPoint(firstX, firstY) + thisPosition;

        builder.MoveTo(first);

        for (int i = 1; i < Points.Count; i++)
        {
            var point = Points[i];
            ScalePoint(point, boundingRect.Width, boundingRect.Height, out float x, out float y);

            builder.LineTo(new SKPoint(x, y) + thisPosition);
        }

        if (IsClosed)
        {
            builder.LineTo(first);
            builder.Close();
        }

        return builder.Detach();
    }
}
