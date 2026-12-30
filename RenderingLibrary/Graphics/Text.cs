using Gum.Graphics;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Content;
using RenderingLibrary.Math;
using RenderingLibrary.Math.Geometry;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Text;
using ToolsUtilitiesStandard.Helpers;
using BlendState = Gum.BlendState;
using Color = System.Drawing.Color;
using MathHelper = ToolsUtilitiesStandard.Helpers.MathHelper;
using Matrix = System.Numerics.Matrix4x4;
using Vector2 = System.Numerics.Vector2;
using Vector3 = System.Numerics.Vector3;

namespace RenderingLibrary.Graphics;

#region TextRenderingMode Enum

public enum TextRenderingMode
{
    RenderTarget,
    CharacterByCharacter
}

#endregion

#region TextRenderingPositionMode

public enum TextRenderingPositionMode
{
    SnapToPixel,
    FreeFloating
}

#endregion

#region LetterCustomization
public struct LetterCustomization
{
    public float? XOffset;
    public float? YOffset;
    public Color? Color;
    public float? ScaleX;
    public HorizontalAlignment? ScaleXOrigin;
    public float? ScaleY;
    public VerticalAlignment? ScaleYOrigin;
    public float? RotationDegrees;
    public char? ReplacementCharacter;
}
#endregion

#region ParameterizedLetterCustomizationCall

public class ParameterizedLetterCustomizationCall
{
    public string FunctionName { get; set; } = string.Empty;
    public Func<int, string, LetterCustomization>? Function
    {
        get
        {
            if(!string.IsNullOrEmpty(FunctionName) && Text.Customizations.TryGetValue(FunctionName, out var func))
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
            if(!string.IsNullOrEmpty(FunctionName) && Text.ContextCustomizations.TryGetValue(FunctionName, out var func))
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

public class Text : SpriteBatchRenderableBase, IRenderableIpso, IVisible, IRewrappableText, IFormsText, ICloneable, IStencilRenderable,
    IAnimatingRenderable, ILayoutInputRenderable, IStyledLineMeasurer, IGlobalFontScaleText
{
    #region Fields

    public static SpriteFont? DefaultFont
    {
        get;
        set;
    }

    /// <summary>
    /// The default BitmapFont to use if a Text instance is referencing a null font.
    /// </summary>
    public static BitmapFont? DefaultBitmapFont
    {
        get;
        set;
    }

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

    public Vector2 Position;

    public Color Color
    {
        get
        {
            return Color.FromArgb(mAlpha, mRed, mGreen, mBlue);
        }
        set
        {
            mRed = value.R;
            mGreen = value.G;
            mBlue = value.B;
            mAlpha = value.A;
        }
    }

    /// <summary>
    /// When true and the active <see cref="BitmapFont"/> has a <c>Fonts.BitmapFont.ShadowFont</c>,
    /// a drop shadow is drawn as a second pass (issue #4001): the shadow silhouette is drawn offset by
    /// <see cref="DropshadowOffsetX"/>/<see cref="DropshadowOffsetY"/> and tinted <see cref="DropshadowColor"/>,
    /// with the primary glyphs drawn on top. This keeps text and shadow color independent, which baking
    /// the shadow into the atlas could not.
    /// </summary>
    public bool HasDropshadow;
    public Color DropshadowColor = Color.FromArgb(180, 0, 0, 0);
    public float DropshadowOffsetX;
    public float DropshadowOffsetY;

    List<string> mWrappedText = new List<string>();

    // Scratch for the lines of the last wrap, so re-wrapping keeps the strings of lines that did not change.
    List<string> mPreviousWrappedText = new List<string>();
    float? mWidth = 200;
    float mHeight = 200;
    LinePrimitive? mBounds;

    public List<InlineVariable> InlineVariables { get; private set; } = new List<InlineVariable>();

    BitmapFont? mBitmapFont;
    Texture2D? mTextureToRender;

    IRenderableIpso? mParent;

    ObservableCollectionNoReset<IRenderableIpso> mChildren = new();

    int mAlpha = 255;
    int mRed = 255;
    int mGreen = 255;
    int mBlue = 255;

    float mFontScale = 1;

    float mOversampleCompensationScale = 1;

    /// <summary>
    /// Internal-only multiplicative compensation for automatic font oversampling (issue #4317).
    /// Composes with the public <see cref="FontScale"/> instead of overwriting it -- the raster
    /// swaps to a higher-resolution <see cref="BitmapFont"/> under zoom, and this scale shrinks it
    /// back down to the requested on-screen size, so a caller's own FontScale (including inline
    /// [FontScale] BBCode runs) keeps working unmodified. Defaults to 1 (no compensation).
    /// </summary>
    internal float OversampleCompensationScale
    {
        get => mOversampleCompensationScale;
        set
        {
            if (value != mOversampleCompensationScale)
            {
                mOversampleCompensationScale = value;
                UpdateWrappedText();
                mNeedsBitmapFontRefresh = true;
                UpdatePreRenderDimensions();
            }
        }
    }

    BitmapFont? mMeasurementFont;

    /// <summary>
    /// Optional font used for layout measurement (<see cref="WrappedText"/>/<see cref="WrappedTextWidth"/>/
    /// <see cref="WrappedTextHeight"/>/word-wrap) instead of <see cref="BitmapFont"/> (issue #4309). When
    /// set, <see cref="BitmapFont"/> is still used to draw glyphs, but never to measure them -- so layout
    /// stays stable even while <see cref="BitmapFont"/> is being regenerated at different raster sizes
    /// under camera-zoom oversampling, whose hinted glyph metrics are not exact multiples of each other
    /// across raster sizes. Null (the default) falls back to measuring <see cref="BitmapFont"/> directly,
    /// i.e. today's unchanged behavior.
    /// </summary>
    internal BitmapFont? MeasurementFont
    {
        get => mMeasurementFont;
        set
        {
            if (mMeasurementFont != value)
            {
                mMeasurementFont = value;
                UpdateWrappedText();
                mNeedsBitmapFontRefresh = true;
                UpdatePreRenderDimensions();
            }
        }
    }

    BitmapFont? EffectiveMeasurementFont => mMeasurementFont ?? mBitmapFont;

    // The font glyphs are drawn from: while oversampling, the display font, not the pinned measurement font.
    BitmapFont? DrawnFont => mBitmapFont ?? DefaultBitmapFont;

    /// <summary>
    /// Runs once per frame during this Text's <see cref="IRenderable.PreRender()"/>, before texture
    /// regeneration. Used by <c>TextRuntime</c> (XNALIKE) to automatically re-rasterize at the
    /// current camera/layer zoom (issue #4317) -- kept here rather than on the runtime because
    /// PreRender is the render-time hook the layered draw path already calls per visible renderable.
    /// The argument is the managers of the renderer drawing this Text, or null when the caller has none.
    /// </summary>
    internal Action<ISystemManagers?>? OnPreRender;

    /// <summary>
    /// Invoked synchronously at the very start of <see cref="UpdateWrappedText"/> (issue #4542), before
    /// wrapping/measurement runs -- used by <c>TextRuntime</c> (XNALIKE) to grow this Text's live
    /// font(s) with any characters <see cref="RawText"/> now needs but the font doesn't have yet. Must
    /// be synchronous, unlike <see cref="OnPreRender"/>: a property setter like <see cref="RawText"/>
    /// wraps immediately, before returning, so growth can't be deferred to next frame.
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
            UpdateWrappedText();
            MeasurePreRenderDimensions();
        }
    }

    /// <summary>
    /// Set when the inline font runs were replaced, so the owning <c>TextRuntime</c> finds their
    /// <see cref="InlineVariable.OversampledFont"/> before the next draw.
    /// </summary>
    internal bool HasNewFontRuns;

    /// <summary>
    /// While the owning <c>TextRuntime</c> waits for the zoom to hold still, when a draw will make the oversampled font.
    /// A game that draws on demand has to draw once then.
    /// </summary>
    internal System.DateTime? ZoomSettlesAt;

    Action? _layoutInputChanged;
    Action? ILayoutInputRenderable.LayoutInputChanged { get => _layoutInputChanged; set => _layoutInputChanged = value; }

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

    // The part of GlobalFontScale a font does not hold, which stretches it.
    private static float GetGlobalStretch(float globalFontScaleInFont) => SystemManagers.GlobalFontScale / globalFontScaleInFont;

    internal float EffectiveFontScale => NominalFontScale * mOversampleCompensationScale;

    // What a length given in unscaled pixels (LetterSpacing, the shadow offset) is multiplied by.
    private float PixelScale => mFontScale * SystemManagers.GlobalFontScale;

    // The step between plain lines as DrawTextLines draws them: the pinned measurement font while oversampling.
    private float PlainDrawnLineStep =>
        (EffectiveMeasurementFont?.LineHeightInPixels ?? LineHeightInPixels) * MeasurementFontScale * LineHeightMultiplier;

    // The height of every drawn line, or null when a size run can make a line taller.
    private float? UniformDrawnLineHeight =>
        InlineVariables.Count == 0 || DrawnFont == null ? PlainDrawnLineStep
        : ((IWrappedText)this).HasSizeRun ? null
        : GetPlainDrawnLineHeight(DrawnFont);

    /// <inheritdoc cref="IFormsText.GetDrawnLineTop"/>
    /// <remarks>
    /// With size runs each line steps as <see cref="DrawWithInlineVariables"/> advances; without them every line steps
    /// by the plain line height.
    /// </remarks>
    public float GetDrawnLineTop(int lineIndex) => UniformDrawnLineHeight is float lineHeight
        ? lineIndex * lineHeight
        : StyledTextMeasurement.GetDrawnLineTop(this, WrappedText, lineIndex, GetPlainDrawnLineHeight(DrawnFont!));

    Func<int, float> IFormsText.GetDrawnLineTopReader() =>
        StyledTextMeasurement.GetDrawnLineTopReader(this, WrappedText, UniformDrawnLineHeight);

    float IStyledLineMeasurer.GetDrawnLineHeight(int lineIndex, int startOfLineIndex, string line)
    {
        BitmapFont font = DrawnFont!;
        List<StyledSubstring> substrings = GetCachedStyledSubstrings(lineIndex, startOfLineIndex, line);
        return substrings.Count == 0
            ? GetPlainDrawnLineHeight(font)
            : ComputeStyledLineHeight(font, substrings, out _);
    }

    /// <inheritdoc cref="IFormsText.DrawnGlyphRowHeight"/>
    public float DrawnGlyphRowHeight =>
        (EffectiveMeasurementFont?.LineHeightInPixels ?? LineHeightInPixels) * MeasurementFontScale;

    /// <summary>
    /// The scale this text draws at without <see cref="OversampleCompensationScale"/>:
    /// <see cref="FontScale"/> composed with the part of <see cref="SystemManagers.GlobalFontScale"/> the font's own
    /// size does not hold.
    /// </summary>
    internal float NominalFontScale => mFontScale * GetGlobalStretch(GlobalFontScaleInFont);

    /// <summary>
    /// The scale to apply to a layout-facing size readback (<see cref="WrappedTextWidth"/>/
    /// <see cref="WrappedTextHeight"/>/<see cref="EffectiveWidth"/>/<see cref="EffectiveHeight"/>),
    /// as opposed to <see cref="EffectiveFontScale"/>'s render-facing scale (issue #4309). When
    /// <see cref="MeasurementFont"/> is set, <c>mPreRenderWidth</c>/<c>mPreRenderHeight</c> were
    /// already measured at the nominal pixel size against that stable font -- multiplying by the full
    /// <see cref="EffectiveFontScale"/> (which still includes <see cref="OversampleCompensationScale"/>,
    /// needed to shrink the physically-larger oversampled <see cref="BitmapFont"/> back down for
    /// drawing) would double-shrink an already-correctly-sized measurement. Falls back to
    /// <see cref="EffectiveFontScale"/> when there is no separate measurement font, i.e. today's
    /// unchanged behavior.
    /// </summary>
    private float MeasurementFontScale => mMeasurementFont != null
        ? NominalFontScale
        : EffectiveFontScale;

    // Whether the larger oversampled font is drawn, placed where the normal font would be (#9525).
    private bool IsPlacedAsNormalFont => mMeasurementFont != null && mBitmapFont != null;

    /// <summary>
    /// How a run draws. <see cref="Font"/> at <see cref="Scale"/> is its normal font, which decides every size and
    /// position; <see cref="DrawnFont"/> at <see cref="DrawnScale"/> is what its letters come from, larger while
    /// oversampling and the same font otherwise. <see cref="ResolveRunFont"/> is the only place that pairs the two.
    /// </summary>
    private struct RunFont
    {
        public BitmapFont? Font;
        public float Scale;
        public BitmapFont? DrawnFont;
        public float DrawnScale;
        // What LetterSpacing and the shadow offset are multiplied by.
        public float PixelScale;

        // How far below the top of the normal font's row DrawnFont starts, so both have the same baseline. The small
        // bias keeps float error from rounding a row exactly between two pixels differently in plain and styled text.
        public readonly float DrawnTop => ReferenceEquals(Font, DrawnFont) || Font == null || DrawnFont == null
            ? 0
            : Scale * Font.BaselineY - DrawnScale * DrawnFont.BaselineY + 1 / 1024f;
    }

    float IText.FontScale => EffectiveFontScale;

    // Issue #4370: word-wrap must convert a Width constraint using the UNcompensated scale, since
    // wrap decisions measure words against EffectiveMeasurementFont (native units) -- see
    // MeasurementFontScale's own doc comment and IWrappedText.WordWrapFontScale.
    float IWrappedText.WordWrapFontScale => MeasurementFontScale;

    float IWrappedText.PlainLineAdvance => PlainDrawnLineStep;

    bool IWrappedText.HasSizeRun
    {
        get
        {
            for (int i = 0; i < InlineVariables.Count; i++)
            {
                string name = InlineVariables[i].VariableName;
                if (name == nameof(FontScale) || name == nameof(BitmapFont))
                {
                    return true;
                }
            }
            return false;
        }
    }

    // The line's drawn height (ComputeStyledLineHeight, as DrawWithInlineVariables advances) over a plain line's.
    float IWrappedText.GetDrawnLineHeightInBaseLines(string line, int absoluteStartIndexInStrippedText)
    {
        BitmapFont? font = DrawnFont;
        if (font == null)
        {
            return 1;
        }
        float plainLineHeight = GetPlainDrawnLineHeight(font);
        List<StyledSubstring> substrings = GetStyledSubstrings(absoluteStartIndexInStrippedText, line);
        if (substrings.Count == 0 || plainLineHeight <= 0)
        {
            return 1;
        }
        return ComputeStyledLineHeight(font, substrings, out _) / plainLineHeight;
    }

    public bool mIsTextureCreationSuppressed;

    bool IWrappedText.IsMidWordLineBreakEnabled => IsMidWordLineBreakEnabled;

    // Defaulting to false, will be turned on in future version
    // Updating to true on August 3, 2025 for:
    // https://github.com/vchelaru/Gum/issues/1254
    // It's now turned on, and we have more unit tests to cover this.
    // Changing it wraps existing text again on its next layout (#8933).
    public static bool IsMidWordLineBreakEnabled
    {
        get => s_isMidWordLineBreakEnabled;
        set
        {
            if (s_isMidWordLineBreakEnabled != value)
            {
                s_isMidWordLineBreakEnabled = value;
                TextWrapSettings.NotifyChanged();
            }
        }
    }
    static bool s_isMidWordLineBreakEnabled = true;

    // The TextWrapSettings.Version that mWrappedText was built under.
    int mWrapSettingsVersion = TextWrapSettings.Version;

    SystemManagers? mManagers;

    bool mNeedsBitmapFontRefresh = true;

    // For now this is going to be app-wide, but...maybe we want to make this instance-based?  I'm not sure, but
    // I don't want to inflate each text object to support something that may not be used, so we'll start with a static.
    // It'll break code but it won't be hard to respond to.
    // As of 0.8.7, CharacterByCharacter is the standard in Gum tool
    public static TextRenderingMode TextRenderingMode = TextRenderingMode.CharacterByCharacter;

    public static TextRenderingPositionMode TextRenderingPositionMode = TextRenderingPositionMode.SnapToPixel;

    public TextRenderingPositionMode? OverrideTextRenderingPositionMode = null;

    #endregion

    #region Properties

    ColorOperation IRenderableIpso.ColorOperation => ColorOperation.Modulate;

    /// <summary>
    /// The width needed to display the wrapped text. 
    /// </summary>
    public float WrappedTextWidth
    {
        get
        {
            RunPendingGlyphCheck();
            if (mPreRenderWidth != null)
            {
                return mPreRenderWidth.Value * MeasurementFontScale;
            }
            else if (mTextureToRender?.Width > 0)
            {
                return mTextureToRender.Width * EffectiveFontScale;
            }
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
            else if (mTextureToRender?.Height > 0)
            {
                return mTextureToRender.Height * EffectiveFontScale;
            }
            else
            {
                return 0;
            }
        }
    }

    public static bool RenderBoundaryDefault
    {
        get;
        set;
    }

    public string? Name
    {
        get;
        set;
    }

    int? maxLettersToShow;
    /// <summary>
    /// The maximum letters to display. This can be used to 
    /// create an effect where the text prints out letter-by-letter.
    /// </summary>
    public int? MaxLettersToShow
    {
        get => maxLettersToShow;
        set
        {
            if (maxLettersToShow != value)
            {
                maxLettersToShow = value;

                mNeedsBitmapFontRefresh = true;
            }
        }
    }

    int? maxNumberOfLines;
    /// <summary>
    /// The maximum number of lines to display. This can be used to 
    /// limit how many lines of text are displayed at one time.
    /// </summary>
    public int? MaxNumberOfLines
    {
        get => maxNumberOfLines;
        set
        {
            if (maxNumberOfLines != value)
            {
                maxNumberOfLines = value;
                UpdateWrappedText();

                UpdatePreRenderDimensions();
            }
        }
    }

    bool _isTruncatingWithEllipsisOnLastLine;
    public bool IsTruncatingWithEllipsisOnLastLine
    {
        get => _isTruncatingWithEllipsisOnLastLine;
        set => TextWrapInput.Set(this, ref _isTruncatingWithEllipsisOnLastLine, value,
            affectsLines: this.CanCutLines(), affectsSize: false);
    }

    bool _isHeightDependentOnLines;
    /// <inheritdoc/>
    public bool IsHeightDependentOnLines
    {
        get => _isHeightDependentOnLines;
        set
        {
            if (_isHeightDependentOnLines != value)
            {
                _isHeightDependentOnLines = value;
                if (this.IsTruncatingLines())
                {
                    UpdateWrappedText();
                    // Layout writes this, so like Width it measures without reporting a layout input change.
                    MeasurePreRenderDimensions();
                }
            }
        }
    }

    float? _wrapWidthOverride;
    /// <inheritdoc/>
    public float? WrapWidthOverride
    {
        get => _wrapWidthOverride;
        set
        {
            if (_wrapWidthOverride != value)
            {
                _wrapWidthOverride = value;
                UpdateWrappedText();
                UpdateLinePrimitive();
                MeasurePreRenderDimensions();
            }
        }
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
                UpdateWrappedText();

                UpdatePreRenderDimensions();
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

    /// <summary>
    /// Stores the markup text including BBCode. This should not be
    /// directly set outside of custom property assignments since setting
    /// it directly does not update the RawText, WrappedText, or InlineVariables.
    /// This only exists to make it easier for the code that creates InlineVariables
    /// to use this.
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
            // Layout sets the width on every pass, so a same-width set is where a wrap setting change is picked up.
            if (mWidth != value || mWrapSettingsVersion != TextWrapSettings.Version || _isGlyphCheckPending)
            {
                mWidth = value;
                if (TryKeepOneLine())
                {
                    mNeedsBitmapFontRefresh = true;
                    UpdateLinePrimitive();
                    return;
                }
                UpdateWrappedText();
                UpdateLinePrimitive();
                MeasurePreRenderDimensions();
            }
        }
    }

