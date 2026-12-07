using System.Collections.Concurrent;
using KernSmith;
using KernSmith.Font;
using KernSmith.Output;
using KernSmith.Output.Model;
using KernSmith.Rasterizer;
using RenderingLibrary.Graphics.Fonts;
using ToolsUtilities;

namespace KernSmith.Gum;

/// <summary>
/// Bridges Gum's <see cref="BmfcSave"/> font descriptor with KernSmith's font generation
/// pipeline. Used by platform-specific packages (KernSmith.MonoGameGum, KernSmith.KniGum, etc.)
/// to generate bitmap fonts at runtime without duplicating the mapping logic.
/// </summary>
public static class GumFontGenerator
{
    /// <summary>
    /// Test seam for <see cref="OperatingSystem.IsBrowser"/> -- a normal desktop test run can never
    /// observe IsBrowser() == true, so tests overwrite this to exercise the browser-wasm guard below.
    /// Public because KernSmith.GumCommon is consumed as a separate compiled assembly by the platform
    /// test projects (RaylibGum.Tests, etc.), where <c>internal</c> would not be visible.
    /// </summary>
    public static Func<bool> IsBrowserPlatform = OperatingSystem.IsBrowser;

    /// <summary>
    /// Test seam: finds the StbTrueType rasterizer type. Resolved by name so desktop builds, which do
    /// not reference <c>KernSmith.Rasterizers.StbTrueType</c>, do not need the package; the iOS and
    /// Android builds reference it and resolve the type directly, which also keeps a trimmer from
    /// removing it.
    /// </summary>
    internal static Func<Type?> ResolveStbTrueTypeRasterizerType =
#if IOS || ANDROID
        () => typeof(KernSmith.Rasterizers.StbTrueType.StbTrueTypeRasterizer);
#else
        () => Type.GetType("KernSmith.Rasterizers.StbTrueType.StbTrueTypeRasterizer, KernSmith.Rasterizers.StbTrueType");
#endif

    /// <summary>Test seam: the system-font build.</summary>
    internal static Func<string, FontGeneratorOptions, BmFontResult> GenerateFromSystem =
        (name, options) => BmFont.GenerateFromSystem(name, options);

    /// <summary>Test seam: runs a type's static constructor.</summary>
    internal static Action<Type> ForceStaticConstructor =
        type => System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(type.TypeHandle);

    /// <summary>
    /// Generates a <see cref="BmFontResult"/> from a Gum <see cref="BmfcSave"/> font descriptor.
    /// The result contains .fnt metadata and texture page pixel data entirely in memory.
    /// </summary>
    /// <param name="bmfcSave">The Gum font descriptor to generate from.</param>
    /// <param name="backend">
    /// Optional rasterizer backend override. When null, uses the default: FreeType on desktop builds,
    /// StbTrueType in the iOS and Android builds of this package, which do not carry FreeType.
    /// Use <see cref="RasterizerBackend.StbTrueType"/> on other platforms where native
    /// libraries are unavailable (e.g., Blazor WASM).
    /// </param>
    /// <exception cref="PlatformNotSupportedException">
    /// <paramref name="backend"/> is null and this is running on browser-wasm. FreeType (the default
    /// backend) is native code and cannot run there -- a silent fallback or an opaque KernSmith-internal
    /// failure is worse than failing fast with the fix (found via a BlazorGL repro where the consumer
    /// forgot the explicit backend argument; see also the render-time try/catch this bug motivated
    /// around <c>TextRuntime.RegenerateOversampledFont</c>'s <c>TryCreateFont</c> calls).
    /// </exception>
    public static BmFontResult Generate(BmfcSave bmfcSave, RasterizerBackend? backend = null)
    {
        GuardBrowserBackend(backend);
        FontGeneratorOptions options = BuildOptionsWithBackend(bmfcSave, backend);
        if (string.IsNullOrEmpty(bmfcSave.FontFile))
        {
            try
            {
                return GenerateFromSystem(bmfcSave.FontName, options);
            }
            // KernSmith documents FontParsingException as the family-not-installed failure. Any other
            // failure leaves an installed Arial alone: a registered family beats an installed one.
            catch (FontParsingException) when (BundledArialFont.TryRegisterFor(bmfcSave.FontName))
            {
                // #8044: no Arial on this machine; the bundled Liberation Sans is now registered under it.
                return GenerateFromSystem(bmfcSave.FontName, options);
            }
        }

        // The resolved path is the face's identity for KernSmith's FaceCache (a no-op while the cache is
        // off). When the cache already holds the face, KernSmith ignores the bytes, so skip reading them.
        string facePath = ResolveFontFilePath(bmfcSave.FontFile!);
        byte[]? fontBytes = FaceCache.Contains(facePath) ? null : ReadFontFileBytes(bmfcSave.FontFile!);
        return BmFont.Generate(fontBytes, options, faceCacheKey: facePath);
    }

