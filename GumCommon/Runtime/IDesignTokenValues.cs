using System;

namespace GumRuntime;

/// <summary>
/// Typed lookups into the design tokens of the loaded project. Core code (BBCode token tags) reads tokens through this
/// interface, so the token reader itself (<c>DesignTokenFileSet</c>) can live in the optional Gum.DesignTokens package.
/// </summary>
public interface IDesignTokenValues
{
    /// <summary>The color <paramref name="token"/> gives, or false with why it gives none.</summary>
    bool TryGetColor(string token, out System.Drawing.Color color, out DesignTokenFailure? failure);

    /// <summary>The number <paramref name="token"/> gives (a dimension in pixels), or false with why it gives none.</summary>
    bool TryGetNumber(string token, out float value, out DesignTokenFailure? failure);

    /// <summary>The string <paramref name="token"/> gives, or false with why it gives none.</summary>
    bool TryGetString(string token, out string value, out DesignTokenFailure? failure);

    /// <summary>The bool <paramref name="token"/> gives, or false with why it gives none.</summary>
    bool TryGetBool(string token, out bool value, out DesignTokenFailure? failure);

    /// <summary>The Text values a typography <paramref name="token"/> gives, or false with why it gives none.</summary>
    bool TryGetTypography(string token, out DesignTokenTypography? typography, out DesignTokenFailure? failure);
}

/// <summary>The hook core code reads typed token values through.</summary>
public static class DesignTokenValues
{
    /// <summary>
    /// Returns the token values of the loaded project, or null when it has none. Set beside
    /// <see cref="ElementSaveExtensions.CustomResolveDesignTokens"/> by the same installer (<c>RuntimeDesignTokens</c> from
    /// the Gum.DesignTokens package in a game, <c>DesignTokenResolution</c> in the tool and gumcli), so typed lookups read
    /// the files the rows read.
    /// </summary>
    public static Func<IDesignTokenValues?>? CustomGetCurrent;
}

/// <summary>
/// The Text values a typography design token gives, from <see cref="IDesignTokenValues.TryGetTypography"/>. Sizes are in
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
