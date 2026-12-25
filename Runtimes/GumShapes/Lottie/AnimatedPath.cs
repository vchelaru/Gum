using System.Numerics;
using System.Text.Json;

namespace Gum.Lottie;

/// <summary>An outline that is either constant or morphs between keyframes.</summary>
internal sealed class AnimatedPath
{
    private readonly record struct Keyframe(float Time, Contour Start, Contour End, Easing Easing);

    private readonly Keyframe[] _keyframes;

    private AnimatedPath(Keyframe[] keyframes)
    {
        _keyframes = keyframes;
    }

    /// <param name="property">The path property.</param>
    /// <param name="isClosedByDefault">Whether an outline that does not say so itself is closed. Old files say it on the shape.</param>
    public static AnimatedPath Parse(JsonElement property, bool isClosedByDefault)
    {
        JsonElement values = property.GetProperty("k");
        if (!LottieJson.IsKeyframed(values))
        {
            Contour contour = ParseContour(values, isClosedByDefault);
            return new AnimatedPath(new[] { new Keyframe(0, contour, contour, default) });
        }
        int count = values.GetArrayLength();
        Keyframe[] keyframes = new Keyframe[count];
        for (int i = 0; i < count; i++)
        {
            JsonElement source = values[i];
            Contour start = LottieJson.Get(source, "s") is { } ownStart
                ? ParseContour(ownStart, isClosedByDefault)
                : keyframes[i - 1].End;
            Contour end = start;
            if (LottieJson.Get(source, "e") is { } ownEnd)
            {
                end = ParseContour(ownEnd, isClosedByDefault);
            }
            else if (i + 1 < count && LottieJson.Get(values[i + 1], "s") is { } nextStart)
            {
                end = ParseContour(nextStart, isClosedByDefault);
            }
            keyframes[i] = new Keyframe(source.GetProperty("t").GetSingle(), start, end, Easing.Parse(source));
        }
        return new AnimatedPath(keyframes);
    }

    /// <summary>The outline at a time. While it is not morphing this is the same object every time.</summary>
    public Contour At(float time)
    {
        int index = KeyframeIndex.Find(_keyframes, static keyframe => keyframe.Time, time);
        if (index < 0)
        {
            return _keyframes[0].Start;
        }
        Keyframe current = _keyframes[index];
        Contour from = current.Start;
        Contour to = current.End;
        if (index == _keyframes.Length - 1 || current.Easing.IsHold || from.Points.Length != to.Points.Length)
        {
            return from;
        }
        float progress = current.Easing.At(0, (time - current.Time) / (_keyframes[index + 1].Time - current.Time));
        if (progress == 0)
        {
            return from;
        }
        Vector2[] points = new Vector2[from.Points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = Vector2.Lerp(from.Points[i], to.Points[i], progress);
        }
        return new Contour(points, from.IsClosed);
    }

    private static Contour ParseContour(JsonElement element, bool isClosedByDefault)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            element = element[0];
        }
        bool isClosed = LottieJson.Get(element, "c") != null ? LottieJson.Flag(element, "c") : isClosedByDefault;
        return Contour.FromVertices(
            ParsePoints(element.GetProperty("v")),
            ParsePoints(element.GetProperty("i")),
            ParsePoints(element.GetProperty("o")),
            isClosed);
    }

    private static Vector2[] ParsePoints(JsonElement list)
    {
        Vector2[] points = new Vector2[list.GetArrayLength()];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = LottieJson.ToVector(LottieJson.Floats(list[i]));
        }
        return points;
    }
}
