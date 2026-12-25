using System;
using System.Collections.Generic;
using System.Numerics;

namespace Gum.Lottie;

/// <summary>Cuts outlines by length, for trim paths and motion paths.</summary>
internal static class PathTrimmer
{
    private const int SamplesPerCurve = 32;

    /// <summary>
    /// Keeps the part of the contours between two fractions of their total length. The offset moves both
    /// fractions and wraps around the end.
    /// </summary>
    public static Contour[] Trim(Contour[] contours, float start, float end, float offset)
    {
        float from = Math.Min(start, end);
        float to = Math.Max(start, end);
        if (to - from >= 1f)
        {
            return contours;
        }
        float total = 0;
        foreach (Contour contour in contours)
        {
            total += contour.Length;
        }
        if (to <= from || total <= 0)
        {
            return Array.Empty<Contour>();
        }
        from += offset;
        to += offset;
        float wholeTurns = MathF.Floor(from);
        from -= wholeTurns;
        to -= wholeTurns;

        List<Contour> result = new List<Contour>();
        float before = 0;
        foreach (Contour contour in contours)
        {
            float length = contour.Length;
            float first = from * total - before;
            float last = to * total - before;
            Vector2[]? main = Cut(contour, first, Math.Min(last, length));
            Vector2[]? wrapped = to > 1f ? Cut(contour, 0, Math.Min(last - total, length)) : null;
            if (main != null && wrapped != null && contour.IsClosed && main[^1] == wrapped[0])
            {
                // One piece that runs through the point where the closed outline starts.
                Vector2[] joined = new Vector2[main.Length + wrapped.Length - 1];
                main.CopyTo(joined, 0);
                Array.Copy(wrapped, 1, joined, main.Length, wrapped.Length - 1);
                main = joined;
                wrapped = null;
            }
            if (main != null)
            {
                result.Add(new Contour(main, false));
            }
            if (wrapped != null)
            {
                result.Add(new Contour(wrapped, false));
            }
            before += length;
        }
        return result.ToArray();
    }

    /// <summary>The point at a fraction of a contour's length.</summary>
    public static Vector2 PointAt(Contour contour, float fraction)
    {
        Vector2[] points = contour.Points;
        if (contour.Length <= 0)
        {
            return points[0];
        }
        (int curve, float t) = Locate(contour.Lengths, fraction * contour.Length);
        return Bezier.Point(points[curve * 3], points[curve * 3 + 1], points[curve * 3 + 2], points[curve * 3 + 3], t);
    }

    /// <summary>The running length at every sample: a leading zero, then the same number of entries for each curve.</summary>
    public static float[] Measure(Contour contour)
    {
        Vector2[] points = contour.Points;
        int curves = Math.Max(0, (points.Length - 1) / 3);
        float[] lengths = new float[curves * SamplesPerCurve + 1];
        for (int curve = 0; curve < curves; curve++)
        {
            int first = curve * 3;
            Vector2 last = points[first];
            for (int i = 1; i <= SamplesPerCurve; i++)
            {
                Vector2 point = Bezier.Point(
                    points[first], points[first + 1], points[first + 2], points[first + 3], i / (float)SamplesPerCurve);
                int index = curve * SamplesPerCurve + i;
                lengths[index] = lengths[index - 1] + Vector2.Distance(last, point);
                last = point;
            }
        }
        return lengths;
    }

    private static Vector2[]? Cut(Contour contour, float from, float to)
    {
        from = Math.Max(from, 0);
        float smallest = 1e-5f * Math.Max(contour.Length, 1e-6f);
        if (to - from <= smallest)
        {
            return null;
        }
        (int firstCurve, float firstT) = Locate(contour.Lengths, from);
        (int lastCurve, float lastT) = Locate(contour.Lengths, to);
        Vector2[] source = contour.Points;
        List<Vector2> points = new List<Vector2>((lastCurve - firstCurve + 1) * 3 + 1);
        for (int curve = firstCurve; curve <= lastCurve; curve++)
        {
            float start = curve == firstCurve ? firstT : 0f;
            float end = curve == lastCurve ? lastT : 1f;
            if (end <= start)
            {
                continue;
            }
            int first = curve * 3;
            (Vector2 a, Vector2 b, Vector2 c, Vector2 d) = Bezier.Part(
                source[first], source[first + 1], source[first + 2], source[first + 3], start, end);
            if (points.Count == 0)
            {
                points.Add(a);
            }
            points.Add(b);
            points.Add(c);
            points.Add(d);
        }
        return points.Count > 1 ? points.ToArray() : null;
    }

    private static (int Curve, float T) Locate(float[] lengths, float length)
    {
        int index = Array.BinarySearch(lengths, length);
        float position = index;
        if (index < 0)
        {
            int next = ~index;
            position = next >= lengths.Length
                ? lengths.Length - 1
                : next - 1 + (length - lengths[next - 1]) / (lengths[next] - lengths[next - 1]);
        }
        int curves = (lengths.Length - 1) / SamplesPerCurve;
        int curve = Math.Min((int)(position / SamplesPerCurve), curves - 1);
        return (curve, position / SamplesPerCurve - curve);
    }
}
