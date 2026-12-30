using Gum.GueDeriving;
using KernSmith.Atlas;
using KernSmith.Output;
using KernSmith.Output.Model;
using KernSmith.Rasterizer;
using Raylib_cs;
using RaylibGum.Helpers;
using RaylibGum.Renderables;
using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using System.Collections.Generic;
using System.Linq;
using ToolsUtilities;

namespace KernSmith.Gum;

/// <summary>
/// Creates <see cref="Raylib_cs.Font"/> instances in memory using KernSmith for raylib + Gum games.
/// Rasterizes a font atlas with KernSmith and uploads it to a raylib texture — no .fnt files on disk.
/// </summary>
/// <remarks>
/// Wire up once after initializing Gum:
/// <code>CustomSetPropertyOnRenderable.InMemoryFontCreator = new KernSmithRaylibFontCreator();</code>
/// This is the raylib counterpart to KernSmith.MonoGameGum's <c>KernSmithFontCreator</c>.
/// </remarks>
public class KernSmithRaylibFontCreator : IRaylibFontCreator, IGrowableRaylibFontCreator, IGlyphQueryFontCreator<Raylib_cs.Font>
{
    /// <summary>
    /// A font this creator made, with what it needs to add glyphs. <see cref="Raylib_cs.Font"/> is a value type, so
    /// growth never frees what a font already handed out points at (issue #4546): nothing can tell its other copies that
    /// they are no longer valid. The entry owns every texture and glyph array the font has had, and
    /// <see cref="ManagedFont"/> disposes it with the font.
    /// </summary>
    private sealed class FontEntry : IDisposable
    {
        private readonly Dictionary<uint, FontEntry> _entriesByTextureId;
        private readonly List<GrowableFont> _replacedFonts;
        private readonly List<Raylib_cs.Font> _handedOutFonts;

        public FontEntry(BmfcSave bmfcSave, Dictionary<uint, FontEntry> entriesByTextureId)
        {
            Description = FallbackFontList.CopyWithFont(bmfcSave, bmfcSave.FontName, bmfcSave.FontFile);
            Codepoints = new FontCodepoints(bmfcSave);
            FallbackSessions = new Dictionary<string, BmFontIncrementalSession>();
            _entriesByTextureId = entriesByTextureId;
            _replacedFonts = new List<GrowableFont>();
            _handedOutFonts = new List<Raylib_cs.Font>();
        }

        // What the font was created from, without the ranges.
        public BmfcSave Description { get; }

        public FontCodepoints Codepoints { get; }

        public GrowableFont Main { get; private set; } = null!;

        // The drop shadow's glyphs, with a texture of their own (#4061).
        public GrowableFont? Shadow { get; private set; }

        // What Session can resume from, or null for a font whose session has to start over: a family name, a drop
        // shadow or several pages.
        public BmFontModel? ResumableModel { get; set; }

        // Created on the first growth, so fonts that never grow don't pay for one.
        public BmFontIncrementalSession? Session { get; set; }

        // Shared by Session and FallbackSessions. Null for a resumed session, whose atlas no other font can join.
        public IncrementalAtlas? Atlas { get; set; }

        // By family name or font file.
        public Dictionary<string, BmFontIncrementalSession> FallbackSessions { get; }

        public void SetFonts(GrowableFont main, GrowableFont? shadow)
        {
            if (Main != null)
            {
                _replacedFonts.Add(Main);
            }
            if (Shadow != null)
            {
                _replacedFonts.Add(Shadow);
            }
            Main = main;
            Shadow = shadow;
            RegisterTexture();
        }

        // Finds the entry and its shadow by the main font's current texture.
        public void RegisterTexture()
        {
            uint textureId = Main.Font.Texture.Id;
            // Overwrites any entry for a texture id raylib has reused after an unload.
            _entriesByTextureId[textureId] = this;
            if (Shadow != null)
            {
                RaylibFontShadowRegistry.Register(textureId, Shadow.Font);
            }
        }

        public void UnregisterTexture(uint textureId)
        {
            _entriesByTextureId.Remove(textureId);
            RaylibFontShadowRegistry.Remove(textureId, out _);
        }

        public Raylib_cs.Font HandOut()
        {
            Main.MarkHandedOut();
            Shadow?.MarkHandedOut();
            if (!RaylibFontOwnerRegistry.TryGet(Main.Font, out IDisposable? owner) || owner != this)
            {
                _handedOutFonts.Add(Main.Font);
                RaylibFontOwnerRegistry.Register(Main.Font, this);
            }
            return Main.Font;
        }

