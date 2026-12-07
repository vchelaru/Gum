using KernSmith.Font;
using RenderingLibrary.Graphics.Fonts;

namespace KernSmith.Gum;

/// <summary>
/// The code points the font file behind a <see cref="BmfcSave"/> has glyphs for, read from the file
/// on the first <see cref="Contains"/> call without rasterizing anything. The font creators keep one
/// per font to answer <see cref="IGlyphQueryFontCreator{TFont}.ContainsGlyph"/>.
/// </summary>
public sealed class FontCodepoints
{
    private readonly Lazy<HashSet<int>> _codepoints;

    /// <summary>
    /// Captures the font file, or the family name and style, of <paramref name="bmfcSave"/>; later
    /// changes to <paramref name="bmfcSave"/> do not affect this instance.
    /// </summary>
    public FontCodepoints(BmfcSave bmfcSave)
    {
        string? fontFile = bmfcSave.FontFile;
        string fontName = bmfcSave.FontName;
        bool isBold = bmfcSave.IsBold;
        bool isItalic = bmfcSave.IsItalic;
        _codepoints = new Lazy<HashSet<int>>(() =>
        {
            FontLoadResult font = GumFontGenerator.ResolveFont(fontFile, fontName, isBold, isItalic);
            return new HashSet<int>(BmFont.ReadFontInfo(font.Data, font.FaceIndex).AvailableCodepoints);
        });
    }

    /// <summary>Whether the font file has a glyph for <paramref name="codepoint"/>.</summary>
    public bool Contains(int codepoint) => _codepoints.Value.Contains(codepoint);
}
