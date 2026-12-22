using System;
using System.Collections.Generic;
using System.IO;
using AmberIndex;
using Gum.DataTypes;
using Gum.Managers;
using GumRuntime;

namespace Gum.ProjectServices;

/// <summary>
/// Resolves design tokens (<c>{Brand:color.primary}</c>) in <c>VariableReferences</c> rows through the shared
/// <see cref="DesignTokenFileSet"/>, reading the token files the loaded project lists in
/// <see cref="GumProjectSave.DesignTokenFiles"/> (#8975). The tool and gumcli call <see cref="Install"/> once; games use
/// <see cref="RuntimeDesignTokens"/> instead, which reads the same files without the tool's case and version checks.
/// </summary>
public static class DesignTokenResolution
{
    private static readonly object Gate = new object();
    private static DesignTokenFileSet? _current;
    // Token files read from memory instead of disk, by full path: a value a picker drag is previewing.
    private static readonly Dictionary<string, byte[]> Previews = new Dictionary<string, byte[]>(StringComparer.Ordinal);

    /// <summary>
    /// Resolves the token file at <paramref name="fullPath"/> from <paramref name="bytes"/> instead of the disk, so a picker
    /// drag previews a value without writing the file. The preview lasts until <see cref="Invalidate"/>, which every change
    /// to the token data runs (a write, an undo, an outside edit, a project load), so nothing outlives the data it previews.
    /// </summary>
    public static void SetPreview(string fullPath, byte[] bytes)
    {
        lock (Gate)
        {
            Previews[Path.GetFullPath(fullPath)] = bytes;
            _current = null;
            Generation++;
        }
    }

    /// <summary>The bytes <see cref="SetPreview"/> gave the token file at <paramref name="fullPath"/>, or null when it reads the disk.</summary>
    public static byte[]? GetPreview(string fullPath)
    {
        lock (Gate)
        {
            return Previews.TryGetValue(Path.GetFullPath(fullPath), out byte[]? bytes) ? bytes : null;
        }
    }

    /// <summary>
    /// Sets <see cref="ElementSaveExtensions.CustomResolveDesignTokens"/> to resolve against
    /// <see cref="ObjectFinder.GumProjectSave"/>, and <see cref="DesignTokenValues.CustomGetCurrent"/> to give its token
    /// files for typed lookups. A project below <see cref="GumProjectSave.GumxVersions.DesignTokens"/>
    /// resolves nothing and fails with the ProjectVersion kind.
    /// </summary>
    public static void Install()
    {
        ElementSaveExtensions.CustomResolveDesignTokens = Resolve;
        DesignTokenValues.CustomGetCurrent = GetCurrent;
    }

    /// <summary>
    /// Forgets every token file read so far and every preview, so the next resolve reads the disk again. Call when a token
    /// file changes on disk.
    /// </summary>
    public static void Invalidate()
    {
        lock (Gate)
        {
            Previews.Clear();
            _current = null;
            Generation++;
        }
    }

    /// <summary>Goes up each time <see cref="Invalidate"/> runs, so a cache of token lists (the picker's) knows to re-read.</summary>
    public static int Generation { get; private set; }

    /// <summary>
    /// Replaces each token in <paramref name="rightSide"/> with a C# literal of its value, read from the token files of
    /// <paramref name="project"/>. Returns false with <paramref name="failure"/> naming the first token that gives none.
    /// </summary>
    public static bool Resolve(GumProjectSave project, string rightSide, out string resolved, out DesignTokenFailure? failure) =>
        GetFiles(project).ResolveRightSide(rightSide, out resolved, out failure);

    /// <summary>
    /// Every token (not group) in the token files of <paramref name="project"/>, with its DTCG type, for a picker. A file
    /// that cannot be read lists nothing.
    /// </summary>
    public static IReadOnlyList<DesignTokenInfo> GetTokens(GumProjectSave project) => GetTokens(GetFiles(project), forTokensTab: false);

    /// <summary>
    /// Every token in <paramref name="files"/>, read fresh (nothing cached) against <paramref name="project"/>'s folder and rem
    /// base: the picker lists files the project does not list yet.
    /// </summary>
    public static IReadOnlyList<DesignTokenInfo> GetTokens(GumProjectSave project, IEnumerable<DesignTokenFileReference> files) =>
        GetTokens(Create(project, files, string.Empty), forTokensTab: false);

