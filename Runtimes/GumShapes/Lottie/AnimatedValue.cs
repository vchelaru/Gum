using System;
using System.Numerics;
using System.Text.Json;

namespace Gum.Lottie;

/// <summary>A number, vector, color or list of gradient stops that is either constant or keyframed.</summary>
internal sealed class AnimatedValue
{
    private sealed class Keyframe
    {
        public Keyframe(float time, float[] start, float[] end, Easing easing, Contour? motionPath)
        {
            Time = time;
            Start = start;
            End = end;
            Easing = easing;
            MotionPath = motionPath;
        }

        public float Time { get; }
        public float[] Start { get; }
        public float[] End { get; }
        public Easing Easing { get; }

        /// <summary>The curve a position follows to the next keyframe, or null for a straight line.</summary>
        public Contour? MotionPath { get; }
    }

    private readonly Keyframe[] _keyframes;
    private readonly float[] _constant;

    private AnimatedValue(float[] constant, Keyframe[] keyframes)
    {
        _constant = constant;
        _keyframes = keyframes;
    }

    public bool IsAnimated => _keyframes.Length > 0;

    public static AnimatedValue Parse(JsonElement? property, params float[] fallback)
    {
        if (property is not { } element)
        {
            return new AnimatedValue(fallback, Array.Empty<Keyframe>());
        }
        JsonElement values = element.ValueKind == JsonValueKind.Object ? element.GetProperty("k") : element;
        if (!LottieJson.IsKeyframed(values))
        {
            float[] constant = LottieJson.Floats(values);
            return new AnimatedValue(constant.Length > 0 ? constant : fallback, Array.Empty<Keyframe>());
        }
        int count = values.GetArrayLength();
        Keyframe[] keyframes = new Keyframe[count];
        for (int i = 0; i < count; i++)
        {
            JsonElement source = values[i];
            float[] start = fallback;
            if (LottieJson.Get(source, "s") is { } ownStart)
            {
                start = LottieJson.Floats(ownStart);
            }
            else if (i > 0)
            {
                start = keyframes[i - 1].End;
            }
            // Older files give each keyframe its end value, newer ones leave it to the next keyframe's start.
            float[] end = start;
            if (LottieJson.Get(source, "e") is { } ownEnd)
            {
                end = LottieJson.Floats(ownEnd);
            }
            else if (i + 1 < count && LottieJson.Get(values[i + 1], "s") is { } nextStart)
            {
                end = LottieJson.Floats(nextStart);
            }
            keyframes[i] = new Keyframe(
                source.GetProperty("t").GetSingle(), start, end, Easing.Parse(source), ParseMotionPath(source, start, end));
        }
        return new AnimatedValue(Array.Empty<float>(), keyframes);
    }

    public float NumberAt(float time) => ComponentAt(time, 0);

    public Vector2 VectorAt(float time)
    {
        if (_keyframes.Length == 0)
        {
            return LottieJson.ToVector(_constant);
        }
        int index = KeyframeIndex.Find(_keyframes, static keyframe => keyframe.Time, time);
        if (index < 0)
        {
            return LottieJson.ToVector(_keyframes[0].Start);
        }
        Keyframe current = _keyframes[index];
        if (index == _keyframes.Length - 1 || current.Easing.IsHold)
        {
            return LottieJson.ToVector(current.Start);
        }
        float progress = ProgressAt(index, time);
        if (current.MotionPath != null)
        {
            return PathTrimmer.PointAt(current.MotionPath, Math.Clamp(current.Easing.At(0, progress), 0f, 1f));
        }
        Vector2 start = LottieJson.ToVector(current.Start);
        Vector2 end = LottieJson.ToVector(current.End);
        return new Vector2(
            start.X + (end.X - start.X) * current.Easing.At(0, progress),
            start.Y + (end.Y - start.Y) * current.Easing.At(1, progress));
    }

    /// <summary>One component of the value, such as the green of a color.</summary>
    public float ComponentAt(float time, int component)
    {
        if (_keyframes.Length == 0)
        {
            return ComponentOf(_constant, component);
        }
        int index = KeyframeIndex.Find(_keyframes, static keyframe => keyframe.Time, time);
        if (index < 0)
        {
            return ComponentOf(_keyframes[0].Start, component);
        }
        Keyframe current = _keyframes[index];
        float start = ComponentOf(current.Start, component);
        if (index == _keyframes.Length - 1 || current.Easing.IsHold)
        {
            return start;
        }
        float end = ComponentOf(current.End, component);
        return start + (end - start) * current.Easing.At(component, ProgressAt(index, time));
    }

    /// <summary>Every component at once. Makes a list, so it is for values read rarely, such as gradient stops.</summary>
    public float[] ListAt(float time)
    {
        float[] values = new float[(_keyframes.Length == 0 ? _constant : _keyframes[0].Start).Length];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = ComponentAt(time, i);
        }
        return values;
    }

    private float ProgressAt(int index, float time) =>
        (time - _keyframes[index].Time) / (_keyframes[index + 1].Time - _keyframes[index].Time);

    // A color may leave out its alpha and a scale its second number.
    private static float ComponentOf(float[] values, int component) =>
        component < values.Length ? values[component] : values.Length > 0 ? values[^1] : 0;

    private static Contour? ParseMotionPath(JsonElement source, float[] start, float[] end)
    {
        if (!LottieJson.HasItems(source, "to") || !LottieJson.HasItems(source, "ti"))
        {
            return null;
        }
        Vector2 outTangent = LottieJson.ToVector(LottieJson.Floats(source.GetProperty("to")));
        Vector2 inTangent = LottieJson.ToVector(LottieJson.Floats(source.GetProperty("ti")));
        if (outTangent == Vector2.Zero && inTangent == Vector2.Zero)
        {
            return null;
        }
        Vector2 a = LottieJson.ToVector(start);
        Vector2 b = LottieJson.ToVector(end);
        return new Contour(new[] { a, a + outTangent, b + inTangent, b }, false);
    }
}
