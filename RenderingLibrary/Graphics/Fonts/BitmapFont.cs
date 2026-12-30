using Gum.Graphics;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics.Fonts;
using RenderingLibrary.Math;
using RenderingLibrary.Math.Geometry;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Xml.Serialization;
using ToolsUtilities;
using BlendState = Gum.BlendState;
using Color = System.Drawing.Color;
using MathHelper = ToolsUtilitiesStandard.Helpers.MathHelper;
using Point = System.Drawing.Point;
using Rectangle = System.Drawing.Rectangle;
using Vector2 = System.Numerics.Vector2;

namespace RenderingLibrary.Graphics;


internal struct LetterRenderInfo
{
    public Rectangle SourceRectangle;
    public FloatRectangle DestinationRectangle;
    public Vector2 FinalPosition;
    public int PageIndex;
    /// <summary>Whether the letter comes from the text's own font although others come from a glyph font.</summary>
    public bool IsFromTextFont;
}

/// <summary>
/// The letters of an outlined text, held back until all of its outlines are drawn (#10040).
/// </summary>
internal sealed class OutlinedLetterQueue
{
    private struct Letter
    {
        public Texture2D Texture;
        public Vector2 Position;
        public Rectangle SourceRectangle;
        public Color Color;
        public float Rotation;
        public Vector2 Scale;
    }

    // Letters of outlined fonts, and letters of the other fonts a text's inline tags use.
    private readonly List<Letter> _outlinedLetters = new List<Letter>();
    private readonly List<Letter> _plainLetters = new List<Letter>();

    public bool HasPlainLetters => _plainLetters.Count > 0;

    public void Clear()
    {
        _outlinedLetters.Clear();
        _plainLetters.Clear();
    }

    /// <summary>
    /// Draws the letter's outline now and holds the letter back when <paramref name="isOutlineMask"/>, and holds the
    /// whole glyph back otherwise. The outline is the glyph in black. The letter is the glyph again with a vertex alpha
    /// of 0, which <c>AlphaBlend</c> adds without covering anything.
    /// </summary>
    public void Add(SpriteRenderer spriteRenderer, object objectRequestingChange, Texture2D texture, Vector2 position,
        Rectangle sourceRectangle, Color color, float rotation, Vector2 scale, bool isOutlineMask, bool isColorPremultiplied)
    {
        Letter letter = new Letter
        {
            Texture = texture,
            Position = position,
            SourceRectangle = sourceRectangle,
            Color = color,
            Rotation = rotation,
            Scale = scale,
        };
        if (!isOutlineMask)
        {
            _plainLetters.Add(letter);
            return;
        }

        letter.Color = Color.FromArgb(color.A, 0, 0, 0);
        Draw(spriteRenderer, objectRequestingChange, letter);
        int multiplier = isColorPremultiplied ? 255 : color.A;
        letter.Color = Color.FromArgb(0,
            (color.R * multiplier + 127) / 255,
            (color.G * multiplier + 127) / 255,
            (color.B * multiplier + 127) / 255);
        _outlinedLetters.Add(letter);
    }

    public void DrawOutlinedLetters(SpriteRenderer spriteRenderer, object objectRequestingChange) =>
        DrawAll(_outlinedLetters, spriteRenderer, objectRequestingChange);

    public void DrawPlainLetters(SpriteRenderer spriteRenderer, object objectRequestingChange) =>
        DrawAll(_plainLetters, spriteRenderer, objectRequestingChange);

    private static void DrawAll(List<Letter> letters, SpriteRenderer spriteRenderer, object objectRequestingChange)
    {
        for (int i = 0; i < letters.Count; i++)
        {
            Draw(spriteRenderer, objectRequestingChange, letters[i]);
        }
        letters.Clear();
    }

    private static void Draw(SpriteRenderer spriteRenderer, object objectRequestingChange, in Letter letter) =>
        spriteRenderer.Draw(letter.Texture, letter.Position, letter.SourceRectangle, letter.Color, letter.Rotation,
            Vector2.Zero, letter.Scale, SpriteEffects.None, 0, objectRequestingChange,
            dimensionSnapping: DimensionSnapping.DimensionSnapping);
}

/// <summary>
/// Represents a bitmap font loaded from a BMFont-format .fnt file. Handles character layout,
/// measurement, and rendering of text using one or more texture pages containing the glyph atlas.
/// </summary>
public class BitmapFont : IDisposable
{
    #region Fields

    // A page is null for a font built without textures (headless tests, no graphics device).
    internal Texture2D?[] mTextures;

    BitmapCharacterInfo[] mCharacterInfo;

    // The space character's info, used as the fallback for any out-of-range lookup.
    // Cached directly instead of re-indexing mCharacterInfo[' '], since that index can
    // itself be out of range for a font whose character table is smaller than 33 entries.
    private BitmapCharacterInfo _defaultCharacterInfo;

    // What a character the font doesn't have draws and measures as (issue #6818): the font's '?'
    // glyph, or the space when the font has no '?' either. Control characters stay blank.
    private BitmapCharacterInfo _missingCharacterInfo;

    // Codepoints this font actually has real glyph data for (issue #4542) -- distinct from
    // mCharacterInfo's array bounds, since every slot in that array is pre-filled with the space
    // glyph as a rendering fallback (GetCharacterInfo), giving no way to tell "really has this
    // character" from "silently falling back to space". Tab/newline are synthesized structural
    // whitespace (SetFontPattern), never their own <char> entry, but are always usable regardless
    // of font content, so they're tracked as present too.
    private readonly HashSet<int> mKnownCharacterIds = new();

    int mLineHeightInPixels;

    // Null for a font built in memory (no .fnt file).
    internal string? mFontFile;
    // An entry is null when its page texture is null (in-memory fonts built without a texture).
    internal string?[] mTextureNames = new string?[1];

    int mOutlineThickness;

    private ParsedFontFile _ParsedFontFile;

    // True for fonts built from in-memory textures that are exclusive to this BitmapFont. The string-path
    // constructors resolve textures through LoaderManager's shared cache, and a font packed into a shared
    // atlas passes ownsTextures: false; neither has its textures disposed here.
    private readonly bool _ownsTextures;

    /// <summary>
    /// True once <see cref="Dispose"/> has run. A disposed font's owned textures (if any) have been
    /// released and it must not be used again.
    /// </summary>
    public bool IsDisposed { get; private set; }

    /// <summary>Called once by <see cref="Dispose"/>, for a creator that frees textures several fonts share.</summary>
    internal Action? Disposed { get; set; }
    #endregion

    #region Properties

    /// <summary>
    /// The first texture page of this font, or null if no pages exist.
    /// Setting this replaces the first texture page and updates <see cref="TextureName"/>.
    /// </summary>
    public Texture2D? Texture
    {
        get { return mTextures.Length > 0 ? mTextures[0] : null; }
        set
        {
            mTextures[0] = value;

            mTextureNames[0] = value?.Name;
        }
    }

    /// <summary>
    /// All texture pages for this font. Multi-page fonts use separate textures for different glyph ranges.
    /// </summary>
    public Texture2D?[] Textures => mTextures;

    /// <summary>
    /// The standardized path to the .fnt file that defines this font.
    /// </summary>
    public string? FontFile => mFontFile;

    /// <summary>
    /// The name or path of the first texture page.
    /// </summary>
    public string? TextureName => mTextureNames[0]; 

    /// <summary>
    /// The number of pixels from the top of the line to the bottom of the line, including ascenders and descenders.
    /// </summary>
    public int LineHeightInPixels => mLineHeightInPixels; 

    /// <summary>
    /// The number of pixels from the top of the line to the baseline.
    /// </summary>
    public int BaselineY
    {
        get; set;
    }

    /// <summary>
    /// The number of pixels from the baseline to the bottom of the line.
    /// </summary>
    public int DescenderHeight => LineHeightInPixels - BaselineY;

    /// <summary>
    /// An array holding information about each character in the font.
    /// </summary>
    public BitmapCharacterInfo[] Characters => mCharacterInfo;

    /// <summary>
    /// Optional companion font holding the drop-shadow silhouette glyphs (issue #4001). When set,
    /// <see cref="Text"/> draws these offset and tinted underneath the primary glyphs. Loaded from
    /// the "-shadow.fnt" sibling next to this font's .fnt (or attached by an in-memory font creator),
    /// and shares this font's atlas page(s), so no extra texture is loaded.
    /// </summary>
    public BitmapFont? ShadowFont { get; set; }

    private bool? _isOutlineMask;

    /// <summary>
    /// Whether every glyph is a white letter over a black outline: color only where the texture is opaque. Only such
    /// glyphs can be split into an outline and a letter (#10040). An atlas recolored by hand is not one. Read from the
    /// texture on first use, unless <see cref="SetOutlineIsBlack"/> was called.
    /// </summary>
    internal bool IsOutlineMask => _isOutlineMask ??= mOutlineThickness > 0 && ReadIsOutlineMask();

    /// <summary>
    /// For a font creator whose outlines are always black, so a shared atlas is not read back for every font.
    /// </summary>
    internal void SetOutlineIsBlack() => _isOutlineMask = mOutlineThickness > 0;

    private bool ReadIsOutlineMask()
    {
        Microsoft.Xna.Framework.Color[]?[] pages = new Microsoft.Xna.Framework.Color[]?[mTextures.Length];
        for (int i = 0; i < mTextures.Length; i++)
        {
            Texture2D? texture = mTextures[i];
            if (texture == null || texture.IsDisposed || texture.Format != SurfaceFormat.Color)
            {
                return false;
            }
            Microsoft.Xna.Framework.Color[] pixels = new Microsoft.Xna.Framework.Color[texture.Width * texture.Height];
            texture.GetData(pixels);
            pages[i] = pixels;
        }

        // Only the font's own glyphs count: its page can hold a shadow's or another font's.
        foreach (FontFileCharLine glyph in _ParsedFontFile.Chars)
        {
            Microsoft.Xna.Framework.Color[] pixels = pages[glyph.Page]!;
            int pageWidth = mTextures[glyph.Page]!.Width;
            if (glyph.X + glyph.Width > pageWidth || glyph.Y + glyph.Height > mTextures[glyph.Page]!.Height)
            {
                // The placeholder of a page that could not be loaded.
                return false;
            }
            for (int y = glyph.Y; y < glyph.Y + glyph.Height; y++)
            {
                for (int x = glyph.X; x < glyph.X + glyph.Width; x++)
                {
                    Microsoft.Xna.Framework.Color pixel = pixels[y * pageWidth + x];
                    bool isGray = pixel.R == pixel.G && pixel.G == pixel.B;
                    if (pixel.A != 0 && (!isGray || (pixel.A != 255 && pixel.R != 0)))
                    {
                        return false;
                    }
                }
            }
        }
        return true;
    }

