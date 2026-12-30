using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using RenderingLibrary.Math;
using ToolsUtilitiesStandard.Helpers;
using static Raylib_cs.Raylib;

namespace Gum.Renderables;

/// <summary>
/// This enum defines the ways the renderer can align
/// text, which can affect clarity - especially with
/// small fonts when drawing with point sampling
/// </summary>
public enum TextRenderingPositionMode
{
    /// <summary>
    /// In this mode, the renderer will ensure text renders at
    /// a whole pixel which can avoid artifacting on small fonts
    /// </summary>
    SnapToPixel,
    
    /// <summary>
    /// In this mode the renderer will render text at its
    /// specified position, even if that's a fractional or
    /// subpixel.
    /// </summary>
    FreeFloating,
}

/// <summary>
/// This enum defines the way the renderer can round text
/// rendering to the nearest pixel. This only applies if
/// TextRenderingPositionMode is set to SnapToPixel
/// </summary>
/// <remarks>
/// Raylib-only (#3708): XNALIKE and Skia both hardcode away-from-zero rounding (matching
/// <c>MathFunctions.RoundToInt</c>) with no Floor/Ceiling knob and no reported jitter. Raylib scales a live
/// TTF via <c>DrawTextPro</c>/<c>MeasureTextEx</c> rather than blitting pre-baked, integer-advance
/// bitmap glyphs, so fractional advances are far more common here, and always-round-to-nearest could
/// visibly jitter inter-character spacing for some fonts. No platform has asked for Floor/Ceiling.
/// </remarks>
public enum TextPositionRoundingMode
{
    /// <summary>
    /// This mode does special integer rounding to the nearest
    /// pixel and will round midpoints away from zero.
    /// </summary>
    RoundToInt,
    
    /// <summary>
    /// This mode always rounds to floor, which may reduce
    /// render jittering affecting the spacing between text.
    /// Use this if your default rendering behavior rounds
    /// to floor for subpixels.
    /// </summary>
    Floor,
    
    /// <summary>
    /// This mode always rounds to ceiling, which may reduce
    /// render jittering affecting the spacing between text.
    /// Use this if your default rendering behavior rounds
    /// to ceiling for subpixels.
    /// </summary>
    Ceiling,
}


#region LetterCustomization

/// <summary>
/// Mirrors <c>RenderingLibrary.Graphics.LetterCustomization</c> on the MonoGame-family runtime -
/// the per-letter styling a <c>[Custom]</c> callback can apply. ScaleX/ScaleY/RotationDegrees change only how
/// the letter is drawn, as on MonoGame: it is scaled about the cell point ScaleXOrigin/ScaleYOrigin name
/// (Center by default) and turned about the scaled cell's top-left; layout and the next letter do not move.
/// </summary>
public struct LetterCustomization
{
    public float? XOffset;
    public float? YOffset;
    public System.Drawing.Color? Color;
    public float? ScaleX;
    public HorizontalAlignment? ScaleXOrigin;
    public float? ScaleY;
    public VerticalAlignment? ScaleYOrigin;
    public float? RotationDegrees;
    public char? ReplacementCharacter;
}

#endregion

#region ParameterizedLetterCustomizationCall

/// <summary>
/// Mirrors <c>RenderingLibrary.Graphics.ParameterizedLetterCustomizationCall</c> on the
/// MonoGame-family runtime. Resolves <see cref="FunctionName"/> against <see cref="Text.Customizations"/>
/// / <see cref="Text.ContextCustomizations"/> lazily (rather than capturing the delegate at parse time)
/// so registering the callback after the markup is assigned still takes effect at draw time.
/// </summary>
public class ParameterizedLetterCustomizationCall
{
    public string FunctionName { get; set; } = string.Empty;

    public Func<int, string, LetterCustomization>? Function
    {
        get
        {
            if (!string.IsNullOrEmpty(FunctionName) && Text.Customizations.TryGetValue(FunctionName, out var func))
            {
                return func;
            }
            return null;
        }
    }

    public Func<int, string, LetterCustomization, LetterCustomization>? ContextFunction
    {
        get
        {
            if (!string.IsNullOrEmpty(FunctionName) && Text.ContextCustomizations.TryGetValue(FunctionName, out var func))
            {
                return func;
            }
            return null;
        }
    }

    public int CharacterIndex { get; set; }

    public string TextBlock { get; set; } = string.Empty;

    /// <summary>A built-in effect (<c>[Wave]</c>, <c>[Rainbow]</c>, ...) applied to this letter instead of a named function.</summary>
    internal Gum.Wireframe.BbCodeTextEffect? BuiltInEffect { get; set; }
}

#endregion

