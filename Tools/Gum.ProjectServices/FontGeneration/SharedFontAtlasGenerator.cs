using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using KernSmith;
using KernSmith.Font;
using KernSmith.Gum;
using KernSmith.Output;
using KernSmith.Output.Model;
using RenderingLibrary.Graphics.Fonts;
using ToolsUtilities;

namespace Gum.ProjectServices.FontGeneration;

/// <summary>
/// Packs every font of a project into one shared KernSmith atlas (#9066). Each font keeps its own .fnt,
/// which names the shared page PNGs (FontAtlas_0.png, FontAtlas_1.png, ...), so text using several fonts
/// draws from one texture. The atlas is always rebuilt from the whole font set, sorted, so the files depend
/// only on the set; every .fnt records a stamp of that set, and an unchanged set is not rebuilt.
/// </summary>
public class SharedFontAtlasGenerator
{
    /// <summary>The name the atlas pages start with; page i is <c>FontAtlas_i.png</c>.</summary>
    public const string AtlasName = "FontAtlas";

    /// <summary>The largest page size. A full page starts another page of this size.</summary>
    public const int DefaultMaxPageSize = 4096;

    private const string ShadowVariantName = "shadow";
    private const string StampPrefix = "gum atlas=\"";

    private readonly IFontGenerationCallbacks _callbacks;
    private readonly int _maxPageSize;

    /// <summary>Creates a generator whose pages are at most <paramref name="maxPageSize"/> square.</summary>
    public SharedFontAtlasGenerator(IFontGenerationCallbacks? callbacks = null, int maxPageSize = DefaultMaxPageSize)
    {
        _callbacks = callbacks ?? new NoOpFontGenerationCallbacks();
        _maxPageSize = maxPageSize;
        KernSmithFileGenerator.EnsureRasterizerRegistered();
    }

