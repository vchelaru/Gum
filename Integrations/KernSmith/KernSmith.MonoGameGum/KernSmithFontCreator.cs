using KernSmith.Output;
using KernSmith.Output.Model;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using ToolsUtilities;

namespace KernSmith.Gum;

/// <summary>
/// Creates <see cref="BitmapFont"/> instances in memory using KernSmith for Gum games.
/// Every font this creator builds (any family, size, style, outline or drop shadow) packs into one
/// shared KernSmith <see cref="IncrementalAtlas"/>, and glyphs are added when text needs a character
/// a font does not have yet. Fonts made for a zoom level (<c>TextRuntime.UseFontOversampling</c>) go into
/// an atlas for that level instead, which is freed with the last of them. No disk I/O is performed.
/// </summary>
public class KernSmithFontCreator : IInMemoryFontCreator, IGrowableFontCreator, IPremultipliableFontCreator, IGlyphQueryFontCreator<BitmapFont>
{
    /// <summary>The page-size cap of the atlas a creator makes when none is passed in.</summary>
    public const int DefaultAtlasSize = 4096;

    private const string ShadowVariantName = "shadow";

    private readonly GraphicsDevice _graphicsDevice;
    private readonly RasterizerBackend? _backend;

    /// <summary>The rasterizer backend this creator was given, or null for KernSmith's default. For tests.</summary>
    internal RasterizerBackend? Backend => _backend;
    private readonly Texture2D? _callerTexture;
    private readonly FontPages _sharedPages;
    private readonly Dictionary<float, FontPages> _pagesByZoom;
    private readonly ConditionalWeakTable<BitmapFont, FontEntry> _entriesByFont;

    // Family names or font files, in the order they are tried.
    private string[] _fallbackFonts;

    // The code points each fallback has, by name and style, so asking whether one has a letter reads its file once.
    private readonly Dictionary<(string Font, bool IsBold, bool IsItalic), FontCodepoints> _fallbackCodepoints;

    // An atlas with its textures and the fonts packed into it: the one for fonts the game keeps, or one zoom level's.
    private sealed class FontPages
    {
        public FontPages(IncrementalAtlas atlas)
        {
            Atlas = atlas;
            Textures = new List<Texture2D>();
            Entries = new Dictionary<string, FontEntry>();
            EmbeddedEntries = new List<FontEntry>();
        }

        public IncrementalAtlas Atlas { get; }

        public List<Texture2D> Textures { get; }

        // By GetFontKey. An entry outlives its fonts, so making a font again reuses the glyphs already packed.
        public Dictionary<string, FontEntry> Entries { get; }

        // One per embedded font that was asked for a letter it lacks.
        public List<FontEntry> EmbeddedEntries { get; }

        // Fonts not disposed yet. Only counted for a zoom level.
        public int FontCount { get; set; }
    }

    // One KernSmith session per distinct font. Every BitmapFont built for that font is a view over the
    // session's glyphs; all of them draw from the same pages. An entry for a font embedded in Gum has no session: the
    // font keeps its own glyphs and page, and borrows every other letter.
    private sealed class FontEntry
    {
        private readonly BmFontIncrementalSession? _session;

        public FontEntry(FontPages pages, BmFontIncrementalSession? session, BmfcSave bmfcSave)
        {
            Pages = pages;
            _session = session;
            Description = CopyWithFont(bmfcSave, bmfcSave.FontName, bmfcSave.FontFile);
            Codepoints = new FontCodepoints(bmfcSave);
            Fonts = new List<WeakReference<BitmapFont>>();
            Borrowed = new Dictionary<int, FontEntry>();
        }

        public FontPages Pages { get; }

        public bool IsEmbedded => _session == null;

        public BmFontIncrementalSession Session => _session ?? throw new InvalidOperationException("An embedded font has no session.");

        // How many pages the font had before the atlas's, which are its own.
        public int OwnPageCount { get; init; }

        public FontCodepoints Codepoints { get; }

        // What the font was created from, without the ranges.
        public BmfcSave Description { get; }

        public List<WeakReference<BitmapFont>> Fonts { get; }

