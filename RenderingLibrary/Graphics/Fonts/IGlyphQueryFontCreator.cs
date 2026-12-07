namespace RenderingLibrary.Graphics.Fonts;

/// <summary>
/// Optional companion to an in-memory font creator that can tell whether the font file behind a font
/// it created has a glyph for a character, whether or not that glyph is in the font's atlas yet.
/// <c>TextRuntime.CanShowCharacter</c> asks it when the atlas lacks the character.
/// </summary>
/// <typeparam name="TFont">The runtime's font type: <c>BitmapFont</c> on MonoGame, KNI and FNA, <c>Raylib_cs.Font</c> on raylib.</typeparam>
public interface IGlyphQueryFontCreator<TFont>
{
    /// <summary>
    /// Whether the font file behind <paramref name="font"/> has a glyph for <paramref name="codepoint"/>.
    /// </summary>
    /// <param name="font">A font this creator created.</param>
    /// <param name="codepoint">A Unicode code point.</param>
    /// <returns>Null when <paramref name="font"/> was not created by this creator.</returns>
    bool? ContainsGlyph(TFont font, int codepoint);
}