    /// <summary>
    /// <see cref="GetTokens(GumProjectSave, IEnumerable{DesignTokenFileReference})"/> for the Tokens tab, which also shows a
    /// typography token's values as its <see cref="DesignTokenInfo.Value"/> (<c>Arial · 18 px · Bold</c>) and a string token's
    /// text without the quotes of a C# literal.
    /// </summary>
    public static IReadOnlyList<DesignTokenInfo> GetTokenTable(GumProjectSave project, IEnumerable<DesignTokenFileReference> files) =>
        GetTokens(Create(project, files, string.Empty), forTokensTab: true);

    /// <summary>
    /// The typography value of <paramref name="path"/> in <paramref name="file"/> as written (units, every font name), read
    /// fresh, for the Tokens tab's typography editor. False when the token gives no typography value.
    /// </summary>
    public static bool TryGetTypographyValue(GumProjectSave project, DesignTokenFileReference file, string path, out TokenTypography value)
    {
        value = default;
        DesignTokenFileSet files = Create(project, new[] { file }, string.Empty);
        return TokenReference.TryParse("{" + file.Alias + ":" + path + "}", out TokenReference? reference) && reference != null
            && files.Context.TryResolveTypography(reference, out value, out _);
    }

    /// <summary>
    /// The JSON of the value <paramref name="path"/> in <paramref name="file"/> resolves to, in the shape its target wrote
    /// it, so an alias can be replaced by its value whatever the type. False when the token gives no value.
    /// </summary>
    public static bool TryGetResolvedValueJson(GumProjectSave project, DesignTokenFileReference file, string path, out string json)
    {
        json = string.Empty;
        DesignTokenFileSet files = Create(project, new[] { file }, string.Empty);
        if (!TokenReference.TryParse("{" + file.Alias + ":" + path + "}", out TokenReference? reference) || reference == null
            || !files.Context.TryResolveRaw(reference, out RawTokenValue raw, out _))
        {
            return false;
        }
        json = raw.GetRawText();
        return true;
    }

    private static bool Resolve(string rightSide, out string resolved, out DesignTokenFailure? failure)
    {
        GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
        if (project == null || !project.UsesDesignTokens)
        {
            resolved = rightSide;
            // The row is skipped either way; a project that is too old says so instead of skipping it silently.
            failure = project == null ? null : new DesignTokenFailure
            {
                Reference = rightSide.Trim(),
                Kind = "ProjectVersion",
                Message = $"design tokens need project version {(int)GumProjectSave.GumxVersions.DesignTokens}, and this project is version {project.Version}. Upgrade it with Content > Upgrade Project to Version {GumProjectSave.NativeVersion}: {ImportVersionGate.UpgradeDocsUrl}",
            };
            return false;
        }
        return Resolve(project, rightSide, out resolved, out failure);
    }

    private static DesignTokenFileSet? GetCurrent()
    {
        GumProjectSave? project = ObjectFinder.Self.GumProjectSave;
        return project == null || !project.UsesDesignTokens ? null : GetFiles(project);
    }

    // A fresh set for each project and token file list, and after Invalidate: a reused AmberIndex context returns the
    // last good value of a token that has since broken.
    private static DesignTokenFileSet GetFiles(GumProjectSave project)
    {
        string key = DesignTokenFileSet.BuildKey(project);
        lock (Gate)
        {
            if (_current == null || !ReferenceEquals(_current.Project, project) || _current.Key != key)
            {
                _current = Create(project, project.DesignTokenFiles, key);
            }
            return _current;
        }
    }

    // Paths that match the file on disk only by case are refused on every OS, so a project that opens here also opens
    // on a case-sensitive file system.
    private static DesignTokenFileSet Create(GumProjectSave project, IEnumerable<DesignTokenFileReference> files, string key)
    {
        string directory = Path.GetDirectoryName(project.FullFileName) ?? Directory.GetCurrentDirectory();
        FileNameCaseChecker caseChecker = new FileNameCaseChecker();
        Func<string, Stream>? open = null;
        lock (Gate)
        {
            if (Previews.Count > 0)
            {
                Dictionary<string, byte[]> previews = new Dictionary<string, byte[]>(Previews, StringComparer.Ordinal);
                open = path => previews.TryGetValue(Path.GetFullPath(path), out byte[]? bytes) ? new MemoryStream(bytes, writable: false) : File.OpenRead(path);
            }
        }
        return new DesignTokenFileSet(project, files, key, directory, open, caseChecker.FindCaseMismatch);
    }