        // The code points this font lacks, each with the entry of the font that draws it.
        public Dictionary<int, FontEntry> Borrowed { get; }
    }

    /// <summary>
    /// Initializes a creator whose fonts share a new atlas that starts small, grows up to
    /// <see cref="DefaultAtlasSize"/> square, then adds pages of that size.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create font textures.</param>
    /// <param name="backend">
    /// Optional rasterizer backend override. When null, uses the default (FreeType).
    /// Use <see cref="RasterizerBackend.StbTrueType"/> on platforms where native
    /// libraries are unavailable (e.g., Blazor WASM).
    /// </param>
    public KernSmithFontCreator(GraphicsDevice graphicsDevice, RasterizerBackend? backend = null)
        : this(graphicsDevice, new IncrementalAtlas(DefaultAtlasSize, DefaultAtlasSize, AdditionOverflowPolicy.GrowThenNewPage), atlasTexture: null, backend)
    {
    }

    /// <summary>
    /// Initializes a creator whose fonts pack into <paramref name="atlas"/>, for control over the page
    /// size cap and overflow policy, or to pack glyphs into a texture of your own.
    /// </summary>
    /// <param name="graphicsDevice">The graphics device used to create font textures.</param>
    /// <param name="atlas">The atlas every font packs into. Use one atlas per creator.</param>
    /// <param name="atlasTexture">
    /// For an atlas made with <see cref="IncrementalAtlas.ForRegion"/>, the texture the region is in;
    /// it becomes page 0 and glyphs are written into the region. It must be the atlas's full texture size.
    /// Null for an atlas whose pages this creator allocates.
    /// </param>
    /// <param name="backend">Optional rasterizer backend override; see the other constructor.</param>
    /// <exception cref="ArgumentException"><paramref name="atlasTexture"/> is not the atlas's texture size.</exception>
    public KernSmithFontCreator(GraphicsDevice graphicsDevice, IncrementalAtlas atlas,
        Texture2D? atlasTexture = null, RasterizerBackend? backend = null)
    {
        _graphicsDevice = graphicsDevice ?? throw new ArgumentNullException(nameof(graphicsDevice));
        Atlas = atlas ?? throw new ArgumentNullException(nameof(atlas));
        if (atlasTexture != null && (atlasTexture.Width != atlas.MaxWidth || atlasTexture.Height != atlas.MaxHeight))
        {
            throw new ArgumentException(
                $"The atlas texture is {atlasTexture.Width}x{atlasTexture.Height} but the atlas is {atlas.MaxWidth}x{atlas.MaxHeight}.",
                nameof(atlasTexture));
        }
        _callerTexture = atlasTexture;
        _backend = backend;
        _sharedPages = new FontPages(atlas);
        _pagesByZoom = new Dictionary<float, FontPages>();
        _entriesByFont = new ConditionalWeakTable<BitmapFont, FontEntry>();
        _fallbackFonts = Array.Empty<string>();
        _fallbackCodepoints = new Dictionary<(string Font, bool IsBold, bool IsItalic), FontCodepoints>();
    }

    /// <summary>The atlas the fonts this creator builds pack into, except those made for a zoom level.</summary>
    public IncrementalAtlas Atlas { get; }

    /// <summary>
    /// The current page textures of <see cref="Atlas"/>, shared by every font packed into it. A grow replaces
    /// them, so read this again after creating or growing a font.
    /// </summary>
    public IReadOnlyList<Texture2D> AtlasPages => _sharedPages.Textures;

    /// <summary>
    /// When true, glyphs are written into the atlas with premultiplied-alpha pixels, for a pipeline
    /// drawing with <c>BlendState.AlphaBlend</c>. Gum sets this from <c>Renderer.UsePremultipliedAlpha</c>
    /// when the creator is registered and when that switch changes; it can also be set directly.
    /// Defaults to false (straight alpha). Fonts already created keep the mode they were created with.
    /// </summary>
    public bool PremultiplyAlpha { get; set; }

    /// <summary>
    /// The fonts that draw the letters a font of this creator does not have. For
    /// <c>GumServiceKernSmithExtensions.UseFallbackFonts</c>, which games call.
    /// </summary>
    internal IReadOnlyList<string> FallbackFonts => _fallbackFonts;

