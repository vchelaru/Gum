using System.Collections.Generic;

namespace RenderingLibrary.Graphics.Fonts;

/// <summary>
/// Supplies a font of the same face at another size to draw a font's letters with. Everything that places text
/// (wrapping, line height, alignment, where each word starts) still comes from the text's own font, so a
/// source can change what the letters are drawn from but never where the text is. Null in games; the tool's
/// canvas sets one on <see cref="SpriteRenderer.GlyphFontSource"/>.
/// </summary>
internal interface IGlyphFontSource
{
    /// <summary>
    /// The font to draw <paramref name="font"/>'s letters with at <paramref name="zoom"/>, which can be
    /// <paramref name="font"/> itself. Its text then stays on the pixels it is on at a zoom of 1. Null draws the
    /// text as if there were no source. A character the returned font lacks is drawn from <paramref name="font"/>.
    /// </summary>
    /// <param name="font">The font the text uses, or its <see cref="BitmapFont.ShadowFont"/>.</param>
    /// <param name="lines">The text, of which the lines from <paramref name="firstLine"/> up to
    /// <paramref name="endLineExclusive"/> are about to be drawn.</param>
    /// <param name="firstLine">The first line drawn.</param>
    /// <param name="endLineExclusive">The line after the last one drawn.</param>
    /// <param name="zoom">Screen pixels per world unit.</param>
    /// <param name="sizeRatio">How many times larger the returned font is than <paramref name="font"/>.</param>
    BitmapFont? GetGlyphFont(BitmapFont font, List<string> lines, int firstLine, int endLineExclusive, float zoom, out float sizeRatio);
}