    private static IReadOnlyList<DesignTokenInfo> GetTokens(DesignTokenFileSet files, bool forTokensTab)
    {
        List<DesignTokenInfo> tokens = new List<DesignTokenInfo>();
        foreach (string alias in files.Context.Files.Keys)
        {
            if (!files.Context.TryGetTokenSet(alias, out TokenSet? set) || set == null)
            {
                continue;
            }
            foreach (TokenInfo info in set.GetTokens())
            {
                if (!info.IsGroup)
                {
                    tokens.Add(new DesignTokenInfo(alias, info.Path, info.Type, DisplayValue(files, alias, info, forTokensTab), info.Description,
                        info.ReferencedPath != null, info.ReferencedPath));
                }
            }
        }
        return tokens;
    }

    // The value as the picker shows it: a color as #RRGGBB (AA when not opaque), a number or string as its literal,
    // nothing for a composite such as typography. The Tokens tab shows a string's text and a typography token's summary.
    private static string? DisplayValue(DesignTokenFileSet files, string alias, TokenInfo info, bool forTokensTab)
    {
        string token = "{" + alias + ":" + info.Path + "}";
        if (info.Type == "string" && forTokensTab)
        {
            return files.TryGetString(token, out string text, out _) ? text : null;
        }
        if (info.Type == "typography" && forTokensTab)
        {
            return files.TryGetTypography(token, out DesignTokenTypography? typography, out _) && typography != null
                ? typography.FontFamily + " · " + typography.FontSize.ToString(System.Globalization.CultureInfo.InvariantCulture) + " px"
                    + (typography.IsBold ? " · Bold" : string.Empty)
                : null;
        }
        if (info.Type == "color")
        {
            if (!TokenReference.TryParse(token, out TokenReference? reference) || reference == null ||
                !files.Context.TryResolveColor(reference, out TokenColor color, out _) ||
                !color.TryToSrgbBytes(out byte red, out byte green, out byte blue, out byte alpha))
            {
                return null;
            }
            string hex = "#" + red.ToString("X2") + green.ToString("X2") + blue.ToString("X2");
            return alpha == 255 ? hex : hex + alpha.ToString("X2");
        }
        if (info.Type == "typography")
        {
            return null;
        }
        string? literal = files.Resolve(token, null, out _);
        if (literal != null && literal.Length > 1 && literal[0] == '(' && literal[literal.Length - 1] == ')')
        {
            literal = literal.Substring(1, literal.Length - 2);
        }
        return literal;
    }
}

/// <summary>A token in one of the project's token files.</summary>
/// <param name="Alias">The file's alias in <see cref="GumProjectSave.DesignTokenFiles"/>.</param>
/// <param name="Path">The token's dot path, such as <c>color.primary</c>.</param>
/// <param name="Type">The DTCG <c>$type</c> (<c>color</c>, <c>dimension</c>, ...), or a vendor type such as <c>string</c>
/// or <c>boolean</c>; null when the token has none.</param>
/// <param name="Value">The value as a picker shows it (<c>#3366FF</c>, <c>16</c>, <c>"Inter"</c>); null for a composite such as
/// typography or a token that gives no value.</param>
/// <param name="Description">The token's <c>$description</c>, or null.</param>
/// <param name="IsAlias">Whether the value is a reference to another token, such as <c>{color.primary}</c>.</param>
/// <param name="AliasTarget">The path of the token an alias names (<c>color.primary</c>); null when the value is not an alias.</param>
public record DesignTokenInfo(string Alias, string Path, string? Type, string? Value = null, string? Description = null,
    bool IsAlias = false, string? AliasTarget = null)
{
    /// <summary>The token as a row writes it, such as <c>{Brand:color.primary}</c>.</summary>
    public string Reference => "{" + Alias + ":" + Path + "}";
}