    /// <summary>Replaces <see cref="FallbackFonts"/>. When a font cannot be found this throws and the old list stays.</summary>
    internal void SetFallbackFonts(IEnumerable<string> fonts)
    {
        string[] newFonts = fonts.ToArray();
        Dictionary<string, FontCodepoints> regularFaces = new Dictionary<string, FontCodepoints>();
        foreach (string font in newFonts)
        {
            FontCodepoints codepoints = new FontCodepoints(CreateFallbackSave(font, new BmfcSave()));
            codepoints.Contains(' '); // Reads the font, which throws when there is none.
            regularFaces[font] = codepoints;
        }

        _fallbackFonts = newFonts;
        _fallbackCodepoints.Clear();
        foreach (KeyValuePair<string, FontCodepoints> face in regularFaces)
        {
            _fallbackCodepoints.Add((face.Key, IsBold: false, IsItalic: false), face.Value);
        }
    }

    /// <summary>
    /// Registers raw font data (TTF/OTF/WOFF) under a family name so that
    /// font generation can resolve it without accessing system fonts.
    /// </summary>
    /// <param name="familyName">Font family name (e.g., "Arial").</param>
    /// <param name="fontData">Raw font file bytes.</param>
    /// <param name="style">
    /// Optional style name (e.g., "Bold", "Italic", "Bold Italic").
    /// When null, registers as the default/regular variant.
    /// </param>
    /// <param name="faceIndex">TTC face index (0 for single-face font files).</param>
    public static void RegisterFont(string familyName, byte[] fontData, string? style = null, int faceIndex = 0)
        => GumFontGenerator.RegisterFont(familyName, fontData, style, faceIndex);

    /// <summary>
    /// Registers a font file under a family name, reading it through
    /// <see cref="FileManager.GetStreamForFile"/> so a font that only exists behind a host stream
    /// hook (a .ttf packed into a .gumpkg, or one in a game's asset zip) registers the same as one
    /// on disk, and otherwise via TitleContainer.OpenStream, which resolves content files correctly
    /// on all platforms (desktop, Android, iOS, consoles).
    /// </summary>
    /// <param name="familyName">Font family name (e.g., "Arial").</param>
    /// <param name="filePath">
    /// Path to a .ttf, .otf, or .woff font file, relative to <see cref="FileManager.RelativeDirectory"/>
    /// - the same base a <c>Font</c>/<c>CustomFontFile</c> path uses (#4527).
    /// </param>
    /// <param name="style">
    /// Optional style name (e.g., "Bold", "Italic", "Bold Italic").
    /// When null, registers as the default/regular variant.
    /// </param>
    /// <param name="faceIndex">TTC face index (0 for single-face font files).</param>
    public static void RegisterFont(string familyName, string filePath,
        string? style = null, int faceIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(familyName);
        ArgumentNullException.ThrowIfNull(filePath);

        GumFontGenerator.RegisterFont(familyName, ReadFontBytes(filePath), style, faceIndex);
    }

    /// <summary>
    /// Resolves <paramref name="filePath"/> from <see cref="FileManager.RelativeDirectory"/> via
    /// <see cref="GumFontGenerator.ReadFontFileBytes"/> - the stream hook when one is installed,
    /// otherwise disk - the same base and resolution order <c>Font</c>/<c>CustomFontFile</c> use.
    /// Falls back to <see cref="TitleContainer"/>, which knows where content lives on platforms
    /// plain file I/O can't reach (Android, iOS, consoles); the fallback path is translated to stay
    /// relative to <see cref="FileManager.RelativeDirectory"/> too, so both routes accept the same
    /// string for the same file (#4527). The translation only applies when RelativeDirectory sits
    /// under the executable directory (the common desktop case); elsewhere <paramref name="filePath"/>
    /// is handed to TitleContainer unchanged.
    /// </summary>
    private static byte[] ReadFontBytes(string filePath)
    {
        try
        {
            return GumFontGenerator.ReadFontFileBytes(filePath);
        }
        catch (IOException)
        {
            // Not behind the hook and not on disk at the FileManager.RelativeDirectory-resolved
            // path; fall through to the title container below.
        }

        string titleContainerPath = filePath;
        if (FileManager.IsRelative(filePath))
        {
            string absolutePath = FileManager.MakeAbsolute(filePath);
            string exeLocation = FileManager.ExeLocation;
            if (absolutePath.StartsWith(exeLocation, StringComparison.OrdinalIgnoreCase))
            {
                titleContainerPath = absolutePath.Substring(exeLocation.Length).Replace('\\', '/');
            }
        }

        using Stream stream = TitleContainer.OpenStream(titleContainerPath);
        using MemoryStream memoryStream = new();
        stream.CopyTo(memoryStream);
        return memoryStream.ToArray();
    }

