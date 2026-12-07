using RenderingLibrary.Graphics;

namespace RaylibGum.Helpers;

/// <summary>
/// Missing-character detection for <see cref="Raylib_cs.Font"/> (issue #4546), mirroring
/// <c>RenderingLibrary.Graphics.Fonts.BitmapFont.HasCharacter</c>/<c>GetMissingCharacters</c> for the
/// MonoGame/KniGum/FnaGum side. A raylib <see cref="Raylib_cs.Font"/> has no lookup table -- character
/// presence is a linear scan of its own <see cref="Raylib_cs.Font.Glyphs"/> array.
/// </summary>
public static class RaylibFontExtensions
{
    /// <summary>
    /// Whether <paramref name="font"/> has real glyph data for <paramref name="character"/>, as
    /// opposed to falling back to raylib's own default-glyph behavior for an unknown codepoint.
    /// </summary>
    public static bool HasCharacter(this Raylib_cs.Font font, char character) => font.HasCharacter((int)character);

    /// <inheritdoc cref="HasCharacter(Raylib_cs.Font, char)"/>
    public static unsafe bool HasCharacter(this Raylib_cs.Font font, int codepoint)
    {
        for (int i = 0; i < font.GlyphCount; i++)
        {
            if (font.Glyphs[i].Value == codepoint)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Returns the atlas pixel rectangle <paramref name="font"/> placed <paramref name="character"/>'s
    /// glyph at, or <c>null</c> when the font has no real glyph data for it (see
    /// <see cref="HasCharacter"/>).
    /// </summary>
    public static unsafe Raylib_cs.Rectangle? TryGetGlyphRectangle(this Raylib_cs.Font font, char character)
    {
        for (int i = 0; i < font.GlyphCount; i++)
        {
            if (font.Glyphs[i].Value == character)
            {
                return font.Recs[i];
            }
        }
        return null;
    }

    /// <summary>
    /// Returns the distinct characters in <paramref name="text"/> that <paramref name="font"/> has no
    /// real glyph data for (see <see cref="HasCharacter(Raylib_cs.Font, int)"/>), in first-encounter
    /// order, or an empty string when every character is already present. A character outside the Basic
    /// Multilingual Plane is checked and returned as one code point (a whole surrogate pair). A one-shot
    /// pre-pass over the whole string, not a per-character check in the hot wrap/measure loop.
    /// </summary>
    public static string GetMissingCharacters(this Raylib_cs.Font font, string? text) =>
        TextCodepoints.GetMissing(text, font, (f, codepoint) => f.HasCharacter(codepoint));
}
