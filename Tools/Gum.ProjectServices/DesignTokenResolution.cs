using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using AmberIndex;
using Gum.DataTypes;
using Gum.Managers;
using GumRuntime;

namespace Gum.ProjectServices;

/// <summary>
/// Resolves design tokens (<c>{Brand:color.primary}</c>) in <c>VariableReferences</c> rows through AmberIndex, reading
/// the token files the loaded project lists in <see cref="GumProjectSave.DesignTokenFiles"/> (#8975). The tool and gumcli
/// call <see cref="Install"/> once; the runtime never does, so games skip token rows and keep the baked values.
/// </summary>
public static class DesignTokenResolution
{
    private static readonly object Gate = new object();
    private static TokenFiles? _current;

    /// <summary>
    /// Sets <see cref="ElementSaveExtensions.CustomResolveDesignTokens"/> to resolve against
    /// <see cref="ObjectFinder.GumProjectSave"/>. A project below <see cref="GumProjectSave.GumxVersions.DesignTokens"/>
    /// resolves nothing and fails with the ProjectVersion kind.
    /// </summary>
    public static void Install()
    {
        ElementSaveExtensions.CustomResolveDesignTokens = Resolve;
    }

    /// <summary>
    /// Forgets every token file read so far, so the next resolve reads them again. Call when a token file changes on disk.
    /// </summary>
    public static void Invalidate()
    {
        lock (Gate)
        {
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
    public static bool Resolve(GumProjectSave project, string rightSide, out string resolved, out DesignTokenFailure? failure)
    {
        TokenFiles files = GetFiles(project);
        DesignTokenFailure? firstFailure = null;
        string? result = DesignTokenReferences.ReplaceTokens(rightSide, (token, member) =>
        {
            string? literal = files.Resolve(token, member, out DesignTokenFailure? tokenFailure);
            firstFailure ??= tokenFailure;
            return literal;
        });
        resolved = result ?? rightSide;
        failure = result == null ? firstFailure : null;
        return result != null;
    }

    /// <summary>
    /// Every token (not group) in the token files of <paramref name="project"/>, with its DTCG type, for a picker. A file
    /// that cannot be read lists nothing.
    /// </summary>
    public static IReadOnlyList<DesignTokenInfo> GetTokens(GumProjectSave project) => GetFiles(project).GetTokens();

    /// <summary>
    /// Every token in <paramref name="files"/>, read fresh (nothing cached) against <paramref name="project"/>'s folder and rem
    /// base: the picker lists files the project does not list yet.
    /// </summary>
    public static IReadOnlyList<DesignTokenInfo> GetTokens(GumProjectSave project, IEnumerable<DesignTokenFileReference> files) =>
        new TokenFiles(project, files, string.Empty).GetTokens();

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
                Message = $"design tokens need project version {(int)GumProjectSave.GumxVersions.DesignTokens}, and this project is version {project.Version}. Upgrade the project: {ImportVersionGate.UpgradeDocsUrl}",
            };
            return false;
        }
        return Resolve(project, rightSide, out resolved, out failure);
    }

    // A fresh TokenReferenceContext for each project and token file list, and after Invalidate: a reused context returns
    // the last good value of a token that has since broken.
    private static TokenFiles GetFiles(GumProjectSave project)
    {
        string key = BuildKey(project);
        lock (Gate)
        {
            if (_current == null || !ReferenceEquals(_current.Project, project) || _current.Key != key)
            {
                _current = new TokenFiles(project, key);
            }
            return _current;
        }
    }

    private static string BuildKey(GumProjectSave project)
    {
        StringBuilder builder = new StringBuilder();
        builder.Append(project.FullFileName).Append('|').Append(project.DesignTokenRemBase.ToString(CultureInfo.InvariantCulture));
        foreach (DesignTokenFileReference file in project.DesignTokenFiles)
        {
            builder.Append('|').Append(file.Alias).Append('=').Append(file.Path);
        }
        return builder.ToString();
    }

    private sealed class TokenFiles
    {
        private readonly TokenReferenceContext _context;
        private readonly double _remBase;
        // Aliases no row may read, with the failure kind and message: files AmberIndex refuses (network and device
        // paths), paths that match the file on disk only by case, and aliases listed twice.
        private readonly Dictionary<string, (string Kind, string Message)> _refused =
            new Dictionary<string, (string Kind, string Message)>(StringComparer.Ordinal);

        public GumProjectSave Project { get; }
        public string Key { get; }

        public TokenFiles(GumProjectSave project, string key) : this(project, project.DesignTokenFiles, key)
        {
        }

        public TokenFiles(GumProjectSave project, IEnumerable<DesignTokenFileReference> files, string key)
        {
            Project = project;
            Key = key;
            _remBase = project.DesignTokenRemBase;
            string directory = Path.GetDirectoryName(project.FullFileName) ?? Directory.GetCurrentDirectory();
            _context = new TokenReferenceContext(directory);
            FileNameCaseChecker caseChecker = new FileNameCaseChecker();
            Dictionary<string, string> pathsByAlias = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (DesignTokenFileReference file in files)
            {
                if (string.IsNullOrEmpty(file.Alias))
                {
                    continue;
                }
                if (pathsByAlias.TryGetValue(file.Alias, out string? firstPath))
                {
                    // Neither file wins: a row reading the alias could mean either.
                    _refused[file.Alias] = ("DuplicateAlias",
                        $"The project lists the alias {file.Alias} twice ({firstPath} and {file.Path}). Give each token file its own alias.");
                    continue;
                }
                pathsByAlias[file.Alias] = file.Path;
                // Refused on every OS, so a project that opens here also opens on a case-sensitive file system.
                string? onDiskPath = caseChecker.FindCaseMismatch(directory, file.Path);
                if (onDiskPath != null)
                {
                    _refused[file.Alias] = ("MissingFile",
                        $"{file.Path} is named {onDiskPath} on disk. The names must match exactly on case-sensitive file systems.");
                    continue;
                }
                try
                {
                    _context.AddFile(file.Alias, file.Path);
                }
                catch (ArgumentException exception)
                {
                    _refused[file.Alias] = ("UnreadableFile", exception.Message);
                }
            }
        }

        public IReadOnlyList<DesignTokenInfo> GetTokens()
        {
            List<DesignTokenInfo> tokens = new List<DesignTokenInfo>();
            foreach (string alias in _context.Files.Keys)
            {
                if (!_context.TryGetTokenSet(alias, out TokenSet? set) || set == null)
                {
                    continue;
                }
                foreach (TokenInfo info in set.GetTokens())
                {
                    if (!info.IsGroup)
                    {
                        tokens.Add(new DesignTokenInfo(alias, info.Path, info.Type, DisplayValue(alias, info), info.Description));
                    }
                }
            }
            return tokens;
        }

        // The value as the picker shows it: a color as #RRGGBB (AA when not opaque), a number or string as its literal,
        // nothing for a composite such as typography.
        private string? DisplayValue(string alias, TokenInfo info)
        {
            string token = "{" + alias + ":" + info.Path + "}";
            if (info.Type == "color")
            {
                if (!TokenReference.TryParse(token, out TokenReference? reference) || reference == null ||
                    !_context.TryResolveColor(reference, out TokenColor color, out _) ||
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
            string? literal = Resolve(token, null, out _);
            if (literal != null && literal.Length > 1 && literal[0] == '(' && literal[literal.Length - 1] == ')')
            {
                literal = literal.Substring(1, literal.Length - 2);
            }
            return literal;
        }

        public string? Resolve(string token, string? member, out DesignTokenFailure? failure)
        {
            failure = null;
            // A {Property:Alias:path} form is not a Gum reference: the left side of the row is the property.
            if (!TokenReference.TryParse(token, out TokenReference? reference) || reference == null || reference.Property != null)
            {
                failure = Fail(token, "MissingToken", $"{token} is not a token reference. Write {{Alias:path}}.");
                return null;
            }
            if (_refused.TryGetValue(reference.Alias, out (string Kind, string Message) refusal))
            {
                failure = Fail(token, refusal.Kind, refusal.Message);
                return null;
            }
            if (!_context.TryResolveRaw(reference, out RawTokenValue raw, out TokenReferenceError? error))
            {
                failure = Fail(token, error!.Kind.ToString(), error.Message);
                return null;
            }

            string? literal = raw.Type switch
            {
                "color" => ColorLiteral(reference, member, out failure),
                "dimension" => member == null ? DimensionLiteral(reference, out failure) : null,
                "number" => member == null ? NumberLiteral(reference, out failure) : null,
                "fontFamily" => member == null ? FontFamilyLiteral(reference, out failure) : null,
                "fontWeight" => member == null ? FontWeightLiteral(reference, out failure) : null,
                "typography" => TypographyLiteral(reference, member, out failure),
                _ => member == null ? RawLiteral(raw) : null,
            };
            if (literal == null && failure == null)
            {
                string written = member == null ? token : $"{token}.{member}";
                string hint = raw.Type switch
                {
                    "color" => $"a color token sets Red, Green, Blue and Alpha, so write Color = {token}",
                    "typography" => $"a typography token sets several Text variables, so write Typography = {token}",
                    _ => "Gum cannot use its value here",
                };
                failure = Fail(token, "WrongType", $"{written} is a {raw.Type ?? "untyped"} token: {hint}.");
            }
            return literal;
        }

        private string? ColorLiteral(TokenReference reference, string? member, out DesignTokenFailure? failure)
        {
            failure = null;
            if (member is not ("Red" or "Green" or "Blue" or "Alpha"))
            {
                return null;
            }
            if (!_context.TryResolveColor(reference, out TokenColor color, out TokenReferenceError? error))
            {
                failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
                return null;
            }
            if (!color.TryToSrgbBytes(out byte red, out byte green, out byte blue, out byte alpha))
            {
                failure = Fail(reference.ToString(), "WrongType", $"{reference} has no sRGB value.");
                return null;
            }
            byte channel = member switch { "Red" => red, "Green" => green, "Blue" => blue, _ => alpha };
            return channel.ToString(CultureInfo.InvariantCulture);
        }

        private string? DimensionLiteral(TokenReference reference, out DesignTokenFailure? failure)
        {
            failure = null;
            if (!_context.TryResolveDimension(reference, out TokenDimension dimension, out TokenReferenceError? error))
            {
                failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
                return null;
            }
            return NumberText(dimension.ToPixels(_remBase));
        }

        private string? NumberLiteral(TokenReference reference, out DesignTokenFailure? failure)
        {
            failure = null;
            if (!_context.TryResolveDouble(reference, out double value, out TokenReferenceError? error))
            {
                failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
                return null;
            }
            return NumberText(value);
        }

        private string? FontFamilyLiteral(TokenReference reference, out DesignTokenFailure? failure)
        {
            failure = null;
            if (!_context.TryResolveFontFamily(reference, out TokenFontFamily family, out TokenReferenceError? error))
            {
                failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
                return null;
            }
            return StringText(FirstName(family));
        }

        private string? FontWeightLiteral(TokenReference reference, out DesignTokenFailure? failure)
        {
            failure = null;
            if (!_context.TryResolveFontWeight(reference, out TokenFontWeight weight, out TokenReferenceError? error))
            {
                failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
                return null;
            }
            return BoolText(weight.Value);
        }

        private string? TypographyLiteral(TokenReference reference, string? member, out DesignTokenFailure? failure)
        {
            failure = null;
            if (member is not ("FontFamily" or "FontSize" or "IsBold" or "LetterSpacing" or "LineHeight"))
            {
                return null;
            }
            if (!_context.TryResolveTypography(reference, out TokenTypography typography, out TokenReferenceError? error))
            {
                failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
                return null;
            }
            return member switch
            {
                "FontFamily" => StringText(FirstName(typography.FontFamily)),
                "FontSize" => NumberText(typography.FontSize.ToPixels(_remBase)),
                "IsBold" => BoolText(typography.FontWeight.Value),
                "LetterSpacing" => NumberText(typography.LetterSpacing.ToPixels(_remBase)),
                _ => NumberText(typography.LineHeight),
            };
        }

        // Gum has one font per Text, so the fallback list is dropped.
        private static string FirstName(TokenFontFamily family) => family.Names.Count > 0 ? family.Names[0] : string.Empty;

        // string and boolean are not DTCG types, so AmberIndex keeps them as raw JSON (with an UnknownType warning that
        // Gum does not show).
        private static string? RawLiteral(RawTokenValue raw)
        {
            switch (raw.Kind)
            {
                case RawValueKind.True:
                    return "true";
                case RawValueKind.False:
                    return "false";
                case RawValueKind.Number:
                    return double.TryParse(raw.GetRawText(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                        ? NumberText(number) : null;
                case RawValueKind.String:
                    return StringText(JsonSerializer.Deserialize<string>(raw.GetRawText()) ?? string.Empty);
                default:
                    return null;
            }
        }

        // DTCG weights run 1 to 1000; 600 (semi-bold) and up is bold.
        private static string BoolText(double weight) => weight >= 600 ? "true" : "false";

        // In parentheses so a negative value stays one operand in an expression such as "{Brand:offset} * 2".
        private static string NumberText(double value) => "(" + value.ToString("R", CultureInfo.InvariantCulture) + ")";

        private static string StringText(string value)
        {
            StringBuilder builder = new StringBuilder("\"");
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': builder.Append("\\\""); break;
                    case '\\': builder.Append("\\\\"); break;
                    case '\n': builder.Append("\\n"); break;
                    case '\r': builder.Append("\\r"); break;
                    case '\t': builder.Append("\\t"); break;
                    default:
                        if (char.IsControl(c))
                        {
                            builder.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            builder.Append(c);
                        }
                        break;
                }
            }
            return builder.Append('"').ToString();
        }

        private static DesignTokenFailure Fail(string token, string kind, string message) =>
            new DesignTokenFailure { Reference = token, Kind = kind, Message = message };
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
public record DesignTokenInfo(string Alias, string Path, string? Type, string? Value = null, string? Description = null)
{
    /// <summary>The token as a row writes it, such as <c>{Brand:color.primary}</c>.</summary>
    public string Reference => "{" + Alias + ":" + Path + "}";
}