    /// <summary>
    /// Removes a previously registered font.
    /// </summary>
    /// <param name="familyName">Font family name.</param>
    /// <param name="style">Optional style name, or null for the default variant.</param>
    /// <returns>True if a font was removed.</returns>
    public static bool UnregisterFont(string familyName, string? style = null)
        => GumFontGenerator.UnregisterFont(familyName, style);

    /// <summary>
    /// Removes all registered fonts.
    /// </summary>
    public static void ClearRegisteredFonts()
        => GumFontGenerator.ClearRegisteredFonts();

    /// <summary>
    /// Packs <paramref name="bmfcSave"/>'s <see cref="BmfcSave.Ranges"/> into the shared atlas, or its zoom
    /// level's, and returns a font over them. Creating the same font again reuses the glyphs already packed.
    /// </summary>
    /// <param name="bmfcSave">The font to create.</param>
    /// <returns>The font, drawing from the atlas pages.</returns>
    public BitmapFont? TryCreateFont(BmfcSave bmfcSave)
    {
        FontPages fontPages = GetPages(bmfcSave.OversampleZoom);
        FontEntry entry = GetOrCreateEntry(fontPages, bmfcSave);

        GlyphAdditionResult result = entry.Session.AddGlyphs(BmfcSave.ParseCharRanges(bmfcSave.Ranges));
        Apply(entry, result);
        AddFallbackGlyphs(entry, result.FailedCodepoints);

        Texture2D[] pages = fontPages.Textures.ToArray();
        BitmapFont font = new BitmapFont(pages, GumFontGenerator.FormatFntText(entry.Session.CurrentModel), ownsTextures: false, isOutlineBlack: true);
        if (entry.Description.HasDropshadow)
        {
            font.ShadowFont = new BitmapFont(pages, entry.Session.GetVariantFntText(ShadowVariantName), ownsTextures: false, isOutlineBlack: false);
        }
        foreach (IGrouping<FontEntry, int> borrowed in entry.Borrowed.GroupBy(pair => pair.Value, pair => pair.Key))
        {
            CopyGlyphs(borrowed.Key, entry, font, borrowed.ToHashSet());
        }
        entry.Fonts.Add(new WeakReference<BitmapFont>(font));
        _entriesByFont.Add(font, entry);
        if (bmfcSave.OversampleZoom is float zoom)
        {
            // Registered only now, so a font that throws above leaves no level behind that nothing would free.
            _pagesByZoom[zoom] = fontPages;
            fontPages.FontCount++;
            font.Disposed = () => ReleaseZoomFont(zoom, fontPages);
        }
        return font;
    }

    private FontEntry GetOrCreateEntry(FontPages fontPages, BmfcSave bmfcSave)
    {
        string key = GetFontKey(bmfcSave);
        if (!fontPages.Entries.TryGetValue(key, out FontEntry? entry))
        {
            entry = new FontEntry(fontPages, GumFontGenerator.BeginIncremental(bmfcSave, fontPages.Atlas, _backend), bmfcSave);
            fontPages.Entries.Add(key, entry);
        }
        return entry;
    }

