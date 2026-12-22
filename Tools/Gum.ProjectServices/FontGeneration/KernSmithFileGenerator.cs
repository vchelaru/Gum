using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using KernSmith;
using KernSmith.Output;
using KernSmith.Rasterizer;
using KernSmith.Rasterizers.FreeType;
using RenderingLibrary.Graphics.Fonts;
using ToolsUtilities;

namespace Gum.ProjectServices.FontGeneration;

/// <summary>
/// Generates bitmap font files using the KernSmith library.
/// Cross-platform: does not require Windows or any external executable.
/// </summary>
public class KernSmithFileGenerator : IFontFileGenerator
{
    private static bool _rasterizerRegistered;
    private readonly IFontGenerationCallbacks _callbacks;

    /// <summary>
    /// Initializes a new instance of <see cref="KernSmithFileGenerator"/>.
    /// </summary>
    /// <param name="callbacks">
    /// Optional callbacks for output logging. When <c>null</c>, all feedback is suppressed.
    /// </param>
    public KernSmithFileGenerator(IFontGenerationCallbacks? callbacks = null)
    {
        _callbacks = callbacks ?? new NoOpFontGenerationCallbacks();
        EnsureRasterizerRegistered();
    }

    /// <summary>
    /// KernSmith sizes its own atlas via <see cref="FontGeneratorOptions.AutofitTexture"/>, so the
    /// caller's <c>OutputWidth</c>/<c>OutputHeight</c> heuristic (built for bmfont.exe, which can't
    /// autofit) is unnecessary here.
    /// </summary>
    public bool RequiresSizeEstimation => false;

    internal static void EnsureRasterizerRegistered()
    {
        if (_rasterizerRegistered)
        {
            return;
        }
        if (!RasterizerFactory.IsRegistered(RasterizerBackend.FreeType))
        {
            RasterizerFactory.Register(RasterizerBackend.FreeType, () => new FreeTypeRasterizer());
        }
        _rasterizerRegistered = true;
    }

    /// <inheritdoc/>
    public async Task<GeneralResponse> GenerateFont(BmfcSave bmfcSave, string outputFntPath, bool createTask)
    {
        if (createTask)
        {
            return await Task.Run(() => GenerateFontCore(bmfcSave, outputFntPath));
        }

        return GenerateFontCore(bmfcSave, outputFntPath);
    }

    private GeneralResponse GenerateFontCore(BmfcSave bmfcSave, string outputFntPath)
    {
        GeneralResponse response = new GeneralResponse();

        try
        {
            var stopwatch = Stopwatch.StartNew();

            BmFontResult result = GenerateInMemory(bmfcSave);

            // ToFile expects a base path WITHOUT the .fnt extension.
            string basePath = Path.ChangeExtension(outputFntPath, null);
            WriteResult(result, basePath);

            stopwatch.Stop();

            if (File.Exists(outputFntPath))
            {
                response.Succeeded = true;
                response.Message = string.Empty;
                _callbacks.OnOutput($"KernSmith ({stopwatch.ElapsedMilliseconds}ms) : generated \"{bmfcSave.FontName}\" size {bmfcSave.FontSize} -> {outputFntPath} ");
            }
            else
            {
                response.Succeeded = false;
                response.Message = "KernSmith completed but the expected .fnt file was not found on disk.";
            }
        }
        catch (Exception ex)
        {
            response.Succeeded = false;
            response.Message = $"KernSmith font generation failed: {ex.Message}";
            _callbacks.OnOutput($"KernSmith error: {ex.Message}");
        }

        return response;
    }

    /// <summary>
    /// Rasterizes <paramref name="bmfcSave"/> as <see cref="GenerateFont"/> does, without writing a file. Safe to
    /// call from several threads at once.
    /// </summary>
    /// <param name="bmfcSave">The font to make.</param>
    /// <param name="maxPageSize">The largest atlas page, in pixels a side. A font that needs more gets more pages.</param>
    public BmFontResult GenerateInMemory(BmfcSave bmfcSave, int maxPageSize = MaxAtlasDimension)
    {
        FontGeneratorOptions options = BuildOptions(bmfcSave);
        options.MaxTextureSize = maxPageSize;
        return string.IsNullOrEmpty(bmfcSave.FontFile)
            ? GenerateFromSystemFont(bmfcSave.FontName, options)
            : BmFont.Generate(bmfcSave.FontFile, options);
    }

    private const string StagingName = "kernsmith_staging";

