using System;
using System.Numerics;
using System.Text.Json;

namespace Gum.Lottie;

/// <summary>Reads the loosely typed values of a Lottie file: most members are optional and a number may be a one-item list.</summary>
internal static class LottieJson
{
    public static JsonElement? Get(JsonElement element, string name)
    {
        if (element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(name, out JsonElement value)
            && value.ValueKind != JsonValueKind.Null)
        {
            return value;
        }
        return null;
    }

    public static float Number(JsonElement element, string name, float fallback) =>
        Get(element, name) is { ValueKind: JsonValueKind.Number } value ? value.GetSingle() : fallback;

    public static int? Integer(JsonElement element, string name) =>
        Get(element, name) is { ValueKind: JsonValueKind.Number } value ? (int)value.GetSingle() : null;

    public static string? Text(JsonElement element, string name) =>
        Get(element, name) is { ValueKind: JsonValueKind.String } value ? value.GetString() : null;

    public static bool Flag(JsonElement element, string name)
    {
        if (Get(element, name) is not { } value)
        {
            return false;
        }
        return value.ValueKind == JsonValueKind.True
            || (value.ValueKind == JsonValueKind.Number && value.GetSingle() != 0);
    }

    public static bool HasItems(JsonElement element, string name) =>
        Get(element, name) is { ValueKind: JsonValueKind.Array } value && value.GetArrayLength() > 0;

    public static bool IsKeyframed(JsonElement values) =>
        values.ValueKind == JsonValueKind.Array
        && values.GetArrayLength() > 0
        && values[0].ValueKind == JsonValueKind.Object
        && values[0].TryGetProperty("t", out _);

    public static float[] Floats(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array)
        {
            return new[] { element.GetSingle() };
        }
        float[] values = new float[element.GetArrayLength()];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = element[i].GetSingle();
        }
        return values;
    }

    public static Vector2 ToVector(float[] values) =>
        new Vector2(values[0], values.Length > 1 ? values[1] : values[0]);
}