    static GumFontGenerator()
    {
        FaceCache.Enabled = _useFaceCache;
    }

    private static bool _useFaceCache = true;

    /// <summary>
    /// Whether generation reuses each font's parsed face and loaded rasterizer across calls (KernSmith's
    /// <c>FaceCache</c>). On by default: these libraries are used by games, which build many fonts from a
    /// few faces and do not change a font file while running. Set to false before generating if the host
    /// replaces font files while it runs (an editor); turning it off also clears the cache. The Gum tool
    /// does not use this class, so the cache is never on there. A setting that applies to the whole process,
    /// because KernSmith's cache does.
    /// </summary>
    public static bool UseFaceCache
    {
        get => _useFaceCache;
        set
        {
            _useFaceCache = value;
            FaceCache.Enabled = value;
        }
    }

    /// <summary>
    /// Starts an empty incremental session for <paramref name="bmfcSave"/>'s font that packs into
    /// <paramref name="atlas"/>, which other fonts may share. Glyphs are added with
    /// <see cref="BmFontIncrementalSession.AddGlyphs(string)"/>. A font with no
    /// <see cref="BmfcSave.FontFile"/> is resolved by family name and style (see
    /// <see cref="ResolveFamilyFont"/>), since KernSmith's sessions take font bytes only.
    /// </summary>
    /// <param name="bmfcSave">The Gum font descriptor to start the session from.</param>
    /// <param name="atlas">The atlas the font packs into; it holds the page-size cap and overflow policy.</param>
    /// <param name="backend">Optional rasterizer backend override; see <see cref="Generate"/>.</param>
    /// <exception cref="FontParsingException">The family is neither registered nor installed.</exception>
    public static BmFontIncrementalSession BeginIncremental(BmfcSave bmfcSave, IncrementalAtlas atlas,
        RasterizerBackend? backend = null)
    {
        GuardBrowserBackend(backend);
        FontGeneratorOptions options = BuildOptionsWithBackend(bmfcSave, backend);
        FontLoadResult font = ResolveFont(bmfcSave.FontFile, bmfcSave.FontName, bmfcSave.IsBold, bmfcSave.IsItalic);
        options.FaceIndex = font.FaceIndex;
        return BmFont.BeginIncremental(font.Data, options, atlas);
    }

    // The font file's bytes when there is one, otherwise the family's (see ResolveFamilyFont).
    internal static FontLoadResult ResolveFont(string? fontFile, string fontName, bool isBold, bool isItalic) =>
        string.IsNullOrEmpty(fontFile)
            ? ResolveFamilyFont(fontName, isBold, isItalic)
            : new FontLoadResult(ReadFontFileBytes(fontFile!), 0);

    // Mirror of KernSmith's font registry, which it does not expose (kaltinril/Kernsmith#374).
    private static readonly ConcurrentDictionary<string, FontLoadResult> _registeredFonts = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Lazy<DefaultSystemFontProvider> _systemFontProvider = new(() => new DefaultSystemFontProvider());

    /// <summary>Test seam: loads an installed font by family and style (null for regular).</summary>
    internal static Func<string, string?, FontLoadResult?> LoadSystemFont =
        (family, style) => _systemFontProvider.Value.LoadFont(family, style);

