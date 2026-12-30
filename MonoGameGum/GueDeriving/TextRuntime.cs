using Gum.DataTypes;
#if RAYLIB
using Gum.Renderables;
using RaylibGum.Helpers;
using RaylibGum.Renderables;
// This file (via Gum/Wireframe/CustomSetPropertyOnRenderable.cs, RAYLIB-namespaced) is the same
// shared dispatcher source XNALIKE compiles, just under a different namespace -- see that file's
// own #if RAYLIB/#else namespace switch.
using CustomSetPropertyOnRenderableType = RaylibGum.Renderables.CustomSetPropertyOnRenderable;
using RunFont = Raylib_cs.Font;
using GrowableFontCreator = RaylibGum.Renderables.IGrowableRaylibFontCreator;
#elif SKIA
using SkiaGum;
using SkiaGum.Helpers;
using SkiaSharp;
using CustomSetPropertyOnRenderableType = SkiaGum.CustomSetPropertyOnRenderable;
#else
using Gum.Graphics;
using Gum.RenderingLibrary;
using CustomSetPropertyOnRenderableType = Gum.Wireframe.CustomSetPropertyOnRenderable;
using RunFont = RenderingLibrary.Graphics.BitmapFont;
using GrowableFontCreator = RenderingLibrary.Graphics.Fonts.IGrowableFontCreator;
#endif
using Gum.Forms.Data;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Graphics.Fonts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

#if RAYLIB
using Raylib_cs;
#elif SKIA
using Color = SkiaSharp.SKColor;
#else
using Color = Microsoft.Xna.Framework.Color;
#endif

#if FRB
namespace MonoGameGum.GueDeriving;
#else
namespace Gum.GueDeriving;
#endif

/// <summary>
/// A visual text element which can display a string.
/// </summary>
public class TextRuntime : InteractiveGue, ILocalizedTextTarget
{
    Text? _containedText;
    Text ContainedText
    {
        get
        {
            if (_containedText == null)
            {
                _containedText = (Text?)this.RenderableComponent
                    ?? throw new System.InvalidOperationException(
                        "This TextRuntime has no Text renderable. It was created with fullInstantiation: false and none was assigned.");
#if XNALIKE || RAYLIB
                _containedText.OnPreRender = UpdateAutomaticFontOversampling;
                _containedText.OnGlyphGrowthCheck = CheckAndGrowFont;
                _containedText.OnEllipsisAdded = CheckAndGrowEllipsis;
#endif
            }
            return _containedText;
        }
    }

#if !RAYLIB && !SKIA
    /// <summary>
    /// The XNA blend state used when rendering the text. This controls how
    /// color and alpha values blend with the background.
    /// </summary>
    public Microsoft.Xna.Framework.Graphics.BlendState? BlendState
    {
        get => ContainedText.BlendState.ToXNA();
        set
        {
            ContainedText.BlendState = value.ToGum();
            NotifyPropertyChanged();
            NotifyPropertyChanged(nameof(Blend));
        }
    }
#endif

    /// <summary>
    /// The Gum-specific Blend mode for the text. Null means "use the renderer's current
    /// blend mode" (typically alpha blending).
    /// </summary>
    public Gum.RenderingLibrary.Blend? Blend
    {
        get
        {
#if XNALIKE
            return Gum.RenderingLibrary.BlendExtensions.ToBlend(ContainedText.BlendState);
#else
            // RAYLIB and SKIA renderables expose Blend directly (no XNA BlendState to translate).
            return ContainedText.Blend;
#endif
        }
        set
        {
#if XNALIKE
            if (value.HasValue)
            {
                BlendState = value.Value.ToBlendState().ToXNA();
            }
            // NotifyPropertyChanged handled by BlendState:
#else
            ContainedText.Blend = value;
            NotifyPropertyChanged();
#endif
        }
    }

    /// <summary>
    /// The red component of the text color. Ranges from 0 to 255.
    /// </summary>
    public int Red
    {
        get => ContainedText.Red;
        set
        {
            ContainedText.Red = value;
            ReportTypedPropertyChanged(nameof(Red));
        }
    }

    /// <summary>
    /// The green component of the text color. Ranges from 0 to 255.
    /// </summary>
    public int Green
    {
        get => ContainedText.Green;
        set
        {
            ContainedText.Green = value;
            ReportTypedPropertyChanged(nameof(Green));
        }
    }

    /// <summary>
    /// The blue component of the text color. Ranges from 0 to 255.
    /// </summary>
    public int Blue
    {
        get => ContainedText.Blue;
        set
        {
            ContainedText.Blue = value;
            ReportTypedPropertyChanged(nameof(Blue));
        }
    }

    /// <summary>
    /// The alpha (opacity) component of the text color. Ranges from 0 (fully transparent) to 255 (fully opaque).
    /// </summary>
    public int Alpha
    {
        get => ContainedText.Alpha;
        set
        {
            ContainedText.Alpha = value;
            ReportTypedPropertyChanged(nameof(Alpha));
        }
    }