        public void Dispose()
        {
            foreach (Raylib_cs.Font font in _handedOutFonts)
            {
                RaylibFontOwnerRegistry.Remove(font);
                UnregisterTexture(font.Texture.Id);
            }
            UnregisterTexture(Main.Font.Texture.Id);
            Main.Dispose();
            Shadow?.Dispose();
            _replacedFonts.ForEach(font => font.Dispose());
            Session?.Dispose();
            foreach (BmFontIncrementalSession session in FallbackSessions.Values)
            {
                session.Dispose();
            }
        }
    }

    /// <summary>
    /// A raylib font that takes new glyphs. The glyph arrays keep spare room, doubled when it runs out, and the texture
    /// is only replaced when the atlas resizes, so few old arrays and textures are left behind for older copies of the
    /// font. New entries in the spare room and new pixels in the live texture are safe for those copies: each has its
    /// own smaller glyph count.
    /// </summary>
    private sealed unsafe class GrowableFont : IDisposable
    {
        // What growth replaced after it was handed out.
        private readonly List<Texture2D> _replacedTextures;
        private readonly List<(nint Recs, nint Glyphs)> _replacedArrays;
        private int _glyphCapacity;
        private bool _isTextureHandedOut;
        private bool _areGlyphsHandedOut;

        public GrowableFont(Raylib_cs.Font font)
        {
            Font = font;
            _glyphCapacity = font.GlyphCount;
            _replacedTextures = new List<Texture2D>();
            _replacedArrays = new List<(nint Recs, nint Glyphs)>();
        }

        public Raylib_cs.Font Font { get; private set; }

        // Until this is called nothing else holds the font, so growth frees what it replaces.
        public void MarkHandedOut()
        {
            _isTextureHandedOut = true;
            _areGlyphsHandedOut = true;
        }

        public void Dispose()
        {
            _replacedTextures.ForEach(FreeTexture);
            foreach ((nint recs, nint glyphs) in _replacedArrays)
            {
                Raylib.MemFree((void*)recs);
                Raylib.MemFree((void*)glyphs);
            }
            FreeTexture(Font.Texture);
            Raylib.MemFree(Font.Recs);
            Raylib.MemFree(Font.Glyphs);
        }

        // raylib reuses the texture id, so nothing may still be registered under it.
        private static void FreeTexture(Texture2D texture)
        {
            RaylibFontMetricsRegistry.Remove(texture.Id);
            RaylibFontOutlineRegistry.Remove(texture.Id);
            Raylib.UnloadTexture(texture);
        }

        public IEnumerable<int> GetCodepoints()
        {
            int[] codepoints = new int[Font.GlyphCount];
            for (int i = 0; i < codepoints.Length; i++)
            {
                codepoints[i] = Font.Glyphs[i].Value;
            }
            return codepoints;
        }

        // Adds glyphs, moved down by yOffset, which result placed on the atlas. Returns whether the old texture was freed.
        public bool Add(GlyphAdditionResult result, IReadOnlyList<AddedGlyph> added, int yOffset)
        {
            Texture2D texture = Font.Texture;
            bool isOldTextureFreed = false;
            if (texture.Width != result.PageWidth || texture.Height != result.PageHeight)
            {
                isOldTextureFreed = !_isTextureHandedOut;
                texture = Resize(result.PageWidth, result.PageHeight, added);
            }
            else
            {
                foreach (AddedGlyph glyph in added)
                {
                    fixed (byte* pixels = glyph.Pixels)
                    {
                        Raylib.UpdateTextureRec(texture, GetArea(glyph), pixels);
                    }
                }
            }

            int oldCount = Font.GlyphCount;
            ReserveGlyphs(oldCount + added.Count);
            Rectangle* recs = Font.Recs;
            GlyphInfo* glyphs = Font.Glyphs;
            for (int i = 0; i < added.Count; i++)
            {
                AddedGlyph glyph = added[i];
                recs[oldCount + i] = GetArea(glyph);
                glyphs[oldCount + i] = new GlyphInfo
                {
                    Value = glyph.Char.Id,
                    OffsetX = glyph.Char.XOffset,
                    OffsetY = glyph.Char.YOffset + yOffset,
                    AdvanceX = glyph.Char.XAdvance,
                };
            }
            Font = CopyWith(texture, oldCount + added.Count, recs, glyphs);
            return isOldTextureFreed;
        }

