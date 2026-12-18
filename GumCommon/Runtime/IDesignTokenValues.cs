using System;

namespace GumRuntime;

/// <summary>
/// Typed lookups into the design tokens of the loaded project. Core code (BBCode token tags) reads tokens through this
/// interface so the token reader itself can live in the optional Gum.DesignTokens package.
/// </summary>
public interface IDesignTokenValues
{
    bool TryGetColor(string token, out System.Drawing.Color color, out DesignTokenFailure? failure);
    bool TryGetNumber(string token, out float value, out DesignTokenFailure? failure);
    bool TryGetString(string token, out string value, out DesignTokenFailure? failure);
    bool TryGetBool(string token, out bool value, out DesignTokenFailure? failure);
    bool TryGetTypography(string token, out DesignTokenTypography? typography, out DesignTokenFailure? failure);
}

/// <summary>The hook core code reads token values through. Set by whoever resolves token rows (a game's token package, the tool).</summary>
public static class DesignTokenValues
{
    /// <summary>Returns the token values of the loaded project, or null when it has none.</summary>
    public static Func<IDesignTokenValues?>? CustomGetCurrent;
}

/// <summary>
/// The Text values a typography design token gives. Sizes are in pixels.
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
