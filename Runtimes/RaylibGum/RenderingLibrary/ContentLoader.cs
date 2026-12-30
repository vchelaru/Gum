using RenderingLibrary;
using RenderingLibrary.Content;
using RenderingLibrary.Graphics;
using RaylibGum.Renderables;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ToolsUtilities;
using static Raylib_cs.Raylib;

namespace RenderingLibrary.Content;

/// <summary>
/// Raylib implementation of <see cref="IContentLoader"/>. Loads textures and fonts via Raylib and
/// caches them through <see cref="LoaderManager"/> (wrapped in disposable wrappers, since Raylib's
/// texture/font types are value types).
/// </summary>
/// <remarks>
/// Sealed on purpose: nothing here is virtual, so deriving from it gains nothing. To customize
/// loading, implement <see cref="IContentLoader"/> and delegate to an instance of this class for
/// the content names you do not handle — see the "Custom content loader" section of the file
/// loading docs.
/// </remarks>
public sealed class ContentLoader : IContentLoader
{
    // The formats the stock raylib native decodes (its config.h SUPPORT_FILEFORMAT_* defaults).
    private static readonly string[] BuiltInImageExtensions = { "png", "bmp", "gif", "qoi", "dds" };

    /// <summary>
    /// The image file extensions (lower case, without the dot) this loader decodes: the formats the
    /// stock raylib native decodes, plus the extensions the registered
    /// <see cref="LoaderManager.ImageDecoders"/> declare. A custom raylib native build can decode more.
    /// </summary>
    public static IReadOnlyCollection<string> SupportedImageExtensions =>
        BuiltInImageExtensions.Union(LoaderManager.Self.ImageDecoders.DeclaredExtensions).ToArray();

    /// <summary>
    /// The texture filter applied to sprite and font textures as they are loaded. Set from the
    /// project's <see cref="Gum.DataTypes.GumProjectSave.TextureFilter"/> during
    /// <c>GumService.Initialize</c> (issue #3199 for sprites, #3496 for fonts). Unlike the XNA-family
    /// backends, raylib has no global sampler state — filtering is a per-texture property applied at
    /// load time — so the loaded value is read here rather than in the Renderer.
    /// </summary>
    public static Raylib_cs.TextureFilter DefaultTextureFilter { get; set; } = Raylib_cs.TextureFilter.Point;

    /// <summary>
    /// Applies a texture filter to a texture. Defaults to the real <see cref="Raylib.SetTextureFilter"/>
    /// call. raylib exposes no getter for a texture's applied filter (it's a write-only GPU call), so
    /// tests substitute this to record which filter was applied to which texture instead of asserting
    /// on GPU state directly.
    /// </summary>
    internal static Action<Texture2D, Raylib_cs.TextureFilter> TextureFilterApplier { get; set; } = SetTextureFilter;

    // Test seam: sees the RGBA bytes uploaded for a decoder's image (#6829). Null in normal use.
    internal static Action<byte[]>? DecodedPixelsUploaded { get; set; }

    /// <inheritdoc/>
    /// <remarks>
    /// A <see cref="Raylib_cs.Font"/> loaded from a font file or system family name (not a .fnt) has no size to
    /// load at, so it is rasterized with an em of 24 pixels; draw it at another size and it scales. To get a font
    /// at a given size, set FontSize on a Text instead, which rasterizes at that size.
    /// </remarks>
    public T? LoadContent<T>(string contentName)
    {
        if (typeof(T) == typeof(Texture2D))
        {
            return (T)(object)LoadTexture2D(contentName);
        }
        else if(typeof(T) == typeof(Font))
        {
            return (T)LoadFont(contentName);
        }
        else
        {
            throw new NotImplementedException($"Error attempting to load {contentName} of type {typeof(T).AssemblyQualifiedName}");
        }
    }

    private object LoadFont(string contentName)
    {
        ///////////////////////////////Early Out////////////////////////////////////
        string contentNameStandardized = StandardizeCaseSensitive(contentName);

        if (LoaderManager.Self.CacheTextures)
        {
            var cached = LoaderManager.Self.GetDisposable(contentNameStandardized) as ManagedFont;
            if(cached != null)
            {
                return cached.Font;
            }
        }
        ///////////////////////////////End Early Out////////////////////////////////