    /// <summary>
    /// Writes the result's .fnt and atlas page(s) at <paramref name="basePath"/> (no extension).
    /// KernSmith's <c>ToFile</c> names the atlas PNG with <c>Path.GetFileNameWithoutExtension</c> of the
    /// base path, so a name with dots (a font file such as Pixel12x10-v1.1.0.ttf bakes
    /// "Font16Pixel12x10-v1.1.0_ttf_noSmooth") loses everything after its last dot and every variant
    /// of that font writes the same PNG. A dotted name is therefore written under a dot-free staging
    /// name and moved into place, with the page names in the text files pointed at the final name.
    /// </summary>
    private static void WriteResult(BmFontResult result, string basePath)
    {
        string fileName = Path.GetFileName(basePath);
        if (Path.GetFileNameWithoutExtension(basePath) == fileName)
        {
            result.ToFile(basePath);
            return;
        }

        string stagingDirectory = Path.Combine(Path.GetTempPath(), "GumKernSmith_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stagingDirectory);
        try
        {
            string stagingBase = Path.Combine(stagingDirectory, StagingName);
            result.ToFile(stagingBase);

            string? targetDirectory = Path.GetDirectoryName(basePath);
            if (!string.IsNullOrEmpty(targetDirectory))
            {
                Directory.CreateDirectory(targetDirectory);
            }

            foreach (string stagedFile in Directory.GetFiles(stagingDirectory))
            {
                string stagedName = Path.GetFileName(stagedFile);
                string targetFile = Path.Combine(targetDirectory ?? string.Empty, fileName + stagedName.Substring(StagingName.Length));
                string extension = Path.GetExtension(stagedFile);

                if (extension == ".fnt" || extension == ".bmfc")
                {
                    string text = File.ReadAllText(stagedFile)
                        .Replace($"file=\"{StagingName}_", $"file=\"{fileName}_")
                        .Replace(stagingBase, basePath);
                    File.WriteAllText(targetFile, text, new System.Text.UTF8Encoding(false));
                }
                else
                {
                    File.Move(stagedFile, targetFile, overwrite: true);
                }
            }
        }
        finally
        {
            Directory.Delete(stagingDirectory, recursive: true);
        }
    }

    /// <summary>
    /// Rasterizes an installed font by family name. A project authored on another OS may name a
    /// font this machine does not have (Linux has no Arial); then the platform's substitute for
    /// that family (fontconfig's on Linux, the default family elsewhere) is rasterized instead, and
    /// the output says so, rather than the project losing its text.
    /// </summary>
    private BmFontResult GenerateFromSystemFont(string fontName, FontGeneratorOptions options)
    {
        try
        {
            return BmFont.GenerateFromSystem(fontName, options);
        }
        catch (FontParsingException) when (FindSubstituteFamily(fontName) is { } substitute)
        {
            _callbacks.OnOutput($"KernSmith: the font \"{fontName}\" is not installed on this machine; generating with \"{substitute}\" instead.");
            return BmFont.GenerateFromSystem(substitute, options);
        }
    }

    internal static string? FindSubstituteFamily(string fontName)
    {
        // fontconfig (Linux) answers with its substitute for the family; other platforms answer
        // null for an unknown family, so the platform's default face stands in there.
        using SkiaSharp.SKTypeface? match = SkiaSharp.SKFontManager.Default.MatchFamily(fontName) ?? SkiaSharp.SKTypeface.Default;
        string? family = match?.FamilyName;
        return string.IsNullOrEmpty(family) || string.Equals(family, fontName, StringComparison.OrdinalIgnoreCase) ? null : family;
    }

    /// <summary>
    /// Largest atlas dimension KernSmith is allowed to grow to via <see cref="FontGeneratorOptions.AutofitTexture"/>,
    /// matching the largest size in <see cref="HeadlessFontGenerationService"/>'s bmfont.exe binary-search table.
    /// </summary>
    private const int MaxAtlasDimension = 8192;

    internal static FontGeneratorOptions BuildOptions(BmfcSave bmfcSave)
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
        // KernSmith picks the smallest atlas that fits everything on one page (capped by
        // MaxTextureWidth/Height below) instead of relying on Gum's own bmfont.exe-oriented size
        // guess, which doesn't account for dropshadow inflation and can undersize the atlas.
        options.AutofitTexture = true;
        options.MaxTextureWidth = MaxAtlasDimension;
        options.MaxTextureHeight = MaxAtlasDimension;

        // Drop shadow renders as a two-pass draw at runtime (issue #4001): a ShadowSilhouette atlas
        // variant, packed into the same shared PNG as the primary, is drawn offset + tinted under
        // each glyph. Nothing about the shadow is baked into the primary anymore -- baking is what
        // caused the runtime text-color modulate to re-tint the shadow. KernSmith forbids a custom
        // ChannelConfig alongside Variants, so the primary keeps the default glyph-coverage layout
        // when dropshadow is on.
        if (!bmfcSave.HasDropshadow)
        {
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

        List<int> codepoints = BmfcSave.ParseCharRanges(bmfcSave.Ranges);
        options.Characters = CharacterSet.FromChars(codepoints);

        if (bmfcSave.HasDropshadow)
        {
            // Offset and color are applied by the runtime at draw time; the silhouette bakes only
            // its blurred coverage shape, so BlurRadius is the sole shadow parameter that affects
            // the atlas.
            options.Variants = new[]
            {
                new AtlasVariant("shadow", AtlasVariantKind.ShadowSilhouette,
                    BlurRadius: (int)MathF.Round(bmfcSave.DropshadowBlur)),
            };
        }

        return options;
    }

    /// <summary>
    /// Default no-op implementation used when no callbacks are supplied.
    /// </summary>
    private sealed class NoOpFontGenerationCallbacks : IFontGenerationCallbacks { }
}