    #endregion

    #region Methods

    /// <inheritdoc cref="BitmapFont(string)"/>
    [Obsolete("Use the version that does not take SystemManagers")]
    public BitmapFont(string fontFile, SystemManagers managers) : this(fontFile)
    {
    }

    /// <summary>
    /// Loads a bitmap font from a .fnt file on disk, loading the referenced texture pages.
    /// </summary>
    /// <param name="fontFile">Path to the .fnt file.</param>
    /// <inheritdoc cref="BitmapFont(string, bool)"/>
    public BitmapFont(string fontFile) : this(fontFile, checkForShadowSibling: true)
    {
    }

    /// <summary>
    /// Loads a bitmap font from a .fnt file on disk, loading the referenced texture pages.
    /// </summary>
    /// <param name="fontFile">Path to the .fnt file.</param>
    /// <param name="checkForShadowSibling">
    /// Issue #4665: whether to probe for a "-shadow.fnt" sibling (see
    /// <see cref="LoadShadowSiblingIfPresent"/>). The primary filename already bakes in whether a
    /// dropshadow was requested (<c>BmfcSave.GetFontCacheFileNameFor</c> appends a "_ds{blur}"
    /// suffix), so a dropshadow and non-dropshadow request for the same base font never share a
    /// cache entry/instance - it's safe for a caller that knows the answer up front (e.g.
    /// <c>CustomSetPropertyOnRenderable.GetOrCreateBakedFont</c>, from <c>TextRuntime.HasDropshadow</c>)
    /// to skip this probe entirely rather than pay it for every font nobody ever configured with a
    /// dropshadow. Defaults to <see langword="true"/> for callers (the tool, tests) with no such signal.
    /// </param>
    public BitmapFont(string fontFile, bool checkForShadowSibling)
    {
        Encoding encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        string fontContents = ContainsAscii(fontFile) ? FileManager.FromFileText(fontFile, encoding) : FileManager.FromFileText(fontFile);

        mFontFile = FileManager.Standardize(fontFile, preserveCase:true);

        _ParsedFontFile = new ParsedFontFile(fontContents);
        ReloadTextures(fontFile, fontContents);

        SetFontPattern();

        if (checkForShadowSibling)
        {
            LoadShadowSiblingIfPresent(fontFile);
        }
    }

    /// <summary>
    /// Issue #4001: if a "-shadow.fnt" sibling exists next to <paramref name="fontFile"/> (written by
    /// the font generator for a dropshadow font, sharing the same PNG), load it as <see cref="ShadowFont"/>.
    /// The sibling has no "-shadow.fnt" of its own, so this does not recurse.
    /// </summary>
    private void LoadShadowSiblingIfPresent(string fontFile)
    {
        string? shadowFile = GetShadowSiblingFntPath(fontFile);
        if (shadowFile != null && FileManager.FileExists(shadowFile))
        {
            ShadowFont = new BitmapFont(shadowFile);
        }
    }

