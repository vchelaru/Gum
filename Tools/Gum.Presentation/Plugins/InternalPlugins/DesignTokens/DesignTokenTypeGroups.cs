using System.Collections.Generic;
using AmberIndex;

namespace Gum.Plugins.InternalPlugins.DesignTokens;

/// <summary>
/// The top-level group each token type goes in when Gum adds a token (Save as Token, the Tokens tab's + Token): color in
/// <c>colors</c>, number in <c>numbers</c>, and so on, each group created with that <c>$type</c>.
/// </summary>
public static class DesignTokenTypeGroups
{
    private static readonly Dictionary<string, string> Groups = new Dictionary<string, string>
    {
        ["color"] = "colors",
        ["number"] = "numbers",
        ["string"] = "strings",
        ["boolean"] = "booleans",
        ["typography"] = "typography",
    };

    /// <summary>The group a token of <paramref name="type"/> goes in, such as <c>colors</c>.</summary>
    public static string GroupOf(string type) => Groups[type];

    /// <summary>
    /// Adds the token at <paramref name="path"/> (inside its type's group) with <paramref name="valueJson"/> as its
    /// <c>$value</c>. A new group carries the <c>$type</c>, so the token has none; an existing group keeps its own
    /// <c>$type</c> (other tokens may depend on it), and when that is missing or another type the token says its type itself.
    /// </summary>
    public static TokenEditResult AddToken(TokenDocument document, string type, string path, string valueJson)
    {
        string group = GroupOf(type);
        string? tokenType = null;
        if (document.AddGroup(group).Applied)
        {
            document.SetType(group, type);
        }
        else if (!HasType(document, group, type))
        {
            tokenType = type;
        }
        return document.AddToken(path, tokenType, valueJson, null);
    }

    // Whether the group's $type is already this text: SetType on a copy changes no text then (AmberIndex counts only
    // edits that change the text in Version).
    private static bool HasType(TokenDocument document, string group, string type)
    {
        TokenDocument copy = TokenDocument.Load(document.ToUtf8Bytes());
        int version = copy.Version;
        return copy.SetType(group, type).Applied && copy.Version == version;
    }
}
