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
/// C# literal each token reference gives for a <c>VariableReferences</c> row (#8975), or its typed value
/// (<see cref="TryGetColor"/>, <see cref="TryGetTypography"/>, ...). The tool, gumcli and games all resolve through this
/// one class; each keeps its own cache of it (<see cref="RuntimeDesignTokens"/> for games).
/// </summary>
public sealed class DesignTokenFileSet
{
    /// <summary>
    /// Returns the token files of the loaded project, or null when it has none. Set beside
    /// <see cref="ElementSaveExtensions.CustomResolveDesignTokens"/> by the same installer (<see cref="RuntimeDesignTokens"/>
    /// in a game, <c>DesignTokenResolution</c> in the tool and gumcli), so typed lookups read the files the rows read.
    /// </summary>
    public static Func<DesignTokenFileSet?>? CustomGetCurrent;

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
    /// The color of <paramref name="token"/> (<c>{Brand:color.primary}</c>), a DTCG color token, in sRGB. False with
    /// <paramref name="failure"/> when it gives none or is another type.
    /// </summary>
    public bool TryGetColor(string token, out System.Drawing.Color color, out DesignTokenFailure? failure)
    {
        color = default;
        if (!TryRead(token, out TokenReference? reference, out RawTokenValue raw, out failure))
        {
            return false;
        }
        if (raw.Type != "color")
        {
            failure = WrongType(token, raw.Type, "a color");
            return false;
        }
        return TryReadColor(reference!, out color, out failure);
    }

    /// <summary>
    /// The number <paramref name="token"/> gives: a dimension in pixels (rem through
    /// <see cref="GumProjectSave.DesignTokenRemBase"/>), or a number. False with <paramref name="failure"/> when it gives
    /// none or is another type.
    /// </summary>
    public bool TryGetNumber(string token, out float value, out DesignTokenFailure? failure)
    {
        value = 0;
        if (!TryRead(token, out TokenReference? reference, out RawTokenValue raw, out failure))
        {
            return false;
        }
        double number;
        bool found = raw.Type switch
        {
            "dimension" => TryReadDimension(reference!, out number, out failure),
            "number" => TryReadNumber(reference!, out number, out failure),
            _ => TryReadRawNumber(raw, out number),
        };
        if (!found)
        {
            failure ??= WrongType(token, raw.Type, "a number");
            return false;
        }
        value = (float)number;
        return true;
    }

    /// <summary>
    /// The string <paramref name="token"/> gives: a string token, or the first name of a fontFamily token. False with
    /// <paramref name="failure"/> when it gives none or is another type.
    /// </summary>
    public bool TryGetString(string token, out string value, out DesignTokenFailure? failure)
    {
        value = string.Empty;
        if (!TryRead(token, out TokenReference? reference, out RawTokenValue raw, out failure))
        {
            return false;
        }
        string? text = raw.Type == "fontFamily" ? ReadFontFamily(reference!, out failure) : ReadRaw(raw) as string;
        if (text == null)
        {
            failure ??= WrongType(token, raw.Type, "a string");
            return false;
        }
        value = text;
        return true;
    }

    /// <summary>
    /// The bool <paramref name="token"/> gives: a boolean token, or a fontWeight token as bold (600 and up). False with
    /// <paramref name="failure"/> when it gives none or is another type.
    /// </summary>
    public bool TryGetBool(string token, out bool value, out DesignTokenFailure? failure)
    {
        value = false;
        if (!TryRead(token, out TokenReference? reference, out RawTokenValue raw, out failure))
        {
            return false;
        }
        bool? result = raw.Type == "fontWeight" ? ReadIsBold(reference!, out failure) : ReadRaw(raw) as bool?;
        if (result == null)
        {
            failure ??= WrongType(token, raw.Type, "a boolean");
            return false;
        }
        value = result.Value;
        return true;
    }

    /// <summary>
    /// The Text values a typography token gives. False with <paramref name="failure"/> when it gives none or is another type.
    /// </summary>
    public bool TryGetTypography(string token, out DesignTokenTypography? typography, out DesignTokenFailure? failure)
    {
        typography = null;
        if (!TryRead(token, out TokenReference? reference, out RawTokenValue raw, out failure))
        {
            return false;
        }
        if (raw.Type != "typography")
        {
            failure = WrongType(token, raw.Type, "a typography");
            return false;
        }
        if (!TryReadTypography(reference!, out TokenTypography read, out failure))
        {
            return false;
        }
        typography = new DesignTokenTypography(
            FirstName(read.FontFamily),
            (float)read.FontSize.ToPixels(_remBase),
            IsBold(read.FontWeight.Value),
            (float)read.LetterSpacing.ToPixels(_remBase),
            (float)read.LineHeight);
        return true;
    }

