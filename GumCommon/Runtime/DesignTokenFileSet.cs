using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using AmberIndex;
using Gum.DataTypes;

namespace GumRuntime;

/// <summary>
/// The token files one project lists in <see cref="GumProjectSave.DesignTokenFiles"/>, read through AmberIndex, and the
/// C# literal each token reference gives for a <c>VariableReferences</c> row (#8975). The tool, gumcli and games all
/// resolve through this one class; each keeps its own cache of it (<see cref="RuntimeDesignTokens"/> for games).
/// </summary>
public sealed class DesignTokenFileSet
{
    private readonly double _remBase;
    // Aliases no row may read, with the failure kind and message: files AmberIndex refuses (network and device
    // paths), paths that match the file on disk only by case, and aliases listed twice.
    private readonly Dictionary<string, (string Kind, string Message)> _refused =
        new Dictionary<string, (string Kind, string Message)>(StringComparer.Ordinal);

    /// <summary>The project whose token files these are.</summary>
    public GumProjectSave Project { get; }

    /// <summary>What the caller keyed this set on (see <see cref="BuildKey"/>), so a cache knows when to make a new one.</summary>
    public string Key { get; }

    /// <summary>The AmberIndex context holding the files, for listing tokens.</summary>
    public TokenReferenceContext Context { get; }

    /// <param name="project">The project; its <see cref="GumProjectSave.DesignTokenRemBase"/> converts rem.</param>
    /// <param name="files">The token files, usually <paramref name="project"/>'s own list.</param>
    /// <param name="key">What the caller keys its cache on.</param>
    /// <param name="directory">The folder token paths are relative to: the .gumx's.</param>
    /// <param name="open">Opens a token file at a full path, such as through the game's content loader. Null reads the disk.</param>
    /// <param name="findCaseMismatch">Given the folder and a token path, returns the name the file has on disk when it
    /// matches only by case, else null. Null checks nothing.</param>
    public DesignTokenFileSet(GumProjectSave project, IEnumerable<DesignTokenFileReference> files, string key, string directory,
        Func<string, Stream>? open = null, Func<string, string, string?>? findCaseMismatch = null)
    {
        Project = project;
        Key = key;
        _remBase = project.DesignTokenRemBase;
        Context = open == null ? new TokenReferenceContext(directory) : new TokenReferenceContext(directory, open);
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
            string? onDiskPath = findCaseMismatch?.Invoke(directory, file.Path);
            if (onDiskPath != null)
            {
                _refused[file.Alias] = ("MissingFile",
                    $"{file.Path} is named {onDiskPath} on disk. The names must match exactly on case-sensitive file systems.");
                continue;
            }
            try
            {
                Context.AddFile(file.Alias, file.Path);
            }
            catch (ArgumentException exception)
            {
                _refused[file.Alias] = ("UnreadableFile", exception.Message);
            }
        }
    }

    /// <summary>
    /// A key that changes when <paramref name="project"/>'s file, rem base or token file list changes, so a cache of a
    /// set made for it knows to make a new one.
    /// </summary>
    public static string BuildKey(GumProjectSave project)
    {
        StringBuilder builder = new StringBuilder();
        builder.Append(project.FullFileName).Append('|').Append(project.DesignTokenRemBase.ToString(CultureInfo.InvariantCulture));
        foreach (DesignTokenFileReference file in project.DesignTokenFiles)
        {
            builder.Append('|').Append(file.Alias).Append('=').Append(file.Path);
        }
        return builder.ToString();
    }

    /// <summary>
    /// Replaces each token in <paramref name="rightSide"/> with a C# literal of its value. Returns false with
    /// <paramref name="failure"/> naming the first token that gives none.
    /// </summary>
    public bool ResolveRightSide(string rightSide, out string resolved, out DesignTokenFailure? failure)
    {
        DesignTokenFailure? firstFailure = null;
        string? result = DesignTokenReferences.ReplaceTokens(rightSide, (token, member) =>
        {
            string? literal = Resolve(token, member, out DesignTokenFailure? tokenFailure);
            firstFailure ??= tokenFailure;
            return literal;
        });
        resolved = result ?? rightSide;
        failure = result == null ? firstFailure : null;
        return result != null;
    }

    /// <summary>
    /// The C# literal for <paramref name="token"/> (<c>{Brand:color.primary}</c>), or for its <paramref name="member"/>
    /// (<c>Red</c>, <c>FontSize</c>) when the row reads one. Null with <paramref name="failure"/> when it gives none.
    /// </summary>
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
        if (!Context.TryResolveRaw(reference, out RawTokenValue raw, out TokenReferenceError? error))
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
        if (!Context.TryResolveColor(reference, out TokenColor color, out TokenReferenceError? error))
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
        if (!Context.TryResolveDimension(reference, out TokenDimension dimension, out TokenReferenceError? error))
        {
            failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
            return null;
        }
        return NumberText(dimension.ToPixels(_remBase));
    }

    private string? NumberLiteral(TokenReference reference, out DesignTokenFailure? failure)
    {
        failure = null;
        if (!Context.TryResolveDouble(reference, out double value, out TokenReferenceError? error))
        {
            failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
            return null;
        }
        return NumberText(value);
    }

    private string? FontFamilyLiteral(TokenReference reference, out DesignTokenFailure? failure)
    {
        failure = null;
        if (!Context.TryResolveFontFamily(reference, out TokenFontFamily family, out TokenReferenceError? error))
        {
            failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
            return null;
        }
        return StringText(FirstName(family));
    }

    private string? FontWeightLiteral(TokenReference reference, out DesignTokenFailure? failure)
    {
        failure = null;
        if (!Context.TryResolveFontWeight(reference, out TokenFontWeight weight, out TokenReferenceError? error))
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
        if (!Context.TryResolveTypography(reference, out TokenTypography typography, out TokenReferenceError? error))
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
            {
                using JsonDocument document = JsonDocument.Parse(raw.GetRawText());
                return StringText(document.RootElement.GetString() ?? string.Empty);
            }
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