    /// <summary>
    /// Draws <paramref name="codepoints"/>, which <paramref name="entry"/>'s font does not have, from the first
    /// fallback that has each one, at the same size and with the same effects. An embedded font asks the full font it
    /// was made from first.
    /// </summary>
    /// <returns>The code points no fallback has either.</returns>
    private IReadOnlyList<int> AddFallbackGlyphs(FontEntry entry, IReadOnlyList<int> codepoints)
    {
        if (codepoints.Count == 0 || (_fallbackFonts.Length == 0 && !entry.IsEmbedded))
        {
            return codepoints;
        }

        List<int> missing = codepoints.Where(codepoint => !entry.Borrowed.ContainsKey(codepoint)).ToList();
        IEnumerable<(BmfcSave Save, FontCodepoints Codepoints)> lenders = _fallbackFonts.Select(fallback =>
            (CreateFallbackSave(fallback, entry.Description), GetFallbackCodepoints(fallback, entry)));
        if (entry.IsEmbedded)
        {
            lenders = lenders.Prepend((entry.Description, entry.Codepoints));
        }
        foreach ((BmfcSave save, FontCodepoints lenderCodepoints) in lenders)
        {
            HashSet<int> found = missing.Where(lenderCodepoints.Contains).ToHashSet();
            if (found.Count == 0)
            {
                continue;
            }

            EnsureLineMetrics(entry);
            FontEntry source = GetOrCreateEntry(entry.Pages, save);
            GlyphAdditionResult result = source.Session.AddGlyphs(found);
            Apply(source, result);
            found.ExceptWith(result.FailedCodepoints);
            foreach (int codepoint in found)
            {
                entry.Borrowed[codepoint] = source;
            }
            foreach (BitmapFont font in LiveFonts(entry))
            {
                CopyGlyphs(source, entry, font, found);
            }
            missing.RemoveAll(found.Contains);
        }
        return missing;
    }

    // KernSmith takes the line height and baseline from the first glyph added, so a font with none of its own yet
    // gets its space, or its first character when it has no space.
    private void EnsureLineMetrics(FontEntry entry)
    {
        if (!entry.IsEmbedded && entry.Session.CurrentModel.Common.LineHeight == 0)
        {
            int codepoint = Enumerable.Range(' ', 0x10FFFF - ' ').FirstOrDefault(entry.Codepoints.Contains);
            Apply(entry, entry.Session.AddGlyphs(new[] { codepoint }));
        }
    }

    // The glyphs are already on the pages both fonts draw from. Each font measures its glyphs from its own line top,
    // so they move by the difference between the two baselines.
    private static void CopyGlyphs(FontEntry source, FontEntry target, BitmapFont font, HashSet<int> codepoints)
    {
        BmFontModel model = source.Session.CurrentModel;
        int yOffset = (target.IsEmbedded ? font.BaselineY : target.Session.CurrentModel.Common.Base) - model.Common.Base;
        List<KerningEntry> kerning = model.KerningPairs.Where(pair =>
            (codepoints.Contains(pair.First) || codepoints.Contains(pair.Second))
            && IsBorrowed(pair.First) && IsBorrowed(pair.Second)).ToList();

        AddCharacters(source.Pages.Textures, font, model.Characters.Where(c => codepoints.Contains(c.Id)), kerning, yOffset, target.OwnPageCount);
        if (font.ShadowFont != null)
        {
            AddCharacters(source.Pages.Textures, font.ShadowFont,
                source.Session.CurrentVariantModels[ShadowVariantName].Characters.Where(c => codepoints.Contains(c.Id)), kerning, yOffset);
        }

        bool IsBorrowed(int codepoint) => target.Borrowed.TryGetValue(codepoint, out FontEntry? lender) && lender == source;
    }

    private static BmfcSave CreateFallbackSave(string fallback, BmfcSave bmfcSave) =>
        CopyWithFont(bmfcSave, fallback, BmfcSave.ResolveTtfSourcePath(false, null, fallback));

    // Everything in GetFontKey, for another font.
    private static BmfcSave CopyWithFont(BmfcSave bmfcSave, string fontName, string? fontFile) => new BmfcSave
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