    // Whether the text is one line and wrapping at the current width would give that line again; measures it if so.
    // This is the wrap's single-line fast path, which measures the text exactly as mPreRenderWidth is. A mandatory
    // break, even at the end, sends the wrap through the word loop, which measures a trailing space at full advance.
    private bool TryKeepOneLine()
    {
        bool linesDependOnHeight = TextOverflowVerticalMode != TextOverflowVerticalMode.SpillOver && !IsHeightDependentOnLines;

        // With no mBitmapFont nothing is measured, though a DefaultBitmapFont still wraps. A line cut to an ellipsis
        // can equal the whole text ("..."), and only a wrap forgets where that ellipsis starts.
        if (mBitmapFont == null || InlineVariables.Count != 0 || linesDependOnHeight || _isGlyphCheckPending
            || mWrapSettingsVersion != TextWrapSettings.Version
            || mWrappedText.Count != 1 || mWrappedText[0] != mRawText || LastLineEllipsisStart != null
            || MandatoryLineBreak.Contains(mRawText!))
        {
            return false;
        }

        // The font can have changed in place since the last measurement (AddOrUpdateCharacter).
        MeasurePreRenderDimensions();
        float? wrapWidth = this.GetLineWrapWidth();
        return wrapWidth == null || wrapWidth.Value >= WrappedTextWidth;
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

                UpdateLinePrimitive();

                if (TextOverflowVerticalMode != TextOverflowVerticalMode.SpillOver)
                {
                    MeasurePreRenderDimensions();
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
            else if (mTextureToRender != null)
            {
                if (mTextureToRender.Width == 0)
                {
                    return 10;
                }
                else
                {
                    return mTextureToRender.Width * EffectiveFontScale;
                }
            }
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
            else if (mTextureToRender != null)
            {
                if (mTextureToRender.Height == 0)
                {
                    return 10;
                }
                else
                {
                    return mTextureToRender.Height * EffectiveFontScale;
                }
            }
            else
            {
                return 32;
            }
        }
    }


    bool IRenderableIpso.ClipsChildren => false;

    public HorizontalAlignment HorizontalAlignment
    {
        get;
        set;
    }

    public VerticalAlignment VerticalAlignment
    {
        get;
        set;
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

    TextOverflowVerticalMode textOverflowVerticalMode;
    public TextOverflowVerticalMode TextOverflowVerticalMode
    {
        get => textOverflowVerticalMode;
        set
        {
            if (textOverflowVerticalMode != value)
            {
                textOverflowVerticalMode = value;
                UpdateWrappedText();
                UpdatePreRenderDimensions();
            }
        }
    }

    public float Z
    {
        get;
        set;
    }

    // Only the CharacterByCharacter path (the default - see TextRenderingMode's declaration) draws
    // from a single known BitmapFont texture, matching the font resolution RenderCharacterByCharacter
    // itself uses. RenderTarget mode either draws from a cached mTextureToRender (rare - only after
    // a render-to-texture pass) or XNA's own SpriteFont (its texture isn't exposed here) - both
    // fall back to null, which just opts them out of the finer grouping tier.
    public override object? BatchSortKey =>
        TextRenderingMode == TextRenderingMode.CharacterByCharacter
            ? (mBitmapFont ?? DefaultBitmapFont)?.Texture
            : null;

    public BitmapFont? BitmapFont
    {
        get
        {
            return mBitmapFont;
        }
        set
        {
            if (mBitmapFont != value)
            {
                GlobalFontScaleInFont = 1;
                _globalFontScaleOfResolvedFont = null;
                // Issue #4309: a plain assignment is a fresh font resolution (Font/FontSize/Bold/Italic
                // re-resolved), establishing a new measurement baseline -- clear any prior oversample
                // pin. An oversample-driven display swap goes through SetOversampledDisplayFont
                // instead, which pins the outgoing value here rather than clearing it.
                MeasurementFont = null;
                AssignBitmapFontAndRefresh(value);
            }
            //UpdateTextureToRender();
        }
    }

    /// <summary>
    /// Assigns the font the font properties resolve to at the current <see cref="SystemManagers.GlobalFontScale"/>.
    /// <paramref name="globalFontScaleInFont"/> is how much of that scale the font's size holds.
    /// </summary>
    internal void AssignResolvedFont(BitmapFont? font, float globalFontScaleInFont)
    {
        float globalFontScale = SystemManagers.GlobalFontScale;
        if (mBitmapFont != font)
        {
            MeasurementFont = null;
        }
        // The same font wraps differently at another scale.
        if (mBitmapFont != font || (_globalFontScaleOfResolvedFont ?? 1) != globalFontScale || GlobalFontScaleInFont != globalFontScaleInFont)
        {
            GlobalFontScaleInFont = globalFontScaleInFont;
            AssignBitmapFontAndRefresh(font);
        }
        _globalFontScaleOfResolvedFont = globalFontScale;
    }

    /// <summary>
    /// Swaps in <paramref name="oversampledFont"/> as the DISPLAY font for camera-zoom oversampling
    /// (issue #4309), pinning the outgoing (native) <see cref="BitmapFont"/> as <see cref="MeasurementFont"/>
    /// first if nothing is pinned yet. Layout keeps measuring against whatever was actually being shown
    /// up to this point, instead of jumping to a different raster size's own (differently-hinted)
    /// measurement -- a rasterized font's hinted glyph metrics are not exact multiples of each other
    /// across raster sizes, so re-measuring against each new oversampled raster in turn is what produced
    /// the jitter this fix eliminates.
    /// </summary>
    internal void SetOversampledDisplayFont(BitmapFont oversampledFont)
    {
        // A superseded oversampled font is not disposed here: other texts can share it, so TextRuntime's
        // shared-font map disposes it once no text uses it (#4364, #6814).
        if (MeasurementFont == null)
        {
            MeasurementFont = mBitmapFont;
        }

        if (mBitmapFont != oversampledFont)
        {
            AssignBitmapFontAndRefresh(oversampledFont);
        }
    }

    /// <summary>
    /// Undoes <see cref="SetOversampledDisplayFont"/>: draws with the normal font again, which layout measured with all
    /// along. Does nothing when this no longer draws with <paramref name="oversampledFont"/>.
    /// </summary>
    internal void RestoreNormalFont(BitmapFont oversampledFont)
    {
        if (mBitmapFont != oversampledFont)
        {
            return;
        }
        BitmapFont? normalFont = mMeasurementFont;
        mMeasurementFont = null;
        mOversampleCompensationScale = 1;
        AssignBitmapFontAndRefresh(normalFont);
    }

    private void AssignBitmapFontAndRefresh(BitmapFont? value)
    {
        mBitmapFont = value;
        UpdateWrappedText();
        UpdatePreRenderDimensions();
        mNeedsBitmapFontRefresh = true;
    }

    public ObservableCollection<IRenderableIpso> Children
    {
        get { return mChildren; }
    }

    public int Alpha
    {
        get => mAlpha;
        set
        {
            mAlpha = System.Math.Max(0, System.Math.Min(value, 255));
        }
    }

    public int Red
    {
        get => mRed;
        set
        {

            mRed = System.Math.Max(0, System.Math.Min(value, 255));
        }
    }

    public int Green
    {
        get => mGreen;

        set
        {
            mGreen = System.Math.Max(0, System.Math.Min(value, 255));
        }
    }

    public int Blue
    {
        get => mBlue;
        set
        {
            mBlue = System.Math.Max(0, System.Math.Min(value, 255));
        }
    }

    public float FontScale
    {
        get { return mFontScale; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "FontScale");

            var newValue = System.Math.Max(0, value);

            if (newValue != mFontScale)
            {
                mFontScale = newValue;
                UpdateWrappedText();
                mNeedsBitmapFontRefresh = true;
                UpdatePreRenderDimensions();
            }
        }
    }