    /// <summary>
    /// Whether the files for <paramref name="fonts"/> already exist and were built from exactly this set.
    /// </summary>
    public bool IsCurrent(IReadOnlyList<(BmfcSave Font, string FntPath)> fonts, string atlasDirectory)
    {
        string stamp = ComputeSetStamp(fonts.Select(entry => entry.Font));
        if (!File.Exists(Path.Combine(atlasDirectory, AtlasName + "_0.png")))
        {
            return false;
        }
        foreach ((BmfcSave font, string fntPath) in fonts)
        {
            if (ReadStamp(fntPath) != stamp)
            {
                return false;
            }
            if (font.HasDropshadow && !File.Exists(ShadowPath(fntPath)))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Builds the atlas from <paramref name="fonts"/> and writes its pages to <paramref name="atlasDirectory"/>
    /// and each font's .fnt (plus "-shadow.fnt" for a drop shadow font) to its path. A font that cannot be
    /// loaded is reported and left out; the response fails only when no font could be built.
    /// </summary>
    public GeneralResponse Generate(IReadOnlyList<(BmfcSave Font, string FntPath)> fonts, string atlasDirectory)
    {
        List<(BmfcSave Font, string FntPath)> sorted = fonts
            .OrderBy(entry => entry.Font.FontCacheFileName, StringComparer.Ordinal)
            .ToList();
        string stamp = ComputeSetStamp(sorted.Select(entry => entry.Font));

        IncrementalAtlas atlas = new IncrementalAtlas(_maxPageSize, _maxPageSize, AdditionOverflowPolicy.GrowThenNewPage);
        List<(BmfcSave Font, string FntPath, BmFontIncrementalSession Session)> built = new();
        List<AddedGlyph> glyphs = new();
        List<string> failures = new();

        try
        {
            foreach ((BmfcSave font, string fntPath) in sorted)
            {
                BmFontIncrementalSession session;
                GlyphAdditionResult result;
                try
                {
                    FontGeneratorOptions options = KernSmithFileGenerator.BuildOptions(font);
                    FontLoadResult fontData = LoadFont(font);
                    options.FaceIndex = fontData.FaceIndex;
                    session = BmFont.BeginIncremental(fontData.Data, options, atlas);
                    List<int> codepoints = BmfcSave.ParseCharRanges(font.Ranges).Distinct().OrderBy(codepoint => codepoint).ToList();
                    result = session.AddGlyphs(codepoints);
                }
                catch (Exception ex)
                {
                    failures.Add($"{Path.GetFileName(fntPath)}: {ex.Message}");
                    continue;
                }

                built.Add((font, fntPath, session));
                glyphs.AddRange(result.Added);
                if (result.VariantAdded.TryGetValue(ShadowVariantName, out IReadOnlyList<AddedGlyph>? shadowGlyphs))
                {
                    glyphs.AddRange(shadowGlyphs);
                }
            }

            foreach (string failure in failures)
            {
                _callbacks.OnOutput($"KernSmith shared atlas: could not add {failure}");
            }
            if (built.Count == 0)
            {
                return GeneralResponse.UnsuccessfulWith("No font could be added to the shared atlas.");
            }

            Directory.CreateDirectory(atlasDirectory);
            List<string> pageFiles = WritePages(atlas, glyphs, atlasDirectory);

            foreach ((BmfcSave font, string fntPath, BmFontIncrementalSession session) in built)
            {
                WriteFnt(fntPath, BmFontModelText.Format(session.CurrentModel, pageFiles), font.Ranges, stamp);
                if (font.HasDropshadow && session.CurrentVariantModels.TryGetValue(ShadowVariantName, out BmFontModel? shadowModel))
                {
                    WriteFnt(ShadowPath(fntPath), BmFontModelText.Format(shadowModel, pageFiles), font.Ranges, stamp);
                }
            }

            DeleteFntsFromOtherSets(atlasDirectory, stamp);

            _callbacks.OnOutput($"KernSmith: packed {built.Count} fonts into {pageFiles.Count} shared atlas page(s) " +
                $"of {atlas.PageWidth}x{atlas.PageHeight} in {atlasDirectory}");
            return GeneralResponse.SuccessfulResponse;
        }
        finally
        {
            foreach ((_, _, BmFontIncrementalSession session) in built)
            {
                session.Dispose();
            }
        }
    }

    private List<string> WritePages(IncrementalAtlas atlas, List<AddedGlyph> glyphs, string atlasDirectory)
    {
        int width = atlas.PageWidth;
        int height = atlas.PageHeight;
        int pageCount = Math.Max(1, atlas.PageCount);
        // Placed glyphs never move when the atlas grows, so every glyph is written once at its final place.
        byte[][] pages = Enumerable.Range(0, pageCount).Select(_ => new byte[width * height * 4]).ToArray();
        foreach (AddedGlyph glyph in glyphs)
        {
            byte[] page = pages[glyph.PageIndex];
            for (int row = 0; row < glyph.Height; row++)
            {
                Buffer.BlockCopy(glyph.Pixels, row * glyph.Width * 4, page, ((glyph.Y + row) * width + glyph.X) * 4, glyph.Width * 4);
            }
        }

        List<string> pageFiles = new();
        for (int i = 0; i < pageCount; i++)
        {
            string pageFile = $"{AtlasName}_{i}.png";
            string pagePath = Path.Combine(atlasDirectory, pageFile);
            _callbacks.OnIgnoreFileChange(pagePath);
            File.WriteAllBytes(pagePath, EncodePng(pages[i], width, height));
            pageFiles.Add(pageFile);
        }

        // Pages a larger earlier build left behind.
        for (int i = pageCount; File.Exists(Path.Combine(atlasDirectory, $"{AtlasName}_{i}.png")); i++)
        {
            string stalePath = Path.Combine(atlasDirectory, $"{AtlasName}_{i}.png");
            _callbacks.OnIgnoreFileChange(stalePath);
            File.Delete(stalePath);
        }

        return pageFiles;
    }

    private static byte[] EncodePng(byte[] rgba, int width, int height)
    {
        SkiaSharp.SKImageInfo info = new SkiaSharp.SKImageInfo(width, height, SkiaSharp.SKColorType.Rgba8888, SkiaSharp.SKAlphaType.Unpremul);
        using SkiaSharp.SKBitmap bitmap = new SkiaSharp.SKBitmap(info);
        System.Runtime.InteropServices.Marshal.Copy(rgba, 0, bitmap.GetPixels(), rgba.Length);
        using SkiaSharp.SKData data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private void WriteFnt(string fntPath, string text, string ranges, string stamp)
    {
        _callbacks.OnIgnoreFileChange(fntPath);
        string? directory = Path.GetDirectoryName(fntPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
        File.WriteAllText(fntPath, text, new UTF8Encoding(false));
        FontRangesStamp.Write(fntPath, ranges);
        File.AppendAllText(fntPath, StampPrefix + stamp + "\"\n", new UTF8Encoding(false));
    }

    /// <summary>
    /// Deletes every .fnt in <paramref name="atlasDirectory"/> built for an earlier set (a font no longer
    /// in the project). Its glyph rectangles point into pages that now hold other glyphs; once deleted,
    /// a lookup of that font (a font set in code) finds no file and generates it again.
    /// </summary>
    private void DeleteFntsFromOtherSets(string atlasDirectory, string stamp)
    {
        foreach (string fntPath in Directory.GetFiles(atlasDirectory, "*.fnt"))
        {
            string? recorded = ReadStamp(fntPath);
            if (recorded != null && recorded != stamp)
            {
                _callbacks.OnIgnoreFileChange(fntPath);
                File.Delete(fntPath);
            }
        }
    }

    private static string ShadowPath(string fntPath) => Path.ChangeExtension(fntPath, null) + "-shadow.fnt";

    private static string? ReadStamp(string fntPath)
    {
        if (!File.Exists(fntPath))
        {
            return null;
        }
        foreach (string line in File.ReadLines(fntPath))
        {
            if (line.StartsWith(StampPrefix, StringComparison.Ordinal) && line.EndsWith("\"", StringComparison.Ordinal))
            {
                return line.Substring(StampPrefix.Length, line.Length - StampPrefix.Length - 1);
            }
        }
        return null;
    }

    /// <summary>
    /// A hash of everything about the set that changes the atlas: each font's cache name (size, style,
    /// outline, font file), ranges, spacing and drop shadow blur, in sorted order, plus the page size.
    /// </summary>
    private string ComputeSetStamp(IEnumerable<BmfcSave> fonts)
    {
        StringBuilder key = new StringBuilder();
        key.Append(_maxPageSize.ToString(CultureInfo.InvariantCulture));
        foreach (string entry in fonts
            .Select(font => string.Join("|",
                font.FontCacheFileName,
                string.Join(",", BmfcSave.ParseCharRanges(font.Ranges).Distinct().OrderBy(codepoint => codepoint)),
                font.SpacingHorizontal.ToString(CultureInfo.InvariantCulture),
                font.SpacingVertical.ToString(CultureInfo.InvariantCulture),
                font.HasDropshadow ? font.DropshadowBlur.ToString(CultureInfo.InvariantCulture) : ""))
            .OrderBy(entry => entry, StringComparer.Ordinal))
        {
            key.Append('\n').Append(entry);
        }

        // FNV-1a, 64-bit: stable across processes, unlike string.GetHashCode.
        ulong hash = 14695981039346656037UL;
        foreach (char character in key.ToString())
        {
            hash ^= character;
            hash *= 1099511628211UL;
        }
        return hash.ToString("x16", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The font's bytes: its font file, or the installed family (the styled face when there is one,
    /// otherwise the regular face, which the rasterizer then synthesizes the style from). A family this
    /// machine lacks falls back to the platform's substitute, as the per-font KernSmith path does.
    /// </summary>
    private FontLoadResult LoadFont(BmfcSave font)
    {
        if (!string.IsNullOrEmpty(font.FontFile))
        {
            return new FontLoadResult(File.ReadAllBytes(font.FontFile), 0);
        }

        FontLoadResult? result = LoadInstalledFamily(font.FontName, font.IsBold, font.IsItalic);
        if (result == null && KernSmithFileGenerator.FindSubstituteFamily(font.FontName) is { } substitute)
        {
            _callbacks.OnOutput($"KernSmith: the font \"{font.FontName}\" is not installed on this machine; generating with \"{substitute}\" instead.");
            result = LoadInstalledFamily(substitute, font.IsBold, font.IsItalic);
        }
        return result ?? throw new FontParsingException($"Font family \"{font.FontName}\" is not installed.");
    }

    private static readonly Lazy<DefaultSystemFontProvider> SystemFonts = new(() => new DefaultSystemFontProvider());

    private static FontLoadResult? LoadInstalledFamily(string family, bool isBold, bool isItalic)
    {
        string[] styles = (isBold, isItalic) switch
        {
            (true, true) => new[] { "Bold Italic", "Bold", "Italic" },
            (true, false) => new[] { "Bold" },
            (false, true) => new[] { "Italic" },
            _ => Array.Empty<string>(),
        };
        foreach (string? style in styles.Append(null))
        {
            try
            {
                if (SystemFonts.Value.LoadFont(family, style) is { } loaded)
                {
                    return loaded;
                }
            }
            catch (FontParsingException)
            {
            }
        }
        return null;
    }

    private sealed class NoOpFontGenerationCallbacks : IFontGenerationCallbacks { }
}