    /// <summary>
    /// Registers font bytes under a family name, both with KernSmith (for <see cref="Generate"/>) and
    /// with Gum (for <see cref="BeginIncremental"/>, because KernSmith's registry cannot be read back).
    /// Called by the platform packages' <c>RegisterFont</c>.
    /// </summary>
    /// <param name="familyName">Font family name (e.g., "Arial").</param>
    /// <param name="fontData">Raw font file bytes.</param>
    /// <param name="style">"Bold", "Italic" or "Bold Italic", or null for the regular face.</param>
    /// <param name="faceIndex">TTC face index (0 for single-face font files).</param>
    public static void RegisterFont(string familyName, byte[] fontData, string? style = null, int faceIndex = 0)
    {
        BmFont.RegisterFont(familyName, fontData, style, faceIndex);
        _registeredFonts[RegistryKey(familyName, style)] = new FontLoadResult(fontData, faceIndex);
    }

    /// <summary>Removes a font registered with <see cref="RegisterFont"/>. Returns true if one was removed.</summary>
    public static bool UnregisterFont(string familyName, string? style = null)
    {
        _registeredFonts.TryRemove(RegistryKey(familyName, style), out _);
        return BmFont.UnregisterFont(familyName, style);
    }

    /// <summary>Removes every font registered with <see cref="RegisterFont"/>.</summary>
    public static void ClearRegisteredFonts()
    {
        _registeredFonts.Clear();
        BmFont.ClearRegisteredFonts();
    }

    private static string RegistryKey(string familyName, string? style) =>
        style == null ? familyName : $"{familyName}|{style}";

    /// <summary>
    /// Finds the bytes for a family name in the order KernSmith's system-font build uses: a registered
    /// styled face, the registered regular face, an installed styled face, the installed regular face.
    /// A regular face stands in for a missing styled one, and the rasterizer synthesizes the bold or
    /// italic. Falls back to the bundled Liberation Sans for "Arial" (#8044).
    /// </summary>
    /// <param name="familyName">Font family name (e.g., "Arial").</param>
    /// <param name="isBold">Whether a bold face is wanted.</param>
    /// <param name="isItalic">Whether an italic face is wanted.</param>
    /// <exception cref="FontParsingException">The family is neither registered nor installed.</exception>
    public static FontLoadResult ResolveFamilyFont(string familyName, bool isBold, bool isItalic)
    {
        string[] styles = (isBold, isItalic) switch
        {
            (true, true) => new[] { "Bold Italic", "Bold", "Italic" },
            (true, false) => new[] { "Bold" },
            (false, true) => new[] { "Italic" },
            _ => Array.Empty<string>(),
        };

        FontLoadResult? Find(Func<string, string?, FontLoadResult?> load)
        {
            foreach (string style in styles)
            {
                FontLoadResult? styled = load(familyName, style);
                if (styled != null)
                {
                    return styled;
                }
            }
            return load(familyName, null);
        }

        FontLoadResult? FromRegistry(string family, string? style) =>
            _registeredFonts.TryGetValue(RegistryKey(family, style), out FontLoadResult? registered) ? registered : null;

        FontLoadResult? result = Find(FromRegistry) ?? Find(LoadSystemFont);
        if (result == null && BundledArialFont.TryRegisterFor(familyName))
        {
            result = Find(FromRegistry);
        }
        return result ?? throw new FontParsingException($"Font family '{familyName}' is not registered or installed.");
    }

    /// <summary>
    /// Resumes an incremental glyph-addition session (KernSmith 0.21.0) from a previously generated
    /// <paramref name="existing"/> model -- e.g. <see cref="Generate"/>'s <see cref="BmFontResult.Model"/>,
    /// or a loaded <c>.fnt</c> -- so new glyphs pack alongside what's already placed without moving it.
    /// <paramref name="bmfcSave"/> must map to the same options <paramref name="existing"/> was
    /// generated with (padding, spacing, size, outline); a mismatch throws <see cref="ArgumentException"/>.
    /// </summary>
    /// <param name="bmfcSave">The Gum font descriptor the session resumes -- must match how <paramref name="existing"/> was generated.</param>
    /// <param name="existing">The model providing the atlas's current occupancy, characters, and kerning.</param>
    /// <param name="overflowPolicy">What to do when a glyph doesn't fit the current atlas.</param>
    /// <param name="backend">Optional rasterizer backend override; see <see cref="Generate"/>.</param>
    /// <exception cref="NotSupportedException">
    /// <paramref name="bmfcSave"/> has no <see cref="BmfcSave.FontFile"/> -- incremental sessions
    /// require font file bytes; KernSmith has no system-font overload for them.
    /// </exception>
    public static BmFontIncrementalSession ResumeIncremental(BmfcSave bmfcSave, BmFontModel existing,
        AdditionOverflowPolicy overflowPolicy = AdditionOverflowPolicy.Grow, RasterizerBackend? backend = null)
    {
        GuardBrowserBackend(backend);
        FontGeneratorOptions options = BuildOptionsWithBackend(bmfcSave, backend);
        return BmFont.ResumeIncremental(ReadRequiredFontFileBytes(bmfcSave), options, existing, overflowPolicy);
    }

