using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using GumKeys = Gum.Forms.Input.Keys;

namespace Gum.Tests.Shared;

/// <summary>
/// Pins a host's whole Gum-key-to-engine-key table by the engine's own key names, so a wrong key code,
/// or an engine package that renumbers its keys, fails by name.
/// </summary>
internal static class KeyTablePins
{
    /// <summary>
    /// Asserts that <paramref name="table"/> holds exactly the pairs in <paramref name="expected"/>:
    /// <c>GumKey=EngineKey</c> separated by whitespace, or one name when both sides are spelled the same.
    /// </summary>
    public static void AssertTable<TEngineKey>(IReadOnlyDictionary<GumKeys, TEngineKey> table, string expected)
        where TEngineKey : struct, Enum
    {
        Dictionary<GumKeys, TEngineKey> pinned = expected
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('='))
            .ToDictionary(names => Enum.Parse<GumKeys>(names[0]), names => Enum.Parse<TEngineKey>(names[^1]));

        List<string> wrong = pinned.Keys.Union(table.Keys)
            .Where(key => !pinned.TryGetValue(key, out TEngineKey want)
                || !table.TryGetValue(key, out TEngineKey actual)
                || !EqualityComparer<TEngineKey>.Default.Equals(want, actual))
            .Select(key => $"{key}: expected {Describe(pinned, key)}, was {Describe(table, key)}")
            .ToList();
        wrong.ShouldBeEmpty();
    }

    private static string Describe<TEngineKey>(IReadOnlyDictionary<GumKeys, TEngineKey> table, GumKeys key)
        where TEngineKey : struct, Enum =>
        table.TryGetValue(key, out TEngineKey value) ? value.ToString() : "unmapped";
}