    public object? Tag { get; set; }

    public new BlendState? BlendState { get; set; }

    // AlphaBlend draws both the outlines and the letters, so a row of outlined texts stays in one batch (#10040).
    BlendState? IRenderable.BlendState =>
        DrawsOutlinesBehindLetters && !Renderer.IsPremultipliedPipeline ? BlendState.AlphaBlend : BlendState;

    /// <summary>
    /// Whether all outlines of this text are drawn before its letters (#10040). A custom effect multiplies by the
    /// vertex alpha, which is 0 for those letters, so it draws each glyph whole.
    /// </summary>
    private bool DrawsOutlinesBehindLetters =>
        HasOutlineMaskFont()
        && TextRenderingMode == TextRenderingMode.CharacterByCharacter
        && !Renderer.UseCustomEffectRendering
        && (BlendState == null || Gum.RenderingLibrary.BlendExtensions.IsSameBlend(BlendState, Renderer.NormalBlendState));

    private bool HasOutlineMaskFont()
    {
        if (DrawnFont?.IsOutlineMask == true)
        {
            return true;
        }
        for (int i = 0; i < InlineVariables.Count; i++)
        {
            if (InlineVariables[i].VariableName == nameof(BitmapFont) && InlineVariables[i].Value is BitmapFont { IsOutlineMask: true })
            {
                return true;
            }
        }
        return false;
    }

    Renderer Renderer
    {
        get
        {
            if (mManagers == null)
            {
                return Renderer.Self;
            }
            else
            {
                return mManagers.Renderer;
            }
        }
    }

    /// <summary>
    /// Draws a debug outline around the text's bounds. XNALIKE-only debug aid (used by the Gum tool's
    /// rulers/distance arrows and the editor's "show text outlines" setting) — not planned for
    /// Raylib/Skia (#3708).
    /// </summary>
    public bool RenderBoundary
    {
        get;
        set;
    }

    public bool Wrap =>false; 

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

    /// <inheritdoc/>
    /// <remarks>Read from the font the text is measured with, so it matches <see cref="WrappedTextHeight"/>.</remarks>
    public float DescenderHeight => EffectiveMeasurementFont?.DescenderHeight ?? 0;

    /// <summary>
    /// Line height in pixels as defined by the BitmapFont, ignoring FontScale
    /// </summary>
    public int LineHeightInPixels => BitmapFont?.LineHeightInPixels ?? 32;

    float _lineHeightMultiplier = 1;
    public float LineHeightMultiplier 
    { 
        get => _lineHeightMultiplier;
        set => TextWrapInput.Set(this, ref _lineHeightMultiplier, value, affectsLines: this.IsTruncatingLines());
    }