    /// <summary>
    /// <paramref name="backend"/> is null and this is running on browser-wasm. FreeType (the default
    /// backend) is native code and cannot run there -- a silent fallback or an opaque KernSmith-internal
    /// failure is worse than failing fast with the fix (found via a BlazorGL repro where the consumer
    /// forgot the explicit backend argument; see also the render-time try/catch this bug motivated
    /// around <c>TextRuntime.RegenerateOversampledFont</c>'s <c>TryCreateFont</c> calls).
    /// </summary>
    private static void GuardBrowserBackend(RasterizerBackend? backend)
    {
        if (backend is null && IsBrowserPlatform())
        {
            throw new PlatformNotSupportedException(
                "KernSmith's default rasterizer backend (FreeType) is native code and cannot run on " +
                "browser-wasm. Pass KernSmith.RasterizerBackend.StbTrueType explicitly to the font " +
                "creator (e.g. new KernSmithFontCreator(graphicsDevice, RasterizerBackend.StbTrueType)) " +
                "and reference the KernSmith.Rasterizers.StbTrueType package -- see " +
                "docs/code/files-and-fonts/font-oversampling.md.");
        }
    }

    private static FontGeneratorOptions BuildOptionsWithBackend(BmfcSave bmfcSave, RasterizerBackend? backend)
    {
        FontGeneratorOptions options = BuildOptions(bmfcSave);
        backend ??= GetPlatformDefaultBackend();
        if (backend.HasValue)
        {
            if (backend.Value == RasterizerBackend.StbTrueType)
            {
                EnsureStbTrueTypeIsRegistered();
            }
            options.Backend = backend.Value;
        }
        return options;
    }

    /// <summary>
    /// KernSmith's reflection-based backend discovery is trimmed away in an AOT or trimmed publish
    /// (every iOS release build, and browser-wasm), which leaves the backend unregistered. Running
    /// its static constructor registers it. Done whenever the resolved backend is StbTrueType,
    /// whether the caller passed it or the platform defaulted to it. Same call as
    /// <see cref="SelectBackend"/> makes for browser-wasm. A no-op when the package is not
    /// referenced, so KernSmith reports the missing backend itself.
    /// </summary>
    private static void EnsureStbTrueTypeIsRegistered()
    {
        Type? rasterizerType = ResolveStbTrueTypeRasterizerType();
        if (rasterizerType != null)
        {
            ForceStaticConstructor(rasterizerType);
        }
    }

    /// <summary>
    /// The backend a font creator should use when its caller passes none. FreeType (the default, null
    /// here) is native code and cannot run on browser-wasm (#4564), so there StbTrueType (the sole
    /// pure-C# backend) is selected and its static constructor forced, because KernSmith's reflection-based
    /// backend discovery is trimmed away under wasm/AOT publish. Used by <c>UseKernSmith()</c> and the themes.
    /// </summary>
    /// <returns>
    /// <see cref="RasterizerBackend.StbTrueType"/> on browser-wasm when the package is referenced;
    /// otherwise null, which keeps the FreeType default and, on browser-wasm without the package, the
    /// actionable <see cref="PlatformNotSupportedException"/> from <see cref="Generate"/>.
    /// </returns>
    public static RasterizerBackend? SelectBackend()
    {
        if (!IsBrowserPlatform())
        {
            return null;
        }

        Type? stbType = ResolveStbTrueTypeRasterizerType();
        if (stbType == null)
        {
            return null;
        }

        ForceStaticConstructor(stbType);
        return RasterizerBackend.StbTrueType;
    }

