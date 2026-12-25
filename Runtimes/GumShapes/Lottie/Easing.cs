using System;
using System.Text.Json;

namespace Gum.Lottie;

/// <summary>How a keyframe moves toward the next one. Each component of the value can have its own curve.</summary>
internal readonly struct Easing
{
    private readonly float[]? _outX;
    private readonly float[]? _outY;
    private readonly float[]? _inX;
    private readonly float[]? _inY;

    private Easing(bool isHold, float[]? outX, float[]? outY, float[]? inX, float[]? inY)
    {
        IsHold = isHold;
        _outX = outX;
        _outY = outY;
        _inX = inX;
        _inY = inY;
    }

    /// <summary>Whether the value stays put until the next keyframe.</summary>
    public bool IsHold { get; }

    public static Easing Parse(JsonElement key)
    {
        bool isHold = LottieJson.Flag(key, "h");
        if (LottieJson.Get(key, "o") is not { } leaving || LottieJson.Get(key, "i") is not { } arriving)
        {
            return new Easing(isHold, null, null, null, null);
        }
        return new Easing(
            isHold,
            LottieJson.Floats(leaving.GetProperty("x")),
            LottieJson.Floats(leaving.GetProperty("y")),
            LottieJson.Floats(arriving.GetProperty("x")),
            LottieJson.Floats(arriving.GetProperty("y")));
    }

    public float At(int component, float progress)
    {
        if (_outX == null || _outY == null || _inX == null || _inY == null)
        {
            return progress;
        }
        return Bezier.Ease(
            Pick(_outX, component),
            Pick(_outY, component),
            Pick(_inX, component),
            Pick(_inY, component),
            progress);
    }

    private static float Pick(float[] values, int component) => values[Math.Min(component, values.Length - 1)];
}