public class Text : IVisible, IRenderableIpso,
    IRewrappableText, IFormsText, ICloneable, IStyledLineMeasurer, IGlobalFontScaleText
{
    public Text Clone()
    {
        var newInstance = (Text)this.MemberwiseClone();
        newInstance.mParent = null;
        newInstance.mChildren = new();
        // MemberwiseClone shares these lists; give the clone its own copies so re-wrapping or
        // re-parsing markup on one instance doesn't rewrite the other's lines or runs.
        newInstance.mWrappedText = new List<string>(mWrappedText);
        newInstance.mPreviousWrappedText = new List<string>();
        newInstance.InlineVariables = new List<InlineVariable>(InlineVariables);
        // The splitter caches runs for this instance's lines and variables; shared, two Texts would clear
        // each other's cache every frame.
        newInstance._styledSubstringSplitter = new StyledSubstringSplitter();
        newInstance._styledRunScratch = Array.Empty<StyledRunDraw>();
        // These call back into the source's runtime; the clone's runtime wires its own.
        newInstance.OnPreRender = null;
        newInstance.OnGlyphGrowthCheck = null;
        newInstance.OnEllipsisAdded = null;
        return newInstance;
    }

    object ICloneable.Clone() => Clone();

    /// <summary>
    /// The line height as defined by the font, ignoring FontScale.
    /// </summary>
    private int _lineHeightInPixels;

    /// <summary>
    /// The descender height (line height minus baseline) as defined by the font, ignoring FontScale.
    /// Recovered from the loaded .fnt's lineHeight/base, or from the glyph offsets of a TTF loaded via
    /// LoadFontEx; defaults to 2 for raylib's built-in default font and sprite-sheet fonts.
    /// </summary>
    private int _descenderHeight = 2;

    /// <summary>
    /// Stores the width of the text object's texture before it has had a chance to render, not including
    /// the FontScale.
    /// </summary>
    /// <remarks>
    /// A text object may need to be positioned according to its dimensions. Normally this would
    /// use a text's render target texture. In some situations (before the render pass has occurred,
    /// or when using character-by-character rendering), the text may not have a render target texture.
    /// Therefore, the pre-rendered values provide size information.
    /// </remarks>
    int? mPreRenderWidth;
    /// <summary>
    /// Stores the height of the text object's texture before it has had a chance to render, not including
    /// the FontScale.
    /// </summary>
    /// <remarks>
    /// See mPreRenderWidth for more information about this member.
    /// </remarks>
    int? mPreRenderHeight;

    bool IWrappedText.IsMidWordLineBreakEnabled => true;

    /// <summary>
    /// Project-wide default font for newly constructed <see cref="Text"/> renderables.
    /// When unset (<c>BaseSize == 0</c>), the constructor falls back to raylib's built-in
    /// pixel font via <see cref="GetFontDefault"/>. Set this once at startup — typically
    /// after <c>LoadFontEx</c> — to make every <c>TextRuntime</c> created thereafter pick
    /// up the chosen font, including instances that don't go through the Forms
    /// <c>Styling</c> pipeline (e.g. raw <c>TextRuntime</c> headers in sample screens).
    /// Issue #2757.
    /// </summary>
    public static Font DefaultFont { get; set; }

    /// <summary>
    /// Registry of simple per-letter callbacks for the <c>[Custom=Name]</c> BBCode tag, keyed by name.
    /// Mirrors <c>RenderingLibrary.Graphics.Text.Customizations</c> on the MonoGame-family
    /// runtime so a callback registered by name behaves the same on every platform.
    /// </summary>
    public static Dictionary<string, Func<int, string, LetterCustomization>> Customizations { get; private set; }
        = new();

    /// <summary>
    /// Registry of context-aware per-letter callbacks for the <c>[Custom=Name]</c> BBCode tag - the
    /// callback receives the <see cref="LetterCustomization"/> produced by any enclosing <c>[Custom]</c>
    /// tag so nested tags can chain (e.g. an outer tag sets Color, an inner tag darkens it). Checked
    /// before <see cref="Customizations"/> when both are registered under the same name. Mirrors
    /// <c>RenderingLibrary.Graphics.Text.ContextCustomizations</c> on the MonoGame-family runtime.
    /// </summary>
    public static Dictionary<string, Func<int, string, LetterCustomization, LetterCustomization>> ContextCustomizations { get; private set; }
        = new();

    public Vector2 Position;
    
    /// <summary>
    /// Whether the renderer should snap text rendering to whole pixels or not. Default
    /// behavior is to snap as this prevents baseline misalignment and artifacts for
    /// small fonts.
    /// </summary>
    public static TextRenderingPositionMode TextRenderingPositionMode = TextRenderingPositionMode.SnapToPixel;

    /// <summary>
    /// Per-instance override for <see cref="TextRenderingPositionMode"/>. When null (the default),
    /// this Text uses the static <see cref="TextRenderingPositionMode"/>; when set, it overrides the
    /// static default for this instance only. Mirrors the MonoGame Text renderable.
    /// </summary>
    public TextRenderingPositionMode? OverrideTextRenderingPositionMode;

    /// <summary>
    /// The position mode actually applied when drawing this Text: the per-instance
    /// <see cref="OverrideTextRenderingPositionMode"/> when set, otherwise the static
    /// <see cref="TextRenderingPositionMode"/>. Matches the MonoGame BitmapFont resolution.
    /// </summary>
    internal TextRenderingPositionMode EffectiveTextRenderingPositionMode =>
        OverrideTextRenderingPositionMode ?? TextRenderingPositionMode;


    /// <summary>
    /// How the renderer should round text rendering to whole pixels. Only applies if
    /// TextRenderingPositionMode is SnapToPixel. Default is to use special integer rounding.
    /// </summary>
    public static TextPositionRoundingMode TextPositionRoundingMode = TextPositionRoundingMode.RoundToInt;

    List<string> mWrappedText = new List<string>();

    // Scratch for the lines of the last wrap, so re-wrapping keeps the strings of lines that did not change.
    List<string> mPreviousWrappedText = new List<string>();
    StyledSubstringSplitter _styledSubstringSplitter = new StyledSubstringSplitter();

    // What DrawStyledLine resolves for each run of the line it is drawing: colour, font, sizes, width and
    // [Custom] offsets. Kept on the Text so a styled line is drawn without allocating (#6426).
    private struct StyledRunDraw
    {
        public Color Color;
        public Font Font;
        public float DrawSize;
        public float Scale;
        /// <summary>The factor the run's glyphs are stretched by, which the outline thickness is stretched by (#6669).</summary>
        public float OutlineScale;
        /// <summary>The run's line height and baseline (from the line top) in pixels, from the run's own font.</summary>
        public float LineHeight;
        public float BaselineFromTop;
        /// <summary>How far below the run's top its font is drawn, so its baseline lands on <see cref="BaselineFromTop"/>.</summary>
        public float DrawnTop;
        public float Width;
        /// <summary>LetterSpacing at the run's scale: raylib's spacing argument, between the run's letters.</summary>
        public float Spacing;
        /// <summary>The LetterSpacing before the run's first letter, when an earlier run on the line has a letter.</summary>
        public float GapBefore;
        public string Text;
        public float XOffset;
        public float YOffset;
        public float Rotation;
        public float ScaleX;
        public float ScaleY;
        public HorizontalAlignment ScaleXOrigin;
        public VerticalAlignment ScaleYOrigin;
    }

    StyledRunDraw[] _styledRunScratch = Array.Empty<StyledRunDraw>();
    float? mWidth = 200;
    float mHeight = 200;

    IRenderableIpso? mParent;

    ObservableCollectionNoReset<IRenderableIpso> mChildren;

    ColorOperation IRenderableIpso.ColorOperation => ColorOperation.Modulate;

    bool IRenderableIpso.ClipsChildren
    {
        get
        {
            return false;
        }
    }


    public IRenderableIpso? Parent
    {
        get { return mParent; }
        set
        {
            if (mParent != value)
            {
                if (mParent != null)
                {
                    mParent.Children.Remove(this);
                }
                mParent = value;
                if (mParent != null)
                {
                    mParent.Children.Add(this);
                }
            }
        }
    }

    public float Z
    {
        get;
        set;
    }

    public string? FontFamily
    {
        get; set;
    }

    Font _font;
    public Font Font
    {
        get
        {
            if (_font.BaseSize == 0)
            {
                _font = GetFontDefault();
            }

            return _font;
        }
        set
        {
            GlobalFontScaleInFont = 1;
            _globalFontScaleOfResolvedFont = null;
            SetFont(value);
        }
    }

    // Changes the font without forgetting what GlobalFontScale it is for: the resolved font, a grown copy of it, or
    // an oversampled one.
    private void SetFont(Font value)
    {
        // Raylib_cs.Font is a struct, so font identity is compared via the loaded atlas texture id.
        bool isNewFont = _font.Texture.Id != value.Texture.Id;

        _font = value;

        // cache this to make checking this faster
        UpdateLineHeightInPixels();

        if (isNewFont)
        {
            // A font reassignment invalidates any wrap/pre-render dimensions measured against
            // the previous font -- most notably raylib's native GetFontDefault() placeholder,
            // which this.Font's getter substitutes until a real font is resolved and assigned.
            // Without this, RawText set before the real font resolves (e.g. under
            // IsAllLayoutSuspended, where Text assignment isn't suspend-aware but font
            // resolution is -- see issue #4853) leaves WrappedTextWidth/mPreRenderWidth
            // permanently measured against the small placeholder font's metrics; nothing else
            // re-wraps just because Font changed underneath. Mirrors the MonoGame/KNI/FNA Text's
            // BitmapFont setter (RenderingLibrary/Graphics/Text.cs), which already calls
            // AssignBitmapFontAndRefresh on every real font reassignment. Both calls are no-ops
            // while RawText is still null (e.g. the very first assignment, from the constructor).
            WrapAndMeasure();
        }
    }

    /// <summary>
    /// How much of <see cref="SystemManagers.GlobalFontScale"/> the size of this text's normal font already holds: the
    /// scale the font was made for, or 1 when it is a font of the plain size that gets stretched. Set by
    /// <see cref="AssignResolvedFont"/>.
    /// </summary>
    internal float GlobalFontScaleInFont { get; private set; } = 1;

    // The GlobalFontScale the font was picked for, or null when it was assigned directly and must not be picked again.
    float? _globalFontScaleOfResolvedFont;

    bool IGlobalFontScaleText.IsFontForOtherGlobalFontScale =>
        _globalFontScaleOfResolvedFont is float scale && scale != SystemManagers.GlobalFontScale;

    /// <summary>
    /// Assigns the font the font properties resolve to at the current <see cref="SystemManagers.GlobalFontScale"/>.
    /// <paramref name="globalFontScaleInFont"/> is how much of that scale the font's size holds.
    /// </summary>
    internal void AssignResolvedFont(Font font, float globalFontScaleInFont)
    {
        float globalFontScale = SystemManagers.GlobalFontScale;
        bool isScaleChanged = (_globalFontScaleOfResolvedFont ?? 1) != globalFontScale || GlobalFontScaleInFont != globalFontScaleInFont;
        GlobalFontScaleInFont = globalFontScaleInFont;
        // A struct, so font identity is compared via the loaded atlas texture id.
        if (Font.Texture.Id != font.Texture.Id)
        {
            SetFont(font);
        }
        else if (isScaleChanged)
        {
            // The same font wraps differently at another scale.
            WrapAndMeasure();
        }
        _globalFontScaleOfResolvedFont = globalFontScale;
    }

    /// <summary>Replaces the drawn font with a copy of it that has more characters.</summary>
    internal void ReplaceWithGrownFont(Font font) => SetFont(font);

    float _oversampleCompensationScale = 1;

    /// <summary>
    /// Internal-only multiplicative compensation for automatic font oversampling (issue #4330, Raylib
    /// parity for #4317). Composes with the public <see cref="FontScale"/> instead of overwriting it --
    /// the raster swaps to a higher-resolution <see cref="Font"/> under zoom, and this scale shrinks it
    /// back down to the requested on-screen size. Affects plain text draw size (<see cref="DrawPlainLine"/>),
    /// the pinned layout size, and -- since issue #4365 -- an inline run's default or [FontScale=...]
    /// resolution (<see cref="ResolveRunFont"/>). A run that swaps in a differently-resolved font
    /// ([FontSize=...]/[IsBold=...]/[IsItalic=...]/[OutlineThickness=...]) still keeps drawing at its
    /// own resolved size, unaffected by oversampling (a documented limitation, not an oversight:
    /// composing compensation into that resolution risks destabilizing the line-height/baseline math
    /// those runs already depend on). Defaults to 1 (no compensation).
    /// </summary>
    internal float OversampleCompensationScale
    {
        get => _oversampleCompensationScale;
        set
        {
            TextWrapInput.Set(this, ref _oversampleCompensationScale, value);
        }
    }

    Font? _measurementFont;
    int _measurementLineHeight;
    int _measurementDescenderHeight;

    /// <summary>
    /// Optional font used for layout measurement (<see cref="WrappedTextWidth"/>/<see cref="WrappedTextHeight"/>/
    /// word-wrap) instead of the live <see cref="Font"/> (issue #4330, mirroring #4309 on the MonoGame side).
    /// When set, <see cref="Font"/> is still used to draw glyphs, but never to measure them -- so layout
    /// stays stable even while <see cref="Font"/> is being regenerated at different raster sizes under
    /// camera-zoom oversampling, whose rasterized glyph metrics are not exact multiples of each other
    /// across raster sizes. Null (the default) falls back to measuring the live <see cref="Font"/> directly,
    /// i.e. today's unchanged behavior.
    /// </summary>
    internal Font? MeasurementFont
    {
        get => _measurementFont;
        set
        {
            _measurementFont = value;
            if (value != null)
            {
                GetLineHeightAndDescender(value.Value, out _measurementLineHeight, out _measurementDescenderHeight);
            }
            WrapAndMeasure();
        }
    }

    Font EffectiveMeasurementFont => _measurementFont ?? Font;

    /// <summary>
    /// Runs once per frame during this Text's <see cref="PreRender()"/>. Used by <c>TextRuntime</c> to
    /// automatically re-rasterize at the current camera/layer zoom (issue #4330, Raylib parity for
    /// #4317) -- kept here rather than on the runtime because PreRender is the render-time hook the
    /// layered draw path already calls per visible renderable. The argument is the managers of the
    /// renderer drawing this Text, or null when the caller has none.
    /// </summary>
    internal Action<ISystemManagers?>? OnPreRender;

    /// <summary>
    /// Runs synchronously at the top of every <see cref="UpdateWrappedText"/> call, before wrapping.
    /// Used by <c>TextRuntime</c> (issue #4546, Raylib parity for #4542) to detect a character this
    /// Text's live font is missing and grow it in place -- unlike <see cref="OnPreRender"/>'s
    /// once-per-frame cadence, this can't be deferred: a property setter like <c>Text</c> wraps before
    /// it returns (e.g. a TextBox keystroke), so wrap measurement must already see the grown glyph.
    /// </summary>
    internal Action? OnGlyphGrowthCheck;

    /// <summary>
    /// Runs when a wrap cut the text and ended it with "...", which <see cref="RawText"/> does not hold, so
    /// <c>TextRuntime</c> can grow or report the period. Returns whether to wrap again, because the "..." now measures
    /// differently.
    /// </summary>
    internal Func<bool>? OnEllipsisAdded;

    // Set by PostponeGlyphCheck: setting the width or reading the measured size runs OnGlyphGrowthCheck again.
    bool _isGlyphCheckPending;

    /// <summary>
    /// Called by <see cref="OnGlyphGrowthCheck"/> when it cannot tell yet which characters are missing, because the
    /// font or the text can still change. The check runs again the next time <see cref="Width"/> is set, also to
    /// the same value, or the measured size is read.
    /// </summary>
    internal void PostponeGlyphCheck() => _isGlyphCheckPending = true;

    // Every read of the measured size calls this first, so layout never sizes to the '?' of a character that the
    // postponed check then grows. A check that is postponed again changed no glyph, so it does not wrap.
    private void RunPendingGlyphCheck()
    {
        if (!_isGlyphCheckPending)
        {
            return;
        }
        _isGlyphCheckPending = false;
        OnGlyphGrowthCheck?.Invoke();
        if (!_isGlyphCheckPending)
        {
            WrapAndMeasure();
        }
    }

    /// <summary>
    /// The scale applied when drawing plain (non-BBCode) text: composes the public <see cref="FontScale"/>
    /// with the part of <see cref="SystemManagers.GlobalFontScale"/> the font does not hold and
    /// <see cref="OversampleCompensationScale"/>.
    /// </summary>
    private float EffectiveFontScale => NominalFontScale * _oversampleCompensationScale;

    // The part of GlobalFontScale a font does not hold, which stretches it.
    private static float GetGlobalStretch(float globalFontScaleInFont) => SystemManagers.GlobalFontScale / globalFontScaleInFont;

    // What a length given in unscaled pixels (LetterSpacing, the shadow offset) is multiplied by.
    private float PixelScale => FontScale * SystemManagers.GlobalFontScale;

    /// <summary>
    /// The scale applied to pre-rendered layout sizes (box width/height, vertical origin offsets). When a
    /// <see cref="MeasurementFont"/> is pinned, pre-rendered sizes were already measured against that
    /// STABLE font in base units, so only the base <see cref="FontScale"/> applies -- the compensation
    /// exists solely to shrink the oversampled <see cref="Font"/>'s larger raster back down for DRAWING,
    /// not for a size that's already correctly baselined. Falls back to <see cref="EffectiveFontScale"/>
    /// when unset (matches today's unchanged behavior, since compensation defaults to 1 with no active
    /// oversampling).
    /// </summary>
    private float MeasurementFontScale => _measurementFont != null ? NominalFontScale : EffectiveFontScale;

    /// <summary>
    /// The scale this text draws at without <see cref="OversampleCompensationScale"/>:
    /// <see cref="FontScale"/> composed with the part of <see cref="SystemManagers.GlobalFontScale"/> the font's own
    /// size does not hold.
    /// </summary>
    internal float NominalFontScale => FontScale * GetGlobalStretch(GlobalFontScaleInFont);

    // Issue #4370 (MonoGame parity): word-wrap must convert a Width constraint using the UNcompensated
    // scale, since wrap decisions measure words against EffectiveMeasurementFont (native units). Already
    // a no-op today (this class's own public FontScale never bakes in compensation, unlike MonoGame's
    // Text.cs), but wiring it explicitly -- rather than relying on the interface default falling back to
    // FontScale -- keeps this correct by construction if that ever changes.
    float IWrappedText.WordWrapFontScale => MeasurementFontScale;

    /// <summary>
    /// Swaps in <paramref name="oversampledFont"/> as the DISPLAY font for camera-zoom oversampling
    /// (issue #4330, mirroring #4309), pinning the outgoing (native) <see cref="Font"/> as
    /// <see cref="MeasurementFont"/> first if nothing is pinned yet. Layout keeps measuring against
    /// whatever was actually being shown up to this point, instead of jumping to a different raster
    /// size's own (differently-rasterized) measurement.
    /// </summary>
    internal void SetOversampledDisplayFont(Font oversampledFont)
    {
        // A superseded oversampled font is not unloaded here: other texts can share it, so TextRuntime's
        // shared-font map unloads it once no text uses it (#4364, #6814).
        if (MeasurementFont == null)
        {
            MeasurementFont = Font;
        }

        if (_font.Texture.Id != oversampledFont.Texture.Id || _font.BaseSize != oversampledFont.BaseSize)
        {
            SetFont(oversampledFont);
            WrapAndMeasure();
        }
    }

    /// <summary>
    /// Undoes <see cref="SetOversampledDisplayFont"/>: draws with the normal font again, which layout measured with all
    /// along. Does nothing when this no longer draws with <paramref name="oversampledFont"/>.
    /// </summary>
    internal void RestoreNormalFont(Font oversampledFont)
    {
        if (_measurementFont is not Font normalFont || !RaylibFontOwnerRegistry.AreSameFont(_font, oversampledFont))
        {
            return;
        }
        _measurementFont = null;
        _oversampleCompensationScale = 1;
        SetFont(normalFont);
        WrapAndMeasure();
    }

    // raylib's text functions take no kerning input, so .fnt kerning pairs are not applied on raylib by design.
    // See https://github.com/vchelaru/Gum/issues/8210.
    private static Vector2 MeasureBlankedText(Font font, string text, float fontSize, float spacing) =>
        MeasureTextEx(font, ControlCharacterBlanker.Blank(text, expandTabs: !RaylibFontMetricsRegistry.HasTabGlyph(font), mapLineBreaks: true), fontSize, spacing);

    /// <summary>
    /// How much of a line's width its last character adds when that character is whitespace, 0 otherwise. A line is
    /// centered or right-aligned without it, as MonoGame's <c>BitmapFont.MeasureString</c> does with
    /// <see cref="HorizontalMeasurementStyle.TrimRight"/>: only one character is dropped, the letter spacing
    /// before it stays, and a mandatory line break after it is skipped (#9970).
    /// </summary>
    private static float MeasureTrailingWhitespace(Font font, ReadOnlySpan<char> line, float fontSize)
    {
        int last = line.Length - 1;
        if (last > 0 && MandatoryLineBreak.IsBreak(line[last]))
        {
            last--;
        }
        if (last < 0 || !char.IsWhiteSpace(line[last]) || MandatoryLineBreak.IsBreak(line[last]))
        {
            return 0;
        }

        // The constant keeps drawing an unchanged line free of allocations.
        string whitespace = line[last] == ' ' ? " " : line[last].ToString();
        return MeasureBlankedText(font, whitespace, fontSize, 0).X;
    }

    private static void DrawBlankedText(Font font, string text, Vector2 position, Vector2 origin, float rotation,
        float fontSize, float spacing, Color tint) =>
        DrawTextPro(font, ControlCharacterBlanker.Blank(text, expandTabs: !RaylibFontMetricsRegistry.HasTabGlyph(font), mapLineBreaks: true), position, origin, rotation, fontSize, spacing, tint.WithContainerAlpha());

    /// <summary>
    /// Sums the pixel width of the widest of <paramref name="lines"/> when measured with
    /// <paramref name="font"/> at its own <see cref="Font.BaseSize"/> -- used to derive the ACTUAL
    /// measured-width oversample compensation ratio (issue #4330, mirroring #4309's
    /// <c>BitmapFont.GetRequiredWidthAndHeight</c> use) rather than a naive FontSize/rasterFontSize ratio.
    /// </summary>
    internal static float MeasureLinesWidth(Font font, IEnumerable<string> lines)
    {
        float maxWidth = 0;
        foreach (string line in lines)
        {
            maxWidth = System.Math.Max(maxWidth, MeasureBlankedText(font, line, font.BaseSize, 0).X);
        }
        return maxWidth;
    }

    private void UpdateLineHeightInPixels()
    {
        GetLineHeightAndDescender(_font, out _lineHeightInPixels, out _descenderHeight);
    }

    /// <summary>
    /// A Gum bitmap font records its .fnt lineHeight/base when loaded (keyed by atlas texture id),
    /// because raylib's Font struct can't hold them. Use those so line height includes the
    /// descender region exactly as the MonoGame BitmapFont does — otherwise a Text (and any
    /// container sized RelativeToChildren around it, e.g. a ListBoxItem) is short by that region.
    /// Fonts without recorded metrics (raylib's built-in default, a TTF from raylib's own LoadFontEx) fall back to
    /// native measurement, which returns ~BaseSize, with the baseline from <see cref="TryGetTtfBaselineY"/>. Extracted from <see cref="UpdateLineHeightInPixels"/>
    /// (which caches this for the LIVE <see cref="Font"/>) so <see cref="MeasurementLineHeightInPixels"/>
    /// can compute the same metrics for <see cref="EffectiveMeasurementFont"/> instead (issue #4330):
    /// height/word-wrap must stay pinned to the measurement font exactly like width already does, or a
    /// RelativeToChildren box's HEIGHT keeps growing with the live oversampled raster even though its
    /// WIDTH is correctly held stable.
    /// </summary>
    private static void GetLineHeightAndDescender(Font font, out int lineHeightInPixels, out int descenderHeight)
    {
        if (IsWindowReady() == false)
        {
            throw new InvalidOperationException("Cannot measure text because IsWindowReady() is false - did you remember to call InitWindow first?");
        }

        if (RaylibFontMetricsRegistry.TryGet(font, out var metrics))
        {
            lineHeightInPixels = metrics.LineHeight;
            descenderHeight = metrics.LineHeight - metrics.BaselineY;
        }
        else
        {
            lineHeightInPixels = (int)(MeasureBlankedText(font, "M", font.BaseSize, 0).Y + .5);
            descenderHeight = TryGetTtfBaselineY(font, out int baselineY)
                ? lineHeightInPixels - baselineY
                : 2;
        }
    }

    /// <summary>
    /// Recovers where raylib draws the baseline of a TTF loaded with <c>LoadFontEx</c> (#6567). raylib
    /// offsets each glyph by the scaled font ascent, so a flat-bottomed glyph ('H') ends exactly on the
    /// baseline. Returns false for fonts without an 'H' and for fonts whose glyph cells span the whole
    /// line (raylib's built-in default font, a sprite sheet loaded with <c>LoadFontFromImage</c>), where
    /// the cell's bottom says nothing about the baseline.
    /// </summary>
    private static bool TryGetTtfBaselineY(Font font, out int baselineY)
    {
        baselineY = 0;
        if (!HasGlyphData(font))
        {
            return false;
        }

        GlyphInfo glyph = GetGlyphInfo(font, 'H');
        if (glyph.Value != 'H')
        {
            return false;
        }

        int glyphHeight = (int)GetGlyphAtlasRec(font, 'H').Height;
        if (glyphHeight >= font.BaseSize)
        {
            return false;
        }

        baselineY = glyph.OffsetY + glyphHeight;
        return baselineY > 0 && baselineY <= font.BaseSize;
    }

    /// <summary>
    /// Whether raylib's glyph lookups can read this font. They index the native glyph and rec arrays without
    /// checking them, so an empty or unloaded <see cref="Font"/> would crash the process.
    /// </summary>
    internal static unsafe bool HasGlyphData(Font font)
    {
        return font.Texture.Id != 0 && font.BaseSize > 0 && font.GlyphCount > 0
            && font.Glyphs != null && font.Recs != null;
    }

    /// <summary>
    /// The line height (in pixels) of <see cref="EffectiveMeasurementFont"/> -- used for layout/word-wrap
    /// height instead of the live <see cref="LineHeightInPixels"/> so a pinned box's height stays stable
    /// across oversample raster changes, mirroring how <see cref="MeasurementFontScale"/> already keeps
    /// width stable (issue #4330).
    /// </summary>
    private int MeasurementLineHeightInPixels
    {
        get
        {
            if (_measurementFont != null)
            {
                return _measurementLineHeight;
            }
            GetLineHeightAndDescender(Font, out int lineHeightInPixels, out _);
            return lineHeightInPixels;
        }
    }

    /// <summary>
    /// Whether the oversampled <see cref="Font"/> is drawn, placed where the normal one would be.
    /// </summary>
    private bool IsPlacedAsNormalFont => _measurementFont != null;

    // The metrics and scale the base font is placed with: the normal font's, whatever font its letters come from.
    private int PlacedLineHeight => IsPlacedAsNormalFont ? _measurementLineHeight : LineHeightInPixels;
    private int PlacedBaseline => IsPlacedAsNormalFont
        ? _measurementLineHeight - _measurementDescenderHeight
        : LineHeightInPixels - _descenderHeight;

    /// <summary>
    /// How far below a base-font run's top <see cref="Font"/> is drawn at <paramref name="placedScale"/>, so that its
    /// baseline lands on the normal font's. Added after pixel snapping, which rounds it away.
    /// </summary>
    private float GetDrawnTop(float placedScale) => IsPlacedAsNormalFont
        ? (PlacedBaseline - (LineHeightInPixels - _descenderHeight) * _oversampleCompensationScale) * placedScale
        : 0;

    public ObservableCollection<IRenderableIpso> Children
    {
        get { return mChildren; }
    }

    public int Alpha
    {
        get
        {
            return Color.A;
        }
        set
        {
            if (value != Color.A)
            {
                Color = new Color(Color.R, Color.G, Color.B, (byte)value);
            }
        }
    }

    public int Red
    {
        get
        {
            return Color.R;
        }
        set
        {
            if (value != Color.R)
            {
                Color = new Color((byte)value, Color.G, Color.B, Color.A);
            }
        }
    }

    public int Green
    {
        get
        {
            return Color.G;
        }
        set
        {
            if (value != Color.G)
            {
                Color = new Color(Color.R, (byte)value, Color.B, Color.A);
            }
        }
    }

    public int Blue
    {
        get
        {
            return Color.B;
        }
        set
        {
            if (value != Color.B)
            {
                Color = new Color(Color.R, Color.G, (byte)value, Color.A);
            }
        }
    }

    public Color Color
    {
        get; set;
    } = Color.White;

    /// <summary>
    /// When true and a "-shadow.fnt" sibling was loaded for the font(s) this Text draws with (see
    /// <see cref="global::RenderingLibrary.RaylibFontShadowRegistry"/>), a drop shadow is drawn as a second
    /// pass (issue #4057, the Raylib counterpart of #4001): the shadow silhouette is drawn offset by
    /// <see cref="DropshadowOffsetX"/>/<see cref="DropshadowOffsetY"/> and tinted
    /// <see cref="DropshadowColor"/>, with the primary glyphs drawn on top. Degrades gracefully to no
    /// shadow when no shadow companion font was loaded for a given run's font.
    /// </summary>
    public bool HasDropshadow { get; set; }
    public Color DropshadowColor { get; set; } = new Color(0, 0, 0, 180);
    public float DropshadowOffsetX { get; set; }
    public float DropshadowOffsetY { get; set; }


    bool _isTruncatingWithEllipsisOnLastLine;
    public bool IsTruncatingWithEllipsisOnLastLine
    {
        get => _isTruncatingWithEllipsisOnLastLine;
        // An ellipsis replaces lines that a cap cuts, so without a cap the wrap never reads this.
        set => TextWrapInput.Set(this, ref _isTruncatingWithEllipsisOnLastLine, value,
            affectsLines: this.CanCutLines(), affectsSize: false);
    }

    bool _isHeightDependentOnLines;
    /// <inheritdoc/>
    public bool IsHeightDependentOnLines
    {
        get => _isHeightDependentOnLines;
        // Layout sets this on every new text, so it must not cost a wrap that would not read it.
        set => TextWrapInput.Set(this, ref _isHeightDependentOnLines, value, affectsLines: this.IsTruncatingLines(), affectsSize: false);
    }

    float? _wrapWidthOverride;
    /// <inheritdoc/>
    public float? WrapWidthOverride
    {
        get => _wrapWidthOverride;
        set
        {
            TextWrapInput.Set(this, ref _wrapWidthOverride, value);
        }
    }

    public string? Name
    {
        get;
        set;
    }

    string? mRawText;
    public string? RawText
    {
        get => mRawText;
        set
        {
            if (mRawText != value)
            {
                mRawText = value;
                // The tags belong to the previous text. The markup path sets them again after assigning RawText.
                ParsedBbCodeTags = null;
                WrapAndMeasure();
            }
        }
    }

    /// <summary>
    /// Sets <see cref="RawText"/> without wrapping or measuring, for the markup path, which wraps once after it has
    /// filled <see cref="InlineVariables"/>. Fonts still grow here, because the runs' fonts are resolved next.
    /// </summary>
    internal void SetRawTextBeforeRuns(string? value)
    {
        if (mRawText != value)
        {
            mRawText = value;
            ParsedBbCodeTags = null;
            OnGlyphGrowthCheck?.Invoke();
        }
    }

    /// <inheritdoc/>
    /// <remarks>Read from the font the text is measured with, so it matches <see cref="WrappedTextHeight"/>.</remarks>
    public float DescenderHeight => _measurementFont != null ? _measurementDescenderHeight : _descenderHeight;

    float _fontScale = 1;
    public float FontScale
    {
        get => _fontScale;
        set => TextWrapInput.Set(this, ref _fontScale, value);
    }

    public object? Tag { get; set; }


    /// <summary>
    /// The Gum blend mode applied when this text is drawn. Null means "use the renderer's current
    /// blend mode" (typically alpha blending). Honored in <see cref="Render"/> via the shared
    /// <see cref="global::RenderingLibrary.Graphics.BatchDrawCallCounter"/>, mirroring the raylib Sprite and
    /// NineSlice renderables.
    /// </summary>
    public global::Gum.RenderingLibrary.Blend? Blend { get; set; } = global::Gum.RenderingLibrary.Blend.Normal;

    // Satisfies the IRenderable contract by deriving from Blend, so there is a single source of
    // truth for this Text's blend mode. Render consumes Blend directly; this getter exists only for
    // the interface (e.g. render-target additive-composite detection on RenderableBase does not
    // apply to Text, but any generic IRenderable consumer still gets the correct state).
    global::Gum.BlendState IRenderable.BlendState =>
        global::Gum.RenderingLibrary.BlendExtensions.ToBlendState(Blend ?? global::Gum.RenderingLibrary.Blend.Normal);

    public float FontSize
    {
        get => _fontSize;
        set
        {
            _fontSize = value; UpdateLineHeightInPixels();
        }
    }

    public float WrappedTextWidth
    {
        get
        {
            RunPendingGlyphCheck();
            if (mPreRenderWidth != null)
            {
                return mPreRenderWidth.Value * MeasurementFontScale;
            }
            //else if (mTextureToRender?.Width > 0)
            //{
            //    return mTextureToRender.Width * mFontScale;
            //}
            else
            {
                return 0;
            }
        }
    }

    public float WrappedTextHeight
    {
        get
        {
            RunPendingGlyphCheck();
            if (mPreRenderHeight != null)
            {
                return mPreRenderHeight.Value * MeasurementFontScale;
            }
            //else if (mTextureToRender?.Height > 0)
            //{
            //    return mTextureToRender.Height * mFontScale;
            //}
            else
            {
                return 0;
            }
        }
    }

    int? maxLettersToShow;
    /// <summary>
    /// The maximum number of characters to display visually. Characters beyond this count
    /// are hidden but remain in the <see cref="RawText"/> string. This is a display-only
    /// property useful for typewriter-style effects where text prints out letter-by-letter.
    /// </summary>
    public int? MaxLettersToShow
    {
        get => maxLettersToShow;
        set => maxLettersToShow = value;
    }

    int? maxNumberOfLines;
    private float _fontSize = 12;

    /// <summary>
    /// The maximum number of lines to display. This can be used to 
    /// limit how many lines of text are displayed at one time.
    /// </summary>
    public int? MaxNumberOfLines
    {
        get => maxNumberOfLines;
        set
        {
            TextWrapInput.Set(this, ref maxNumberOfLines, value);
        }
    }

    TextOverflowVerticalMode _textOverflowVerticalMode;
    public TextOverflowVerticalMode TextOverflowVerticalMode
    {
        get => _textOverflowVerticalMode;
        set
        {
            TextWrapInput.Set(this, ref _textOverflowVerticalMode, value);
        }
    }


    public HorizontalAlignment HorizontalAlignment
    {
        get; set;
    }

    public VerticalAlignment VerticalAlignment
    {
        get; set;
    }

    public List<string> WrappedText => mWrappedText;

    public float X
    {
        get => Position.X;
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "X");
            Position.X = value;
        }
    }

    public float Y
    {
        get => Position.Y;
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Y");
            Position.Y = value;
        }
    }

    public bool FlipHorizontal { get; set; }

    float _rotationValue;
    public float Rotation
    {
        get { return _rotationValue; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Rotation");
            _rotationValue = value;
        }
    }

    public float? Width
    {
        get
        {
            return mWidth;
        }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Width");
            if (_isGlyphCheckPending && mWidth == value)
            {
                WrapAndMeasure();
            }
            else
            {
                TextWrapInput.Set(this, ref mWidth, value);
            }
        }
    }

    public float Height
    {
        get
        {
            return mHeight;
        }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Height");
            if (mHeight != value)
            {
                mHeight = value;

                if (TextOverflowVerticalMode != TextOverflowVerticalMode.SpillOver)
                {
                    UpdateWrappedText();
                }

                //UpdateLinePrimitive();

                if (TextOverflowVerticalMode != TextOverflowVerticalMode.SpillOver)
                {
                    UpdatePreRenderDimensions();
                }

            }
        }
    }

    public float EffectiveWidth
    {
        get
        {
            // I think we want to treat these individually so a 
            // width could be set but height could be default
            if (Width != null)
            {
                return Width.Value;
            }
            RunPendingGlyphCheck();
            // If there is a prerendered width/height, then that means that
            // the width/height has updated but it hasn't yet made its way to the
            // texture. This could happen when the text already has a texture, so give
            // priority to the prerendered values as they may be more up-to-date.
            if (mPreRenderWidth.HasValue)
            {
                return mPreRenderWidth.Value * MeasurementFontScale;
            }
            //else if (mTextureToRender != null)
            //{
            //    if (mTextureToRender.Width == 0)
            //    {
            //        return 10;
            //    }
            //    else
            //    {
            //        return mTextureToRender.Width * mFontScale;
            //    }
            //}
            else
            {
                // This causes problems when the text object has no text:
                //return 32;
                return 0;
            }
        }
    }

    public float EffectiveHeight
    {
        get
        {
            // December 2, 2024
            // Width now treats 0 width as a proper 0 width. Do we want to do the same for height? Not sure at this point...
            if (Height != 0)
            {
                return Height;
            }
            RunPendingGlyphCheck();
            // See EffectiveWidth for an explanation of why the prerendered values need to come first
            if (mPreRenderHeight.HasValue)
            {
                return mPreRenderHeight.Value * MeasurementFontScale;
            }
            //else if (mTextureToRender != null)
            //{
            //    if (mTextureToRender.Height == 0)
            //    {
            //        return 10;
            //    }
            //    else
            //    {
            //        return mTextureToRender.Height * mFontScale;
            //    }
            //}
            else
            {
                return 32;
            }
        }
    }

    /// <summary>
    /// The original BBCode / markup string assigned to this Text (before tags were stripped),
    /// or null when the assigned text contained no markup. Set by the property pipeline
    /// (<c>CustomSetPropertyOnRenderable</c>) so font/style changes can re-parse the markup.
    /// </summary>
    public string? StoredMarkupText { get; set; }

    /// <summary>
    /// Whether the property pipeline parses text assigned to this Text as BBCode. True by default. Changed only
    /// through <c>CustomSetPropertyOnRenderable.SetIsBbCodeEnabled</c> (<c>TextRuntime.IsBbCodeEnabled</c>,
    /// <c>SetProperty("IsBbCodeEnabled", ...)</c>), which re-applies the current text and lays out again (#8329).
    /// </summary>
    internal bool IsBbCodeEnabled { get; set; } = true;

    /// <summary>
    /// The tags found in the markup text assigned to this Text, with indexes into the text as displayed
    /// (tags removed). Null when the text has no markup. Replaced, never mutated, each time the text
    /// changes. Read by <c>TextRuntime.GetTagAtIndex</c>.
    /// </summary>
    internal List<Gum.Wireframe.FoundTag>? ParsedBbCodeTags { get; set; }

    /// <summary>
    /// The inline styling variables (Color / FontScale runs, plus resolved-font "BitmapFont" runs for the
    /// Font / FontSize / IsBold / IsItalic / OutlineThickness family tags, and "Custom" per-letter callback
    /// runs) parsed from BBCode markup assigned to this Text. Populated by the property pipeline when the
    /// assigned text contains markup tags; empty for plain text. Consumed by <see cref="Render"/> to draw
    /// per-run styling.
    /// </summary>
    public List<InlineVariable> InlineVariables { get; private set; }

    float _lineHeightMultiplier = 1;
    public float LineHeightMultiplier
    {
        get => _lineHeightMultiplier;
        set => TextWrapInput.Set(this, ref _lineHeightMultiplier, value, affectsLines: this.IsTruncatingLines());
    }

    float _letterSpacing;
    /// <summary>
    /// Pixels added between each pair of adjacent letters on a line, before <see cref="FontScale"/>. Negative
    /// values tighten the text. Nothing is added after a line's last letter (raylib's own text spacing), so the
    /// measured width is the drawn width (#8587).
    /// </summary>
    public float LetterSpacing
    {
        get => _letterSpacing;
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, nameof(LetterSpacing));
            TextWrapInput.Set(this, ref _letterSpacing, value);
        }
    }

    // LetterSpacing in drawn pixels: the font scale without the oversample compensation, which only shrinks a
    // bigger drawn font back to its nominal size.
    private float DrawnLetterSpacing => _letterSpacing * PixelScale;

    // LetterSpacing in the base units MeasureString returns, those of the font layout measures with.
    private float MeasuredLetterSpacing => _letterSpacing * GlobalFontScaleInFont;


    float IPositionedSizedObject.Width
    {
        get
        {
            return EffectiveWidth;
        }
        set
        {
            Width = value;
        }
    }

    float IPositionedSizedObject.Height
    {
        get
        {
            return EffectiveHeight;
        }
        set
        {
            Height = value;
        }
    }

    // not sure if basesize is correct here...
    public int LineHeightInPixels => _lineHeightInPixels;

    bool IRenderable.Wrap => false;


    bool IRenderableIpso.IsRenderTarget => false;


    public Text() : this(null)
    {
    }

    public Text(ISystemManagers? managers)
    {
        // #2757 — consult the project-wide DefaultFont so non-Forms TextRuntime instances
        // (e.g. raw section headers in sample screens) pick up the user-chosen font instead
        // of raylib's tiny pixel default. BaseSize == 0 is the uninitialized-Font sentinel.
        Font = DefaultFont.BaseSize > 0 ? DefaultFont : GetFontDefault();
        mChildren = new();
        InlineVariables = new List<InlineVariable>();
        Visible = true;
    }

    // Calls to UpdateWrappedText. Tests read it to count wrap passes, as on MonoGame's Text.
    internal static int UpdateWrappedTextCount;

    /// <summary>
    /// Re-runs the shared wrap loop (<see cref="IWrappedTextExtensions.RebuildLines"/>) to rebuild
    /// <see cref="WrappedText"/>. Public so the BBCode dispatch (CustomSetPropertyOnRenderable) can wrap
    /// once <see cref="InlineVariables"/> are populated, so an enlarged [FontSize]/[FontScale] run counts (#3532).
    /// </summary>
    public void UpdateWrappedText()
    {
        _isGlyphCheckPending = false;
        OnGlyphGrowthCheck?.Invoke();

        UpdateWrappedTextCount++;
        this.RebuildLines(mWrappedText, mPreviousWrappedText);
        if (LastLineEllipsisStart != null && OnEllipsisAdded?.Invoke() == true)
        {
            this.RebuildLines(mWrappedText, mPreviousWrappedText);
        }
    }

    private void WrapAndMeasure()
    {
        UpdateWrappedText();
        UpdatePreRenderDimensions();
    }

    /// <summary>
    /// Returns the size of the string, ignoring font scale, but considering the bitmap font.
    /// </summary>
    /// <param name="whatToMeasure"></param>
    /// <returns></returns>
    public float MeasureString(string whatToMeasure)
    {
        var measurementFont = EffectiveMeasurementFont;
        return MeasureBlankedText(measurementFont, whatToMeasure, measurementFont.BaseSize, MeasuredLetterSpacing).X;
    }

    /// <summary>
    /// Returns the size of the string using Raylib's native text measurement. The
    /// <paramref name="style"/> parameter is advisory on the Raylib runtime and is
    /// ignored - Raylib's native engine is used regardless of the requested style.
    /// This overload exists so callers can write platform-agnostic code that also
    /// works on runtimes (such as the MonoGame runtime) where the style is honored.
    /// </summary>
    public float MeasureString(string whatToMeasure, HorizontalMeasurementStyle style)
    {
        var measurementFont = EffectiveMeasurementFont;
        return MeasureBlankedText(measurementFont, whatToMeasure, measurementFont.BaseSize, MeasuredLetterSpacing).X;
    }

    // Plain lines are drawn from the display font at EffectiveFontScale (DrawPlainLine), so a position
    // within a line is measured the same way, never with the pinned measurement font (#7675). DrawPlainLine
    // aligns a line on the TrimRight width.

    /// <inheritdoc/>
    /// <remarks>
    /// <see cref="HorizontalMeasurementStyle.TrimRight"/> leaves out a last whitespace character. Any other last letter
    /// counts its full advance in both styles.
    /// </remarks>
    public float MeasureDrawnString(string value, HorizontalMeasurementStyle style)
    {
        Font drawnFont = Font;
        float drawSize = drawnFont.BaseSize * EffectiveFontScale;
        float width = MeasureBlankedText(drawnFont, value, drawSize, DrawnLetterSpacing).X;
        return style == HorizontalMeasurementStyle.TrimRight
            ? width - MeasureTrailingWhitespace(drawnFont, value.AsSpan(), drawSize)
            : width;
    }

    /// <inheritdoc/>
    /// <remarks>raylib applies no kerning pairs (#8210), so this is only <see cref="LetterSpacing"/>.</remarks>
    public float GetDrawnKerning(char first, char second) => DrawnLetterSpacing;

    /// <inheritdoc/>
    public float GetDrawnCharacterAdvance(char character) =>
        MeasureDrawnString(character.ToString(), HorizontalMeasurementStyle.Full);

    public virtual void PreRender()
    {
        OnPreRender?.Invoke(null);
    }

    public virtual void PreRender(ISystemManagers managers)
    {
        OnPreRender?.Invoke(managers);
    }

    /// <summary>
    /// Splits a single wrapped line into styled runs according to which <see cref="InlineVariables"/>
    /// are active over it. Backed by the shared <see cref="StyledSubstringSplitter"/>.
    /// </summary>
    public List<StyledSubstring> GetStyledSubstrings(int startOfLineIndex, string lineOfText) =>
        _styledSubstringSplitter.GetStyledSubstrings(startOfLineIndex, lineOfText, InlineVariables);

    void IWrappedText.SetLastLineEllipsis(int ellipsisStartIndex, int styleSourceIndex) =>
        _styledSubstringSplitter.SetLastLineEllipsis(ellipsisStartIndex, styleSourceIndex);

    internal int? LastLineEllipsisStart => _styledSubstringSplitter.LastLineEllipsisStart;

    // For the lines of WrappedText, which are drawn and measured every frame: the runs are cached until the
    // line or the inline variables change. Read-only to callers.
    internal List<StyledSubstring> GetCachedStyledSubstrings(int lineIndex, int startOfLineIndex, string lineOfText) =>
        _styledSubstringSplitter.GetStyledSubstrings(lineIndex, startOfLineIndex, lineOfText, InlineVariables);

    /// <summary>
    /// Snaps a position with the configured <see cref="TextPositionRoundingMode"/> when the
    /// <see cref="EffectiveTextRenderingPositionMode"/> is SnapToPixel: to whole canvas units at a whole-number
    /// zoom, and to the camera's screen pixels at any other. Text turned by <see cref="_renderRotation"/>
    /// snaps only at a whole quarter turn, see the overload taking the rotation.
    /// </summary>
    private Vector2 SnapToPixelIfNeeded(Vector2 value) => SnapToPixelIfNeeded(value, _renderRotation);

    /// <summary>
    /// Snaps like <see cref="SnapToPixelIfNeeded(Vector2)"/> for something drawn turned counterclockwise by
    /// <paramref name="rotationDegrees"/>: only a whole quarter turn keeps the pixel grid, so any other turn is
    /// left unsnapped, as MonoGame's SpriteRenderer does for glyphs.
    /// </summary>
    private Vector2 SnapToPixelIfNeeded(Vector2 value, float rotationDegrees)
    {
        if (EffectiveTextRenderingPositionMode != TextRenderingPositionMode.SnapToPixel || !IsQuarterTurn(rotationDegrees))
        {
            return value;
        }

        Camera2D camera = global::RenderingLibrary.Graphics.Renderer.Self.ActiveCamera2D;
        float zoom = camera.Zoom;
        if (IsWholeNumber(zoom))
        {
            return RoundToWhole(value);
        }

        Vector2 screenOrigin = camera.Target - camera.Offset / zoom;
        Vector2 snapped = RoundToWhole((value - screenOrigin) * zoom) / zoom + screenOrigin;
        // Letters inside the line still start at a fraction of a pixel, which can be exactly half of one.
        return snapped + new Vector2(global::RenderingLibrary.Camera.TieBreakBiasInScreenPixels / zoom);
    }

    /// <summary>
    /// Snaps the distance an aligned line is drawn from its position, so that it stays on the grid
    /// <see cref="SnapToPixelIfNeeded(Vector2)"/> put the position on. Without this, vertical alignment misaligns
    /// the baseline of small pixel fonts.
    /// </summary>
    private Vector2 SnapOriginIfNeeded(Vector2 origin)
    {
        if (EffectiveTextRenderingPositionMode != TextRenderingPositionMode.SnapToPixel || !IsQuarterTurn(_renderRotation))
        {
            return origin;
        }

        float zoom = global::RenderingLibrary.Graphics.Renderer.Self.ActiveCamera2D.Zoom;
        return IsWholeNumber(zoom) ? RoundToWhole(origin) : RoundToWhole(origin * zoom) / zoom;
    }

    /// <summary>
    /// Snaps the distance from a line's top to its baseline to screen pixels at a zoom that is not a whole number.
    /// The top is already snapped, so the baseline then lands between two pixels and a letter standing on it is as
    /// many rows tall as its zoomed height rounds to, as on MonoGame, which snaps each glyph's bottom edge.
    /// </summary>
    private float SnapBaselineIfNeeded(float baselineFromTop) =>
        IsWholeNumber(global::RenderingLibrary.Graphics.Renderer.Self.ActiveCamera2D.Zoom)
            ? baselineFromTop
            : SnapOriginIfNeeded(new Vector2(0, baselineFromTop)).Y;

    // The zoom is 0 until a first frame is drawn, which counts as whole.
    private static bool IsWholeNumber(float zoom) => zoom == MathF.Round(zoom);

    private static Vector2 RoundToWhole(Vector2 value)
    {
        switch (TextPositionRoundingMode)
        {
            case TextPositionRoundingMode.Floor:
                return new Vector2((int)Math.Floor(value.X), (int)Math.Floor(value.Y));
            case TextPositionRoundingMode.Ceiling:
                return new Vector2((int)Math.Ceiling(value.X), (int)Math.Ceiling(value.Y));
            default:
                return new Vector2(MathFunctions.RoundToInt(value.X), MathFunctions.RoundToInt(value.Y));
        }
    }

    /// <summary>
    /// True when <paramref name="rotationDegrees"/> is a whole number of quarter turns, within the tenth of a
    /// degree MonoGame's SpriteRenderer tolerates.
    /// </summary>
    private static bool IsQuarterTurn(float rotationDegrees)
    {
        float quarterTurns = System.Math.Abs(rotationDegrees / 90f);
        return System.Math.Abs(quarterTurns - MathF.Round(quarterTurns)) < 0.1f / 90f;
    }

    /// <summary>
    /// The absolute rotation the current <see cref="Render"/> call turns the whole block by, read by the
    /// snapping so it snaps only at a whole quarter turn.
    /// </summary>
    private float _renderRotation;

    public void Render(ISystemManagers managers)
    {
        if (!Visible) return;

        var fontValue = Font;

        var absoluteLeft = this.GetAbsoluteLeft();
        var position = new Vector2(
            absoluteLeft,
            this.GetAbsoluteTop());
        var origin = new Vector2(
            0,
            0);


        if (VerticalAlignment == VerticalAlignment.Center)
        {
            position.Y += this.Height / 2;
            origin.Y = MeasurementFontScale * mPreRenderHeight / 2 ?? 0;
        }
        if (VerticalAlignment == VerticalAlignment.Bottom)
        {
            position.Y += this.Height;
            origin.Y = MeasurementFontScale * mPreRenderHeight ?? 0;
        }

        // Text.Rotation turns the whole block counterclockwise about the Text's top-left, as on MonoGame and
        // Skia, so styled runs and [Custom] letters (which push their own matrix) turn with it. Everything
        // below lays out unturned; the pivot is snapped so a quarter turn keeps snapped glyphs on the grid.
        _renderRotation = this.GetAbsoluteRotation();
        bool isRotated = _renderRotation != 0;
        if (isRotated)
        {
            Vector2 pivot = SnapToPixelIfNeeded(new Vector2(absoluteLeft, this.GetAbsoluteTop()));
            Raylib_cs.Rlgl.PushMatrix();
            Raylib_cs.Rlgl.Translatef(pivot.X, pivot.Y, 0);
            // Gum rotation is counterclockwise; rlgl's is clockwise on a y-down screen.
            Raylib_cs.Rlgl.Rotatef(-_renderRotation, 0, 0, 1);
            Raylib_cs.Rlgl.Translatef(-pivot.X, -pivot.Y, 0);
        }

        int lettersShown = 0;
        // Absolute index of the first character of the current line within the stripped RawText,
        // used to look up which InlineVariables are active. UpdateLines keeps explicit '\n' chars
        // in the line string, so advancing by the (untruncated) line length keeps this in sync.
        int startOfLineIndex = 0;

        // Honor an explicit Blend by wrapping every glyph draw in a begin/end pair, mirroring the
        // raylib Sprite and NineSlice renderables. Null Blend leaves the renderer's ambient mode.
        global::RenderingLibrary.Graphics.Renderer renderer = global::RenderingLibrary.Graphics.Renderer.Self;
        global::RenderingLibrary.Graphics.BatchDrawCallCounter counter = renderer.BatchDrawCallCounter;
        bool isPremultiplied = DrawsWithPremultipliedBlend;
        if (isPremultiplied)
        {
            counter.BeginPremultipliedBlend();
        }
        else
        {
            counter.BeginBlendMode(Blend ?? global::Gum.RenderingLibrary.Blend.Normal);
        }
        _heldLetters.Clear();
        _holdsLetters = IsNormalBlend && AnyFont(HasOutline);

        // Per-line vertical offsets. Plain text (no inline runs) advances every line by the same height;
        // when inline [FontSize]/[FontScale] runs can enlarge a line, each line advances by its own height
        // so a line after an enlarged run is not drawn on top of it (#3532). The styled offset is summed as
        // the lines are drawn (the same GetLineAdvance GetLineTopOffsets sums), so nothing is allocated.
        bool isStyled = InlineVariables.Count > 0;
        float styledLineTop = 0;

        for(int i = 0; i < WrappedText.Count; i++)
        {
            var line = WrappedText[i];

            // How many letters of this line are drawn. The line itself stays whole so the styled run cache,
            // which is keyed on the whole line, is not rebuilt for every new count (#6440).
            int lettersToDraw = line.Length;
            if (maxLettersToShow.HasValue)
            {
                var lettersRemaining = maxLettersToShow.Value - lettersShown;
                if (lettersRemaining <= 0)
                {
                    break;
                }
                if (lettersRemaining < line.Length)
                {
                    lettersToDraw = lettersRemaining;
                }
                lettersShown += lettersToDraw;
            }

            var linePosition = position;
            linePosition.Y += isStyled
                ? styledLineTop
                : GetLineAdvance(i, startOfLineIndex, line) * i;

            var substrings = InlineVariables.Count > 0
                ? GetCachedStyledSubstrings(i, startOfLineIndex, line)
                : null;

            if (substrings == null || substrings.Count == 0)
            {
                DrawPlainLine(fontValue, line, lettersToDraw, linePosition, absoluteLeft, origin.Y);
            }
            else
            {
                DrawStyledLine(fontValue, substrings, lettersToDraw, linePosition, absoluteLeft, origin.Y);
            }

            if (isStyled)
            {
                styledLineTop += GetLineAdvance(i, startOfLineIndex, WrappedText[i]);
            }

            startOfLineIndex += WrappedText[i].Length;
        }

        DrawHeldLetters(counter, isPremultiplied);

        if (isRotated)
        {
            Raylib_cs.Rlgl.PopMatrix();
        }

        if (!isPremultiplied)
        {
            counter.EndBlendMode();
        }
        else if (!renderer.KeepsPremultipliedBlend)
        {
            counter.EndPremultipliedBlend();
        }
    }

    // One DrawTextPro call: a line or a run, turned and scaled when it is a [Custom] letter.
    private struct GlyphDraw
    {
        public Font Font;
        public string Text;
        public Vector2 Position;
        public Vector2 Origin;
        public float DrawSize;
        public float Spacing;
        public Color Color;
        public bool IsTransformed;
        public float Rotation;
        public float ScaleX;
        public float ScaleY;
        public float DrawnTop;
    }

    // The letters of the text being drawn, held back until all of its outlines are drawn (#10040). Shared by every
    // text, since texts draw one at a time.
    private static readonly List<GlyphDraw> _heldLetters = new();
    private static bool _holdsLetters;

    private bool IsNormalBlend => Blend is null or global::Gum.RenderingLibrary.Blend.Normal;

    /// <summary>
    /// Whether this text draws a font with a black outline in its atlas. One premultiplied blend then draws both the
    /// outlines and, with a vertex alpha of 0, the letters added over them (#10040).
    /// </summary>
    internal bool DrawsWithPremultipliedBlend => IsNormalBlend && AnyFont(IsOutlineMask);

    private static readonly Func<Font, bool> IsOutlineMask = font => RaylibFontOutlineRegistry.IsOutlineMask(font.Texture.Id);

    private static readonly Func<Font, bool> HasOutline = font =>
        IsOutlineMask(font) || RaylibFontOutlineRegistry.TryGet(font.Texture.Id, out _);

    // Whether the text's own font or one its inline tags name passes the test.
    private bool AnyFont(Func<Font, bool> test)
    {
        if (test(Font))
        {
            return true;
        }
        for (int i = 0; i < InlineVariables.Count; i++)
        {
            if (InlineVariables[i].VariableName == "BitmapFont" && InlineVariables[i].Value is Font font && test(font))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Draws the outline, then the letters, or holds the letters back for <see cref="DrawHeldLetters"/>. A font loaded
    /// without a font creator has no outline in its atlas (#6639): its glyphs are drawn in black at the offsets of a round
    /// outline of the font's OutlineThickness stretched by <paramref name="outlineScale"/>, the factor the glyphs are
    /// stretched by (#6669).
    /// </summary>
    private static void DrawOutlineAndLetters(in GlyphDraw letters, float outlineScale)
    {
        GlyphDraw outline = letters;
        outline.Color = new Color((byte)0, (byte)0, (byte)0, letters.Color.A);
        if (RaylibFontOutlineRegistry.TryGetOffsets(letters.Font.Texture.Id, outlineScale, out Vector2[] offsets))
        {
            foreach (Vector2 offset in offsets)
            {
                outline.Position = letters.Position + offset;
                Draw(outline);
            }
        }
        else if (_holdsLetters && IsOutlineMask(letters.Font))
        {
            Draw(outline);
        }

        if (_holdsLetters)
        {
            _heldLetters.Add(letters);
        }
        else
        {
            Draw(letters);
        }
    }

    private static void DrawHeldLetters(global::RenderingLibrary.Graphics.BatchDrawCallCounter counter, bool isPremultiplied)
    {
        bool hasPlainLetters = false;
        for (int i = 0; i < _heldLetters.Count; i++)
        {
            GlyphDraw letters = _heldLetters[i];
            if (!IsOutlineMask(letters.Font))
            {
                hasPlainLetters = true;
                continue;
            }
            // Color times alpha with a vertex alpha of 0 adds the letter without covering anything.
            Color color = letters.Color.WithContainerAlpha();
            letters.Color = new Color(MultiplyByAlpha(color.R, color.A), MultiplyByAlpha(color.G, color.A), MultiplyByAlpha(color.B, color.A), (byte)0);
            Draw(letters);
        }

        if (hasPlainLetters)
        {
            // Their atlas holds straight alpha.
            if (isPremultiplied)
            {
                counter.EndPremultipliedBlend();
            }
            for (int i = 0; i < _heldLetters.Count; i++)
            {
                if (!IsOutlineMask(_heldLetters[i].Font))
                {
                    Draw(_heldLetters[i]);
                }
            }
        }
        _heldLetters.Clear();
    }

    private static byte MultiplyByAlpha(byte channel, byte alpha) => (byte)((channel * alpha + 127) / 255);

    // A shadow is drawn at once, behind the outlines and letters drawn after it. Its atlas holds straight alpha.
    private void DrawShadow(in GlyphDraw shadow)
    {
        bool isPremultiplied = DrawsWithPremultipliedBlend;
        global::RenderingLibrary.Graphics.BatchDrawCallCounter counter = global::RenderingLibrary.Graphics.Renderer.Self.BatchDrawCallCounter;
        // Black looks the same in either blend.
        bool changesBlend = isPremultiplied && (shadow.Color.R != 0 || shadow.Color.G != 0 || shadow.Color.B != 0);
        if (changesBlend)
        {
            counter.EndPremultipliedBlend();
        }
        Draw(shadow);
        if (changesBlend)
        {
            counter.BeginPremultipliedBlend();
        }
    }

    private static void Draw(in GlyphDraw draw)
    {
        if (!draw.IsTransformed)
        {
            DrawBlankedText(draw.Font, draw.Text, draw.Position, draw.Origin, 0, draw.DrawSize, draw.Spacing, draw.Color);
            return;
        }

        Raylib_cs.Rlgl.PushMatrix();
        Raylib_cs.Rlgl.Translatef(draw.Position.X, draw.Position.Y, 0);
        // Gum rotation is counterclockwise; rlgl's is clockwise on a y-down screen.
        Raylib_cs.Rlgl.Rotatef(-draw.Rotation, 0, 0, 1);
        Raylib_cs.Rlgl.Scalef(draw.ScaleX, draw.ScaleY, 1);
        DrawBlankedText(draw.Font, draw.Text, new Vector2(0, draw.DrawnTop), Vector2.Zero, 0, draw.DrawSize, draw.Spacing, draw.Color);
        Raylib_cs.Rlgl.PopMatrix();
    }

    /// <summary>
    /// The Y offset (in pixels from this Text's top) at which each wrapped line is drawn, growing a
    /// line's advance by the tallest inline [FontSize]/[FontScale] run on it so a line following an
    /// enlarged run is placed below that run's full height rather than one base line-height down — which
    /// overlapped it (issue #3532). Matches the per-line height the size pass reports
    /// (<see cref="MeasureStyledLine"/>). Consumed by <see cref="Render"/>; public so
    /// the vertical stacking can be unit-tested without rendering.
    /// </summary>
    public IReadOnlyList<float> GetLineTopOffsets()
    {
        var offsets = new float[WrappedText.Count];
        Func<int, float> getLineTop = ((IFormsText)this).GetDrawnLineTopReader();
        for (int i = 0; i < offsets.Length; i++)
        {
            offsets[i] = getLineTop(i);
        }
        return offsets;
    }

    /// <summary>
    /// How far below its own top the next wrapped line sits: the one <see cref="StyledLineHeight"/> formula
    /// with the line's tallest size run, shared by <see cref="Render"/> and <see cref="GetLineTopOffsets"/>
    /// (and, in base units, by the size pass).
    /// </summary>
    private float GetLineAdvance(int lineIndex, int startOfLineIndex, string line) =>
        GetLineAdvance(GetTallestSizeRunScale(lineIndex, startOfLineIndex, line));

    bool IWrappedText.HasSizeRun => IsSizeRun(InlineVariables);

    float IWrappedText.PlainLineAdvance => GetLineAdvance(0);

    /// <inheritdoc cref="IFormsText.GetDrawnLineTop"/>
    /// <remarks>
    /// With size runs each line steps by its own <see cref="GetLineAdvance(int, int, string)"/>, as <see cref="Render"/>
    /// does; without them every line steps by the plain line height.
    /// </remarks>
    public float GetDrawnLineTop(int lineIndex) => UniformDrawnLineHeight is float lineHeight
        ? lineIndex * lineHeight
        : StyledTextMeasurement.GetDrawnLineTop(this, WrappedText, lineIndex, GetLineAdvance(0));

    // The height of every drawn line, or null when a size run can make a line taller.
    private float? UniformDrawnLineHeight => IsSizeRun(InlineVariables) ? null : GetLineAdvance(0);

    Func<int, float> IFormsText.GetDrawnLineTopReader() =>
        StyledTextMeasurement.GetDrawnLineTopReader(this, WrappedText, UniformDrawnLineHeight);

    float IStyledLineMeasurer.GetDrawnLineHeight(int lineIndex, int startOfLineIndex, string line) =>
        GetLineAdvance(lineIndex, startOfLineIndex, line);

    /// <inheritdoc cref="IFormsText.DrawnGlyphRowHeight"/>
    public float DrawnGlyphRowHeight => PlacedLineHeight * MeasurementFontScale;

    // The line's drawn advance (GetLineAdvance, as Render steps) over a plain line's.
    float IWrappedText.GetDrawnLineHeightInBaseLines(string line, int absoluteStartIndexInStrippedText)
    {
        float plainAdvance = GetLineAdvance(0);
        if (plainAdvance <= 0)
        {
            return 1;
        }
        return GetLineAdvance(GetTallestSizeRunScale(GetStyledSubstrings(absoluteStartIndexInStrippedText, line))) / plainAdvance;
    }

    private float GetLineAdvance(float tallestSizeRunScale)
    {
        if (_measurementFont != null)
        {
            // Issue #6814: while oversampled, the live font's line height drawn at exactly 1/ratio
            // differs from the pinned font's by rounding, and that difference adds up with every line.
            // Step by the pinned font's line height instead, matching the measured box.
            return TextLineHeight.Compute(MeasurementLineHeightInPixels, MeasurementFontScale, LineHeightMultiplier, tallestSizeRunScale);
        }
        return StyledLineHeight(EffectiveFontScale, tallestSizeRunScale);
    }

    /// <summary>
    /// The height of a line: the base line height times the larger of the base scale times
    /// <see cref="LineHeightMultiplier"/> and the tallest size run's scale. A run's scale is absolute and is
    /// not multiplied, so <c>[FontScale=3]</c> stays 3 lines tall at any multiplier, and a line with no size
    /// run (<paramref name="tallestSizeRunScale"/> 0) is the multiplied base. Matches MonoGame's
    /// <c>Text.ComputeStyledLineHeight</c>, <c>max(base * multiplier, run * 1)</c> (#6450). The size pass
    /// calls it in base units: a base scale of 1 and the run as a factor of the base scale.
    /// </summary>
    private float StyledLineHeight(float baseScale, float tallestSizeRunScale)
    {
        return TextLineHeight.Compute(LineHeightInPixels, baseScale, LineHeightMultiplier, tallestSizeRunScale);
    }

    /// <summary>
    /// True when a run changes the size it is drawn at: a [FontScale] or a font-family ("BitmapFont" marker,
    /// see <see cref="ResolveRunFont"/>) tag. Colour and other runs leave their line at the multiplied base
    /// height, as in MonoGame.
    /// </summary>
    private static bool IsSizeRun(List<InlineVariable> variables)
    {
        for (int variableIndex = 0; variableIndex < variables.Count; variableIndex++)
        {
            InlineVariable variable = variables[variableIndex];
            string name = variable.VariableName;
            if (name == nameof(FontScale) || (name == "BitmapFont" && !IsBaseFontMarker(variable.Value)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// True for the run a closing [/FontSize] adds when no font creator is wired: a size of 0 means "back to
    /// the base font" (#6468), so it ends the open size run without being a size run itself.
    /// </summary>
    private static bool IsBaseFontMarker(object? value) => value is float size && size <= 0;

    /// <summary>
    /// The layout scale of the tallest size run ([FontScale] or a [FontSize] font swap) on the wrapped line
    /// beginning at <paramref name="startOfLineIndex"/> in the stripped text, or 0 when the line has none.
    /// Resolved the way <see cref="DrawStyledLine"/> lays each run out, so drawn and vertically-advanced
    /// sizes cannot drift.
    /// </summary>
    private float GetTallestSizeRunScale(int lineIndex, int startOfLineIndex, string line)
    {
        if (InlineVariables.Count == 0)
        {
            return 0;
        }

        return GetTallestSizeRunScale(GetCachedStyledSubstrings(lineIndex, startOfLineIndex, line));
    }

    private float GetTallestSizeRunScale(List<StyledSubstring> substrings)
    {
        float maxScale = 0;
        for (int substringIndex = 0; substringIndex < substrings.Count; substringIndex++)
        {
            var variables = substrings[substringIndex].Variables;
            if (IsSizeRun(variables))
            {
                maxScale = System.Math.Max(maxScale, ResolveRunFont(variables, _font, _oversampleCompensationScale).LayoutScale);
            }
        }
        return maxScale;
    }

    // No OverlapDirection over here (or in DrawStyledLine below) -- both hand the whole line/run to
    // one DrawTextPro call, there's no per-glyph draw-order knob to hook into. Getting it would mean
    // hand-rolling the glyph loop ourselves instead of letting raylib draw the string, and nothing in
    // Gum actually uses overlap direction. XNALIKE-only is fine, not adding it here.

    // No RenderBoundary either -- it's a debug outline used by the Gum tool's XNA-based editor views
    // (rulers, distance arrows), not a feature any game project needs. XNALIKE-only is fine, not
    // adding it here (#3708).

    string? _firstLettersSource;
    int _firstLettersLength;
    string _firstLetters = string.Empty;

    /// <summary>
    /// The first <paramref name="length"/> letters of <paramref name="source"/>: the source itself when all of
    /// it is wanted, otherwise a substring kept until the source or the length changes. A typewriter reveal
    /// holds a count for several frames and cuts only one line (or run) per frame, so one cached entry
    /// allocates nothing while the count is held and one string when it changes (#6440).
    /// </summary>
    private string GetFirstLetters(string source, int length)
    {
        if (length >= source.Length)
        {
            return source;
        }

        if (!ReferenceEquals(source, _firstLettersSource) || length != _firstLettersLength)
        {
            _firstLetters = source.Substring(0, length);
            _firstLettersSource = source;
            _firstLettersLength = length;
        }
        return _firstLetters;
    }

    /// <summary>
    /// Draws the first <paramref name="lettersToDraw"/> letters of a line with no inline styling, honoring horizontal
    /// alignment and pixel snapping. The whole line is aligned, so its letters do not move during a reveal (#9973).
    /// </summary>
    private void DrawPlainLine(Font fontValue, string line, int lettersToDraw, Vector2 linePosition, float absoluteLeft, float originY)
    {
        var origin = new Vector2(0, originY);
        linePosition.X = absoluteLeft;

        if (HorizontalAlignment == HorizontalAlignment.Center)
        {
            linePosition.X += (this.Width ?? 32) / 2;
            origin.X = MeasureDrawnString(line, HorizontalMeasurementStyle.TrimRight) / 2;
        }
        else if (HorizontalAlignment == HorizontalAlignment.Right)
        {
            linePosition.X += this.Width ?? 32;
            origin.X = MeasureDrawnString(line, HorizontalMeasurementStyle.TrimRight);
        }
        line = GetFirstLetters(line, lettersToDraw);

        linePosition = SnapToPixelIfNeeded(linePosition);
        GlyphDraw letters = new GlyphDraw
        {
            Font = fontValue,
            Text = line,
            Origin = SnapOriginIfNeeded(origin),
            DrawSize = fontValue.BaseSize * EffectiveFontScale,
            Spacing = DrawnLetterSpacing,
            Color = Color,
        };
        float baselineFromTop = PlacedBaseline * MeasurementFontScale;
        float drawnTop = GetDrawnTop(MeasurementFontScale) + (SnapBaselineIfNeeded(baselineFromTop) - baselineFromTop);

        if (HasDropshadow && RaylibFontShadowRegistry.TryGet(fontValue.Texture.Id, out Font shadowFont))
        {
            GlyphDraw shadow = letters;
            shadow.Font = shadowFont;
            shadow.Color = DropshadowColor;
            shadow.Position = SnapToPixelIfNeeded(
                linePosition + new Vector2(DropshadowOffsetX, DropshadowOffsetY) * PixelScale);
            shadow.Position.Y += drawnTop;
            DrawShadow(shadow);
        }

        linePosition.Y += drawnTop;
        letters.Position = linePosition;

        // Texture filtering is applied once when the font's atlas texture is loaded/built (see
        // ContentLoader.DefaultTextureFilter, #3496), not per-draw — a per-line GPU state reset here
        // was both redundant and ignored the project's texture filter setting.
        DrawOutlineAndLetters(letters, EffectiveFontScale);
    }

    /// <summary>
    /// The font, draw size, and layout scale a styled run resolves to. <see cref="Font"/> is the actual
    /// Raylib font used to draw and measure the run (the base font, or a per-run [FontSize] swap font);
    /// <see cref="DrawSize"/> is the pixel size passed to DrawTextPro/MeasureTextEx; <see cref="LayoutScale"/>
    /// is the run's size relative to the base font's metrics, used for baseline/height layout.
    /// </summary>
    private readonly struct ResolvedRunFont
    {
        public readonly Font Font;
        public readonly float DrawSize;
        public readonly float LayoutScale;
        /// <summary>
        /// The factor the run's glyphs are stretched by (FontScale, with the oversample compensation for the base
        /// font), which an outline's thickness is stretched by. A FontSize is not part of it (#6669).
        /// </summary>
        public readonly float OutlineScale;
        /// <summary>
        /// The run's FontScale times GlobalFontScale, whatever its font holds of it, which <see cref="LetterSpacing"/> is
        /// multiplied by, as MonoGame spaces a [FontScale] run's letters at that run's scale.
        /// </summary>
        public readonly float SpacingScale;

        public ResolvedRunFont(Font font, float drawSize, float layoutScale, float outlineScale, float spacingScale)
        {
            Font = font;
            DrawSize = drawSize;
            LayoutScale = layoutScale;
            OutlineScale = outlineScale;
            SpacingScale = spacingScale;
        }
    }

    /// <summary>
    /// Resolves the font/size a styled run draws and is measured with, against <paramref name="baseFont"/>
    /// composed with <paramref name="oversampleCompensationScale"/>. No tag, or a [FontScale=v] run,
    /// keeps <paramref name="baseFont"/> at v (or the Text's own <see cref="FontScale"/>) times its base
    /// size. Callers pick which font/compensation pair to resolve against depending on intent (issue
    /// #4365): draw call sites (<see cref="DrawStyledLine"/>, <see cref="GetTallestSizeRunScale"/>) pass the
    /// LIVE <see cref="Font"/> and the current <see cref="OversampleCompensationScale"/>, so the run's
    /// DRAWN size tracks the oversample ratio the same way plain text does; the measurement call site
    /// (<see cref="MeasureStyledLine"/>, used for both wrap and pre-render size) passes
    /// <see cref="EffectiveMeasurementFont"/> with no compensation, so a run measures against the SAME
    /// stable font regardless of what the live Font is currently oversampled to -- otherwise a word
    /// straddling a wrap boundary could land on a different line depending on oversampling (manual-test
    /// finding), the same class of instability <see cref="MeasurementFont"/> already prevents for plain
    /// text. A [FontSize=N] run either swaps in a font re-rasterized at N (crisp; its inline value is a
    /// <see cref="Font"/>) drawn at its native size, or - when no font creator was wired so no swap font
    /// could be built - falls back to scaling the base atlas to N px (its inline value is a float);
    /// neither depends on <paramref name="baseFont"/>/<paramref name="oversampleCompensationScale"/> (see
    /// <see cref="OversampleCompensationScale"/>'s doc comment). Shared by <see cref="DrawStyledLine"/>
    /// (draw) and <see cref="MeasureStyledLine"/> (measure) so the drawn and measured
    /// size of a run cannot diverge - that drift is what reproduced the RelativeToChildren spill (#3524).
    /// </summary>
    private ResolvedRunFont ResolveRunFont(List<InlineVariable> variables, Font baseFont, float oversampleCompensationScale)
    {
        Font drawFont = baseFont;
        bool hasSwapFont = false;
        float fontScale = FontScale;
        float globalFontScaleInFont = GlobalFontScaleInFont;
        float? absolutePixelSize = null;

        foreach (var variable in variables)
        {
            switch (variable.VariableName)
            {
                case nameof(FontScale):
                    // An inline [FontScale=v] tag is an ABSOLUTE per-run scale (not relative to the
                    // Text-level FontScale), so it must independently compose the same compensation.
                    fontScale = (float)variable.Value;
                    break;
                // "BitmapFont" is the shared historical marker name the font-resolution stack model emits for
                // every font-family tag (Font / FontSize / IsBold / IsItalic / OutlineThickness). On Raylib
                // the value is a Raylib_cs.Font (a crisp per-run swap font) or a float (an absolute pixel size
                // to scale the base atlas to when no font creator produced a crisp font) - not a BitmapFont.
                case "BitmapFont":
                    if (variable.Value is Font swapFont && swapFont.BaseSize > 0)
                    {
                        drawFont = swapFont;
                        hasSwapFont = true;
                        globalFontScaleInFont = variable.GlobalFontScaleInFont;
                    }
                    else if (variable.Value is float pixelSize)
                    {
                        // A size of 0 is the closing-tag marker: back to the base font (see IsBaseFontMarker).
                        absolutePixelSize = pixelSize > 0 ? pixelSize : null;
                    }
                    break;
            }
        }

        float pixelScale = fontScale * SystemManagers.GlobalFontScale;
        // The run's scale without the oversample compensation, which a size font does not need (#6486).
        float sizeFontScale = fontScale * GetGlobalStretch(globalFontScaleInFont);
        float scale = sizeFontScale * oversampleCompensationScale;
        float baseSize = baseFont.BaseSize;
        float drawSize;
        float outlineScale = sizeFontScale;
        if (hasSwapFont)
        {
            // A crisp font rasterized at the requested size: draw it at its native size times the run's
            // scale, exactly as MonoGame renders a swapped BitmapFont.
            drawSize = drawFont.BaseSize * sizeFontScale;
        }
        else if (absolutePixelSize.HasValue)
        {
            // No font creator wired: approximate the swap by scaling the base atlas to the absolute size.
            drawSize = absolutePixelSize.Value * pixelScale;
        }
        else
        {
            drawSize = baseSize * scale;
            outlineScale = scale;
        }

        float layoutScale = !hasSwapFont && !absolutePixelSize.HasValue && IsPlacedAsNormalFont ? sizeFontScale
            : IsPlacedAsNormalFont ? drawSize / _measurementFont!.Value.BaseSize
            : baseSize > 0 ? drawSize / baseSize
            : scale;
        return new ResolvedRunFont(drawFont, drawSize, layoutScale, outlineScale, pixelScale);
    }

    /// <summary>
    /// Draws a single line as a sequence of styled runs (BBCode markup), applying per-run Color and per-run
    /// font (a resolved swap font from the Font / FontSize / IsBold / IsItalic / OutlineThickness family, or
    /// a FontScale multiplier / FontSize absolute-px atlas scale). Runs are laid out left-to-right and
    /// baseline-aligned so a larger run sits on the same baseline as its neighbors. <c>[Custom]</c> per-letter
    /// callbacks (#3640) run per-run below, applying XOffset/YOffset/Color/ReplacementCharacter directly; a
    /// scaled or rotated letter is drawn by <see cref="DrawTransformedRun"/>.
    /// </summary>
    /// <summary>Test hook: each styled run's text, offset and color once built-in effects are applied.</summary>
    internal static Action<string, float, float, Color>? BuiltInEffectRunObserver { get; set; }

    private static Color ApplyBuiltInEffect(ParameterizedLetterCustomizationCall call, float letterX,
        ref float xOffset, ref float yOffset, Color color)
    {
        byte red = color.R, green = color.G, blue = color.B, alpha = color.A;
        call.BuiltInEffect!.Apply(Gum.Wireframe.BbCodeTextEffect.TimeSeconds(), letterX, call.CharacterIndex,
            ref xOffset, ref yOffset, ref red, ref green, ref blue, ref alpha);
        return new Color(red, green, blue, alpha);
    }

    private void DrawStyledLine(Font fontValue, List<StyledSubstring> substrings, int lettersToDraw, Vector2 linePosition, float absoluteLeft, float originY)
    {
        // First pass: resolve each run's effective color, font/size, custom-callback offsets and measured
        // width, plus the line totals needed for horizontal alignment (total width) and baseline alignment
        // (tallest run's baseline). The font, draw size and layout scale come from the shared resolver, so
        // draw and measure use the same per-run font and cannot diverge (issue #3524).
        // The per-run results live in a scratch array kept on this Text, so drawing an unchanged line
        // allocates nothing (#6426).
        if (_styledRunScratch.Length < substrings.Count)
        {
            _styledRunScratch = new StyledRunDraw[substrings.Count];
        }
        StyledRunDraw[] runs = _styledRunScratch;
        float totalWidth = 0;
        float trailingWhitespace = 0;
        // The same metrics and scale as ResolveRunFont's LayoutScale, or oversampling would skew the baselines (#4365).
        float maxBaseline = PlacedBaseline * MeasurementFontScale;

        // Only the runs holding the first lettersToDraw letters of the line are drawn (the MaxLettersToShow
        // reveal), the last of them cut short. The hidden ones still count toward the line's width and baseline,
        // so the drawn letters are where the whole line has them (#9973).
        int runCount = 0;
        int lettersLeft = lettersToDraw;
        bool lineHasLetter = false;

        for (int s = 0; s < substrings.Count; s++)
        {
            var run = substrings[s];
            var runColor = Color;
            var resolvedFont = ResolveRunFont(run.Variables, _font, _oversampleCompensationScale);
            bool isHidden = lettersLeft <= 0;
            bool isCutShort = !isHidden && lettersLeft < run.Substring.Length;
            var runText = isHidden ? run.Substring : GetFirstLetters(run.Substring, lettersLeft);
            lettersLeft -= run.Substring.Length;
            // LetterSpacing at the run's own scale, inside the run (raylib's spacing argument) and before its
            // first letter when an earlier run on the line has one, as SumStyledRunWidths measures it.
            float runSpacing = LetterSpacing * resolvedFont.SpacingScale;
            bool runHasLetter = runText.Length > 0;
            float gapBefore = runHasLetter && lineHasLetter ? runSpacing : 0;
            lineHasLetter |= runHasLetter;
            totalWidth += gapBefore;
            ref StyledRunDraw drawRun = ref runs[s];
            drawRun.Font = resolvedFont.Font;
            // A [Custom] scale or rotation changes only how the letter is drawn, so it sizes nothing here.
            drawRun.DrawSize = resolvedFont.DrawSize;
            drawRun.Scale = resolvedFont.LayoutScale;
            SetRunLineMetrics(ref drawRun);
            maxBaseline = System.Math.Max(maxBaseline, drawRun.BaselineFromTop);
            if (isHidden)
            {
                // Not drawn, so its [Custom] functions are not called.
                totalWidth += MeasureBlankedText(resolvedFont.Font, runText, drawRun.DrawSize, runSpacing).X;
                if (!IsOnlyLineBreak(runText.AsSpan()))
                {
                    trailingWhitespace = MeasureTrailingWhitespace(resolvedFont.Font, runText.AsSpan(), drawRun.DrawSize);
                }
                continue;
            }
            runCount++;
            float xOffset = 0;
            float yOffset = 0;
            float rotationDegrees = 0;
            float scaleX = 1;
            float scaleY = 1;
            HorizontalAlignment scaleXOrigin = HorizontalAlignment.Center;
            VerticalAlignment scaleYOrigin = VerticalAlignment.Center;
            // A built-in effect applies after every other variable, [Custom] functions included, and adds to their
            // offsets, as on Skia and MonoGame.
            ParameterizedLetterCustomizationCall? effectCall = null;

            foreach (var variable in run.Variables)
            {
                switch (variable.VariableName)
                {
                    case nameof(Color):
                        if (variable.Value is System.Drawing.Color drawingColor)
                        {
                            runColor = new Color(drawingColor.R, drawingColor.G, drawingColor.B, drawingColor.A);
                        }
                        break;
                    case nameof(Red):
                        runColor = new Color((byte)variable.Value, runColor.G, runColor.B, runColor.A);
                        break;
                    case nameof(Green):
                        runColor = new Color(runColor.R, (byte)variable.Value, runColor.B, runColor.A);
                        break;
                    case nameof(Blue):
                        runColor = new Color(runColor.R, runColor.G, (byte)variable.Value, runColor.A);
                        break;
                    case nameof(Alpha):
                        runColor = new Color(runColor.R, runColor.G, runColor.B, (byte)variable.Value);
                        break;
                    case "Custom":
                        if (variable.Value is ParameterizedLetterCustomizationCall { BuiltInEffect: not null } builtInCall)
                        {
                            effectCall = builtInCall;
                        }
                        else if (variable.Value is ParameterizedLetterCustomizationCall call)
                        {
                            var contextFunction = call.ContextFunction;
                            var function = call.Function;
                            if (contextFunction != null || function != null)
                            {
                                LetterCustomization response;
                                if (contextFunction != null)
                                {
                                    var context = new LetterCustomization
                                    {
                                        XOffset = xOffset,
                                        YOffset = yOffset,
                                        Color = System.Drawing.Color.FromArgb(runColor.A, runColor.R, runColor.G, runColor.B),
                                        ScaleX = scaleX,
                                        ScaleY = scaleY,
                                        RotationDegrees = rotationDegrees,
                                    };
                                    response = contextFunction(call.CharacterIndex, call.TextBlock, context);
                                }
                                else
                                {
                                    response = function!(call.CharacterIndex, call.TextBlock);
                                }

                                if (response.XOffset != null)
                                {
                                    xOffset = response.XOffset.Value;
                                }
                                if (response.YOffset != null)
                                {
                                    yOffset = response.YOffset.Value;
                                }
                                if (response.RotationDegrees != null)
                                {
                                    rotationDegrees = response.RotationDegrees.Value;
                                }
                                if (response.Color != null)
                                {
                                    var c = response.Color.Value;
                                    runColor = new Color(c.R, c.G, c.B, c.A);
                                }
                                if (response.ReplacementCharacter != null)
                                {
                                    runText = response.ReplacementCharacter.Value.ToString();
                                }
                                if (response.ScaleX != null)
                                {
                                    scaleX = response.ScaleX.Value;
                                }
                                if (response.ScaleY != null)
                                {
                                    scaleY = response.ScaleY.Value;
                                }
                                // The origins come from this response only, as on MonoGame.
                                scaleXOrigin = response.ScaleXOrigin ?? HorizontalAlignment.Center;
                                scaleYOrigin = response.ScaleYOrigin ?? VerticalAlignment.Center;
                            }
                        }
                        break;
                }
            }

            if (effectCall != null)
            {
                // totalWidth is this letter's distance from the start of its line, as on MonoGame.
                runColor = ApplyBuiltInEffect(effectCall, totalWidth, ref xOffset, ref yOffset, runColor);
            }
            BuiltInEffectRunObserver?.Invoke(runText, xOffset, yOffset, runColor);

            drawRun.Color = runColor;
            drawRun.OutlineScale = resolvedFont.OutlineScale;
            drawRun.Text = runText;
            drawRun.XOffset = xOffset;
            drawRun.YOffset = yOffset;
            drawRun.Rotation = rotationDegrees;
            drawRun.ScaleX = scaleX;
            drawRun.ScaleY = scaleY;
            drawRun.ScaleXOrigin = scaleXOrigin;
            drawRun.ScaleYOrigin = scaleYOrigin;
            drawRun.Spacing = runSpacing;
            drawRun.GapBefore = gapBefore;
            drawRun.Width = MeasureBlankedText(resolvedFont.Font, runText, drawRun.DrawSize, runSpacing).X;
            string wholeRunText = isCutShort ? run.Substring : runText;
            totalWidth += isCutShort
                ? MeasureBlankedText(resolvedFont.Font, wholeRunText, drawRun.DrawSize, runSpacing).X
                : drawRun.Width;
            if (!IsOnlyLineBreak(wholeRunText.AsSpan()))
            {
                trailingWhitespace = MeasureTrailingWhitespace(resolvedFont.Font, wholeRunText.AsSpan(), drawRun.DrawSize);
            }
        }

        // The line is aligned on the same width SumStyledRunWidths gives hit testing for TrimRight.
        totalWidth -= trailingWhitespace;
        float lineStartX = absoluteLeft;
        if (HorizontalAlignment == HorizontalAlignment.Center)
        {
            lineStartX += ((this.Width ?? 32) - totalWidth) / 2;
        }
        else if (HorizontalAlignment == HorizontalAlignment.Right)
        {
            lineStartX += (this.Width ?? 32) - totalWidth;
        }

        // Texture filtering is applied once when the font's atlas texture is loaded/built (see
        // ContentLoader.DefaultTextureFilter, #3496), not per-draw.
        float advance = 0;
        for (int s = 0; s < runCount; s++)
        {
            ref StyledRunDraw drawRun = ref runs[s];
            // Push shorter runs down so every run shares the tallest run's baseline.
            float baselineDelta = SnapBaselineIfNeeded(maxBaseline) - SnapBaselineIfNeeded(drawRun.BaselineFromTop);
            advance += drawRun.GapBefore;

            var runPosition = new Vector2(lineStartX + advance + drawRun.XOffset, linePosition.Y + baselineDelta + drawRun.YOffset);
            var runOrigin = new Vector2(0, originY);

            if (drawRun.ScaleX != 1 || drawRun.ScaleY != 1 || drawRun.Rotation != 0)
            {
                DrawTransformedRun(ref drawRun, new Vector2(runPosition.X, runPosition.Y - originY));
                advance += drawRun.Width;
                continue;
            }

            runPosition = SnapToPixelIfNeeded(runPosition);
            GlyphDraw letters = new GlyphDraw
            {
                Font = drawRun.Font,
                Text = drawRun.Text,
                Origin = SnapOriginIfNeeded(runOrigin),
                DrawSize = drawRun.DrawSize,
                Spacing = drawRun.Spacing,
                Color = drawRun.Color,
            };
            float drawnTop = drawRun.DrawnTop;

            // Issue #4057: each run looks up its OWN font's shadow companion (a run may draw with a
            // swapped [FontSize]/[IsBold]/etc. font), so a run whose font has no shadow companion
            // simply draws no shadow - the same graceful degradation as the base-font path.
            if (HasDropshadow && RaylibFontShadowRegistry.TryGet(drawRun.Font.Texture.Id, out Font runShadowFont))
            {
                GlyphDraw shadow = letters;
                shadow.Font = runShadowFont;
                shadow.Color = DropshadowColor;
                shadow.Position = SnapToPixelIfNeeded(
                    runPosition + new Vector2(DropshadowOffsetX, DropshadowOffsetY) * (drawRun.Scale * GlobalFontScaleInFont));
                shadow.Position.Y += drawnTop;
                DrawShadow(shadow);
            }

            runPosition.Y += drawnTop;
            letters.Position = runPosition;
            DrawOutlineAndLetters(letters, drawRun.OutlineScale);

            advance += drawRun.Width;
        }
    }

    /// <summary>
    /// A run drawn with the Text's own font scales that font's metrics; a run with a swapped font uses the
    /// swapped font's own line height and baseline at its draw size, as MonoGame aligns each run by its
    /// font's <c>BaselineY</c>.
    /// </summary>
    private void SetRunLineMetrics(ref StyledRunDraw drawRun)
    {
        if (drawRun.Font.Texture.Id == _font.Texture.Id || drawRun.Font.BaseSize <= 0)
        {
            drawRun.LineHeight = PlacedLineHeight * drawRun.Scale;
            drawRun.BaselineFromTop = PlacedBaseline * drawRun.Scale;
            drawRun.DrawnTop = GetDrawnTop(drawRun.Scale);
        }
        else
        {
            GetLineHeightAndDescender(drawRun.Font, out int runLineHeight, out int runDescender);
            float runFontScale = drawRun.DrawSize / drawRun.Font.BaseSize;
            drawRun.LineHeight = runLineHeight * runFontScale;
            drawRun.BaselineFromTop = (runLineHeight - runDescender) * runFontScale;
            drawRun.DrawnTop = 0;
        }
        drawRun.DrawnTop += SnapBaselineIfNeeded(drawRun.BaselineFromTop) - drawRun.BaselineFromTop;
    }

    /// <summary>
    /// Draws a <c>[Custom]</c> letter that is scaled or rotated, as MonoGame and Skia do: its cell (laid out at
    /// <paramref name="cellTopLeft"/>, unscaled) is scaled by ScaleX/ScaleY about the point ScaleXOrigin/ScaleYOrigin
    /// name, then turned counterclockwise about the scaled cell's top-left. DrawTextPro takes one font size, so
    /// the non-uniform scale goes on the rlgl matrix instead. Its top-left snaps to the pixel grid when the
    /// letter's turn plus the Text's is a whole quarter turn, as MonoGame snaps such a glyph's position (#6554).
    /// </summary>
    private void DrawTransformedRun(ref StyledRunDraw drawRun, Vector2 cellTopLeft)
    {
        Vector2 scaledTopLeft = LetterCellScale.GetScaledTopLeft(cellTopLeft.X, cellTopLeft.Y, drawRun.Width, drawRun.LineHeight,
            drawRun.BaselineFromTop, drawRun.ScaleX, drawRun.ScaleY, drawRun.ScaleXOrigin, drawRun.ScaleYOrigin);
        float totalRotation = _renderRotation + drawRun.Rotation;
        scaledTopLeft = SnapToPixelIfNeeded(scaledTopLeft, totalRotation);

        GlyphDraw letters = new GlyphDraw
        {
            Font = drawRun.Font,
            Text = drawRun.Text,
            Position = scaledTopLeft,
            DrawSize = drawRun.DrawSize,
            Spacing = drawRun.Spacing,
            Color = drawRun.Color,
            IsTransformed = true,
            Rotation = drawRun.Rotation,
            ScaleX = drawRun.ScaleX,
            ScaleY = drawRun.ScaleY,
            DrawnTop = drawRun.DrawnTop,
        };
        if (HasDropshadow && RaylibFontShadowRegistry.TryGet(drawRun.Font.Texture.Id, out Font runShadowFont))
        {
            GlyphDraw shadow = letters;
            shadow.Font = runShadowFont;
            shadow.Color = DropshadowColor;
            shadow.Position = SnapToPixelIfNeeded(
                scaledTopLeft + new Vector2(DropshadowOffsetX, DropshadowOffsetY) * (drawRun.Scale * GlobalFontScaleInFont), totalRotation);
            DrawShadow(shadow);
        }
        DrawOutlineAndLetters(letters, drawRun.OutlineScale);
    }

    public void SetNeedsRefreshToTrue()
    {
    }

    public void UpdatePreRenderDimensions()
    {
        int requiredWidth = 0;
        int requiredHeight = 0;
        bool usedStyledSizePass = false;

        if (this.mRawText != null)
        {
            // #3481: when the text carries inline [FontScale=N] runs, each line's reported size must
            // grow by the largest scale covering it, or a tall run overflows its slot and overlaps
            // the next stacked sibling. FontScale <= 0 falls through to the plain path (everything
            // downstream multiplies by it, so the result is 0 either way, and it avoids a
            // divide-by-zero in the per-run base-unit conversion). Kept in parity with the MonoGame
            // Text.UpdatePreRenderDimensions (RenderingLibrary/Graphics/Text.cs).
            if (InlineVariables.Count > 0 && NominalFontScale > 0)
            {
                StyledTextMeasurement.GetRequiredSize(this, WrappedText, PlacedLineHeight, LineHeightMultiplier,
                    out requiredWidth, out requiredHeight);
                usedStyledSizePass = true;
            }
            else
            {
                GetRequiredWidthAndHeight(WrappedText, out requiredWidth, out requiredHeight, null);
            }
        }

        mPreRenderWidth = (int)(requiredWidth + .5f);
        // The styled size pass already applies the multiplier per line (a size run is not multiplied, #6450).
        mPreRenderHeight = usedStyledSizePass
            ? requiredHeight
            : (int)(requiredHeight * LineHeightMultiplier + .5f);
    }

    /// <summary>
    /// The width in base units (<see cref="NominalFontScale"/> factored out, like <see cref="MeasureString(string)"/>)
    /// of a line whose runs are each measured with the font and size <see cref="DrawStyledLine"/> draws them with, and
    /// the tallest size run's scale over the base scale (0 without one). Used by both the wrap and the size pass, so
    /// the measured, wrapped and drawn size of a run cannot drift (#3481, #3524, #3532).
    /// </summary>
    private float MeasureStyledLine(ReadOnlySpan<char> line, int startOfLineIndex, bool isDrawnLine, out float lineHeightFactor)
    {
        lineHeightFactor = 0;
        float baseScale = NominalFontScale;

        // The measurement font with no compensation (issue #4365), as the plain path measures: the live oversampled
        // font's hinting differs, so measuring with it would move line breaks with the zoom.
        float lineWidthAtScale = SumStyledRunWidths(line, startOfLineIndex, isDrawnLine, EffectiveMeasurementFont, oversampleCompensationScale: 1f,
            HorizontalMeasurementStyle.Full, out float maxRunScale);
        if (baseScale <= 0)
        {
            return 0;
        }
        lineHeightFactor = maxRunScale / baseScale;
        return lineWidthAtScale / baseScale;
    }

    float IStyledLineMeasurer.MeasureDrawnLine(string line, int startOfLineIndex, out float lineHeightFactor)
    {
        lineHeightFactor = 0;
        return MeasuresAsPlainLine(line.AsSpan())
            ? MeasureString(line)
            : MeasureStyledLine(line.AsSpan(), startOfLineIndex, isDrawnLine: true, out lineHeightFactor);
    }

    // Runs that keep every letter's size (colors, [Custom], built-in effects) add up to the plain line. Only at scale 1
    // with no letter spacing, where the sum has no rounding to preserve.
    private bool MeasuresAsPlainLine(ReadOnlySpan<char> line) =>
        InlineVariables.Count == 0 || line.Length == 0 ||
        (NominalFontScale == 1 && LetterSpacing == 0 && !IsSizeRun(InlineVariables) && StyledTextMeasurement.CanMeasureAsOneRun(line));

    /// <summary>
    /// The width of a line with inline runs, each run measured with the font and size
    /// <see cref="ResolveRunFont"/> gives it against <paramref name="baseFont"/>, and the tallest size run's
    /// layout scale. Layout passes the measurement font; hit testing passes the drawn font, so both follow
    /// the runs the way <see cref="DrawStyledLine"/> does (#8321).
    /// </summary>
    private float SumStyledRunWidths(ReadOnlySpan<char> line, int startOfLineIndex, bool isDrawnLine, Font baseFont, float oversampleCompensationScale,
        HorizontalMeasurementStyle style, out float maxRunScale)
    {
        maxRunScale = 0;
        float trailingWhitespace = 0;
        float lineWidthAtScale = 0;
        bool lineHasLetter = false;
        StyledRunReader reader = _styledSubstringSplitter.ReadRuns(startOfLineIndex, line, InlineVariables, isDrawnLine);
        while (reader.MoveNext())
        {
            var resolvedFont = ResolveRunFont(reader.Variables, baseFont, oversampleCompensationScale);
            float runSpacing = LetterSpacing * resolvedFont.SpacingScale;
            if (lineHasLetter)
            {
                lineWidthAtScale += runSpacing;
            }
            lineHasLetter = true;
            lineWidthAtScale += MeasureBlankedText(resolvedFont.Font, reader.Run.ToString(), resolvedFont.DrawSize, runSpacing).X;
            if (style == HorizontalMeasurementStyle.TrimRight && !IsOnlyLineBreak(reader.Run))
            {
                trailingWhitespace = MeasureTrailingWhitespace(resolvedFont.Font, reader.Run, resolvedFont.DrawSize);
            }
            if (IsSizeRun(reader.Variables))
            {
                maxRunScale = System.Math.Max(maxRunScale, resolvedFont.LayoutScale);
            }
        }
        return lineWidthAtScale - trailingWhitespace;
    }

    // A tag that closes right before a line break leaves the break in a run of its own, and the line still ends in
    // the letter before it.
    private static bool IsOnlyLineBreak(ReadOnlySpan<char> run) => run.Length == 1 && MandatoryLineBreak.IsBreak(run[0]);

    /// <summary>
    /// The width of <paramref name="value"/> as it is drawn, honoring the inline runs active over it from
    /// <paramref name="absoluteStartIndexInStrippedText"/> in the stripped text: each run at its own
    /// [FontScale], [FontSize], [Font], [IsBold], [IsItalic] or [OutlineThickness] font and size, as
    /// <see cref="DrawStyledLine"/> draws it. Without runs it is
    /// <see cref="MeasureDrawnString(string, HorizontalMeasurementStyle)"/>. Hit testing places letters with this (#8321).
    /// </summary>
    public float MeasureDrawnString(string value, int absoluteStartIndexInStrippedText, HorizontalMeasurementStyle style)
    {
        if (InlineVariables.Count == 0 || value.Length == 0)
        {
            return MeasureDrawnString(value, style);
        }

        return SumStyledRunWidths(value.AsSpan(), absoluteStartIndexInStrippedText, isDrawnLine: false, Font, _oversampleCompensationScale, style, out _);
    }

    /// <summary>
    /// Font-aware measurement used by line wrapping (issue #3532): measures <paramref name="whatToMeasure"/>
    /// (which begins at <paramref name="absoluteStartIndexInStrippedText"/> in the stripped text) honoring
    /// the inline [FontSize]/[FontScale] runs active over that range, so a line containing an enlarged run
    /// wraps at the run's real size instead of the base size. Falls back to the base
    /// <see cref="MeasureString(string)"/> when no inline runs cover the range, keeping plain-text wrapping
    /// byte-identical.
    /// </summary>
    public float MeasureString(string whatToMeasure, int absoluteStartIndexInStrippedText) =>
        MeasuresAsPlainLine(whatToMeasure.AsSpan())
            ? MeasureString(whatToMeasure)
            : MeasureStyledLine(whatToMeasure.AsSpan(), absoluteStartIndexInStrippedText, isDrawnLine: false, out _);

    /// <summary>Span form of <see cref="MeasureString(string, int)"/>.</summary>
    public float MeasureString(ReadOnlySpan<char> whatToMeasure, int absoluteStartIndexInStrippedText) =>
        MeasuresAsPlainLine(whatToMeasure)
            ? MeasureString(whatToMeasure.ToString())
            : MeasureStyledLine(whatToMeasure, absoluteStartIndexInStrippedText, isDrawnLine: false, out _);

    public void GetRequiredWidthAndHeight(IEnumerable<string> lines, out int requiredWidth, out int requiredHeight, List<float>? widths)
    {

        float maxWidth = 0;
        float maxHeight = 0;

        foreach (string line in lines)
        {
            maxHeight += MeasurementLineHeightInPixels;
            float lineWidth = 0;

            lineWidth = (int)Math.Ceiling(this.MeasureString(line));
            if (widths != null)
            {
                widths.Add(lineWidth);
            }
            maxWidth = System.Math.Max(lineWidth, maxWidth);
        }

        // No upper limit, so siblings and parents lay out after every drawn line (#8506).
        requiredWidth = (int)(maxWidth + .5f);
        requiredHeight = (int)(maxHeight + .5f);
        //if (requiredWidth != 0 && mOutlineThickness != 0)
        //{
        //    requiredWidth += mOutlineThickness * 2;
        //}
    }

    void IRenderableIpso.SetParentDirect(IRenderableIpso? parent)
    {
        mParent = parent;
    }

    #region IVisible Implementation

    /// <inheritdoc/>
    public bool Visible
    {
        get;
        set;
    }

    /// <inheritdoc/>
    public bool AbsoluteVisible => ((IVisible)this).GetAbsoluteVisible();
    /// <inheritdoc/>
    IVisible? IVisible.Parent => ((IRenderableIpso)this).Parent as IVisible;

    #endregion
}

public static class StringExtensions
{
    public static string SubstringEnd(this string value, int lettersToRemove)
    {
        if (value.Length <= lettersToRemove)
        {
            return string.Empty;
        }
        else
        {
            return value.Substring(0, value.Length - lettersToRemove);
        }
    }
}