        Font? font = null;

        var isFnt = contentName.ToLower().EndsWith(".fnt");
        if (isFnt)
        {
            // Every .fnt goes through Gum's parser, never Raylib.LoadFont: raylib's native loader
            // can't see the CustomGetStreamFromFile hook, can't be reported on when it fails (it
            // crashes the process on a .fnt it can't parse), and Gum merges multi-page atlases itself
            // (#5316). A .fnt that can't be loaded reports through PropertyAssignmentError and falls
            // through to an empty Font, which callers detect via BaseSize == 0.
            try
            {
                font = TryLoadBitmapFont(contentName, registerShadowSibling: true);
            }
            catch (Exception exception) when (exception is not MissingGraphicsContextException)
            {
                CustomSetPropertyOnRenderable.RaisePropertyAssignmentError(
                    $"Could not load bitmap font '{contentName}': {exception.Message}");
            }
            if (font == null)
            {
                font = default(Font);
            }
        }
        else
        {
            FontFileFace? ttfFace = ResolveTtfFontFace(contentName);
            font = ttfFace != null ? LoadTtfFont(ttfFace.Value, NativeTtfFontSize) : null;
        }

        // Every branch above assigns a value (default(Font) when nothing loads).
        Font loaded = font ?? default(Font);

        if (LoaderManager.Self.CacheTextures)
        {
            var managedFont = new ManagedFont(loaded);

            LoaderManager.Self.AddDisposable(contentNameStandardized, managedFont);
        }


        return loaded;
    }

    /// <summary>
    /// The size, in pixels of em, a font file loaded natively (not from a .fnt) by <see cref="LoadContent{T}"/> is
    /// rasterized at. A Text loads its own FontSize through the font cascade instead.
    /// </summary>
    private const int NativeTtfFontSize = 24;

    /// <summary>
    /// Loads the font file <paramref name="contentName"/> resolves to (a path, the path plus <c>.ttf</c>, or a
    /// system font family) so its em is <paramref name="fontSize"/> pixels, or returns null when no file is found.
    /// For a system family, <paramref name="isBold"/> and <paramref name="isItalic"/> pick the matching cut when the
    /// system has one, as Skia's font manager does; a font file is loaded as it is, as Skia loads it (#6620).
    /// The caller owns the font and caches it; nothing is added to <see cref="LoaderManager"/> here.
    /// </summary>
    internal static Font? TryLoadTtfFont(string contentName, int fontSize, bool isBold = false, bool isItalic = false)
    {
        FontFileFace? face = ResolveTtfFontFace(contentName, isBold, isItalic);
        return face != null ? LoadTtfFont(face.Value, fontSize) : null;
    }

    /// <summary>
    /// Finds the font face for a name the native loader accepts: an existing path, that path plus <c>.ttf</c>,
    /// or a system font family (its bold/italic cut when one is requested and found, else its regular face). A
    /// family is looked up by the family name inside each font file of the system font folders, .ttc/.otc
    /// collections included, and by file name. raylib's native loaders take a raw path, so the macOS .app
    /// Contents/Resources/ copy is resolved here (#5450).
    /// </summary>
    private static FontFileFace? ResolveTtfFontFace(string contentName, bool isBold = false, bool isItalic = false)
    {
        // A network or device path is treated as a missing font (#8909); a rooted name would also pass
        // through Path.Combine below unchanged.
        if (FileManager.IsRefusedPath(contentName))
        {
            return null;
        }
        string? path = FileManager.ResolveExistingFilePath(contentName)
            ?? FileManager.ResolveExistingFilePath(contentName + ".ttf");
        if (path != null)
        {
            return new FontFileFace(path, FontCollection.IsCollectionExtension(path) ? 0 : -1);
        }

        string[] folders = SystemFontFolders;
        if (isBold || isItalic)
        {
            foreach (string folder in folders)
            {
                FontFileFace? styledFace = SystemFontStyleFinder.Find(folder, contentName, isBold, isItalic);
                if (styledFace != null)
                {
                    return styledFace;
                }
            }
        }

        string fileName = contentName.EndsWith(".ttf") ? contentName : contentName + ".ttf";
        foreach (string folder in GetFileLookupFolders(folders))
        {
            // First check no-space since that's what Windows does.
            string noSpace = Path.Combine(folder, fileName.Replace(" ", ""));
            if (File.Exists(noSpace))
            {
                return new FontFileFace(noSpace);
            }
            string spaced = Path.Combine(folder, fileName);
            if (File.Exists(spaced))
            {
                return new FontFileFace(spaced);
            }
        }

        // The file is not named after the family (or is a collection): find it by the family name inside the files.
        foreach (string folder in folders)
        {
            FontFileFace? regularFace = SystemFontStyleFinder.Find(folder, contentName, false, false);
            if (regularFace != null)
            {
                return regularFace;
            }
        }
        return null;
    }

