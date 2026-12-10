using AmberIndex;

namespace Gum.Plugins.InternalPlugins.DesignTokens;

/// <summary>
/// Rename and move of a token inside one token file (#9018). AmberIndex rewrites the aliases in the file that point at
/// it; the rows of elements that read it are Gum's to rewrite (<see cref="Gum.ProjectServices.DesignTokenUsages.PlanRewrite"/>).
/// </summary>
public static class DesignTokenStructure
{
    /// <summary>Renames the token at <paramref name="path"/> to <paramref name="newName"/>, keeping its group.</summary>
    public static TokenEditResult Rename(TokenDocument document, string path, string newName) => SetOf(document).Rename(path, newName);

    /// <summary>Moves the token at <paramref name="path"/> into the group <paramref name="newGroupPath"/>.</summary>
    public static TokenEditResult Move(TokenDocument document, string path, string newGroupPath) => SetOf(document).Move(path, newGroupPath);

    /// <summary>The path <paramref name="path"/> would have after a rename to <paramref name="newName"/>.</summary>
    public static string Renamed(string path, string newName)
    {
        int dot = path.LastIndexOf('.');
        return dot < 0 ? newName : path.Substring(0, dot + 1) + newName;
    }

    /// <summary>The path <paramref name="path"/> would have after a move into <paramref name="newGroupPath"/>.</summary>
    public static string Moved(string path, string newGroupPath)
    {
        string name = path.Substring(path.LastIndexOf('.') + 1);
        return newGroupPath.Length == 0 ? name : newGroupPath + "." + name;
    }

    // A set of the one file, so its aliases are rewritten; the set edits the document in place.
    private static TokenSet SetOf(TokenDocument document)
    {
        TokenSet set = new TokenSet();
        set.AddLayer(document);
        return set;
    }
}

/// <summary>A rename or move of a token as the rows of elements read it: <c>{Design:colors.primary}</c> to <c>{Design:colors.base}</c>.</summary>
public record DesignTokenReferenceRename(string OldReference, string NewReference);
