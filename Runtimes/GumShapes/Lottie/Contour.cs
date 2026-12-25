using System;
using System.Collections.Generic;
using System.Numerics;

namespace Gum.Lottie;

/// <summary>One outline: a start point followed by three points (two controls and an end) per cubic curve.</summary>
internal sealed class Contour
{
    // How far the control points of a quarter circle sit along its tangents.
    private const float QuarterCircle = 0.5522848f;

    private float[]? _lengths;

    public Contour(Vector2[] points, bool isClosed)
    {
        Points = points;
        IsClosed = isClosed;
    }

    /// <summary>Never changed after construction, so the same contour always means the same outline.</summary>
    public Vector2[] Points { get; }

    /// <summary>Whether a stroke joins the two ends. A closed contour's last point repeats its first.</summary>
    public bool IsClosed { get; }

    /// <summary>The running length at every sample along the contour. See <see cref="PathTrimmer.Measure"/>.</summary>
    public float[] Lengths => _lengths ??= PathTrimmer.Measure(this);

    public float Length => Lengths[^1];

    public Contour Transformed(Matrix3x2 matrix)
    {
        Vector2[] points = new Vector2[Points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = Vector2.Transform(Points[i], matrix);
        }
        return new Contour(points, IsClosed);
    }

    /// <summary>Builds a contour from Lottie's vertices and their relative in and out tangents.</summary>
    public static Contour FromVertices(
        IReadOnlyList<Vector2> vertices, IReadOnlyList<Vector2> inTangents, IReadOnlyList<Vector2> outTangents, bool isClosed)
    {
        int count = vertices.Count;
        if (count == 0)
        {
            return new Contour(Array.Empty<Vector2>(), isClosed);
        }
        int segments = isClosed ? count : count - 1;
        Vector2[] points = new Vector2[segments * 3 + 1];
        points[0] = vertices[0];
        for (int i = 0; i < segments; i++)
        {
            int next = (i + 1) % count;
            points[i * 3 + 1] = vertices[i] + outTangents[i];
            points[i * 3 + 2] = vertices[next] + inTangents[next];
            points[i * 3 + 3] = vertices[next];
        }
        return new Contour(points, isClosed);
    }

    /// <summary>Whether the outline is an upright rectangle with straight edges, and which one.</summary>
    public bool TryGetRectangle(out Vector2 position, out Vector2 size)
    {
        position = Vector2.Zero;
        size = Vector2.Zero;
        const int CurvesPerRectangle = 4;
        if (!IsClosed || Points.Length != CurvesPerRectangle * 3 + 1)
        {
            return false;
        }
        for (int i = 0; i < CurvesPerRectangle; i++)
        {
            Vector2 start = Points[i * 3];
            Vector2 end = Points[i * 3 + 3];
            // Every second edge runs along the other axis.
            bool isHorizontal = Points[0].Y == Points[3].Y == (i % 2 == 0);
            if (Points[i * 3 + 1] != start || Points[i * 3 + 2] != end
                || (isHorizontal ? start.Y != end.Y : start.X != end.X))
            {
                return false;
            }
        }
        Vector2 opposite = Points[6];
        position = Vector2.Min(Points[0], opposite);
        size = Vector2.Max(Points[0], opposite) - position;
        return true;
    }

    public static Contour Ellipse(Vector2 center, Vector2 size, bool isReversed)
    {
        Vector2 radius = size * 0.5f;
        Vector2 tangent = radius * QuarterCircle;
        float side = isReversed ? -1f : 1f;
        Vector2[] vertices =
        {
            center + new Vector2(0, -radius.Y),
            center + new Vector2(radius.X * side, 0),
            center + new Vector2(0, radius.Y),
            center + new Vector2(-radius.X * side, 0),
        };
        Vector2[] outTangents =
        {
            new Vector2(tangent.X * side, 0),
            new Vector2(0, tangent.Y),
            new Vector2(-tangent.X * side, 0),
            new Vector2(0, -tangent.Y),
        };
        Vector2[] inTangents = { -outTangents[0], -outTangents[1], -outTangents[2], -outTangents[3] };
        return FromVertices(vertices, inTangents, outTangents, true);
    }

    /// <summary>
    /// A rectangle that runs clockwise from the top of its right edge, which is where Lottie starts trims and dashes.
    /// </summary>
    public static Contour Rectangle(Vector2 center, Vector2 size, float cornerRadius, bool isReversed)
    {
        Vector2 half = size * 0.5f;
        float radius = Math.Max(0, Math.Min(cornerRadius, Math.Min(Math.Abs(half.X), Math.Abs(half.Y))));
        List<Vector2> vertices = new List<Vector2>(8);
        List<Vector2> inTangents = new List<Vector2>(8);
        List<Vector2> outTangents = new List<Vector2>(8);

        void AddCorner(float x, float y, Vector2 arriving, Vector2 leaving)
        {
            Vector2 corner = center + new Vector2(x, y);
            if (radius <= 0)
            {
                vertices.Add(corner);
                inTangents.Add(Vector2.Zero);
                outTangents.Add(Vector2.Zero);
                return;
            }
            vertices.Add(corner - arriving * radius);
            inTangents.Add(Vector2.Zero);
            outTangents.Add(arriving * (radius * QuarterCircle));
            vertices.Add(corner + leaving * radius);
            inTangents.Add(-leaving * (radius * QuarterCircle));
            outTangents.Add(Vector2.Zero);
        }

        AddCorner(half.X, -half.Y, Vector2.UnitX, Vector2.UnitY);
        AddCorner(half.X, half.Y, Vector2.UnitY, -Vector2.UnitX);
        AddCorner(-half.X, half.Y, -Vector2.UnitX, -Vector2.UnitY);
        AddCorner(-half.X, -half.Y, -Vector2.UnitY, Vector2.UnitX);
        if (radius > 0)
        {
            // The first corner's curve belongs at the end, so the outline starts below it.
            MoveFirstToEnd(vertices);
            MoveFirstToEnd(inTangents);
            MoveFirstToEnd(outTangents);
        }
        if (!isReversed)
        {
            return FromVertices(vertices, inTangents, outTangents, true);
        }
        ReverseAfterFirst(vertices);
        ReverseAfterFirst(inTangents);
        ReverseAfterFirst(outTangents);
        return FromVertices(vertices, outTangents, inTangents, true);
    }

    private static void MoveFirstToEnd(List<Vector2> values)
    {
        values.Add(values[0]);
        values.RemoveAt(0);
    }

    private static void ReverseAfterFirst(List<Vector2> values) => values.Reverse(1, values.Count - 1);
}