    /// <summary>
    /// Loads the face, or returns null when it cannot be: the file is gone or locked since it was found, the face is
    /// missing from its collection, or raylib rejects the data and hands back its own default font (which must
    /// never be cached, registered or unloaded as if it were this font).
    /// </summary>
    private static Font? LoadTtfFont(FontFileFace face, int fontSize)
    {
        Font font;
        try
        {
            if (face.FaceIndex >= 0)
            {
                byte[]? faceData = FontCollection.ExtractFace(face.Path, face.FaceIndex);
                if (faceData == null)
                {
                    return null;
                }
                font = TtfFontLoader.LoadFont(faceData, fontSize, face.Path);
            }
            else
            {
                font = TtfFontLoader.LoadFont(face.Path, fontSize);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        if (TtfFontLoader.IsRaylibDefaultFont(font))
        {
            return null;
        }
        TextureFilterApplier(font.Texture, DefaultTextureFilter);
        return font;
    }

    private static Texture2D LoadTexture2D(string fileName)
    {
        ///////////////////////////////Early Out////////////////////////////////////

        string fileNameStandardized = StandardizeCaseSensitive(fileName);
        if (LoaderManager.Self.CacheTextures)
        {
            var cached = LoaderManager.Self.GetDisposable(fileNameStandardized) as ManagedTexture;
            if (cached != null)
            {
                return cached.Texture;
            }
        }
        ///////////////////////////////End Early Out////////////////////////////////



        if (FileManager.IsUrl(fileName))
        {
            throw new NotImplementedException("Loading textures from URLs is not implemented yet.");
        }

        // Load via fileNameStandardized so a relative fileName is resolved against
        // FileManager.RelativeDirectory — the same prefix the cache lookup above used.
        // Previously this was just `fileName`, which meant callers relying on
        // RelativeDirectory (e.g. AnimationChainList.ToAnimationChainList loading per-frame
        // textures relative to the .achx's folder) silently got an empty Texture2D and
        // Sprite.Render early-returned on null Texture.
        Texture2D toReturn = LoadTextureFromFile(fileNameStandardized);

        if (LoaderManager.Self.CacheTextures)
        {
            var managedTexture = new ManagedTexture(toReturn);

            LoaderManager.Self.AddDisposable(fileNameStandardized, managedTexture);
        }

        return toReturn;
    }

    // Decodes with raylib's native, which picks its decoder from the extension. An empty image means the
    // native build leaves the format out or the data is corrupt; that throws FileNotFoundException so
    // callers' MissingFileBehavior applies (#6847), and no empty texture is ever created or cached.
    private static unsafe Image DecodeImageOrThrow(string path, byte[] fileData)
    {
        string extension = FileManager.GetExtension(path).ToLowerInvariant();
        if (fileData.Length > 0)
        {
            Image image = LoadImageFromMemory("." + extension, fileData);
            if (image.Data != null && image.Width > 0 && image.Height > 0)
            {
                return image;
            }
            UnloadImage(image);
        }

        string message = extension.Length > 0 && Array.IndexOf(BuiltInImageExtensions, extension) < 0
            ? $"Could not load '{path}': its data could not be decoded, because the stock raylib native does not decode .{extension}. " +
              $"Convert it to PNG, or add an IImageDecoder for .{extension} to LoaderManager.Self.ImageDecoders " +
              "before GumService.Initialize loads the project."
            : extension.Length == 0
                ? $"Could not load '{path}': its data could not be decoded, and without a file extension raylib cannot pick a decoder."
                : $"Could not load '{path}': its data could not be decoded as .{extension}.";
        throw new FileNotFoundException(message, path);
    }

    // Routes through FileManager.GetStreamForFile so the FileManager.CustomGetStreamFromFile hook is
    // honored on Raylib the same way it is on the MonoGame-family loader. Handing the path straight to
    // raylib's path-based LoadImage bypassed the hook entirely, so .gumpkg bundles, the GumFromZipFile
    // sample, mobile TitleContainer redirection, and any in-memory/encrypted asset store silently
    // failed on Raylib (#3033).
    //
    // A gumcli-packed texture (#6514) is already decoded: it comes back as pixels in rawTexture (with
    // an empty fileData) and skips the decoders. It is sniffed on the hook's own stream so the alpha-mode
    // warning can name the package. Raylib draws straight alpha and never bleeds the edges of loose
    // PNGs, so a premultiplied package is unpremultiplied unbled.
    private static byte[] ReadFileBytes(string fileName, out byte[]? rawTexture, out int width, out int height)
    {
        using (var stream = FileManager.GetStreamForFile(fileName))
        {
            Stream seekable = Gum.Bundle.GumRawTexture.EnsureSeekable(stream);
            rawTexture = Gum.Bundle.GumRawTexture.ReadForRuntime(seekable, fileName,
                runtimeUsesPremultipliedAlpha: false, runtimeAlphaReason: "raylib draws straight alpha",
                bleedTransparentEdges: false,
                out Gum.Bundle.GumRawTextureHeader header);
            width = header.Width;
            height = header.Height;
            if (rawTexture != null)
            {
                return Array.Empty<byte>();
            }

            using (var memoryStream = new MemoryStream())
            {
                seekable.CopyTo(memoryStream);
                return memoryStream.ToArray();
            }
        }
    }

    // Offers the bytes to the registered IImageDecoders (#6829) before raylib's native decoder, for
    // sprite textures and bitmap font pages alike (#6891). Null means none claimed the file. The result
    // is straight alpha, which is what raylib draws, so a premultiplied decode is converted back.
    private static DecodedImage? TryDecodeWithRegisteredDecoders(string fileName, byte[] fileData)
    {
        DecodedImage? decoded;
        Stream decoderStream = new MemoryStream(fileData, writable: false);
        try
        {
            decoded = LoaderManager.Self.ImageDecoders.TryDecode(fileName, ref decoderStream);
        }
        finally
        {
            decoderStream.Dispose();
        }
        if (decoded == null)
        {
            return null;
        }

        DecodedImage straight = decoded.ToStraightAlpha();
        if (!ReferenceEquals(straight, decoded))
        {
            System.Diagnostics.Trace.TraceWarning(DecodedImage.GetUnpremultipliedWarning(fileName));
        }
        return straight;
    }

    private static Texture2D LoadTextureFromFile(string fileName)
    {
        byte[] fileData = ReadFileBytes(fileName, out byte[]? rawTexture, out int rawWidth, out int rawHeight);
        // After the read, so a missing file is still reported as one.
        GraphicsContextGuard.ThrowIfNoContext($"'{fileName}'");
        if (rawTexture != null)
        {
            Texture2D rawTexture2D = UploadRgbaTexture(rawTexture, rawWidth, rawHeight);
            TextureFilterApplier(rawTexture2D, DefaultTextureFilter);
            return rawTexture2D;
        }

        DecodedImage? decoded = TryDecodeWithRegisteredDecoders(fileName, fileData);
        if (decoded != null)
        {
            DecodedPixelsUploaded?.Invoke(decoded.Rgba);
            Texture2D decodedTexture = UploadRgbaTexture(decoded.Rgba, decoded.Width, decoded.Height);
            TextureFilterApplier(decodedTexture, DefaultTextureFilter);
            return decodedTexture;
        }

        Image image = DecodeImageOrThrow(fileName, fileData);
        // LoadTextureFromImage uploads to the GPU; the CPU-side Image is no longer needed after.
        var toReturn = LoadTextureFromImage(image);
        // Apply the project's texture filter (issue #3199). raylib defaults new textures to point
        // filtering, so this only changes behavior when the project requested linear/bilinear.
        TextureFilterApplier(toReturn, DefaultTextureFilter);
        UnloadImage(image);
        return toReturn;
    }

    // Loads an AngelCode bitmap font (.fnt plus its .png pages) through Gum's own parser. Returns
    // null when nothing can supply the .fnt, letting the caller fall back to default(Font) (#3037);
    // throws when the .fnt is found but can't be parsed or a page can't be read.
    private static Font? TryLoadBitmapFont(string fntPath, bool registerShadowSibling)
    {
        if (!TryReadFntText(fntPath, out string fntText, out string pageDirectory))
        {
            return null;
        }
        GraphicsContextGuard.ThrowIfNoContext($"'{fntPath}'");

        Font font = BuildBitmapFont(fntText, pageDirectory);
        if (registerShadowSibling)
        {
            // #5253: a bundled dropshadow font ships its "-shadow.fnt" sibling in the same bundle.
            RegisterShadowSiblingIfPresent(fntPath, font.Texture.Id);
        }
        return font;
    }

    // Reads a .fnt's text, and reports the directory its page names are relative to. The
    // CustomGetStreamFromFile hook wins over a loose file at the same path, as it does for every
    // other content load, so a loaded bundle overrides stale loose copies (#5299). A loose file is
    // read from its resolved path, which may be the macOS .app Contents/Resources/ copy (#5450), so
    // its pages are looked up beside that copy. FileManager's other fallbacks get a last try.
    private static bool TryReadFntText(string fntPath, out string fntText, out string pageDirectory)
    {
        string? hookedText = TryReadTextFromStreamHook(fntPath);
        if (hookedText != null)
        {
            fntText = hookedText;
            pageDirectory = FileManager.GetDirectory(fntPath);
            return true;
        }

        string? diskPath = FileManager.ResolveExistingFilePath(fntPath);
        if (diskPath != null)
        {
            fntText = File.ReadAllText(diskPath);
            pageDirectory = FileManager.GetDirectory(diskPath);
            return true;
        }

        try
        {
            fntText = FileManager.FromFileText(fntPath);
            pageDirectory = FileManager.GetDirectory(fntPath);
            return true;
        }
        catch
        {
            // No hook, or neither the hook nor disk can supply this .fnt.
            fntText = string.Empty;
            pageDirectory = string.Empty;
            return false;
        }
    }

    // The path is normalized the same way GetStreamForFile normalizes it before calling the hook.
    private static string? TryReadTextFromStreamHook(string path)
    {
        Func<string, Stream>? hook = FileManager.CustomGetStreamFromFile;
        if (hook == null)
        {
            return null;
        }

        string hookPath = FileManager.IsUrl(path)
            ? path
            : FileManager.Standardize(path, preserveCase: true, makeAbsolute: true);
        try
        {
            using Stream? stream = hook(hookPath);
            if (stream == null)
            {
                return null;
            }
            using StreamReader reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    // Parses fntText and loads its page(s) through the hooked texture path. A multi-page font's pages
    // are merged into one stacked texture, because a raylib Font holds a single atlas texture, and
    // every glyph's atlas Y is shifted by its page's offset. Does not probe for a shadow sibling, so
    // loading the sibling itself through here cannot recurse.
    private static Font BuildBitmapFont(string fntText, string pageDirectory)
    {
        ParsedFontFile parsedFontFile = new ParsedFontFile(fntText);

        string[] pageFileNames = parsedFontFile.GetPagesAsArrayOfStrings;
        if (pageFileNames.Length == 0)
        {
            throw new InvalidOperationException("Font file did not list any pages");
        }

        // Checked before any texture is uploaded so a bad glyph can't leak the atlas.
        foreach (FontFileCharLine charLine in parsedFontFile.Chars)
        {
            if (charLine.Page < 0 || charLine.Page >= pageFileNames.Length)
            {
                throw new InvalidOperationException(
                    $"Character {charLine.Id} is on page {charLine.Page}, but the font lists {pageFileNames.Length} page(s)");
            }
        }

        // The page paths are relative to the .fnt; load them through the already-hooked texture path
        // so they resolve from the same bundle/stream as the .fnt.
        if (pageFileNames.Length == 1)
        {
            Texture2D pageTexture = LoadTextureFromFile(pageDirectory + pageFileNames[0]);
            Font font = BuildFont(parsedFontFile, pageTexture);
            if (parsedFontFile.Info?.Outline > 0)
            {
                byte[] pixels = ReadRgba(LoadImageFromTexture(pageTexture));
                RaylibFontOutlineRegistry.SetIsOutlineMask(pageTexture.Id,
                    parsedFontFile.IsOutlineMask(0, pixels, pageTexture.Width, pageTexture.Height));
            }
            return font;
        }

        int[] pageWidths = new int[pageFileNames.Length];
        int[] pageHeights = new int[pageFileNames.Length];
        byte[][] pagePixels = new byte[pageFileNames.Length][];
        for (int i = 0; i < pageFileNames.Length; i++)
        {
            pagePixels[i] = LoadPageRgba(pageDirectory + pageFileNames[i], out pageWidths[i], out pageHeights[i]);
        }

        BitmapFontAtlasMerger.Layout layout = BitmapFontAtlasMerger.ComputeLayout(pageWidths, pageHeights);
        byte[] atlasPixels = BitmapFontAtlasMerger.MergeRgba(pagePixels, pageWidths, pageHeights, layout);
        Texture2D atlasTexture = UploadRgbaTexture(atlasPixels, layout.Width, layout.Height);
        Font mergedFont = BuildFont(parsedFontFile, atlasTexture, layout.PageYOffsets);
        bool isOutlineMask = parsedFontFile.Info?.Outline > 0;
        for (int i = 0; i < pagePixels.Length && isOutlineMask; i++)
        {
            isOutlineMask = parsedFontFile.IsOutlineMask(i, pagePixels[i], pageWidths[i], pageHeights[i]);
        }
        RaylibFontOutlineRegistry.SetIsOutlineMask(atlasTexture.Id, isOutlineMask);
        return mergedFont;
    }

    // Reads an image through the same hook and decoder path as LoadTextureFromFile and returns its
    // pixels as RGBA, whatever the file's own format was.
    private static byte[] LoadPageRgba(string pagePath, out int width, out int height)
    {
        // A gumcli-packed font page (#6514), converted the same way as LoadTextureFromFile.
        byte[] fileData = ReadFileBytes(pagePath, out byte[]? rawTexture, out width, out height);
        if (rawTexture != null)
        {
            return rawTexture;
        }

        DecodedImage? decoded = TryDecodeWithRegisteredDecoders(pagePath, fileData);
        if (decoded != null)
        {
            width = decoded.Width;
            height = decoded.Height;
            return decoded.Rgba;
        }

        Image image = DecodeImageOrThrow(pagePath, fileData);
        width = image.Width;
        height = image.Height;
        return ReadRgba(image);
    }

    // Unloads the image.
    private static unsafe byte[] ReadRgba(Image image)
    {
        try
        {
            Raylib.ImageFormat(ref image, Raylib_cs.PixelFormat.UncompressedR8G8B8A8);
            byte[] pixels = new byte[image.Width * image.Height * BitmapFontAtlasMerger.BytesPerPixel];
            System.Runtime.InteropServices.Marshal.Copy((IntPtr)image.Data, pixels, 0, pixels.Length);
            return pixels;
        }
        finally
        {
            UnloadImage(image);
        }
    }

    // Uploads width * height RGBA texels.
    private static unsafe Texture2D UploadRgbaTexture(byte[] pixels, int width, int height)
    {
        fixed (byte* pixelPointer = pixels)
        {
            Image image = new Image
            {
                Data = pixelPointer,
                Width = width,
                Height = height,
                Mipmaps = 1,
                Format = Raylib_cs.PixelFormat.UncompressedR8G8B8A8,
            };
            // LoadTextureFromImage copies the pixels to the GPU, so the pinned pointer only needs to
            // stay valid for this call.
            return LoadTextureFromImage(image);
        }
    }

    // Entry point for in-memory font creators in other assemblies (e.g. KernSmith.RaylibGum):
    // parse the .fnt text and assemble a raylib Font around the supplied atlas texture. Exposed
    // (instead of BuildFont) so callers only pass text. See InternalsVisibleTo in
    // Properties/AssemblyInfo.cs.
    // pageYOffsets, when supplied, shifts each glyph's atlas Y by its source page's offset. This
    // lets a single-texture consumer (KernSmith.RaylibGum) merge KernSmith's multiple atlas pages
    // into one stacked texture and still map every glyph correctly — raylib's Font holds one texture.
    internal static Font BuildFontFromFntText(string fntText, Texture2D pageTexture, int[]? pageYOffsets = null)
    {
        return BuildFont(new ParsedFontFile(fntText), pageTexture, pageYOffsets);
    }

    // Assembles a raylib Font from a parsed .fnt and its already-loaded atlas page. The Recs and
    // Glyphs arrays are handed to raylib, which frees them in UnloadFont (called by
    // ManagedFont.Dispose) — so they MUST be allocated with raylib's own allocator (MemAlloc).
    private static unsafe Font BuildFont(ParsedFontFile parsedFontFile, Texture2D pageTexture, int[]? pageYOffsets = null)
    {
        // ParsedFontFile's constructor already throws when either line is missing; checked here,
        // before MemAlloc, so a violation can't leak the native arrays.
        FontFileInfoLine info = parsedFontFile.Info
            ?? throw new InvalidOperationException("Font file did not have an info tag");
        FontFileCommonLine common = parsedFontFile.Common
            ?? throw new InvalidOperationException("Font file did not have a common tag");

        int glyphCount = parsedFontFile.Chars.Count;

        Rectangle* recs = (Rectangle*)MemAlloc((uint)(glyphCount * sizeof(Rectangle)));
        GlyphInfo* glyphs = (GlyphInfo*)MemAlloc((uint)(glyphCount * sizeof(GlyphInfo)));

        for (int i = 0; i < glyphCount; i++)
        {
            FontFileCharLine charLine = parsedFontFile.Chars[i];
            int recY = charLine.Y + (pageYOffsets != null ? pageYOffsets[charLine.Page] : 0);
            recs[i] = new Rectangle(charLine.X, recY, charLine.Width, charLine.Height);
            // Image is left default — raylib's DrawTextPro renders glyphs from Recs + the atlas
            // Texture, not from per-glyph Images.
            glyphs[i] = new GlyphInfo
            {
                Value = charLine.Id,
                OffsetX = charLine.XOffset,
                OffsetY = charLine.YOffset,
                AdvanceX = charLine.XAdvance,
            };
        }

        Font font = new Font
        {
            BaseSize = info.Size,
            GlyphCount = glyphCount,
            GlyphPadding = 0,
            Texture = pageTexture,
            Recs = recs,
            Glyphs = glyphs,
        };

        // raylib's Font has no lineHeight/base field, so record the .fnt's values keyed by the atlas
        // texture id. The Text renderable uses these for line height and descender so raylib matches
        // the MonoGame BitmapFont; without it, line height collapses to BaseSize (no descender region).
        RaylibFontMetricsRegistry.Register(pageTexture, info.Size, common.LineHeight, common.Base);
        // raylib reuses the id of an unloaded texture; the callers that know the atlas set it again.
        RaylibFontOutlineRegistry.SetIsOutlineMask(pageTexture.Id, false);

        // Apply the project's texture filter (#3496) once, here, since every bitmap-font
        // construction path (BuildBitmapFont, KernSmith's BuildFontFromFntText)
        // funnels through BuildFont. Bitmap font atlases pack glyphs edge-to-edge with little/no
        // padding, so Linear filtering can bleed adjacent glyphs' pixels at the seams — an inherent
        // tradeoff of the project's chosen filter, already present identically on MonoGame.
        TextureFilterApplier(pageTexture, DefaultTextureFilter);

        return font;
    }

    // #4057: loads the "-shadow.fnt" sibling next to primaryFntPath (if present) and records it in
    // RaylibFontShadowRegistry against the primary's texture id. Absent for the vast majority of
    // fonts (no dropshadow requested), in which case this is a no-op - the Text renderable's
    // shadow-registry lookup simply finds nothing and draws no shadow pass. Resolved the same way as
    // the primary (#5253). The shadow always gets its own page texture, because
    // ManagedFont.Dispose unloads both fonts' textures.
    private static void RegisterShadowSiblingIfPresent(string primaryFntPath, uint primaryTextureId)
    {
        const string fntExtension = ".fnt";
        if (!primaryFntPath.EndsWith(fntExtension, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        string shadowFntPath = primaryFntPath.Substring(0, primaryFntPath.Length - fntExtension.Length)
            + "-shadow" + fntExtension;

        Font? shadowFont = null;
        try
        {
            // Same order as the primary: the hook, then a loose file, then FileManager's other
            // disk fallbacks (#5299).
            shadowFont = TryLoadBitmapFont(shadowFntPath, registerShadowSibling: false);
        }
        catch (Exception exception)
        {
            // The shadow is optional: a broken sibling costs the shadow, not the primary font.
            Console.Error.WriteLine($"Could not load dropshadow font '{shadowFntPath}': {exception.Message}");
        }

        if (shadowFont != null)
        {
            RaylibFontShadowRegistry.Register(primaryTextureId, shadowFont.Value);
        }
    }

    public static string StandardizeCaseSensitive(string fileName)
    {
        const bool preserveCase = true;

        string fileNameStandardized = FileManager.Standardize(fileName, preserveCase, false);

        if (FileManager.IsRelative(fileNameStandardized) && FileManager.IsUrl(fileName) == false)
        {
            fileNameStandardized = FileManager.RelativeDirectory + fileNameStandardized;

            fileNameStandardized = FileManager.RemoveDotDotSlash(fileNameStandardized);
        }

        return fileNameStandardized;
    }

    /// <summary>
    /// Replaces the system font folders a family name is looked up in. Tests point it at a folder of known fonts.
    /// </summary>
    internal static string? SystemFontDirectoryOverride { get; set; }

    private static string[] SystemFontFolders => SystemFontDirectoryOverride != null
        ? new[] { SystemFontDirectoryOverride }
        : GetSystemFontFolders(OperatingSystem.IsWindows(), OperatingSystem.IsLinux(), OperatingSystem.IsMacOS(),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));

    /// <summary>
    /// The folders (each searched recursively) a platform keeps its fonts in: the system folders and the current
    /// user's. macOS keeps Arial and other common faces under <c>Supplemental</c>, Linux splits fonts into per-family
    /// folders under <c>/usr/share/fonts</c>.
    /// </summary>
    internal static string[] GetSystemFontFolders(bool isWindows, bool isLinux, bool isMacOS, string userProfile)
    {
        if (isWindows)
        {
            return new[] { "C:/Windows/Fonts" };
        }
        if (isLinux)
        {
            return new[]
            {
                "/usr/share/fonts", "/usr/local/share/fonts",
                Path.Combine(userProfile, ".local/share/fonts"), Path.Combine(userProfile, ".fonts"),
            };
        }
        if (isMacOS)
        {
            return new[]
            {
                "/System/Library/Fonts", "/Library/Fonts", Path.Combine(userProfile, "Library/Fonts"),
            };
        }
        return Array.Empty<string>();
    }

    /// <summary>
    /// The folders a font file named after its family is looked up in directly: the font folders, plus the
    /// subfolders fonts are conventionally named after their family in (<c>truetype</c>, <c>Supplemental</c>).
    /// </summary>
    private static IEnumerable<string> GetFileLookupFolders(string[] folders)
    {
        foreach (string folder in folders)
        {
            yield return folder;
            yield return Path.Combine(folder, "truetype");
            yield return Path.Combine(folder, "Supplemental");
        }
    }

    /// <inheritdoc/>
    public T? TryLoadContent<T>(string contentName)
    {
        if (typeof(T) == typeof(Texture2D))
        {
            // Same hook-honoring path as LoadContent, but "Try" swallows load failures and returns
            // default rather than propagating the IOException GetStreamForFile throws when missing.
            try
            {
                string fileNameStandardized = StandardizeCaseSensitive(contentName);
                return (T)(object)LoadTextureFromFile(fileNameStandardized);
            }
            catch (Exception exception) when (exception is not MissingGraphicsContextException)
            {
                return default(T);
            }
        }
        else
        {
            return default(T);
        }
    }
}