    private FontCodepoints GetFallbackCodepoints(string fallback, FontEntry entry)
    {
        (string, bool, bool) key = (fallback, entry.Description.IsBold, entry.Description.IsItalic);
        if (!_fallbackCodepoints.TryGetValue(key, out FontCodepoints? codepoints))
        {
            codepoints = new FontCodepoints(CreateFallbackSave(fallback, entry.Description));
            _fallbackCodepoints.Add(key, codepoints);
        }
        return codepoints;
    }

    private FontPages GetPages(float? zoom)
    {
        if (zoom == null)
        {
            return _sharedPages;
        }
        // The page-size cap is the shared atlas's, unless that one is a region of the caller's texture.
        return _pagesByZoom.TryGetValue(zoom.Value, out FontPages? pages) ? pages : new FontPages(new IncrementalAtlas(
            _callerTexture == null ? Atlas.MaxWidth : DefaultAtlasSize,
            _callerTexture == null ? Atlas.MaxHeight : DefaultAtlasSize,
            AdditionOverflowPolicy.GrowThenNewPage));
    }

    // TextRuntime disposes a font only once every batch that may have queued it has drawn, so when the last one is
    // disposed nothing draws with the pages any more.
    private void ReleaseZoomFont(float zoom, FontPages pages)
    {
        pages.FontCount--;
        if (pages.FontCount > 0)
        {
            return;
        }
        _pagesByZoom.Remove(zoom);
        foreach (Texture2D texture in pages.Textures)
        {
            texture.Dispose();
        }
    }

    // Everything that changes the rasterized glyphs. Ranges are left out because they only decide which
    // glyphs are added first. PremultiplyAlpha is in because the pixels already written depend on it.
    private string GetFontKey(BmfcSave bmfcSave) => string.Join("|",
        bmfcSave.FontFile ?? "", bmfcSave.FontName, bmfcSave.FontSize.ToString(CultureInfo.InvariantCulture),
        bmfcSave.IsBold, bmfcSave.IsItalic, bmfcSave.UseSmoothing, bmfcSave.OutlineThickness,
        bmfcSave.SpacingHorizontal, bmfcSave.SpacingVertical,
        bmfcSave.HasDropshadow, bmfcSave.HasDropshadow ? bmfcSave.DropshadowBlur.ToString(CultureInfo.InvariantCulture) : "",
        PremultiplyAlpha);

    // The entry of a font this creator built or of one embedded in Gum, else null.
    private FontEntry? GetEntry(BitmapFont font)
    {
        if (_entriesByFont.TryGetValue(font, out FontEntry? entry) || font.EmbeddedSource == null)
        {
            return entry;
        }

        entry = new FontEntry(_sharedPages, session: null, font.EmbeddedSource) { OwnPageCount = font.Textures.Length };
        entry.Fonts.Add(new WeakReference<BitmapFont>(font));
        _entriesByFont.Add(font, entry);
        _sharedPages.EmbeddedEntries.RemoveAll(other => !LiveFonts(other).Any());
        _sharedPages.EmbeddedEntries.Add(entry);
        RepointFont(entry, font, _sharedPages.Textures, resized: false);
        return entry;
    }

    /// <summary>
    /// Adds <paramref name="characters"/> to <paramref name="font"/>, a font this creator built with
    /// <see cref="TryCreateFont"/> or one embedded in Gum (the default font at size 18), writing the new glyphs into the font's atlas. When that grows the
    /// atlas or adds a page, every font packed into it is moved to the new pages. A character the font file lacks
    /// is added from the first fallback font that has it (<c>GumUI.UseFallbackFonts</c>).
    /// </summary>
    /// <param name="font">The font to grow, as returned by an earlier <see cref="TryCreateFont"/> call.</param>
    /// <param name="bmfcSave">The descriptor <paramref name="font"/> was created from.</param>
    /// <param name="characters">The characters to add. Already-present characters are a no-op; codepoints the font cannot render are reported in the result, not thrown.</param>
    /// <returns>
    /// The addition result, or null when <paramref name="font"/> was not created by this creator, embedded fonts
    /// included. It is about the font's own file, so a character added from a fallback font is still in its FailedCodepoints;
    /// <see cref="BitmapFont.HasCharacter"/> tells whether <paramref name="font"/> can draw it.
    /// </returns>
    public GlyphAdditionResult? TryAddGlyphs(BitmapFont font, BmfcSave bmfcSave, string characters) =>
        GetEntry(font) is FontEntry entry ? AddGlyphs(entry, characters, out _) : null;