    /// <summary>
    /// Gets or sets the color used to render the text. This includes color and alpha (opacity) components.
    /// </summary>
    public Color Color
    {
        get => ContainedText.Color.ToUserColor();
        set
        {
            ContainedText.Color = value.ToContainerColor();
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The horizontal alignment of the text within its bounding box.
    /// </summary>
    public HorizontalAlignment HorizontalAlignment
    {
        get => ContainedText.HorizontalAlignment;
        set
        {
            ContainedText.HorizontalAlignment = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The vertical alignment of the text within its bounding box.
    /// </summary>
    public VerticalAlignment VerticalAlignment
    {
        get => ContainedText.VerticalAlignment;
        set
        {
            ContainedText.VerticalAlignment = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The maximum number of characters to display visually. Characters beyond this count
    /// are hidden but remain in the text string. This is a display-only
    /// property useful for typewriter-style effects where text prints out letter-by-letter.
    /// </summary>
    public int? MaxLettersToShow
    {
        get => ContainedText.MaxLettersToShow;
        set
        {
            ContainedText.MaxLettersToShow = value;
            NotifyPropertyChanged();
        }
    }


    /// <summary>
    /// The maximum number of lines to display. This can be used to
    /// limit how many lines of text are displayed at one time.
    /// </summary>
    public int? MaxNumberOfLines
    {
        get => ContainedText.MaxNumberOfLines;
        set
        {
            if (value != MaxNumberOfLines)
            {
                ContainedText.MaxNumberOfLines = value;
                NotifyPropertyChanged();
                UpdateLayout();
            }
        }
    }

#if RAYLIB
    /// <summary>
    /// The concrete font object currently active on this text -- whatever <see cref="Font"/>/
    /// <see cref="FontSize"/> resolved to, or an explicitly assigned override. Same concept as
    /// XNALIKE's and Skia's <c>Typeface</c>, typed to this backend's own font representation.
    /// </summary>
    public Font Typeface
    {
        get => ContainedText.Font;
        set
        {
            ContainedText.Font = value;
            NotifyPropertyChanged();
            UpdateLayout();
        }
    }

    [Obsolete("Use Typeface instead.")]
    public Font CustomFont
    {
        get => Typeface;
        set => Typeface = value;
    }
#elif SKIA
    /// <inheritdoc cref="Typeface"/>
    public SKTypeface? Typeface
    {
        get => ContainedText.Typeface;
        set
        {
            if (value != Typeface)
            {
                ContainedText.Typeface = value;
                NotifyPropertyChanged();
                UpdateLayout();
            }
        }
    }
#else
    /// <summary>
    /// The concrete font object currently active on this text -- whatever <see cref="Font"/>/
    /// <see cref="FontSize"/> resolved to, or an explicitly assigned override. Same concept as
    /// Raylib's and Skia's <c>Typeface</c>, typed to this backend's own font representation.
    /// </summary>
    public BitmapFont? Typeface
    {
        get => ContainedText.BitmapFont;
        set
        {
            if (value != Typeface)
            {
                ContainedText.BitmapFont = value;
                NotifyPropertyChanged();
                UpdateLayout();
            }
        }
    }

    [Obsolete("Use Typeface instead.")]
    public BitmapFont? BitmapFont
    {
        get => Typeface;
        set => Typeface = value;
    }
#endif

#if RAYLIB || XNALIKE
    /// <summary>
    /// A multiplier used when rendering the text. The default value is 1.0.
    /// </summary>
    /// <remarks>
    /// Setting this value to a value other than 1 scales the text accordingly. This is
    /// a scalue value applied to the existing font, so a value larger than 1 can result
    /// in the font appearing pixellated.
    ///
    /// Since this value does not affect the underlying Font, it can be changed without
    /// requiring a dedicated font asset.
    /// </remarks>
#else
    /// <summary>
    /// A multiplier used when rendering the text. The default value is 1.0.
    /// </summary>
#endif
    public float FontScale
    {
        get => ContainedText.FontScale;
        set
        {
            if (value != FontScale)
            {
                ContainedText.FontScale = value;
                NotifyPropertyChanged();
                UpdateLayout();
            }
        }
    }

    public float LineHeightMultiplier
    {
        get => ContainedText.LineHeightMultiplier;
        set
        {
            if (value != LineHeightMultiplier)
            {
                ContainedText.LineHeightMultiplier = value;
                NotifyPropertyChanged();
                UpdateLayout();
            }
        }
    }

    /// <summary>
    /// Pixels added between each pair of adjacent letters on a line, scaled by the font scale. Negative values
    /// tighten the text. No spacing is added after the last letter of a line.
    /// </summary>
    public float LetterSpacing
    {
        get => ContainedText.LetterSpacing;
        set
        {
            if (value != LetterSpacing)
            {
                ContainedText.LetterSpacing = value;
                NotifyPropertyChanged();
                UpdateLayout();
            }
        }
    }

    bool useCustomFont;
    /// <summary>
    /// Whether to use the CustomFontFile to determine the font value. 
    /// If false, then the font is determiend by looking for an existing
    /// font based on:
    /// * Font
    /// * FontSize
    /// * IsItalic
    /// * IsBold
    /// * UseFontSmoothing
    /// * OutlineThickness
    /// * HasDropshadow and dropshadow fields (when <see cref="HasDropshadow"/> is true)
    /// </summary>
    public bool UseCustomFont
    {
        get { return useCustomFont; }
        set { useCustomFont = value; UpdateToFontValues(); NotifyPropertyChanged(); }
    }

    string? customFontFile;
    /// <summary>
    /// Specifies the name of the custom font. This can be specified relative to
    /// FileManager.RelativeDirectory, which is the Content folder for code-only projects,
    /// or the folder containing the .gumx project if loading a Gum project. Accepts either
    /// a pre-baked <c>.fnt</c> atlas (loaded directly) or a <c>.ttf</c>/<c>.otf</c> source
    /// (baked via the same bmfont.exe/KernSmith cascade <see cref="Font"/>-as-path uses, on
    /// XNA-like backends; raylib resolves TTF natively regardless of extension).
    /// </summary>
    public string? CustomFontFile
    {
        get { return customFontFile; }
        set { customFontFile = value; UpdateToFontValues(); NotifyPropertyChanged(); }
    }

    string? font;
    /// <summary>
    /// The font name, such as "Arial", which is used to load fonts from
    /// </summary>
    public string? Font
    {
        get => FontFamily;
        set
        {
            FontFamily = value;
            NotifyPropertyChanged();
        }
    }

    /// <summary>
    /// The font name, such as "Arial", which is used to load fonts from
    /// </summary>
    public string? FontFamily
    {
        get { return font; }
        set { font = value; UpdateToFontValues(); }
    }

    float fontSize;
    public float FontSize
    {
        get { return fontSize; }
        set { fontSize = value; UpdateToFontValues(); ReportTypedPropertyChanged(nameof(FontSize)); }
    }

    bool isItalic;
    public bool IsItalic
    {
        get => isItalic;
        set { isItalic = value; UpdateToFontValues(); ReportTypedPropertyChanged(nameof(IsItalic)); }
    }

#if SKIA
    float _boldWeight = 1;
    /// <summary>
    /// Gets or sets the weight multiplier for bold text rendering.
    /// A value of 1.0 represents regular weight, while higher values
    /// increase the thickness of strokes (e.g., 1.5 for bold).
    /// </summary>
    /// <remarks>
    /// Skia-only: MonoGame/Raylib bake <see cref="IsBold"/> into the font atlas at generation time
    /// (no runtime scalar exists). KernSmith's underlying generator does have a variable-font weight
    /// axis (<c>VariationAxes["wght"]</c>) that could unlock a continuous weight there too, but Gum's
    /// generator mapping doesn't wire it up -- not currently planned; no user demand for it (issue #3708).
    /// </remarks>
    public float BoldWeight
    {
        get => _boldWeight;
        set
        {
            _boldWeight = value;
            ChangeRenderableAndUpdateLayout((text: ContainedText, value), static state => state.text.BoldWeight = state.value);
        }
    }

    public bool IsBold
    {
        get => _boldWeight > 1;
        set { BoldWeight = value ? 1.5f : 1f; ReportTypedPropertyChanged(nameof(IsBold)); }
    }
#else
    bool isBold;
    public bool IsBold
    {
        get => isBold;
        set { isBold = value; UpdateToFontValues(); ReportTypedPropertyChanged(nameof(IsBold)); }
    }
#endif

    // Not sure if we need to make this a public value, but we do need to store it
    // Update - yes we do need this to be public so it can be assigned in codegen:
    bool useFontSmoothing = true;
    public bool UseFontSmoothing
    {
        get { return useFontSmoothing; }
        set { useFontSmoothing = value; UpdateToFontValues(); NotifyPropertyChanged(); }
    }

    int outlineThickness;
    public int OutlineThickness
    {
        get { return outlineThickness; }
        set { outlineThickness = value; UpdateToFontValues(); ReportTypedPropertyChanged(nameof(OutlineThickness)); }
    }

#if SKIA
    // Defaults to opaque black (not default(Color), which is fully transparent) to match
    // SkiaGum.Text's own constructor default -- UpdateFonts pushes this to the contained Text
    // unconditionally whenever UpdateToFontValues runs, including as a side effect of setting only
    // OutlineThickness, so an uninitialized transparent default silently clobbered Text's halo
    // color and made RichTextKit's `Style.HaloColor != SKColor.Empty` gate skip the halo draw
    // entirely (issue #4077).
    Color _outlineColor = SkiaSharp.SKColors.Black;
    /// <summary>
    /// The color of the outline drawn when <see cref="OutlineThickness"/> is greater than zero.
    /// Skia-only: MonoGame/Raylib bake the outline into the font atlas at generation time and expose
    /// no runtime outline-color concept, so there is no cross-backend property to mirror. Not
    /// currently planned for XNALIKE/Raylib; no user demand for it (issue #3708).
    /// </summary>
    public Color OutlineColor
    {
        get => _outlineColor;
        set { _outlineColor = value; UpdateToFontValues(); }
    }
#endif

    bool hasDropshadow;
    /// <summary>
    /// When true, KernSmith bakes a drop shadow into the font atlas using the dropshadow fields below.
    /// </summary>
    public bool HasDropshadow
    {
        get => hasDropshadow;
        set
        {
            if (value && !hasDropshadow)
            {
                SeedDefaultDropshadowIfUnset();
            }

            hasDropshadow = value;
            UpdateToFontValues();
            ApplyDropshadowToRenderable();
            NotifyPropertyChanged();
        }
    }

    byte dropshadowRed;
    byte dropshadowGreen;
    byte dropshadowBlue;
    byte dropshadowAlpha = 180;

    /// <summary>
    /// Color of the baked glyph drop shadow. Alpha is decomposed into KernSmith opacity at generation time.
    /// </summary>
    public Color DropshadowColor
    {
        get => new Color(dropshadowRed, dropshadowGreen, dropshadowBlue, dropshadowAlpha);
        set
        {
#if SKIA
            dropshadowRed = value.Red;
            dropshadowGreen = value.Green;
            dropshadowBlue = value.Blue;
            dropshadowAlpha = value.Alpha;
#else
            dropshadowRed = value.R;
            dropshadowGreen = value.G;
            dropshadowBlue = value.B;
            dropshadowAlpha = value.A;
#endif
            UpdateToFontValues();
            ApplyDropshadowToRenderable();
            NotifyPropertyChanged();
        }
    }

    public int DropshadowRed
    {
        get => dropshadowRed;
        set { dropshadowRed = (byte)value; UpdateToFontValues(); ApplyDropshadowToRenderable(); NotifyPropertyChanged(); }
    }

    public int DropshadowGreen
    {
        get => dropshadowGreen;
        set { dropshadowGreen = (byte)value; UpdateToFontValues(); ApplyDropshadowToRenderable(); NotifyPropertyChanged(); }
    }

    public int DropshadowBlue
    {
        get => dropshadowBlue;
        set { dropshadowBlue = (byte)value; UpdateToFontValues(); ApplyDropshadowToRenderable(); NotifyPropertyChanged(); }
    }

    public int DropshadowAlpha
    {
        get => dropshadowAlpha;
        set { dropshadowAlpha = (byte)value; UpdateToFontValues(); ApplyDropshadowToRenderable(); NotifyPropertyChanged(); }
    }

    float dropshadowOffsetX;
    public float DropshadowOffsetX
    {
        get => dropshadowOffsetX;
        set { dropshadowOffsetX = value; UpdateToFontValues(); ApplyDropshadowToRenderable(); NotifyPropertyChanged(); }
    }

    float dropshadowOffsetY;
    public float DropshadowOffsetY
    {
        get => dropshadowOffsetY;
        set { dropshadowOffsetY = value; UpdateToFontValues(); ApplyDropshadowToRenderable(); NotifyPropertyChanged(); }
    }

    float dropshadowBlur;
    /// <summary>
    /// Blur radius for the baked drop shadow, passed to KernSmith as a single scalar.
    /// </summary>
    /// <remarks>
    /// On Skia this also seeds <c>DropshadowBlurX</c>/<c>DropshadowBlurY</c> equally,
    /// so callers that only ever set this scalar keep behaving the same as before those per-axis
    /// properties existed. Set the per-axis properties explicitly to diverge the two.
    /// </remarks>
    public float DropshadowBlur
    {
        get => dropshadowBlur;
        set
        {
            dropshadowBlur = Math.Max(0f, value);
#if SKIA
            _dropshadowBlurX = dropshadowBlur;
            _dropshadowBlurY = dropshadowBlur;
#endif
            UpdateToFontValues();
            NotifyPropertyChanged();
        }
    }

#if SKIA
    float _dropshadowBlurX;
    /// <summary>
    /// Skia-only independent horizontal blur axis for the drop shadow. Setting <see cref="DropshadowBlur"/>
    /// seeds this and <see cref="DropshadowBlurY"/> equally; set this explicitly to diverge the two,
    /// which the XNALIKE/Raylib baked shadow can't do. Not currently planned for XNALIKE/Raylib; no
    /// user demand for it (issue #3708).
    /// </summary>
    public float DropshadowBlurX
    {
        get => _dropshadowBlurX;
        set { _dropshadowBlurX = value; UpdateToFontValues(); }
    }

    float _dropshadowBlurY;
    /// <inheritdoc cref="DropshadowBlurX"/>
    public float DropshadowBlurY
    {
        get => _dropshadowBlurY;
        set { _dropshadowBlurY = value; UpdateToFontValues(); }
    }
#endif

    /// <summary>
    /// Applies the first-enable defaults for baked shadow so toggling <see cref="HasDropshadow"/>
    /// on at runtime produces a visible dark shadow without further setup.
    /// </summary>
    void SeedDefaultDropshadowIfUnset()
    {
        if (dropshadowOffsetX == 0f && dropshadowOffsetY == 0f && dropshadowBlur == 0f)
        {
            dropshadowOffsetY = 3f;
            dropshadowBlur = 2f;
#if SKIA
            _dropshadowBlurX = dropshadowBlur;
            _dropshadowBlurY = dropshadowBlur;
#endif
        }
    }

    /// <summary>
    /// Issues #4001/#4057: forwards the dropshadow color/offset to the Text renderable so the runtime
    /// draws the shadow as a second (offset, independently tinted) pass under the glyphs. Skia renders
    /// its own blurred shadow instead, so this is XNALIKE/Raylib-only.
    /// </summary>
    void ApplyDropshadowToRenderable()
    {
#if XNALIKE || RAYLIB
        ContainedText.HasDropshadow = HasDropshadow;
        ContainedText.DropshadowColor = DropshadowColor.ToContainerColor();
        ContainedText.DropshadowOffsetX = DropshadowOffsetX;
        ContainedText.DropshadowOffsetY = DropshadowOffsetY;
#endif
    }

#if !FRB
    /// <summary>
    /// Copies font-generation fields (including dropshadow) onto a <c>RenderingLibrary.Graphics.Fonts.BmfcSave</c>
    /// for KernSmith or disk-cache font creation.
    /// </summary>
    internal void CopyFontGenerationFieldsTo(BmfcSave bmfcSave, string? resolvedFontFilePath)
    {
        bmfcSave.FontSize = FontSize;
        bmfcSave.OutlineThickness = OutlineThickness;
        bmfcSave.UseSmoothing = UseFontSmoothing;
        bmfcSave.IsItalic = IsItalic;
        bmfcSave.IsBold = IsBold;
        bmfcSave.HasDropshadow = HasDropshadow;
        bmfcSave.DropshadowOffsetX = DropshadowOffsetX;
        bmfcSave.DropshadowOffsetY = DropshadowOffsetY;
        bmfcSave.DropshadowBlur = DropshadowBlur;
        bmfcSave.DropshadowRed = dropshadowRed;
        bmfcSave.DropshadowGreen = dropshadowGreen;
        bmfcSave.DropshadowBlue = dropshadowBlue;
        bmfcSave.DropshadowAlpha = dropshadowAlpha;
        // The path hash in the cache name comes from the path as typed (#6007); callers that resolve
        // the path to an absolute one before the generator sees it override FontFileAsReferenced.
        bmfcSave.IncludePathHashInCacheName = Gum.Managers.ObjectFinder.Self.GumProjectSave?.UsesPathHashedFontCacheNames == true;
        bmfcSave.FontFileAsReferenced = resolvedFontFilePath;

        if (resolvedFontFilePath != null)
        {
            bmfcSave.FontFile = resolvedFontFilePath;
            bmfcSave.FontName = System.IO.Path.GetFileNameWithoutExtension(resolvedFontFilePath);
        }
        else
        {
            // An unset Font (AssignFontInConstructor = false) keeps the BmfcSave default family.
            if (Font != null)
            {
                bmfcSave.FontName = Font;
            }
            bmfcSave.FontFile = null;
        }
    }

    /// <summary>
    /// Gets the FontCache file name for the current font property tuple, including dropshadow when enabled.
    /// </summary>
    internal string GetFontCacheFileName(string? fontFilePath)
    {
        // Callers either pass a font file path (which takes priority over Font) or check Font first.
        return BmfcSave.GetFontCacheFileNameFor(
            FontSize,
            Font ?? string.Empty,
            OutlineThickness,
            UseFontSmoothing,
            IsItalic,
            IsBold,
            fontFilePath,
            HasDropshadow,
            DropshadowOffsetX,
            DropshadowOffsetY,
            DropshadowBlur,
            dropshadowRed,
            dropshadowGreen,
            dropshadowBlue,
            dropshadowAlpha,
            includePathHash: Gum.Managers.ObjectFinder.Self.GumProjectSave?.UsesPathHashedFontCacheNames == true);
    }

#if XNALIKE || RAYLIB
    /// <summary>
    /// Builds the <see cref="BmfcSave"/> for an in-memory bake or growth of this text's font at
    /// <paramref name="fontSize"/>, from the same settings as the native font (project ranges and
    /// spacing included, issue #9215). BmfcSave's own 512x256 output default is sized for a small disk
    /// cache file and would cap an in-memory font at a handful of glyphs; see
    /// <see cref="MaxInMemoryFontAtlasSize"/>.
    /// </summary>
    BmfcSave CreateInMemoryBmfcSave(float fontSize)
    {
        string? fontFilePath = BmfcSave.ResolveTtfSourcePath(UseCustomFont, CustomFontFile, Font);
        return ToInMemorySize(CustomSetPropertyOnRenderableType.BuildFontSyncBmfcSave(this, fontFilePath), fontSize);
    }

    // normalFont at fontSize, looking like normalFont once drawn back at its size.
    BmfcSave ToInMemorySize(BmfcSave normalFont, float fontSize)
    {
        BmfcSave bmfcSave = normalFont.AtSize(fontSize);
        bmfcSave.OutputWidth = MaxInMemoryFontAtlasSize;
        bmfcSave.OutputHeight = MaxInMemoryFontAtlasSize;
        return bmfcSave;
    }

    /// <summary>
    /// The size layout measures this text's normal font at: <see cref="FontSize"/> times GlobalFontScale, or only
    /// FontSize when no font of that size could be found and the text is stretched. Oversampling goes up from this
    /// size, so the font that is drawn always matches the one that is measured.
    /// </summary>
    float LayoutFontSize => FontSize * ContainedText.GlobalFontScaleInFont;

    /// <summary>
    /// Regenerates this text's font at <paramref name="oversampleRatio"/> times <see cref="FontSize"/>
    /// times GlobalFontScale (see <see cref="LayoutFontSize"/>; never <see cref="FontScale"/>, issue #9195) via
    /// <see cref="CustomSetPropertyOnRenderableType.InMemoryFontCreator"/>, then compensates with
    /// the contained Text's internal-only <see cref="Text.OversampleCompensationScale"/> so the
    /// on-screen size is unchanged -- the glyphs are just rasterized at a higher pixel density
    /// (issue #4302). Unlike the compensation this replaced, it composes with the public
    /// <see cref="FontScale"/> instead of overwriting it (issue #4317), so a caller's own FontScale
    /// (including inline [FontScale] BBCode runs, XNALIKE only -- see the Raylib-side gap noted on
    /// <see cref="Text.OversampleCompensationScale"/>) keeps working while oversampling is active.
    /// </summary>
    /// <param name="oversampleRatio">How many times FontSize times GlobalFontScale to rasterize
    /// the font, e.g. the current effective camera/layer zoom. Requested as an exact fraction --
    /// KernSmith's rasterizer has fractional precision (see issue #4304), so this is not rounded. Below 1
    /// rasterizes below FontSize; the raster is clamped to 1 px.</param>
    /// <returns>
    /// True if the font was regenerated. False if <see cref="UseFontOversampling"/> is off,
    /// <paramref name="oversampleRatio"/> is not positive, or nothing could supply the raster size:
    /// no in-memory font creator is registered (Raylib), or the creator could not build it and the
    /// project's FontCache has no pre-built font at that size (MonoGame, KNI, FNA; issue #7157).
    /// </returns>
    public bool RegenerateOversampledFont(float oversampleRatio)
    {
        if (oversampleRatio <= 0)
        {
            return false;
        }

        return RegenerateOversampledFontAtRasterSize(GetOversampleRasterFontSize(oversampleRatio), oversampleRatio);
    }

    // Issues #8035 and #9436: what the creator could not supply, for the rest of the run. Automatic
    // oversampling asks every frame for every zoomed text, so without this each would call the creator and
    // report the same error per frame. A creator that throws cannot find the font at all, so the family is
    // remembered (GetOversampleFamilyKey). A creator that returns null, or on raylib finds the font too large for
    // the GPU, may only lack that size, so the exact font is remembered (GetOversampleFontKey). A failed family
    // still looks in FontCache once per exact font. Valued by the creator version it failed under; assigning
    // InMemoryFontCreator bumps the version, which makes every entry stale. The text keeps the font it has meanwhile.
    static readonly Dictionary<string, int> _oversampleFailures = new(StringComparer.OrdinalIgnoreCase);

    // The raster size this text last failed to get and the creator version it failed under, so holding
    // the zoom still does not even rebuild the BmfcSave to look it up in _oversampleFailures.
    (float RasterFontSize, int CreatorVersion)? _failedOversample;

    static string GetOversampleFamilyKey(BmfcSave bmfcSave) => bmfcSave.FontFile ?? bmfcSave.FontName;

    static string GetOversampleFontKey(BmfcSave bmfcSave) =>
        $"{GetOversampleFamilyKey(bmfcSave)}|{bmfcSave.FontCacheFileName}";

    static bool IsOversampleFailureRemembered(string key)
    {
        lock (_oversampleFailures)
        {
            return _oversampleFailures.TryGetValue(key, out int version)
                && version == CustomSetPropertyOnRenderableType.InMemoryFontCreatorVersion;
        }
    }

    static void RememberOversampleFailure(string key, int creatorVersion)
    {
        lock (_oversampleFailures)
        {
            _oversampleFailures[key] = creatorVersion;
        }
    }

    static void HandleOversampleCreatorException(BmfcSave bmfcSave, int creatorVersion, Exception exception)
    {
        RememberOversampleFailure(GetOversampleFamilyKey(bmfcSave), creatorVersion);
        CustomSetPropertyOnRenderableType.RaisePropertyAssignmentError(
            $"Error creating oversampled font via {CustomSetPropertyOnRenderableType.InMemoryFontCreator!.GetType().Name}:\n{exception}");
    }

    // creatorVersion is the version that was asked, since an error handler can assign a new creator.
    static void HandleOversampleFontNotFound(BmfcSave bmfcSave, int creatorVersion, bool isReported)
    {
        if (CustomSetPropertyOnRenderableType.InMemoryFontCreator == null)
        {
            // Documented as silent, and the FontCache lookup has its own memo (_prebuiltFontMisses).
            return;
        }
        RememberOversampleFailure(GetOversampleFontKey(bmfcSave), creatorVersion);
        if (!isReported)
        {
            CustomSetPropertyOnRenderableType.RaisePropertyAssignmentError(
                $"No font could be found for '{bmfcSave.FontName}' at size {bmfcSave.FontSize} - keeping the current font.");
        }
    }

    bool RegenerateOversampledFontAtRasterSize(float rasterFontSize, float zoom)
    {
        if (!CanOversample)
        {
            return false;
        }

        // ReplayGrownCharacters below also reuses this as the growth ceiling for this same font.
        BmfcSave bmfcSave = CreateInMemoryBmfcSave(rasterFontSize);
        int creatorVersion = CustomSetPropertyOnRenderableType.InMemoryFontCreatorVersion;

#if XNALIKE
        // A native font baked on demand makes a display font baked on demand from the same ranges.
        bmfcSave.OversampleZoom = zoom;
        BitmapFont? font = FindSharedOversampledFont(GetSharedOversampledFontKey(bmfcSave))
            ?? CreateOversampledFont(bmfcSave, NativeOnDemandRanges);
        if (font == null)
        {
            _failedOversample = CustomSetPropertyOnRenderableType.InMemoryFontCreator == null ? null : (rasterFontSize, creatorVersion);
            return false;
        }

        // Issue #4542: this freshly-generated font was built from BmfcSave.Ranges alone -- it knows
        // nothing about characters grown in at runtime, so replay this Text's own growth history into
        // it before it becomes live, or continuous zooming would silently drop them on every regenerate.
        ReplayGrownCharacters(font, bmfcSave);
        UseSharedOversampledFont(GetSharedOversampledFontKey(bmfcSave), font);

        // Issue #4309: pins the OUTGOING (native) font as the measurement source, if nothing is pinned
        // yet, before swapping in this new (oversampled) display font -- see Text.SetOversampledDisplayFont.
        ContainedText.SetOversampledDisplayFont(font);

        // Issue #6814: exactly the inverse of the raster ratio, so each atlas pixel lands on one screen
        // pixel. Fitting the drawn width to the pinned box instead (#4309) resamples every glyph, because
        // hinting rounds advances differently at each raster size. The drawn text can then differ from
        // the box by that rounding; Text aligns on the drawn width so it stays centered or right-aligned.
        ContainedText.OversampleCompensationScale = LayoutFontSize / rasterFontSize;
        UseOversampledRunFonts(rasterFontSize / LayoutFontSize, zoom);
#else
        bool isFamilyFailed = IsOversampleFailureRemembered(GetOversampleFamilyKey(bmfcSave));
        bool isFailureReported = isFamilyFailed;
        // Raylib parity for #4317 (issue #4330): same shape as the XNALIKE branch above, but against
        // Raylib_cs.Font (a live GPU-resident font, not a BitmapFont) -- see IRaylibFontCreator and
        // Text.SetOversampledDisplayFont/MeasureLinesWidth (Runtimes/RaylibGum/Renderables/Text.cs).
        Raylib_cs.Font? font = FindSharedOversampledFont(bmfcSave.FontCacheFileName);
        if (font == null && IsOversampleFailureRemembered(GetOversampleFontKey(bmfcSave)))
        {
            return false;
        }
        try
        {
            if (font == null && !isFamilyFailed)
            {
                // Growing them in afterwards would upload the texture twice.
                bmfcSave.Ranges = string.Join(",", _grownCharacters.Select(codepoint => codepoint.ToString()).Prepend(bmfcSave.Ranges));
                font = CustomSetPropertyOnRenderableType.InMemoryFontCreator!.TryCreateFont(bmfcSave);
            }
        }
        catch (global::RenderingLibrary.FontTooLargeException ex)
        {
            CustomSetPropertyOnRenderableType.RaisePropertyAssignmentError($"{ex.Message} Keeping the current font.");
            isFailureReported = true;
        }
        catch (Exception ex) when (ex is not global::RenderingLibrary.MissingGraphicsContextException)
        {
            // See the matching try/catch in the XNALIKE branch above -- same render-time reentrancy risk.
            HandleOversampleCreatorException(bmfcSave, creatorVersion, ex);
            isFailureReported = true;
        }
        if (font == null || font.Value.BaseSize == 0)
        {
            _failedOversample = (rasterFontSize, creatorVersion);
            HandleOversampleFontNotFound(bmfcSave, creatorVersion, isFailureReported);
            return false;
        }

        // Issue #4546: mirrors the XNALIKE ReplayGrownCharacters call above -- a font another text made has only that
        // text's grown characters, so replay this Text's own, or zooming would silently drop them.
        Font replayedFont = font.Value;
        ReplayGrownCharacters(ref replayedFont, bmfcSave);
        font = replayedFont;
        UseSharedOversampledFont(bmfcSave.FontCacheFileName, replayedFont);

        ContainedText.SetOversampledDisplayFont(font.Value);

        // See the XNALIKE branch above (#6814). Raylib already aligns each line on its drawn width.
        ContainedText.OversampleCompensationScale = LayoutFontSize / rasterFontSize;
#endif

        _oversampledRasterFontSize = rasterFontSize;
        _oversampledZoom = zoom;

        // BitmapFont/OversampleCompensationScale are renderable-level properties -- assigning them
        // directly (bypassing the normal property-setter cascade a call like FontSize= goes through)
        // never notifies this element's own layout. Without this, a RelativeToChildren box keeps
        // whatever Width it measured against the OLD font and wraps the NEW font's (differently-
        // measuring) glyphs against it.
        UpdateLayout();

        return true;
    }

#if XNALIKE
    /// <summary>
    /// Makes the font <paramref name="bmfcSave"/> describes, for a zoom or for GlobalFontScale, or loads it when
    /// the project built that size ahead of time. Null when neither works, which is reported and remembered. With
    /// <paramref name="onDemandRanges"/>, only the characters this text shows are made now.
    /// </summary>
    internal BitmapFont? CreateOversampledFont(BmfcSave bmfcSave, HashSet<int>? onDemandRanges)
    {
        if (IsOversampleFailureRemembered(GetOversampleFontKey(bmfcSave)))
        {
            return null;
        }

        int creatorVersion = CustomSetPropertyOnRenderableType.InMemoryFontCreatorVersion;
        bool isFamilyFailed = IsOversampleFailureRemembered(GetOversampleFamilyKey(bmfcSave));
        BitmapFont? font = null;
        try
        {
            if (!isFamilyFailed)
            {
                IInMemoryFontCreator? creator = CustomSetPropertyOnRenderableType.InMemoryFontCreator;
                font = onDemandRanges != null && creator != null
                    ? TryCreateOnDemandFont(creator, bmfcSave, onDemandRanges)
                    : creator?.TryCreateFont(bmfcSave);
            }
        }
        catch (Exception ex)
        {
            // This runs from Text.OnPreRender, which the GumBatch entry path (Renderer.Draw(IRenderableIpso),
            // used by FRB2's GumRenderBatch) invokes between Begin() and End() -- an uncaught exception here
            // would escape past End(), leaving the SpriteBatch open and every subsequent frame's Begin()
            // throwing "Begin has already been called" (found via a BlazorGL/WASM repro where the default
            // FreeType rasterizer backend can't run and TryCreateFont throws instead of returning null).
            HandleOversampleCreatorException(bmfcSave, creatorVersion, ex);
            isFamilyFailed = true;
        }

        if (font != null && CustomSetPropertyOnRenderableType.HasDisposedTexture(font))
        {
            // The creator keeps its fonts and returned one that was freed when the last text left it.
            RememberOversampleFailure(GetOversampleFontKey(bmfcSave), creatorVersion);
            CustomSetPropertyOnRenderableType.RaisePropertyAssignmentError(
                $"{CustomSetPropertyOnRenderableType.InMemoryFontCreator?.GetType().Name} returned a disposed font for '{bmfcSave.FontName}' at size {bmfcSave.FontSize} - keeping the current font. TryCreateFont must return a new font each time, because Gum disposes the fonts it makes for a zoom.");
            return null;
        }

        // Issue #7157: a size the project built ahead of time (gumcli fonts) needs no runtime creator.
        font ??= TryLoadPrebuiltOversampledFont(bmfcSave.FontCacheFileName, bmfcSave.HasDropshadow);
        if (font == null)
        {
            HandleOversampleFontNotFound(bmfcSave, creatorVersion, isFamilyFailed);
        }
        return font;
    }

    /// <summary>
    /// Gives each BBCode font run its own font <paramref name="ratio"/> times larger to draw from, as the base text
    /// has. A run keeps its normal font, which draws at the right size, when no larger one can be made.
    /// </summary>
    void UseOversampledRunFonts(float ratio, float zoom)
    {
        Text text = ContainedText;
        text.HasNewFontRuns = false;
        OversampledFontHold hold = _oversampledFontHold!;
        List<SharedOversampledFont>? previous = hold.RunFonts;
        hold.RunFonts = null;
        for (int i = 0; i < text.InlineVariables.Count; i++)
        {
            InlineVariable run = text.InlineVariables[i];
            if (run.VariableName != nameof(text.BitmapFont) || run.Value is not BitmapFont normalFont)
            {
                continue;
            }
            run.OversampledFont = null;
            if (normalFont == text.MeasurementFont)
            {
                // Text after a closing tag is back in the base font.
                run.OversampledFont = text.BitmapFont;
                run.OversampledFontScale = text.OversampleCompensationScale;
                continue;
            }
            if (CustomSetPropertyOnRenderableType.ResolvedFontSources?.TryGetValue(normalFont, out BmfcSave? source) != true)
            {
                continue;
            }

            float rasterFontSize = System.MathF.Max(1f, source!.FontSize * ratio);
            BmfcSave bmfcSave = ToInMemorySize(source, rasterFontSize);
            bmfcSave.OversampleZoom = zoom;
            string key = GetSharedOversampledFontKey(bmfcSave);
            BitmapFont? font = FindSharedOversampledFont(key);
            if (font == null)
            {
                font = CreateOversampledFont(bmfcSave,
                    BakesNativeFontOnDemand ? new HashSet<int>(BmfcSave.ParseCharRanges(source.Ranges)) : null);
            }
            else
            {
                GrowSharedFont(font, bmfcSave);
            }
            if (font == null)
            {
                continue;
            }

            SharedOversampledFont shared = GetSharedOversampledFont(key, font);
            shared.UserCount++;
            (hold.RunFonts ??= new List<SharedOversampledFont>()).Add(shared);
            run.OversampledFont = font;
            run.OversampledFontScale = source.FontSize / rasterFontSize;
        }
        // Only once no run draws with them.
        ReleaseSharedOversampledFonts(previous);
    }
#endif

    /// <summary>
    /// Whether this text shows a font oversampling can make larger: one made from its <see cref="Font"/> or from a
    /// .ttf or .otf. A custom .fnt, or the default font of a text without a <see cref="Font"/>, exists at one size
    /// only, and making a larger font from the other properties would show a different font.
    /// </summary>
    bool HasFontToOversample => UseCustomFont ? BmfcSave.IsFontFilePath(CustomFontFile) : !string.IsNullOrEmpty(Font);

    /// <summary>
    /// Whether oversampling can currently produce a font. On MonoGame, KNI and FNA a size the project
    /// built ahead of time into its FontCache is enough, so no <see cref="IInMemoryFontCreator"/> is
    /// required (issue #7157); Raylib still needs its creator.
    /// </summary>
    bool CanOversample =>
        UseFontOversampling && HasFontToOversample
#if XNALIKE
        ;
#else
        && CustomSetPropertyOnRenderableType.InMemoryFontCreator != null;
#endif

    // Test seam for the zoom settle delay and the pre-built font retry delay.
    internal static Func<DateTime> OversamplingClock = () => DateTime.UtcNow;

#if XNALIKE
    // Paths with no usable pre-built font, and when each was found missing or broken. Automatic
    // oversampling asks every frame for every zoomed text, so without this each one would probe the disk
    // (or, on KNI, throw) per frame. Retried after a second because a font written later, such as by hot
    // reload, has no hook into TextRuntime. Bounded by the distinct sizes a game asks for. Read only
    // while no creator is set; with one, _oversampleFailures remembers the miss.
    static readonly Dictionary<string, DateTime> _prebuiltFontMisses = new(StringComparer.OrdinalIgnoreCase);
    static readonly TimeSpan PrebuiltFontRetryDelay = TimeSpan.FromSeconds(1);
    const int MaxPrebuiltFontMisses = 256;

    /// <summary>
    /// Loads <paramref name="fontCacheFileName"/> (a project-relative FontCache path) as a new
    /// instance, or null if the project did not build that size or the file is unusable (reported
    /// through PropertyAssignmentError). Never the LoaderManager's shared instance, because the
    /// oversampled-font map disposes its font once no text uses it. Never throws: this runs from
    /// Text.OnPreRender, where an escaping exception leaves the SpriteBatch open.
    /// </summary>
    static BitmapFont? TryLoadPrebuiltOversampledFont(string fontCacheFileName, bool hasDropshadow)
    {
        string fullFileName = ToolsUtilities.FileManager.Standardize(fontCacheFileName, preserveCase: true, makeAbsolute: true);
        DateTime now = OversamplingClock();
        lock (_prebuiltFontMisses)
        {
            if (CustomSetPropertyOnRenderableType.InMemoryFontCreator == null
                && _prebuiltFontMisses.TryGetValue(fullFileName, out DateTime missedAt)
                && now - missedAt < PrebuiltFontRetryDelay)
            {
                return null;
            }
        }

        BitmapFont? font = null;
#if KNI
        // Browser builds have no File.Exists, so try the load and treat a failure as "not built".
        try
        {
            font = new BitmapFont(fullFileName, checkForShadowSibling: hasDropshadow);
        }
        catch (Exception ex) when ((ex is System.IO.IOException { InnerException: { } inner } ? inner : ex)
            is not (System.IO.FileNotFoundException or System.IO.DirectoryNotFoundException))
        {
            CustomSetPropertyOnRenderableType.RaisePropertyAssignmentError(
                $"Error loading pre-built oversampled font '{fullFileName}', keeping the native font:\n{ex}");
        }
        catch (Exception)
        {
            // Not built.
        }
#else
        if (ToolsUtilities.FileManager.FileExists(fullFileName))
        {
            try
            {
                font = new BitmapFont(fullFileName, checkForShadowSibling: hasDropshadow);
            }
            catch (Exception ex)
            {
                CustomSetPropertyOnRenderableType.RaisePropertyAssignmentError(
                    $"Error loading pre-built oversampled font '{fullFileName}', keeping the native font:\n{ex}");
            }
        }
#endif

        lock (_prebuiltFontMisses)
        {
            if (font == null)
            {
                if (_prebuiltFontMisses.Count >= MaxPrebuiltFontMisses)
                {
                    _prebuiltFontMisses.Clear();
                }
                _prebuiltFontMisses[fullFileName] = now;
            }
            else
            {
                _prebuiltFontMisses.Remove(fullFileName);
            }
        }
        return font;
    }
#endif

    // The raster size of the live oversampled display font, or null while this text draws with its
    // native font. Automatic oversampling compares against it, and glyph growth bakes at it.
    float? _oversampledRasterFontSize;
    // The zoom the live oversampled font was made for. Meaningless while _oversampledRasterFontSize is null.
    float _oversampledZoom;

    // How long the zoom must hold still before automatic oversampling rebuilds. Time, not frames: a
    // wheel zoom changes the zoom only on frames with a wheel notch.
    static readonly TimeSpan OversamplingSettleDelay = TimeSpan.FromMilliseconds(250);
    float? _lastAutomaticOversamplingZoom;
    DateTime _automaticOversamplingZoomChangedAt;
    // Set by a font property change, which rebuilds without waiting for the zoom to settle.
    bool _isFontChangeRebuildPending;

    /// <summary>
    /// The raster size for <paramref name="oversampleRatio"/> (the zoom): <see cref="LayoutFontSize"/> times the
    /// ratio, below LayoutFontSize too, clamped to 1 px so a near-zero zoom never
    /// asks for a 0 px font. <see cref="FontScale"/> is left out so animating it never rebuilds the font
    /// (issue #9195, reversing #6816 / #6828).
    /// </summary>
    float GetOversampleRasterFontSize(float oversampleRatio) =>
        System.MathF.Max(1f, LayoutFontSize * oversampleRatio);

    /// <summary>
    /// Wired to <see cref="Text.OnPreRender"/> so it runs once per frame for every visible Text on
    /// the layered draw path -- resolves the current effective camera/layer zoom and delegates the
    /// actual regenerate-or-not decision to <see cref="UpdateAutomaticFontOversampling(float)"/>.
    /// Replaces the #4302 manual "press R" trigger with the render-time mechanism issue #4317 asks for.
    /// A text with no <see cref="GraphicalUiElement.EffectiveManagers"/> (drawn only through GumBatch)
    /// uses the camera of <paramref name="drawingManagers"/>, the managers of the renderer drawing it.
    /// </summary>
    void UpdateAutomaticFontOversampling(ISystemManagers? drawingManagers)
    {
        var camera = GetPreRenderCamera(drawingManagers);
        if (camera != null)
        {
            UpdateAutomaticFontOversampling(GetEffectiveZoom(this.Layer, camera));
        }
        if (_oversampledFontHold != null)
        {
            _oversampledFontHold.LastDrawnAt = OversamplingClock();
            // For a host that draws without calling SystemManagers.Activity.
            ReleaseOversampledFontsOfUnshownTexts();
        }
    }

    /// <summary>
    /// Given the current effective screen scale (see <see cref="GetEffectiveZoom"/>), re-rasterizes
    /// this Text's font once the zoom has settled and the raster size moved by at least
    /// <see cref="OversamplingRegenerateThresholdPixels"/> from what it was last rasterized at. Never
    /// rebuilds while the zoom is changing. Split out from
    /// the parameterless <see cref="UpdateAutomaticFontOversampling()"/> so the decision logic is
    /// testable without a real Camera/Layer/SystemManagers graph.
    /// </summary>
    /// <returns>True if the font was regenerated.</returns>
    internal bool UpdateAutomaticFontOversampling(float effectiveZoom)
    {
#if XNALIKE
        ContainedText.ZoomSettlesAt = null;
#endif
        if (!CanOversample)
        {
            // Issue #4330 (manual-test finding): oversampling is meant to be a live toggle, not a
            // one-way ratchet -- if this Text was already oversampled, re-resolve the font through the
            // normal (non-oversampled) property cascade so it actually reverts to native, instead of
            // silently leaving the last-oversampled raster/compensation in place forever just because
            // no further regeneration is happening. UpdateToFontValues also resets
            // OversampleCompensationScale and the hysteresis state (_oversampledRasterFontSize) via
            // CustomSetPropertyOnRenderable.UpdateToFontValues, so this only fires once per
            // enabled-to-disabled transition, not every frame.
            if (_oversampledRasterFontSize != null)
            {
                UpdateToFontValues();
            }
            return false;
        }

#if XNALIKE
        if (ContainedText.HasNewFontRuns && _oversampledRasterFontSize != null)
        {
            // New markup while oversampled. The base font stays, so this does not wait for the zoom to settle.
            UseOversampledRunFonts(_oversampledRasterFontSize.Value / LayoutFontSize, _oversampledZoom);
        }
#endif

        // A font is never rebuilt while the zoom is changing: one rebuild stalls frames. Until the zoom
        // holds still for OversamplingSettleDelay the text keeps its current font, so a
        // gradual zoom in either direction makes no intermediate fonts. The first frame has no previous
        // zoom to compare against, so it counts as settled. A font change is not a zoom step, so it
        // rebuilds once at the current zoom even mid-zoom.
        DateTime now = OversamplingClock();
        if (_lastAutomaticOversamplingZoom != null && _lastAutomaticOversamplingZoom != effectiveZoom)
        {
            _automaticOversamplingZoomChangedAt = now;
        }
        _lastAutomaticOversamplingZoom = effectiveZoom;
        if (!_isFontChangeRebuildPending && now - _automaticOversamplingZoomChangedAt < OversamplingSettleDelay)
        {
#if XNALIKE
            ContainedText.ZoomSettlesAt = _automaticOversamplingZoomChangedAt + OversamplingSettleDelay;
#endif
            return false;
        }
        _isFontChangeRebuildPending = false;

        float? level = GetSettledLevel(effectiveZoom, now);
        if (level == null)
        {
            if (_oversampledRasterFontSize == null)
            {
                return false;
            }
            ResetAutomaticOversamplingState();
            _isFontChangeRebuildPending = false;
            UpdateLayout();
            return true;
        }

        float rasterFontSize = GetOversampleRasterFontSize(level.Value);
        if ((_oversampledRasterFontSize == rasterFontSize && _oversampledZoom == level)
            || _failedOversample == (rasterFontSize, CustomSetPropertyOnRenderableType.InMemoryFontCreatorVersion))
        {
            return false;
        }
        return RegenerateOversampledFontAtRasterSize(rasterFontSize, level.Value);
    }

    // Issue #9559: the zoom whose fonts texts at a settled zoom draw with, by that zoom; null for their normal fonts.
    // Shared, because each level has its own texture: texts deciding one by one would split a frame into many batches.
    static readonly Dictionary<float, SettledLevel> _settledLevels = new();
    static readonly TimeSpan SettledLevelLifetime = TimeSpan.FromSeconds(1);

    readonly record struct SettledLevel(float? Level, DateTime UsedAt, int CreatorVersion)
    {
        public bool IsCurrent(DateTime now) => CreatorVersion == CustomSetPropertyOnRenderableType.InMemoryFontCreatorVersion
            && now >= UsedAt && now - UsedAt < SettledLevelLifetime;
    }

    /// <summary>
    /// The zoom level this text should use at <paramref name="zoom"/>, or null for its normal font. The first text to
    /// ask keeps the level it has while the size is within <see cref="OversamplingRegenerateThresholdPixels"/>, and
    /// the others join it. Once one text is further off than that, all of them move to the exact zoom; those already
    /// drawn this frame do so on the next.
    /// </summary>
    float? GetSettledLevel(float zoom, DateTime now)
    {
        if (zoom == 1)
        {
            return null;
        }

        float? level;
        float levelFontSize;
        if (_settledLevels.TryGetValue(zoom, out SettledLevel settled) && settled.IsCurrent(now))
        {
            level = settled.Level;
            levelFontSize = level == null ? LayoutFontSize : GetOversampleRasterFontSize(level.Value);
        }
        else
        {
            RemoveOldSettledLevels(now);
            level = _oversampledRasterFontSize == null ? null : _oversampledZoom;
            levelFontSize = _oversampledRasterFontSize ?? LayoutFontSize;
        }

        if (System.MathF.Abs(GetOversampleRasterFontSize(zoom) - levelFontSize) >= OversamplingRegenerateThresholdPixels)
        {
            level = zoom;
        }
        _settledLevels[zoom] = new SettledLevel(level, now, CustomSetPropertyOnRenderableType.InMemoryFontCreatorVersion);
        return level;
    }

    // Its own method so the lambda allocates only here, not for every text every frame.
    static void RemoveOldSettledLevels(DateTime now)
    {
        foreach (float zoom in _settledLevels.Keys.Where(zoom => !_settledLevels[zoom].IsCurrent(now)).ToList())
        {
            _settledLevels.Remove(zoom);
        }
    }

    /// <summary>
    /// The effective screen scale a Text on <paramref name="layer"/> renders at -- composes the main
    /// <paramref name="camera"/>'s zoom with the layer's own <see cref="LayerCameraSettings.Zoom"/>
    /// override. Mirrors <c>SpriteRenderer.GetZoomAndMatrix</c>'s zoom resolution; kept as a small,
    /// independent copy here (rather than a shared call into that method) since it sits in
    /// matrix-routing code documented as historically regression-prone -- see the
    /// gum-monogame-rendering skill's "Matrix Routing" section.
    /// </summary>
    internal static float GetEffectiveZoom(Layer? layer, Camera camera)
    {
        var layerCameraSettings = layer?.LayerCameraSettings;
        if (layerCameraSettings == null)
        {
            return camera.Zoom;
        }

        return layerCameraSettings.IsInScreenSpace
            ? layerCameraSettings.Zoom ?? 1f
            : layerCameraSettings.Zoom ?? camera.Zoom;
    }

    /// <summary>
    /// Called by <see cref="CustomSetPropertyOnRenderable.UpdateToFontValues"/> (the single choke
    /// point both the direct-property-setter and string/state-based <c>SetProperty</c> paths
    /// converge on -- see the gum-property-assignment skill) whenever a font property (Font,
    /// FontSize, IsBold, etc.) is re-resolved. Resets the automatic-oversampling hysteresis cache so
    /// the next PreRender re-evaluates against the NEW FontSize instead of comparing it to a ratio
    /// computed for the OLD one, which could otherwise read as "no change" and leave oversampling
    /// stale (issue #4317). <see cref="Text.OversampleCompensationScale"/> itself is reset by the
    /// caller directly, since it lives on the renderable that caller already has a reference to.
    /// </summary>
    internal void ResetAutomaticOversamplingState()
    {
        _oversampledRasterFontSize = null;
        _failedOversample = null;
        _isFontChangeRebuildPending = true;

        OversampledFontHold? hold = _oversampledFontHold;
        if (hold == null)
        {
            return;
        }
        _oversampledFontHold = null;
        // Before the release, which can dispose the fonts this text draws with. Also without run fonts, because text
        // after a closing tag draws with hold.Font.
#if XNALIKE
        for (int i = 0; i < ContainedText.InlineVariables.Count; i++)
        {
            ContainedText.InlineVariables[i].OversampledFont = null;
        }
#endif
        ContainedText.RestoreNormalFont(hold.Font.Font);
        ReleaseOversampledFontHold(hold);
    }

    // The oversampled fonts one text uses. Kept apart from the text and holding it weakly, so the fonts are
    // released also when a game drops the text without another call to it.
    sealed class OversampledFontHold
    {
        public OversampledFontHold(TextRuntime text, SharedOversampledFont font)
        {
            Text = new WeakReference<TextRuntime>(text);
            Font = font;
        }

        public WeakReference<TextRuntime> Text { get; }

        public SharedOversampledFont Font;

        // The larger fonts the text's BBCode font runs draw with.
        public List<SharedOversampledFont>? RunFonts;

        // Null until the text is drawn with Font, so a font made before its text is shown is kept.
        public DateTime? LastDrawnAt;
    }

    OversampledFontHold? _oversampledFontHold;

    static readonly HashSet<OversampledFontHold> _oversampledFontHolds = new();
    static readonly List<OversampledFontHold> _oversampledFontHoldScratch = new();

    // How long a text must be gone or hidden before its oversampled fonts are released. Long enough that swapping
    // screens or blinking a text does not make them again.
    static readonly TimeSpan UnshownFontReleaseDelay = TimeSpan.FromSeconds(1);
    static readonly TimeSpan UnshownFontCheckInterval = TimeSpan.FromMilliseconds(250);
    static DateTime _unshownFontsCheckedAt;

    /// <summary>
    /// Issue #9559: puts each text that is no longer shown (removed, hidden, or removed or hidden with a parent) back
    /// on its normal font, so its oversampled fonts are freed once no other text uses them. Shown again, it gets its
    /// oversampled font back on its first draw. Asks the tree instead of listening for a removal, because no element
    /// is told that an ancestor was removed or hidden. Runs every frame.
    /// </summary>
    internal static void ReleaseOversampledFontsOfUnshownTexts()
    {
        if (_oversampledFontHolds.Count == 0)
        {
            return;
        }
        DateTime now = OversamplingClock();
        if (now >= _unshownFontsCheckedAt && now - _unshownFontsCheckedAt < UnshownFontCheckInterval)
        {
            return;
        }
        _unshownFontsCheckedAt = now;

        _oversampledFontHoldScratch.AddRange(_oversampledFontHolds);
        foreach (OversampledFontHold hold in _oversampledFontHoldScratch)
        {
            if (!hold.Text.TryGetTarget(out TextRuntime? text))
            {
                ReleaseOversampledFontHold(hold);
            }
            else if (now - hold.LastDrawnAt >= UnshownFontReleaseDelay && !text.IsInShownTree())
            {
                text.ResetAutomaticOversamplingState();
            }
        }
        _oversampledFontHoldScratch.Clear();
    }

    // Whether the next Draw would reach this text, which it may not have done for a while (draw on demand, a cached
    // render target). A text drawn only through GumBatch is in no layer; its draws keep LastDrawnAt recent.
    bool IsInShownTree()
    {
        bool isInLayer = false;
        for (GraphicalUiElement? element = this; element != null; element = element.Parent)
        {
            // A hidden render target container is still baked for whatever shows its texture.
            if (!element.Visible && !element.IsRenderTarget)
            {
                return false;
            }
            isInLayer = isInLayer || IsInLayer(element);
        }
        return isInLayer;
    }

    static bool IsInLayer(GraphicalUiElement element)
    {
        if (element.Managers == null || element.RenderableComponent is not IRenderableIpso renderable)
        {
            return false;
        }
        for (int i = 0; i < element.Managers.Renderer.Layers.Count; i++)
        {
            if (element.Managers.Renderer.Layers[i].Renderables.Contains(renderable))
            {
                return true;
            }
        }
        return false;
    }

    sealed class SharedOversampledFont
    {
        public string Key = null!;
        public object? Creator;
#if XNALIKE
        public BitmapFont Font = null!;
#else
        public Raylib_cs.Font Font;
#endif
        public int UserCount;
    }

    // Issue #6810: oversampled fonts in use, keyed by GetSharedOversampledFontKey, so texts asking for the
    // same font at the same raster size share one generation instead of each building its own. A font
    // leaves the map when the last text using it moves to another raster size or back to its native
    // font, so continuous zooming does not keep every size alive. The map owns disposal (#6814): a font
    // is disposed when the last text using it leaves it (#4364), never while another text still draws it.
    static readonly Dictionary<string, SharedOversampledFont> _sharedOversampledFonts = new(StringComparer.OrdinalIgnoreCase);

#if XNALIKE
    // Size 24 at 1.5x and size 12 at 3x are the same font, but each belongs in its own level's texture.
    static string GetSharedOversampledFontKey(BmfcSave bmfcSave) =>
        FormattableString.Invariant($"{bmfcSave.FontCacheFileName}|{bmfcSave.OversampleZoom}");

    static BitmapFont? FindSharedOversampledFont(string key)
#else
    static Raylib_cs.Font? FindSharedOversampledFont(string key)
#endif
    {
        // A font made by a creator that has since been replaced is not reused.
        if (_sharedOversampledFonts.TryGetValue(key, out SharedOversampledFont? shared)
            && shared.Creator == CustomSetPropertyOnRenderableType.InMemoryFontCreator)
        {
            return shared.Font;
        }
        return null;
    }

#if XNALIKE
    static SharedOversampledFont GetSharedOversampledFont(string key, BitmapFont font)
#else
    static SharedOversampledFont GetSharedOversampledFont(string key, Raylib_cs.Font font)
#endif
    {
        object? creator = CustomSetPropertyOnRenderableType.InMemoryFontCreator;
        if (!_sharedOversampledFonts.TryGetValue(key, out SharedOversampledFont? shared) || shared.Creator != creator)
        {
            shared = new SharedOversampledFont { Key = key, Creator = creator };
            _sharedOversampledFonts[key] = shared;
        }
        // On Raylib, growth hands back an updated copy of the font, so keep the latest one.
        shared.Font = font;
        return shared;
    }

#if XNALIKE
    void UseSharedOversampledFont(string key, BitmapFont font)
#else
    void UseSharedOversampledFont(string key, Raylib_cs.Font font)
#endif
    {
        SharedOversampledFont shared = GetSharedOversampledFont(key, font);
        SharedOversampledFont? previous = _oversampledFontHold?.Font;
        if (previous == shared)
        {
            return;
        }
        shared.UserCount++;
        if (_oversampledFontHold == null)
        {
            _oversampledFontHold = new OversampledFontHold(this, shared);
            _oversampledFontHolds.Add(_oversampledFontHold);
            return;
        }
        _oversampledFontHold.Font = shared;
        _oversampledFontHold.LastDrawnAt = null;
        ReleaseSharedOversampledFont(previous!);
    }

    static void ReleaseOversampledFontHold(OversampledFontHold hold)
    {
        _oversampledFontHolds.Remove(hold);
        ReleaseSharedOversampledFont(hold.Font);
        ReleaseSharedOversampledFonts(hold.RunFonts);
    }

    static void ReleaseSharedOversampledFonts(List<SharedOversampledFont>? fonts)
    {
        for (int i = 0; fonts != null && i < fonts.Count; i++)
        {
            ReleaseSharedOversampledFont(fonts[i]);
        }
    }

    static void ReleaseSharedOversampledFont(SharedOversampledFont shared)
    {
        shared.UserCount--;
        if (shared.UserCount > 0)
        {
            return;
        }
        // The map may already hold a newer entry under this key, made after the creator changed.
        if (_sharedOversampledFonts.TryGetValue(shared.Key, out SharedOversampledFont? current) && current == shared)
        {
            _sharedOversampledFonts.Remove(shared.Key);
        }
#if XNALIKE
        // A creator that keeps its fonts can return one for several zooms, or one that is a text's normal font.
        if (CustomSetPropertyOnRenderableType.ResolvedFontSources?.TryGetValue(shared.Font, out _) == true
            || _sharedOversampledFonts.Values.Any(other => other.Font == shared.Font))
        {
            return;
        }
        // GumBatch draws a text the moment it is asked to, so letters drawn earlier in this batch may still need it.
        SpriteBatchStack.DisposeWhenFlushed(shared.Font);
#else
        // ManagedFont also unloads the drop-shadow companion and clears the line-metrics entry.
        new ManagedFont(shared.Font).Dispose();
#endif
    }
#endif
#endif

    /// <summary>
    /// Whether this Text's font can draw <paramref name="codepoint"/>. A character already in the
    /// font's atlas can always be drawn. Otherwise, a font from an in-memory font creator that reads
    /// font files (such as KernSmith) can be drawn when its font file has the glyph, which automatic
    /// font growth then adds. A pre-generated .fnt can draw only what its atlas has. On SkiaGum, the
    /// character can be drawn when the font or a fallback system font has it.
    /// </summary>
    /// <param name="codepoint">A Unicode code point. For a character outside the Basic Multilingual
    /// Plane (such as an emoji), combine its surrogate pair with <see cref="char.ConvertToUtf32(string, int)"/>,
    /// or call <see cref="CanShowCharacters(string)"/>.</param>
    public bool CanShowCharacter(int codepoint)
    {
#if SKIA
        return ContainedText.CanShowCharacter(codepoint);
#elif XNALIKE
        BitmapFont? font = ContainedText.MeasurementFont ?? ContainedText.BitmapFont ?? global::RenderingLibrary.Graphics.Text.DefaultBitmapFont;
        if (font == null)
        {
            return false;
        }
        return font.HasCharacter(codepoint)
            || (CustomSetPropertyOnRenderableType.InMemoryFontCreator is IGlyphQueryFontCreator<BitmapFont> glyphQuery
                && glyphQuery.ContainsGlyph(font, codepoint) == true);
#else
        Font font = ContainedText.MeasurementFont ?? ContainedText.Font;
        return font.HasCharacter(codepoint)
            || (CustomSetPropertyOnRenderableType.InMemoryFontCreator is IGlyphQueryFontCreator<Font> glyphQuery
                && glyphQuery.ContainsGlyph(font, codepoint) == true);
#endif
    }

    /// <summary>
    /// Whether this Text's font can draw every character in <paramref name="text"/>, as
    /// <see cref="CanShowCharacter(int)"/> decides for each one. A surrogate pair counts as one
    /// character; an unpaired surrogate cannot be drawn. True for an empty string.
    /// </summary>
    public bool CanShowCharacters(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            int codepoint;
            if (char.IsSurrogatePair(text, i))
            {
                codepoint = char.ConvertToUtf32(text[i], text[i + 1]);
                i++;
            }
            else if (char.IsSurrogate(text[i]))
            {
                return false;
            }
            else
            {
                codepoint = text[i];
            }

            if (!CanShowCharacter(codepoint))
            {
                return false;
            }
        }
        return true;
    }

#if XNALIKE || RAYLIB
    // Issue #4542 (#4546 for Raylib): characters this Text has ever asked to grow into a font, at any
    // raster size -- survives a RegenerateOversampledFont building a brand-new font (replayed via
    // ReplayGrownCharacters below). Kept per-instance, not per-font-identity: each Text only needs to
    // guarantee ITS OWN previously-required glyphs survive ITS OWN regenerate. On XNALIKE, a shared
    // BitmapFont's in-place mutation (KernSmithFontCreator.TryAddGlyphs -> BitmapFont.AddOrUpdateCharacter)
    // already makes growth visible to every other Text sharing that same font OBJECT -- no cross-instance
    // ledger is needed for that case, only for "a fresh font object was just built from Ranges alone".
    // Raylib_cs.Font is a value type, not a shared object, so this ledger additionally carries growth
    // across the per-instance struct copies GrowIfNeeded/CheckAndGrowFont reassign below -- see
    // IGrowableRaylibFontCreator's own remarks.
    readonly HashSet<int> _grownCharacters = new();

    // Characters already reported as unrenderable for this Text (design decision #4's warning fired at
    // least once for them). A single property assignment (e.g. Text = "...") can trigger several
    // Text.UpdateWrappedText passes internally (width-reset dance in CustomSetPropertyOnRenderable.SetText,
    // then the actual RawText assignment) -- without this, a persistently-unrenderable character would
    // re-attempt growth and re-raise the same warning on every single pass, and again on every later
    // property change that forces a re-wrap.
    readonly HashSet<int> _failedGrowthCharacters = new();

    // The font _failedGrowthCharacters is about. Another font can have them.
    (string? Font, bool IsCustomFont, bool IsBold, bool IsItalic) _failedGrowthFont;

    // Every live text whose last check left a character it cannot draw, for RetryMissingCharacters.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextRuntime, object?> _textsMissingCharacters = new();

    internal static bool IsWaitingForRetry(TextRuntime text) => _textsMissingCharacters.TryGetValue(text, out _);

    /// <summary>
    /// Leaves the texts so far out of <see cref="RetryMissingCharacters"/>. For the last Uninitialize, which frees their
    /// fonts.
    /// </summary>
    internal static void ForgetTextsMissingCharacters() => _textsMissingCharacters.Clear();

    /// <summary>
    /// Makes every text that shows '?' for a character its font lacks look for it again and lay out. For a font creator
    /// that can now draw more characters, such as one given fallback fonts.
    /// </summary>
    internal static void RetryMissingCharacters()
    {
        List<TextRuntime> texts = _textsMissingCharacters.Select(pair => pair.Key).ToList();
        // A text that still lacks a character is added again by its check.
        _textsMissingCharacters.Clear();
        foreach (TextRuntime text in texts)
        {
            text._failedGrowthCharacters.Clear();
            text._failedRunCharacters.Clear();
            text.ContainedText.PostponeGlyphCheck();
            text.UpdateLayout(ParentUpdateType.IfParentWidthHeightDependOnChildren | ParentUpdateType.IfParentStacks,
                int.MaxValue / 2);
        }
    }

    /// <summary>
    /// Issue #4542 (#4546 for Raylib): when <see cref="UseAutomaticFontGrowth"/> is on, checks this
    /// Text's current <see cref="Text.RawText"/> against its live font(s) for characters they don't
    /// have yet, and grows them in place via <see cref="CustomSetPropertyOnRenderableType.InMemoryFontCreator"/>
    /// cast to the platform's growable-creator interface. Wired to <see cref="Text.OnGlyphGrowthCheck"/>,
    /// invoked synchronously at the top of every <see cref="Text.UpdateWrappedText"/> call so wrap
    /// measurement sees the grown glyph's real metrics immediately -- unlike oversampling regeneration,
    /// this can't be deferred to the next frame's PreRender: a property setter like <see cref="Text"/>
    /// wraps before it returns (e.g. a TextBox keystroke).
    /// </summary>
    void CheckAndGrowFont() => CheckAndGrowFont(ContainedText.RawText);

    // Wired to Text.OnEllipsisAdded. Checked only once a wrap has cut the text, so a text that fits neither grows
    // nor reports a period it does not draw. Returns whether the lines have to be wrapped again, because the period
    // now measures differently.
    bool CheckAndGrowEllipsis()
    {
        const string ellipsisCharacter = ".";
        bool wasMissing = GetMissingCharacters(ellipsisCharacter).Length > 0;
        CheckAndGrowFont(ellipsisCharacter);
        return wasMissing && GetMissingCharacters(ellipsisCharacter).Length == 0;
    }

#if XNALIKE
    // The font this Text measures with. A Text with no font of its own draws with the default font.
    BitmapFont? CheckedFont => ContainedText.MeasurementFont ?? ContainedText.BitmapFont ?? global::RenderingLibrary.Graphics.Text.DefaultBitmapFont;

    // A font with no characters at all failed to load, which is reported where it loads.
    bool HasLoadedFont => CheckedFont?.GetCharacterInfo(' ') != null;

    string GetMissingCharacters(string text) => CheckedFont?.GetMissingCharacters(text) ?? string.Empty;
#else
    // The font this Text measures with.
    Font CheckedFont => ContainedText.MeasurementFont ?? ContainedText.Font;

    // A font with no characters at all failed to load, which is reported where it loads.
    bool HasLoadedFont => CheckedFont.GlyphCount != 0;

    string GetMissingCharacters(string text) => CheckedFont.GetMissingCharacters(text);
#endif

    void CheckAndGrowFont(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        // Until the font the properties name is loaded, the Text is on its previous or the default font.
        bool isFontPending = IsFontDirty || IsLoadingFont;
        if (!isFontPending)
        {
            (string?, bool, bool, bool) font = (UseCustomFont ? CustomFontFile : Font, UseCustomFont, IsBold, IsItalic);
            if (_failedGrowthFont != font)
            {
                _failedGrowthFont = font;
                _failedGrowthCharacters.Clear();
            }
        }

        bool isCheckNeeded = UseAutomaticFontGrowth || MissingCharacterBehavior != MissingCharacterBehavior.ConsumeSilently;
#if XNALIKE
        if (!isFontPending)
        {
            GrowOnDemandFonts(text);
        }
        else
        {
            // Growing the previous font now would add glyphs of the new one to it.
            isCheckNeeded |= BakesNativeFontOnDemand;
        }
#endif

        if (!isCheckNeeded)
        {
            AddForRetryIfLacking(GetMissingCharacters(text));
            return;
        }

        // #7293, #10039: while layout is suspended the Font and the Text can both still change, and a pending font is
        // not this one. So a character this font lacks says nothing about what will draw, and the check is postponed.
        bool isSuspended = IsLayoutSuspended || IsAllLayoutSuspended;
        if (isFontPending || isSuspended)
        {
            if (LacksPrintableCharacter(GetMissingCharacters(text)))
            {
                ContainedText.PostponeGlyphCheck();
                if (isSuspended)
                {
                    // Only recorded now. The layout on resume measures the text, which runs the check, and the text's
                    // measured size may not have asked for one.
                    UpdateLayout(ParentUpdateType.IfParentWidthHeightDependOnChildren | ParentUpdateType.IfParentStacks,
                        int.MaxValue / 2);
                }
            }
            return;
        }

        if (UseAutomaticFontGrowth)
        {
            GrowFontIfNeeded(text);
        }

        string stillMissing = GetMissingCharacters(text);
        AddForRetryIfLacking(stillMissing);
        if (MissingCharacterBehavior != MissingCharacterBehavior.ConsumeSilently && HasLoadedFont)
        {
            HandleMissingCharacters(stillMissing);
        }
    }

    void AddForRetryIfLacking(string missing)
    {
        if (LacksPrintableCharacter(missing))
        {
            _textsMissingCharacters.AddOrUpdate(this, null);
        }
    }

    // Whether missing, what this Text's font lacks, has a character to draw, or the font of a BBCode run lacks one of
    // that run's.
    bool LacksPrintableCharacter(string missing)
    {
        foreach (InlineVariable run in ContainedText.InlineVariables)
        {
            if (GetRunFont(run) is RunFont font && LacksPrintableCharacter(run, font))
            {
                return true;
            }
        }
        return HasPrintableCharacter(missing);
    }

    // Line breaks and tabs are layout, not glyphs.
    static bool HasPrintableCharacter(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (!char.IsControl(text[i]))
            {
                return true;
            }
        }
        return false;
    }

    // Font identity (as the report names it) mapped to the characters already reported for it, shared
    // by every Text so a missing character is reported once per font rather than once per Text.
    static readonly Dictionary<string, HashSet<int>> _reportedMissingCharacters = new();

    void HandleMissingCharacters(string missing)
    {
        if (missing.Length == 0)
        {
            return;
        }

        string? fontFilePath = BmfcSave.ResolveTtfSourcePath(UseCustomFont, CustomFontFile, Font);
        string fontIdentity = (UseCustomFont ? CustomFontFile : fontFilePath ?? Font) ?? "(default)";
        string key = $"{fontIdentity}|{FontSize}|{IsBold}|{IsItalic}|{OutlineThickness}|{UseFontSmoothing}";
        if (!_reportedMissingCharacters.TryGetValue(key, out HashSet<int>? reported))
        {
            reported = new HashSet<int>();
            _reportedMissingCharacters[key] = reported;
        }

        bool shouldThrow = MissingCharacterBehavior == MissingCharacterBehavior.ThrowException;
        List<int> toReport = new();
        foreach (int codepoint in TextCodepoints.Enumerate(missing))
        {
            // Line breaks and tabs are layout, not glyphs.
            if (TextCodepoints.IsControl(codepoint))
            {
                continue;
            }
            // Throwing happens every time. A report happens once, and a failed growth was already reported.
            if (shouldThrow || (!_failedGrowthCharacters.Contains(codepoint) && reported.Add(codepoint)))
            {
                toReport.Add(codepoint);
            }
        }
        if (toReport.Count == 0)
        {
            return;
        }

        string characters = string.Join(", ", toReport.Select(codepoint => $"'{TextCodepoints.ToText(new[] { codepoint })}' (U+{codepoint:X4})"));
        string codes = string.Join(",", toReport.Select(codepoint => codepoint.ToString()));
        bool isPregeneratedFile = UseCustomFont && CustomFontFile?.EndsWith(".fnt", StringComparison.OrdinalIgnoreCase) == true;
        string fix = isPregeneratedFile
            ? $"Regenerate '{CustomFontFile}' with code point(s) {codes}."
            : $"Add {codes} to FontRanges.";
        string message = $"Text '{Name ?? "(unnamed)"}' uses {characters}, which font '{fontIdentity}' at size {FontSize} " +
            $"does not have, so they draw as '?'. {fix}";
        if (shouldThrow)
        {
            throw new InvalidOperationException(message);
        }
        CustomSetPropertyOnRenderableType.RaisePropertyAssignmentError(message);
    }

#if XNALIKE
    void GrowFontIfNeeded(string text)
    {
        if (CustomSetPropertyOnRenderableType.InMemoryFontCreator is not IGrowableFontCreator growCreator)
        {
            return;
        }

        // MeasurementFont is only pinned once oversampling has actually fired at least once (see
        // Text.SetOversampledDisplayFont); before that, BitmapFont itself is the effective measurement
        // font, matching Text.EffectiveMeasurementFont's own fallback order.
        BitmapFont? measurementFont = ContainedText.MeasurementFont;
        BitmapFont? displayFont = ContainedText.BitmapFont;
        BitmapFont? primaryFont = measurementFont ?? displayFont;
        if (primaryFont == null)
        {
            return;
        }

        GrowIfNeeded(growCreator, primaryFont, LayoutFontSize, text);

        // Oversampling active: the separately-rasterized display font also needs the character, or
        // drawing would disagree with wrapping about whether it exists (design decision #3).
        if (measurementFont != null && displayFont != null && displayFont != measurementFont)
        {
            GrowIfNeeded(growCreator, displayFont, _oversampledRasterFontSize ?? LayoutFontSize, text);
        }

        GrowRunFonts(growCreator);
    }

    // Grows the font of each BBCode run with the characters of that run.
    void GrowRunFonts(IGrowableFontCreator growCreator)
    {
        foreach (InlineVariable run in ContainedText.InlineVariables)
        {
            if (GetRunFont(run) is not BitmapFont font
                || CustomSetPropertyOnRenderableType.ResolvedFontSources?.TryGetValue(font, out BmfcSave? source) != true)
            {
                continue;
            }

            // The text's own font has just been grown with the whole text.
            BitmapFont runFont = font;
            if (font != CheckedFont)
            {
                GrowRunFont(growCreator, run, ref runFont, source!, fontSize: null);
            }
            if (run.OversampledFont is BitmapFont largerFont && largerFont != ContainedText.BitmapFont)
            {
                GrowRunFont(growCreator, run, ref largerFont, source!, source!.FontSize / run.OversampledFontScale);
            }
        }
    }

    // Fonts baked on demand, mapped to the code points of the ranges they stand for. While oversampling,
    // the font at FontSize only measures and the display font is rasterized at the zoomed size, so both
    // are baked with just the glyphs their texts show and grown from these ranges as texts need more,
    // instead of rasterizing every glyph in the ranges twice. A glyph's metrics do not depend on which
    // other glyphs are baked, so a text measures and draws as with fully baked fonts.
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<BitmapFont, HashSet<int>> _onDemandFontRanges = new();

    /// <summary>
    /// Whether a native font created now is baked on demand: oversampling is on and the creator can grow it.
    /// </summary>
    internal static bool BakesNativeFontOnDemand =>
        UseFontOversampling && CustomSetPropertyOnRenderableType.InMemoryFontCreator is IGrowableFontCreator;

    /// <summary>
    /// Creates a font baked on demand: <paramref name="bmfcSave"/> with only this Text's characters that are
    /// in <paramref name="fullRanges"/>, plus space (a font without it reads as failed to load), '?' (what
    /// a missing character measures and draws as) and '.' (an ellipsis is not part of the text). Characters are grown from <paramref name="fullRanges"/> as
    /// texts need them.
    /// </summary>
    internal BitmapFont? TryCreateOnDemandFont(IInMemoryFontCreator creator, BmfcSave bmfcSave, HashSet<int> fullRanges)
    {
        SortedSet<int> toBake = new() { ' ' };
        if (fullRanges.Contains('?'))
        {
            toBake.Add('?');
        }
        if (fullRanges.Contains('.'))
        {
            toBake.Add('.');
        }
        foreach (int codepoint in TextCodepoints.Enumerate(ContainedText.RawText ?? string.Empty))
        {
            if (fullRanges.Contains(codepoint))
            {
                toBake.Add(codepoint);
            }
        }
        bmfcSave.Ranges = string.Join(",", toBake);

        BitmapFont? font = creator.TryCreateFont(bmfcSave);
        if (font != null && font.LineHeightInPixels <= 0)
        {
            // None of those characters is in the font file (a subset font without space or '?'). The creator
            // takes line metrics from the first glyph it rasterizes, so an empty font has none and glyphs grown
            // into it would measure wrong. Add the first glyph of the ranges the file has; with no character
            // map to read, bake the full ranges.
            int? present = creator is IGlyphQueryFontCreator<BitmapFont> glyphQuery
                ? fullRanges.OrderBy(codepoint => codepoint).Cast<int?>()
                    .FirstOrDefault(codepoint => glyphQuery.ContainsGlyph(font, codepoint!.Value) == true)
                : null;
            if (present == null)
            {
                DisposeUnusedFont();
                bmfcSave.Ranges = string.Join(",", fullRanges.OrderBy(codepoint => codepoint));
                return creator.TryCreateFont(bmfcSave);
            }
            DisposeUnusedFont();
            toBake.Add(present.Value);
            bmfcSave.Ranges = string.Join(",", toBake);
            font = creator.TryCreateFont(bmfcSave);
        }
        if (font != null)
        {
            _onDemandFontRanges.AddOrUpdate(font, fullRanges);
        }
        return font;

        void DisposeUnusedFont()
        {
            if (bmfcSave.OversampleZoom != null)
            {
                font.Dispose();
            }
        }
    }

    // The full ranges of this Text's native font when it is baked on demand, else null. An oversampled
    // display font made from it is baked on demand from the same ranges.
    HashSet<int>? NativeOnDemandRanges
    {
        get
        {
            BitmapFont? native = ContainedText.MeasurementFont ?? ContainedText.BitmapFont;
            return native != null && _onDemandFontRanges.TryGetValue(native, out HashSet<int>? ranges) ? ranges : null;
        }
    }

    // Grows this Text's on-demand fonts (native, and the oversampled display font) with the characters
    // text needs that their ranges hold. Runs whether or not UseAutomaticFontGrowth is on, because to the
    // game these fonts have their full ranges already.
    void GrowOnDemandFonts(string text)
    {
        if (CustomSetPropertyOnRenderableType.InMemoryFontCreator is not IGrowableFontCreator growCreator)
        {
            return;
        }

        BitmapFont? measurementFont = ContainedText.MeasurementFont;
        BitmapFont? displayFont = ContainedText.BitmapFont;
        GrowOnDemandFont(growCreator, measurementFont ?? displayFont, null, text);
        if (measurementFont != null && displayFont != null && displayFont != measurementFont)
        {
            GrowOnDemandFont(growCreator, displayFont, null, text);
        }
    }

    internal static bool IsBakedOnDemand(BitmapFont font) => _onDemandFontRanges.TryGetValue(font, out _);

    /// <summary>
    /// Adds this text's characters to a font another text may have made with only its own characters.
    /// <paramref name="bmfcSave"/> is what the font was made from.
    /// </summary>
    internal void GrowSharedFont(BitmapFont font, BmfcSave bmfcSave)
    {
        if (CustomSetPropertyOnRenderableType.InMemoryFontCreator is IGrowableFontCreator growCreator)
        {
            GrowOnDemandFont(growCreator, font, bmfcSave, ContainedText.RawText ?? string.Empty);
        }
    }

    // bmfcSave is what font was made from, or null for one of this text's own fonts.
    void GrowOnDemandFont(IGrowableFontCreator growCreator, BitmapFont? font, BmfcSave? bmfcSave, string text)
    {
        if (font == null || !_onDemandFontRanges.TryGetValue(font, out HashSet<int>? ranges))
        {
            return;
        }

        string missing = TextCodepoints.ToText(TextCodepoints.Enumerate(font.GetMissingCharacters(text))
            .Where(codepoint => ranges.Contains(codepoint) && !_failedGrowthCharacters.Contains(codepoint)));
        if (missing.Length == 0)
        {
            return;
        }

        try
        {
            growCreator.TryAddGlyphs(font, bmfcSave ?? CreateInMemoryBmfcSave(
                font == ContainedText.MeasurementFont ? LayoutFontSize : _oversampledRasterFontSize ?? LayoutFontSize), missing);
        }
        catch (Exception ex)
        {
            RecordGrowthException(missing, _failedGrowthCharacters, growCreator, ex);
        }
    }
#else
    void GrowFontIfNeeded(string text)
    {
        if (CustomSetPropertyOnRenderableType.InMemoryFontCreator is not IGrowableRaylibFontCreator growCreator)
        {
            return;
        }

        // MeasurementFont is only pinned once oversampling has actually fired at least once (see
        // Text.SetOversampledDisplayFont); before that, Font itself is the effective measurement font,
        // matching Text.EffectiveMeasurementFont's own fallback order.
        Font? measurementFont = ContainedText.MeasurementFont;
        Font displayFont = ContainedText.Font;
        Font primaryFont = measurementFont ?? displayFont;

        // Font is a value type (see IGrowableRaylibFontCreator's own remarks) -- GrowIfNeeded returns
        // the (possibly replaced) font via ref, so a successful grow must be written back onto
        // whichever of MeasurementFont/Font this Text's own copy actually came from.
        if (GrowIfNeeded(growCreator, ref primaryFont, LayoutFontSize, text))
        {
            if (measurementFont != null)
            {
                ContainedText.MeasurementFont = primaryFont;
            }
            else
            {
                ContainedText.ReplaceWithGrownFont(primaryFont);
            }
        }

        // Oversampling active: the separately-rasterized display font also needs the character, or
        // drawing would disagree with wrapping about whether it exists (design decision #3).
        if (measurementFont != null && displayFont.Texture.Id != measurementFont.Value.Texture.Id)
        {
            if (GrowIfNeeded(growCreator, ref displayFont, _oversampledRasterFontSize ?? LayoutFontSize, text))
            {
                ContainedText.ReplaceWithGrownFont(displayFont);
            }
        }

        GrowRunFonts(growCreator);
    }

    // Grows the font of each BBCode run with the characters of that run.
    void GrowRunFonts(IGrowableRaylibFontCreator growCreator)
    {
        foreach (InlineVariable run in ContainedText.InlineVariables)
        {
            if (GetRunFont(run) is not Font font || run.FontSource is not BmfcSave source)
            {
                continue;
            }

            Font runFont = font;
            if (RaylibFontOwnerRegistry.AreSameFont(font, CheckedFont))
            {
                // The text's own font has just been grown with the whole text.
                runFont = CheckedFont;
            }
            else
            {
                GrowRunFont(growCreator, run, ref runFont, source, source.FontSize);
            }
            if (runFont.Texture.Id != font.Texture.Id || runFont.GlyphCount != font.GlyphCount)
            {
                run.Value = runFont;
            }
        }
    }
#endif

    // The characters growth failed on for each font of a run, at any size, as _failedGrowthCharacters is for the text's
    // own font.
    readonly Dictionary<(string Font, bool IsBold, bool IsItalic), HashSet<int>> _failedRunCharacters = new();

    // The font of a BBCode run that sets one ([Font], [FontSize], [IsBold]...), else null.
    static RunFont? GetRunFont(InlineVariable run) =>
        run.VariableName == "BitmapFont" && run.Value is RunFont font ? font : null;

    (int Start, int End) GetRunRange(InlineVariable run)
    {
        // The runs of the previous text are still here when RawText has just changed.
        int length = ContainedText.RawText?.Length ?? 0;
        int start = Math.Min(run.StartIndex, length);
        return (start, start + Math.Min(run.CharacterCount, length - start));
    }

    // Runs on every wrap, so it reads the run's characters in place.
    bool LacksPrintableCharacter(InlineVariable run, RunFont font)
    {
        (int index, int end) = GetRunRange(run);
        while (index < end)
        {
            int codepoint = TextCodepoints.Read(ContainedText.RawText!, ref index);
            if (!font.HasCharacter(codepoint) && !TextCodepoints.IsControl(codepoint))
            {
                return true;
            }
        }
        return false;
    }

    // On raylib a font is a value, so font becomes the grown copy. fontSize is the in-memory size font was made at from
    // source, or null when it was made from source as it is.
    void GrowRunFont(GrowableFontCreator growCreator, InlineVariable run, ref RunFont font, BmfcSave source, float? fontSize)
    {
        if (!LacksPrintableCharacter(run, font))
        {
            return;
        }

        BmfcSave bmfcSave = fontSize == null ? source : ToInMemorySize(source, fontSize.Value);
        (int start, int end) = GetRunRange(run);
        string missing = font.GetMissingCharacters(ContainedText.RawText!.Substring(start, end - start));
        string fontIdentity = bmfcSave.FontFile ?? bmfcSave.FontName;
        (string, bool, bool) key = (fontIdentity, bmfcSave.IsBold, bmfcSave.IsItalic);
        if (!_failedRunCharacters.TryGetValue(key, out HashSet<int>? alreadyFailed))
        {
            alreadyFailed = new HashSet<int>();
            _failedRunCharacters.Add(key, alreadyFailed);
        }
        missing = GetCharactersToGrow(missing, alreadyFailed);
        if (missing.Length == 0)
        {
            return;
        }

        try
        {
#if XNALIKE
            IReadOnlyList<int>? failed = growCreator.TryAddGlyphs(font, bmfcSave, missing);
#else
            IReadOnlyList<int>? failed = growCreator.TryAddGlyphs(ref font, bmfcSave, missing);
#endif
            RecordFailedCharacters(failed ?? Array.Empty<int>(), alreadyFailed, fontIdentity);
        }
#if XNALIKE
        catch (Exception ex)
#else
        catch (Exception ex) when (ex is not global::RenderingLibrary.MissingGraphicsContextException)
#endif
        {
            RecordGrowthException(missing, alreadyFailed, growCreator, ex);
        }
    }

    // Drops control characters, which are layout and not glyphs, and the characters an earlier growth attempt already
    // failed on, so they are not retried and re-warned.
    static string GetCharactersToGrow(string missing, HashSet<int> alreadyFailed) =>
        HasPrintableCharacter(missing)
            ? TextCodepoints.ToText(TextCodepoints.Enumerate(missing)
                .Where(codepoint => !TextCodepoints.IsControl(codepoint) && !alreadyFailed.Contains(codepoint)))
            : string.Empty;

    // Records the outcome of growing missing (UTF-16 text) into the font; failed holds the code points
    // the font file has no glyph for.
    void RecordGrowthResult(string missing, IReadOnlyList<int> failed)
    {
        // fontFilePath is null for a family-name-resolved system font (UseCustomFont false);
        // Font is the only identity that applies there. When UseCustomFont is true, Font
        // still holds whatever unrelated default/last value it was constructed or last set
        // to (e.g. "Arial") -- CustomFontFile/fontFilePath is the actual font in that case.
        RecordFailedCharacters(failed, _failedGrowthCharacters, BmfcSave.ResolveTtfSourcePath(UseCustomFont, CustomFontFile, Font) ?? Font);

        foreach (int codepoint in TextCodepoints.Enumerate(missing))
        {
            if (!failed.Contains(codepoint))
            {
                _grownCharacters.Add(codepoint);
            }
        }
    }

    // Design decision #4: a glyph the font genuinely cannot render (no glyph in the source
    // font file) surfaces as a warning, matching PropertyAssignmentError's existing
    // pattern -- never a silent fallback to the space glyph. Remembered in alreadyFailed so it isn't
    // re-attempted (and re-warned) on every subsequent wrap.
    static void RecordFailedCharacters(IReadOnlyList<int> failed, HashSet<int> alreadyFailed, string? fontIdentity)
    {
        if (failed.Count > 0)
        {
            alreadyFailed.UnionWith(failed);
            CustomSetPropertyOnRenderableType.RaisePropertyAssignmentError(
                $"Font '{fontIdentity}' cannot render character(s) \"{TextCodepoints.ToText(failed)}\" -- " +
                "no glyph for them exists in the font file.");
        }
    }

    // Mirrors the try/catch around InMemoryFontCreator.TryCreateFont elsewhere in this file -- growth
    // can run synchronously from inside a property setter (Text=), so an uncaught exception would
    // escape into arbitrary game code instead of a render-time hook. The whole batch is remembered as
    // failed too (can't tell which characters caused it, e.g. the atlas hit its max size), so it isn't
    // retried (and re-warned) on every subsequent wrap.
    static void RecordGrowthException(string missing, HashSet<int> alreadyFailed, object growCreator, Exception ex)
    {
        alreadyFailed.UnionWith(TextCodepoints.Enumerate(missing));
        CustomSetPropertyOnRenderableType.RaisePropertyAssignmentError(
            $"Error growing font via {growCreator.GetType().Name}:\n{ex}");
    }

#if XNALIKE
    void GrowIfNeeded(IGrowableFontCreator growCreator, BitmapFont font, float fontSize, string text)
    {
        string missing = font.GetMissingCharacters(text);
        if (missing.Length == 0)
        {
            return;
        }

        missing = GetCharactersToGrow(missing, _failedGrowthCharacters);
        if (missing.Length == 0)
        {
            return;
        }

        BmfcSave bmfcSave = CreateInMemoryBmfcSave(fontSize);

        try
        {
            IReadOnlyList<int>? failed = growCreator.TryAddGlyphs(font, bmfcSave, missing);
            RecordGrowthResult(missing, failed ?? Array.Empty<int>());
        }
        catch (Exception ex)
        {
            RecordGrowthException(missing, _failedGrowthCharacters, growCreator, ex);
        }
    }
#else
    /// <returns>
    /// True if <paramref name="font"/> was replaced with the creator's current canonical font for this
    /// identity (growth supported and attempted) -- the caller must write it back onto whichever of
    /// its own Font/MeasurementFont properties it came from. False if growth isn't supported for this
    /// font (nothing to write back) or nothing was missing.
    /// </returns>
    bool GrowIfNeeded(IGrowableRaylibFontCreator growCreator, ref Font font, float fontSize, string text)
    {
        string missing = font.GetMissingCharacters(text);
        if (missing.Length == 0)
        {
            return false;
        }

        missing = GetCharactersToGrow(missing, _failedGrowthCharacters);
        if (missing.Length == 0)
        {
            return false;
        }

        BmfcSave bmfcSave = CreateInMemoryBmfcSave(fontSize);

        try
        {
            IReadOnlyList<int>? failed = growCreator.TryAddGlyphs(ref font, bmfcSave, missing);
            if (failed == null)
            {
                // Not created by this creator (or growth otherwise unsupported for it) -- font was left untouched, nothing to write back.
                return false;
            }

            RecordGrowthResult(missing, failed);
            return true;
        }
        catch (Exception ex) when (ex is not global::RenderingLibrary.MissingGraphicsContextException)
        {
            RecordGrowthException(missing, _failedGrowthCharacters, growCreator, ex);
            return false;
        }
    }
#endif

#if XNALIKE
    /// <summary>
    /// Replays <see cref="_grownCharacters"/> into <paramref name="font"/>, a brand-new BitmapFont
    /// <see cref="RegenerateOversampledFont"/> just built from <see cref="BmfcSave.Ranges"/> alone --
    /// see design decision #3. A no-op when nothing has ever been grown, or growth isn't supported.
    /// </summary>
    void ReplayGrownCharacters(BitmapFont font, BmfcSave bmfcSave)
    {
        if (_grownCharacters.Count == 0)
        {
            return;
        }

        if (CustomSetPropertyOnRenderableType.InMemoryFontCreator is not IGrowableFontCreator growCreator)
        {
            return;
        }

        string replay = TextCodepoints.ToText(_grownCharacters);
        try
        {
            growCreator.TryAddGlyphs(font, bmfcSave, replay);
        }
        catch (Exception ex)
        {
            CustomSetPropertyOnRenderableType.RaisePropertyAssignmentError(
                $"Error replaying grown characters into oversampled font via {growCreator.GetType().Name}:\n{ex}");
        }
    }
#else
    /// <summary>
    /// Replays <see cref="_grownCharacters"/> into <paramref name="font"/>, a brand-new font
    /// <see cref="RegenerateOversampledFont"/> just built from <see cref="BmfcSave.Ranges"/> alone --
    /// see design decision #3. A no-op when nothing has ever been grown, or growth isn't supported.
    /// </summary>
    void ReplayGrownCharacters(ref Font font, BmfcSave bmfcSave)
    {
        if (_grownCharacters.Count == 0)
        {
            return;
        }

        if (CustomSetPropertyOnRenderableType.InMemoryFontCreator is not IGrowableRaylibFontCreator growCreator)
        {
            return;
        }

        string replay = TextCodepoints.ToText(_grownCharacters);
        try
        {
            growCreator.TryAddGlyphs(ref font, bmfcSave, replay);
        }
        catch (Exception ex) when (ex is not global::RenderingLibrary.MissingGraphicsContextException)
        {
            CustomSetPropertyOnRenderableType.RaisePropertyAssignmentError(
                $"Error replaying grown characters into oversampled font via {growCreator.GetType().Name}:\n{ex}");
        }
    }
#endif
#endif

    public TextOverflowHorizontalMode TextOverflowHorizontalMode
    {
        // Currently GraphicalUiElement doesn't expose this property so we have to go through setting it by string:
        get => ContainedText.IsTruncatingWithEllipsisOnLastLine ? TextOverflowHorizontalMode.EllipsisLetter : TextOverflowHorizontalMode.TruncateWord;
        set
        {
            ContainedText.IsTruncatingWithEllipsisOnLastLine = value == TextOverflowHorizontalMode.EllipsisLetter;
            NotifyPropertyChanged();
            UpdateLayout();
        }
    }

    /// <summary>
    /// Whether the last visible line is truncated with a trailing ellipsis ("...") when the text
    /// overflows -- either a single line wider than the box, or (with
    /// <see cref="TextOverflowVerticalMode"/> set to <see cref="TextOverflowVerticalMode.TruncateLine"/>)
    /// the lines that fall past the box height.
    /// </summary>
    public bool IsTruncatingWithEllipsisOnLastLine
    {
        get => ContainedText.IsTruncatingWithEllipsisOnLastLine;
        set
        {
            ContainedText.IsTruncatingWithEllipsisOnLastLine = value;
            NotifyPropertyChanged();
            UpdateLayout();
        }
    }

    // NOTE: TextOverflowVerticalMode is intentionally NOT declared here. GraphicalUiElement (our base)
    // already exposes it with a backing field that its layout/pagination coordination reads (e.g.
    // DialogBox pagination, RefreshTextOverflowVerticalMode). Redeclaring it here hides that property
    // with a forward-to-renderable-only version, leaving the base field stuck at its default so
    // truncation silently stops working (broke DialogBox multi-page splitting). The inherited property
    // already forwards to the contained renderable, so no cast is needed to set it from a TextRuntime.

    /// <summary>
    /// Gets or sets the text rendering position mode to use for the contained text, overriding the default behavior if
    /// specified.
    /// </summary>
    /// <remarks>Set this property to control how text positioning is handled during rendering. If the value
    /// is <see langword="null"/>, the default rendering position mode is used. Changing this property affects only the
    /// contained text and does not impact other elements.</remarks>
    public TextRenderingPositionMode? TextRenderingPositionMode
    {
        get => ContainedText.OverrideTextRenderingPositionMode;
        set => ContainedText.OverrideTextRenderingPositionMode = value;
    }

    /// <summary>
    /// Gets or sets the raw text content displayed by the control. This is the value before line wrapping and bbcode parsing has been applied.
    /// </summary>
    /// <remarks>
    /// Setting this property updates the displayed text and may trigger layout changes if the text
    /// size affects the control's dimensions. If the control's width is set relative to its children and no maximum
    /// width is specified, the text will not be line-wrapped.
    /// If a <see cref="Gum.Localization.LocalizationService"/> is registered, the assigned value is passed through
    /// <see cref="Gum.Localization.LocalizationService.Translate"/> before being applied. To bypass translation
    /// (for example, for user-entered text), use <see cref="SetTextNoTranslate"/> instead.
    /// </remarks>
    public string? Text
    {
        get
        {
            return ContainedText.RawText;
        }
        set
        {
#if SKIA
            // Skia's own SetProperty("Text", ...) dispatch (Runtimes/SkiaGum/CustomSetPropertyOnRenderable.cs)
            // parses BBCode lazily at render time rather than eagerly like the shared SetText helper below,
            // so it isn't safe to redirect here yet -- tracked as a separate follow-up on #3706.
            AssignTextAndUpdateLayout(ContainedText, (runtime: this, value), static state =>
            {
                // Use SetProperty so it goes through the BBCode-checking methods
                state.runtime.SetProperty("Text", state.value);
                state.runtime.NotifyPropertyChanged();
            });
#else
            CustomSetPropertyOnRenderableType.SetText(ContainedText, this, "Text", value);
            NotifyPropertyChanged();
#endif
        }
    }

    /// <summary>
    /// Sets the text without applying localization/translation. Equivalent to calling
    /// <c>SetProperty("TextNoTranslate", value)</c>.
    /// </summary>
    /// <remarks>
    /// This is a method rather than a property because the "no translate" state is not preserved on
    /// the underlying text renderable — only the final string is stored. A corresponding getter would
    /// have no way to distinguish translated from untranslated text, so a property would be misleading.
    /// Use this for text that should not be localized, such as user-entered input in a TextBox.
    /// </remarks>
    public void SetTextNoTranslate(string? value)
    {
#if SKIA
        // See the Text setter above for why Skia stays on the SetProperty path for now.
        AssignTextAndUpdateLayout(ContainedText, (runtime: this, value), static state =>
        {
            state.runtime.SetProperty("TextNoTranslate", state.value);
            state.runtime.NotifyPropertyChanged(nameof(Text));
        });
#else
        CustomSetPropertyOnRenderableType.SetText(ContainedText, this, "TextNoTranslate", value);
        NotifyPropertyChanged(nameof(Text));
#endif
    }

    // A binding restores the key rather than the translation Text returns, which the setter would translate again.
    object? ILocalizedTextTarget.GetUnboundValue(string propertyName, object? getterValue)
    {
        if (propertyName != nameof(Text) || CustomSetPropertyOnRenderableType.LocalizationService == null)
        {
            return getterValue;
        }
        return CustomSetPropertyOnRenderableType.TryGetLocalizationKey(this) is { } key
            ? key
            : new NoTranslateText(Text);
    }

    bool ILocalizedTextTarget.TryRestoreUnboundValue(string propertyName, object? value)
    {
        if (propertyName == nameof(Text) && value is NoTranslateText noTranslate)
        {
            SetTextNoTranslate(noTranslate.Value);
            return true;
        }
        return false;
    }

    /// <summary>
    /// Raises the <see cref="Text"/> PropertyChanged notification without touching the underlying
    /// renderable. Used by Skia's property dispatcher (<c>Runtimes/SkiaGum/CustomSetPropertyOnRenderable.cs</c>),
    /// which sets <c>Text</c>/<c>RawText</c> directly instead of delegating back into <see cref="Text"/>
    /// or <see cref="SetTextNoTranslate"/> (doing so would re-enter <c>SetProperty</c> and recurse) —
    /// so it has no other way to notify subscribers like <c>TextBoxBase.OnTextChanged</c>, which
    /// TextBox's placeholder visibility and <c>TextChangedByUi</c> depend on. Internal: this is an
    /// implementation seam for same-assembly property dispatchers, not public API.
    /// </summary>
    internal void NotifyTextChanged() => NotifyPropertyChanged(nameof(Text));

    bool _localizeText = true;

    /// <summary>
    /// Whether this instance's <see cref="Text"/> is translated through the active
    /// <see cref="Gum.Localization.LocalizationService"/>. Defaults to true.
    /// </summary>
    /// <remarks>
    /// Unlike <see cref="SetTextNoTranslate"/>, which bypasses translation for a single assignment,
    /// this is a persistent, per-instance setting - useful for elements whose text is never
    /// translatable (e.g. numeric readouts). Toggling it re-derives the currently assigned text
    /// under the new setting; it does not affect text assigned via <see cref="SetTextNoTranslate"/>.
    /// </remarks>
    public bool LocalizeText
    {
        get => _localizeText;
        set
        {
            if (_localizeText != value)
            {
                _localizeText = value;
                NotifyPropertyChanged();
                string? originalText = CustomSetPropertyOnRenderableType.TryGetLocalizationKey(this);
                if (originalText != null)
                {
                    this.Text = originalText;
                }
            }
        }
    }

    /// <summary>
    /// Whether <see cref="Text"/> is parsed as BBCode. Defaults to true. When false the text is shown exactly
    /// as assigned, tags included; text-input controls such as TextBox set it to false (#8329). Changing it
    /// re-applies the current text under the new setting and lays the element out again.
    /// </summary>
    public bool IsBbCodeEnabled
    {
        get => ContainedText.IsBbCodeEnabled;
        set
        {
#if SKIA
            // The Skia Text re-parses its RawText itself when the flag changes.
            if (ContainedText.IsBbCodeEnabled != value)
            {
                AssignTextAndUpdateLayout(ContainedText, (text: ContainedText, value),
                    static state => state.text.IsBbCodeEnabled = state.value);
            }
#else
            CustomSetPropertyOnRenderableType.SetIsBbCodeEnabled(ContainedText, this, value);
#endif
        }
    }

    /// <summary>
    /// The lines of text after wrapping and bbcode parsing have been applied.
    /// </summary>
    public IReadOnlyList<string> WrappedText => ContainedText.WrappedText;

#if !RAYLIB && !SKIA
    /// <summary>
    /// Controls the draw order of letters within a line, which determines how
    /// adjacent glyphs overlap. See <see cref="Gum.Graphics.OverlapDirection"/>
    /// for details. Defaults to <see cref="OverlapDirection.RightOnTop"/>.
    /// </summary>
    /// <remarks>
    /// Not supported on Raylib or SkiaGum. Both draw a whole line/run in a single call into their
    /// respective text-rendering library (raylib's <c>DrawTextPro</c>, RichTextKit's
    /// <c>TextBlock.Paint</c>) rather than looping per-glyph the way this XNALIKE path does, so
    /// there's no per-glyph draw-order hook to expose. Intentionally XNALIKE-only.
    /// </remarks>
    public OverlapDirection OverlapDirection
    {
        get => ContainedText.OverlapDirection;
        set => ContainedText.OverlapDirection = value;
    }
#endif

#if SKIA
    // Every path that attaches a renderable (ctor, Clone, a fullInstantiation:false runtime given one later)
    // goes through SetContainedObject, so this one place gives the Text its owner for [State=Name] (#8176).
    protected override void OnContainedObjectSet(global::RenderingLibrary.Graphics.IRenderable? containedObject)
    {
        base.OnContainedObjectSet(containedObject);
        if (containedObject is Text text)
        {
            text.Owner = this;
        }
    }
#endif

    public override GraphicalUiElement Clone()
    {
        var toReturn = (TextRuntime)base.Clone();

        toReturn._containedText = null;
#if XNALIKE || RAYLIB
        // The cloned Text drops the source's hooks; wire this clone's now, since its lazy
        // ContainedText getter may not run before the first render.
        if (toReturn.RenderableComponent is Text clonedText)
        {
            clonedText.OnPreRender = toReturn.UpdateAutomaticFontOversampling;
            clonedText.OnGlyphGrowthCheck = toReturn.CheckAndGrowFont;
            clonedText.OnEllipsisAdded = toReturn.CheckAndGrowEllipsis;
            if (_oversampledFontHold != null)
            {
                // The fonts are the source's to release; the clone gets its own hold on them when it draws.
                toReturn._oversampledFontHold = null;
                clonedText.RestoreNormalFont(_oversampledFontHold.Font.Font);
                toReturn.ResetAutomaticOversamplingState();
            }
            if (IsWaitingForRetry(this))
            {
                _textsMissingCharacters.Add(toReturn, null);
            }
        }
#endif

        return toReturn;
    }

    #region Defaults

    // todo - add more here
    public static string DefaultFont = "Arial";
    public static int DefaultFontSize = 18;

#if !FRB
    // The constructor reads these, so a cached cut of the standard default state must see them change (#8615).
    static TextRuntime()
    {
        GumRuntime.StandardDefaultDelta.RegisterConstructorInputs(typeof(TextRuntime),
            () => new object?[] { DefaultFont, DefaultFontSize, DefaultTypeface, GraphicalUiElement.GlobalFontScale, AssignFontInConstructor },
            captured => ReferenceEquals(captured[0], DefaultFont) && (int)captured[1]! == DefaultFontSize &&
                Equals(captured[2], DefaultTypeface) && (float)captured[3]! == GraphicalUiElement.GlobalFontScale &&
                (bool)captured[4]! == AssignFontInConstructor);
    }
#endif

    /// <summary>
    /// Whether <c>RegenerateOversampledFont</c> (MonoGame/FNA/KNI and raylib; no effect on Skia) is allowed to regenerate fonts at a higher
    /// raster size than <see cref="FontSize"/> for crisper text under camera zoom. Off by default:
    /// pixel-art games deliberately want blocky/nearest-neighbor text, and whether a project wants
    /// oversampling at all is a project-wide decision, so a single global toggle (not a per-instance
    /// one) is sufficient for now. A per-instance override (letting individual TextRuntimes opt out of
    /// or into oversampling independently of this project-wide default) is a plausible future
    /// extension if a real need for mixed pixel-art/crisp text within one project shows up, but is not
    /// built here.
    /// A loaded project's <c>UseFontOversampling</c> setting turns it on too, until code sets this.
    /// </summary>
    public static bool UseFontOversampling
    {
        get => UseFontOversamplingFromCode ?? UseFontOversamplingFromProject;
        set => UseFontOversamplingFromCode = value;
    }

    /// <summary>What code set <see cref="UseFontOversampling"/> to, or null when it never did.</summary>
    internal static bool? UseFontOversamplingFromCode;

    /// <summary>The loaded project's setting, which applies while code has not set <see cref="UseFontOversampling"/>.</summary>
    internal static bool UseFontOversamplingFromProject;

    /// <summary>
    /// How far, in raster pixels, the settled oversampled size must be from what a Text was last
    /// rasterized at before automatic oversampling regenerates its font. Automatic oversampling never
    /// rebuilds while the zoom is changing; once the zoom holds still it rebuilds once, if the size moved
    /// at least this much. Defaults to 1.
    /// </summary>
    public static float OversamplingRegenerateThresholdPixels = 1f;

    /// <summary>
    /// Whether a Text should automatically grow its live font's glyph atlas in place when
    /// <see cref="Text"/> is assigned a character the font doesn't have yet (issue #4542), instead of
    /// silently falling back to the space glyph. Off by default, mirroring <see cref="UseFontOversampling"/>'s
    /// shape: games that never need it pay zero per-Text cost, and whether a project wants dynamic
    /// glyph growth at all is a project-wide decision. Requires an in-memory font creator that also
    /// implements the platform's growable-creator interface, registered via
    /// <c>CustomSetPropertyOnRenderable.InMemoryFontCreator</c> (KernSmith implements both) --
    /// <c>RenderingLibrary.Graphics.Fonts.IGrowableFontCreator</c> on MonoGame/KniGum/FnaGum,
    /// <c>RaylibGum.Renderables.IGrowableRaylibFontCreator</c> on Raylib (issue #4546).
    /// </summary>
    public static bool UseAutomaticFontGrowth = false;

    /// <summary>
    /// What a Text does when its font has no glyph for a character it shows (issue #6818). Such a
    /// character draws as blank space, so without a report a narrow font range fails silently. The
    /// message names the Text, the font, its size and the code points to add to the font ranges.
    /// Characters <see cref="UseAutomaticFontGrowth"/> adds never count as missing. Separate from
    /// <c>GraphicalUiElement.MissingFileBehavior</c>, which games set to throw: a missing file is an
    /// authoring mistake, but a missing character can come from runtime text such as a player name.
    /// Not used by SkiaGum, which draws from the whole typeface.
    /// </summary>
    public static MissingCharacterBehavior MissingCharacterBehavior = MissingCharacterBehavior.Report;

    /// <summary>
    /// The page width/height, in pixels, used as the growth ceiling for a font <see cref="UseAutomaticFontGrowth"/>
    /// grows, and as the bake size for a font <see cref="UseFontOversampling"/> regenerates -- both
    /// in-memory-only KernSmith fonts, never disk-persisted. <see cref="BmfcSave.OutputWidth"/>/
    /// <see cref="BmfcSave.OutputHeight"/>'s own default (512x256) is sized for a small persisted
    /// .fnt/.png cache file; reused as a growth ceiling it fills after only a handful of glyphs at any
    /// reasonable FontSize, throwing <c>KernSmith.AtlasPackingException</c>.
    /// The raylib font creator uses it for every font it makes, or the GPU's own limit when that is
    /// smaller. There it limits growth: a font whose ranges alone need more is still made, up to the GPU's limit.
    /// Lower this for a tighter VRAM budget. KernSmith's
    /// MonoGame/KNI/FNA font creator ignores it: its shared atlas holds the page-size cap.
    /// </summary>
    public static int MaxInMemoryFontAtlasSize = 4096;

    /// <summary>
    /// Indicates whether the font should be assigned during object construction.
    /// </summary>
    /// <remarks>Set this field to <see langword="true"/> to assign the font in the constructor, or to <see
    /// langword="false"/> to defer font assignment until later in the object's lifecycle. This can be set to false
    /// if TextRuntime instances are always given a custom font, so this can prevent unnecessary font loading/assignment.</remarks>
    public static bool AssignFontInConstructor = true;

    /// <summary>
    /// A default Typeface to assign to all new TextRuntime instances during construction.
    /// When set, this takes priority over <see cref="DefaultFont"/> and <see cref="DefaultFontSize"/>.
    /// When null, the default font is constructed from <see cref="DefaultFont"/> and <see cref="DefaultFontSize"/>.
    /// </summary>
#if RAYLIB
    public static Font? DefaultTypeface;

    [Obsolete("Use DefaultTypeface instead.")]
    public static Font? DefaultCustomFont
    {
        get => DefaultTypeface;
        set => DefaultTypeface = value;
    }
#elif SKIA
    public static SKTypeface? DefaultTypeface;
#else
    public static BitmapFont? DefaultTypeface;

    [Obsolete("Use DefaultTypeface instead.")]
    public static BitmapFont? DefaultCustomFont
    {
        get => DefaultTypeface;
        set => DefaultTypeface = value;
    }
#endif

    public float DefaultWidth = 0;
    public float DefaultHeight = 0;

    public DimensionUnitType DefaultWidthUnits = DimensionUnitType.RelativeToChildren;
    public DimensionUnitType DefaultHeightUnits = DimensionUnitType.RelativeToChildren;

    #endregion

    public TextRuntime(bool fullInstantiation = true, SystemManagers? systemManagers = null)
        : this(fullInstantiation, systemManagers, leaveLayoutSuspended: false)
    {
    }

    /// <summary>
    /// Creates the text, leaving its layout suspended when <paramref name="leaveLayoutSuspended"/> is true so the
    /// caller can apply a style and add it to its parent before its single font load and layout. The caller must
    /// call <see cref="GraphicalUiElement.ResumeLayout(bool)"/>, after adding it to its parent so sizes relative
    /// to the parent are not first laid out against the canvas.
    /// </summary>
    /// <param name="fullInstantiation">Whether to create the renderable. Without it nothing is suspended.</param>
    /// <param name="systemManagers">The managers the renderable is created for, or the default ones when null.</param>
    /// <param name="leaveLayoutSuspended">Whether to skip the resume at the end of construction.</param>
    internal TextRuntime(bool fullInstantiation, SystemManagers? systemManagers, bool leaveLayoutSuspended)
    {
        if (fullInstantiation)
        {
            this.SuspendLayout();
            var textRenderable = new Text(systemManagers ?? SystemManagers.Default);
#if !RAYLIB && !SKIA
            textRenderable.RenderBoundary = false;
#endif
#if XNALIKE || RAYLIB
            // Issue #4330 (manual-test finding): this must be wired here, not left to ContainedText's
            // lazy-init getter -- the field is assigned directly on the next line (not through that
            // property), so the getter's "if (_containedText == null)" branch never runs again once a
            // TextRuntime is constructed, and the automatic per-frame oversampling trigger (#4317)
            // silently never engages for any normally-constructed instance.
            textRenderable.OnPreRender = UpdateAutomaticFontOversampling;
            // Same landmine as OnPreRender above (issue #4542, Raylib parity #4546): must be wired
            // here too, or the automatic glyph-growth trigger silently never engages for any
            // normally-constructed TextRuntime, since ContainedText's lazy-init getter never runs
            // again once _containedText is assigned directly below.
            textRenderable.OnGlyphGrowthCheck = CheckAndGrowFont;
            textRenderable.OnEllipsisAdded = CheckAndGrowEllipsis;
#endif
            _containedText = textRenderable;

            SetContainedObject(textRenderable);

            Width = DefaultWidth;
            WidthUnits = DefaultWidthUnits;
            Height = DefaultHeight;
            HeightUnits = DefaultHeightUnits;
            if (AssignFontInConstructor)
            {
                if (DefaultTypeface != null)
                {
#if RAYLIB
                    this.Typeface = DefaultTypeface.Value;
#else
                    this.Typeface = DefaultTypeface;
#endif
                }
                else
                {
                    // The surrounding SuspendLayout/ResumeLayout pair coalesces these two
                    // assignments into a single font load at construction time. For default
                    // Arial-18 that load hits the embedded-resource cache and is free, but
                    // if a consumer overrides DefaultFont/DefaultFontSize to anything not
                    // pre-loaded, every `new TextRuntime()` pays a full font generation
                    // before the caller can configure further properties. There is no
                    // batching mechanism for "build many TextRuntimes, generate once."
                    // TODO: consider a sentinel-default-font scheme that defers the first
                    // load until the element is actually added to a managed root.
                    this.FontSize = DefaultFontSize;
                    this.Font = DefaultFont;
                }
            }
            HasEvents = false;

            textRenderable.RawText = "Hello World";
            if (!leaveLayoutSuspended)
            {
                this.ResumeLayout();
            }
        }
    }

#if !RAYLIB && !SKIA
    /// <inheritdoc cref="GraphicalUiElement.AddToManagers()"/>
    // Intentionally NOT widened to RAYLIB/SKIA even though sibling runtimes (SpriteRuntime,
    // ColoredRectangleRuntime, ContainerRuntime, etc.) already expose this wrapper on those
    // platforms and the base method it calls works everywhere -- this member is [Obsolete], and
    // gum-cross-platform-unification's rule is to never widen an obsolete member's footprint even
    // when the "outlier" reasoning would otherwise apply. Narrower footprint wins. (#3709)
    [Obsolete("Use the AddToRoot extension method instead (e.g. myText.AddToRoot()).")]
    public new void AddToManagers() => base.AddToManagers(SystemManagers.Default, layer: null);
#endif

    /// <summary>
    /// Returns the caret position nearest the specified screen position, the same as passing
    /// <see cref="TextHitMode.NearestCaretPosition"/>. This returns the index within the WrappedText, so to
    /// index in, you need to loop through each line.
    /// </summary>
    /// <param name="screenX">The screen x position, usually obtained by Cursor.XRespectingGumZoomAndBounds()</param>
    /// <param name="screenY">The screen y position, usually obtained by Cursor.YRespectingGumZoomAndBounds()</param>
    /// <returns>The index in the WrappedText</returns>
    public int GetCharacterIndexAtPosition(float screenX, float screenY) => ContainedText.GetCharacterIndexAtPosition(screenX, screenY);

    /// <summary>
    /// Returns the index of the character at the specified screen position, within the WrappedText.
    /// </summary>
    /// <param name="screenX">The screen x position, usually obtained by Cursor.XRespectingGumZoomAndBounds()</param>
    /// <param name="screenY">The screen y position, usually obtained by Cursor.YRespectingGumZoomAndBounds()</param>
    /// <param name="mode">Whether to return the character under the point (or -1) or the nearest caret position.</param>
    /// <returns>The index in the WrappedText, or -1 when <see cref="TextHitMode.CharacterUnderPoint"/> finds no character</returns>
    public int GetCharacterIndexAtPosition(float screenX, float screenY, TextHitMode mode) =>
        ContainedText.GetCharacterIndexAtPosition(screenX, screenY, mode);

    /// <summary>
    /// Returns the BBCode tag named <paramref name="tagName"/> that contains the character at
    /// <paramref name="index"/>, or null if there is none. The index is in the text as displayed (BBCode
    /// removed), the same index <see cref="GetCharacterIndexAtPosition(float, float, TextHitMode)"/> returns, so the two combine to
    /// find the tag under the cursor: <c>text.GetTagAtIndex("Link", text.GetCharacterIndexAtPosition(x, y, TextHitMode.CharacterUnderPoint))</c>.
    /// </summary>
    /// <remarks>
    /// If tags of the same name are nested, the innermost one is returned. Only tags the parser
    /// recognizes (see <see cref="BbCodeParser.KnownTags"/>) can be found, and a tag needs its closing
    /// tag to be found.
    /// </remarks>
    /// <param name="tagName">The tag name, such as "Link". Case is ignored.</param>
    /// <param name="index">The index in the text as displayed.</param>
    /// <returns>The tag's name, argument, and range, or null if no such tag contains the index.</returns>
    public TextTagSpan? GetTagAtIndex(string tagName, int index)
    {
        List<FoundTag>? tags = ContainedText.ParsedBbCodeTags;
        if (tags == null)
        {
            return null;
        }

        // Tags are ordered by where they open, so the last match is the innermost.
        TextTagSpan? innermost = null;
        for (int i = 0; i < tags.Count; i++)
        {
            FoundTag tag = tags[i];
            int start = tag.Open.StartStrippedIndex;
            int end = tag.Close.StartStrippedIndex;
            if (index >= start && index < end && string.Equals(tag.Name, tagName, StringComparison.OrdinalIgnoreCase))
            {
                innermost = new TextTagSpan(tag.Name, tag.Open.Argument, start, end);
            }
        }

        return innermost;
    }
}

/// <summary>
/// What a Text does with a character its font has no glyph for. See
/// <see cref="TextRuntime.MissingCharacterBehavior"/>.
/// </summary>
public enum MissingCharacterBehavior
{
    /// <summary>The character draws as '?' and nothing is reported.</summary>
    ConsumeSilently,
    /// <summary>
    /// Raises <c>CustomSetPropertyOnRenderable.PropertyAssignmentError</c> (also written to
    /// <see cref="System.Console.Error"/>) once per font and character for the whole process.
    /// </summary>
    Report,
    /// <summary>
    /// Throws an <see cref="System.InvalidOperationException"/> every time a Text wraps text holding
    /// the character. Meant for debug builds and tests that should fail on a font range gap.
    /// </summary>
    ThrowException
}