        // Glyphs never move when the atlas resizes, so the old pixels stay at (0, 0).
        private Texture2D Resize(int width, int height, IReadOnlyList<AddedGlyph> added)
        {
            Texture2D oldTexture = Font.Texture;
            byte[] pixels = new byte[width * height * 4];
            Image oldImage = Raylib.LoadImageFromTexture(oldTexture);
            CopyImageInto(oldImage, pixels, width);
            Raylib.UnloadImage(oldImage);
            foreach (AddedGlyph glyph in added)
            {
                WriteGlyphPixels(pixels, width, glyph);
            }

            Texture2D texture = UploadTexture(pixels, width, height);
            ContentLoader.TextureFilterApplier(texture, ContentLoader.DefaultTextureFilter);
            RaylibFontMetricsRegistry.TryGet(Font, out RaylibFontMetricsRegistry.FontLineMetrics metrics);
            RaylibFontMetricsRegistry.Register(texture, Font.BaseSize, metrics.LineHeight, metrics.BaselineY);
            RaylibFontOutlineRegistry.SetIsOutlineMask(texture.Id, RaylibFontOutlineRegistry.IsOutlineMask(oldTexture.Id));
            if (_isTextureHandedOut)
            {
                _replacedTextures.Add(oldTexture);
            }
            else
            {
                FreeTexture(oldTexture);
            }
            _isTextureHandedOut = false;
            return texture;
        }

        private void ReserveGlyphs(int count)
        {
            if (count <= _glyphCapacity)
            {
                return;
            }
            Raylib_cs.Font old = Font;
            _glyphCapacity = System.Math.Max(count, _glyphCapacity * 2);
            Rectangle* recs = (Rectangle*)Raylib.MemAlloc((uint)(_glyphCapacity * sizeof(Rectangle)));
            GlyphInfo* glyphs = (GlyphInfo*)Raylib.MemAlloc((uint)(_glyphCapacity * sizeof(GlyphInfo)));
            Buffer.MemoryCopy(old.Recs, recs, (long)_glyphCapacity * sizeof(Rectangle), (long)old.GlyphCount * sizeof(Rectangle));
            Buffer.MemoryCopy(old.Glyphs, glyphs, (long)_glyphCapacity * sizeof(GlyphInfo), (long)old.GlyphCount * sizeof(GlyphInfo));
            Font = CopyWith(old.Texture, old.GlyphCount, recs, glyphs);
            if (_areGlyphsHandedOut)
            {
                _replacedArrays.Add(((nint)old.Recs, (nint)old.Glyphs));
            }
            else
            {
                Raylib.MemFree(old.Recs);
                Raylib.MemFree(old.Glyphs);
            }
            _areGlyphsHandedOut = false;
        }

        private Raylib_cs.Font CopyWith(Texture2D texture, int glyphCount, Rectangle* recs, GlyphInfo* glyphs) => new Raylib_cs.Font
        {
            BaseSize = Font.BaseSize,
            GlyphCount = glyphCount,
            GlyphPadding = 0,
            Texture = texture,
            Recs = recs,
            Glyphs = glyphs,
        };

        private static Rectangle GetArea(AddedGlyph glyph) => new Rectangle(glyph.X, glyph.Y, glyph.Width, glyph.Height);
    }

    private const string ShadowVariantName = "shadow";

    // Keyed by the font's texture id, not BmfcSave.FontCacheFileName: a native font and an oversampled
    // font at the same raster size share a cache name but are separate atlases (#6811). Every texture a
    // font has had stays registered, because older struct copies of it still carry the old id.
    private readonly Dictionary<uint, FontEntry> _entriesByTextureId;

    private readonly FallbackFontList _fallbackFonts;

    /// <summary>
    /// Asks for the largest texture side the GPU allows, or null when it cannot be asked. Replaced by tests.
    /// </summary>
    internal static Func<int?> GetMaxTextureSize = GraphicsContextGuard.GetMaxTextureSize;

    private readonly RasterizerBackend? _backend;

    /// <summary>The rasterizer backend this creator was given, or null for KernSmith's default. For tests.</summary>
    internal RasterizerBackend? Backend => _backend;