    /// <summary>
    /// The C# literal for <paramref name="token"/> (<c>{Brand:color.primary}</c>), or for its <paramref name="member"/>
    /// (<c>Red</c>, <c>FontSize</c>) when the row reads one. Null with <paramref name="failure"/> when it gives none.
    /// </summary>
    public string? Resolve(string token, string? member, out DesignTokenFailure? failure)
    {
        if (!TryRead(token, out TokenReference? reference, out RawTokenValue raw, out failure))
        {
            return null;
        }

        string? literal = raw.Type switch
        {
            "color" => ColorLiteral(reference!, member, out failure),
            "dimension" => member == null && TryReadDimension(reference!, out double pixels, out failure) ? NumberText(pixels) : null,
            "number" => member == null && TryReadNumber(reference!, out double number, out failure) ? NumberText(number) : null,
            "fontFamily" => member == null && ReadFontFamily(reference!, out failure) is string family ? StringText(family) : null,
            "fontWeight" => member == null && ReadIsBold(reference!, out failure) is bool bold ? BoolText(bold) : null,
            "typography" => TypographyLiteral(reference!, member, out failure),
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

    // Parses token and reads its raw value, failing for a malformed reference, a refused alias or a token that is not there.
    private bool TryRead(string token, out TokenReference? reference, out RawTokenValue raw, out DesignTokenFailure? failure)
    {
        raw = default;
        failure = null;
        // A {Property:Alias:path} form is not a Gum reference: the left side of the row is the property.
        if (!TokenReference.TryParse(token, out reference) || reference == null || reference.Property != null)
        {
            failure = Fail(token, "MissingToken", $"{token} is not a token reference. Write {{Alias:path}}.");
            return false;
        }
        if (_refused.TryGetValue(reference.Alias, out (string Kind, string Message) refusal))
        {
            failure = Fail(token, refusal.Kind, refusal.Message);
            return false;
        }
        if (!Context.TryResolveRaw(reference, out raw, out TokenReferenceError? error))
        {
            failure = Fail(token, error!.Kind.ToString(), error.Message);
            return false;
        }
        return true;
    }

    private string? ColorLiteral(TokenReference reference, string? member, out DesignTokenFailure? failure)
    {
        failure = null;
        if (member is not ("Red" or "Green" or "Blue" or "Alpha"))
        {
            return null;
        }
        if (!TryReadColor(reference, out System.Drawing.Color color, out failure))
        {
            return null;
        }
        byte channel = member switch { "Red" => color.R, "Green" => color.G, "Blue" => color.B, _ => color.A };
        return channel.ToString(CultureInfo.InvariantCulture);
    }

    private string? TypographyLiteral(TokenReference reference, string? member, out DesignTokenFailure? failure)
    {
        failure = null;
        if (member is not ("FontFamily" or "FontSize" or "IsBold" or "LetterSpacing" or "LineHeight"))
        {
            return null;
        }
        if (!TryReadTypography(reference, out TokenTypography typography, out failure))
        {
            return null;
        }
        return member switch
        {
            "FontFamily" => StringText(FirstName(typography.FontFamily)),
            "FontSize" => NumberText(typography.FontSize.ToPixels(_remBase)),
            "IsBold" => BoolText(IsBold(typography.FontWeight.Value)),
            "LetterSpacing" => NumberText(typography.LetterSpacing.ToPixels(_remBase)),
            _ => NumberText(typography.LineHeight),
        };
    }

    private bool TryReadColor(TokenReference reference, out System.Drawing.Color color, out DesignTokenFailure? failure)
    {
        color = default;
        failure = null;
        if (!Context.TryResolveColor(reference, out TokenColor read, out TokenReferenceError? error))
        {
            failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
            return false;
        }
        if (!read.TryToSrgbBytes(out byte red, out byte green, out byte blue, out byte alpha))
        {
            failure = Fail(reference.ToString(), "WrongType", $"{reference} has no sRGB value.");
            return false;
        }
        color = System.Drawing.Color.FromArgb(alpha, red, green, blue);
        return true;
    }

    private bool TryReadDimension(TokenReference reference, out double pixels, out DesignTokenFailure? failure)
    {
        pixels = 0;
        failure = null;
        if (!Context.TryResolveDimension(reference, out TokenDimension dimension, out TokenReferenceError? error))
        {
            failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
            return false;
        }
        pixels = dimension.ToPixels(_remBase);
        return true;
    }

    private bool TryReadNumber(TokenReference reference, out double value, out DesignTokenFailure? failure)
    {
        failure = null;
        if (!Context.TryResolveDouble(reference, out value, out TokenReferenceError? error))
        {
            failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
            return false;
        }
        return true;
    }

    private string? ReadFontFamily(TokenReference reference, out DesignTokenFailure? failure)
    {
        failure = null;
        if (!Context.TryResolveFontFamily(reference, out TokenFontFamily family, out TokenReferenceError? error))
        {
            failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
            return null;
        }
        return FirstName(family);
    }

    private bool? ReadIsBold(TokenReference reference, out DesignTokenFailure? failure)
    {
        failure = null;
        if (!Context.TryResolveFontWeight(reference, out TokenFontWeight weight, out TokenReferenceError? error))
        {
            failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
            return null;
        }
        return IsBold(weight.Value);
    }

    private bool TryReadTypography(TokenReference reference, out TokenTypography typography, out DesignTokenFailure? failure)
    {
        failure = null;
        if (!Context.TryResolveTypography(reference, out typography, out TokenReferenceError? error))
        {
            failure = Fail(reference.ToString(), error!.Kind.ToString(), error.Message);
            return false;
        }
        return true;
    }

    // Gum has one font per Text, so the fallback list is dropped.
    private static string FirstName(TokenFontFamily family) => family.Names.Count > 0 ? family.Names[0] : string.Empty;

    // DTCG weights run 1 to 1000; 600 (semi-bold) and up is bold.
    private static bool IsBold(double weight) => weight >= 600;

    // string and boolean are not DTCG types, so AmberIndex keeps them as raw JSON (with an UnknownType warning that
    // Gum does not show). Returns a bool, double or string, or null for anything else.
    private static object? ReadRaw(RawTokenValue raw)
    {
        switch (raw.Kind)
        {
            case RawValueKind.True:
                return true;
            case RawValueKind.False:
                return false;
            case RawValueKind.Number:
                return double.TryParse(raw.GetRawText(), NumberStyles.Float, CultureInfo.InvariantCulture, out double number)
                    ? number : null;
            case RawValueKind.String:
            {
                using JsonDocument document = JsonDocument.Parse(raw.GetRawText());
                return document.RootElement.GetString() ?? string.Empty;
            }
            default:
                return null;
        }
    }

    private static bool TryReadRawNumber(RawTokenValue raw, out double number)
    {
        object? value = ReadRaw(raw);
        number = value is double read ? read : 0;
        return value is double;
    }

    private static string? RawLiteral(RawTokenValue raw) => ReadRaw(raw) switch
    {
        bool value => BoolText(value),
        double value => NumberText(value),
        string value => StringText(value),
        _ => null,
    };

    private static string BoolText(bool value) => value ? "true" : "false";

    // In parentheses so a negative value stays one operand in an expression such as "{Brand:offset} * 2".
    private static string NumberText(double value) => "(" + value.ToString("R", CultureInfo.InvariantCulture) + ")";

    private static DesignTokenFailure WrongType(string token, string? type, string expected) =>
        Fail(token, "WrongType", $"{token} is a {type ?? "untyped"} token, not {expected}.");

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

    /// <summary>
    /// <paramref name="message"/> from AmberIndex without the DTCG spec sections it cites, such as <c>(spec 7.4.5)</c>, which
    /// mean nothing to someone editing tokens in Gum.
    /// </summary>
    public static string PlainMessage(string message) =>
        System.Text.RegularExpressions.Regex.Replace(message, @"\s*\([^()]*\bspec\b[^()]*\)", string.Empty);

    private static DesignTokenFailure Fail(string token, string kind, string message) =>
        new DesignTokenFailure { Reference = token, Kind = kind, Message = PlainMessage(message) };
}

/// <summary>
/// The Text values a typography design token gives, from <see cref="DesignTokenFileSet.TryGetTypography"/>. Sizes are in
/// pixels.
/// </summary>
public sealed class DesignTokenTypography
{
    /// <summary>Creates the values of one typography token.</summary>
    public DesignTokenTypography(string fontFamily, float fontSize, bool isBold, float letterSpacing, float lineHeight)
    {
        FontFamily = fontFamily;
        FontSize = fontSize;
        IsBold = isBold;
        LetterSpacing = letterSpacing;
        LineHeight = lineHeight;
    }

    /// <summary>The first font in the token's family list (Gum has one font per Text).</summary>
    public string FontFamily { get; }

    /// <summary>The font size in pixels.</summary>
    public float FontSize { get; }

    /// <summary>Whether the font weight is 600 (semi-bold) or more.</summary>
    public bool IsBold { get; }

    /// <summary>The letter spacing in pixels.</summary>
    public float LetterSpacing { get; }

    /// <summary>The line height as a multiple of the font size.</summary>
    public float LineHeight { get; }
}