    /// <summary>
    /// <see cref="IGrowableFontCreator"/> adapter over <see cref="TryAddGlyphs(BitmapFont, BmfcSave, string)"/>
    /// (issue #4542): returns the code points neither the font nor a fallback can render, so TextRuntime's
    /// automatic growth can call it without depending on KernSmith's types.
    /// </summary>
    IReadOnlyList<int>? IGrowableFontCreator.TryAddGlyphs(BitmapFont font, BmfcSave bmfcSave, string characters)
    {
        if (GetEntry(font) is not FontEntry entry)
        {
            return null;
        }
        AddGlyphs(entry, characters, out IReadOnlyList<int> failed);
        return failed;
    }

    private GlyphAdditionResult? AddGlyphs(FontEntry entry, string characters, out IReadOnlyList<int> failed)
    {
        if (entry.IsEmbedded)
        {
            failed = AddFallbackGlyphs(entry, TextCodepoints.Enumerate(characters).Distinct().ToList());
            return null;
        }
        GlyphAdditionResult result = entry.Session.AddGlyphs(characters);
        Apply(entry, result);
        failed = AddFallbackGlyphs(entry, result.FailedCodepoints);
        return result;
    }

    /// <summary>
    /// Whether the font file behind <paramref name="font"/>, or a fallback font (<c>GumUI.UseFallbackFonts</c>), has a
    /// glyph for <paramref name="codepoint"/>, whether or not it is in the atlas yet. Reads each file's character map
    /// once per font.
    /// </summary>
    /// <returns>Null when <paramref name="font"/> was not created by this creator and is not embedded in Gum.</returns>
    public bool? ContainsGlyph(BitmapFont font, int codepoint) =>
        GetEntry(font) is FontEntry entry
            ? entry.Codepoints.Contains(codepoint) || _fallbackFonts.Any(fallback => GetFallbackCodepoints(fallback, entry).Contains(codepoint))
            : null;

    private void Apply(FontEntry entry, GlyphAdditionResult result)
    {
        List<Texture2D> pages = entry.Pages.Textures;
        SyncPages(entry.Pages, result);

        foreach (AddedGlyph glyph in result.Added)
        {
            WriteGlyphPixels(pages, glyph);
        }
        result.VariantAdded.TryGetValue(ShadowVariantName, out IReadOnlyList<AddedGlyph>? shadowGlyphs);
        foreach (AddedGlyph glyph in shadowGlyphs ?? Array.Empty<AddedGlyph>())
        {
            WriteGlyphPixels(pages, glyph);
        }

        if (result.Added.Count == 0)
        {
            return;
        }

        foreach (BitmapFont font in LiveFonts(entry))
        {
            AddCharacters(pages, font, result.Added.Select(glyph => glyph.Char), result.NewKerning);
            if (font.ShadowFont != null && shadowGlyphs != null)
            {
                AddCharacters(pages, font.ShadowFont, shadowGlyphs.Select(glyph => glyph.Char), result.NewKerning);
            }
        }
    }

    private static void AddCharacters(List<Texture2D> pages, BitmapFont font, IEnumerable<CharEntry> characters,
        IReadOnlyList<KerningEntry> kerning, int yOffset = 0, int firstPage = 0)
    {
        foreach (CharEntry character in characters)
        {
            Texture2D page = pages[character.Page];
            font.AddOrUpdateCharacter(ToFontFileCharLine(character, yOffset, firstPage), page.Width, page.Height);
        }
        foreach (KerningEntry pair in kerning)
        {
            font.AddKerningPair(pair.First, pair.Second, pair.Amount);
        }
    }