    /// <summary>
    /// Returns the "-shadow.fnt" sibling path for a primary .fnt path, or null if the path is not a
    /// .fnt. The sibling is not itself a .fnt+"-shadow", so loading it does not recurse (issue #4001).
    /// </summary>
    public static string? GetShadowSiblingFntPath(string fontFile)
    {
        const string fntExtension = ".fnt";
        if (!fontFile.EndsWith(fntExtension, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return fontFile.Substring(0, fontFile.Length - fntExtension.Length) + "-shadow" + fntExtension;
    }

    private bool ContainsAscii(string s)
    {
        //TODO : Here is a simple check for ASCII characters.
        return s.All(ch => ch >= 32 && ch <= 126);
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(mTextures))]
    private void ReloadTextures(string fontFile, string fontContents)
    {
        var unqualifiedTextureNames = _ParsedFontFile.GetPagesAsArrayOfStrings;


        mTextures = new Texture2D?[unqualifiedTextureNames.Length];
        mTextureNames = new string?[unqualifiedTextureNames.Length];

        string directory = FileManager.GetDirectory(fontFile);
        for (int i = 0; i < mTextures.Length; i++)
        {
            // fnt files treat ./ as relative, but FRB Android treats ./ as
            // absolute. Since the value comes directly from .fnt, we want to 
            // consider ./ as relative instead of whatever FRB thinks is relative:
            //if (FileManager.IsRelative(texturesToLoad[i]))
            bool isRelative = unqualifiedTextureNames[i].StartsWith("./") || FileManager.IsRelative(unqualifiedTextureNames[i]);

            if (isRelative)
            {
                if (FileManager.IsRelative(directory))
                {
                    mTextureNames[i] = FileManager.RelativeDirectory + directory + unqualifiedTextureNames[i];
                }
                else
                {
                    mTextureNames[i] = directory + unqualifiedTextureNames[i];
                }
            }
            else
            {
                mTextureNames[i] = unqualifiedTextureNames[i];
            }
        }

        ReAssignTextures();
    }

    /// <summary>
    /// Loops through all internally-stored texture names and reloads the textures.
    /// Note, this does not clear any internal caches, so if these textures are cached,
    /// the cache will be used.
    /// </summary>
    public void ReAssignTextures()
    {
        for (int i = 0; i < mTextures.Length; i++)
        {
            // Don't rely on FileExists because mTextureNames may be aliased.
            // If aliased, the internal loader may redirect. Let it do its job:
            //if (ToolsUtilities.FileManager.FileExists(mTextureNames[i]))
            // Only a font loaded from a .fnt file is reloaded, and those always have page names.
            mTextures[i] = LoadPageTextureOrPlaceholder(mTextureNames[i]!);
        }
        _isOutlineMask = null;
    }

    // #4798: page paths already reported through PropertyAssignmentError. The same font is
    // re-resolved on every variable assignment, so without this one broken PNG floods the output.
    private static readonly HashSet<string> _reportedPageLoadFailures = new();

    /// <summary>
    /// Loads one page texture named by the .fnt. A page that is missing (the desktop loader returns
    /// null) or undecodable (the loader throws, e.g. a half-written PNG) falls back to
    /// <see cref="Sprite.InvalidTexture"/> so the font stays usable, and the failure is reported once
    /// per path through <see cref="Gum.Wireframe.CustomSetPropertyOnRenderable.PropertyAssignmentError"/>.
    /// Previously the red-X placeholder appeared with no explanation anywhere (#4798).
    /// </summary>
    private Texture2D LoadPageTextureOrPlaceholder(string textureName)
    {
        Texture2D? texture = null;
        Exception? loadException = null;
        try
        {
            texture = global::RenderingLibrary.Content.LoaderManager.Self.LoadContent<Texture2D>(textureName);
        }
        catch (Exception ex)
        {
            loadException = ex;
        }

        if (texture != null)
        {
            return texture;
        }

        bool isFirstReport;
        lock (_reportedPageLoadFailures)
        {
            isFirstReport = _reportedPageLoadFailures.Add(textureName);
        }
        if (isFirstReport)
        {
            string message = $"Font '{mFontFile}' references texture page '{textureName}' which could not be loaded. " +
                "Text using this font renders with the invalid-texture placeholder. Regenerate the font or restore the file.";
            if (loadException != null)
            {
                message += "\n" + loadException;
            }
            Gum.Wireframe.CustomSetPropertyOnRenderable.RaisePropertyAssignmentError(message);
        }

        // InvalidTexture is initialized at startup, so it is non-null here.
        return RenderingLibrary.Graphics.Sprite.InvalidTexture!;
    }

    /// <summary>
    /// Loads a bitmap font from a .fnt file, using an explicitly specified texture file for the first page.
    /// </summary>
    /// <param name="textureFile">Path to the texture file for the first page.</param>
    /// <param name="fontFile">Path to the .fnt file.</param>
    /// <param name="managers">The system managers used for content loading.</param>
    public BitmapFont(string textureFile, string fontFile, SystemManagers managers)
    {
        mTextures = new Texture2D?[1];

        mTextureNames = new string?[] { textureFile };

        // Set before the page load so a failure report can name the .fnt (SetFontPatternFromFile
        // below assigns it again, unchanged).
        mFontFile = fontFile;
        var pageTexture = LoadPageTextureOrPlaceholder(textureFile);
        mTextures[0] = pageTexture;

        mTextureNames[0] = pageTexture.Name;

        //if (FlatRedBall.IO.FileManager.IsRelative(fontFile))
        //    fontFile = FlatRedBall.IO.FileManager.MakeAbsolute(fontFile);

        //FlatRedBall.IO.FileManager.ThrowExceptionIfFileDoesntExist(fontFile);

        SetFontPatternFromFile(fontFile);
    }

    /// <summary>
    /// Creates a bitmap font from a pre-loaded texture and raw .fnt file content. No disk I/O is performed.
    /// </summary>
    /// <param name="fontTextureGraphic">The pre-loaded texture containing the glyph atlas.</param>
    /// <param name="fontPattern">The raw text content of the .fnt file.</param>
    public BitmapFont(Texture2D? fontTextureGraphic, string fontPattern)
    {
        // the font could be an extended character set - let's say for Chinese
        // default it to 256, but search for the largest number.
        mTextures = new Texture2D?[1];
        mTextures[0] = fontTextureGraphic;

        //mTextureName = mTexture.Name;
        mTextureNames = new string?[1];
        mTextureNames[0] = mTextures[0]?.Name;

        _ParsedFontFile = new ParsedFontFile(fontPattern);

        SetFontPattern();
    }

    /// <summary>
    /// Creates a <see cref="BitmapFont"/> entirely in memory from pre-built texture pages
    /// and .fnt content. No disk I/O is performed. This is intended for runtime font
    /// generation where a library like KernSmith produces textures and metadata directly.
    /// </summary>
    public BitmapFont(Texture2D?[] textures, string fntContent) : this(textures, fntContent, ownsTextures: true)
    {
    }

    /// <summary>
    /// Creates a <see cref="BitmapFont"/> in memory from texture pages and .fnt content.
    /// </summary>
    /// <param name="textures">The atlas pages the .fnt content's page indices refer to.</param>
    /// <param name="fntContent">Text .fnt content.</param>
    /// <param name="ownsTextures">
    /// Whether <see cref="Dispose"/> disposes <paramref name="textures"/> and <see cref="ShadowFont"/>.
    /// Pass false for pages several fonts share, such as a shared glyph atlas.
    /// </param>
    public BitmapFont(Texture2D?[] textures, string fntContent, bool ownsTextures)
    {
        mTextures = textures;

        mTextureNames = new string?[textures.Length];
        for (int i = 0; i < textures.Length; i++)
        {
            mTextureNames[i] = textures[i]?.Name;
        }

        _ParsedFontFile = new ParsedFontFile(fntContent);

        SetFontPattern();

        _ownsTextures = ownsTextures;
    }

    /// <summary>
    /// Gets the UV texture coordinates for a character's glyph. A character the font doesn't have
    /// uses the font's '?' glyph (see <see cref="GetCharacterInfo(int)"/>).
    /// </summary>
    public void AssignCharacterTextureCoordinates(int asciiNumber, out float tVTop, out float tVBottom,
        out float tULeft, out float tURight)
    {
        BitmapCharacterInfo characterInfo;

        if (asciiNumber < mCharacterInfo.Length)
        {
            characterInfo = mCharacterInfo[asciiNumber];
        }
        else
        {
            characterInfo = _missingCharacterInfo;
        }

        tVTop = characterInfo.TVTop;
        tVBottom = characterInfo.TVBottom;
        tULeft = characterInfo.TULeft;
        tURight = characterInfo.TURight;

    }

    public float DistanceFromTopOfLine(int asciiNumber)
    {
        BitmapCharacterInfo characterInfo;

        if (asciiNumber < mCharacterInfo.Length)
        {
            characterInfo = mCharacterInfo[asciiNumber];
        }
        else
        {
            characterInfo = _missingCharacterInfo;
        }

        return characterInfo.DistanceFromTopOfLine;
    }

    /// <summary>
    /// Returns the <see cref="BitmapCharacterInfo"/> for the given character code.
    /// A character the font doesn't have returns the font's '?' glyph (the space when '?' is missing
    /// too, and for control characters), or null if the font has no characters at all.
    /// </summary>
    public BitmapCharacterInfo? GetCharacterInfo(int asciiNumber)
    {
        if(mCharacterInfo.Length == 0)
        {
            return null;
        }
        else if (asciiNumber < mCharacterInfo.Length)
        {
            return mCharacterInfo[asciiNumber];
        }
        else
        {
            return _missingCharacterInfo;
        }
    }

    /// <inheritdoc cref="GetCharacterInfo(int)"/>
    public BitmapCharacterInfo? GetCharacterInfo(char character)
    {
        // Every mandatory line break draws as the empty newline glyph, not as a missing character.
        int asciiNumber = MandatoryLineBreak.IsBreak(character) ? '\n' : character;
        return GetCharacterInfo(asciiNumber);
    }

    /// <summary>
    /// Returns the kerning adjustment, in font pixels, added to the pen between <paramref name="first"/> and
    /// the <paramref name="second"/> that follows it on the same line, or 0 when the font has no such pair.
    /// Measurement, drawing and hit testing all step the pen by XAdvance plus this value.
    /// </summary>
    public int GetKerning(char first, char second)
    {
        // Only a glyph the font really has carries pairs; a missing character's slot can share another glyph's info.
        if (first >= mCharacterInfo.Length || !mKnownCharacterIds.Contains(first))
        {
            return 0;
        }
        Dictionary<int, int> pairs = mCharacterInfo[first].SecondLetterKearning;
        return pairs.Count != 0 && pairs.TryGetValue(second, out int amount) ? amount : 0;
    }

    public float GetCharacterHeight(int asciiNumber)
    {
        if (asciiNumber < mCharacterInfo.Length)
        {
            return mCharacterInfo[asciiNumber].ScaleY * 2;
        }
        else
        {
            return _missingCharacterInfo.ScaleY * 2;
        }
    }

    public float GetCharacterScaleX(int asciiNumber)
    {
        if (asciiNumber < mCharacterInfo.Length)
        {
            return mCharacterInfo[asciiNumber].ScaleX;
        }
        else
        {
            return _missingCharacterInfo.ScaleX;

        }
    }

    public float GetCharacterSpacing(int asciiNumber)
    {
        if (asciiNumber < mCharacterInfo.Length)
        {
            return mCharacterInfo[asciiNumber].Spacing;
        }
        else
        {
            return _missingCharacterInfo.Spacing;
        }
    }

    public float GetCharacterWidth(char character)
    {
        return GetCharacterScaleX(character) * 2;
    }

    public float GetCharacterWidth(int asciiNumber)
    {
        return GetCharacterScaleX(asciiNumber) * 2;
    }

    /// <summary>
    /// Parses the loaded .fnt data and populates the character info array, line height, baseline,
    /// and kerning pairs. Normally reads texture dimensions from the loaded textures; the forced
    /// parameters allow overriding this when textures are not yet loaded.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(mCharacterInfo), nameof(_defaultCharacterInfo), nameof(_missingCharacterInfo))]
    public void SetFontPattern(int? forcedTextureWidth = null, int? forcedTextureHeight = null)
    {

        var parsedData = _ParsedFontFile;

        this.mOutlineThickness = parsedData.Info?.Outline ?? 0;

        var charArraySize = parsedData.Chars.Count == 0 ? 0 : parsedData.Chars.Max(c => c.Id) + 1;
        mCharacterInfo = new BitmapCharacterInfo[charArraySize];
        _hasGlyphVerticalExtent = false;
        mKnownCharacterIds.Clear();
        var common = parsedData.Common ??
            throw new InvalidOperationException("The font file has no common line.");
        mLineHeightInPixels = common.LineHeight;
        BaselineY = common.Base;

        int textureWidth = 255;
        int textureHeight = 255;

        if(forcedTextureWidth != null && forcedTextureHeight != null)
        {
            textureWidth = forcedTextureWidth.Value;
            textureHeight = forcedTextureHeight.Value;
        }
        else if(mTextures?.Length > 0)
        {

            textureWidth = mTextures[0]?.Width ?? 255;
            textureHeight = mTextures[0]?.Height ?? 255;
        }



        //ToDo: Atlas support  **************************************************************
        var spaceCharInfo = parsedData.Chars.FirstOrDefault(x => x.Id == ' ');

        // Hiero "Extended" does not include the space character.
        // This used to cause a rendering crash. That was fixed but
        // even with it fixed we want to make sure we have a valid space
        // character since it's so common.
        if(spaceCharInfo == null)
        {
            var fontSize = 18;

            var absFontSize = System.Math.Abs(parsedData.Info?.Size ?? 0);
            if (absFontSize > 0)
            {
                // bmfc uses negative values for fonts
                // that "match char height":
                fontSize = absFontSize;

            }

            // Arial 32 has 9 spacing for 32, so let's try 3
            int spaceSize = fontSize / 3;

            spaceCharInfo = new FontFileCharLine
            {
                Id = (char)' ',
                XAdvance = spaceSize,
                Width = spaceSize
            };
        }

        var space = FillBitmapCharacterInfo(spaceCharInfo, textureWidth, textureHeight,
            mLineHeightInPixels);
        // Tentative fallback for a font too small to have an index 32 at all (see the
        // final assignment below, which takes precedence once the array is fully populated).
        _defaultCharacterInfo = space;
        _missingCharacterInfo = space;

        for (int i = 0; i < charArraySize; i++)
        {
            mCharacterInfo[i] = space;
        }

        // Tab and newline get their own instances. Every slot above shares the one space instance,
        // so editing it in place would also change the space and every missing-glyph fallback.
        if (mCharacterInfo.Length > (int)'\t')
        {
            // Make the tab character be equivalent to 4 spaces:
            var tab = FillBitmapCharacterInfo(spaceCharInfo, textureWidth, textureHeight, mLineHeightInPixels);
            tab.ScaleX = space.ScaleX * 4;
            tab.Spacing = space.Spacing * 4;
            tab.XAdvance = space.XAdvance * 4;
            tab.XOffsetInPixels = space.XOffsetInPixels * 4;
            mCharacterInfo['\t'] = tab;
            mKnownCharacterIds.Add('\t');
        }
        if(mCharacterInfo.Length > (int)'\n')
        {
            var newline = FillBitmapCharacterInfo(spaceCharInfo, textureWidth, textureHeight, mLineHeightInPixels);
            newline.ScaleX = 0;
            newline.Spacing = 0;
            newline.TURight = 0;
            newline.TULeft = 0;
            newline.XOffsetInPixels = 0;
            mCharacterInfo['\n'] = newline;
            mKnownCharacterIds.Add('\n');
        }

            
        foreach (var charInfo in parsedData.Chars)
        {
            // TODO: Ask VIC why BMFont generator will create a char id="-1" entry, which crashes this code.
            // This is a temporary fix until he can tell me
            if (charInfo.Id == -1)
            {
                continue;
            }
            mCharacterInfo[charInfo.Id] = FillBitmapCharacterInfo(charInfo, textureWidth,
                textureHeight, mLineHeightInPixels);
            mKnownCharacterIds.Add(charInfo.Id);
        }

        // Prefer the font's real space glyph (now in its final, non-placeholder form) if the
        // array is large enough to hold it.
        if (mCharacterInfo.Length > (int)' ')
        {
            _defaultCharacterInfo = mCharacterInfo[' '];
        }
        RefreshMissingCharacterSlots();

        foreach (var kerning in parsedData.Kernings)
        {
            var character = mCharacterInfo[kerning.First];
            if (!character.SecondLetterKearning.ContainsKey(kerning.Second))
            {
                character.SecondLetterKearning.Add(kerning.Second, kerning.Amount);
            }
        }
    }

    /// <summary>
    /// Adds a new character to the font, or updates an existing one, without re-parsing the whole
    /// .fnt content. Used by incremental atlas growth (e.g. KernSmith's <c>AddGlyphs</c>), where a
    /// glyph is placed into an already-live atlas and the font's character table must reflect it
    /// without disturbing every other character already parsed.
    /// </summary>
    /// <param name="charInfo">The character's atlas position and rendering metrics.</param>
    /// <param name="textureWidth">The pixel width of the atlas page <paramref name="charInfo"/> was placed on.</param>
    /// <param name="textureHeight">The pixel height of the atlas page <paramref name="charInfo"/> was placed on.</param>
    public void AddOrUpdateCharacter(FontFileCharLine charInfo, int textureWidth, int textureHeight)
    {
        if (charInfo.Id >= mCharacterInfo.Length)
        {
            BitmapCharacterInfo[] grown = new BitmapCharacterInfo[charInfo.Id + 1];
            Array.Copy(mCharacterInfo, grown, mCharacterInfo.Length);
            for (int i = mCharacterInfo.Length; i < grown.Length; i++)
            {
                grown[i] = IsBlank(i) ? _defaultCharacterInfo : _missingCharacterInfo;
            }
            mCharacterInfo = grown;
        }

        BitmapCharacterInfo filled = FillBitmapCharacterInfo(charInfo, textureWidth, textureHeight, mLineHeightInPixels);
        mCharacterInfo[charInfo.Id] = filled;
        _hasGlyphVerticalExtent = false;
        mKnownCharacterIds.Add(charInfo.Id);

        if (charInfo.Id == (int)' ')
        {
            _defaultCharacterInfo = filled;
        }
        if (charInfo.Id == (int)'?' || charInfo.Id == (int)' ')
        {
            RefreshMissingCharacterSlots();
        }
    }

    // Points every slot the font has no glyph for at the placeholder, so drawing and measuring a
    // missing character both use the '?' glyph's rectangle and advance.
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(_missingCharacterInfo))]
    private void RefreshMissingCharacterSlots()
    {
        _missingCharacterInfo = mKnownCharacterIds.Contains('?') ? mCharacterInfo['?'] : _defaultCharacterInfo;
        for (int i = 0; i < mCharacterInfo.Length; i++)
        {
            if (!mKnownCharacterIds.Contains(i))
            {
                mCharacterInfo[i] = IsBlank(i) ? _defaultCharacterInfo : _missingCharacterInfo;
            }
        }
    }

    // The space (synthesized when a font lacks it) and control characters are layout, never '?'.
    private static bool IsBlank(int codepoint) => codepoint == ' ' || TextCodepoints.IsControl(codepoint);

    /// <summary>
    /// Whether this font has real glyph data for <paramref name="codepoint"/> -- as opposed to
    /// silently falling back to the space glyph, which <see cref="GetCharacterInfo(int)"/> does for
    /// any codepoint this returns false for. Used as a one-shot pre-pass (issue #4542) to detect
    /// characters a string needs that this font doesn't have, before wrapping/measuring against it.
    /// </summary>
    public bool HasCharacter(int codepoint) => mKnownCharacterIds.Contains(codepoint);

    /// <inheritdoc cref="HasCharacter(int)"/>
    public bool HasCharacter(char character) => HasCharacter((int)character);

    /// <summary>
    /// The character whose glyph <paramref name="character"/> is drawn with: itself, or for one the font lacks '?',
    /// or a space where <see cref="GetCharacterInfo(int)"/> falls back to that.
    /// </summary>
    internal char GetDrawnCharacter(char character)
    {
        if (HasCharacter(character))
        {
            return character;
        }
        return !IsBlank(character) && HasCharacter('?') ? '?' : ' ';
    }

    /// <summary>
    /// Returns the distinct characters in <paramref name="text"/> this font has no real glyph data
    /// for (see <see cref="HasCharacter(int)"/>), in first-encounter order, or an empty string when
    /// every character is already present. A character outside the Basic Multilingual Plane is checked
    /// and returned as one code point (a whole surrogate pair). A one-shot pre-pass over the whole
    /// string -- not a per-character check in the hot wrap/measure loop.
    /// </summary>
    public string GetMissingCharacters(string? text) => TextCodepoints.GetMissing(text, this, (font, codepoint) => font.HasCharacter(codepoint));

    /// <summary>
    /// Adds a kerning adjustment between two characters already present in this font. Used by
    /// incremental atlas growth to merge in the kerning delta a glyph addition introduces. A pair
    /// that already exists for <paramref name="first"/>/<paramref name="second"/> is left unchanged,
    /// matching <see cref="SetFontPattern"/>'s parse-time kerning behavior.
    /// </summary>
    /// <param name="first">The character id that precedes <paramref name="second"/>.</param>
    /// <param name="second">The character id that follows <paramref name="first"/>.</param>
    /// <param name="amount">The pixel adjustment applied when <paramref name="second"/> follows <paramref name="first"/>.</param>
    public void AddKerningPair(int first, int second, int amount)
    {
        if (first < mCharacterInfo.Length)
        {
            BitmapCharacterInfo character = mCharacterInfo[first];
            if (!character.SecondLetterKearning.ContainsKey(second))
            {
                character.SecondLetterKearning.Add(second, amount);
            }
        }
    }

    /// <summary>
    /// Recomputes every character's UV coordinates (<see cref="BitmapCharacterInfo.TULeft"/>/
    /// <see cref="BitmapCharacterInfo.TVTop"/>/<see cref="BitmapCharacterInfo.TURight"/>/
    /// <see cref="BitmapCharacterInfo.TVBottom"/>) from its already-stored pixel coordinates, against
    /// a new texture size. Used after incremental atlas growth reallocates the texture pages at a
    /// larger size: existing glyphs' pixel positions never move (KernSmith's "stable packing"), but
    /// their UVs were computed against the old, smaller denominator and are wrong until rescaled here.
    /// Pair with <see cref="ReplaceTexturePages"/> using the same new dimensions.
    /// </summary>
    public void RescaleTextureCoordinates(int newTextureWidth, int newTextureHeight)
    {
        foreach (BitmapCharacterInfo info in mCharacterInfo)
        {
            if (info == null)
            {
                continue;
            }

            info.TULeft = info.PixelLeft / (float)newTextureWidth;
            info.TVTop = info.PixelTop / (float)newTextureHeight;
            info.TURight = info.PixelRight / (float)newTextureWidth;
            info.TVBottom = info.PixelBottom / (float)newTextureHeight;
        }
    }

    /// <summary>
    /// Replaces this font's atlas texture pages, e.g. after incremental atlas growth reallocates
    /// them at a larger size or with an added page. Does not dispose the previous pages -- the
    /// caller owns their lifetime, matching the <see cref="Texture"/> setter.
    /// </summary>
    public void ReplaceTexturePages(Texture2D?[] textures)
    {
        mTextures = textures;

        mTextureNames = new string?[textures.Length];
        for (int i = 0; i < textures.Length; i++)
        {
            mTextureNames[i] = textures[i]?.Name;
        }
    }

    /// <summary>
    /// Loads a .fnt file from disk and re-parses the font data, replacing the current character layout.
    /// Does not reload textures.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(mCharacterInfo), nameof(_defaultCharacterInfo), nameof(_missingCharacterInfo), nameof(_ParsedFontFile))]
    public void SetFontPatternFromFile(string fntFileName)
    {
        // standardize before doing anything else
        fntFileName = FileManager.Standardize(fntFileName, preserveCase:true);

        mFontFile = fntFileName;
        //System.IO.StreamReader sr = new System.IO.StreamReader(mFontFile);
        string fontPattern = FileManager.FromFileText(mFontFile);
        //sr.Close();

        _ParsedFontFile = new ParsedFontFile(fontPattern);

        SetFontPattern();
    }


    /// <summary>
    /// Renders the given text string to a <see cref="RenderTarget2D"/> using left alignment.
    /// </summary>
    public Texture2D? RenderToTexture2D(string whatToRender, SystemManagers? managers, object objectRequestingRender)
    {
        var lines = whatToRender.Split('\n').ToList();

        return RenderToTexture2D(lines, HorizontalAlignment.Left, managers, null, objectRequestingRender, null);
    }

    /// <summary>
    /// Renders the given text string to a <see cref="RenderTarget2D"/> using the specified alignment.
    /// </summary>
    public Texture2D? RenderToTexture2D(string whatToRender, HorizontalAlignment horizontalAlignment, SystemManagers? managers, object objectRequestingRender)
    {
        var lines = whatToRender.Split('\n').ToList();

        return RenderToTexture2D(lines, horizontalAlignment, managers, null, objectRequestingRender);
    }

    /// <summary>
    /// Renders pre-split lines of text to a <see cref="RenderTarget2D"/>. If <paramref name="toReplace"/>
    /// is provided and has matching dimensions, it is reused to avoid allocating a new render target.
    /// </summary>
    /// <param name="lines">The lines of text, where each entry is one line.</param>
    /// <param name="horizontalAlignment">How to align each line within the render target.</param>
    /// <param name="managers">The system managers used for rendering.</param>
    /// <param name="toReplace">An existing texture to reuse if its dimensions match. Can be null.</param>
    /// <param name="objectRequestingRender">The object requesting the render, used for diagnostics.</param>
    /// <param name="numberOfLettersToRender">The maximum number of characters to render, or null for all.</param>
    /// <param name="lineHeightMultiplier">Multiplier applied to line height for spacing between lines.</param>
    /// <returns>A render target containing the rendered text, or null if there is nothing to render.</returns>
    public Texture2D? RenderToTexture2D(List<string> lines, HorizontalAlignment horizontalAlignment,
        SystemManagers? managers, Texture2D? toReplace, object objectRequestingRender,
        int? numberOfLettersToRender = null, float lineHeightMultiplier = 1)
    {
        if (managers == null)
        {
            managers = SystemManagers.Default;
        }

        ////////////////// Early out /////////////////////////
        if (managers.Renderer.GraphicsDevice?.GraphicsDeviceStatus != GraphicsDeviceStatus.Normal)
        {
            return null;
        }
        if (numberOfLettersToRender == 0)
        {
            return null;
        }
        ///////////////// End early out //////////////////////

        RenderTarget2D? renderTarget = null;

        int requiredWidth;
        int requiredHeight;
        var widths = sMeasuredLineWidths;
        widths.Clear();
        GetRequiredWidthAndHeight(lines, out requiredWidth, out requiredHeight, widths);
        requiredWidth = System.Math.Min(requiredWidth, MaxRenderTargetSize);
        requiredHeight = System.Math.Min(requiredHeight, MaxRenderTargetSize);

        if (requiredWidth != 0)
        {
#if FULL_DIAGNOSTICS
            foreach (var texture in this.Textures)
            {
                if (texture?.IsDisposed == true)
                {
                    string message =
                        $"The font:\n{this.FontFile}\nis disposed";
                    throw new InvalidOperationException(message);
                }
            }
#endif
            var oldViewport = managers.Renderer.GraphicsDevice.Viewport;
            if (toReplace != null && requiredWidth == toReplace.Width && requiredHeight == toReplace.Height)
            {
                renderTarget = toReplace as RenderTarget2D;
            }
            else
            {
                renderTarget = new RenderTarget2D(managers.Renderer.GraphicsDevice, requiredWidth, requiredHeight);
            }
            // Return to whatever was bound (the back buffer or a user render target) afterwards,
            // not unconditionally to the back buffer (#8046).
            Texture? oldRenderTarget = managers.Renderer.GetBoundRenderTarget();
            managers.Renderer.TryReportDiscardingRestoreTarget(oldRenderTarget);

            // render target has to be set before setting the viewport
            managers.Renderer.GraphicsDevice.SetRenderTarget(renderTarget);

            var viewportToSet = new Viewport(0, 0, requiredWidth, requiredHeight);
            try
            {
                managers.Renderer.GraphicsDevice.Viewport = viewportToSet;
            }
            catch (Exception exception)
            {
                throw new Exception("Error setting graphics device when rendering bitmap font. used values:\n" +
                    $"requiredWidth:{requiredWidth}\nrequiredHeight:{requiredHeight}", exception);
            }


            var spriteRenderer = managers.Renderer.SpriteRenderer;
            managers.Renderer.GraphicsDevice.Clear(Microsoft.Xna.Framework.Color.Transparent);
            spriteRenderer.Begin();

            DrawTextLines(lines, horizontalAlignment, objectRequestingRender, requiredWidth, widths,
                spriteRenderer, Color.White, numberOfLettersToRender: numberOfLettersToRender, lineHeightMultiplier: lineHeightMultiplier);

            spriteRenderer.End();

            managers.Renderer.GraphicsDevice.SetRenderTarget(oldRenderTarget as RenderTarget2D);
            managers.Renderer.GraphicsDevice.Viewport = oldViewport;

        }

        return renderTarget;
    }

    /// <summary>
    /// The largest width or height of the texture <see cref="RenderToTexture2D(List{string}, HorizontalAlignment, SystemManagers?, Texture2D?, object, int?, float)"/>
    /// makes, since a render target has a GPU size limit. Text measurement has no such limit.
    /// </summary>
    internal const int MaxRenderTargetSize = 4096;

    static List<LetterRenderInfo> letterInfos = new List<LetterRenderInfo>();

    static readonly ZoomedGlyphPlacer _zoomedGlyphPlacer = new ZoomedGlyphPlacer();

    // Reused per-line width buffer for the realization passes. Rendering is single-threaded and
    // non-reentrant (same assumption as letterInfos above), so a shared static avoids allocating a
    // List every time a Text realizes its render target.
    static List<int> sMeasuredLineWidths = new List<int>();

    /// <summary>
    /// Returns the screen directions of text's local X and Y axes at a rotation in degrees.
    /// At zero rotation they are exactly <see cref="Vector2.UnitX"/> and <see cref="Vector2.UnitY"/>.
    /// </summary>
    internal static void GetRotatedAxes(float rotationDegrees, out Vector2 xAxis, out Vector2 yAxis)
    {
        xAxis = Vector2.UnitX;
        yAxis = Vector2.UnitY;

        if (rotationDegrees != 0)
        {
            var rotationRadians = MathHelper.ToRadians(rotationDegrees);
            xAxis.X = (float)System.Math.Cos(-rotationRadians);
            xAxis.Y = (float)System.Math.Sin(-rotationRadians);

            yAxis.X = (float)System.Math.Cos(-rotationRadians + MathHelper.PiOver2);
            yAxis.Y = (float)System.Math.Sin(-rotationRadians + MathHelper.PiOver2);
        }
    }

    /// <summary>
    /// Draws pre-split lines of text directly to the screen via the <paramref name="spriteRenderer"/>,
    /// character by character. The caller must provide pre-computed <paramref name="widths"/> (one per line)
    /// that match the <paramref name="lines"/> list; a mismatch will cause an index-out-of-range error
    /// (or a detailed exception under FULL_DIAGNOSTICS).
    /// </summary>
    /// <param name="lines">The lines of text to draw, where each entry is one line.</param>
    /// <param name="horizontalAlignment">How to align each line within <paramref name="requiredWidth"/>.</param>
    /// <param name="objectRequestingChange">The object requesting the draw, used for diagnostics.</param>
    /// <param name="requiredWidth">The total width available for alignment calculations.</param>
    /// <param name="widths">Pre-computed pixel widths for each line. Must have the same count as <paramref name="lines"/>.</param>
    /// <param name="spriteRenderer">The sprite renderer to draw with.</param>
    /// <param name="color">The color to tint the rendered text.</param>
    /// <param name="xOffset">Horizontal pixel offset for the draw position.</param>
    /// <param name="yOffset">Vertical pixel offset for the draw position.</param>
    /// <param name="rotationDegrees">Rotation in degrees applied to the rendered text.</param>
    /// <param name="scaleX">Horizontal scale factor.</param>
    /// <param name="scaleY">Vertical scale factor.</param>
    /// <param name="numberOfLettersToRender">Maximum number of characters to render, or null for all.</param>
    /// <param name="overrideTextRenderingPositionMode">Overrides the global <see cref="Text.TextRenderingPositionMode"/> if set.</param>
    /// <param name="lineHeightMultiplier">Multiplier applied to line height for spacing between lines.</param>
    /// <param name="shiftForOutline">Whether to shift characters to leave room for font outline thickness.</param>
    /// <param name="overlapDirection">Controls draw order of characters within a line, determining which side overlaps on top.</param>
    /// <param name="letterSpacing">Font pixels added between adjacent letters of a line, scaled by <paramref name="scaleX"/>
    /// like a kerning amount. <paramref name="widths"/> must already include it.</param>
    /// <returns>The bounding rectangle of the drawn text, ignoring alignment offset.</returns>
    public FloatRectangle DrawTextLines(List<string> lines, HorizontalAlignment horizontalAlignment,
        object objectRequestingChange, int requiredWidth, List<int> widths,
        SpriteRenderer spriteRenderer,
        Color color,
        float xOffset = 0, float yOffset = 0, 
        float rotationDegrees = 0, float scaleX = 1, float scaleY = 1,
        int? numberOfLettersToRender = null, 
        TextRenderingPositionMode? overrideTextRenderingPositionMode = null, 
        float lineHeightMultiplier = 1,
        bool shiftForOutline = true,
        OverlapDirection overlapDirection = OverlapDirection.RightOnTop,
        float letterSpacing = 0) =>
        DrawTextLineRange(0, lines.Count, lines, horizontalAlignment, objectRequestingChange, requiredWidth, widths,
            spriteRenderer, color, xOffset, yOffset, rotationDegrees, scaleX, scaleY, numberOfLettersToRender,
            overrideTextRenderingPositionMode, lineHeightMultiplier, shiftForOutline, overlapDirection, letterSpacing);

    /// <summary>
    /// <see cref="DrawTextLines"/> for only the lines from <paramref name="firstLine"/> up to
    /// <paramref name="endLineExclusive"/> (#8503). Each drawn line lands exactly where the full draw puts it,
    /// and the lines before <paramref name="firstLine"/> still count against
    /// <paramref name="numberOfLettersToRender"/>. With <paramref name="snapsBaseline"/>, letters drawn at one
    /// screen pixel per font pixel put each line's baseline on the row <see cref="GetBaselineRow"/> gives.
    /// With a <paramref name="letterQueue"/>, only the outlines are drawn and the letters go into the queue.
    /// </summary>
    internal FloatRectangle DrawTextLineRange(int firstLine, int endLineExclusive, List<string> lines, HorizontalAlignment horizontalAlignment,
        object objectRequestingChange, int requiredWidth, List<int> widths,
        SpriteRenderer spriteRenderer,
        Color color,
        float xOffset, float yOffset,
        float rotationDegrees, float scaleX, float scaleY,
        int? numberOfLettersToRender,
        TextRenderingPositionMode? overrideTextRenderingPositionMode,
        float lineHeightMultiplier,
        bool shiftForOutline,
        OverlapDirection overlapDirection,
        float letterSpacing = 0,
        bool snapsBaseline = false,
        OutlinedLetterQueue? letterQueue = null)
    {
        ///////////Early Out////////////////
        if (numberOfLettersToRender == 0)
        {
            return default(FloatRectangle);
        }
        /////////End Early Out//////////////

        FloatRectangle toReturn = new FloatRectangle();

        var currentLetterOrigin = new Vector2();

        int lineNumber = firstLine;

        float drawnXOffset = xOffset;
        float drawnYOffset = yOffset;
        // Layout below always runs on this font; with a glyph font, only the letters drawn are replaced.
        float glyphSizeRatio = 1;
        BitmapFont? glyphFont = spriteRenderer.GlyphFontSource?.GetGlyphFont(this, lines, firstLine, endLineExclusive,
            spriteRenderer.CurrentZoom > 0 ? spriteRenderer.CurrentZoom : 1, out glyphSizeRatio);
        if (glyphFont != null && rotationDegrees == 0 && scaleX == 1 && scaleY == 1 &&
            (overrideTextRenderingPositionMode ?? Text.TextRenderingPositionMode) == TextRenderingPositionMode.SnapToPixel)
        {
            // Unzoomed, a block between two pixels is drawn on one of them. Zoomed in it stays there, or it would
            // move by up to half a pixel of the unzoomed text (centered text of an odd width).
            drawnXOffset = MathFunctions.RoundToInt(xOffset);
            drawnYOffset = MathFunctions.RoundToInt(yOffset);
        }

        // The block origin in whole screen pixels, used when snapping to pixels.
        // No TextPositionRoundingMode (Floor/Ceiling) knob here -- away-from-zero rounding is hardcoded
        // and no one has reported spacing jitter needing it. Raylib-only is fine (#3708).
        // CurrentZoom is 0 until a SpriteBatch has begun.
        float zoom = spriteRenderer.CurrentZoom > 0 ? spriteRenderer.CurrentZoom : 1;
        int xOffsetAsScreenPixels = MathFunctions.RoundToInt(drawnXOffset * zoom);
        int yOffsetAsScreenPixels = MathFunctions.RoundToInt(drawnYOffset * zoom);

        // otherwise, we use rounded to the zoom value, to try to get close:
        float xOffsetRoundedToZoom = MathFunctions.RoundFloat(xOffset, scaleX);
        float yOffsetRoundedToZoom = MathFunctions.RoundFloat(yOffset, scaleY);

        color = ContainerAlpha.ApplyTo(color);

        // Custom effect already does premultiply alpha on the shader so we skip that in this case
        bool isColorPremultiplied = Renderer.ShouldPremultiplyColor(objectRequestingChange);
        if (isColorPremultiplied)
        {
            // this is premultiplied, so premulitply the color value
            float multiple = color.A / 255.0f;

            color = Color.FromArgb(color.A,
                (byte)(color.R * multiple),
                (byte)(color.G * multiple),
                (byte)(color.B * multiple));
        }

        var rotationRadians = MathHelper.ToRadians(rotationDegrees);

        GetRotatedAxes(rotationDegrees, out Vector2 xAxis, out Vector2 yAxis);

        // Lines skipped before the range still use up letters, as if they had been drawn.
        int numberOfLettersRendered = 0;
        for (int i = 0; i < firstLine; i++)
        {
            numberOfLettersRendered += lines[i].Length;
        }

        var effectiveTextRenderingMode = overrideTextRenderingPositionMode ??
            Text.TextRenderingPositionMode;

        var isFreeFloating = effectiveTextRenderingMode == TextRenderingPositionMode.FreeFloating ||
            // If rotated, need free floating positions since sprite positions will likely not line up with pixels
            rotationDegrees != 0;

        // Glyphs drawn at exactly one screen pixel per source pixel (oversampled text, #6814) have whole-pixel
        // offsets from the block, so they snap like unscaled text. Snapping each glyph's scaled position on its
        // own lets float noise round glyphs of one line to different pixels (#7683). The tolerance only absorbs
        // the float error of 1/3 * 3; any other scale keeps drawing each glyph on its own.
        bool glyphsAtOneScreenPixelPerSourcePixel =
            System.Math.Abs(zoom * scaleX - 1) < 1e-4f && System.Math.Abs(zoom * scaleY - 1) < 1e-4f;

        snapsBaseline &= glyphsAtOneScreenPixelPerSourcePixel;

        if (!isFreeFloating)
        {
            // Any other scale up/down uses free floating
            isFreeFloating = scaleX != 1 && !glyphsAtOneScreenPixelPerSourcePixel;
        }
        float finalRotation;
        if (isFreeFloating)
        {
            finalRotation = -rotationRadians;
        }
        else
        {
            finalRotation = 0;
        }
            
        var scale = new Vector2(scaleX, scaleY);

        Vector2 glyphScale = scale;
        ZoomedGlyphPlacer? glyphPlacer = null;
        if (glyphFont != null && glyphFont != this)
        {
            glyphPlacer = _zoomedGlyphPlacer;
            glyphPlacer.Begin(this, glyphFont, glyphSizeRatio, scaleX, scaleY, letterSpacing, zoom);
            glyphScale = new Vector2(scaleX / glyphSizeRatio, scaleY / glyphSizeRatio);
        }
        Texture2D?[] glyphTextures = glyphFont?.mTextures ?? mTextures;

        for (int i = firstLine; i < endLineExclusive; i++)
        {
            var line = lines[i];

            if(shiftForOutline)
            {
                // scoot over to leave room for the outline
                currentLetterOrigin.X = mOutlineThickness * scaleX;
            }

            float offsetFromAlignment = 0;

#if FULL_DIAGNOSTICS
            // Left-aligned lines don't read the widths, so their caller need not measure them.
            if (horizontalAlignment != HorizontalAlignment.Left && lineNumber >= widths.Count)
            {
                string objectName = (objectRequestingChange as IPositionedSizedObject)?.Name ?? "<unknown>";
                string parentName = (objectRequestingChange as IRenderableIpso)?.Parent?.Name ?? "<no parent>";

                var message = $"Error trying to draw text with {lines.Count} lines, but only {widths.Count} widths.\n" +
                    $"Object: {objectName}, Parent: {parentName}\n" +
                    $"Font: {TextureName}\n" +
                    $"Lines:\n{string.Join("\n", lines)}";
                throw new Exception(message);
            }
#endif

            if (horizontalAlignment == HorizontalAlignment.Right)
            {
                offsetFromAlignment = scaleX * (requiredWidth - widths[lineNumber]);
            }
            else if (horizontalAlignment == HorizontalAlignment.Center)
            {
                offsetFromAlignment = scaleX * (requiredWidth - widths[lineNumber]) / 2;
            }

            currentLetterOrigin.X += offsetFromAlignment;

            if (line.Length > 0)
            {
                FloatRectangle destRect;
                int pageIndex;

                float lineOffset = 0;

                int lineBoundExclusive = line.Length;

                if(numberOfLettersToRender != null)
                {
                    var lettersLeftToRender = numberOfLettersToRender.Value - numberOfLettersRendered;

                    lineBoundExclusive = System.Math.Min(lineBoundExclusive, lettersLeftToRender);
                }

                letterInfos.Clear();

                for (int charIndex = 0; charIndex < lineBoundExclusive; charIndex++)
                {
                    char c = line[charIndex];
                    if (charIndex > 0)
                    {
                        currentLetterOrigin.X += (GetKerning(line[charIndex - 1], c) + (MandatoryLineBreak.IsBreak(c) ? 0 : letterSpacing)) * scaleX;
                    }
                    float penX = currentLetterOrigin.X;
                    var sourceRect =
                        GetCharacterRect(c, lineNumber, ref currentLetterOrigin, out destRect, out pageIndex, scaleX, scaleY, lineHeightMultiplier);

                    if (charIndex == 0)
                    {
                        var firstLetterDestinationX = destRect.X;
                        var firstLetterDestinationXInt = MathFunctions.RoundToInt(firstLetterDestinationX);
                        lineOffset = 0f;

                        if (effectiveTextRenderingMode == TextRenderingPositionMode.SnapToPixel)
                        {
                            lineOffset = firstLetterDestinationX - firstLetterDestinationXInt;
                            if (scaleX != 1)
                            {
                                // The line start is a fraction of a screen pixel (centered or right-aligned
                                // text), not of a world unit.
                                lineOffset = firstLetterDestinationX - MathFunctions.RoundToInt(firstLetterDestinationX * zoom) / zoom;
                            }
                        }
                    }

                    var unrotatedX = destRect.X + xOffset;
                    var unrotatedY = destRect.Y + yOffset;
                    toReturn.X = System.Math.Min(toReturn.X, unrotatedX - offsetFromAlignment);
                    toReturn.Y = System.Math.Min(toReturn.Y, unrotatedY);

                    // why are we max'ing the point.X's and width? This makes center and right-alignment text render incorrectly
                    // when this method is called multiple times due to styling:
                    //toReturn.Width = System.Math.Max(toReturn.Width, point.X);
                    // Update - because point.X is the current point - which marks the location of the next
                    // character.
                    // After calling GetCharacterRect, the currentLetterOrigin.X is updated to be the next letter's origin.
                    toReturn.Width = System.Math.Max(toReturn.Width, currentLetterOrigin.X - offsetFromAlignment);

                    toReturn.Height = System.Math.Max(toReturn.Height, currentLetterOrigin.Y);

#if FULL_DIAGNOSTICS
                    if (mTextures.Length <= pageIndex)
                    {
                        throw new Exception($"Attempting to render a character {c} in line {line} with font which accesses a character on page {pageIndex}, but only {mTextures} texture page(s) exist");
                    }
#endif

                    Vector2 finalPosition;
                    if (isFreeFloating)
                    {
                        finalPosition = destRect.X * xAxis + destRect.Y * yAxis;

                        // This is free floating:
                        //finalPosition.X += xOffsetRoundedToZoom;
                        //finalPosition.Y += yOffsetRoundedToZoom;

                        finalPosition.X += xOffset;
                        finalPosition.Y += yOffset;

                    }
                    else
                    {
                        // Snap the block origin to a screen pixel once, then each glyph's offset from it.
                        // SpriteRenderer.Draw snaps again, but on already-snapped positions that is a no-op.
                        // Snapping each glyph's absolute position instead lets a sub-pixel move of the
                        // block flip individual glyphs (uneven spacing, mismatched baselines).
                        // Y snaps the glyph's bottom edge, so glyphs of different heights that sit on the
                        // same baseline end on the same pixel row.
                        float glyphX = destRect.X + lineOffset;
                        float glyphBottom = destRect.Y + destRect.Height;

                        destRect.X = (xOffsetAsScreenPixels + MathFunctions.RoundToInt(glyphX * zoom)) / zoom;
                        if (snapsBaseline)
                        {
                            float baseline = lineNumber * EffectiveLineHeight(scaleY, lineHeightMultiplier) + BaselineY * scaleY;
                            destRect.Y = (GetBaselineRow(drawnYOffset + baseline, zoom)
                                + MathFunctions.RoundToInt((glyphBottom - baseline) * zoom)) / zoom - destRect.Height;
                        }
                        else
                        {
                            destRect.Y = (yOffsetAsScreenPixels + MathFunctions.RoundToInt(glyphBottom * zoom)) / zoom - destRect.Height;
                        }

                        finalPosition = new Vector2(destRect.X, destRect.Y);
                    }

                    bool isFromTextFont = false;
                    if (glyphPlacer != null)
                    {
                        finalPosition = glyphPlacer.Place(line, charIndex, penX,
                            drawnXOffset, drawnYOffset, lineNumber * EffectiveLineHeight(scaleY, lineHeightMultiplier),
                            isFreeFloating ? 0 : lineOffset, rotationDegrees != 0, xAxis, yAxis,
                            out sourceRect, out pageIndex, out isFromTextFont);
                    }

                    LetterRenderInfo letterRenderInfo = new LetterRenderInfo();

                    letterRenderInfo.FinalPosition = finalPosition;
                    letterRenderInfo.SourceRectangle = sourceRect;
                    letterRenderInfo.PageIndex = pageIndex;
                    letterRenderInfo.IsFromTextFont = isFromTextFont;

                    letterInfos.Add(letterRenderInfo);


                    numberOfLettersRendered++;
                }

                for (int drawIndex = 0; drawIndex < lineBoundExclusive; drawIndex++)
                {
                    int charIndex = overlapDirection == OverlapDirection.RightOnTop ? drawIndex : lineBoundExclusive - 1 - drawIndex;
                    LetterRenderInfo letterRenderInfo = letterInfos[charIndex];

                    // A letter that shows nothing would switch to the text font's texture and back. An outlined
                    // font's space has a source rectangle too.
                    if (glyphPlacer != null && (GetDrawnCharacter(line[charIndex]) == ' '
                        || letterRenderInfo.SourceRectangle.Width == 0 || letterRenderInfo.SourceRectangle.Height == 0))
                    {
                        continue;
                    }

                    // Only a font with loaded pages can draw.
                    Texture2D texture = (letterRenderInfo.IsFromTextFont ? mTextures : glyphTextures)[letterRenderInfo.PageIndex]!;

                    if (letterQueue != null)
                    {
                        BitmapFont letterFont = letterRenderInfo.IsFromTextFont || glyphFont == null ? this : glyphFont;
                        letterQueue.Add(spriteRenderer, this, texture, letterRenderInfo.FinalPosition, letterRenderInfo.SourceRectangle,
                            color, finalRotation, letterRenderInfo.IsFromTextFont ? scale : glyphScale,
                            letterFont.IsOutlineMask, isColorPremultiplied);
                        continue;
                    }

                    spriteRenderer.Draw(
                        texture,
                        letterRenderInfo.FinalPosition,
                        letterRenderInfo.SourceRectangle,
                        color,
                        finalRotation,
                        Vector2.Zero,
                        letterRenderInfo.IsFromTextFont ? scale : glyphScale,
                        SpriteEffects.None,
                        0,
                        this,
                        dimensionSnapping: DimensionSnapping.DimensionSnapping);
                }
            }
            currentLetterOrigin.X = 0;
            lineNumber++;

            if (numberOfLettersToRender <= numberOfLettersRendered)
            {
                break;
            }
        }
        return toReturn;
    }

    /// <summary>
    /// The screen pixel row a zoomed baseline is drawn on. It is snapped once for the whole line, so all its letters
    /// and runs share a row. The small bias keeps float error from splitting a baseline exactly between two rows.
    /// </summary>
    private static int GetBaselineRow(float baseline, float zoom) => MathFunctions.RoundToInt(baseline * zoom + Camera.TieBreakBiasInScreenPixels);

    // Places the letters of a font from an IGlyphFontSource where the text's own font puts the text: on its
    // baseline, with every word starting and ending where it does in the text's own font. Only the spacing
    // between a word's letters follows the glyph font, whose advances are less rounded. A letter the glyph font
    // does not have comes from the text's own font, in the same place.
    private sealed class ZoomedGlyphPlacer
    {
        private BitmapFont _textFont = null!;
        private BitmapFont _glyphFont = null!;
        private float _scaleX;
        private float _scaleY;
        private float _glyphScaleX;
        private float _glyphScaleY;
        private float _letterSpacing;
        private float _zoom;
        private bool _isOnePixelPerTexel;

        // The current word: where its next letter starts, and the space added after each letter to end with it.
        private float _glyphPenX;
        private float _addedPerLetter;

        public void Begin(BitmapFont textFont, BitmapFont glyphFont, float sizeRatio, float scaleX, float scaleY,
            float letterSpacing, float zoom)
        {
            _textFont = textFont;
            _glyphFont = glyphFont;
            _scaleX = scaleX;
            _scaleY = scaleY;
            _glyphScaleX = scaleX / sizeRatio;
            _glyphScaleY = scaleY / sizeRatio;
            _letterSpacing = letterSpacing;
            _zoom = zoom;
            _isOnePixelPerTexel = System.Math.Abs(zoom * _glyphScaleX - 1) < 1e-4f && System.Math.Abs(zoom * _glyphScaleY - 1) < 1e-4f;
        }

        // textPenX is where the text's own font starts this letter, and lineTop the top of its line, both from the
        // block's origin (originX, originY).
        public Vector2 Place(string line, int charIndex, float textPenX, float originX, float originY, float lineTop,
            float lineOffset, bool isRotated, Vector2 xAxis, Vector2 yAxis, out Rectangle sourceRectangle, out int pageIndex,
            out bool isFromTextFont)
        {
            char c = line[charIndex];
            if (charIndex == 0 || char.IsWhiteSpace(c) || char.IsWhiteSpace(line[charIndex - 1]))
            {
                StartWord(line, charIndex, textPenX);
            }
            else
            {
                _glyphPenX += GetKerning(line[charIndex - 1], c) + _letterSpacing * _scaleX;
            }

            isFromTextFont = !IsInGlyphFont(c);
            BitmapFont font = isFromTextFont ? _textFont : _glyphFont;
            float scaleX = isFromTextFont ? _scaleX : _glyphScaleX;
            float scaleY = isFromTextFont ? _scaleY : _glyphScaleY;
            Vector2 pen = new Vector2(_glyphPenX, 0);
            sourceRectangle = font.GetCharacterRect(_textFont.GetDrawnCharacter(c), 0, ref pen, out FloatRectangle destination,
                out pageIndex, scaleX, scaleY, 1);
            _glyphPenX = pen.X + _addedPerLetter;

            float x = destination.X + lineOffset;
            float aboveBaseline = destination.Y - font.BaselineY * scaleY;
            float baseline = lineTop + _textFont.BaselineY * _scaleY;
            if (isRotated || !_isOnePixelPerTexel)
            {
                return new Vector2(originX, originY) + x * xAxis + (baseline + aboveBaseline) * yAxis;
            }

            int baselinePixel = GetBaselineRow(originY + baseline, _zoom);
            return new Vector2(
                (MathFunctions.RoundToInt(originX * _zoom) + MathFunctions.RoundToInt(x * _zoom)) / _zoom,
                (baselinePixel + MathFunctions.RoundToInt(aboveBaseline * _zoom)) / _zoom);
        }

        private void StartWord(string line, int start, float textPenX)
        {
            _glyphPenX = textPenX;
            float difference = 0;
            int end = start;
            do
            {
                if (end > start)
                {
                    difference += _textFont.GetKerning(line[end - 1], line[end]) * _scaleX - GetKerning(line[end - 1], line[end]);
                }
                if (IsInGlyphFont(line[end]))
                {
                    char drawn = _textFont.GetDrawnCharacter(line[end]);
                    difference += (_textFont.GetCharacterInfo(drawn)?.XAdvance ?? 0) * _scaleX
                        - (_glyphFont.GetCharacterInfo(drawn)?.XAdvance ?? 0) * _glyphScaleX;
                }
                end++;
            }
            while (end < line.Length && !char.IsWhiteSpace(line[start]) && !char.IsWhiteSpace(line[end]));
            _addedPerLetter = difference / (end - start);
        }

        private bool IsInGlyphFont(char c)
        {
            char drawn = _textFont.GetDrawnCharacter(c);
            return drawn != ' ' && _glyphFont.HasCharacter(drawn);
        }

        private float GetKerning(char first, char second) => IsInGlyphFont(first) && IsInGlyphFont(second)
            ? _glyphFont.GetKerning(first, second) * _glyphScaleX
            : _textFont.GetKerning(first, second) * _scaleX;
    }

    /// <summary>
    /// Returns the effective line height in pixels, accounting for font scale and line height multiplier.
    /// </summary>
    public float EffectiveLineHeight(float fontScale = 1, float lineHeightMultiplier = 1) => mLineHeightInPixels * lineHeightMultiplier * fontScale;

    bool _hasGlyphVerticalExtent;
    int _glyphTop;
    int _glyphBottom;

    /// <summary>
    /// The rows, in font pixels from the top of a line, that this font's glyphs can cover: the smallest
    /// distance from the line top and the largest distance to a glyph's bottom over every character. Text
    /// uses it to tell which lines of a clipped block can show (#8503). Kept until the font's characters change.
    /// </summary>
    internal void GetGlyphVerticalExtent(out int top, out int bottom)
    {
        if (!_hasGlyphVerticalExtent)
        {
            // The same rows GetCharacterRect places each glyph in; a glyph with no height draws nothing.
            int minTop = int.MaxValue;
            int maxBottom = int.MinValue;
            for (int i = 0; i < mCharacterInfo.Length; i++)
            {
                BitmapCharacterInfo? info = mCharacterInfo[i];
                if (info == null || info.PixelBottom <= info.PixelTop)
                {
                    continue;
                }
                int distanceFromTop = info.GetPixelDistanceFromTop(mLineHeightInPixels);
                minTop = System.Math.Min(minTop, distanceFromTop);
                maxBottom = System.Math.Max(maxBottom, distanceFromTop + info.PixelBottom - info.PixelTop);
            }
            bool hasGlyphs = minTop <= maxBottom;
            _glyphTop = hasGlyphs ? minTop : 0;
            _glyphBottom = hasGlyphs ? maxBottom : mLineHeightInPixels;
            _hasGlyphVerticalExtent = true;
        }
        top = _glyphTop;
        bottom = _glyphBottom;
    }

    /// <summary>
    /// 
    /// </summary>
    /// <param name="c"></param>
    /// <param name="lineNumber"></param>
    /// <param name="currentCharacterDrawPosition">When passed in, this is the point used to draw the current character. This is used to set the destinationRectangle. This value is modified, increasing the position by XAdvance.</param>
    /// <param name="destinationRectangle"></param>
    /// <param name="pageIndex"></param>
    /// <param name="fontScale"></param>
    /// <param name="lineHeightMultiplier"></param>
    /// <returns></returns>
    /// <exception cref="InvalidOperationException"></exception>
    public Rectangle GetCharacterRect(char c, int lineNumber, ref Vector2 currentCharacterDrawPosition, out FloatRectangle destinationRectangle,
        out int pageIndex, float fontScale = 1, float lineHeightMultiplier = 1) =>
        GetCharacterRect(c, lineNumber, ref currentCharacterDrawPosition, out destinationRectangle, out pageIndex,
            fontScale, fontScale, lineHeightMultiplier);

    // Horizontal placement and advance use scaleX; vertical placement and size use scaleY, so a [Custom]
    // letter with ScaleX != ScaleY sits at the right height in its cell (#6548).
    private Rectangle GetCharacterRect(char c, int lineNumber, ref Vector2 currentCharacterDrawPosition, out FloatRectangle destinationRectangle,
        out int pageIndex, float scaleX, float scaleY, float lineHeightMultiplier)
    {
        if (Texture == null)
        {
            throw new InvalidOperationException("The bitmap font has a null texture so it cannot return a character rectangle");
        }
        BitmapCharacterInfo? characterInfo = GetCharacterInfo(c);

        int sourceLeft = 0;
        int sourceTop = 0;
        int sourceWidth = 0;
        int sourceHeight = 0;

        if(characterInfo != null)
        {
            sourceLeft = characterInfo.PixelLeft;
            sourceTop = characterInfo.PixelTop;
            sourceWidth = characterInfo.PixelRight - sourceLeft;
            sourceHeight = characterInfo.PixelBottom - sourceTop;
        }

        var sourceRectangle = new Rectangle(sourceLeft, sourceTop, sourceWidth, sourceHeight);

        if(characterInfo != null)
        {
            pageIndex = characterInfo.PageNumber;

            int distanceFromTop = characterInfo.GetPixelDistanceFromTop(mLineHeightInPixels);

            // There could be some offset for this character
            int xOffset = 
                characterInfo.XOffsetInPixels;
            //characterInfo.GetPixelXOffset(mLineHeightInPixels);

            // Shift the point by the xOffset, which affects destination (drawing) but does not affect the advance of the position for the next letter
            currentCharacterDrawPosition.X += xOffset * scaleX;
            currentCharacterDrawPosition.Y = GetCharacterTop(lineNumber, distanceFromTop, scaleY, lineHeightMultiplier);
            destinationRectangle = new FloatRectangle(currentCharacterDrawPosition.X, currentCharacterDrawPosition.Y, sourceWidth * scaleX, sourceHeight * scaleY);

            // Shift it back now that we have the destinationRectangle
            currentCharacterDrawPosition.X -= xOffset * scaleX;
            currentCharacterDrawPosition.X += characterInfo.XAdvance * scaleX;
        }
        else
        {
            pageIndex = 0;
            destinationRectangle = new FloatRectangle(currentCharacterDrawPosition.X, currentCharacterDrawPosition.Y, 0, 0);
        }



        return sourceRectangle;
    }

    private float GetCharacterTop(int lineNumber, int distanceFromTop, float fontScale = 1, float lineHeightMultiplier = 1)
    {
        return lineNumber * EffectiveLineHeight(fontScale, lineHeightMultiplier) + distanceFromTop * fontScale;
    }

    /// <inheritdoc cref="GetRequiredWidthAndHeight(List{string}, out int, out int, List{int}?)"/>
    public void GetRequiredWidthAndHeight(IEnumerable<string> lines, out int requiredWidth, out int requiredHeight)
    {
        GetRequiredWidthAndHeight(lines, out requiredWidth, out requiredHeight, null);
    }

    /// <inheritdoc cref="GetRequiredWidthAndHeight(List{string}, out int, out int, List{int}?)"/>
    /// <remarks>List overload so a concrete List (e.g. Text.WrappedText) avoids boxing the enumerator the
    /// IEnumerable overload's foreach allocates each call.</remarks>
    public void GetRequiredWidthAndHeight(List<string> lines, out int requiredWidth, out int requiredHeight)
    {
        GetRequiredWidthAndHeight(lines, out requiredWidth, out requiredHeight, null);
    }

    /// <summary>
    /// Returns the width and height required to render the argument line of text, with no upper limit.
    /// Only the texture <see cref="RenderToTexture2D(List{string}, HorizontalAlignment, SystemManagers?, Texture2D?, object, int?, float)"/>
    /// makes is limited to <see cref="MaxRenderTargetSize"/>.
    /// </summary>
    /// <param name="lines">The lines of text, where each entry is one line of text.</param>
    /// <param name="requiredWidth">The required width returned by this method.</param>
    /// <param name="requiredHeight">The required height returned by this method.</param>
    /// <param name="widths">The widths of the individual lines.</param>
    public void GetRequiredWidthAndHeight(List<string> lines, out int requiredWidth, out int requiredHeight, List<int>? widths)
    {
        GetRequiredWidthAndHeight((IReadOnlyList<string>)lines, out requiredWidth, out requiredHeight, widths);
    }

    /// <inheritdoc cref="GetRequiredWidthAndHeight(List{string}, out int, out int, List{int}?)"/>
    public void GetRequiredWidthAndHeight(IEnumerable<string> lines, out int requiredWidth, out int requiredHeight, List<int>? widths)
    {
        GetRequiredWidthAndHeight(lines as IReadOnlyList<string> ?? new List<string>(lines),
            out requiredWidth, out requiredHeight, widths);
    }

    // Indexes the list rather than using foreach, which would box the enumerator on every call.
    private void GetRequiredWidthAndHeight(IReadOnlyList<string> lines, out int requiredWidth, out int requiredHeight, List<int>? widths)
    {
        requiredWidth = 0;
        requiredHeight = 0;

        for (int i = 0; i < lines.Count; i++)
        {
            requiredHeight += LineHeightInPixels;

            int lineWidth = MeasureString(lines[i]);
            widths?.Add(lineWidth);
            requiredWidth = System.Math.Max(lineWidth, requiredWidth);
        }

        if (requiredWidth != 0 && mOutlineThickness != 0)
        {
            requiredWidth += mOutlineThickness * 2;
        }
    }

    /// <summary>
    /// Returns the number of pixels (horizontally) required to render the argument string.
    /// </summary>
    /// <param name="line">The line of text.</param>
    /// <param name="horizontalMeasurementStyle">How to measure the last letter in the line. This can be used
    /// to adjust whether the last letter should be trimmed according to its width, or if it should advance using XAdvance.
    /// TrimRight trims the advance and uses the PixelRight-PixelLeft value to determine the last letter's width.
    /// Full uses the letter's XAdvance to determine the last letter's width.</param>
    /// <returns>The number of pixels needed to render this text horizontally.</returns>
    public int MeasureString(string line, HorizontalMeasurementStyle horizontalMeasurementStyle = HorizontalMeasurementStyle.TrimRight) =>
        MeasureString(line.AsSpan(), horizontalMeasurementStyle);

    /// <inheritdoc cref="MeasureString(string, HorizontalMeasurementStyle)"/>
    /// <remarks>Measures the characters in place, so a word inside a longer string needs no string of its own (#6420).</remarks>
    public int MeasureString(ReadOnlySpan<char> line, HorizontalMeasurementStyle horizontalMeasurementStyle = HorizontalMeasurementStyle.TrimRight)
    {
        int toReturn = 0;
        for (int i = 0; i < line.Length; i++)
        {
            char character = line[i];
            BitmapCharacterInfo? characterInfo = GetCharacterInfo(character);

            if (i > 0)
            {
                toReturn += GetKerning(line[i - 1], character);
            }

            if (characterInfo != null)
            {
                bool isLast = i == line.Length - 1 ||
                    i == line.Length - 2 && MandatoryLineBreak.IsBreak(line[i + 1]);

                // April 14, 2025
                // It looks like the
                // code here is written
                // to respect the texture
                // width of the last character
                // rather than the XAdvance. This
                // might be so that icons sit snug
                // against the end of their line of
                // of text.
                // The last glyph is trimmed to its pixel extent (instead of its full XAdvance) only in
                // TrimRight mode. Full always uses XAdvance for the last glyph — including a trailing
                // space — matching its documented contract, so a run measured with Full advances exactly
                // as it renders. That is required when a line is measured run-by-run for inline styling:
                // an interior run ending in a space must keep that space's advance or the line is
                // under-measured, leaving a RelativeToChildren container too narrow (#3520).
                bool trimLastGlyph = isLast &&
                    horizontalMeasurementStyle == HorizontalMeasurementStyle.TrimRight &&
                    // Texture null shouldn't happen in real dev (it is checked for in unit tests);
                    // whitespace has no glyph pixels, so it is trimmed whether or not a texture is present.
                    (Texture != null || char.IsWhiteSpace(character));

                // A mandatory line break has no width, otherwise a line ending in one would be wider.
                if (MandatoryLineBreak.IsBreak(character))
                {
                    continue;
                }
                if (trimLastGlyph)
                {
                    toReturn += (characterInfo.PixelRight - characterInfo.PixelLeft) + characterInfo.XOffsetInPixels;
                }
                else
                {
                    toReturn += characterInfo.XAdvance;
                }
            }
        }
        return toReturn;
    }


    /// <summary>
    /// Adjusts characters '1' through '9' to have the same XAdvance as '0',
    /// centering each glyph within the uniform advance width. Useful for
    /// counters, clocks, and scoreboards where digits should not shift horizontally.
    /// </summary>
    public void MakeNumbersMonospaced()
    {
        var character0 = GetCharacterInfo('0');
        if (character0 == null)
        {
            // The font has no characters at all.
            return;
        }

        int characterIndex = (int)'1';

        for (int i = characterIndex; i <= (int)'9'; i++)
        {
            // A missing digit shares the placeholder glyph, which must not be resized.
            if (!HasCharacter(i))
            {
                continue;
            }
            var characterInfo = Characters[i];

            var xAdvanceDifference = character0.XAdvance - characterInfo.XAdvance;

            characterInfo.XAdvance = character0.XAdvance;
            characterInfo.XOffsetInPixels += (int)(xAdvanceDifference / 2);
        }


    }


    #region Private Methods

    private BitmapCharacterInfo FillBitmapCharacterInfo(
        FontFileCharLine charInfo, 
        int textureWidth, 
        int textureHeight,
        int lineHeightInPixels)
    {
        var tuLeft = charInfo.X / (float)textureWidth;
        var tvTop = charInfo.Y / (float)textureHeight;

        return new BitmapCharacterInfo
        {
            TULeft = tuLeft,
            TVTop = tvTop,
            TURight = tuLeft + charInfo.Width / (float)textureWidth,
            TVBottom = tvTop + charInfo.Height / (float)textureHeight,
            PixelLeft = charInfo.X,
            PixelTop = charInfo.Y,
            PixelRight = charInfo.X + charInfo.Width,
            PixelBottom = charInfo.Y + charInfo.Height,
            DistanceFromTopOfLine = 2 * charInfo.YOffset / (float)lineHeightInPixels,
            ScaleX = charInfo.Width / (float)lineHeightInPixels,
            ScaleY = charInfo.Height / (float)lineHeightInPixels,
            Spacing = 2 * charInfo.XAdvance / (float)lineHeightInPixels,
            XAdvance = charInfo.XAdvance,
            //XOffset = 2 * charInfo.XOffset / (float)lineHeightInPixels,
            XOffsetInPixels = charInfo.XOffset,
            PageNumber = charInfo.Page,
        };
    }

    #endregion

    #endregion

    public void Dispose()
    {
        if (IsDisposed)
        {
            return;
        }
        IsDisposed = true;
        Disposed?.Invoke();

        if (_ownsTextures)
        {
            // Issue #4364: only a font built directly from pre-generated textures (see _ownsTextures)
            // owns them exclusively -- string-path fonts share theirs through LoaderManager's cache,
            // which still handles disposing those.
            foreach (Texture2D? texture in mTextures)
            {
                texture?.Dispose();
            }
            ShadowFont?.Dispose();
        }
    }

    public override string? ToString()
    {
        return mFontFile;
    }


}