    /// <summary>
    /// Initializes a new instance of <see cref="KernSmithRaylibFontCreator"/>.
    /// </summary>
    /// <param name="backend">
    /// Optional rasterizer backend override. When null, uses the default (FreeType). Use
    /// <see cref="RasterizerBackend.StbTrueType"/> on platforms where native libraries are
    /// unavailable.
    /// </param>
    public KernSmithRaylibFontCreator(RasterizerBackend? backend = null)
    {
        _backend = backend;
        _entriesByTextureId = new Dictionary<uint, FontEntry>();
        _fallbackFonts = new FallbackFontList();
    }

    /// <summary>
    /// The fonts that draw the letters a font of this creator does not have. For
    /// <c>GumServiceKernSmithExtensions.UseFallbackFonts</c>, which games call.
    /// </summary>
    internal IReadOnlyList<string> FallbackFonts => _fallbackFonts.Names;

    /// <summary>Replaces <see cref="FallbackFonts"/>. When a font cannot be found this throws and the old list stays.</summary>
    internal void SetFallbackFonts(IEnumerable<string> fonts) => _fallbackFonts.Set(fonts);

    /// <summary>
    /// Registers raw font data (TTF/OTF/WOFF) under a family name so that font generation can
    /// resolve it without accessing system fonts. The <c>byte[]</c> overload is the path for
    /// embedded theme fonts.
    /// </summary>
    /// <param name="familyName">Font family name (e.g., "Arial").</param>
    /// <param name="fontData">Raw font file bytes.</param>
    /// <param name="style">Optional style name (e.g., "Bold", "Italic"), or null for the default variant.</param>
    /// <param name="faceIndex">TTC face index (0 for single-face font files).</param>
    public static void RegisterFont(string familyName, byte[] fontData, string? style = null, int faceIndex = 0)
        => GumFontGenerator.RegisterFont(familyName, fontData, style, faceIndex);

