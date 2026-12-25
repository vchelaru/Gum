using System;
using System.Collections.Generic;
using System.Numerics;

namespace Gum.Lottie;

/// <summary>The animated ends and stops of a gradient.</summary>
internal sealed class LottieGradient
{
    private const int NumbersPerColorStop = 4;

    private readonly bool _isRadial;
    private readonly AnimatedValue _start;
    private readonly AnimatedValue _end;
    private readonly AnimatedValue _stops;
    private readonly int _colorStopCount;
    private readonly GradientStop[]? _constantStops;
    private readonly GradientPaint? _constant;

    public LottieGradient(bool isRadial, AnimatedValue start, AnimatedValue end, AnimatedValue stops, int colorStopCount)
    {
        _isRadial = isRadial;
        _start = start;
        _end = end;
        _stops = stops;
        _colorStopCount = colorStopCount;
        if (!stops.IsAnimated)
        {
            _constantStops = CreateStops(stops.ListAt(0));
            if (!start.IsAnimated && !end.IsAnimated)
            {
                _constant = Create(0);
            }
        }
    }

    /// <summary>
    /// The gradient at a time. While nothing about it is animated this is the same object every time, and so is its list
    /// of stops while only the ends move.
    /// </summary>
    public GradientPaint At(float time) => _constant ?? Create(time);

    private GradientPaint Create(float time) => new GradientPaint(
        _isRadial, _start.VectorAt(time), _end.VectorAt(time), _constantStops ?? CreateStops(_stops.ListAt(time)));

    // Lottie lists the color stops first and the opacity stops after them, each with positions of their own.
    private GradientStop[] CreateStops(float[] values)
    {
        int colorCount = Math.Min(_colorStopCount, values.Length / NumbersPerColorStop);
        int firstAlpha = colorCount * NumbersPerColorStop;
        List<float> positions = new List<float>();
        for (int i = 0; i < colorCount; i++)
        {
            positions.Add(values[i * NumbersPerColorStop]);
        }
        for (int i = firstAlpha; i + 1 < values.Length; i += 2)
        {
            if (!positions.Contains(values[i]))
            {
                positions.Add(values[i]);
            }
        }
        // Two color stops at one position are a hard edge, so only a file without opacity stops keeps its list as it is.
        bool hasAlpha = firstAlpha + 1 < values.Length;
        GradientStop[] stops = new GradientStop[positions.Count];
        if (!hasAlpha)
        {
            for (int i = 0; i < stops.Length; i++)
            {
                stops[i] = new GradientStop(positions[i], new Vector4(ColorOf(values, i), 1));
            }
        }
        else
        {
            positions.Sort();
            for (int i = 0; i < stops.Length; i++)
            {
                stops[i] = new GradientStop(
                    positions[i],
                    new Vector4(ColorAt(values, colorCount, positions[i]), AlphaAt(values, firstAlpha, positions[i])));
            }
        }
        return stops;
    }

    private static Vector3 ColorOf(float[] values, int stop) => new Vector3(
        values[stop * NumbersPerColorStop + 1],
        values[stop * NumbersPerColorStop + 2],
        values[stop * NumbersPerColorStop + 3]);

    private static Vector3 ColorAt(float[] values, int count, float position)
    {
        for (int i = 0; i < count; i++)
        {
            float next = values[i * NumbersPerColorStop];
            if (next >= position)
            {
                if (i == 0)
                {
                    return ColorOf(values, 0);
                }
                float previous = values[(i - 1) * NumbersPerColorStop];
                return Vector3.Lerp(ColorOf(values, i - 1), ColorOf(values, i), Fraction(previous, next, position));
            }
        }
        return count > 0 ? ColorOf(values, count - 1) : Vector3.Zero;
    }

    private static float AlphaAt(float[] values, int first, float position)
    {
        int last = first;
        for (int i = first; i + 1 < values.Length; i += 2)
        {
            if (values[i] >= position)
            {
                return i == first
                    ? values[i + 1]
                    : float.Lerp(values[i - 1], values[i + 1], Fraction(values[i - 2], values[i], position));
            }
            last = i;
        }
        return values[last + 1];
    }

    private static float Fraction(float from, float to, float position) =>
        to > from ? (position - from) / (to - from) : 1;
}