    /// <summary>
    /// The backend used when the caller passes none. KernSmith always starts with FreeType and does
    /// not pick by platform, and the iOS and Android builds of this package do not carry FreeType
    /// (its native library does not link on iOS, #6435), so they default to the managed StbTrueType
    /// backend. Desktop builds return null, which keeps KernSmith's FreeType default.
    /// </summary>
    private static RasterizerBackend? GetPlatformDefaultBackend()
    {
#if IOS || ANDROID
        return RasterizerBackend.StbTrueType;
#else
        return null;
#endif
    }

    /// <summary>
    /// Reads <see cref="BmfcSave.FontFile"/>'s bytes for a session entry point, which -- unlike
    /// <see cref="Generate"/> -- has no system-font overload in KernSmith.
    /// </summary>
    private static byte[] ReadRequiredFontFileBytes(BmfcSave bmfcSave)
    {
        if (string.IsNullOrEmpty(bmfcSave.FontFile))
        {
            throw new NotSupportedException(
                "Incremental glyph sessions require a font file (BmfcSave.FontFile) -- KernSmith's " +
                "BeginIncremental/ResumeIncremental only accept font file bytes, not a system font name.");
        }
        return ReadFontFileBytes(bmfcSave.FontFile!);
    }

    private static string ResolveFontFilePath(string fontFile) =>
        FileManager.IsRelative(fontFile) ? FileManager.MakeAbsolute(fontFile) : fontFile;

    /// <summary>
    /// Reads a font file through <see cref="FileManager.GetStreamForFile"/> instead of handing its
    /// path to KernSmith, so a font that only exists behind a host stream hook — a <c>.ttf</c>
    /// packed into a <c>.gumpkg</c>, or one in a game's asset zip — rasterizes the same as one on
    /// disk (#4515). Falls back to disk because FileManager routes exclusively to the hook once one
    /// is installed, and a hook that doesn't carry this font must not hide a copy on disk.
    /// Called by the platform packages' font registration as well as by generation.
    /// </summary>
    public static byte[] ReadFontFileBytes(string fontFile)
    {
        string fullPath = ResolveFontFilePath(fontFile);

        try
        {
            using Stream stream = FileManager.GetStreamForFile(fullPath);
            using MemoryStream memoryStream = new MemoryStream();
            stream.CopyTo(memoryStream);
            return memoryStream.ToArray();
        }
        catch (IOException) when (File.Exists(fullPath))
        {
            return File.ReadAllBytes(fullPath);
        }
    }

    /// <summary>
    /// Writes <paramref name="model"/> as text <c>.fnt</c> content that <c>BitmapFont</c> reads, for a
    /// session's main model (KernSmith formats only a session's variant models as text).
    /// </summary>
    /// <param name="model">The model to write, such as <see cref="BmFontIncrementalSession.CurrentModel"/>.</param>
    // KernSmith has no public text formatter for a session's main model (kaltinril/Kernsmith#375).
    public static string FormatFntText(BmFontModel model)
    {
        System.Globalization.CultureInfo invariant = System.Globalization.CultureInfo.InvariantCulture;
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        text.Append(invariant, $"info face=\"{model.Info.Face}\" size={(int)Math.Round(model.Info.Size)} outline={model.Info.Outline}").Append('\n');
        CommonBlock common = model.Common;
        text.Append(invariant, $"common lineHeight={common.LineHeight} base={common.Base} scaleW={common.ScaleW} scaleH={common.ScaleH} pages={common.Pages}").Append('\n');
        foreach (PageEntry page in model.Pages)
        {
            text.Append(invariant, $"page id={page.Id} file=\"{page.File}\"").Append('\n');
        }
        text.Append(invariant, $"chars count={model.Characters.Count}").Append('\n');
        foreach (CharEntry character in model.Characters)
        {
            text.Append(invariant,
                $"char id={character.Id} x={character.X} y={character.Y} width={character.Width} height={character.Height} xoffset={character.XOffset} yoffset={character.YOffset} xadvance={character.XAdvance} page={character.Page} chnl={character.Channel}")
                .Append('\n');
        }
        if (model.KerningPairs.Count > 0)
        {
            text.Append(invariant, $"kernings count={model.KerningPairs.Count}").Append('\n');
            foreach (KerningEntry kerning in model.KerningPairs)
            {
                text.Append(invariant, $"kerning first={kerning.First} second={kerning.Second} amount={kerning.Amount}").Append('\n');
            }
        }
        return text.ToString();
    }