    /// <summary>
    /// Registers a font file under a family name, reading it through
    /// <see cref="FileManager.GetStreamForFile"/> so a font that only exists behind a host stream
    /// hook (a .ttf packed into a .gumpkg, or one in a game's asset zip) registers the same as one
    /// on disk.
    /// </summary>
    /// <param name="familyName">Font family name (e.g., "Arial").</param>
    /// <param name="filePath">Path to a .ttf, .otf, or .woff font file.</param>
    /// <param name="style">Optional style name (e.g., "Bold", "Italic"), or null for the default variant.</param>
    /// <param name="faceIndex">TTC face index (0 for single-face font files).</param>
    public static void RegisterFont(string familyName, string filePath, string? style = null, int faceIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(familyName);
        ArgumentNullException.ThrowIfNull(filePath);

        GumFontGenerator.RegisterFont(familyName, GumFontGenerator.ReadFontFileBytes(filePath), style, faceIndex);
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

    /// <inheritdoc/>
    public Raylib_cs.Font? TryCreateFont(BmfcSave bmfcSave)
    {
        // KernSmith sizes the page down to fit within the maximum. A larger glyph set spans several pages, which are
        // merged into one texture, because raylib's Font is single-texture and can't hold a page array the way the
        // MonoGame BitmapFont does.
        bmfcSave.OutputWidth = TextRuntime.MaxInMemoryFontAtlasSize;
        bmfcSave.OutputHeight = TextRuntime.MaxInMemoryFontAtlasSize;
        int? maxTextureSize = LimitToGpu(bmfcSave);

        if (_fallbackFonts.Names.Count > 0 && TryCreateFontWithFallbacks(bmfcSave) is Raylib_cs.Font fontWithFallbacks)
        {
            return fontWithFallbacks;
        }

        BmFontResult result = GenerateWithinGpuLimit(bmfcSave, maxTextureSize);
        if (result.Pages.Count == 0)
        {
            return null;
        }
        ThrowIfNoContext(bmfcSave);

        // KernSmith sizes every page identically (PackResult.PageWidth/Height), so stacking them is a contiguous copy.
        int pageWidth = result.Pages[0].Width;
        int pageHeight = result.Pages[0].Height;
        byte[] pixels = result.Pages.Count == 1 ? result.Pages[0].PixelData : result.Pages.SelectMany(page => page.PixelData).ToArray();
        FontEntry entry = new FontEntry(bmfcSave, _entriesByTextureId);
        SetFonts(entry, result.FntText, result.VariantModels.ContainsKey(ShadowVariantName) ? result.GetVariantFntText(ShadowVariantName) : null,
            pixels, pageWidth, pageHeight, result.Pages.Count);

        // KernSmith resumes font files only, and one page.
        if (!string.IsNullOrEmpty(bmfcSave.FontFile) && !bmfcSave.HasDropshadow && result.Pages.Count == 1)
        {
            entry.ResumableModel = result.Model;
        }
        return entry.HandOut();
    }

    // Null when no fallback has any of the ranges' letters that the font lacks, or the font's own fill more than a page.
    private Raylib_cs.Font? TryCreateFontWithFallbacks(BmfcSave bmfcSave)
    {
        FontEntry entry = new FontEntry(bmfcSave, _entriesByTextureId);
        ILookup<bool, int> codepoints = BmfcSave.ParseCharRanges(bmfcSave.Ranges).ToLookup(entry.Codepoints.Contains);
        if (!codepoints[false].Any(codepoint => _fallbackFonts.Contains(entry.Description, codepoint)))
        {
            return null;
        }

        ThrowIfNoContext(bmfcSave);
        try
        {
            StartAtlas(entry, codepoints[true], bmfcSave);
        }
        catch (AtlasPackingException)
        {
            return null;
        }
        try
        {
            AddFallbackGlyphs(entry, codepoints[false].ToList());
        }
        catch (AtlasPackingException)
        {
            // Not needed by any text yet. A text that needs one asks for it again and reports it.
        }
        return entry.HandOut();
    }

    // The setting limits growth, so a font whose ranges need more than it still loads. Its pages, stacked, may be too
    // tall for the GPU, and then it is made again with pages as large as the GPU allows.
    private BmFontResult GenerateWithinGpuLimit(BmfcSave bmfcSave, int? maxTextureSize)
    {
        AtlasPackingException? packingException = null;
        int requestedSize = bmfcSave.OutputWidth;
        try
        {
            foreach (int pageSize in new[] { requestedSize, maxTextureSize ?? requestedSize }.Distinct())
            {
                bmfcSave.OutputWidth = pageSize;
                bmfcSave.OutputHeight = pageSize;
                try
                {
                    BmFontResult result = GumFontGenerator.Generate(bmfcSave, _backend);
                    if (result.Pages.Count == 0 || !(result.Pages[0].Height * result.Pages.Count > maxTextureSize))
                    {
                        return result;
                    }
                }
                catch (AtlasPackingException exception)
                {
                    // One letter is larger than a page.
                    packingException = exception;
                }
            }
        }
        finally
        {
            bmfcSave.OutputWidth = requestedSize;
            bmfcSave.OutputHeight = requestedSize;
        }
        throw new FontTooLargeException(
            $"The characters of the font '{bmfcSave.FontName}' at size {bmfcSave.FontSize} need a larger texture than this GPU allows " +
            $"({maxTextureSize}). Use fewer characters or a smaller size.", packingException);
    }

    // Lowers the maximum atlas size to what the GPU allows, which it returns.
    private static int? LimitToGpu(BmfcSave bmfcSave)
    {
        int? max = GetMaxTextureSize();
        bmfcSave.OutputWidth = System.Math.Min(bmfcSave.OutputWidth, max ?? int.MaxValue);
        bmfcSave.OutputHeight = System.Math.Min(bmfcSave.OutputHeight, max ?? int.MaxValue);
        return max;
    }

    // Builds the entry's fonts over an atlas of pageCount pages, stacked vertically in pixels.
    private static void SetFonts(FontEntry entry, string fntText, string? shadowFntText, byte[] pixels, int pageWidth, int pageHeight, int pageCount)
    {
        int[] pageYOffsets = Enumerable.Range(0, pageCount).Select(page => page * pageHeight).ToArray();
        Raylib_cs.Font font = Build(fntText);
        RaylibFontOutlineRegistry.SetIsOutlineMask(font.Texture.Id, entry.Description.OutlineThickness > 0);
        GrowableFont? shadow = null;
        if (shadowFntText != null)
        {
            // Registered against the primary's atlas texture id (the Raylib counterpart of MonoGame's
            // BitmapFont.ShadowFont). It has a texture of its own, so each font frees its own.
            shadow = new GrowableFont(Build(shadowFntText));
        }
        entry.SetFonts(new GrowableFont(font), shadow);

        Raylib_cs.Font Build(string text) =>
            ContentLoader.BuildFontFromFntText(text, UploadTexture(pixels, pageWidth, pageHeight * pageCount), pageYOffsets);
    }

    /// <summary>
    /// Whether the font file behind <paramref name="font"/>, or a fallback font (<c>GumUI.UseFallbackFonts</c>), has a
    /// glyph for <paramref name="codepoint"/>, whether or not it is in the atlas yet. Reads each file's character map
    /// once per font.
    /// </summary>
    /// <returns>Null when <paramref name="font"/> was not created by this creator.</returns>
    public bool? ContainsGlyph(Raylib_cs.Font font, int codepoint) =>
        _entriesByTextureId.TryGetValue(font.Texture.Id, out FontEntry? entry) ? ContainsGlyph(entry, codepoint) : null;

    private bool ContainsGlyph(FontEntry entry, int codepoint) =>
        entry.Codepoints.Contains(codepoint) || _fallbackFonts.Contains(entry.Description, codepoint);

    /// <inheritdoc/>
    public IReadOnlyList<int>? TryAddGlyphs(ref Raylib_cs.Font font, BmfcSave bmfcSave, string characters)
    {
        if (!_entriesByTextureId.TryGetValue(font.Texture.Id, out FontEntry? entry))
        {
            return null;
        }

        List<int> missing = TextCodepoints.Enumerate(entry.Main.Font.GetMissingCharacters(characters)).ToList();

        // Characters no font has add nothing to the texture.
        if (!missing.Any(codepoint => ContainsGlyph(entry, codepoint)))
        {
            font = entry.HandOut();
            return missing;
        }

        // Checked before a session adds the glyphs, because it would count them as present although the
        // texture never got them.
        ThrowIfNoContext(bmfcSave);
        EnsureSession(entry, bmfcSave);

        ILookup<bool, int> codepoints = missing.ToLookup(entry.Codepoints.Contains);
        List<int> lacking = codepoints[false].ToList();
        if (codepoints[true].Any())
        {
            GlyphAdditionResult result = entry.Session!.AddGlyphs(codepoints[true]);
            Apply(entry, result, yOffset: 0);
            lacking.AddRange(result.FailedCodepoints);
        }
        IReadOnlyList<int> failed = AddFallbackGlyphs(entry, lacking);

        font = entry.HandOut();
        return failed;
    }

    // Resuming draws no glyph again, but no fallback can join its atlas.
    private void EnsureSession(FontEntry entry, BmfcSave bmfcSave)
    {
        if (entry.Atlas != null)
        {
            return;
        }

        LimitToGpu(bmfcSave);
        // A font whose ranges alone needed more than the maximum keeps the size it has.
        bmfcSave.OutputWidth = System.Math.Max(bmfcSave.OutputWidth, entry.Main.Font.Texture.Width);
        bmfcSave.OutputHeight = System.Math.Max(bmfcSave.OutputHeight, entry.Main.Font.Texture.Height);
        if (entry.ResumableModel != null && _fallbackFonts.Names.Count == 0)
        {
            entry.Session ??= GumFontGenerator.ResumeIncremental(bmfcSave, entry.ResumableModel, backend: _backend);
        }
        else
        {
            StartAtlas(entry, entry.Main.GetCodepoints(), bmfcSave);
        }
    }

    // Draws codepoints again into an atlas that fallback fonts can join, and moves the entry to it.
    private void StartAtlas(FontEntry entry, IEnumerable<int> codepoints, BmfcSave bmfcSave)
    {
        IncrementalAtlas atlas = new IncrementalAtlas(bmfcSave.OutputWidth, bmfcSave.OutputHeight);
        BmFontIncrementalSession session = GumFontGenerator.BeginIncremental(entry.Description, atlas, _backend);
        GlyphAdditionResult result;
        try
        {
            result = session.AddGlyphs(codepoints);
            result = FallbackFontList.EnsureLineMetrics(session, entry.Codepoints) ?? result;
        }
        catch
        {
            session.Dispose();
            throw;
        }

        byte[] pixels = new byte[result.PageWidth * result.PageHeight * 4];
        foreach (AddedGlyph glyph in result.Added.Concat(GetShadowGlyphs(result)))
        {
            WriteGlyphPixels(pixels, result.PageWidth, glyph);
        }
        SetFonts(entry, GumFontGenerator.FormatFntText(session.CurrentModel),
            entry.Description.HasDropshadow ? session.GetVariantFntText(ShadowVariantName) : null,
            pixels, result.PageWidth, result.PageHeight, pageCount: 1);
        entry.Atlas = atlas;
        entry.Session?.Dispose();
        entry.Session = session;
    }

    // Returns the code points no fallback has either. A fallback glyph is measured from its own font's line top, so it
    // moves by the difference between the two baselines.
    private IReadOnlyList<int> AddFallbackGlyphs(FontEntry entry, IReadOnlyList<int> codepoints) =>
        _fallbackFonts.AddGlyphs(entry.Description, codepoints, (save, found) =>
        {
            if (!entry.FallbackSessions.TryGetValue(save.FontName, out BmFontIncrementalSession? session))
            {
                session = GumFontGenerator.BeginIncremental(save, entry.Atlas!, _backend);
                entry.FallbackSessions.Add(save.FontName, session);
            }
            GlyphAdditionResult result = session.AddGlyphs(found);
            Apply(entry, result, entry.Session!.CurrentModel.Common.Base - session.CurrentModel.Common.Base);
            return result.FailedCodepoints;
        });

    private void Apply(FontEntry entry, GlyphAdditionResult result, int yOffset)
    {
        if (result.Added.Count == 0)
        {
            return;
        }

        uint oldTextureId = entry.Main.Font.Texture.Id;
        if (entry.Main.Add(result, result.Added, yOffset))
        {
            entry.UnregisterTexture(oldTextureId);
        }
        entry.Shadow?.Add(result, GetShadowGlyphs(result), yOffset);
        entry.RegisterTexture();
    }

    private static IReadOnlyList<AddedGlyph> GetShadowGlyphs(GlyphAdditionResult result) =>
        result.VariantAdded.TryGetValue(ShadowVariantName, out IReadOnlyList<AddedGlyph>? glyphs) ? glyphs : Array.Empty<AddedGlyph>();

    /// <summary>
    /// Copies <paramref name="source"/>'s full pixel content into <paramref name="destination"/> at
    /// (0, 0), respecting the row stride when <paramref name="destinationWidth"/> differs from the
    /// source's own width (the atlas grew wider). Assumes both are tightly-packed RGBA32.
    /// </summary>
    private static unsafe void CopyImageInto(Image source, byte[] destination, int destinationWidth)
    {
        byte* src = (byte*)source.Data;
        int rowBytes = source.Width * 4;
        for (int y = 0; y < source.Height; y++)
        {
            int destinationOffset = y * destinationWidth * 4;
            System.Runtime.InteropServices.Marshal.Copy((System.IntPtr)(src + (long)y * rowBytes), destination, destinationOffset, rowBytes);
        }
    }

    /// <summary>
    /// Blits one newly-added glyph's tightly-packed RGBA32 pixels into <paramref name="buffer"/> at its
    /// placed (X, Y) position.
    /// </summary>
    private static void WriteGlyphPixels(byte[] buffer, int bufferWidth, AddedGlyph glyph)
    {
        int rowBytes = glyph.Width * 4;
        for (int row = 0; row < glyph.Height; row++)
        {
            int sourceOffset = row * rowBytes;
            int destinationOffset = ((glyph.Y + row) * bufferWidth + glyph.X) * 4;
            System.Buffer.BlockCopy(glyph.Pixels, sourceOffset, buffer, destinationOffset, rowBytes);
        }
    }

    private static void ThrowIfNoContext(BmfcSave bmfcSave) => GraphicsContextGuard.ThrowIfNoContext(
        $"the font '{(string.IsNullOrEmpty(bmfcSave.FontFile) ? bmfcSave.FontName : bmfcSave.FontFile)}' at size {bmfcSave.FontSize}");

    private static unsafe Texture2D UploadTexture(byte[] pixels, int width, int height)
    {
        Texture2D texture;
        fixed (byte* p = pixels)
        {
            Image image = new Image
            {
                Data = p,
                Width = width,
                Height = height,
                Mipmaps = 1,
                Format = Raylib_cs.PixelFormat.UncompressedR8G8B8A8,
            };
            // LoadTextureFromImage copies the pixels to the GPU, so the pinned pointer only needs
            // to stay valid for the duration of this call.
            texture = Raylib.LoadTextureFromImage(image);
        }
        return texture;
    }
}
