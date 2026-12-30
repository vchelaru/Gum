using KernSmith.Output;
using RenderingLibrary.Graphics.Fonts;

namespace KernSmith.Gum;

/// <summary>
/// The fonts that draw the letters a text's own font does not have (<c>GumUI.UseFallbackFonts</c>), and the choice of
/// the one that draws each letter. Each platform's font creator holds one and puts the letters into its own fonts.
/// </summary>
public sealed class FallbackFontList
{
    // The code points each font has, by name and style, so asking whether one has a letter reads its file once.
    private readonly Dictionary<(string Font, bool IsBold, bool IsItalic), FontCodepoints> _codepoints;

    /// <summary>Creates an empty list.</summary>
    public FallbackFontList()
    {
        Names = Array.Empty<string>();
        _codepoints = new Dictionary<(string Font, bool IsBold, bool IsItalic), FontCodepoints>();
    }

    /// <summary>The family names or font files, in the order they are tried.</summary>
    public IReadOnlyList<string> Names { get; private set; }

    /// <summary>Replaces <see cref="Names"/>. When a font cannot be found this throws and the old list stays.</summary>
    public void Set(IEnumerable<string> names)
    {
        string[] newNames = names.ToArray();
        Dictionary<string, FontCodepoints> regularFaces = new Dictionary<string, FontCodepoints>();
        foreach (string name in newNames)
        {
            FontCodepoints codepoints = new FontCodepoints(CreateSave(name, new BmfcSave()));
            codepoints.Contains(' '); // Reads the font, which throws when there is none.
            regularFaces[name] = codepoints;
        }

        Names = newNames;
        _codepoints.Clear();
        foreach (KeyValuePair<string, FontCodepoints> face in regularFaces)
        {
            _codepoints.Add((face.Key, IsBold: false, IsItalic: false), face.Value);
        }
    }

    /// <summary>Whether a font of the list has <paramref name="codepoint"/> in the style of <paramref name="mainFont"/>.</summary>
    public bool Contains(BmfcSave mainFont, int codepoint) =>
        Names.Any(name => GetCodepoints(name, mainFont).Contains(codepoint));

    /// <summary>
    /// Has <paramref name="addGlyphs"/> draw each of <paramref name="codepoints"/>, which <paramref name="mainFont"/>
    /// lacks, from the first font that has it, at the same size and with the same effects.
    /// </summary>
    /// <param name="mainFont">The font that lacks the code points.</param>
    /// <param name="codepoints">The code points to draw.</param>
    /// <param name="addGlyphs">Draws the given code points from the given font, and returns those that failed.</param>
    /// <param name="fullMainFont">For a font that holds only some of its file's letters: what the file has, which is
    /// asked before the list. Null for any other font.</param>
    /// <returns>The code points no font has.</returns>
    public IReadOnlyList<int> AddGlyphs(BmfcSave mainFont, IReadOnlyList<int> codepoints,
        Func<BmfcSave, HashSet<int>, IReadOnlyList<int>> addGlyphs, FontCodepoints? fullMainFont = null)
    {
        if (codepoints.Count == 0 || (Names.Count == 0 && fullMainFont == null))
        {
            return codepoints;
        }

        List<int> missing = codepoints.ToList();
        IEnumerable<(BmfcSave Save, FontCodepoints Codepoints)> lenders =
            Names.Select(name => (CreateSave(name, mainFont), GetCodepoints(name, mainFont)));
        if (fullMainFont != null)
        {
            lenders = lenders.Prepend((mainFont, fullMainFont));
        }
        foreach ((BmfcSave save, FontCodepoints lenderCodepoints) in lenders)
        {
            HashSet<int> found = missing.Where(lenderCodepoints.Contains).ToHashSet();
            if (found.Count > 0)
            {
                found.ExceptWith(addGlyphs(save, found));
                missing.RemoveAll(found.Contains);
            }
        }
        return missing;
    }

    /// <summary>
    /// Adds one glyph when <paramref name="session"/> has none, because KernSmith takes the line height and baseline
    /// from the first glyph added: the font's space, or its first character when it has no space.
    /// </summary>
    /// <returns>The addition, or null when the session already has its line height.</returns>
    public static GlyphAdditionResult? EnsureLineMetrics(BmFontIncrementalSession session, FontCodepoints codepoints) =>
        session.CurrentModel.Common.LineHeight == 0
            ? session.AddGlyphs(new[] { Enumerable.Range(' ', 0x10FFFF - ' ').FirstOrDefault(codepoints.Contains) })
            : null;

    /// <summary>A copy of <paramref name="bmfcSave"/> for another font, with everything that changes how a glyph looks.</summary>
    public static BmfcSave CopyWithFont(BmfcSave bmfcSave, string fontName, string? fontFile) => new BmfcSave
    {
        FontName = fontName,
        FontFile = fontFile,
        FontSize = bmfcSave.FontSize,
        IsBold = bmfcSave.IsBold,
        IsItalic = bmfcSave.IsItalic,
        UseSmoothing = bmfcSave.UseSmoothing,
        OutlineThickness = bmfcSave.OutlineThickness,
        SpacingHorizontal = bmfcSave.SpacingHorizontal,
        SpacingVertical = bmfcSave.SpacingVertical,
        HasDropshadow = bmfcSave.HasDropshadow,
        DropshadowBlur = bmfcSave.DropshadowBlur,
    };

    private static BmfcSave CreateSave(string name, BmfcSave mainFont) =>
        CopyWithFont(mainFont, name, BmfcSave.ResolveTtfSourcePath(false, null, name));

    private FontCodepoints GetCodepoints(string name, BmfcSave mainFont)
    {
        (string, bool, bool) key = (name, mainFont.IsBold, mainFont.IsItalic);
        if (!_codepoints.TryGetValue(key, out FontCodepoints? codepoints))
        {
            codepoints = new FontCodepoints(CreateSave(name, mainFont));
            _codepoints.Add(key, codepoints);
        }
        return codepoints;
    }
}
