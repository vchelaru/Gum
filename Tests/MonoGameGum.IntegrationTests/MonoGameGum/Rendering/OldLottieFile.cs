using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// Rewrites a Lottie file from an exporter older than 4.1.9 for Skia, which reads its 0 to 255 colors as 0 to 1 and draws
/// nearly everything white. Only the reference picture needs it: Gum reads the original.
/// </summary>
internal static class OldLottieFile
{
    public static string UpgradeForSkia(string json)
    {
        JsonNode root = JsonNode.Parse(json)!;
        if (!Version.TryParse((string?)root["v"], out Version? version) || version >= new Version(4, 1, 9))
        {
            return json;
        }
        Upgrade(root);
        return root.ToJsonString();
    }

    private static void Upgrade(JsonNode? node)
    {
        if (node is JsonArray array)
        {
            foreach (JsonNode? child in array)
            {
                Upgrade(child);
            }
        }
        else if (node is JsonObject item)
        {
            string? type = item["ty"] is JsonValue value && value.TryGetValue(out string? text) ? text : null;
            if (type is "fl" or "st")
            {
                ScaleColor(item["c"]!["k"]!.AsArray());
            }
            else if (type == "sh")
            {
                Close(item["ks"]!["k"]!, (bool?)item["closed"] ?? false);
            }
            if (item["masksProperties"] is JsonArray masks)
            {
                foreach (JsonNode? mask in masks)
                {
                    Close(mask!["pt"]!["k"]!, (bool?)mask["cl"] ?? true);
                }
            }
            foreach (KeyValuePair<string, JsonNode?> child in item)
            {
                Upgrade(child.Value);
            }
        }
    }

    // A constant color is a list of numbers, an animated one a list of keyframes with a start and an end color.
    private static void ScaleColor(JsonArray values)
    {
        for (int i = 0; i < values.Count; i++)
        {
            if (values[i] is not JsonObject keyframe)
            {
                values[i] = (float)values[i]! / 255f;
                continue;
            }
            foreach (string end in new[] { "s", "e" })
            {
                if (keyframe[end] is JsonArray color)
                {
                    ScaleColor(color);
                }
            }
        }
    }

    // Old files say on the shape or the mask whether its outline is closed, newer ones on the outline.
    private static void Close(JsonNode outline, bool isClosed)
    {
        if (outline is JsonObject shape)
        {
            shape["c"] = isClosed;
            return;
        }
        foreach (JsonNode? keyframe in outline.AsArray())
        {
            foreach (string end in new[] { "s", "e" })
            {
                if (keyframe?[end] is JsonArray shapes)
                {
                    shapes[0]!["c"] = isClosed;
                }
            }
        }
    }
}
