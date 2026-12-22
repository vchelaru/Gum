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
    /// The font to draw <paramref name="font"/>'s letters with at <paramref name="zoom"/>, or null to draw them
    /// from <paramref name="font"/> itself.
    /// </summary>
    /// <param name="font">The font the text uses, or its <see cref="BitmapFont.ShadowFont"/>.</param>
    /// <param name="zoom">Screen pixels per world unit.</param>
    /// <param name="sizeRatio">How many times larger the returned font is than <paramref name="font"/>.</param>
    BitmapFont? GetGlyphFont(BitmapFont font, float zoom, out float sizeRatio);
}