    private void WriteGlyphPixels(List<Texture2D> pages, AddedGlyph glyph)
    {
        if (glyph.Width == 0 || glyph.Height == 0)
        {
            return;
        }

        // Pixels is tightly packed RGBA32, the same layout as Color.
        byte[] glyphBytes = PremultiplyAlpha ? glyph.PremultipliedPixels : glyph.Pixels;
        Color[] glyphPixels = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, Color>(glyphBytes).ToArray();
        Rectangle destination = new Rectangle(glyph.X, glyph.Y, glyph.Width, glyph.Height);
        pages[glyph.PageIndex].SetData(0, destination, glyphPixels, 0, glyph.Width * glyph.Height);
    }

    /// <summary>
    /// Matches the page textures to the atlas after an addition. A page size change reallocates every
    /// page and copies its pixels to (0,0), since placed glyphs never move; added pages are appended.
    /// Either way every font in the atlas is pointed at the new pages, and on a size change its
    /// texture coordinates are recomputed against the new size.
    /// </summary>
    private void SyncPages(FontPages fontPages, GlyphAdditionResult result)
    {
        List<Texture2D> textures = fontPages.Textures;
        int width = result.PageWidth;
        int height = result.PageHeight;
        bool resized = textures.Count > 0 && (textures[0].Width != width || textures[0].Height != height);
        if (!resized && textures.Count >= result.PageCount)
        {
            return;
        }

        if (resized)
        {
            for (int i = 0; i < textures.Count; i++)
            {
                Texture2D oldPage = textures[i];
                textures[i] = CreatePage(i, width, height, oldPage);
                // A text drawn earlier in this frame may still be queued with it.
                SpriteBatchStack.DisposeWhenFlushed(oldPage);
            }
        }

        while (textures.Count < result.PageCount)
        {
            textures.Add(textures.Count == 0 && fontPages == _sharedPages && _callerTexture != null
                ? _callerTexture : CreatePage(textures.Count, width, height));
        }

        foreach (FontEntry entry in fontPages.Entries.Values.Concat(fontPages.EmbeddedEntries))
        {
            foreach (BitmapFont font in LiveFonts(entry))
            {
                RepointFont(entry, font, textures, resized);
                if (font.ShadowFont != null)
                {
                    RepointFont(entry, font.ShadowFont, textures, resized);
                }
            }
        }
    }

    private static void RepointFont(FontEntry entry, BitmapFont font, List<Texture2D> pages, bool resized)
    {
        if (resized)
        {
            font.RescaleTextureCoordinates(pages[0].Width, pages[0].Height, entry.OwnPageCount);
        }
        font.ReplaceTexturePages(font.Textures.Take(entry.OwnPageCount).Concat(pages).ToArray());
    }

    // Every texel is written, because a new GPU texture's contents are undefined and the atlas leaves
    // gaps between glyphs. oldPage's pixels are kept at (0,0).
    private Texture2D CreatePage(int index, int width, int height, Texture2D? oldPage = null)
    {
        Color[] pixels = new Color[width * height];
        if (oldPage != null)
        {
            Color[] oldPixels = new Color[oldPage.Width * oldPage.Height];
            oldPage.GetData(oldPixels);
            for (int row = 0; row < oldPage.Height; row++)
            {
                Array.Copy(oldPixels, row * oldPage.Width, pixels, row * width, oldPage.Width);
            }
        }

        Texture2D page = new Texture2D(_graphicsDevice, width, height, false, SurfaceFormat.Color) { Name = $"KernSmithAtlas_{index}" };
        page.SetData(pixels);
        return page;
    }

    private static IEnumerable<BitmapFont> LiveFonts(FontEntry entry)
    {
        entry.Fonts.RemoveAll(reference => !reference.TryGetTarget(out _));
        foreach (WeakReference<BitmapFont> reference in entry.Fonts)
        {
            if (reference.TryGetTarget(out BitmapFont? font))
            {
                yield return font;
            }
        }
    }

    private static FontFileCharLine ToFontFileCharLine(CharEntry charEntry, int yOffset, int firstPage) => new FontFileCharLine
    {
        Id = charEntry.Id,
        X = charEntry.X,
        Y = charEntry.Y,
        Width = charEntry.Width,
        Height = charEntry.Height,
        XOffset = charEntry.XOffset,
        YOffset = charEntry.YOffset + yOffset,
        XAdvance = charEntry.XAdvance,
        Page = charEntry.Page + firstPage,
    };
}
