using System.Numerics;

namespace Gum.Lottie;

/// <summary>Cubic curve math.</summary>
internal static class Bezier
{
    private const int EaseSteps = 24;

    public static Vector2 Point(Vector2 a, Vector2 b, Vector2 c, Vector2 d, float t)
    {
        if (t >= 1f)
        {
            return d;
        }
        float u = 1 - t;
        return a * (u * u * u) + b * (3 * u * u * t) + c * (3 * u * t * t) + d * (t * t * t);
    }

    /// <summary>The curve between two positions of another curve.</summary>
    public static (Vector2 A, Vector2 B, Vector2 C, Vector2 D) Part(
        Vector2 a, Vector2 b, Vector2 c, Vector2 d, float from, float to)
    {
        if (to < 1f)
        {
            Vector2 ab = Vector2.Lerp(a, b, to);
            Vector2 bc = Vector2.Lerp(b, c, to);
            Vector2 cd = Vector2.Lerp(c, d, to);
            Vector2 abc = Vector2.Lerp(ab, bc, to);
            Vector2 bcd = Vector2.Lerp(bc, cd, to);
            b = ab;
            c = abc;
            d = Vector2.Lerp(abc, bcd, to);
        }
        if (from > 0f)
        {
            float t = from / to;
            Vector2 ab = Vector2.Lerp(a, b, t);
            Vector2 bc = Vector2.Lerp(b, c, t);
            Vector2 cd = Vector2.Lerp(c, d, t);
            Vector2 abc = Vector2.Lerp(ab, bc, t);
            Vector2 bcd = Vector2.Lerp(bc, cd, t);
            a = Vector2.Lerp(abc, bcd, t);
            b = bcd;
            c = cd;
        }
        return (a, b, c, d);
    }

    /// <summary>The eased progress between two keyframes, like CSS cubic-bezier(x1, y1, x2, y2).</summary>
    public static float Ease(float x1, float y1, float x2, float y2, float x)
    {
        if (x <= 0f)
        {
            return 0f;
        }
        if (x >= 1f)
        {
            return 1f;
        }
        if (x1 == y1 && x2 == y2)
        {
            return x;
        }
        float low = 0f;
        float high = 1f;
        for (int i = 0; i < EaseSteps; i++)
        {
            float middle = (low + high) * 0.5f;
            if (Axis(x1, x2, middle) < x)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }
        return Axis(y1, y2, (low + high) * 0.5f);
    }

    private static float Axis(float a, float b, float t) =>
        ((1 + 3 * a - 3 * b) * t + 3 * b - 6 * a) * t * t + 3 * a * t;
}
