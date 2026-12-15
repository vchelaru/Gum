using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// Declares how a set of sibling "channel" variables (matched by their root names) collapse into a
/// single composite row in the variable grid, and how to compose/decompose between the channel values
/// and the composite value. Color is the first consumer (Red/Green/Blue -&gt; a single swatch); other
/// composites (e.g. Vector2) can be added by registering another descriptor with no new control flow.
/// </summary>
/// <param name="ChannelRootNames">
/// The root variable names that form the composite, in compose/decompose order (e.g. Red, Green, Blue).
/// Matched against each variable's root via <c>ObjectFinder.GetRootVariable</c>, never by display-name text.
/// </param>
/// <param name="CompositeNameFormat">
/// The composite member name template, where <c>{prefix}</c>/<c>{suffix}</c> are the affix surrounding the
/// channel root name in the underlying variable name (e.g. <c>Stroke</c> from <c>StrokeRed</c>).
/// </param>
/// <param name="Displayer">The WPF control type used to render the composite row.</param>
/// <param name="CompositeType">The type of the composed value (used to select/feed the displayer).</param>
/// <param name="Compose">Builds the composite value from the channel values, in <see cref="ChannelRootNames"/> order.</param>
/// <param name="Decompose">Splits the composite value back into one value per channel, in <see cref="ChannelRootNames"/> order.</param>
public record CompositeMemberDescriptor(
    string[] ChannelRootNames,
    string CompositeNameFormat,
    Type Displayer,
    Type CompositeType,
    Func<IReadOnlyList<object?>, object> Compose,
    Func<object, object?[]> Decompose)
{
    /// <summary>
    /// The literal token at the heart of <see cref="CompositeNameFormat"/> — the format with the
    /// <c>{prefix}</c>/<c>{suffix}</c> placeholders removed (e.g. <c>Color</c> from <c>{prefix}Color{suffix}</c>).
    /// </summary>
    private string CompositeToken => CompositeNameFormat
        .Replace("{prefix}", string.Empty)
        .Replace("{suffix}", string.Empty);

    /// <summary>
    /// If <paramref name="compositeName"/> is an instance of this descriptor's name format — the
    /// <see cref="CompositeToken"/> surrounded by some prefix/suffix (e.g. <c>StrokeColor</c>, <c>Color2</c>) —
    /// outputs the matching channel variable names in <see cref="ChannelRootNames"/> order (e.g.
    /// <c>StrokeColor</c> -&gt; StrokeRed/StrokeGreen/StrokeBlue) and returns true; otherwise returns false.
    /// This is the inverse of how <c>CompositeMemberLogic</c> builds the composite name from the channels.
    /// </summary>
    public bool TryGetChannelNames(string compositeName, out IReadOnlyList<string> channelNames)
    {
        string compositeToken = CompositeToken;
        int index = compositeName.IndexOf(compositeToken, StringComparison.Ordinal);
        if (index < 0)
        {
            channelNames = Array.Empty<string>();
            return false;
        }

        string prefix = compositeName.Substring(0, index);
        string suffix = compositeName.Substring(index + compositeToken.Length);

        channelNames = ChannelRootNames.Select(token => prefix + token + suffix).ToArray();
        return true;
    }

    /// <summary>
    /// Groups channel values into complete sets. <paramref name="valuesByRootName"/> maps each variable's root
    /// name to a value of the caller's choosing (a grid row, a variable name). Each root name containing the
    /// first channel token (e.g. "Red") defines a candidate set keyed by the affix surrounding the token
    /// (prefix "Stroke" from "StrokeRed", suffix "1" from "Red1"); every other channel must exist with that
    /// exact affix. Incomplete sets produce no group.
    /// </summary>
    public List<CompositeChannelGroup<T>> GroupChannels<T>(IReadOnlyDictionary<string, T> valuesByRootName)
    {
        string firstToken = ChannelRootNames[0];

        List<CompositeChannelGroup<T>> groups = new();
        foreach (KeyValuePair<string, T> kvp in valuesByRootName)
        {
            int index = kvp.Key.IndexOf(firstToken, StringComparison.Ordinal);
            if (index < 0)
            {
                continue;
            }
            string prefix = kvp.Key.Substring(0, index);
            string suffix = kvp.Key.Substring(index + firstToken.Length);

            List<T> members = new();
            List<string> channelRootNames = new();
            foreach (string token in ChannelRootNames)
            {
                string siblingRootName = prefix + token + suffix;
                if (!valuesByRootName.TryGetValue(siblingRootName, out T? sibling))
                {
                    break;
                }
                members.Add(sibling);
                channelRootNames.Add(siblingRootName);
            }

            if (members.Count == ChannelRootNames.Length)
            {
                string compositeName = CompositeNameFormat.Replace("{prefix}", prefix).Replace("{suffix}", suffix);
                groups.Add(new CompositeChannelGroup<T>(prefix, suffix, compositeName, members, channelRootNames));
            }
        }

        return groups;
    }
}

/// <summary>A complete set of channels found by <see cref="CompositeMemberDescriptor.GroupChannels{T}"/>.</summary>
/// <param name="Prefix">The text before the channel token in each root name, e.g. <c>Stroke</c>.</param>
/// <param name="Suffix">The text after the channel token in each root name, e.g. <c>1</c>.</param>
/// <param name="CompositeName">The composite row's name, e.g. <c>StrokeColor</c>.</param>
/// <param name="Members">The caller's values, in channel order.</param>
/// <param name="ChannelRootNames">The channels' root names, in channel order.</param>
public record CompositeChannelGroup<T>(string Prefix, string Suffix, string CompositeName, List<T> Members, List<string> ChannelRootNames);