    /// <summary>
    /// Maps a Gum <see cref="BmfcSave"/> to KernSmith <see cref="FontGeneratorOptions"/>.
    /// Exposed publicly so callers can inspect or customize options before generating.
    /// </summary>
    public static FontGeneratorOptions BuildOptions(BmfcSave bmfcSave)
    {
        FontGeneratorOptions options = new FontGeneratorOptions();

        options.Size = bmfcSave.FontSize;
        // Gum always uses "match character height" mode (negative fontSize in .bmfc),
        // which scales the font so the tallest glyph matches the requested pixel size.
        options.MatchCharHeight = true;
        options.Bold = bmfcSave.IsBold;
        options.Italic = bmfcSave.IsItalic;
        options.AntiAlias = bmfcSave.UseSmoothing ? AntiAliasMode.Grayscale : AntiAliasMode.None;
        options.Outline = bmfcSave.OutlineThickness;
        options.Spacing = new Spacing(bmfcSave.SpacingHorizontal, bmfcSave.SpacingVertical);
        options.MaxTextureWidth = bmfcSave.OutputWidth;
        options.MaxTextureHeight = bmfcSave.OutputHeight;

        ApplyChannelLayout(bmfcSave, options);

        List<int> codepoints = BmfcSave.ParseCharRanges(bmfcSave.Ranges);
        options.Characters = CharacterSet.FromChars(codepoints);

        ApplyShadowOptions(bmfcSave, options);

        return options;
    }

    /// <summary>
    /// Selects BMFont channel layout for Gum's text renderer, or leaves channels at the KernSmith
    /// default when baked effects need full RGBA preserved.
    /// </summary>
    private static void ApplyChannelLayout(BmfcSave bmfcSave, FontGeneratorOptions options)
    {
        // Issue #4001: drop shadow is a ShadowSilhouette atlas variant (see ApplyShadowOptions), and
        // KernSmith forbids a custom ChannelConfig alongside Variants. Leave Channels at the default
        // glyph-coverage layout so the primary stays a plain glyph atlas the runtime can tint on its
        // own, with the shadow drawn separately underneath.
        if (bmfcSave.HasDropshadow)
        {
            return;
        }

        // Match bmfont.exe channel layout so Gum's runtime renders correctly.
        // No outline: alpha=glyph shape, RGB=white (One). Glyph is white text with alpha transparency.
        // With outline: alpha=outline, RGB=glyph. Outline uses color channels.
        if (bmfcSave.OutlineThickness == 0)
        {
            options.Channels = new ChannelConfig(
                Alpha: ChannelContent.Glyph,
                Red: ChannelContent.One,
                Green: ChannelContent.One,
                Blue: ChannelContent.One);
        }
        else
        {
            options.Channels = new ChannelConfig(
                Alpha: ChannelContent.Outline,
                Red: ChannelContent.Glyph,
                Green: ChannelContent.Glyph,
                Blue: ChannelContent.Glyph);
        }
    }

    private static void ApplyShadowOptions(BmfcSave bmfcSave, FontGeneratorOptions options)
    {
        if (!bmfcSave.HasDropshadow)
        {
            return;
        }

        // Issue #4001: request a ShadowSilhouette variant packed into the same shared atlas as the
        // primary glyphs, instead of baking a colored shadow into the primary. Offset and color are
        // applied by the runtime at draw time, so BlurRadius is the only shadow parameter that
        // affects the baked silhouette shape.
        options.Variants = new[]
        {
            new AtlasVariant("shadow", AtlasVariantKind.ShadowSilhouette,
                BlurRadius: (int)MathF.Round(bmfcSave.DropshadowBlur)),
        };
    }
}
