using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// A Polygon's <c>Points</c>, the only variable besides the reference lines that is a list. The tool's Variables tab
/// and <c>gumcli edit</c> share it.
/// </summary>
public static class PolygonPoints
{
    /// <summary>The variable's name on the Polygon.</summary>
    public const string VariableName = "Points";

    /// <summary>The type the variable's list is saved with, which is the type of one point.</summary>
    public const string ItemType = "Vector2";

    // A triangle, whose last point repeats the first to close it.
    private const int MinimumCount = 4;

    /// <summary>Whether a polygon can have this many points.</summary>
    public static bool IsEnough(int count) => count >= MinimumCount;

    /// <summary>Whether <paramref name="points"/> ends where it starts. A runtime draws no line from the last point to the first.</summary>
    internal static bool IsClosed(IReadOnlyList<Vector2> points) => points[0] == points[points.Count - 1];

    /// <summary>Whether <paramref name="rootName"/> is the point list of <paramref name="typeElement"/>.</summary>
    internal static bool IsPoints(string rootName, ElementSave typeElement, IVariableDefinedByTypeLogic variableDefinedByType) =>
        rootName == VariableName && variableDefinedByType.GetIfVariableListIsDefinedByType(rootName, typeElement);

    /// <summary>Reads <c>[[x, y], ...]</c>. Throws <see cref="EditException"/> when it is anything else.</summary>
    internal static List<Vector2> Parse(JsonElement value, string displayName)
    {
        if (value.ValueKind != JsonValueKind.Array || !value.EnumerateArray().All(IsPoint))
        {
            throw new EditException($"\"{displayName}\" takes a list of points, such as [[0, 0], [32, 0], [16, 32], [0, 0]].");
        }
        List<Vector2> points = value.EnumerateArray()
            .Select(point => new Vector2(GetSingle(point[0], displayName), GetSingle(point[1], displayName))).ToList();
        if (!IsEnough(points.Count))
        {
            throw new EditException($"\"{displayName}\" needs at least {MinimumCount} points. The last one repeats the first to close the outline.");
        }
        return points;
    }

    private static float GetSingle(JsonElement number, string displayName) =>
        VariableValueConverter.TryGetSingle(number, out float single)
            ? single
            : throw new EditException($"{number.GetRawText()} is not a valid float value for \"{displayName}\".");

    private static bool IsPoint(JsonElement point) =>
        point.ValueKind == JsonValueKind.Array && point.GetArrayLength() == 2
        && point.EnumerateArray().All(number => number.ValueKind == JsonValueKind.Number);
}