    float _letterSpacing;
    /// <summary>
    /// Pixels added between each pair of adjacent letters on a line, before <see cref="FontScale"/>. Negative
    /// values tighten the text. Nothing is added after a line's last letter, so the measured width is the drawn
    /// width (#8587). Measuring, wrapping and drawing all treat it like an extra kerning amount on every pair.
    /// </summary>
    public float LetterSpacing
    {
        get => _letterSpacing;
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, nameof(LetterSpacing));
            if (value != _letterSpacing)
            {
                _letterSpacing = value;
                UpdateWrappedText();
                UpdatePreRenderDimensions();
            }
        }
    }

    // LetterSpacing in the base units MeasureString returns, those of the font layout measures with.
    private float MeasuredLetterSpacing => _letterSpacing * GlobalFontScaleInFont;

    // The width LetterSpacing adds to text, in the base units MeasureString returns.
    private float GetLetterSpacingWidth(ReadOnlySpan<char> text) =>
        _letterSpacing == 0 ? 0 : MeasuredLetterSpacing * IWrappedTextExtensions.GetLetterSpacingGapCount(text);

    // LetterSpacing in the units of the drawn font, which DrawTextLines multiplies by its scale like a kerning
    // amount.
    private float DrawnLetterSpacing => GetDrawnLetterSpacing(PixelScale, EffectiveFontScale);

    // The ratio first, so a font drawn at its own size gets LetterSpacing exactly.
    private float GetDrawnLetterSpacing(float pixelScale, float drawnScale) =>
        _letterSpacing == 0 || drawnScale <= 0 ? 0 : _letterSpacing * (pixelScale / drawnScale);

    bool IRenderableIpso.IsRenderTarget => false;

    /// <summary>
    /// True while a letter shows a built-in effect (<c>[Wave]</c>, ...) or a registered <c>[Custom]</c> function,
    /// both of which are evaluated against time on every draw.
    /// </summary>
    bool IAnimatingRenderable.IsAnimating
    {
        get
        {
            for (int i = 0; i < InlineVariables.Count; i++)
            {
                if (InlineVariables[i].Value is ParameterizedLetterCustomizationCall call
                    && (call.BuiltInEffect != null || call.Function != null || call.ContextFunction != null))
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// Customization functions, where the key is the name of the custom function in bbcode, and the Func returns
    /// customization per letter.
    /// </summary>
    /// <example>
    /// LetterCustomization SineWave(int index, string textInBlock)
    /// {
    ///   return new LetterCustomization
    ///   {
    ///     YOffset = MathF.Sin(DateTime.Now.TotalSeconds + index/5);
    ///   };
    /// }
    /// Text.Customizations["SineWave"] = SineWave;
    /// </example>
    public static Dictionary<string, Func<int, string, LetterCustomization>> Customizations { get; private set; }
        = new ();

    /// <summary>
    /// Context-aware customization functions. Same as <see cref="Customizations"/> but the function
    /// receives the letter's current state (color, offset, scale) as a third parameter, enabling
    /// relative modifications. If a name exists in both dictionaries, this one takes priority.
    /// </summary>
    /// <example>
    /// LetterCustomization Darken(int index, string textInBlock, LetterCustomization context)
    /// {
    ///   var c = context.Color ?? System.Drawing.Color.White;
    ///   return new LetterCustomization
    ///   {
    ///     Color = System.Drawing.Color.FromArgb(c.A, c.R / 2, c.G / 2, c.B / 2);
    ///   };
    /// }
    /// Text.ContextCustomizations["Darken"] = Darken;
    /// </example>
    public static Dictionary<string, Func<int, string, LetterCustomization, LetterCustomization>> ContextCustomizations { get; private set; }
        = new ();

    public OverlapDirection OverlapDirection { get; set; } = OverlapDirection.RightOnTop;

    #endregion

    #region Methods

    static Text()
    {
        RenderBoundaryDefault = true;
    }

    public Text()
    {
        Initialize(SystemManagers.Default, "Hello");
    }

    public Text(SystemManagers? managers, string text = "Hello")
    {
        Initialize(managers, text);
    }

    private void Initialize(SystemManagers? managers, string text)
    {
        Visible = true;
        RenderBoundary = RenderBoundaryDefault;

        mManagers = managers;

        mRawText = text;
        mNeedsBitmapFontRefresh = true;

        HorizontalAlignment = Graphics.HorizontalAlignment.Left;
        VerticalAlignment = Graphics.VerticalAlignment.Top;

        if (DefaultBitmapFont != null)
        {
            this.BitmapFont = DefaultBitmapFont;
        }

        UpdateLinePrimitive();
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(mBounds))]
    private void CreateBounds(SystemManagers managers)
    {
        mBounds = new LinePrimitive(managers.Renderer?.TryGetSinglePixelTexture());
        mBounds.Color = Color.LightGreen;

        mBounds.Add(0, 0);
        mBounds.Add(0, 0);
        mBounds.Add(0, 0);
        mBounds.Add(0, 0);
        mBounds.Add(0, 0);
    }

    char[] whatToSplitOn = new char[] { ' ' };

    static char[] preservedNewlinableCharacters = new char[] { ',', '-', ':', '.', '?', '!', '&', 
        // 
        ')' };
    // Calls to UpdateWrappedText that went on to wrap. Tests and benchmarks read it to count wrap passes.
    internal static int UpdateWrappedTextCount;

    /// <summary>
    /// Re-runs line wrapping and rebuilds <see cref="WrappedText"/>. Normally invoked by the property
    /// setters that affect wrapping (RawText, Width, FontScale, ...), and by the BBCode assignment path once
    /// <see cref="InlineVariables"/> are populated, so wrapping accounts for an inline [FontSize]/[FontScale]
    /// run's real size (issue #3520).
    /// </summary>
    public void UpdateWrappedText()
    {
        _isGlyphCheckPending = false;
        OnGlyphGrowthCheck?.Invoke();
        mWrapSettingsVersion = TextWrapSettings.Version;

        ///////////EARLY OUT/////////////
        if (this.BitmapFont == null && DefaultBitmapFont == null)
        {
            return;
        }

        UpdateWrappedTextCount++;
        ((IWrappedText)this).RebuildLines(mWrappedText, mPreviousWrappedText);
        if (LastLineEllipsisStart != null && OnEllipsisAdded?.Invoke() == true)
        {
            ((IWrappedText)this).RebuildLines(mWrappedText, mPreviousWrappedText);
        }
        mNeedsBitmapFontRefresh = true;
    }

    const string ellipsis = "...";
    public void UpdateLines(List<string> lines)
    {
        ((IWrappedText)this).UpdateLines(lines);

        mNeedsBitmapFontRefresh = true;
    }

    /// <summary>
    /// Returns the size of the string, ignoring font scale, but considering the bitmap font.
    /// </summary>
    /// <param name="whatToMeasure"></param>
    /// <returns></returns>
    public float MeasureString(string whatToMeasure) =>
        MeasureStringWithoutLetterSpacing(whatToMeasure) + GetLetterSpacingWidth(whatToMeasure.AsSpan());

    private float MeasureStringWithoutLetterSpacing(string whatToMeasure)
    {
        if (EffectiveMeasurementFont != null)
        {
            return EffectiveMeasurementFont.MeasureString(whatToMeasure);
        }
        else if (DefaultBitmapFont != null)
        {
            return DefaultBitmapFont.MeasureString(whatToMeasure);
        }
        else
        {
#if TEST
            return 0;
#else
            // No font at all (e.g. created before SystemManagers set DefaultBitmapFont). MonoGameGum
            // never sets DefaultFont, so there is nothing to measure against.
            return DefaultFont?.MeasureString(whatToMeasure).X ?? 0;
#endif
        }
    }

    /// <summary>
    /// Span form of <see cref="MeasureString(string)"/>: measures the characters in place with the bitmap
    /// font when there is one, so line wrapping needs no string per word (#6420).
    /// </summary>
    public float MeasureString(ReadOnlySpan<char> whatToMeasure)
    {
        BitmapFont? bitmapFontToUse = EffectiveMeasurementFont ?? DefaultBitmapFont;
        if (bitmapFontToUse != null)
        {
            return bitmapFontToUse.MeasureString(whatToMeasure) + GetLetterSpacingWidth(whatToMeasure);
        }

        return MeasureString(whatToMeasure.ToString());
    }

    /// <summary>
    /// Returns the size of the string, ignoring font scale, but considering the bitmap font
    /// and honoring the supplied <paramref name="style"/>. When no BitmapFont is available,
    /// the style is ignored (there is no way to honor it without glyph metrics) and the method
    /// falls back to the same behavior as the parameterless <see cref="MeasureString(string)"/>.
    /// </summary>
    public float MeasureString(string whatToMeasure, HorizontalMeasurementStyle style) =>
        MeasureStringWithoutLetterSpacing(whatToMeasure, style) + GetLetterSpacingWidth(whatToMeasure.AsSpan());

    private float MeasureStringWithoutLetterSpacing(string whatToMeasure, HorizontalMeasurementStyle style)
    {
        if (EffectiveMeasurementFont != null)
        {
            return EffectiveMeasurementFont.MeasureString(whatToMeasure, style);
        }
        else if (DefaultBitmapFont != null)
        {
            return DefaultBitmapFont.MeasureString(whatToMeasure, style);
        }
        else
        {
#if TEST
            return 0;
#else
            // No font at all (e.g. created before SystemManagers set DefaultBitmapFont). MonoGameGum
            // never sets DefaultFont, so there is nothing to measure against.
            return DefaultFont?.MeasureString(whatToMeasure).X ?? 0;
#endif
        }
    }

    /// <summary>
    /// Fast override of <see cref="IFormsText.GetCharacterAdvance(char)"/>: reads the character's
    /// XAdvance directly off the active BitmapFont instead of measuring a one-character string,
    /// avoiding both the allocation and the BitmapFont.MeasureString call overhead. Falls back to
    /// <see cref="MeasureString(string)"/> when no BitmapFont is set.
    /// </summary>
    public float GetCharacterAdvance(char character)
    {
        var bitmapFontToUse = EffectiveMeasurementFont ?? DefaultBitmapFont;
        if (bitmapFontToUse == null)
        {
            return MeasureString(character.ToString());
        }
        return bitmapFontToUse.GetCharacterInfo(character)?.XAdvance ?? 0;
    }

    // Glyphs are drawn from the display font at EffectiveFontScale, so a position within a line is that
    // font's whole-pixel advances times that scale, never the pinned measurement font's (#6814, #7675).

    /// <inheritdoc/>
    public float MeasureDrawnString(string whatToMeasure, HorizontalMeasurementStyle style)
    {
        BitmapFont? drawnFont = DrawnFont;
        if (drawnFont == null)
        {
            return MeasureString(whatToMeasure, style) * EffectiveFontScale;
        }
        return (drawnFont.MeasureString(whatToMeasure, style)
            + DrawnLetterSpacing * IWrappedTextExtensions.GetLetterSpacingGapCount(whatToMeasure.AsSpan())) * EffectiveFontScale;
    }

    /// <inheritdoc/>
    public float GetDrawnCharacterAdvance(char character)
    {
        BitmapFont? drawnFont = DrawnFont;
        if (drawnFont == null)
        {
            return MeasureString(character.ToString()) * EffectiveFontScale;
        }
        return (drawnFont.GetCharacterInfo(character)?.XAdvance ?? 0) * EffectiveFontScale;
    }

    /// <inheritdoc/>
    public float GetDrawnKerning(char first, char second) =>
        ((DrawnFont?.GetKerning(first, second) ?? 0) + DrawnLetterSpacing) * EffectiveFontScale;

    // made public so that objects that need to position based off of the texture can force call this
    public void TryUpdateTextureToRender()
    {
        if (mNeedsBitmapFontRefresh)
        {
            UpdateTextureToRender();
        }
    }

    void IRenderable.PreRender() => PreRender(null);

    void IRenderable.PreRender(ISystemManagers managers) => PreRender(managers);

    void PreRender(ISystemManagers? managers)
    {
        OnPreRender?.Invoke(managers);
        TryUpdateTextureToRender();
        // Reads the font's texture the first time, which is only safe while no batch or render target is active.
        HasOutlineMaskFont();
    }

    public void UpdateTextureToRender()
    {
        if (!mIsTextureCreationSuppressed && TextRenderingMode == TextRenderingMode.RenderTarget)
        {
            BitmapFont? fontToUse = DrawnFont;


            if (fontToUse != null)
            {
                //if (mTextureToRender != null)
                //{
                //    mTextureToRender.Dispose();
                //    mTextureToRender = null;
                //}

                var returnedRenderTarget = fontToUse.RenderToTexture2D(WrappedText, this.HorizontalAlignment,
                    mManagers, mTextureToRender, this, MaxLettersToShow);
                bool isNewInstance = returnedRenderTarget != mTextureToRender;

                if (isNewInstance && mTextureToRender != null)
                {
                    mTextureToRender.Dispose();

                    if (mTextureToRender is RenderTarget2D oldRenderTarget)
                    {
#pragma warning disable CS0618 // MonoGame never raises ContentLost, but other XNA-family backends compile this too
                        oldRenderTarget.ContentLost -= SetNeedsRefresh;
#pragma warning restore CS0618
                    }
                    mTextureToRender = null;
                }
                mTextureToRender = returnedRenderTarget;

                if (isNewInstance && mTextureToRender is RenderTarget2D newRenderTarget)
                {
#pragma warning disable CS0618 // MonoGame never raises ContentLost, but other XNA-family backends compile this too
                    newRenderTarget.ContentLost += SetNeedsRefresh;
#pragma warning restore CS0618
                    mTextureToRender.Name = "Render Target for Text " + this.Name;

                }
            }
            else if (mBitmapFont == null)
            {
                if (mTextureToRender != null)
                {
                    mTextureToRender.Dispose();
                    mTextureToRender = null;
                }
            }

            mPreRenderWidth = null;
            mPreRenderHeight = null;

            mNeedsBitmapFontRefresh = false;
        }
    }

    void SetNeedsRefresh(object? sender, EventArgs args)
    {
        mNeedsBitmapFontRefresh = true;
    }

    void UpdateLinePrimitive()
    {
        if(RenderBoundary && this.mManagers != null)
        {
            if(mBounds == null)
            {
                CreateBounds(this.mManagers);
            }
            LineRectangle.UpdateLinePrimitive(mBounds, this);
        }

    }


    public override void Render(ISystemManagers managers)
    {
        // See NineSlice for explanation of this Visible check
        if (!string.IsNullOrEmpty(RawText))
        {
            var systemManagers = (SystemManagers)managers;
            var spriteRenderer = systemManagers.Renderer.SpriteRenderer;
            // Moved this out of here - it's manually called by the TextManager
            // This is required because we can't update in the draw call now that
            // we're using RenderTargets
            //if (mNeedsBitmapFontRefresh)
            //{
            //    UpdateTextureToRender();
            //}
            // mBounds is only created once the Text has SystemManagers (see UpdateLinePrimitive).
            if (RenderBoundary && mBounds != null)
            {
                LineRectangle.RenderLinePrimitive(mBounds, spriteRenderer, this, systemManagers, false);
            }

            if (TextRenderingMode == TextRenderingMode.CharacterByCharacter)
            {
                // Issue #6237: ReplaceAlpha and MinAlpha apply to the whole bounds, as they do on Skia.
                // Only a bake target has the stencil buffer this needs, and the blends mean nothing elsewhere.
                bool masksBounds = RequiresStencilBuffer && systemManagers.Renderer.IsBakingRenderTarget;
                Vector2 maskTopLeft = default;
                Vector2 maskSize = default;
                float maskRotation = 0;
                Texture2D pixelTexture = systemManagers.Renderer.SinglePixelTexture;
                if (masksBounds)
                {
                    GetAlphaMaskBounds(out maskTopLeft, out maskSize, out maskRotation);
                    spriteRenderer.BeginAlphaBoundsMask(pixelTexture, systemManagers.Renderer.SinglePixelSourceRectangle,
                        maskTopLeft, maskSize, maskRotation, this);
                }

                // Known limitation (#6261): ReplaceAlpha/MinAlpha write alpha per glyph box, so overlapping
                // boxes (tight kerning, italics, large outlines) can overwrite each other's alpha. Not addressed.
                try
                {
                    (float Top, float Bottom)? visibleSpan = null;
                    if (systemManagers.Renderer.TryGetActiveClipWorldSpanY(out float visibleTop, out float visibleBottom))
                    {
                        // A letter from another size of the font can reach a rounded pixel past the text's own letter.
                        float glyphRounding = spriteRenderer.GlyphFontSource == null ? 0 : 1;
                        visibleSpan = (visibleTop - glyphRounding, visibleBottom + glyphRounding);
                    }
                    RenderCharacterByCharacter(spriteRenderer, visibleSpan);
                }
                finally
                {
                    if (masksBounds)
                    {
                        spriteRenderer.EndAlphaBoundsMask(pixelTexture, systemManagers.Renderer.SinglePixelSourceRectangle,
                            maskTopLeft, maskSize, maskRotation, this);
                    }
                }
            }
            else // RenderTarget
            {
                if (mTextureToRender == null)
                {
                    RenderUsingSpriteFont(spriteRenderer);
                }
                else
                {
                    RenderUsingBitmapFont(spriteRenderer, systemManagers);
                }
            }
        }

    }

    /// <summary>
    /// True while the blend is ReplaceAlpha or MinAlpha, which mask the whole text bounds (#6237) through
    /// the stencil buffer of the render target the text bakes into.
    /// </summary>
    public bool RequiresStencilBuffer =>
        TextRenderingMode == TextRenderingMode.CharacterByCharacter && Renderer.IsAlphaOnlyBlend(BlendState);

    /// <summary>
    /// The layout box joined with the block the lines draw in, placed by the alignment the way
    /// <see cref="UpdateIpsoForRendering()"/> places it, so lines past <see cref="Height"/> or wider than
    /// the box count. Padded by 2 pixels for glyphs that overhang their cell, plus the drop shadow
    /// offset, plus a twentieth of the width when a pinned measurement font lets the drawn width
    /// differ from the measured one.
    /// </summary>
    public override bool TryGetLocalDrawnBounds(out float left, out float top, out float right, out float bottom)
    {
        float boxWidth = EffectiveWidth;
        float boxHeight = EffectiveHeight;
        float textWidth = WrappedTextWidth;
        float textHeight = WrappedTextHeight;

        float textLeft = 0;
        if (HorizontalAlignment == HorizontalAlignment.Center)
        {
            textLeft = (boxWidth - textWidth) / 2.0f;
        }
        else if (HorizontalAlignment == HorizontalAlignment.Right)
        {
            textLeft = boxWidth - textWidth;
        }
        float textTop = TextHitTesting.GetVerticalAlignmentOffset(VerticalAlignment, boxHeight, textHeight);

        left = System.Math.Min(System.Math.Min(0, boxWidth), textLeft);
        right = System.Math.Max(System.Math.Max(0, boxWidth), textLeft + textWidth);
        top = System.Math.Min(System.Math.Min(0, boxHeight), textTop);
        bottom = System.Math.Max(System.Math.Max(0, boxHeight), textTop + textHeight);

        float horizontalPadding = 2;
        if (mMeasurementFont != null)
        {
            horizontalPadding += textWidth / 20;
        }
        float verticalPadding = 2;
        left -= horizontalPadding;
        right += horizontalPadding;
        top -= verticalPadding;
        bottom += verticalPadding;

        if (HasDropshadow)
        {
            float shadowX = DropshadowOffsetX * PixelScale;
            float shadowY = DropshadowOffsetY * PixelScale;
            left += System.Math.Min(0, shadowX);
            right += System.Math.Max(0, shadowX);
            top += System.Math.Min(0, shadowY);
            bottom += System.Math.Max(0, shadowY);
        }
        return true;
    }

    // The block the alpha-only blends apply to: the measured text plus 2 pixels, plus the drop shadow
    // offset, matching the clip Skia's Text uses. The origin and rotation are the ones DrawTextLines uses.
    private void GetAlphaMaskBounds(out Vector2 topLeft, out Vector2 size, out float rotationRadians)
    {
        UpdateIpsoForRendering();

        float padding = 2;
        if (HasDropshadow)
        {
            padding += System.Math.Max(System.Math.Abs(DropshadowOffsetX), System.Math.Abs(DropshadowOffsetY)) * PixelScale;
        }

        float rotationDegrees = this.GetAbsoluteRotation();
        rotationRadians = -MathHelper.ToRadians(rotationDegrees);
        BitmapFont.GetRotatedAxes(rotationDegrees, out Vector2 xAxis, out Vector2 yAxis);

        Vector2 origin = new Vector2(mTempForRendering!.GetAbsoluteLeft(), mTempForRendering.GetAbsoluteTop());
        // Step back by the padding along the text's own x and y axes.
        topLeft = origin - (padding * xAxis) - (padding * yAxis);
        size = new Vector2(WrappedTextWidth + 2 * padding, WrappedTextHeight + 2 * padding);
    }

    /// <summary>
    /// Test-only access to the character-by-character draw, so unit tests can record where every glyph lands
    /// (through <c>SpriteRenderer.DrawObserver</c>) without a render pass.
    /// </summary>
    internal void DrawCharacterByCharacterForTests(SpriteRenderer spriteRenderer) => RenderCharacterByCharacter(spriteRenderer, null);

    /// <summary>
    /// Test-only draw with an active clip whose vertical extent, in world units, is
    /// <paramref name="visibleTop"/> to <paramref name="visibleBottom"/> (#8503).
    /// </summary>
    internal void DrawCharacterByCharacterForTests(SpriteRenderer spriteRenderer, float visibleTop, float visibleBottom) =>
        RenderCharacterByCharacter(spriteRenderer, (visibleTop, visibleBottom));

    // todo: reduce allocs by using a static here (static is prob okay since it can't be multithreaded)
    static List<int> widths = new List<int>();

    /// <summary>
    /// Counts the times a character-by-character draw measured its lines for alignment or inline variables.
    /// </summary>
    internal static int DrawLineMeasureCount;

    // Shared by every text, since texts draw one at a time.
    private static readonly OutlinedLetterQueue _outlinedLetterQueue = new OutlinedLetterQueue();

    // visibleSpan is the world rows the active clip can show, or null to draw every line (#8503).
    private void RenderCharacterByCharacter(SpriteRenderer spriteRenderer, (float Top, float Bottom)? visibleSpan)
    {
        if (!DrawsOutlinesBehindLetters)
        {
            DrawGlyphs(spriteRenderer, visibleSpan, letterQueue: null);
            return;
        }

        _outlinedLetterQueue.Clear();
        DrawGlyphs(spriteRenderer, visibleSpan, _outlinedLetterQueue);
        _outlinedLetterQueue.DrawOutlinedLetters(spriteRenderer, this);
        if (_outlinedLetterQueue.HasPlainLetters)
        {
            BeginNormalBlend(spriteRenderer);
            _outlinedLetterQueue.DrawPlainLetters(spriteRenderer, this);
            EndNormalBlend(spriteRenderer);
        }
    }

    // Glyphs without a black outline (a tinted shadow, an inline run in a plain font) hold straight alpha, so they
    // need the text's own blend. A premultiplied pipeline draws everything in one blend.
    private void BeginNormalBlend(SpriteRenderer spriteRenderer)
    {
        if (!Renderer.IsPremultipliedPipeline)
        {
            spriteRenderer.ReplaceBlend(Renderer.AdjustBlendStateForRenderTargetBake(
                BlendState ?? Renderer.NormalBlendState, Renderer.UsesRenderTargetBakeBlendStates));
        }
    }

    private static void EndNormalBlend(SpriteRenderer spriteRenderer)
    {
        if (!Renderer.IsPremultipliedPipeline)
        {
            spriteRenderer.ReplaceBlend(BlendState.AlphaBlend);
        }
    }

    // Draws a shadow at once, behind the outlines and letters drawn after it. A black one looks the same in either blend.
    private void BeginShadow(SpriteRenderer spriteRenderer, OutlinedLetterQueue? letterQueue)
    {
        if (letterQueue != null && !IsShadowBlack)
        {
            BeginNormalBlend(spriteRenderer);
        }
    }

    private void EndShadow(SpriteRenderer spriteRenderer, OutlinedLetterQueue? letterQueue)
    {
        if (letterQueue != null && !IsShadowBlack)
        {
            EndNormalBlend(spriteRenderer);
        }
    }

    private bool IsShadowBlack => DropshadowColor.R == 0 && DropshadowColor.G == 0 && DropshadowColor.B == 0;

    private void DrawGlyphs(SpriteRenderer spriteRenderer, (float Top, float Bottom)? visibleSpan, OutlinedLetterQueue? letterQueue)
    {
        BitmapFont? fontToUse = DrawnFont;

        if (fontToUse != null)
        {
            float absoluteRotation = this.GetAbsoluteRotation();

            // The span is in screen-aligned world rows, which says nothing simple about the lines of turned text.
            if (visibleSpan != null && absoluteRotation != 0)
            {
                visibleSpan = null;
            }

            widths.Clear();
            int requiredWidth = 0;
            // Only Center and Right alignment and inline variables read the line widths; left-aligned lines start at the left edge.
            if (InlineVariables.Count > 0 || HorizontalAlignment != HorizontalAlignment.Left)
            {
                DrawLineMeasureCount++;
                fontToUse.GetRequiredWidthAndHeight(WrappedText, out requiredWidth, out int _, widths);
                AddLetterSpacing(WrappedText, widths, DrawnLetterSpacing, ref requiredWidth);
            }
            UpdateIpsoForRendering(absoluteRotation);


            if (InlineVariables.Count > 0)
            {
                DrawWithInlineVariables(fontToUse, requiredWidth, spriteRenderer, visibleSpan, absoluteRotation, letterQueue);
            }
            else
            {
                var absoluteLeft = mTempForRendering.GetAbsoluteLeft();
                var absoluteTop = mTempForRendering.GetAbsoluteTop();
                bool snapsBaseline = IsPlacedAsNormalFont;
                if (snapsBaseline)
                {
                    BitmapFont.GetRotatedAxes(absoluteRotation, out _, out Vector2 yAxis);
                    ResolveRunFont(null, fontToUse, out RunFont font);
                    absoluteLeft += font.DrawnTop * yAxis.X;
                    absoluteTop += font.DrawnTop * yAxis.Y;
                }

                var sourceRectangle = new Rectangle(0, 0, 32, 32);

                if (fontToUse.Texture == null)
                {
                    if (Sprite.InvalidTexture != null)
                    {
                        spriteRenderer.Draw(Sprite.InvalidTexture,
                            new Rectangle((int)absoluteLeft, (int)absoluteTop, 16, 16),
                            sourceRectangle,
                            Color.White,
                            this);
                    }
                }
                else
                {
                    if (HasDropshadow && fontToUse.ShadowFont != null)
                    {
                        // Issue #4001: draw the shadow silhouette first, offset and tinted, so the
                        // primary glyphs land on top of it. The offset scales with the font so it
                        // stays proportional when the text is scaled.
                        // The shadow's lines get their own visible range from where the shadow draws, so a
                        // shadow line shows whenever it is inside the clip, whether or not its line is.
                        Vector2 shadowOffset = GetDropshadowOffset(absoluteRotation, PixelScale);
                        float shadowTop = absoluteTop + shadowOffset.Y;
                        GetVisibleLineRange(fontToUse.ShadowFont, shadowTop, visibleSpan, out int firstShadowLine, out int endShadowLine);
                        BeginShadow(spriteRenderer, letterQueue);
                        fontToUse.ShadowFont.DrawTextLineRange(firstShadowLine, endShadowLine, WrappedText,
                            HorizontalAlignment,
                            this,
                            requiredWidth, widths, spriteRenderer, DropshadowColor,
                            absoluteLeft + shadowOffset.X,
                            shadowTop,
                            absoluteRotation,
                            EffectiveFontScale, EffectiveFontScale, maxLettersToShow,
                            OverrideTextRenderingPositionMode, DrawLineHeightMultiplier,
                            shiftForOutline: true, OverlapDirection, DrawnLetterSpacing, snapsBaseline);
                        EndShadow(spriteRenderer, letterQueue);
                    }

                    GetVisibleLineRange(fontToUse, absoluteTop, visibleSpan, out int firstLine, out int endLine);
                    fontToUse.DrawTextLineRange(firstLine, endLine, WrappedText,
                        HorizontalAlignment,
                        this,
                        requiredWidth, widths, spriteRenderer, Color,
                        absoluteLeft,
                        absoluteTop,
                        absoluteRotation,
                        EffectiveFontScale, EffectiveFontScale, maxLettersToShow,
                        OverrideTextRenderingPositionMode, DrawLineHeightMultiplier,
                        shiftForOutline: true, OverlapDirection, DrawnLetterSpacing, snapsBaseline, letterQueue);
                }
            }

        }
    }

    // The drop shadow's offset from what it shadows, at scale, turned with the text so the shadow keeps its
    // place against the glyphs (#9004). At zero rotation the axes are exact units, so this is the plain offset.
    private Vector2 GetDropshadowOffset(float rotation, float scale)
    {
        BitmapFont.GetRotatedAxes(rotation, out Vector2 xAxis, out Vector2 yAxis);
        return (DropshadowOffsetX * scale * xAxis) + (DropshadowOffsetY * scale * yAxis);
    }

    // The lines of WrappedText, drawn with font from a first line starting at originY, whose glyphs can reach
    // visibleSpan: line i covers originY + i * step plus the font's glyph rows, so the first and last visible
    // lines come from one division each (#8503). No span means every line.
    private void GetVisibleLineRange(BitmapFont font, float originY, (float Top, float Bottom)? visibleSpan,
        out int firstLine, out int endLineExclusive)
    {
        int count = WrappedText.Count;
        firstLine = 0;
        endLineExclusive = count;
        float step = font.EffectiveLineHeight(EffectiveFontScale, DrawLineHeightMultiplier);
        if (visibleSpan is not { } span || step <= 0)
        {
            return;
        }

        font.GetGlyphVerticalExtent(out int glyphTop, out int glyphBottom);
        float first = (span.Top - originY - glyphBottom * EffectiveFontScale) / step;
        float last = (span.Bottom - originY - glyphTop * EffectiveFontScale) / step;
        firstLine = (int)System.Math.Max(0, System.Math.Min(count, System.Math.Ceiling(first)));
        endLineExclusive = (int)System.Math.Max(firstLine, System.Math.Min(count, System.Math.Floor(last) + 1));
    }

    // The rows a run draws its glyphs in, from the top of its row, joined with its shadow when it has one.
    private void JoinGlyphRows(in RunFont run, float rowTop, ref float top, ref float bottom)
    {
        BitmapFont font = run.DrawnFont!;
        float lineTop = rowTop + run.DrawnTop;
        float scale = run.DrawnScale;
        font.GetGlyphVerticalExtent(out int glyphTop, out int glyphBottom);
        top = System.Math.Min(top, lineTop + glyphTop * scale);
        bottom = System.Math.Max(bottom, lineTop + glyphBottom * scale);
        if (font.ShadowFont != null)
        {
            float shadowTop = lineTop + DropshadowOffsetY * run.PixelScale;
            font.ShadowFont.GetGlyphVerticalExtent(out glyphTop, out glyphBottom);
            top = System.Math.Min(top, shadowTop + glyphTop * scale);
            bottom = System.Math.Max(bottom, shadowTop + glyphBottom * scale);
        }
    }

    // Whether a line without inline variables, starting at lineTop, draws nothing inside span.
    private bool IsPlainLineOutside(in RunFont baseRun, float lineTop, (float Top, float Bottom) span)
    {
        float top = float.MaxValue;
        float bottom = float.MinValue;
        JoinGlyphRows(baseRun, lineTop, ref top, ref bottom);
        return bottom < span.Top || top > span.Bottom;
    }

    // Whether a line of inline-variable text draws nothing inside visibleSpan. Only lines whose runs differ by
    // color or font are judged: a [Y] or [Custom] run (or any other variable) can move its letters anywhere,
    // so such a line always draws.
    private bool IsStyledLineOutside(BitmapFont fontToUse, List<StyledSubstring> substrings, float lineTop, float maxBaseline,
        (float Top, float Bottom) span)
    {
        float top = float.MaxValue;
        float bottom = float.MinValue;
        for (int substringIndex = 0; substringIndex < substrings.Count; substringIndex++)
        {
            var variables = substrings[substringIndex].Variables;
            for (int variableIndex = 0; variableIndex < variables.Count; variableIndex++)
            {
                string name = variables[variableIndex].VariableName;
                if (name != nameof(Color) && name != nameof(Red) && name != nameof(Green) && name != nameof(Blue)
                    && name != nameof(Alpha) && name != nameof(FontScale) && name != nameof(BitmapFont))
                {
                    return false;
                }
            }
            ResolveRunFont(variables, fontToUse, out RunFont run);
            float runTop = lineTop + maxBaseline - (run.Scale * run.Font!.BaselineY);
            JoinGlyphRows(run, runTop, ref top, ref bottom);
        }
        return bottom < span.Top || top > span.Bottom;
    }

    List<string> lineByLineList = new List<string>() { "" };

    StyledSubstringSplitter styledSubstringSplitter = new();

    // When drawing line-by-line, we only pass a single 
    List<int> individualLineWidth = new List<int>() { 0 };
    private void DrawWithInlineVariables(BitmapFont fontToUse, int requiredWidth, SpriteRenderer spriteRenderer,
        (float Top, float Bottom)? visibleSpan, float rotation, OutlinedLetterQueue? letterQueue)
    {
        // The caller runs UpdateIpsoForRendering first.
        var tempForRendering = mTempForRendering!;

        int startOfLineIndex = 0;

        // Runs advance along the text's x axis and lines along its y axis, so a rotated block stays on
        // its rotated baseline (#6549). At zero rotation the axes are exact units, so the sums below
        // equal the unrotated ones bit for bit.
        BitmapFont.GetRotatedAxes(rotation, out Vector2 xAxis, out Vector2 yAxis);
        Vector2 startOfLine = new Vector2(tempForRendering.GetAbsoluteLeft(), tempForRendering.GetAbsoluteTop());
        ResolveRunFont(null, fontToUse, out RunFont baseRun);
        bool snapsBaseline = IsPlacedAsNormalFont;
        var lettersLeft = maxLettersToShow;
        for (int i = 0; i < WrappedText.Count; i++)
        {
            if (lettersLeft <= 0)
            {
                break;
            }
            Vector2 startOfRun = startOfLine;
            var lineOfText = WrappedText[i];

            var color = Color;

            var substrings = GetCachedStyledSubstrings(i, startOfLineIndex, lineOfText);

            if (substrings.Count == 0)
            {
                lineByLineList[0] = lineOfText;

                // A line outside the clip draws nothing, but still takes its row and uses up its letters.
                if (visibleSpan is not { } plainSpan || !IsPlainLineOutside(baseRun, startOfLine.Y, plainSpan))
                {
                    Vector2 linePosition = startOfLine + baseRun.DrawnTop * yAxis;
                    if (HasDropshadow && fontToUse.ShadowFont != null)
                    {
                        Vector2 shadowPosition = linePosition + GetDropshadowOffset(rotation, baseRun.PixelScale);
                        BeginShadow(spriteRenderer, letterQueue);
                        fontToUse.ShadowFont.DrawTextLineRange(0, 1, lineByLineList, HorizontalAlignment,
                            this,
                            requiredWidth, widths, spriteRenderer, DropshadowColor,
                            shadowPosition.X,
                            shadowPosition.Y,
                            rotation, EffectiveFontScale,
                            EffectiveFontScale, lettersLeft, OverrideTextRenderingPositionMode, lineHeightMultiplier: LineHeightMultiplier,
                            shiftForOutline: true, OverlapDirection, DrawnLetterSpacing, snapsBaseline);
                        EndShadow(spriteRenderer, letterQueue);
                    }

                    fontToUse.DrawTextLineRange(0, 1, lineByLineList, HorizontalAlignment,
                        this,
                        requiredWidth, widths, spriteRenderer, color,
                        linePosition.X,
                        linePosition.Y,
                        rotation, EffectiveFontScale,
                        EffectiveFontScale, lettersLeft, OverrideTextRenderingPositionMode, lineHeightMultiplier: LineHeightMultiplier,
                        shiftForOutline: true, OverlapDirection, DrawnLetterSpacing, snapsBaseline, letterQueue);
                }

                startOfLine += GetPlainDrawnLineHeight(fontToUse) * yAxis;
                lettersLeft -= lineOfText.Length;
            }
            else
            {
                individualLineWidth[0] = widths[i];
                float lineHeight = ComputeStyledLineHeight(fontToUse, substrings, out float maxBaseline);

                if (visibleSpan is { } styledSpan && IsStyledLineOutside(fontToUse, substrings, startOfLine.Y, maxBaseline, styledSpan))
                {
                    // Outside the clip: the line still takes its row and uses up its letters, as drawing it would.
                    for (int substringIndex = 0; substringIndex < substrings.Count; substringIndex++)
                    {
                        lettersLeft -= substrings[substringIndex].Substring.Length;
                    }
                    startOfLine += lineHeight * yAxis;
                    startOfLineIndex += lineOfText.Length;
                    continue;
                }
                StyledSubstring? previousSubstring = null;
                BitmapFont? previousFont = null;
                float previousScale = 0;
                bool lineHasEarlierLetter = false;

                for(int substringIndex = 0; substringIndex < substrings.Count; substringIndex++)
                {

                    if (lettersLeft <= 0)
                    {
                        break;
                    }

                    var substring = substrings[substringIndex];

                    lineByLineList[0] = substring.Substring;
                    color = Color;
                    ResolveRunFont(substring.Variables, fontToUse, out RunFont run);
                    BitmapFont effectiveFont = run.DrawnFont!;
                    float fontScale = run.DrawnScale;
                    float letterSpacing = GetDrawnLetterSpacing(run.PixelScale, run.DrawnScale);
                    startOfRun += GetKerningAcrossRunBoundary(previousSubstring, previousFont, previousScale, substring, effectiveFont, fontScale) * xAxis;
                    // The first letter of a run after an earlier letter on the line is spaced at this run's scale,
                    // matching SumStyledRunWidths.
                    bool runHasLetter = ContainsLetter(substring.Substring.AsSpan());
                    if (runHasLetter && lineHasEarlierLetter)
                    {
                        startOfRun += letterSpacing * fontScale * xAxis;
                    }
                    lineHasEarlierLetter |= runHasLetter;
                    previousSubstring = substring;
                    previousFont = effectiveFont;
                    previousScale = fontScale;
                    float yOffset = 0;
                    float xOffset = 0;
                    float scaleX = 1;
                    float scaleY = 1;
                    float rotationOffset = 0;
                    // A built-in effect applies after every other variable, [Custom] functions included, and adds
                    // to their offsets, as on Skia, where it is applied at draw time to the laid-out letter.
                    ParameterizedLetterCustomizationCall? effectCall = null;
                    for (int variableIndex = 0; variableIndex < substring.Variables.Count; variableIndex++)
                    {
                        var variable = substring.Variables[variableIndex];
                        if (variable.VariableName == nameof(Color))
                        {
                            color = (System.Drawing.Color)variable.Value;
                        }
                        else if (variable.VariableName == nameof(Red))
                        {
                            color = color.WithRed((byte)variable.Value);
                        }
                        else if (variable.VariableName == nameof(Green))
                        {
                            color = color.WithGreen((byte)variable.Value);
                        }
                        else if (variable.VariableName == nameof(Blue))
                        {
                            color = color.WithBlue((byte)variable.Value);
                        }
                        else if (variable.VariableName == nameof(Alpha))
                        {
                            color = color.WithAlpha((byte)variable.Value);
                        }
                        else if(variable.VariableName == nameof(Y))
                        {
                            yOffset = (float)variable.Value;
                        }
                        else if(variable.VariableName == "Custom")
                        {
                            var function = variable.Value as ParameterizedLetterCustomizationCall;

                            if (function?.BuiltInEffect != null)
                            {
                                effectCall = function;
                            }
                            else if(function?.Function != null || function?.ContextFunction != null)
                            {
                                LetterCustomization response;
                                if(function.ContextFunction != null)
                                {
                                    var context = new LetterCustomization
                                    {
                                        XOffset = xOffset,
                                        YOffset = yOffset,
                                        Color = color,
                                        ScaleX = scaleX,
                                        ScaleY = scaleY,
                                    };
                                    response = function.ContextFunction(function.CharacterIndex, function.TextBlock, context);
                                }
                                else
                                {
                                    response = function.Function!(function.CharacterIndex, function.TextBlock);
                                }

                                if(response.XOffset != null)
                                {
                                    xOffset = response.XOffset.Value;
                                }
                                if(response.YOffset != null)
                                {
                                    yOffset = response.YOffset.Value;
                                }
                                if(response.ReplacementCharacter != null)
                                {
                                    lineByLineList[0] = response.ReplacementCharacter.ToString()!;
                                }
                                if(response.Color != null)
                                {
                                    color = response.Color.Value;
                                }
                                if(response.ScaleX != null)
                                {
                                    scaleX = response.ScaleX.Value;
                                }
                                if(response.ScaleY != null)
                                {
                                    scaleY = response.ScaleY.Value;
                                }

                                // The cell scales about the point its origins name; xOffset/yOffset move its top-left there.
                                // At scale 1 the cell does not move, so the letter is only measured when scaled.
                                if(scaleX != 1 || scaleY != 1)
                                {
                                    float cellWidth = scaleX != 1 ? fontScale * effectiveFont.MeasureString(lineByLineList[0]) : 0;
                                    var scaledTopLeft = LetterCellScale.GetScaledTopLeft(0, 0,
                                        cellWidth,
                                        run.Scale * run.Font!.LineHeightInPixels,
                                        run.Scale * run.Font.BaselineY,
                                        scaleX, scaleY,
                                        response.ScaleXOrigin ?? HorizontalAlignment.Center,
                                        response.ScaleYOrigin ?? VerticalAlignment.Center);
                                    xOffset += scaledTopLeft.X;
                                    yOffset += scaledTopLeft.Y;
                                }

                                if(response.RotationDegrees != null)
                                {
                                    rotationOffset = response.RotationDegrees.Value;
                                }
                            }
                        }
                    }


                    if (effectCall != null)
                    {
                        // The letter's distance from the start of its line along the text's own axis.
                        float letterX = Vector2.Dot(startOfRun - startOfLine, xAxis);
                        ApplyBuiltInEffect(effectCall, letterX, ref xOffset, ref yOffset, ref color);
                    }

                    var baselineDifference = maxBaseline - (run.Scale * run.Font!.BaselineY);
                    // The baseline shift and the letter offsets are in the text's own space, so they turn with it.
                    Vector2 runPosition = startOfRun + (baselineDifference * yAxis) + (xOffset * xAxis) + (yOffset * yAxis);
                    HorizontalAlignment runAlignment = HorizontalAlignment;
                    if (snapsBaseline)
                    {
                        float drawnTop = run.DrawnTop;
                        if (drawnTop != 0)
                        {
                            // Inside the letter's own cell, so a [Custom] scale and turn apply to it.
                            BitmapFont.GetRotatedAxes(rotation + rotationOffset, out _, out Vector2 letterYAxis);
                            runPosition += drawnTop * scaleY * letterYAxis;
                        }

                        // The line widths are in units of the base text's drawn font. A run no larger font could be made
                        // for draws from another size, so its line's start is worked out here.
                        float baseDrawnRatio = baseRun.DrawnScale * run.Scale;
                        if (runAlignment != HorizontalAlignment.Left && System.Math.Abs(baseDrawnRatio - fontScale * baseRun.Scale) > baseDrawnRatio * 1e-3f)
                        {
                            float lineStart = baseDrawnRatio / baseRun.Scale * scaleX * (requiredWidth - individualLineWidth[0]);
                            runPosition += (runAlignment == HorizontalAlignment.Center ? lineStart / 2 : lineStart) * xAxis;
                            runAlignment = HorizontalAlignment.Left;
                        }
                    }

                    // Issue #3528: gate on the per-run resolved font's own ShadowFont, not the whole-Text
                    // HasDropshadow - a [HasDropshadow] BBCode tag resolves effectiveFont with (or without)
                    // a baked ShadowFont independently of the base text's setting, so effectiveFont.ShadowFont
                    // already reflects this run's state (baking is gated on the same flag - see
                    // ApplyCurrentDropshadowTo in CustomSetPropertyOnRenderable.cs). When no per-run font tag
                    // is active, effectiveFont is just the base fontToUse, whose ShadowFont already matches
                    // this.HasDropshadow, so this check is equivalent to the old one in that case.
                    if (effectiveFont.ShadowFont != null)
                    {
                        Vector2 shadowPosition = runPosition + GetDropshadowOffset(rotation, run.PixelScale);
                        BeginShadow(spriteRenderer, letterQueue);
                        effectiveFont.ShadowFont.DrawTextLineRange(0, 1, lineByLineList, runAlignment,
                            this,
                            requiredWidth,
                            individualLineWidth,
                            spriteRenderer,
                            DropshadowColor,
                            shadowPosition.X,
                            shadowPosition.Y,
                            rotation + rotationOffset,
                            fontScale * scaleX,
                            fontScale * scaleY,
                            lettersLeft,
                            OverrideTextRenderingPositionMode,
                            lineHeightMultiplier: LineHeightMultiplier,
                            shiftForOutline: substringIndex == 0,
                            overlapDirection: OverlapDirection,
                            letterSpacing: letterSpacing,
                            snapsBaseline);
                        EndShadow(spriteRenderer, letterQueue);
                    }

                    var rect = effectiveFont.DrawTextLineRange(0, 1, lineByLineList, runAlignment,
                        this,
                        requiredWidth, 
                        individualLineWidth,
                        spriteRenderer, 
                        color,
                        runPosition.X,
                        runPosition.Y,
                        rotation + rotationOffset, 
                        fontScale * scaleX, 
                        fontScale * scaleY, 
                        lettersLeft, 
                        OverrideTextRenderingPositionMode, 
                        lineHeightMultiplier: LineHeightMultiplier,
                        shiftForOutline:substringIndex == 0,
                        overlapDirection: OverlapDirection,
                        letterSpacing: letterSpacing,
                        snapsBaseline, letterQueue);

                    if (lettersLeft != null)
                    {
                        lettersLeft -= substring.Substring.Length;
                    }

                    startOfRun += (rect.Width / scaleX) * xAxis;

                }

                startOfLine += lineHeight * yAxis;
            }
            startOfLineIndex += lineOfText.Length;
        }
    }

    /// <summary>
    /// Computes a styled (inline-variable) line's rendered height in pixels, growing the base line height
    /// by the tallest inline [FontScale]/[FontSize] run on the line, and returns that tallest run's baseline
    /// via <paramref name="maxBaseline"/>. Primarily called by <see cref="DrawWithInlineVariables"/> — to
    /// advance past an enlarged run (so a following line is not drawn on top of it) and to baseline-align
    /// shorter runs — and exposed so the per-line height can be unit-pinned without rendering.
    /// </summary>
    public float ComputeStyledLineHeight(BitmapFont fontToUse, List<StyledSubstring> substrings, out float maxBaseline)
    {
        float tallestSizeRunHeight = 0;

        maxBaseline = MeasurementFontScale * (IsPlacedAsNormalFont ? mMeasurementFont! : fontToUse).BaselineY;

        foreach (var substring in substrings)
        {
            if (ResolveRunFont(substring.Variables, fontToUse, out RunFont run))
            {
                BitmapFont font = run.Font!;
                tallestSizeRunHeight = System.Math.Max(tallestSizeRunHeight, font.EffectiveLineHeight(run.Scale, 1));
                maxBaseline = System.Math.Max(maxBaseline, run.Scale * font.BaselineY);
            }
        }

        return TextLineHeight.Combine(GetPlainDrawnLineHeight(fontToUse), tallestSizeRunHeight);
    }

    // The height of a drawn line without size runs. fontToUse is the drawn font.
    private float GetPlainDrawnLineHeight(BitmapFont fontToUse) =>
        fontToUse.EffectiveLineHeight(EffectiveFontScale, DrawLineHeightMultiplier);

    /// <summary>
    /// The fonts and scales one styled run is laid out and drawn with: <paramref name="baseFont"/> at the effective
    /// base scale, changed by the run's own [FontScale] and font-family ("BitmapFont") tags in any order. Each run
    /// resolves from the base, so a tag on one run never carries into the next; null variables give the base text's
    /// own. Shared by the draw, the line advance and the measurement so the three agree. Returns true when the run
    /// has either tag (a size run).
    /// </summary>
    private bool ResolveRunFont(List<InlineVariable>? variables, BitmapFont? baseFont, out RunFont run, bool forMeasurement = false)
    {
        // Oversampling's compensation belongs to the larger font, so the normal font's scale leaves it out (#7282).
        bool isNormalFont = forMeasurement ? mMeasurementFont != null : IsPlacedAsNormalFont;
        BitmapFont? font = isNormalFont ? mMeasurementFont : baseFont;
        BitmapFont? drawnFont = baseFont;
        float fontScale = mFontScale;
        float globalFontScaleInFont = GlobalFontScaleInFont;
        float drawnRatio = isNormalFont ? mOversampleCompensationScale : 1;
        bool isSizeRun = false;
        int variableCount = variables == null ? 0 : variables.Count;
        for (int variableIndex = 0; variableIndex < variableCount; variableIndex++)
        {
            var variable = variables![variableIndex];
            if (variable.VariableName == nameof(FontScale))
            {
                fontScale = (float)variable.Value;
                isSizeRun = true;
            }
            else if (variable.VariableName == nameof(BitmapFont))
            {
                font = (BitmapFont?)variable.Value ?? baseFont;
                drawnFont = font;
                drawnRatio = 1;
                globalFontScaleInFont = variable.GlobalFontScaleInFont;
                if (isNormalFont && variable.OversampledFont is BitmapFont oversampledFont)
                {
                    drawnFont = oversampledFont;
                    drawnRatio = variable.OversampledFontScale;
                }
                isSizeRun = true;
            }
        }
        float scale = fontScale * GetGlobalStretch(globalFontScaleInFont);
        if (!isNormalFont)
        {
            scale *= mOversampleCompensationScale;
        }
        run.Font = font;
        run.Scale = scale;
        run.PixelScale = fontScale * SystemManagers.GlobalFontScale;
        run.DrawnFont = drawnFont;
        run.DrawnScale = scale * drawnRatio;
        return isSizeRun;
    }

    /// <summary>
    /// The kerning pair between the last letter of <paramref name="previous"/> and the first of <paramref name="run"/>,
    /// in pixels at <paramref name="runScale"/> (issue #8309). It applies only when both runs draw the same glyphs:
    /// the same font at the same scale (a Color, alpha or Y run), and no [Custom] callback on either side, since one
    /// can replace, scale or rotate its letter. Shared by measure and draw so the two cannot disagree.
    /// </summary>
    private static float GetKerningAcrossRunBoundary(StyledSubstring? previous, BitmapFont? previousFont, float previousScale,
        StyledSubstring run, BitmapFont? runFont, float runScale)
    {
        if (previous == null || previous.Substring.Length == 0 || run.Substring.Length == 0)
        {
            return 0;
        }
        return GetKerningAcrossRunBoundary(previous.Substring[previous.Substring.Length - 1], previousFont, previousScale, HasCustomVariable(previous.Variables),
            run.Substring[0], runFont, runScale, HasCustomVariable(run.Variables));
    }

    private static float GetKerningAcrossRunBoundary(char previousLetter, BitmapFont? previousFont, float previousScale, bool previousHasCustom,
        char letter, BitmapFont? runFont, float runScale, bool hasCustom)
    {
        if (runFont == null || previousFont != runFont || previousScale != runScale || previousHasCustom || hasCustom)
        {
            return 0;
        }
        return runFont.GetKerning(previousLetter, letter) * runScale;
    }

    private static void ApplyBuiltInEffect(ParameterizedLetterCustomizationCall call, float letterX,
        ref float xOffset, ref float yOffset, ref System.Drawing.Color color)
    {
        byte red = color.R, green = color.G, blue = color.B, alpha = color.A;
        call.BuiltInEffect!.Apply(Gum.Wireframe.BbCodeTextEffect.TimeSeconds(), letterX, call.CharacterIndex,
            ref xOffset, ref yOffset, ref red, ref green, ref blue, ref alpha);
        color = System.Drawing.Color.FromArgb(alpha, red, green, blue);
    }

    private static bool HasCustomVariable(List<InlineVariable> variables)
    {
        for (int i = 0; i < variables.Count; i++)
        {
            // A built-in effect moves or recolors its letter but never changes the glyph, so the pair across its
            // boundary still kerns. A [Custom] function may replace or scale the letter, so it does not.
            if (variables[i].VariableName == "Custom"
                && (variables[i].Value as ParameterizedLetterCustomizationCall)?.BuiltInEffect == null)
            {
                return true;
            }
        }
        return false;
    }

    // made public for auto tests:
    public List<StyledSubstring> GetStyledSubstrings(int startOfLineIndex, string lineOfText) =>
        styledSubstringSplitter.GetStyledSubstrings(startOfLineIndex, lineOfText, InlineVariables);

    void IWrappedText.SetLastLineEllipsis(int ellipsisStartIndex, int styleSourceIndex) =>
        styledSubstringSplitter.SetLastLineEllipsis(ellipsisStartIndex, styleSourceIndex);

    internal int? LastLineEllipsisStart => styledSubstringSplitter.LastLineEllipsisStart;

    // For the lines of WrappedText, which are drawn and measured every frame: the runs are cached until the
    // line or the inline variables change. Read-only to callers.
    internal List<StyledSubstring> GetCachedStyledSubstrings(int lineIndex, int startOfLineIndex, string lineOfText) =>
        styledSubstringSplitter.GetStyledSubstrings(lineIndex, startOfLineIndex, lineOfText, InlineVariables);

    private void RenderUsingBitmapFont(SpriteRenderer spriteRenderer, SystemManagers managers)
    {
        UpdateIpsoForRendering();

        Sprite.Render(managers, spriteRenderer, mTempForRendering, mTextureToRender,
            Color.FromArgb(mAlpha, mRed, mGreen, mBlue), null, false, Rotation,
            treat0AsFullDimensions: false,
            objectCausingRendering: this);
    }

    /// <summary>
    /// Test-only access to <see cref="UpdateIpsoForRendering()"/>'s resulting temp renderable, so unit
    /// tests can assert on the alignment offset it computes without a real SpriteRenderer/draw pass.
    /// </summary>
    internal IRenderableIpso UpdateIpsoForRenderingForTests()
    {
        UpdateIpsoForRendering();
        return mTempForRendering;
    }

    // Issue #6814: while oversampled, the display font draws at exactly 1/ratio, so its drawn width can
    // differ from the pinned measurement font's by the hinting difference between the two raster sizes.
    // Aligning on what is actually drawn keeps centered and right-aligned text placed correctly. Text
    // with inline styling keeps the measured width, since its runs are measured per style.
    private float GetDrawnWidthForAlignment()
    {
        if (mMeasurementFont == null || mBitmapFont == null || InlineVariables.Count > 0)
        {
            return WrappedTextWidth;
        }

        mBitmapFont.GetRequiredWidthAndHeight(WrappedText, out int drawnWidth, out _);
        return drawnWidth * EffectiveFontScale;
    }

    // Issue #6814: the line-height multiplier handed to DrawTextLines. While oversampled, the display
    // font's line height drawn at exactly 1/ratio differs from the pinned font's by rounding, and that
    // difference adds up with every line. Scaling the multiplier steps lines by the pinned font's line
    // height instead, matching the measured box; the glyphs themselves still draw 1:1.
    private float DrawLineHeightMultiplier
    {
        get
        {
            if (mMeasurementFont == null || mBitmapFont == null)
            {
                return LineHeightMultiplier;
            }

            return LineHeightMultiplier * OversampledLineHeightRatio;
        }
    }

    // The pinned measurement font's line height over the display font's, both at the scale they draw at: 1 when
    // the text isn't oversampling. Multiplying a display-font line height by it gives the line height layout
    // measures with, so lines step the same whether the text has inline runs or not (#6814, #7733).
    private float OversampledLineHeightRatio
    {
        get
        {
            if (mMeasurementFont == null || mBitmapFont == null)
            {
                return 1;
            }

            float drawnLineHeight = mBitmapFont.LineHeightInPixels * EffectiveFontScale;
            if (drawnLineHeight <= 0)
            {
                return 1;
            }

            return mMeasurementFont.LineHeightInPixels * MeasurementFontScale / drawnLineHeight;
        }
    }

    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(mTempForRendering))]
    private void UpdateIpsoForRendering() => UpdateIpsoForRendering(this.GetAbsoluteRotation());

    /// <summary>
    /// Places <see cref="mTempForRendering"/> where the text draws, turning its alignment offset by
    /// <paramref name="absoluteRotation"/>, the text's rotation in degrees including its parents'.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.MemberNotNull(nameof(mTempForRendering))]
    private void UpdateIpsoForRendering(float absoluteRotation)
    {
        if (mTempForRendering == null)
        {
            // Why do we need managers?
            //mTempForRendering = new LineRectangle(managers);
            // And why do we even need a line rectangle?
            mTempForRendering = new InvisibleRenderable();
        }

        mTempForRendering.X = this.X;
        mTempForRendering.Y = this.Y;

        // Issue #4330 (manual-test finding): a centered Button/RadioButton label visibly shifted
        // down-and-right once oversampling was actually engaged. Root cause -- this used to recompute
        // Width/Height inline as mPreRenderWidth/Height * EffectiveFontScale (which INCLUDES
        // OversampleCompensationScale), while EffectiveWidth/EffectiveHeight below (what this box's
        // size is compared against to compute the alignment offset) use MeasurementFontScale (which
        // does NOT include compensation once a MeasurementFont is pinned -- see that property's own
        // doc comment). mPreRenderWidth/Height are themselves already measured against the STABLE
        // measurement font (via MeasureString -> EffectiveMeasurementFont), so re-scaling them by
        // EffectiveFontScale double-applied the compensation, producing a temp box whose size didn't
        // match EffectiveWidth/EffectiveHeight's own idea of this Text's size -- exactly the same
        // quantity WrappedTextWidth/WrappedTextHeight already compute correctly, so reuse those
        // instead of re-deriving it here with the wrong scale.
        mTempForRendering.Width = GetDrawnWidthForAlignment();
        mTempForRendering.Height = WrappedTextHeight;
        if (TextRenderingMode == TextRenderingMode.RenderTarget)
        {
            // The render target stops at MaxRenderTargetSize while measurement does not (#8506), so draw it
            // at the size it stops at and cut off the rest rather than stretch it over the measured size.
            mTempForRendering.Width = System.Math.Min(mTempForRendering.Width,
                BitmapFont.MaxRenderTargetSize * MeasurementFontScale);
            mTempForRendering.Height = System.Math.Min(mTempForRendering.Height,
                BitmapFont.MaxRenderTargetSize * LineHeightMultiplier * MeasurementFontScale);
        }
        //mTempForRendering.Parent = this.Parent;

        float widthDifference = this.EffectiveWidth - mTempForRendering.Width;

        Vector3 alignmentOffset = Vector3.Zero;

        if (this.HorizontalAlignment == Graphics.HorizontalAlignment.Center)
        {
            alignmentOffset.X = widthDifference / 2.0f;
        }
        else if (this.HorizontalAlignment == Graphics.HorizontalAlignment.Right)
        {
            alignmentOffset.X = widthDifference;
        }

        alignmentOffset.Y = TextHitTesting.GetVerticalAlignmentOffset(
            this.VerticalAlignment, this.EffectiveHeight, mTempForRendering.Height);

        if (absoluteRotation != 0)
        {
            var matrix = Matrix.CreateRotationZ(-MathHelper.ToRadians(absoluteRotation));

            alignmentOffset = Vector3.Transform(alignmentOffset, matrix);
        }

        mTempForRendering.X += alignmentOffset.X;
        mTempForRendering.Y += alignmentOffset.Y;

        if (this.Parent != null)
        {
            mTempForRendering.X += Parent.GetAbsoluteX();
            mTempForRendering.Y += Parent.GetAbsoluteY();

        }
    }

    IRenderableIpso? mTempForRendering;

    private void RenderUsingSpriteFont(SpriteRenderer spriteRenderer)
    {

        Vector2 offset = new Vector2(this.Renderer.Camera.RenderingXOffset, Renderer.Camera.RenderingYOffset);

        float leftSide = offset.X + this.GetAbsoluteX();
        float topSide = offset.Y + this.GetAbsoluteY();

        SpriteFont? font = DefaultFont;
        // Maybe this hasn't been loaded yet?
        if (font != null)
        {
            var lineCount = mWrappedText.Count;
            switch (this.VerticalAlignment)
            {
                case Graphics.VerticalAlignment.Top:
                    offset.Y = topSide;
                    break;
                case Graphics.VerticalAlignment.Bottom:
                    {
                        float requiredHeight = (lineCount) * font.LineSpacing;

                        offset.Y = topSide + (this.Height - requiredHeight);

                        break;
                    }
                case Graphics.VerticalAlignment.Center:
                    {
                        float requiredHeight = (lineCount) * font.LineSpacing;

                        offset.Y = topSide + (this.Height - requiredHeight) / 2.0f;
                        break;
                    }
            }



            float offsetY = offset.Y;

            for (int i = 0; i < lineCount; i++)
            {
                offset.X = leftSide;
                offset.Y = (int)offsetY;

                string line = mWrappedText[i];

                if (HorizontalAlignment == Graphics.HorizontalAlignment.Right)
                {
                    offset.X = leftSide + (EffectiveWidth - font.MeasureString(line).X);
                }
                else if (HorizontalAlignment == Graphics.HorizontalAlignment.Center)
                {
                    offset.X = leftSide + (EffectiveWidth - font.MeasureString(line).X) / 2.0f;
                }

                offset.X = (int)offset.X; // so we don't have half-pixels that render weird

                spriteRenderer.DrawString(font, line, offset, ContainerAlpha.ApplyTo(Color), this);
                offsetY += font.LineSpacing;
            }
        }
    }

    public override string? ToString()
    {
        return this.Name;
    }

    public void SuppressTextureCreation()
    {
        mIsTextureCreationSuppressed = true;
    }

    public void EnableTextureCreation()
    {
        mIsTextureCreationSuppressed = false;
        mNeedsBitmapFontRefresh = true;
        //UpdateTextureToRender();
    }

    public void SetNeedsRefreshToTrue()
    {
        mNeedsBitmapFontRefresh = true;
    }

    static List<int> sPreRenderLineWidths = new List<int>();

    /// <summary>
    /// Grows each of <paramref name="widths"/> (one per line, from <see cref="BitmapFont.GetRequiredWidthAndHeight(List{string}, out int, out int, List{int}?)"/>)
    /// by the <paramref name="spacing"/> its line's letters get, and <paramref name="requiredWidth"/> to the widest
    /// spaced line plus whatever the font added past its widest line (its outline). Rounds up, so a Text sized to
    /// its own text never wraps it (#3645).
    /// </summary>
    private static void AddLetterSpacing(IReadOnlyList<string> lines, List<int>? widths, float spacing, ref int requiredWidth)
    {
        if (spacing == 0 || widths == null || widths.Count == 0)
        {
            return;
        }

        int unspacedMax = 0;
        int spacedMax = 0;
        for (int i = 0; i < widths.Count; i++)
        {
            unspacedMax = System.Math.Max(unspacedMax, widths[i]);
            float spaced = widths[i] + spacing * IWrappedTextExtensions.GetLetterSpacingGapCount(lines[i].AsSpan());
            widths[i] = System.Math.Max(0, (int)System.Math.Ceiling(spaced));
            spacedMax = System.Math.Max(spacedMax, widths[i]);
        }
        requiredWidth = requiredWidth == 0 ? spacedMax : requiredWidth - unspacedMax + spacedMax;
    }

    /// <summary>
    /// Measures the text again and tells the owning element, since anything that changes the measured size is an
    /// input to its layout. Every setter that affects measurement calls this, except <see cref="Width"/> and
    /// <see cref="Height"/>: layout writes those, so they measure without telling.
    /// </summary>
    public void UpdatePreRenderDimensions()
    {
        MeasurePreRenderDimensions();
        _layoutInputChanged?.Invoke();
    }

    private void MeasurePreRenderDimensions()
    {

        if (this.mBitmapFont != null)
        {
            int requiredWidth = 0;
            int requiredHeight = 0;
            bool usedStyledSizePass = false;

            if (this.mRawText != null)
            {
                // #3481: when the text carries inline [FontScale=N] runs, each line's reported size
                // must grow by the largest scale covering it, or a tall run overflows its slot and
                // overlaps the next stacked sibling. EffectiveFontScale <= 0 falls through to the
                // plain path (everything downstream multiplies by it, so the result is 0 either way,
                // and it avoids a divide-by-zero in the per-run base-unit conversion).
                if (InlineVariables.Count > 0 && EffectiveFontScale > 0)
                {
                    StyledTextMeasurement.GetRequiredSize(this, WrappedText, EffectiveMeasurementFont!.LineHeightInPixels, LineHeightMultiplier,
                        out requiredWidth, out requiredHeight);
                    usedStyledSizePass = true;
                }
                else
                {
                    // mBitmapFont is non-null here, so EffectiveMeasurementFont is too.
                    List<int>? lineWidths = _letterSpacing == 0 ? null : sPreRenderLineWidths;
                    lineWidths?.Clear();
                    EffectiveMeasurementFont!.GetRequiredWidthAndHeight(WrappedText, out requiredWidth, out requiredHeight, lineWidths);
                    AddLetterSpacing(WrappedText, lineWidths, MeasuredLetterSpacing, ref requiredWidth);
                }
            }

            mPreRenderWidth = requiredWidth;
            // The styled size pass already applies the multiplier per line (a size run is not multiplied, #6459),
            // matching the advance DrawWithInlineVariables takes.
            mPreRenderHeight = usedStyledSizePass
                ? requiredHeight
                : (int)(requiredHeight * LineHeightMultiplier + .5f);
        }
        else
        {
            // No font: forget sizes measured against a font that is gone, so this text reports
            // what a text that never had one does (#7787).
            mPreRenderWidth = null;
            mPreRenderHeight = null;
        }
    }

    /// <summary>
    /// The width in base units (font scale factored out, like <see cref="MeasureString(string)"/>) of a line whose
    /// runs are each measured with the font and scale <see cref="DrawWithInlineVariables"/> draws them with, and the
    /// tallest size run's height over the base scale (0 without one). Used by both the wrap and the size pass, so the
    /// measured, wrapped and drawn size of a run cannot drift (#3481, #3520).
    /// </summary>
    /// <remarks>
    /// The outline padding <see cref="BitmapFont.GetRequiredWidthAndHeight(List{string}, out int, out int, List{int}?)"/>
    /// adds is left out.
    /// </remarks>
    private float MeasureStyledLine(ReadOnlySpan<char> line, int startOfLineIndex, bool isDrawnLine, out float lineHeightFactor)
    {
        // Issue #7282: measure with the same font and scale as the plain path (the pinned measurement font
        // while oversampled), so a text with only a [Color] run wraps and sizes like the same text without it.
        float effectiveFontScale = MeasurementFontScale;
        BitmapFont? font = EffectiveMeasurementFont;

        // Runs that keep every letter's size (colors, built-in effects) add up to the plain line. Only at scale 1 with
        // no letter spacing, where the sum has no rounding to preserve.
        if (font != null && effectiveFontScale == 1 && _letterSpacing == 0 && !((IWrappedText)this).HasSizeRun
            && !HasCustomVariable(InlineVariables) && StyledTextMeasurement.CanMeasureAsOneRun(line))
        {
            lineHeightFactor = 0;
            // A letter whose run ends right before the line's break is not the last of its run's line, so it keeps its advance.
            bool lastLetterKeepsAdvance = line.Length > 1 && MandatoryLineBreak.IsBreak(line[line.Length - 1])
                && StyledTextMeasurement.IsRunBoundary(InlineVariables, startOfLineIndex + line.Length - 1);
            return font.MeasureString(line, lastLetterKeepsAdvance ? HorizontalMeasurementStyle.Full : HorizontalMeasurementStyle.TrimRight);
        }

        float lineWidthAtScale = SumStyledRunWidths(line, startOfLineIndex, isDrawnLine, font, forMeasurement: true,
            HorizontalMeasurementStyle.TrimRight, out float maxRunScale);
        lineHeightFactor = effectiveFontScale > 0 ? maxRunScale / effectiveFontScale : 1;
        return effectiveFontScale > 0 ? lineWidthAtScale / effectiveFontScale : 0;
    }

    float IStyledLineMeasurer.MeasureDrawnLine(string line, int startOfLineIndex, out float lineHeightFactor) =>
        MeasureStyledLine(line.AsSpan(), startOfLineIndex, isDrawnLine: true, out lineHeightFactor);

    /// <summary>
    /// The width of a line with inline runs, each run measured with the font and scale
    /// <see cref="ResolveRunFont"/> gives it against <paramref name="baseFont"/>, plus the kerning across run
    /// boundaries. Layout passes the measurement font (<paramref name="forMeasurement"/>); hit testing passes the
    /// drawn font, so both follow the runs the way <see cref="DrawWithInlineVariables"/> does (#8321). Only the
    /// final run uses <paramref name="lastRunStyle"/>; interior runs use Full so a run boundary keeps its space.
    /// </summary>
    private float SumStyledRunWidths(ReadOnlySpan<char> line, int startOfLineIndex, bool isDrawnLine, BitmapFont? baseFont, bool forMeasurement,
        HorizontalMeasurementStyle lastRunStyle, out float maxRunHeightScale)
    {
        maxRunHeightScale = 0;
        float lineWidthAtScale = 0;
        bool hasEarlierLetter = false;
        char previousLetter = default;
        bool previousHasCustom = false;
        BitmapFont? previousFont = null;
        float previousScale = 0;
        StyledRunReader reader = styledSubstringSplitter.ReadRuns(startOfLineIndex, line, InlineVariables, isDrawnLine);
        while (reader.MoveNext())
        {
            ReadOnlySpan<char> letters = reader.Run;
            bool isSizeRun = ResolveRunFont(reader.Variables, baseFont, out RunFont run, forMeasurement);
            // runFont is null when no font is loaded yet (see MeasureString); that run then measures as 0.
            BitmapFont? runFont = forMeasurement ? run.Font : run.DrawnFont;
            float runScale = forMeasurement ? run.Scale : run.DrawnScale;
            float runHeightScale = 0;
            if (isSizeRun)
            {
                runHeightScale = runScale;
                if (runFont != null && baseFont != null && baseFont.LineHeightInPixels > 0)
                {
                    runHeightScale = runScale * runFont.LineHeightInPixels / baseFont.LineHeightInPixels;
                }
            }
            var measurementStyle = reader.IsLastRun ? lastRunStyle : HorizontalMeasurementStyle.Full;
            bool hasCustom = HasCustomVariable(reader.Variables);
            lineWidthAtScale += GetKerningAcrossRunBoundary(previousLetter, previousFont, previousScale, previousHasCustom,
                letters[0], runFont, runScale, hasCustom);
            lineWidthAtScale += (runFont?.MeasureString(letters, measurementStyle) ?? 0) * runScale;
            if (_letterSpacing != 0)
            {
                // Each letter after the line's first is spaced at the scale of the run it is in, as drawn.
                int gaps = IWrappedTextExtensions.GetLetterSpacingGapCount(letters);
                bool hasLetter = gaps > 0 || ContainsLetter(letters);
                if (hasLetter && hasEarlierLetter)
                {
                    gaps++;
                }
                hasEarlierLetter |= hasLetter;
                lineWidthAtScale += _letterSpacing * run.PixelScale * gaps;
            }
            previousLetter = letters[letters.Length - 1];
            previousHasCustom = hasCustom;
            previousFont = runFont;
            previousScale = runScale;
            maxRunHeightScale = System.Math.Max(maxRunHeightScale, runHeightScale);
        }
        return lineWidthAtScale;
    }

    // Whether text has a letter LetterSpacing counts; a mandatory line break is not one.
    private static bool ContainsLetter(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (!MandatoryLineBreak.IsBreak(text[i]))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// The width of <paramref name="whatToMeasure"/> as it is drawn, in drawn units, honoring the inline runs
    /// active over it from <paramref name="absoluteStartIndexInStrippedText"/> in the stripped text: each run at
    /// its own [FontScale], [FontSize], [Font], [IsBold], [IsItalic] or [OutlineThickness] font and scale.
    /// Without runs it is <see cref="MeasureDrawnString(string, HorizontalMeasurementStyle)"/>. Hit testing
    /// places letters with this (#8321).
    /// </summary>
    public float MeasureDrawnString(string whatToMeasure, int absoluteStartIndexInStrippedText, HorizontalMeasurementStyle style)
    {
        if (InlineVariables.Count == 0 || whatToMeasure.Length == 0)
        {
            return MeasureDrawnString(whatToMeasure, style);
        }

        return SumStyledRunWidths(whatToMeasure.AsSpan(), absoluteStartIndexInStrippedText, isDrawnLine: false, DrawnFont, forMeasurement: false, style, out _);
    }

    /// <summary>
    /// Font-aware measurement used by line wrapping (issue #3520): measures <paramref name="whatToMeasure"/>
    /// (which begins at <paramref name="absoluteStartIndexInStrippedText"/> in the stripped text) honoring the
    /// inline [FontSize]/[FontScale] runs active over that range, so a line containing an enlarged run wraps at
    /// the run's real size instead of the base size. Falls back to the base <see cref="MeasureString(string)"/>
    /// when no inline runs cover the range, keeping plain-text wrapping byte-identical.
    /// </summary>
    public float MeasureString(string whatToMeasure, int absoluteStartIndexInStrippedText)
    {
        if (InlineVariables.Count == 0 || whatToMeasure.Length == 0)
        {
            return MeasureString(whatToMeasure);
        }

        return MeasureStyledLine(whatToMeasure.AsSpan(), absoluteStartIndexInStrippedText, isDrawnLine: false, out _);
    }

    /// <summary>Span form of <see cref="MeasureString(string, int)"/>; measures in place.</summary>
    public float MeasureString(ReadOnlySpan<char> whatToMeasure, int absoluteStartIndexInStrippedText)
    {
        if (InlineVariables.Count == 0 || whatToMeasure.Length == 0)
        {
            return MeasureString(whatToMeasure);
        }

        return MeasureStyledLine(whatToMeasure, absoluteStartIndexInStrippedText, isDrawnLine: false, out _);
    }

    /// <inheritdoc/>
    public float MeasureStringFullAdvance(string whatToMeasure) => MeasureStringFullAdvance(whatToMeasure.AsSpan());

    /// <inheritdoc cref="MeasureStringFullAdvance(string)"/>
    public float MeasureStringFullAdvance(ReadOnlySpan<char> whatToMeasure)
    {
        // Opt in only when incremental measurement equals measuring the full concatenation: a BitmapFont
        // must exist (for the no-trim Full style) and no inline BBCode run may be active (those size across
        // the whole line). Otherwise -1 so UpdateLines concatenates exactly.
        //
        // Issue #4370: must measure against EffectiveMeasurementFont (the pinned, stable font), not the
        // live display BitmapFont directly -- otherwise this fast path silently disagrees with every
        // other measurement in the wrap loop (MeasureString above) the moment oversampling swaps in a
        // differently-sized display font, re-wrapping text that never actually changed size on screen.
        var bitmapFontToUse = EffectiveMeasurementFont ?? DefaultBitmapFont;
        if (bitmapFontToUse == null || InlineVariables.Count > 0)
        {
            return -1;
        }

        return bitmapFontToUse.MeasureString(whatToMeasure, HorizontalMeasurementStyle.Full) + GetLetterSpacingWidth(whatToMeasure);
    }

    /// <inheritdoc/>
    /// <remarks>Includes <see cref="LetterSpacing"/>, which every pair of adjacent letters gets.</remarks>
    public float GetKerning(char first, char second) =>
        ((EffectiveMeasurementFont ?? DefaultBitmapFont)?.GetKerning(first, second) ?? 0) + MeasuredLetterSpacing;
    #endregion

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
    IVisible? IVisible.Parent => ((IRenderableIpso)this).Parent as IVisible;

    #endregion

    /// <summary>
    /// Creates a copy with its own wrapped lines, inline variables and children, and no parent,
    /// render target or runtime hooks. The font is shared.
    /// </summary>
    public Text Clone()
    {
        var newInstance = (Text)this.MemberwiseClone();
        newInstance.mParent = null;
        newInstance.mChildren = new ();
        // MemberwiseClone shares these lists; re-wrapping or re-parsing markup on one instance
        // would otherwise rewrite the other's lines and inline-styling runs.
        newInstance.mWrappedText = new List<string>(mWrappedText);
        newInstance.mPreviousWrappedText = new List<string>();
        // Copies, because each run holds the larger font its own text draws it with.
        newInstance.InlineVariables = InlineVariables.ConvertAll(variable => variable.Clone());
        // The splitter caches runs for this instance's lines and variables; shared, two Texts would clear
        // each other's cache every frame.
        newInstance.styledSubstringSplitter = new StyledSubstringSplitter();
        // The render target belongs to this instance: the clone would redraw its own text into it
        // or dispose it. The clone renders its own on the next refresh, and measures itself until
        // then, since the source may have measured from that render target.
        newInstance.mTextureToRender = null;
        newInstance.mNeedsBitmapFontRefresh = true;
        // These call back into the source's runtime; the clone's runtime wires its own.
        newInstance.OnPreRender = null;
        newInstance.ZoomSettlesAt = null;
        newInstance.OnGlyphGrowthCheck = null;
        newInstance.OnEllipsisAdded = null;
        newInstance._layoutInputChanged = null;
        newInstance.UpdatePreRenderDimensions();

        return newInstance;
    }

    object ICloneable.Clone()
    {
        return Clone();
    }
}
