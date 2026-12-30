using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math;
using Gum.GueDeriving;
using SkiaGum.Renderables;
using SkiaSharp;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using Topten.RichTextKit;
using Vector2 = System.Numerics.Vector2;
using Matrix = System.Numerics.Matrix4x4;
using Gum;
using Gum.DataTypes;
using Gum.Wireframe;

namespace SkiaGum;

#region LetterCustomization

/// <summary>
/// Mirrors <c>RenderingLibrary.Graphics.LetterCustomization</c> on the MonoGame-family runtime -
/// the per-letter styling a <c>[Custom]</c> callback can apply. SkiaGum cannot reference that type
/// directly (it lives in the MonoGame-coupled <c>RenderingLibrary.Graphics.Text</c> source file), so this
/// is a local copy, matching the approach <c>Gum.Renderables.LetterCustomization</c> takes on
/// Raylib. Color is a RichTextKit <c>Style</c> override and XOffset/YOffset a post-layout glyph nudge
/// (<c>FontRun.MoveGlyphs</c>). ScaleX/ScaleY/RotationDegrees change only how the letter is drawn, as on
/// MonoGame: the letter is scaled about the cell point ScaleXOrigin/ScaleYOrigin name (Center by default)
/// and turned about the scaled cell's top-left corner; layout and the next letter's position do not change.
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
/// so registering the callback after the markup is assigned still takes effect at the next layout.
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

#region TextRenderingPositionMode

/// <summary>
/// Controls whether <see cref="Text.Render"/> snaps this Text's draw origin to a whole pixel
/// (issue #3708). Skia rasterizes glyphs live via RichTextKit with anti-aliasing rather than
/// blitting a pre-baked glyph-atlas texture (the XNALIKE/Raylib approach), so a sub-pixel origin
/// doesn't cause texture-sampling shimmer -- but it does give each glyph a slightly different
/// anti-aliasing pattern per frame, or between sibling items in a list, which reads as
/// jitter/inconsistency at small pixel-art font sizes. Mirrors the XNALIKE
/// (<c>RenderingLibrary.Graphics.TextRenderingPositionMode</c>) and Raylib
/// (<c>Gum.Renderables.TextRenderingPositionMode</c>) enum values and default.
/// </summary>
public enum TextRenderingPositionMode
{
    /// <summary>The draw origin is rounded to the nearest whole pixel before painting.</summary>
    SnapToPixel,

    /// <summary>The draw origin is used exactly as computed, including any fractional offset.</summary>
    FreeFloating,
}

#endregion

public class Text : IRenderableIpso, IVisible, IFormsText, ICloneable
{
    /// <summary>
    /// Registry of simple per-letter callbacks for the <c>[Custom=Name]</c> BBCode tag, keyed by name.
    /// Mirrors <c>RenderingLibrary.Graphics.Text.Customizations</c> on the MonoGame-family
    /// runtime, and <c>Gum.Renderables.Text.Customizations</c> on Raylib -- each backend keeps its
    /// own registry (issue #3692), so a callback must be registered per platform the app targets.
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

    #region Fields/Properties

    [Obsolete("Use GlobalTextScale instead")]
    public static decimal ScreenDensity
    {
        get => GlobalTextScale;
        set => GlobalTextScale = value;
    }

    /// <summary>
    /// Global font scale, used to increase font size according to user settings, such as 
    /// font scale at the OS level.
    /// </summary>
    public static decimal GlobalTextScale
    {
        get => (decimal)GraphicalUiElement.GlobalFontScale;
        set => GraphicalUiElement.GlobalFontScale = (float)value;
    }

    public bool IsRenderTarget => false;

    /// <summary>
    /// The concrete font object currently active on this text -- whatever <see cref="FontName"/>/
    /// <see cref="FontSize"/> resolved to, or an explicitly assigned override. Same concept as
    /// XNALIKE's <c>BitmapFont</c> and Raylib's <c>Typeface</c>, typed to Skia's own font
    /// representation. When set, <see cref="EffectiveFontFamily"/> resolves to a
    /// <see cref="Content.Fonts.GumFontMapper"/>-registered key for this instance instead of
    /// <see cref="FontName"/>, bypassing family-name-based lookup entirely.
    /// </summary>
    public SKTypeface? Typeface
    {
        get => _typeface;
        set
        {
            if (_typeface != value)
            {
                _typeface = value;
                _cachedTextBlock = null;
            }
        }
    }

    /// <summary>
    /// The family-name key actually fed to RichTextKit's <see cref="Style.FontFamily"/>: a
    /// <see cref="Content.Fonts.GumFontMapper"/>-registered key for <see cref="Typeface"/> when
    /// set, otherwise <see cref="FontName"/> unchanged.
    /// </summary>
    private string? EffectiveFontFamily =>
        _typeface != null ? Content.Fonts.GumFontMapper.RegisterTypeface(_typeface) : FontName;

    public string FontName
    {
        get => _fontName; 
        set
        {
            if (_fontName != value)
            {
                _fontName = value;
                _cachedTextBlock = null;
            }

        }
    }
    public float FontSize
    {
        get => _fontSize;
        set
        {
            if (_fontSize != value)
            {
                _fontSize = value;
                _cachedTextBlock = null;
            }
        }
    }
    public float FontScale
    {
        get => _fontScale; 
        set
        {
            if (_fontScale != value)
            {
                _fontScale = value;
                _cachedTextBlock = null;
            }
        }
    }

    public float BoldWeight
    {
        get => _boldWeight; 
        set
        {
            if (_boldWeight != value)
            {
                _boldWeight = value;
                _cachedTextBlock = null;
            }
        }
    }
    // I don't know if this should be a skia, XamForms, or XNA color...
    public SKColor Color
    {
        get => _color;
        set
        {
            if (_color != value)
            {
                _color = value;
                OnColorsChanged();
            }
        }
    }

    public int Blue
    {
        get => Color.Blue;
        set
        {
            this.Color = new SKColor(this.Color.Red, this.Color.Green, (byte)value, this.Color.Alpha);
        }
    }

    public int Green
    {
        get => Color.Green;
        set
        {
            this.Color = new SKColor(this.Color.Red, (byte)value, this.Color.Blue, this.Color.Alpha);
        }
    }

    public int Red
    {
        get => Color.Red;
        set
        {
            this.Color = new SKColor((byte)value, this.Color.Green, this.Color.Blue, this.Color.Alpha);
        }
    }

    public int Alpha
    {
        get => Color.Alpha;
        set
        {
            this.Color = new SKColor(this.Color.Red, this.Color.Green, this.Color.Blue, (byte)value);

        }
    }

    [Obsolete("Use MaxNumberOfLines instead")]
    public int? MaximumNumberOfLines => MaxNumberOfLines;

    public int? MaxNumberOfLines
    {
        get => _maximumNumberOfLines; set
        {
            if (_maximumNumberOfLines != value)
            {
                _maximumNumberOfLines = value;
                _cachedTextBlock = null;
            }
        }
    }

    /// <summary>
    /// When <c>true</c>, an overflowing last line ends with an ellipsis ("...") once the text is
    /// truncated (by <see cref="MaxNumberOfLines"/> or by <see cref="TextOverflowVerticalMode"/>
    /// clipping to <see cref="Height"/>). Honored through RichTextKit's
    /// <c>TextBlock.EllipsisEnabled</c> in <see cref="GetTextBlock(string, float?, bool)"/> (issue #3677). Set on the
    /// MonoGame/Raylib backends via <c>TextOverflowHorizontalMode.EllipsisLetter</c>.
    /// </summary>
    public bool IsTruncatingWithEllipsisOnLastLine
    {
        get => _isTruncatingWithEllipsisOnLastLine;
        set
        {
            if (_isTruncatingWithEllipsisOnLastLine != value)
            {
                _isTruncatingWithEllipsisOnLastLine = value;
                _cachedTextBlock = null;
            }
        }
    }

    /// <inheritdoc/>
    public bool IsHeightDependentOnLines { get; set; }

    /// <inheritdoc/>
    /// <remarks>The cached block is keyed on <see cref="LineWrapWidth"/>, so a change lays the lines out again.</remarks>
    public float? WrapWidthOverride { get; set; }

    // The width the TextBlock wraps at, or null for no wrapping.
    private float? LineWrapWidth => ((IWrappedText)this).GetLineWrapWidth();

    /// <summary>
    /// The maximum number of characters to display visually. Characters beyond this count
    /// are hidden but remain in <see cref="RawText"/>. Intended for typewriter-style reveal
    /// effects (e.g. <c>DialogBox</c>).
    /// </summary>
    /// <remarks>
    /// This is a paint-only effect (issue #3678): <see cref="Render"/> paints a throwaway
    /// <c>TextBlock</c> built from <see cref="GetVisibleWrappedText"/> (the wrapped lines truncated
    /// to this budget), while the cached block that drives <see cref="WrappedText"/>, measurement and
    /// caret math stays built from the full <see cref="RawText"/>. It therefore intentionally does
    /// NOT invalidate <c>_cachedTextBlock</c> -- mirroring how the other render-time effects
    /// (drop shadow, blend) keep out of the layout cache. Matches the per-line reveal the
    /// MonoGame/Raylib/Sokol backends perform.
    /// </remarks>
    public int? MaxLettersToShow { get; set; }

    /// <inheritdoc/>
    /// <remarks>RawText holds the markup here, so this counts the tag-stripped layout text.</remarks>
    public int DisplayedLetterCount => _layoutText?.Length ?? 0;

    /// <inheritdoc/>
    /// <remarks>
    /// A text with a size or font run takes each line's top from the laid-out block, where such a run makes its line
    /// taller (lines past the block step by the plain line height). Any other text steps by the plain line height.
    /// </remarks>
    public float GetDrawnLineTop(int lineIndex)
    {
        float plainStep = LineHeightInPixels * ((IWrappedText)this).WordWrapFontScale * LineHeightMultiplier;
        if (!_hasHeightRun)
        {
            return lineIndex * plainStep;
        }

        var lines = GetCachedTextBlock().Lines;
        if (lines.Count == 0)
        {
            return lineIndex * plainStep;
        }
        if (lineIndex < lines.Count)
        {
            return lines[lineIndex].YCoord - lines[0].YCoord;
        }
        var last = lines[lines.Count - 1];
        return last.YCoord + last.Height - lines[0].YCoord + (lineIndex - lines.Count) * plainStep;
    }

    /// <summary>
    /// The wrapped lines actually revealed given <see cref="MaxLettersToShow"/>: <see cref="WrappedText"/>
    /// with each line truncated to the remaining letter budget so a typewriter reveal pauses mid-line
    /// rather than popping line-by-line (matching the MonoGame/Raylib/Sokol backends). Returns
    /// <see cref="WrappedText"/> unchanged when <see cref="MaxLettersToShow"/> is null, and an empty
    /// list when it is zero. Used by <see cref="Render"/> to build the painted block.
    /// </summary>
    public List<string> GetVisibleWrappedText()
    {
        List<string> fullWrapped = WrappedText;
        if (MaxLettersToShow == null)
        {
            return fullWrapped;
        }

        var lengths = new List<int>();
        FillVisibleLineLengths(lengths);
        var revealed = new List<string>(lengths.Count);
        for (int i = 0; i < lengths.Count; i++)
        {
            string line = fullWrapped[i];
            revealed.Add(lengths[i] == line.Length ? line : line.Substring(0, lengths[i]));
        }

        return revealed;
    }

    /// <summary>
    /// How many chars of each wrapped line <see cref="MaxLettersToShow"/> reveals, one entry per revealed line, so the
    /// reveal can slice the styled runs without building the truncated lines (<see cref="GetVisibleWrappedText"/>
    /// builds them from the same lengths).
    /// </summary>
    private void FillVisibleLineLengths(List<int> lengths)
    {
        lengths.Clear();
        List<string> fullWrapped = WrappedText;
        if (MaxLettersToShow == null)
        {
            foreach (string wrappedLine in fullWrapped)
            {
                lengths.Add(wrappedLine.Length);
            }
            return;
        }

        int remaining = MaxLettersToShow.Value;
        foreach (var line in fullWrapped)
        {
            if (remaining <= 0)
            {
                break;
            }

            if (line.Length <= remaining)
            {
                lengths.Add(line.Length);
                remaining -= line.Length;
            }
            else
            {
                // Never stop between the halves of a surrogate pair.
                if (CodePointLength(line, remaining - 1) == 2)
                {
                    remaining++;
                }
                lengths.Add(remaining);
                remaining = 0;
            }
        }
    }

    /// <inheritdoc/>
    /// <remarks>
    /// SkiaGum's own wrapping is performed by Topten.RichTextKit's <see cref="TextBlock"/>
    /// (see <see cref="GetTextBlock(string, float?, bool)"/>), not by the shared <see cref="IWrappedTextExtensions.UpdateLines"/>
    /// word-wrap algorithm the MonoGame/Raylib backends use, so this value has no effect on
    /// SkiaGum's own layout. RichTextKit performs Unicode (UAX#14) line breaking, which does
    /// break within an overlong word when no earlier break opportunity fits the wrap width, so
    /// <c>true</c> matches its actual behavior (as well as MonoGame/Raylib's default).
    /// </remarks>
    bool IWrappedText.IsMidWordLineBreakEnabled => true;

    /// <summary>
    /// The current wrapped lines after layout, reconstructed from the cached
    /// <see cref="TextBlock"/>'s line ranges so each entry (including any trailing
    /// spaces RichTextKit's layout preserves) lines up with <see cref="RawText"/>
    /// the same way <c>WrappedText[i].Length</c> summed across lines does for the
    /// MonoGame/Raylib backends -- <c>TextBoxBase</c> relies on that for caret-index math.
    /// Like those backends this is one list, refilled in place when the layout changes.
    /// </summary>
    public List<string> WrappedText
    {
        get
        {
            var textBlock = GetCachedTextBlock();
            if (!ReferenceEquals(textBlock, _wrappedTextSourceBlock))
            {
                _wrappedTextSourceBlock = textBlock;
                FillWrappedTextList(textBlock, _cachedWrappedTextList);
            }
            return _cachedWrappedTextList;
        }
    }

    private void FillWrappedTextList(TextBlock textBlock, List<string> lines)
    {
        lines.Clear();
        // The TextBlock is built from the tag-stripped, CRLF-normalized layout text when the RawText
        // carries BBCode markup (issue #3679); for plain text _layoutText is mRawText verbatim. Either
        // way RichTextKit's TextLine.Start/Length are code-point indices into that exact string, so
        // index into it rather than mRawText (which still holds the markup).
        var source = _layoutText;
        if (string.IsNullOrEmpty(source))
        {
            return;
        }

        // Start/Length count code points, so a surrogate pair (an emoji) is one unit there but two
        // chars in the string (#7086). Walk the string once, advancing in step with the lines.
        int utf16Position = 0;
        int codePointPosition = 0;
        // Indexed, since a foreach over the IReadOnlyList boxes its enumerator.
        var textLines = textBlock.Lines;
        for (int i = 0; i < textLines.Count; i++)
        {
            var line = textLines[i];
            int start = AdvanceCodePoints(source, ref utf16Position, ref codePointPosition, line.Start);
            int end = AdvanceCodePoints(source, ref utf16Position, ref codePointPosition, line.Start + line.Length);
            if (start >= 0 && end >= 0)
            {
                lines.Add(source.Substring(start, end - start));
            }
        }
    }

    /// <summary>
    /// Moves a forward-only cursor over <paramref name="source"/> to <paramref name="targetCodePoint"/>
    /// and returns the matching UTF-16 index, or -1 when the string ends first (or the target is
    /// behind the cursor).
    /// </summary>
    private static int AdvanceCodePoints(string source, ref int utf16Position, ref int codePointPosition, int targetCodePoint)
    {
        if (targetCodePoint < codePointPosition)
        {
            return -1;
        }

        while (codePointPosition < targetCodePoint && utf16Position < source.Length)
        {
            utf16Position += CodePointLength(source, utf16Position);
            codePointPosition++;
        }

        return codePointPosition == targetCodePoint ? utf16Position : -1;
    }

    /// <summary>
    /// Returns the index of the character at the specified screen position -- the code-point offset
    /// into the same text stream <see cref="WrappedText"/> concatenates over, matching the "index within
    /// the WrappedText" contract of the MonoGame/Raylib backends'
    /// <c>TextExtensions.GetCharacterIndexAtPosition</c> (issue #3708). Unlike those backends, which
    /// measure each character's advance in a loop (MonoGame via <c>BitmapFont</c>, Raylib via
    /// <c>MeasureString</c>) because they have no other way to hit-test, this uses RichTextKit's own
    /// <see cref="TextBlock.HitTest(float, float)"/> against the cached layout block -- it already
    /// accounts for alignment, per-run BBCode styling, and Unicode line breaking, so there is no reason
    /// to duplicate that math here.
    /// </summary>
    /// <param name="screenX">The screen x position, usually obtained by Cursor.XRespectingGumZoomAndBounds()</param>
    /// <param name="screenY">The screen y position, usually obtained by Cursor.YRespectingGumZoomAndBounds()</param>
    /// <returns>The index in the WrappedText</returns>
    public int GetCharacterIndexAtPosition(float screenX, float screenY) =>
        GetCharacterIndexAtPosition(screenX, screenY, TextHitMode.NearestCaretPosition);

    /// <inheritdoc cref="GetCharacterIndexAtPosition(float, float)"/>
    /// <param name="screenX">The screen x position, usually obtained by Cursor.XRespectingGumZoomAndBounds()</param>
    /// <param name="screenY">The screen y position, usually obtained by Cursor.YRespectingGumZoomAndBounds()</param>
    /// <param name="mode">Whether to return the character under the point (or -1) or the nearest caret position.</param>
    public int GetCharacterIndexAtPosition(float screenX, float screenY, TextHitMode mode)
    {
        bool isCaret = mode == TextHitMode.NearestCaretPosition;
        var textBlock = GetCachedTextBlock();

        if (textBlock.Lines.Count == 0)
        {
            return isCaret ? 0 : -1;
        }

        TextHitTesting.UnrotatePoint(this, ref screenX, ref screenY);

        // No LetterSpacing alignment offset here: RichTextKit's letter cells start where the moved-back glyphs are
        // drawn and end one spacing past their advance, so a cell's middle is where MonoGame splits a click.
        var absoluteX = this.GetAbsoluteX();
        var absoluteY = this.GetAbsoluteY() + GetVerticalAlignmentOffset(textBlock);

        var hitTestResult = textBlock.HitTest(screenX - absoluteX, screenY - absoluteY);

        int codePointIndex = isCaret ? hitTestResult.ClosestCodePointIndex : hitTestResult.OverCodePointIndex;
        if (codePointIndex < 0)
        {
            return -1;
        }

        // RichTextKit counts code points; WrappedText is indexed in UTF-16 chars (#7086).
        string layoutText = _layoutText ?? string.Empty;
        int utf16Position = 0;
        int codePointPosition = 0;
        int utf16Index = AdvanceCodePoints(layoutText, ref utf16Position, ref codePointPosition, codePointIndex);
        if (isCaret)
        {
            return utf16Index >= 0 ? utf16Index : codePointIndex;
        }

        return utf16Index >= 0 && utf16Index < layoutText.Length
            && TextHitTesting.IsCharacterDrawn(layoutText[utf16Index], utf16Index, MaxLettersToShow)
            ? utf16Index
            : -1;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Measured at the base font size (<see cref="FontSize"/> scaled only by
    /// <see cref="GlobalTextScale"/>), with <see cref="FontScale"/> factored out -- matching
    /// callers such as <c>TextBoxBase.GetIndex</c> which multiply the result by
    /// <see cref="FontScale"/> themselves.
    /// </remarks>
    public int LineHeightInPixels
    {
        get
        {
            // One probe per distinct font, kept with the font line metrics (#7863): the TextBox asks for this on
            // every caret and selection update, and it depends only on the font.
            return GetRawLineHeight(GetRawMeasurementFontKey(), FontSize);
        }
    }

    private bool _useFontSmoothing = true;
    /// <summary>
    /// Whether glyph edges are antialiased. False draws hard, aliased edges (pixel-art text), as an unsmoothed
    /// font does on MonoGame and raylib. Can be overridden per run with the <c>[UseFontSmoothing=false]</c> tag.
    /// </summary>
    public bool UseFontSmoothing
    {
        get => _useFontSmoothing;
        set
        {
            if (_useFontSmoothing != value)
            {
                _useFontSmoothing = value;
                _cachedTextBlock = null;
            }
        }
    }

    public bool IsItalic
    {
        get => _isItalic; set
        {
            if (_isItalic != value)
            {
                _isItalic = value;
                _cachedTextBlock = null;
            }
        }
    }

    /// <summary>
    /// The thickness, in pixels, of the outline drawn around the text. Zero (the default) draws no
    /// outline. Rendered through RichTextKit's halo (<see cref="Style.HaloWidth"/>, doubled -- see
    /// <see cref="BuildRunStyle"/>). Can be overridden per run with the <c>[OutlineThickness=N]</c>
    /// BBCode tag (issue #4037). Mirrors the OutlineThickness font property on the MonoGame/Raylib
    /// backends, which instead bake the outline into the generated bitmap font since they have no
    /// runtime font-drawing outline mechanism.
    /// </summary>
    public int OutlineThickness
    {
        get => _outlineThickness;
        set
        {
            if (_outlineThickness != value)
            {
                _outlineThickness = value;
                OnColorsChanged();
            }
        }
    }

    /// <summary>
    /// The color of the outline drawn when <see cref="OutlineThickness"/> is greater than zero.
    /// Defaults to black. This is SkiaGum-specific: the MonoGame/Raylib backends bake the outline
    /// into the font atlas and expose no runtime outline-color property, so there is no shared
    /// cross-backend concept to mirror.
    /// </summary>
    public SKColor OutlineColor
    {
        get => _outlineColor;
        set
        {
            if (_outlineColor != value)
            {
                _outlineColor = value;
                OnColorsChanged();
            }
        }
    }

    /// <summary>
    /// The default pixel-snap behavior applied to every <see cref="Text"/> instance that doesn't
    /// set <see cref="OverrideTextRenderingPositionMode"/>. Mirrors the XNALIKE/Raylib static
    /// default (<see cref="TextRenderingPositionMode.SnapToPixel"/>).
    /// </summary>
    public static TextRenderingPositionMode TextRenderingPositionMode = TextRenderingPositionMode.SnapToPixel;

    /// <summary>
    /// Per-instance override for <see cref="TextRenderingPositionMode"/>. When null (the default),
    /// this Text uses the static <see cref="TextRenderingPositionMode"/>; when set, it overrides the
    /// static default for this instance only. Mirrors the XNALIKE/Raylib Text renderables.
    /// </summary>
    public TextRenderingPositionMode? OverrideTextRenderingPositionMode;

    /// <summary>
    /// The position mode actually applied when drawing this Text: the per-instance
    /// <see cref="OverrideTextRenderingPositionMode"/> when set, otherwise the static
    /// <see cref="TextRenderingPositionMode"/>.
    /// </summary>
    internal TextRenderingPositionMode EffectiveTextRenderingPositionMode =>
        OverrideTextRenderingPositionMode ?? TextRenderingPositionMode;

    /// <summary>
    /// Rounds <paramref name="x"/>/<paramref name="y"/> to the nearest whole pixel (matching the
    /// away-from-zero rounding <see cref="MathFunctions.RoundToInt(float)"/> uses on XNALIKE/Raylib)
    /// when <see cref="EffectiveTextRenderingPositionMode"/> is <see cref="TextRenderingPositionMode.SnapToPixel"/>;
    /// otherwise returns them unchanged. Used by <see cref="Render"/> to snap the draw origin.
    /// Exposed internally for unit testing.
    /// </summary>
    /// <remarks>
    /// No Raylib-style TextPositionRoundingMode (Floor/Ceiling) knob here -- away-from-zero is
    /// hardcoded and no one has reported spacing jitter needing it. Raylib-only is fine (#3708).
    /// </remarks>
    internal (float X, float Y) GetSnappedOrigin(float x, float y) => GetSnappedOrigin(x, y, SKMatrix.Identity);

    /// <summary>
    /// Snaps in device pixels: the origin is mapped through <paramref name="canvasMatrix"/> (camera zoom, device
    /// density), rounded, and mapped back, so the text lands on the same pixel grid as every other renderable. Rounding
    /// the Gum-unit value instead moved text up to half a unit (a whole pixel at zoom 2) away from a nine-slice at the
    /// same position (#7101).
    /// </summary>
    internal (float X, float Y) GetSnappedOrigin(float x, float y, SKMatrix canvasMatrix)
    {
        if (EffectiveTextRenderingPositionMode != TextRenderingPositionMode.SnapToPixel)
        {
            return (x, y);
        }

        if (!canvasMatrix.TryInvert(out SKMatrix inverse))
        {
            return (MathFunctions.RoundToInt(x), MathFunctions.RoundToInt(y));
        }

        SKPoint device = canvasMatrix.MapPoint(x, y);
        SKPoint snapped = inverse.MapPoint(MathFunctions.RoundToInt(device.X), MathFunctions.RoundToInt(device.Y));
        return (snapped.X, snapped.Y);
    }

    #region Dropshadow

    // Standalone (non-BBCode) drop shadow for Skia text (issue #3674). Mirrors the drop-shadow
    // vocabulary RenderableShapeBase exposes for Skia shapes so text and shapes share one API.
    // The shadow is a canvas/ImageFilter effect applied in Render (see GetRenderPaint) rather
    // than a RichTextKit Style property, so the setters intentionally do NOT invalidate
    // _cachedTextBlock -- the cached TextBlock carries no shadow state and Render reads these
    // values live each frame.

    private bool _hasDropshadow;

    /// <summary>
    /// When <c>true</c>, a drop shadow is rendered behind the text using
    /// <see cref="SKImageFilter.CreateDropShadow(float, float, float, float, SKColor)"/>. Mirrors the Skia shape drop-shadow property set.
    /// </summary>
    public bool HasDropshadow
    {
        get => _hasDropshadow;
        set => _hasDropshadow = value;
    }

    private float _dropshadowOffsetX;

    /// <summary>Horizontal offset, in pixels, of the drop shadow from the text.</summary>
    public float DropshadowOffsetX
    {
        get => _dropshadowOffsetX;
        set => _dropshadowOffsetX = value;
    }

    private float _dropshadowOffsetY;

    /// <summary>Vertical offset, in pixels, of the drop shadow from the text.</summary>
    public float DropshadowOffsetY
    {
        get => _dropshadowOffsetY;
        set => _dropshadowOffsetY = value;
    }

    private float _dropshadowBlurX;

    /// <summary>
    /// Horizontal blur amount of the drop shadow. Divided by 3 before being passed to Skia's
    /// sigma-based blur, matching the convention <see cref="RenderableShapeBase"/> uses for shapes.
    /// </summary>
    public float DropshadowBlurX
    {
        get => _dropshadowBlurX;
        set => _dropshadowBlurX = value;
    }

    private float _dropshadowBlurY;

    /// <inheritdoc cref="DropshadowBlurX"/>
    public float DropshadowBlurY
    {
        get => _dropshadowBlurY;
        set => _dropshadowBlurY = value;
    }

    private SKColor _dropshadowColor;

    /// <summary>The color of the drop shadow.</summary>
    public SKColor DropshadowColor
    {
        get => _dropshadowColor;
        set => _dropshadowColor = value;
    }

    public int DropshadowAlpha
    {
        get => DropshadowColor.Alpha;
        set => DropshadowColor = new SKColor(DropshadowColor.Red, DropshadowColor.Green, DropshadowColor.Blue, (byte)value);
    }

    public int DropshadowBlue
    {
        get => DropshadowColor.Blue;
        set => DropshadowColor = new SKColor(DropshadowColor.Red, DropshadowColor.Green, (byte)value, DropshadowColor.Alpha);
    }

    public int DropshadowGreen
    {
        get => DropshadowColor.Green;
        set => DropshadowColor = new SKColor(DropshadowColor.Red, (byte)value, DropshadowColor.Blue, DropshadowColor.Alpha);
    }

    public int DropshadowRed
    {
        get => DropshadowColor.Red;
        set => DropshadowColor = new SKColor((byte)value, DropshadowColor.Green, DropshadowColor.Blue, DropshadowColor.Alpha);
    }

    #endregion

    /// <summary>
    /// The Gum blend mode applied when compositing this text. When null, the SkiaSharp default
    /// (SrcOver / standard alpha blending) is used. Mirrors <see cref="RenderableShapeBase.Blend"/>
    /// and the MonoGame/Raylib Text's Blend surface. Applied as an <see cref="SKPaint.BlendMode"/>
    /// (or, for <c>ReplaceAlpha</c>, a custom blender) in <see cref="Render"/> (see
    /// <see cref="GetRenderPaint"/>), limited to the text's bounds. See
    /// <see cref="BlendToSkBlendModeExtensions"/>. Like the
    /// drop-shadow setters, this is a live render-time effect and intentionally does not invalidate
    /// the cached <see cref="TextBlock"/>.
    /// </summary>
    public Gum.RenderingLibrary.Blend? Blend { get; set; } = Gum.RenderingLibrary.Blend.Normal;

    // Normal is SrcOver, the canvas default, so it needs no layer or paint; only another blend does.

    private bool HasActiveBlend => Blend.HasValue && Blend.Value != Gum.RenderingLibrary.Blend.Normal;

    Vector2 Position;
    IRenderableIpso? mParent;

    /// <summary>
    /// The original BBCode / markup string assigned to <see cref="RawText"/> when it contained inline
    /// styling tags, or null when the assigned text was plain. Mirrors the MonoGame/Raylib Text's
    /// property so shared code can re-parse markup after a font change. Unlike those backends (which
    /// strip the tags out of <see cref="RawText"/>), SkiaGum keeps the markup in <see cref="RawText"/>
    /// and strips it lazily when building the RichTextKit <c>TextBlock</c> (issue #3679).
    /// </summary>
    public string? StoredMarkupText => _hasMarkup ? mRawText : null;

    /// <summary>
    /// Whether <see cref="RawText"/> is parsed as BBCode. True by default; changing it re-parses at once. Set it
    /// through <c>TextRuntime.IsBbCodeEnabled</c> (or <c>SetProperty("IsBbCodeEnabled", ...)</c>), which also lays
    /// the element out again (#8329).
    /// </summary>
    internal bool IsBbCodeEnabled
    {
        get => _isBbCodeEnabled;
        set
        {
            if (_isBbCodeEnabled != value)
            {
                _isBbCodeEnabled = value;
                ParseMarkup();
                _cachedTextBlock = null;
            }
        }
    }
    bool _isBbCodeEnabled = true;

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

    ObservableCollectionNoReset<IRenderableIpso> mChildren;
    public ObservableCollection<IRenderableIpso> Children
    {
        get { return mChildren; }
    }

    public float X
    {
        get { return Position.X; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "X");
            Position.X = value;
        }
    }

    public float Y
    {
        get { return Position.Y; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Y");
            Position.Y = value;
        }
    }

    public float Z
    {
        get;
        set;
    }

    float? _widthValue;
    public float? Width
    {
        get { return _widthValue; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Width");
            _widthValue = value;
        }
    }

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

    public float EffectiveWidth
    {
        get
        {
            return Width ?? 0;
        }
    }

    float _heightValue;
    public float Height
    {
        get { return _heightValue; }
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, "Height");
            _heightValue = value;
        }
    }

    /// <inheritdoc/>
    /// <remarks>The text block is laid out at <see cref="FontScale"/>, so its descent is divided back out.</remarks>
    public float DescenderHeight
    {
        get
        {
            float toReturn = 0;
            var textBlock = GetCachedTextBlock();
            if (textBlock.Lines.Count > 0)
            {
                toReturn = textBlock.Lines[textBlock.Lines.Count - 1].MaxDescent;
            }
            if (FontScale > 0)
            {
                toReturn /= FontScale;
            }
            return toReturn;
        }
    }

    public bool Wrap => false;

    public HorizontalAlignment HorizontalAlignment
    {
        get => _horizontalAlignment;
        set
        {
            if (_horizontalAlignment != value)
            {
                _horizontalAlignment = value;
                _cachedTextBlock = null;
            }
        }
    }

    // todo - currently this does nothing except satisfy the Gum text object interface
    public VerticalAlignment VerticalAlignment
    {
        get; set;
    }

    public string? Name
    {
        get;
        set;
    }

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

    string? mRawText;
    public string? RawText
    {
        get
        {
            return mRawText;
        }
        set
        {
            if (mRawText != value)
            {
                mRawText = value;
                ParseMarkup();
                _cachedTextBlock = null;

                //UpdateWrappedText();

                //UpdatePreRenderDimensions();
            }
        }
    }

    public ColorOperation ColorOperation { get; set; } = ColorOperation.Modulate;

    public object? Tag { get; set; }

    /// <summary>The TextRuntime wrapping this Text, used to resolve a <c>[State=Name]</c> tag (#8176). Null for a bare Text, where such a tag is a no-op.</summary>
    internal GraphicalUiElement? Owner { get; set; }

    private Gum.DataTypes.Variables.StateSave? FindState(string name) =>
        Owner != null && Owner.TryGetStateByName(name, out Gum.DataTypes.Variables.StateSave? state) ? state : null;

    public bool FlipHorizontal
    {
        get;
        set;
    }

    public bool FlipVertical
    {
        get;
        set;
    }

    public float LineHeightMultiplier
    {
        get => _lineHeightMultiplier;
        set
        {
            if (_lineHeightMultiplier != value)
            {
                _lineHeightMultiplier = value;
                _cachedTextBlock = null;
            }
        }
    }

    float _letterSpacing;
    /// <summary>
    /// Pixels added between each pair of adjacent letters on a line, before <see cref="FontScale"/>. Negative
    /// values tighten the text. Nothing is added after a line's last letter, so the measured width is the drawn
    /// width, as on MonoGame and raylib (#8587).
    /// </summary>
    public float LetterSpacing
    {
        get => _letterSpacing;
        set
        {
            global::RenderingLibrary.Graphics.NonFiniteCheck.ThrowIfNotFinite(value, nameof(LetterSpacing));
            if (_letterSpacing != value)
            {
                _letterSpacing = value;
                _cachedTextBlock = null;
            }
        }
    }

    public float WrappedTextHeight
    {
        get
        {
            var textBlock = GetCachedTextBlock();
            return GetMeasuredHeight(textBlock);
        }
    }

    /// <summary>
    /// <paramref name="textBlock"/>'s measured height plus the empty line after a trailing newline, which
    /// RichTextKit drops but MonoGame and Raylib count (#6459). That line is one plain line at the base size and
    /// <see cref="LineHeightMultiplier"/>.
    /// </summary>
    private float GetMeasuredHeight(TextBlock textBlock)
    {
        var height = textBlock.MeasuredHeight;
        if (_layoutText != null && _layoutText.Length > 0 && _layoutText[_layoutText.Length - 1] == '\n')
        {
            var emptyLine = new TextBlock();
            emptyLine.AddText("x", GetStyle());
            if (emptyLine.Lines.Count > 0)
            {
                height += emptyLine.Lines[0].Height;
            }
        }

        return height;
    }

    public float WrappedTextWidth
    {
        get
        {
            var textBlock = GetCachedTextBlock();
            return WithoutTrailingLetterSpacing(textBlock.MeasuredWidth, textBlock.Length > 0, ScaledLetterSpacing);
        }
    }

    /// <summary>
    /// <see cref="LetterSpacing"/> in the pixels RichTextKit lays this Text out in: stretched by
    /// <see cref="FontScale"/> and <see cref="GlobalTextScale"/> like the glyphs.
    /// </summary>
    private float ScaledLetterSpacing => _letterSpacing * FontScale * (float)GlobalTextScale;

    // RichTextKit measures a line with spacing after its last letter; Gum's width ends at the last letter.
    private static float WithoutTrailingLetterSpacing(float measuredWidth, bool hasText, float spacing) =>
        hasText && spacing != 0 ? System.Math.Max(0, measuredWidth - spacing) : measuredWidth;

    /// <summary>
    /// How far RichTextKit's alignment puts the letters right of where MonoGame puts them. It aligns a line's
    /// width including the trailing spacing, then moves centered letters right by half a spacing and right-aligned
    /// letters by a whole one; with <see cref="LetterSpacing"/> added to the wrap width as well, centered letters
    /// end up half a spacing right and right-aligned ones a whole spacing right of Gum's position. The drawn and
    /// hit-tested origin is moved back by this.
    /// </summary>
    private float GetLetterSpacingAlignmentOffset() => HorizontalAlignment switch
    {
        HorizontalAlignment.Center => ScaledLetterSpacing / 2,
        HorizontalAlignment.Right => ScaledLetterSpacing,
        _ => 0,
    };

    /// <summary>
    /// How far RichTextKit's alignment puts the letters right of where MonoGame puts them, letter spacing included
    /// (see <see cref="GetLetterSpacingAlignmentOffset"/>). A block laid out at a <see cref="WrapWidthOverride"/>
    /// aligns its lines in that width (or in its own width when unbounded) rather than in the box, so it is moved
    /// to align them in the box, as MonoGame and raylib do and as a line wider than an Absolute box already is (#8993).
    /// </summary>
    private float GetAlignmentOffset(TextBlock textBlock)
    {
        float offset = GetLetterSpacingAlignmentOffset();
        if (WrapWidthOverride != null && HorizontalAlignment != HorizontalAlignment.Left)
        {
            float alignedWidth = LineWrapWidth
                ?? WithoutTrailingLetterSpacing(textBlock.MeasuredWidth, textBlock.Length > 0, ScaledLetterSpacing);
            float fraction = HorizontalAlignment == HorizontalAlignment.Center ? 0.5f : 1;
            offset += (alignedWidth - EffectiveWidth) * fraction;
        }
        return offset;
    }

    // do nothing, this doesn't render to a local render target
    public void SetNeedsRefreshToTrue() { }

    // This could cache the prerendered for speed, but we currently don't do that...
    public void UpdatePreRenderDimensions() { }

    /// <summary>
    /// Controls what happens when the text is taller than <see cref="Height"/>.
    /// <see cref="TextOverflowVerticalMode.TruncateLine"/> caps the RichTextKit
    /// <c>TextBlock</c> to <see cref="Height"/> (dropping lines that would spill past the
    /// bottom); <see cref="TextOverflowVerticalMode.SpillOver"/> (the default) renders
    /// unbounded. Honored in <see cref="GetTextBlock(string, float?, bool)"/> via <c>TextBlock.MaxHeight</c> (issue #3677).
    /// </summary>
    public TextOverflowVerticalMode TextOverflowVerticalMode
    {
        get => _textOverflowVerticalMode;
        set
        {
            if (_textOverflowVerticalMode != value)
            {
                _textOverflowVerticalMode = value;
                _cachedTextBlock = null;
            }
        }
    }

    #endregion

    public Text()
    {
        FontScale = 1;
        Width = 32;
        Height = 32;

        this.Visible = true;
        // White matches the MonoGame (RenderingLibrary.Graphics.Text) and raylib (Renderables.Text)
        // renderable defaults; SkiaGum previously drifted to black, so a code-only `new TextRuntime()`
        // rendered black text on Skia but white everywhere else.
        Color = SKColors.White;
        OutlineColor = SKColors.Black;
        mChildren = new ();
    }

    /// <summary>
    /// Overload provided for API uniformity with the MonoGame/Raylib Text renderable,
    /// which requires a <see cref="SystemManagers"/> at construction time. SkiaGum does
    /// not need the managers at construction — they are passed to <see cref="Render"/>
    /// instead — so the parameter is ignored. This overload exists so that shared
    /// runtime/wrapper code can target all three backends with the same call shape.
    /// </summary>
    public Text(SystemManagers managers) : this() { }

    public void Render(ISystemManagers managers)
    {
        // A faded Container ancestor (ContainerAlpha) fades the text as a whole: its fill, halo, shadow and inline
        // colors draw into a layer composited at that alpha. The layer cannot join the deferred batches, so they
        // flush first and this text draws on its own.
        float containerAlpha = ContainerAlpha.Current;
        if (containerAlpha < 1 && Visible)
        {
            SystemManagers systemManagers = (SystemManagers)managers;
            systemManagers.ActiveSpriteBatch?.Flush();
            systemManagers.ActiveNineSliceBatch?.Flush();
            systemManagers.ActiveTextBatch?.Flush();
            SKPaint fadePaint = _fadeLayerPaint ??= new SKPaint();
            fadePaint.Color = SKColors.White.WithAlpha((byte)ContainerAlpha.Apply(255));
            // The SVG canvas drops what a layer holds.
            SvgRecorder? svg = systemManagers.SvgRecorderFor(systemManagers.Canvas);
            if (svg != null)
            {
                svg.BeginGroup(SvgTint.None, fadePaint.Color.Alpha, isAdditive: false);
            }
            else
            {
                systemManagers.Canvas.SaveLayer(fadePaint);
            }
            ContainerAlpha.Current = 1;
            _drawsInFadeLayer = true;
            try
            {
                RenderUnfaded(managers);
            }
            finally
            {
                _drawsInFadeLayer = false;
                ContainerAlpha.Current = containerAlpha;
                if (svg != null)
                {
                    svg.EndGroup();
                }
                else
                {
                    systemManagers.Canvas.Restore();
                }
            }
            return;
        }
        RenderUnfaded(managers);
    }

    SKPaint? _fadeLayerPaint;
    bool _drawsInFadeLayer;

    private void RenderUnfaded(ISystemManagers managers)
    {
        var canvas = ((SystemManagers)managers).Canvas;
        var statistics = ((SystemManagers)managers).RenderStatisticsIfInitialized;

        if (Visible)
        {
            RefreshCustomLetters();
            var textBlock = GetCachedTextBlock();

            float absoluteRotation = this.GetAbsoluteRotation();
            SKMatrix canvasMatrix = canvas.TotalMatrix;
            // Unrotated text under a scale-and-translate canvas (the usual case) snaps and positions with plain
            // arithmetic and one Translate, instead of inverting the canvas matrix and concatenating three
            // matrices (about 0.0003 ms per draw). It snaps to the same device pixel (the unrounded floats can differ slightly).
            bool isSimple = absoluteRotation == 0
                && canvasMatrix.SkewX == 0 && canvasMatrix.SkewY == 0 && canvasMatrix.Persp0 == 0 && canvasMatrix.Persp1 == 0
                && canvasMatrix.Persp2 == 1 && canvasMatrix.ScaleX != 0 && canvasMatrix.ScaleY != 0;

            float absoluteX;
            float absoluteY;
            SKMatrix result = default;
            if (isSimple)
            {
                absoluteX = this.GetAbsoluteX() - GetAlignmentOffset(textBlock);
                absoluteY = this.GetAbsoluteY() + GetVerticalAlignmentOffset(textBlock);
                if (EffectiveTextRenderingPositionMode == TextRenderingPositionMode.SnapToPixel)
                {
                    absoluteX = (MathFunctions.RoundToInt(canvasMatrix.ScaleX * absoluteX + canvasMatrix.TransX) - canvasMatrix.TransX) / canvasMatrix.ScaleX;
                    absoluteY = (MathFunctions.RoundToInt(canvasMatrix.ScaleY * absoluteY + canvasMatrix.TransY) - canvasMatrix.TransY) / canvasMatrix.ScaleY;
                }
            }
            else
            {
                // Gum uses counterclockwise rotation, Skia uses clockwise, so invert. The absolute rotation
                // includes every parent's, as on MonoGame.
                SKMatrix rotationMatrix = SKMatrix.CreateRotationDegrees(-absoluteRotation);
                // The text turns about its top-left, so the vertical alignment offset turns with it, as on
                // MonoGame and Raylib. Horizontal alignment is already inside the block's own layout.
                SKPoint verticalOffset = rotationMatrix.MapVector(-GetAlignmentOffset(textBlock), GetVerticalAlignmentOffset(textBlock));
                absoluteX = this.GetAbsoluteX() + verticalOffset.X;
                absoluteY = this.GetAbsoluteY() + verticalOffset.Y;
                (absoluteX, absoluteY) = GetSnappedOrigin(absoluteX, absoluteY, canvasMatrix);

                SKMatrix translateMatrix = SKMatrix.CreateTranslation(absoluteX, absoluteY);
                // Continue to apply the previous matrix in case there is scaling for device density.
                result = rotationMatrix;
                SKMatrix.Concat(ref result, translateMatrix, result);
                SKMatrix.Concat(ref result, canvasMatrix, result);
            }

            // MaxLettersToShow (issue #3678): the paint block reveals only the first N letters, but
            // the alignment above was computed from the full block so the revealed letters stay in
            // their final positions (typewriter reveal). Null MaxLettersToShow returns the full block.
            var paintBlock = GetPaintTextBlock(textBlock);
            _blobCache.BeginFrame(paintBlock, _effectLetters, ReferenceEquals(paintBlock, _revealBlock) ? _revealLineShifts : null);
            _blobCache.SvgRecorder = ((SystemManagers)managers).SvgRecorderFor(canvas);

            // Drop shadow and Blend are canvas effects (not RichTextKit Style properties): paint the
            // text into an offscreen layer whose paint carries the ImageFilter (shadow) and/or
            // BlendMode (blend) so both compose when the layer is composited back on Restore. Same
            // primitive/blur convention as the Skia shapes.
            SKPaint? renderPaint = GetCachedRenderPaint();

            // The Renderer's walk has already clipped to this clipper when it is the one the walk applied last. A
            // GumBatch.Draw(text) never walks the text's ancestors and a render-target bake draws into an offscreen
            // canvas with no clip from above the target, so the text clips itself there. Re-applying a rotated
            // clipper's antialiased clip would darken its edge (#8151).
            var clipper = this.GetEffectiveClipper();
            bool isClipOnCanvas = clipper == null
                || ReferenceEquals(clipper, ((SystemManagers)managers).ClipAppliedByWalk);

            // While NineSlices wait in the renderer's vertex batch, text that draws its cached blobs goes after the
            // batch instead of flushing it (#8153); the batch keeps later NineSlices that overlap it out of the batch.
            // Any other text flushes the batch first.
            RenderingLibrary.Graphics.NineSliceVertexBatch? vertexBatch = ((SystemManagers)managers).ActiveNineSliceBatch;
            if (vertexBatch != null && vertexBatch.HasPending)
            {
                if (isSimple && isClipOnCanvas && renderPaint == null
                    && _blobCache.TryGetDrawnBounds(paintBlock, out SKRect drawnBounds)
                    && vertexBatch.TryDefer(canvas, this, absoluteX, absoluteY, canvasMatrix,
                        GetDeviceBounds(drawnBounds, absoluteX, absoluteY, canvasMatrix)))
                {
                    // The batch counts the draw when it draws the text.
                    return;
                }
                vertexBatch.Flush();
            }

            // Plain text joins the renderer's text batch, which draws consecutive plain texts as one merged blob
            // (#8156). Any other text flushes the batch first.
            RenderingLibrary.Graphics.TextBlobBatch? textBatch = ((SystemManagers)managers).ActiveTextBatch;
            if (textBatch != null && !_drawsInFadeLayer)
            {
                if (isSimple && isClipOnCanvas && renderPaint == null
                    && _blobCache.TryAddTo(textBatch, canvas, paintBlock, absoluteX, absoluteY, canvasMatrix))
                {
                    return;
                }
                textBatch.Flush();
            }

            // Unrotated text with nothing left to clip draws its cached blobs at its offset, with no
            // Save/Translate/Restore (#8148).
            if (isSimple && isClipOnCanvas && renderPaint == null
                && _blobCache.TryPaintAt(canvas, paintBlock, absoluteX, absoluteY))
            {
                statistics?.RecordDrawCall();
                return;
            }

            canvas.Save();

            // set the clip rect *after* save so it gets undone and restored
            if (!isClipOnCanvas)
            {
                canvas.ClipTo(clipper!);
            }

            if (isSimple)
            {
                canvas.Translate(absoluteX, absoluteY);
            }
            else
            {
                canvas.SetMatrix(result);
            }
            if (renderPaint != null && _blobCache.SvgRecorder is { } svg)
            {
                // The SVG canvas drops what a layer holds. A group stands in for it; blends other than Additive draw as Normal.
                SvgShadow shadow = new SvgShadow(DropshadowOffsetX, DropshadowOffsetY,
                    global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurX),
                    global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurY), DropshadowColor);
                svg.BeginShadowGroup(HasDropshadow ? shadow : null, Blend == Gum.RenderingLibrary.Blend.Additive);
                PaintTextBlockCached(canvas, paintBlock);
                svg.EndGroup();
            }
            else if (renderPaint != null && HasDropshadow && CanDrawShadowAsPaint)
            {
                if (HasActiveBlend)
                {
                    // The blend applies to shadow and text together, so they still compose in a layer; the layer
                    // carries only the blend (no blur filter), the shadow is the text drawn tinted and blurred.
                    canvas.Save();
                    canvas.ClipRect(GetBlendLayerBounds(paintBlock));
                    canvas.SaveLayer(GetBlendOnlyPaint());
                    DrawShadowPass(canvas, paintBlock);
                    PaintTextBlockCached(canvas, paintBlock);
                    canvas.Restore();
                    canvas.Restore();
                    statistics?.RecordDrawCall();
                }
                else
                {
                    // The text drawn once tinted and blurred (RichTextKit's ConfigurePaint), then once normally:
                    // two draws, no offscreen layer.
                    DrawShadowPass(canvas, paintBlock);
                    statistics?.RecordDrawCall();
                    PaintTextBlockCached(canvas, paintBlock);
                }
            }
            else if (renderPaint != null)
            {
                // A blend that writes alpha (ReplaceAlpha, MinAlpha, Replace) would otherwise act on the
                // whole clip, erasing everything the text does not cover. Clip to the text first.
                if (HasActiveBlend)
                {
                    canvas.Save();
                    canvas.ClipRect(GetBlendLayerBounds(paintBlock));
                }

                if (HasDropshadow)
                {
                    LayerShadowDrawCount++;
                }
                canvas.SaveLayer(renderPaint);
                PaintTextBlockCached(canvas, paintBlock);
                canvas.Restore();
                // Restoring the layer composites it onto the canvas, one more draw.
                statistics?.RecordDrawCall();
                if (HasActiveBlend)
                {
                    canvas.Restore();
                }
            }
            else
            {
                PaintTextBlockCached(canvas, paintBlock);
            }
            // The block's cached runs count as one draw.
            statistics?.RecordDrawCall();
            canvas.Restore();
        }
    }

    // Local drawn bounds placed at (x, y) and mapped through a scale-and-translate canvas matrix, plus a device pixel
    // for antialiasing.
    private static SKRect GetDeviceBounds(SKRect local, float x, float y, SKMatrix matrix)
    {
        float left = matrix.ScaleX * (local.Left + x) + matrix.TransX;
        float right = matrix.ScaleX * (local.Right + x) + matrix.TransX;
        float top = matrix.ScaleY * (local.Top + y) + matrix.TransY;
        float bottom = matrix.ScaleY * (local.Bottom + y) + matrix.TransY;
        return new SKRect(
            MathF.Min(left, right) - 1, MathF.Min(top, bottom) - 1,
            MathF.Max(left, right) + 1, MathF.Max(top, bottom) + 1);
    }

    /// <summary>
    /// Draws the cached blobs a deferred <see cref="Render"/> left with the renderer's NineSlice batch, at
    /// (<paramref name="x"/>, <paramref name="y"/>) under the canvas's current matrix. Called by the batch's flush.
    /// </summary>
    internal void DrawDeferredBlobs(SKCanvas canvas, float x, float y) => _blobCache.PaintRunsAt(canvas, x, y);

    /// <summary>
    /// Adds the cached blobs a deferred <see cref="Render"/> left with the renderer's NineSlice batch to
    /// <paramref name="textBatch"/>, to draw at (<paramref name="x"/>, <paramref name="y"/>) under
    /// <paramref name="matrix"/>. False, adding nothing, when the text is not plain. Called by the NineSlice batch's flush.
    /// </summary>
    internal bool TryAddDeferredBlobs(RenderingLibrary.Graphics.TextBlobBatch textBatch, SKCanvas canvas, float x, float y, SKMatrix matrix) =>
        _blobCache.Block != null && _blobCache.TryAddTo(textBatch, canvas, _blobCache.Block, x, y, matrix);

    /// <summary>
    /// The vertical shift applied to <c>GetAbsoluteY</c> before positioning <paramref name="textBlock"/>
    /// -- Center/Bottom shift the block within <see cref="Height"/> so it isn't pinned to the top. Shared by
    /// <see cref="Render"/> (positioning the painted block) and <see cref="GetCharacterIndexAtPosition(float, float)"/>
    /// (converting a screen click into the same block-local coordinate space), so the two never drift apart.
    /// </summary>
    internal float GetVerticalAlignmentOffset(TextBlock textBlock)
    {
        return VerticalAlignment == VerticalAlignment.Top
            ? 0
            : TextHitTesting.GetVerticalAlignmentOffset(VerticalAlignment, Height, GetMeasuredHeight(textBlock));
    }

    // No OverlapDirection over here either -- paintBlock.Paint below hands the whole shaped run to
    // RichTextKit in one call, no per-glyph z-order hook to plug into. Same story as raylib: getting
    // this would mean hand-rolling glyph painting ourselves, and nothing in Gum uses overlap
    // direction anyway. XNALIKE-only is fine, not adding it here.

    // No RenderBoundary either -- it's a debug outline used by the Gum tool's XNA-based editor views
    // (rulers, distance arrows), not a feature any game project needs. XNALIKE-only is fine, not
    // adding it here (#3708).

    public BlendState BlendState => BlendState.AlphaBlend;


    public bool ClipsChildren { get; set; }

    TextBlock? _cachedTextBlock;
    float? _lastEffectiveWidth;
    float? _lastEffectiveMaxHeight;
    decimal _lastScreenDensity;
    private bool _isTruncatingWithEllipsisOnLastLine;
    private TextOverflowVerticalMode _textOverflowVerticalMode;
    private string _fontName = "Arial";
    private float _fontSize = 18;
    private SKTypeface? _typeface;
    private float _fontScale;
    private float _boldWeight = 1;
    private SKColor _color;
    private int _outlineThickness;
    private SKColor _outlineColor;
    private bool _isItalic;
    private float _lineHeightMultiplier = 1;
    private HorizontalAlignment _horizontalAlignment;
    private int? _maximumNumberOfLines;
    private TextBlock? _wrappedTextSourceBlock;
    private List<string> _cachedWrappedTextList = new();

    // BBCode inline-styling state (issue #3679). Parsed from mRawText whenever it changes:
    // _hasMarkup is true when the text contains at least one recognized tag, _layoutText is the
    // tag-stripped (and CRLF-normalized) text the RichTextKit TextBlock is built from, and
    // _inlineVariables are the per-character styling directives fed to the shared splitter. For
    // plain text _hasMarkup is false and _layoutText == mRawText, keeping the render path unchanged.
    private bool _hasMarkup;
    // True when a run changes the size ([FontSize], [FontScale]) or the font family ([Font]), set by ParseMarkup.
    private bool _hasHeightRun;
    // True when a [Custom] tag is present, set by ParseMarkup. Its callbacks run on every draw (#8308).
    private bool _hasCustomRun;

    // Code-point index in _layoutText -> the built-in effect letter there ([Wave], [Rainbow], ...), or null when the
    // text has none. The blob cache applies them at draw time from each glyph's laid-out position.
    private Dictionary<int, ParameterizedLetterCustomizationCall>? _effectLetters;
    // The styled runs the cached block was laid out from, kept when the text has a [Custom] run so a draw can
    // tell whether the callbacks' output changed.
    private readonly List<StyledTextRun> _customRunsAtLayout = new();
    // The runs a draw evaluated. When they differ from _customRunsAtLayout, the next layout uses them instead of
    // calling the callbacks a second time.
    private readonly List<StyledTextRun> _customRunsThisDraw = new();
    private bool _hasCustomRunsThisDraw;
    private string? _layoutText;

    /// <summary>
    /// The tags found in the markup text, with indexes into <see cref="_layoutText"/>. Null when the text has no
    /// markup. Cleared and refilled each time the text is parsed, so read it, do not keep it. Read by <c>TextRuntime.GetTagAtIndex</c>.
    /// </summary>
    internal List<FoundTag>? ParsedBbCodeTags { get; private set; }
    private List<InlineVariable> _inlineVariables = new();

    // Reused by every change of the text or the reveal; null until the first one that needs it (#7846).
    private TextMarkupBuffers? _markupBuffers;
    private TextMarkupBuffers MarkupBuffers => _markupBuffers ??= new TextMarkupBuffers();

    /// <summary>The buffers this Text has built so far, or null; reading it creates none. For unit tests of what a Text keeps.</summary>
    internal TextMarkupBuffers? RetainedMarkupBuffers => _markupBuffers;

    /// <summary>The array size the Text keeps for its inline variables.</summary>
    internal int RetainedInlineVariableCapacity => _inlineVariables.Capacity;

    /// <summary>How many inline variables the current text has.</summary>
    internal int InlineVariableCount => _inlineVariables.Count;

    // SkiaGum parses the same tag names as every other runtime. Most map onto a RichTextKit Style override;
    // "custom" (issue #3692) instead produces one single-character InlineVariable per letter, resolved
    // against Customizations/ContextCustomizations in BuildRunStyle and applied as a Style color override
    // plus a post-layout glyph nudge (see GetTextBlock). "font" resolves through GumFontMapper the same
    // way the base Font property does (issue #3719). "outlinethickness" maps onto RichTextKit's per-run
    // Style.HaloWidth, doubled to compensate for the halo being a centered stroke (issue #4037) -- the
    // outline color is not per-run, it always uses the whole Text's OutlineColor. "usefontsmoothing" marks the
    // run's style as an UnsmoothedStyle, drawn with aliased edges (#8344). "hasdropshadow" is parsed and stripped
    // but styles nothing: Skia's dropshadow is a whole-canvas SKImageFilter (#3528). "state" is expanded before BuildInlineVariables (#8176) and "link" is
    // kept as a range for TextRuntime.GetTagAtIndex. Unrecognized tags are left as literal characters.
    private static HashSet<string> SupportedTags => BbCodeParser.KnownTags;

    public TextBlock GetCachedTextBlock(float? forcedWidth = null)
    {
        var effectiveWidth = forcedWidth ?? LineWrapWidth;
        // Height only feeds layout when TruncateLine is active, so keying the cache on the
        // effective max height (null under SpillOver) avoids rebuilding every layout frame just
        // because Height changed while overflow is unbounded (issue #3677).
        var effectiveMaxHeight = GetEffectiveMaxHeight();

        if(effectiveWidth != _lastEffectiveWidth
            || _lastScreenDensity != GlobalTextScale
            || effectiveMaxHeight != _lastEffectiveMaxHeight)
        {
            if (!IsUnboundedBlockValidAtWidth(effectiveWidth)
                || _lastScreenDensity != GlobalTextScale
                || effectiveMaxHeight != _lastEffectiveMaxHeight)
            {
                _cachedTextBlock = null;
            }
            _lastEffectiveWidth = effectiveWidth;
            _lastScreenDensity = GlobalTextScale;
            _lastEffectiveMaxHeight = effectiveMaxHeight;
        }

        if(_cachedTextBlock == null)
        {
            _cachedTextBlock = _hasMarkup
                ? GetTextBlock(_layoutText, effectiveWidth, allowMarkup: true, reuseBlock: true)
                : BuildReusedPlainTextBlock(effectiveWidth);
            _isCachedTextBlockUnbounded = effectiveWidth == null;
            _hasUnboundedLineEndingInWhitespace = _isCachedTextBlockUnbounded
                && HorizontalAlignment != HorizontalAlignment.Left
                && HasLineEndingInWhitespace(_layoutText);
        }
        return _cachedTextBlock;
    }

    // True when _cachedTextBlock was laid out with no width limit.
    private bool _isCachedTextBlockUnbounded;

    // True when that block is center or right aligned and a line before the last ends in whitespace.
    private bool _hasUnboundedLineEndingInWhitespace;

    /// <summary>
    /// Whether a line of <paramref name="text"/> other than the last ends in whitespace. RichTextKit counts that
    /// whitespace in the line's width in a block with no width limit and not in a block of a set width, so the two
    /// place center and right lines differently.
    /// </summary>
    private static bool HasLineEndingInWhitespace(string? text)
    {
        if (text == null)
        {
            return false;
        }

        for (int i = 1; i < text.Length; i++)
        {
            if (IsLineBreak(text[i]) && !IsLineBreak(text[i - 1])
                && (char.IsWhiteSpace(text[i - 1]) || char.GetUnicodeCategory(text[i - 1]) == System.Globalization.UnicodeCategory.Format))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsLineBreak(char c) =>
        c == '\n' || c == '\r' || c == '\v' || c == '\f' || c == '\u0085' || c == '\u2028' || c == '\u2029';

    /// <summary>
    /// Whether the cached block, laid out with no width limit, is also the layout at <paramref name="width"/>.
    /// Layout measures a size-to-children text unbounded (<see cref="Width"/> null) and then sets
    /// <see cref="Width"/> to the measured width, on every layout. A block that fits wraps nowhere, so it is the
    /// layout at no limit, at a left-aligned width it fits in (#7818), and at exactly its measured width where the
    /// lines are placed the same way: always when left aligned, and when center or right aligned unless a line before
    /// the last ends in whitespace (<see cref="HasLineEndingInWhitespace"/>). A wider width places center and right
    /// lines further over.
    /// </summary>
    private bool IsUnboundedBlockValidAtWidth(float? width)
    {
        if (_cachedTextBlock == null || !_isCachedTextBlockUnbounded)
        {
            return false;
        }

        if (width == null)
        {
            return true;
        }

        float measuredWidth = WithoutTrailingLetterSpacing(_cachedTextBlock.MeasuredWidth, _cachedTextBlock.Length > 0, ScaledLetterSpacing);
        if (HorizontalAlignment == HorizontalAlignment.Left)
        {
            return width.Value >= measuredWidth;
        }

        return width.Value == measuredWidth && !_hasUnboundedLineEndingInWhitespace;
    }

    /// <summary>
    /// The max height passed to the RichTextKit <c>TextBlock</c>: <see cref="Height"/> when
    /// <see cref="TextOverflowVerticalMode.TruncateLine"/> is active and Height is positive,
    /// otherwise <c>null</c> (unbounded, the SpillOver default).
    /// </summary>
    private float? GetEffectiveMaxHeight() =>
        TextOverflowVerticalMode == TextOverflowVerticalMode.TruncateLine && Height > 0
            ? Height
            : (float?)null;

    public TextBlock GetTextBlock(float? forcedWidth = null) => GetTextBlock(_layoutText, forcedWidth, allowMarkup: true);

    /// <summary>
    /// Builds a RichTextKit <c>TextBlock</c> for the given text (normally <see cref="RawText"/>, but
    /// <see cref="GetPaintTextBlock"/> passes the reveal-truncated text for <see cref="MaxLettersToShow"/>).
    /// </summary>
    /// <param name="textToRender">The text to lay out. Ignored when <paramref name="allowMarkup"/> is
    /// true and the RawText carries BBCode -- the parsed <see cref="_layoutText"/> / styled runs are
    /// used instead.</param>
    /// <param name="forcedWidth">The wrap width. When null, this Text's <see cref="Width"/> is used.</param>
    /// <param name="allowMarkup">When true, BBCode inline styling (issue #3679) is honored by adding
    /// one styled run per <see cref="StyledSubstring"/>. When false (the <see cref="MaxLettersToShow"/>
    /// reveal path), the text is added as a single unstyled run.</param>
    /// <param name="reuseBlock">True for the cached block, which lays markup out into the blocks it alternates between
    /// (<see cref="BuildReusedTextBlock"/>) instead of a new one.</param>
    private TextBlock GetTextBlock(string? textToRender, float? forcedWidth, bool allowMarkup, bool reuseBlock = false)
    {
        if (!allowMarkup || !_hasMarkup)
        {
            return BuildTextBlockFromRuns(new List<StyledTextRun> { new StyledTextRun(textToRender ?? string.Empty, GetStyle()) }, forcedWidth);
        }

        TextMarkupBuffers buffers = MarkupBuffers;
        List<StyledTextRun> runs = buffers.Runs;
        if (_hasCustomRunsThisDraw)
        {
            runs.Clear();
            runs.AddRange(_customRunsThisDraw);
            _hasCustomRunsThisDraw = false;
        }
        else
        {
            FillStyledRuns(runs);
        }
        if (_hasCustomRun)
        {
            _customRunsAtLayout.Clear();
            _customRunsAtLayout.AddRange(runs);
        }
        List<StyledTextRun> blockRuns = runs;
        if (FitsRunsPerLine)
        {
            // The first layout only supplies the line breaks, so it is laid out into a block this Text keeps and
            // clears for the next change instead of a new one (#7818).
            _lineBreakLayout = BuildTextBlockFromRuns(runs, forcedWidth, _lineBreakLayout, truncateToHeight: false);
            blockRuns = FitRunsToLines(runs, _lineBreakLayout, buffers.FittedRuns, buffers.LineRuns);
        }
        TextBlock block = reuseBlock ? BuildReusedTextBlock(blockRuns, forcedWidth) : BuildTextBlockFromRuns(blockRuns, forcedWidth);

        buffers.ReleaseBlockRuns();
        return block;
    }

    // The block GetTextBlock lays the runs out into to find the line breaks FitRunsToLines fits to. Never painted.
    private TextBlock? _lineBreakLayout;

    // The two blocks GetCachedTextBlock alternates between, each cleared and laid out again (#7846, #8739).
    private TextBlock?[] _reusedBlocks = new TextBlock?[2];
    private int _nextReusedBlock;
    private List<StyledTextRun> _plainRuns = new(1);

    private TextBlock BuildReusedPlainTextBlock(float? width)
    {
        _plainRuns.Clear();
        _plainRuns.Add(new StyledTextRun(_layoutText ?? string.Empty, GetStyle()));
        return BuildReusedTextBlock(_plainRuns, width);
    }

    /// <summary>
    /// Lays the runs out into a block built for an earlier text instead of a new one, the way the reveal block
    /// is reused (#7846). Two blocks alternate, so a rebuild still returns a different object than the block it
    /// replaces and a caller holding that block can read it until the next rebuild. A reused block keeps its
    /// identity, so every cache keyed on it is dropped first.
    /// </summary>
    private TextBlock BuildReusedTextBlock(List<StyledTextRun> runs, float? width)
    {
        TextBlock? reuse = _reusedBlocks[_nextReusedBlock];
        if (reuse != null)
        {
            if (ReferenceEquals(_wrappedTextSourceBlock, reuse))
            {
                _wrappedTextSourceBlock = null;
            }
            if (ReferenceEquals(_revealBlockSource, reuse))
            {
                _revealBlockSource = null;
            }
            if (IsCachedBlock(reuse))
            {
                DropCachedBlobs();
            }
        }

        TextBlock built = BuildTextBlockFromRuns(runs, width, reuse);
        _reusedBlocks[_nextReusedBlock] = built;
        _nextReusedBlock = 1 - _nextReusedBlock;
        return built;
    }

    /// <summary>Whether the styled runs are refit line by line (<see cref="FitRunsToLines"/>) after a first layout.</summary>
    private bool FitsRunsPerLine => _hasHeightRun;

    /// <summary>
    /// Lays out the given styled runs into a RichTextKit <c>TextBlock</c>, applying this Text's
    /// alignment/wrap/overflow properties. Shared by the full-layout path (<see cref="GetTextBlock(string, float?, bool)"/>)
    /// and the <see cref="MaxLettersToShow"/> reveal path (<see cref="GetPaintTextBlock"/>) so both honor
    /// per-run BBCode styling (issue #3679) and the <c>[Custom]</c> glyph-offset callback (issue #3692).
    /// </summary>
    /// <param name="runs">The styled runs, one <c>AddText</c> each.</param>
    /// <param name="forcedWidth">The wrap width. When null, this Text's <see cref="Width"/> is used.</param>
    /// <param name="reuse">A block to clear and lay out into instead of a new one. RichTextKit keeps its buffers
    /// across <c>Clear</c>, so a block rebuilt every change allocates far less than a new block.</param>
    /// <param name="truncateToHeight">False for the layout that only supplies line breaks to <see cref="FitRunsToLines"/>:
    /// its lines are not yet fit to their heights, so truncating it by Height would cut lines the fitted block keeps (#8341).</param>
    private TextBlock BuildTextBlockFromRuns(List<StyledTextRun> runs, float? forcedWidth, TextBlock? reuse = null, bool truncateToHeight = true)
    {
        TextBlock textBlock;
        if (reuse != null)
        {
            reuse.Clear();
            _transformedLetters.Remove(reuse);
            textBlock = reuse;
        }
        else
        {
            textBlock = new TextBlock();
        }
        // Code-point start index (in the added-text stream, which lines up with _layoutText since
        // ReplacementCharacter substitution keeps a run's length at 1) -> the glyph offset a [Custom]
        // callback produced for that run (issue #3692). Applied once, after Alignment/MaxLines/MaxHeight
        // are set and the block has laid out, via FontRun.MoveGlyphs -- see the loop after the try below.
        Dictionary<int, StyledTextRun>? customLettersByStart = null;
        try
        {
            // RichTextKit adds the spacing after a line's last letter too, and wraps a line that does not fit with
            // it, so the limit grows by one spacing to wrap on the letters' own width, as MonoGame does (#8587).
            float? maxWidth = forcedWidth ?? LineWrapWidth;
            textBlock.MaxWidth = maxWidth + ScaledLetterSpacing;
            int codePointIndex = 0;
            foreach (var run in runs)
            {
                // A scaled or rotated letter is laid out like any other but invisibly; PaintTextBlock draws it.
                textBlock.AddText(run.Text, run.Letter.HasDrawTransform
                    ? run.Style.Modify(textColor: SKColor.Empty, haloColor: SKColor.Empty)
                    : run.Style);
                if (!run.Letter.IsIdentity)
                {
                    customLettersByStart ??= new();
                    customLettersByStart[codePointIndex] = run;
                }
                for (int i = 0; i < run.Text.Length; i++)
                {
                    if (!char.IsLowSurrogate(run.Text[i]))
                    {
                        codePointIndex++;
                    }
                }
            }
            switch (HorizontalAlignment)
            {
                case HorizontalAlignment.Left:
                    textBlock.Alignment = TextAlignment.Left;
                    break;
                case HorizontalAlignment.Center:
                    textBlock.Alignment = TextAlignment.Center;
                    break;
                case HorizontalAlignment.Right:
                    textBlock.Alignment = TextAlignment.Right;
                    break;
            }

            textBlock.MaxLines = MaxNumberOfLines;

            // Vertical overflow (issue #3677): TruncateLine caps the block to this Text's Height so
            // RichTextKit drops lines that would spill past the bottom; SpillOver leaves MaxHeight
            // null and renders unbounded (the historical Skia behavior).
            textBlock.MaxHeight = truncateToHeight ? GetEffectiveMaxHeight() : null;

            // A box that fits one plain line keeps the first line even when a size run makes it taller than the
            // box, as MonoGame/raylib do: they cap TruncateLine by the plain line count, not the drawn height.
            if (textBlock.MaxHeight != null && MaxNumberOfLines != 0 && textBlock.Lines.Count == 0
                && textBlock.Length > 0 && Height >= LineHeightInPixels * ((IWrappedText)this).WordWrapFontScale)
            {
                textBlock.MaxHeight = null;
                textBlock.MaxLines = 1;
            }

            // Ellipsis (issue #3677): RichTextKit appends "..." to the final line whenever it
            // truncates the block (via MaxLines/MaxHeight) and EllipsisEnabled is true. Its default
            // is true, so set it explicitly to honor IsTruncatingWithEllipsisOnLastLine and suppress
            // the ellipsis when the caller wants a hard cut instead.
            textBlock.EllipsisEnabled = IsTruncatingWithEllipsisOnLastLine;

            if (customLettersByStart != null)
            {
                // Accessing FontRuns forces layout. Each [Custom] run is a single character
                // (StyledSubstringSplitter never merges "Custom" variables across letters), so it cannot
                // be split by line wrapping -- FontRun.Start reliably identifies the matching run.
                List<TransformedLetter>? transformedLetters = null;
                foreach (var fontRun in textBlock.FontRuns)
                {
                    if (!customLettersByStart.TryGetValue(fontRun.Start, out StyledTextRun run))
                    {
                        continue;
                    }
                    if (run.Letter.HasOffset)
                    {
                        fontRun.MoveGlyphs(run.Letter.XOffset, run.Letter.YOffset);
                    }
                    if (run.Letter.HasDrawTransform && fontRun.GlyphPositions.Length > 0)
                    {
                        transformedLetters ??= new();
                        transformedLetters.Add(CreateTransformedLetter(fontRun, run));
                    }
                }
                if (transformedLetters != null)
                {
                    _transformedLetters.AddOrUpdate(textBlock, transformedLetters);
                }
            }
        }
        catch(Exception e)
        {

#if FULL_DIAGNOSTICS
            throw new InvalidOperationException($"An internal exception has occurred: {e.ToString()} with the following information:" +
                $"forcedWidth {forcedWidth}\n" +
                $"FontName {FontName}\n" +
                $"FontSize {FontSize * (float)GlobalTextScale * FontScale}\n" +
                $"FontWeight {400*BoldWeight}");

#else
            // I guess do nothing?
#endif
        }


        return textBlock;
    }

    /// <summary>
    /// The one-letter block and matrix that draw <paramref name="run"/>'s scaled or rotated letter where
    /// <paramref name="fontRun"/> laid it out. The cell is the letter's advance by its run's line box, as
    /// MonoGame's is the advance by the font's line height.
    /// </summary>
    private static TransformedLetter CreateTransformedLetter(FontRun fontRun, StyledTextRun run)
    {
        var block = new TextBlock();
        block.AddText(run.Text, run.Style);
        var letter = new TransformedLetter(block);
        letter.Place(fontRun, run.Letter);
        return letter;
    }

    /// <summary>
    /// Re-runs the <c>[Custom]</c> callbacks before a draw, as MonoGame and raylib do on every draw (#8308). A
    /// change to a letter's offset, scale or rotation moves the laid-out glyphs in place; a change to anything
    /// RichTextKit lays out (color, replacement character, or a letter starting or stopping being transformed)
    /// drops the block so it is laid out again from the runs evaluated here.
    /// </summary>
    private void RefreshCustomLetters()
    {
        TextBlock? block = _cachedTextBlock;
        if (!_hasCustomRun || block == null || _customRunsAtLayout.Count == 0)
        {
            return;
        }

        List<StyledTextRun> current = _customRunsThisDraw;
        FillStyledRuns(current);

        bool isMoved = false;
        bool needsLayout = current.Count != _customRunsAtLayout.Count;
        for (int i = 0; i < current.Count && !needsLayout; i++)
        {
            StyledTextRun before = _customRunsAtLayout[i];
            StyledTextRun now = current[i];
            if (!ReferenceEquals(before.Style, now.Style) || before.Text != now.Text
                || before.Letter.HasDrawTransform != now.Letter.HasDrawTransform)
            {
                needsLayout = true;
            }
            else if (!before.Letter.Equals(now.Letter))
            {
                isMoved = true;
            }
        }

        if (needsLayout)
        {
            _cachedTextBlock = null;
            _hasCustomRunsThisDraw = true;
            return;
        }
        if (!isMoved)
        {
            return;
        }

        MoveCustomLetters(block, current);
        _customRunsAtLayout.Clear();
        _customRunsAtLayout.AddRange(current);
    }

    // Code-point start of each [Custom] run -> its index in the run list, reused across draws.
    private readonly Dictionary<int, int> _customRunIndexByStart = new();

    /// <summary>Moves <paramref name="block"/>'s [Custom] letters from where <see cref="_customRunsAtLayout"/>
    /// put them to where <paramref name="current"/> puts them, without laying the block out again.</summary>
    private void MoveCustomLetters(TextBlock block, List<StyledTextRun> current)
    {
        _customRunIndexByStart.Clear();
        int codePointIndex = 0;
        for (int i = 0; i < current.Count; i++)
        {
            StyledTextRun run = current[i];
            if (!run.Letter.IsIdentity || !_customRunsAtLayout[i].Letter.IsIdentity)
            {
                _customRunIndexByStart[codePointIndex] = i;
            }
            for (int c = 0; c < run.Text.Length; c++)
            {
                if (!char.IsLowSurrogate(run.Text[c]))
                {
                    codePointIndex++;
                }
            }
        }

        _transformedLetters.TryGetValue(block, out List<TransformedLetter>? transformedLetters);
        int transformedIndex = 0;
        foreach (FontRun fontRun in block.FontRuns)
        {
            if (!_customRunIndexByStart.TryGetValue(fontRun.Start, out int runIndex))
            {
                continue;
            }
            LetterDrawTransform before = _customRunsAtLayout[runIndex].Letter;
            LetterDrawTransform now = current[runIndex].Letter;
            float dx = now.XOffset - before.XOffset;
            float dy = now.YOffset - before.YOffset;
            if (dx != 0 || dy != 0)
            {
                fontRun.MoveGlyphs(dx, dy);
            }
            if (now.HasDrawTransform && fontRun.GlyphPositions.Length > 0 && transformedLetters != null
                && transformedIndex < transformedLetters.Count)
            {
                transformedLetters[transformedIndex].Place(fontRun, now);
                transformedIndex++;
            }
        }

        // The blobs and a MaxLettersToShow reveal block were built from the old glyph positions.
        if (IsCachedBlock(block))
        {
            DropCachedBlobs();
        }
        if (ReferenceEquals(_revealBlockSource, block))
        {
            _revealBlockSource = null;
        }
    }

    /// <summary>
    /// The <c>TextBlock</c> that <see cref="Render"/> actually paints. When <see cref="MaxLettersToShow"/>
    /// is null (or already covers the whole text) this is the full cached block, leaving the render
    /// fast path unchanged. Otherwise a second block, kept while the reveal is held, is built from the revealed
    /// prefix's styled runs (<see cref="GetVisibleStyledRuns"/>) so only the first N letters are drawn. The soft
    /// breaks are re-inserted as hard newlines, so it has the full layout's lines, but RichTextKit places a partly
    /// revealed line by its revealed letters alone; <see cref="MoveRevealedLines"/> moves each line to where the
    /// full layout has it (#9973). The cached block (used for measurement, caret and hit testing) is untouched.
    /// Exposed internally for unit testing.
    /// </summary>
    internal TextBlock GetPaintTextBlock(TextBlock fullBlock)
    {
        if (MaxLettersToShow == null)
        {
            return fullBlock;
        }

        List<string> fullWrapped = WrappedText;
        int fullLength = 0;
        foreach (var line in fullWrapped)
        {
            fullLength += line.Length;
        }

        if (MaxLettersToShow.Value >= fullLength)
        {
            return fullBlock;
        }

        // A reveal paused partway (a typewriter waiting for input) keeps its block instead of building
        // one per frame (#7818). The full block changes with every input the reveal depends on.
        if (_revealBlock != null
            && ReferenceEquals(_revealBlockSource, fullBlock)
            && _revealBlockLetters == MaxLettersToShow.Value
            && _revealBlockWidth == LineWrapWidth)
        {
            return _revealBlock;
        }

        // Reveal keeps per-run BBCode styling (issue #3701): GetVisibleStyledRuns slices the same
        // styled runs GetTextBlock uses for the full layout down to the revealed prefix. Plain text is
        // one run, so it takes the same path.
        // An advancing reveal rebuilds every frame, so the reveal block is cleared and laid out again rather than
        // replaced (#7818). It is the same object afterwards, so the blobs built from it are dropped.
        if (_revealBlock != null && IsCachedBlock(_revealBlock))
        {
            DropCachedBlobs();
        }
        TextMarkupBuffers buffers = MarkupBuffers;
        FillVisibleStyledRuns(fullBlock, buffers.VisibleRuns, buffers.VisibleSourceRuns, buffers.VisibleFittedRuns);
        _revealBlock = BuildTextBlockFromRuns(buffers.VisibleRuns, LineWrapWidth, _revealBlock);
        buffers.ReleaseVisibleRuns();
        MoveRevealedLines(fullBlock, _revealBlock);
        _revealBlockSource = fullBlock;
        _revealBlockLetters = MaxLettersToShow.Value;
        _revealBlockWidth = LineWrapWidth;
        return _revealBlock;
    }

    /// <summary>
    /// Moves the glyphs of each line of <paramref name="revealBlock"/> so its first letter is where
    /// <paramref name="fullBlock"/> has it. The hidden rest of a line can change its horizontal alignment, its
    /// baseline (a taller run) and, for right-to-left text, the side its first letter is on.
    /// </summary>
    private void MoveRevealedLines(TextBlock fullBlock, TextBlock revealBlock)
    {
        _revealLineShifts.Clear();
        _transformedLetters.TryGetValue(revealBlock, out List<TransformedLetter>? transformedLetters);
        // Indexed, since a foreach over the IReadOnlyList boxes its enumerator.
        IReadOnlyList<TextLine> fullLines = fullBlock.Lines;
        IReadOnlyList<TextLine> lines = revealBlock.Lines;
        int lineCount = System.Math.Min(lines.Count, fullLines.Count);
        for (int l = 0; l < lineCount; l++)
        {
            TextLine line = lines[l];
            TextLine fullLine = fullLines[l];
            float dx = GetFirstLetterX(fullLine) - GetFirstLetterX(line);
            float dy = fullLine.YCoord + fullLine.BaseLine - (line.YCoord + line.BaseLine);
            _revealLineShifts.Add(dx);
            if (dx == 0 && dy == 0)
            {
                continue;
            }

            IReadOnlyList<FontRun> runs = line.Runs;
            for (int r = 0; r < runs.Count; r++)
            {
                runs[r].MoveGlyphs(dx, dy);
            }
            if (transformedLetters != null)
            {
                foreach (TransformedLetter letter in transformedLetters)
                {
                    if (letter.Start >= line.Start && letter.Start < line.End)
                    {
                        letter.Move(dx, dy);
                    }
                }
            }
        }
    }

    // The edge a line's first letter starts from: its left, or its right when it is right-to-left.
    private static float GetFirstLetterX(TextLine line)
    {
        IReadOnlyList<FontRun> runs = line.Runs;
        for (int r = 0; r < runs.Count; r++)
        {
            FontRun run = runs[r];
            if (run.Start == line.Start)
            {
                return run.Direction == TextDirection.RTL ? run.XCoord + run.Width : run.XCoord;
            }
        }
        return 0;
    }

    // How far MoveRevealedLines moved each line of _revealBlock sideways. MoveGlyphs leaves FontRun.XCoord as it was.
    private List<float> _revealLineShifts = new();
    private TextBlock? _revealBlock;
    private TextBlock? _revealBlockSource;
    private int _revealBlockLetters;
    private float? _revealBlockWidth;


    internal Style GetStyle() => BuildRunStyle(string.Empty, null).Style;

    /// <summary>
    /// Whether this Text's typeface, or the fallback typeface RichTextKit's
    /// <see cref="FontFallback.CharacterMatcher"/> picks for the character, has a glyph for
    /// <paramref name="codepoint"/>.
    /// </summary>
    internal bool CanShowCharacter(int codepoint)
    {
        SKTypeface typeface = FontMapper.Default.TypefaceFromStyle(GetStyle(), ignoreFontVariants: false);
        if (HasGlyph(typeface, codepoint))
        {
            return true;
        }
        SKTypeface? fallback = FontFallback.CharacterMatcher.MatchCharacter(
            typeface.FamilyName, typeface.FontWeight, typeface.FontWidth, typeface.FontSlant, null, codepoint);
        return fallback != null && HasGlyph(fallback, codepoint);
    }

    private static bool HasGlyph(SKTypeface typeface, int codepoint)
    {
        using SKFont font = new(typeface);
        return font.ContainsGlyph(codepoint);
    }

    /// <summary>
    /// A single run of text plus the RichTextKit <see cref="Style"/> it is drawn with. Produced by
    /// <see cref="GetStyledRuns"/> from BBCode markup (issue #3679) and fed to the TextBlock one
    /// <c>AddText</c> call per run so a line can carry mixed per-run color / size / weight / italic.
    /// <see cref="Letter"/> comes from a <c>[Custom]</c> callback (issue #3692) and is applied in
    /// <see cref="BuildTextBlockFromRuns"/>, since RichTextKit's <see cref="Style"/> has no offset or transform concept.
    /// </summary>
    internal readonly struct StyledTextRun
    {
        public readonly string Text;
        public readonly Style Style;
        public readonly LetterDrawTransform Letter;
        public float XOffset => Letter.XOffset;
        public float YOffset => Letter.YOffset;
        /// <summary>True when the run sets its own size ([FontSize]/[FontScale]) or font ([Font]): its line is its own
        /// plain line height, which the multiplier never scales (#6475).</summary>
        public readonly bool IsHeightRun;

        public StyledTextRun(string text, Style style, LetterDrawTransform? letter = null, bool isHeightRun = false)
        {
            Text = text;
            Style = style;
            Letter = letter ?? LetterDrawTransform.Identity;
            IsHeightRun = isHeightRun;
        }
    }

    /// <summary>
    /// What a <c>[Custom]</c> callback did to one letter: a glyph offset plus a draw-only scale and rotation.
    /// </summary>
    internal readonly struct LetterDrawTransform : IEquatable<LetterDrawTransform>
    {
        public bool Equals(LetterDrawTransform other) =>
            XOffset == other.XOffset && YOffset == other.YOffset && ScaleX == other.ScaleX && ScaleY == other.ScaleY
            && ScaleXOrigin == other.ScaleXOrigin && ScaleYOrigin == other.ScaleYOrigin && RotationDegrees == other.RotationDegrees;

        public override bool Equals(object? obj) => obj is LetterDrawTransform other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(XOffset, YOffset, ScaleX, ScaleY, ScaleXOrigin, ScaleYOrigin, RotationDegrees);

        public static readonly LetterDrawTransform Identity = new(0, 0, 1, 1, HorizontalAlignment.Center, VerticalAlignment.Center, 0);

        public readonly float XOffset;
        public readonly float YOffset;
        public readonly float ScaleX;
        public readonly float ScaleY;
        public readonly HorizontalAlignment ScaleXOrigin;
        public readonly VerticalAlignment ScaleYOrigin;
        public readonly float RotationDegrees;

        public LetterDrawTransform(float xOffset, float yOffset, float scaleX, float scaleY,
            HorizontalAlignment scaleXOrigin, VerticalAlignment scaleYOrigin, float rotationDegrees)
        {
            XOffset = xOffset;
            YOffset = yOffset;
            ScaleX = scaleX;
            ScaleY = scaleY;
            ScaleXOrigin = scaleXOrigin;
            ScaleYOrigin = scaleYOrigin;
            RotationDegrees = rotationDegrees;
        }

        public bool HasOffset => XOffset != 0 || YOffset != 0;

        /// <summary>True when the letter is drawn scaled or rotated, apart from the rest of its block.</summary>
        public bool HasDrawTransform => ScaleX != 1 || ScaleY != 1 || RotationDegrees != 0;

        public bool IsIdentity => !HasOffset && !HasDrawTransform;

        /// <summary>This transform with every value the callback set replaced. The origins come from this response
        /// only, as on MonoGame.</summary>
        public LetterDrawTransform With(LetterCustomization response) => new(
            response.XOffset ?? XOffset,
            response.YOffset ?? YOffset,
            response.ScaleX ?? ScaleX,
            response.ScaleY ?? ScaleY,
            response.ScaleXOrigin ?? HorizontalAlignment.Center,
            response.ScaleYOrigin ?? VerticalAlignment.Center,
            response.RotationDegrees ?? RotationDegrees);

        /// <summary>
        /// The matrix that draws a letter laid out in <paramref name="cell"/> the way MonoGame does: scaled about the
        /// cell point the origins name, then turned (counterclockwise for positive degrees) about the scaled cell's
        /// top-left corner. <paramref name="baseline"/> is the anchor for <see cref="VerticalAlignment.TextBaseline"/>.
        /// </summary>
        public SKMatrix GetDrawMatrix(SKRect cell, float baseline)
        {
            Vector2 origin = LetterCellScale.GetScaledTopLeft(cell.Left, cell.Top, cell.Width, cell.Height,
                baseline - cell.Top, ScaleX, ScaleY, ScaleXOrigin, ScaleYOrigin);

            SKMatrix matrix = SKMatrix.CreateTranslation(-cell.Left, -cell.Top);
            matrix = matrix.PostConcat(SKMatrix.CreateScale(ScaleX, ScaleY));
            // Gum rotation is counterclockwise; Skia's is clockwise.
            matrix = matrix.PostConcat(SKMatrix.CreateRotationDegrees(-RotationDegrees));
            return matrix.PostConcat(SKMatrix.CreateTranslation(origin.X, origin.Y));
        }
    }

    /// <summary>A scaled or rotated <c>[Custom]</c> letter: its own one-letter block, where to paint it, and the
    /// matrix applied first.</summary>
    private sealed class TransformedLetter
    {
        public readonly TextBlock Block;
        public SKPoint PaintOffset { get; private set; }
        public SKMatrix Matrix { get; private set; }

        /// <summary>The letter's code-point index in the block that laid it out.</summary>
        public int Start { get; private set; }

        /// <summary>The letter's distance from the start of its line, which built-in effects phase by.</summary>
        public float LineX { get; private set; }

        public TransformedLetter(TextBlock block)
        {
            Block = block;
        }

        /// <summary>Draws the letter where <paramref name="fontRun"/> laid it out, with <paramref name="transform"/>.
        /// The cell is the letter's advance by its run's line box, as MonoGame's is the advance by the font's line height.</summary>
        public void Place(FontRun fontRun, LetterDrawTransform transform)
        {
            SKPoint glyph = fontRun.GlyphPositions[0];
            float top = glyph.Y + fontRun.Ascent - fontRun.HalfLeading;
            SKRect cell = new SKRect(glyph.X, top, glyph.X + fontRun.Width, top + fontRun.TextHeight);
            SKPoint blockGlyph = Block.FontRuns[0].GlyphPositions[0];
            PaintOffset = new SKPoint(glyph.X - blockGlyph.X, glyph.Y - blockGlyph.Y);
            Matrix = transform.GetDrawMatrix(cell, glyph.Y);
            Start = fontRun.Start;
            LineX = glyph.X - GetLineStartX(fontRun.Line);
        }

        /// <summary>Moves the letter with the rest of its line, which leaves <see cref="LineX"/> as it was.</summary>
        public void Move(float dx, float dy) => Matrix = Matrix.PostConcat(SKMatrix.CreateTranslation(dx, dy));
    }

    // The scaled or rotated letters of each block BuildTextBlockFromRuns made. The block lays them out invisibly so
    // layout is unchanged. Keyed by block so the cached block and a MaxLettersToShow reveal block each carry their own.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBlock, List<TransformedLetter>> _transformedLetters = new();

    // Where a line's first run starts, so a letter's x along the line leaves out the horizontal alignment, as
    // MonoGame and raylib measure it.
    private static float GetLineStartX(TextLine? line) =>
        line != null && line.Runs.Count > 0 ? line.Runs[0].XCoord : 0;

    // The cached block's shaped runs are built into text blobs the second frame the block is painted and drawn
    // directly while the block is unchanged; text that changes every frame paints through RichTextKit and never
    // builds blobs it would not draw again (#7818).
    private BlockBlobCache _blobCache = new();

    /// <summary>Test hook: the last block was drawn from its cached blobs, not through RichTextKit.</summary>
    internal bool IsDrawingDirectBlobs => _blobCache.IsDrawingBlobs;

    /// <summary>Test hook: paint a block's first frame through RichTextKit instead of the reused font and blob builder.</summary>
    internal bool ForceRichTextKitFirstFrame
    {
        get => _blobCache.ForceRichTextKitFirstFrame;
        set => _blobCache.ForceRichTextKitFirstFrame = value;
    }

    private bool IsCachedBlock(TextBlock block) =>
        ReferenceEquals(_blobCache.Block, block);

    private void DropCachedBlobs()
    {
        _blobCache.Drop();
    }

    /// <summary>
    /// The shaped runs of a block as one text blob each, built the second frame the block is painted and drawn with
    /// the paints RichTextKit's FontRun.Paint would use, in the same order (halo, then fill, run by run). Colors and
    /// paint options are read at draw time, so only the glyphs and positions are cached. A block using a feature
    /// this does not draw (underline, strikethrough, background, blurred halo) paints through RichTextKit.
    /// </summary>
    private sealed class BlockBlobCache
    {
        private struct BlobRun
        {
            public SKTextBlob Blob;
            public IStyle Style;
            public float VerticalOffset;
            // The blob's conservative bounds, read once since a blob never changes.
            public SKRect Bounds;
            // What the blob was built from, so the renderer's text batch can build a merged blob (#8156).
            public ushort[] Glyphs;
            public SKPoint[] Positions;
            public SKTypeface Typeface;
            public float FontSize;
            public SKFontEdging Edging;
            public bool Embolden;
            public float SkewX;
            // GumFontMapper.GetSyntheticBoldStrokeWidth: what the run's fill paint strokes on top of Embolden.
            public float BoldStrokeWidth;
            // The built-in effect drawn on this one-glyph run, and the glyph's distance from the start of its line.
            public ParameterizedLetterCustomizationCall? Effect;
            public float LetterX;
        }

        private struct BlobSegment
        {
            public bool HasMatrix;
            public SKMatrix Matrix;
            public SKPoint Offset;
            public int RunStart;
            public int RunCount;
            // A scaled or rotated letter's built-in effect, which moves the letter before its matrix applies.
            public ParameterizedLetterCustomizationCall? Effect;
            public float LetterX;
        }

        private readonly List<BlobRun> _runs = new();
        private readonly List<BlobSegment> _segments = new();
        private bool _isBuilt;
        private bool _isUnsupported;

        public bool IsDrawingBlobs => _isBuilt && !_isUnsupported;

        [ThreadStatic] private static SKTextBlobBuilder? _builder;
        [ThreadStatic] private static SKFont? _font;

        public TextBlock? Block { get; private set; }

        private Dictionary<int, ParameterizedLetterCustomizationCall>? _effects;
        // How far each line's glyphs were moved sideways after layout, or null when they were not.
        private List<float>? _lineShifts;
        // The effect clock, read once per frame so every letter of a text moves together.
        private double _effectTime;

        public void Drop()
        {
            foreach (BlobRun run in _runs)
            {
                run.Blob.Dispose();
            }
            _runs.Clear();
            _segments.Clear();
            _isBuilt = false;
            _isUnsupported = false;
            Block = null;
        }

        // True during the first frame a block is painted.
        private bool _isFirstFrame;

        /// <summary>
        /// Called once per frame before the block's passes paint. The first frame of a block paints through
        /// RichTextKit, so text that changes every frame never pays for building blobs it would not draw again (#7818).
        /// </summary>
        public void BeginFrame(TextBlock block, Dictionary<int, ParameterizedLetterCustomizationCall>? effects, List<float>? lineShifts)
        {
            _lineShifts = lineShifts;
            if (!ReferenceEquals(Block, block) || !ReferenceEquals(_effects, effects))
            {
                Drop();
                Block = block;
                _effects = effects;
                // RichTextKit paints a whole block with one edging and draws no synthetic bold or italic, so a block
                // with an unsmoothed run (#8344) or a synthetic-style run (#8480) draws its blobs from the first frame.
                // Built-in effects are applied only to blobs, so a block with effects draws them from the first frame too.
                _isFirstFrame = effects == null && !HasRunOnlyBlobsDraw(block);
            }
            else
            {
                _isFirstFrame = false;
            }
            if (effects != null)
            {
                _effectTime = Gum.Wireframe.BbCodeTextEffect.TimeSeconds();
            }
        }

        /// <summary>
        /// Draws the cached blobs with their origin at (<paramref name="x"/>, <paramref name="y"/>), leaving the
        /// canvas matrix alone. False, with nothing drawn, when the block paints through RichTextKit this frame
        /// (its first frame, or a feature the blobs do not draw) or has letters with their own transform.
        /// </summary>
        public bool TryPaintAt(SKCanvas canvas, TextBlock block, float x, float y)
        {
            if (_isFirstFrame || !ReferenceEquals(Block, block))
            {
                return false;
            }
            TextPaintOptions resolved = TextPaintOptions.Default;
            if (!_isBuilt)
            {
                Build(block, resolved);
            }
            if (_isUnsupported || !HasBuildFontSettings(resolved) || _segments.Count != 1 || _segments[0].HasMatrix)
            {
                return false;
            }
            PaintRunsAt(canvas, x, y);
            return true;
        }

        /// <summary>
        /// The local rectangle, relative to the block's origin, that holds every pixel <see cref="TryPaintAt"/> draws:
        /// each run's blob bounds (Skia's conservative glyph bounds) at its vertical offset, grown by the run's halo
        /// (outline) stroke. False when <see cref="TryPaintAt"/> would draw nothing for <paramref name="block"/>.
        /// </summary>
        public bool TryGetDrawnBounds(TextBlock block, out SKRect bounds)
        {
            bounds = SKRect.Empty;
            if (_isFirstFrame || !ReferenceEquals(Block, block))
            {
                return false;
            }
            TextPaintOptions resolved = TextPaintOptions.Default;
            if (!_isBuilt)
            {
                Build(block, resolved);
            }
            if (_isUnsupported || !HasBuildFontSettings(resolved) || _segments.Count != 1 || _segments[0].HasMatrix)
            {
                return false;
            }

            bool any = false;
            for (int i = 0; i < _runs.Count; i++)
            {
                BlobRun run = _runs[i];
                SKRect runBounds = run.Bounds;
                runBounds.Offset(0, run.VerticalOffset);
                if (run.Effect != null)
                {
                    float reach = run.Effect.BuiltInEffect!.MaxOffset;
                    runBounds.Inflate(reach, reach);
                }
                IStyle style = run.Style;
                if (style.HaloColor != SKColor.Empty && style.HaloWidth > 0)
                {
                    // A square-capped stroke reaches at most HaloWidth / 2 * sqrt(2) past the outline.
                    runBounds.Inflate(style.HaloWidth, style.HaloWidth);
                }
                bounds = any ? SKRect.Union(bounds, runBounds) : runBounds;
                any = true;
            }
            return true;
        }

        /// <summary>
        /// Adds the cached blobs, with their origin at (<paramref name="x"/>, <paramref name="y"/>) under
        /// <paramref name="matrix"/>, to <paramref name="batch"/> when <see cref="TryPaintAt"/> would draw them and every
        /// run is a plain fill of one color on a GPU canvas. False, with nothing added, otherwise.
        /// </summary>
        public bool TryAddTo(RenderingLibrary.Graphics.TextBlobBatch batch, SKCanvas canvas, TextBlock block, float x, float y, SKMatrix matrix)
        {
            if (_isFirstFrame || !ReferenceEquals(Block, block) || !batch.IsGpuCanvas(canvas))
            {
                return false;
            }
            TextPaintOptions resolved = TextPaintOptions.Default;
            if (!_isBuilt)
            {
                Build(block, resolved);
            }
            if (_isUnsupported || !HasBuildFontSettings(resolved) || _segments.Count != 1 || _segments[0].HasMatrix
                || _runs.Count == 0)
            {
                return false;
            }
            SKColor color = _runs[0].Style.TextColor;
            SKFontEdging edging = _runs[0].Edging;
            for (int i = 0; i < _runs.Count; i++)
            {
                IStyle style = _runs[i].Style;
                // The batch draws with one color, so a letter an effect recolors draws run by run instead.
                if (style.HaloColor != SKColor.Empty || style.TextColor != color || _runs[i].Edging != edging
                    || _runs[i].Effect?.BuiltInEffect!.ChangesColor == true)
                {
                    return false;
                }
            }

            batch.Begin(canvas, matrix, color, _builtHinting, edging, _builtSubpixel, _runs.Count);
            for (int i = 0; i < _runs.Count; i++)
            {
                BlobRun run = _runs[i];
                float dx = 0;
                float dy = 0;
                if (run.Effect != null)
                {
                    run.Effect.BuiltInEffect!.AddOffset(_effectTime, run.LetterX, run.Effect.CharacterIndex, ref dx, ref dy);
                }
                batch.Add(new RenderingLibrary.Graphics.TextBlobBatch.Item
                {
                    Blob = run.Blob,
                    Glyphs = run.Glyphs,
                    Positions = run.Positions,
                    Typeface = run.Typeface,
                    FontSize = run.FontSize,
                    Embolden = run.Embolden,
                    SkewX = run.SkewX,
                    X = x + dx,
                    Y = y + dy + run.VerticalOffset,
                });
            }
            return true;
        }

        /// <summary>Draws the built runs with their origin at (<paramref name="x"/>, <paramref name="y"/>).</summary>
        public void PaintRunsAt(SKCanvas canvas, float x, float y)
        {
            if (HasOutlineOverOtherRuns())
            {
                _drawsFill = false;
                DrawRunsAt(canvas, x, y);
                _drawsFill = true;
                _drawsHalo = false;
                DrawRunsAt(canvas, x, y);
                _drawsHalo = true;
                return;
            }
            DrawRunsAt(canvas, x, y);
        }

        private void DrawRunsAt(SKCanvas canvas, float x, float y)
        {
            for (int i = 0; i < _runs.Count; i++)
            {
                DrawRunWithEffect(canvas, _runs[i], null, x, y);
            }
        }

        /// <summary>Test hook: paint a block's first frame through RichTextKit, to compare against <see cref="TryPaintTransient"/>.</summary>
        public bool ForceRichTextKitFirstFrame { get; set; }

        public void Paint(SKCanvas canvas, TextBlock block, TextPaintOptions? options)
        {
            if (!ReferenceEquals(Block, block))
            {
                PaintTextBlock(canvas, block, options);
                return;
            }
            if (_isFirstFrame)
            {
                // Text that changes every frame is only painted on its first frame, so its blobs are not kept.
                if (!ForceRichTextKitFirstFrame && TryPaintTransient(canvas, block, options))
                {
                    return;
                }
                // RichTextKit draws each run's outline over the run before it, so an outlined text is built instead.
                if (ForceRichTextKitFirstFrame || !HasOutlineOverOtherRuns(block))
                {
                    PaintTextBlock(canvas, block, options);
                    return;
                }
            }

            TextPaintOptions resolved = options ?? TextPaintOptions.Default;
            if (!_isBuilt)
            {
                Build(block, resolved);
            }

            if (_isUnsupported || !HasBuildFontSettings(resolved))
            {
                PaintTextBlock(canvas, block, options);
                return;
            }

            Action<SKPaint, IStyle, bool>? configure = resolved.ConfigurePaint;
            if (HasOutlineOverOtherRuns())
            {
                _drawsFill = false;
                DrawSegments(canvas, configure);
                _drawsFill = true;
                _drawsHalo = false;
                DrawSegments(canvas, configure);
                _drawsHalo = true;
                return;
            }
            DrawSegments(canvas, configure);
        }

        // Both are true except while the runs are drawn twice, outlines first (#10040).
        private bool _drawsHalo = true;
        private bool _drawsFill = true;

        // One run already draws its outline before its letters.
        private bool HasOutlineOverOtherRuns()
        {
            for (int i = 0; i < _runs.Count && _runs.Count > 1; i++)
            {
                if (_runs[i].Style.HaloColor != SKColor.Empty)
                {
                    return true;
                }
            }
            return false;
        }

        private void DrawSegments(SKCanvas canvas, Action<SKPaint, IStyle, bool>? configure)
        {
            for (int s = 0; s < _segments.Count; s++)
            {
                BlobSegment segment = _segments[s];
                if (segment.HasMatrix)
                {
                    canvas.Save();
                    if (segment.Effect != null)
                    {
                        // The effect moves the letter in the text's own space, before its scale or rotation.
                        float dx = 0;
                        float dy = 0;
                        segment.Effect.BuiltInEffect!.AddOffset(_effectTime, segment.LetterX, segment.Effect.CharacterIndex, ref dx, ref dy);
                        canvas.Translate(dx, dy);
                    }
                    canvas.Concat(segment.Matrix);
                    canvas.Translate(segment.Offset.X, segment.Offset.Y);
                }
                int end = segment.RunStart + segment.RunCount;
                for (int i = segment.RunStart; i < end; i++)
                {
                    if (segment.Effect != null)
                    {
                        SKColor text = _runs[i].Style.TextColor;
                        SKColor halo = _runs[i].Style.HaloColor;
                        ApplyEffectColor(segment.Effect, segment.LetterX, ref text, ref halo);
                        DrawRun(canvas, _runs[i], configure, 0, 0, text, halo);
                    }
                    else
                    {
                        DrawRunWithEffect(canvas, _runs[i], configure, 0, 0);
                    }
                }
                if (segment.HasMatrix)
                {
                    canvas.Restore();
                }
            }
        }

        // The fill and halo paints are kept between draws and only their color and width are set when they change,
        // so each holds exactly what RichTextKit's freshly reset paint holds after the same setters.
        private SKPaint? _fill;
        private SKPaint? _halo;
        private bool _isFillKnown;
        private SKColor _fillColor;
        // The fill's synthetic-bold stroke; a reset paint has none.
        private float _fillStrokeWidth;
        private bool _isHaloKnown;
        private SKColor _haloColor;
        private float _haloWidth;

        /// <summary>Draws <paramref name="run"/>, moved and recolored by its built-in effect if it has one.</summary>
        private void DrawRunWithEffect(SKCanvas canvas, BlobRun run, Action<SKPaint, IStyle, bool>? configure, float x, float y)
        {
            SKColor text = run.Style.TextColor;
            SKColor halo = run.Style.HaloColor;
            if (run.Effect != null)
            {
                run.Effect.BuiltInEffect!.AddOffset(_effectTime, run.LetterX, run.Effect.CharacterIndex, ref x, ref y);
                ApplyEffectColor(run.Effect, run.LetterX, ref text, ref halo);
            }
            DrawRun(canvas, run, configure, x, y, text, halo);
        }

        private void ApplyEffectColor(ParameterizedLetterCustomizationCall call, float letterX, ref SKColor text, ref SKColor halo)
        {
            Gum.Wireframe.BbCodeTextEffect effect = call.BuiltInEffect!;
            // A scaled or rotated letter is laid out invisibly in the main block and drawn by its own segment, so
            // a letter with no alpha stays invisible.
            if (!effect.ChangesColor || text.Alpha == 0)
            {
                return;
            }
            byte red = text.Red, green = text.Green, blue = text.Blue, alpha = text.Alpha;
            effect.ApplyColor(_effectTime, letterX, call.CharacterIndex, ref red, ref green, ref blue, ref alpha);
            if (halo != SKColor.Empty)
            {
                // The outline fades with the letter, as the outline baked into a MonoGame font does.
                halo = halo.WithAlpha((byte)System.Math.Round(halo.Alpha * (alpha / (double)text.Alpha)));
            }
            text = new SKColor(red, green, blue, alpha);
        }

        /// <summary>The SVG export this text draws to, or null.</summary>
        public SvgRecorder? SvgRecorder { get; set; }

        private void DrawRun(SKCanvas canvas, BlobRun run, Action<SKPaint, IStyle, bool>? configure, float x, float y,
            SKColor textColor, SKColor haloColor)
        {
            if (SvgRecorder != null && (run.Embolden || run.SkewX != 0))
            {
                SvgRecorder.BeginTextStyle(run.Embolden, run.SkewX);
                run.BoldStrokeWidth = 0;
                DrawRunGlyphs(canvas, run, configure, x, y, textColor, haloColor);
                SvgRecorder.EndGroup();
                return;
            }
            DrawRunGlyphs(canvas, run, configure, x, y, textColor, haloColor);
        }

        private void DrawRunGlyphs(SKCanvas canvas, BlobRun run, Action<SKPaint, IStyle, bool>? configure, float x, float y,
            SKColor textColor, SKColor haloColor)
        {
            IStyle style = run.Style;
            bool hasHalo = style.HaloColor != SKColor.Empty && _drawsHalo;
            if (!hasHalo && !_drawsFill)
            {
                return;
            }
            SKPaint fill = _fill ??= new SKPaint();
            if (configure != null)
            {
                // A paint the callback may change starts reset and is reset after, as in RichTextKit.
                SKPaint configured = _halo ??= new SKPaint();
                if (_isFillKnown)
                {
                    fill.Reset();
                    _isFillKnown = false;
                }
                if (_isHaloKnown)
                {
                    configured.Reset();
                    _isHaloKnown = false;
                }
                fill.Color = textColor;
                Content.Fonts.GumFontMapper.ApplySyntheticBoldStroke(fill, run.BoldStrokeWidth);
                if (hasHalo)
                {
                    SetHaloStroke(configured, style);
                    configured.Color = haloColor;
                }
                configure(fill, style, false);
                if (hasHalo)
                {
                    configure(configured, style, true);
                    canvas.DrawText(run.Blob, x, y + run.VerticalOffset, configured);
                }
                if (_drawsFill)
                {
                    canvas.DrawText(run.Blob, x, y + run.VerticalOffset, fill);
                }
                fill.Reset();
                configured.Reset();
                _fillStrokeWidth = 0;
                return;
            }

            if (hasHalo)
            {
                SKPaint halo = _halo ??= new SKPaint();
                if (!_isHaloKnown)
                {
                    SetHaloStroke(halo, style);
                    halo.Color = _haloColor = haloColor;
                    _haloWidth = style.HaloWidth;
                    _isHaloKnown = true;
                }
                else
                {
                    if (_haloColor != haloColor)
                    {
                        halo.Color = _haloColor = haloColor;
                    }
                    if (_haloWidth != style.HaloWidth)
                    {
                        halo.StrokeWidth = _haloWidth = style.HaloWidth;
                    }
                }
                canvas.DrawText(run.Blob, x, y + run.VerticalOffset, halo);
            }
            if (!_drawsFill)
            {
                return;
            }
            if (!_isFillKnown || _fillColor != textColor)
            {
                fill.Color = _fillColor = textColor;
                _isFillKnown = true;
            }
            if (_fillStrokeWidth != run.BoldStrokeWidth)
            {
                Content.Fonts.GumFontMapper.ApplySyntheticBoldStroke(fill, run.BoldStrokeWidth);
                _fillStrokeWidth = run.BoldStrokeWidth;
            }
            canvas.DrawText(run.Blob, x, y + run.VerticalOffset, fill);
        }

        private static void SetHaloStroke(SKPaint halo, IStyle style)
        {
            halo.Color = style.HaloColor;
            halo.Style = SKPaintStyle.Stroke;
            halo.StrokeWidth = style.HaloWidth;
            halo.StrokeCap = SKStrokeCap.Square;
            halo.StrokeJoin = SKStrokeJoin.Round;
        }

        private static bool HasRunOnlyBlobsDraw(TextBlock block)
        {
            if (HasRunOnlyBlobsDrawInBlock(block))
            {
                return true;
            }
            if (_transformedLetters.TryGetValue(block, out List<TransformedLetter>? letters))
            {
                for (int i = 0; i < letters.Count; i++)
                {
                    if (HasRunOnlyBlobsDrawInBlock(letters[i].Block))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool HasRunOnlyBlobsDrawInBlock(TextBlock block)
        {
            IReadOnlyList<TextLine> lines = block.Lines;
            for (int l = 0; l < lines.Count; l++)
            {
                IReadOnlyList<FontRun> runs = lines[l].Runs;
                for (int r = 0; r < runs.Count; r++)
                {
                    FontRun run = runs[r];
                    if (run.Style is UnsmoothedStyle || Content.Fonts.GumFontMapper.NeedsSyntheticStyle(run.Style, run.Typeface))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private SKFontHinting _builtHinting;
        private SKFontEdging _builtEdging;
        private bool _builtSubpixel;

        private bool HasBuildFontSettings(TextPaintOptions options) =>
            options.Hinting == _builtHinting && options.Edging == _builtEdging && options.SubpixelPositioning == _builtSubpixel;

        private void Build(TextBlock block, TextPaintOptions options)
        {
            _isBuilt = true;
            _builtHinting = options.Hinting;
            _builtEdging = options.Edging;
            _builtSubpixel = options.SubpixelPositioning;

            AddSegment(block, hasMatrix: false, default, default, options);
            if (!_isUnsupported && _transformedLetters.TryGetValue(block, out List<TransformedLetter>? letters))
            {
                foreach (TransformedLetter letter in letters)
                {
                    AddSegment(letter.Block, hasMatrix: true, letter.Matrix, letter.PaintOffset, options);
                    if (_effects != null && _effects.TryGetValue(letter.Start, out ParameterizedLetterCustomizationCall? letterEffect))
                    {
                        BlobSegment added = _segments[_segments.Count - 1];
                        added.Effect = letterEffect;
                        added.LetterX = letter.LineX;
                        _segments[_segments.Count - 1] = added;
                    }
                    if (_isUnsupported)
                    {
                        break;
                    }
                }
            }
        }

        private bool HasEffectGlyph(FontRun run)
        {
            for (int g = 0; g < run.Clusters.Length; g++)
            {
                if (_effects!.ContainsKey(run.Clusters[g]))
                {
                    return true;
                }
            }
            return false;
        }

        // Set while TryPaintTransient draws a block's first frame: each run's blob is drawn here and disposed, not kept.
        private SKCanvas? _transientCanvas;
        private Action<SKPaint, IStyle, bool>? _transientConfigure;

        /// <summary>
        /// Draws a block's first frame with the blob path's reused <see cref="SKFont"/> and <see cref="SKTextBlobBuilder"/>
        /// and the same paints, disposing each blob after drawing it, instead of RichTextKit's paint, which creates a
        /// font, blob and paints for each run (#8740). False, with nothing drawn, for a block with scaled or rotated letters.
        /// </summary>
        private bool TryPaintTransient(SKCanvas canvas, TextBlock block, TextPaintOptions? options)
        {
            if (_transformedLetters.TryGetValue(block, out _))
            {
                return false;
            }
            TextPaintOptions resolved = options ?? TextPaintOptions.Default;
            _transientCanvas = canvas;
            _transientConfigure = resolved.ConfigurePaint;
            try
            {
                if (HasOutlineOverOtherRuns(block))
                {
                    _drawsFill = false;
                    AddSegment(block, hasMatrix: false, default, default, resolved);
                    _drawsFill = true;
                    _drawsHalo = false;
                }
                AddSegment(block, hasMatrix: false, default, default, resolved);
            }
            finally
            {
                _drawsFill = true;
                _drawsHalo = true;
                _transientCanvas = null;
                _transientConfigure = null;
            }
            return true;
        }

        private static bool HasOutlineOverOtherRuns(TextBlock block)
        {
            IReadOnlyList<FontRun> runs = block.FontRuns;
            for (int i = 0; i < runs.Count && runs.Count > 1; i++)
            {
                if (runs[i].Style.HaloColor != SKColor.Empty)
                {
                    return true;
                }
            }
            return false;
        }

        private void AddBlobRun(SKTextBlobBuilder builder, SKFont font, FontRun run, int glyphStart, int glyphCount, IStyle style,
            float verticalOffset, ParameterizedLetterCustomizationCall? effect, float letterX)
        {
            SKPositionedRunBuffer buffer = builder.AllocatePositionedRun(font, glyphCount);
            buffer.SetGlyphs(run.Glyphs.AsSpan().Slice(glyphStart, glyphCount));
            buffer.SetPositions(run.GlyphPositions.AsSpan().Slice(glyphStart, glyphCount));
            SKTextBlob? blob = builder.Build();
            if (blob == null)
            {
                return;
            }
            BlobRun blobRun = new BlobRun
            {
                Blob = blob,
                Style = style,
                VerticalOffset = verticalOffset,
                BoldStrokeWidth = Content.Fonts.GumFontMapper.GetSyntheticBoldStrokeWidth(font.Embolden, font.Size),
                Embolden = font.Embolden,
                SkewX = font.SkewX,
            };
            if (_transientCanvas != null)
            {
                DrawRun(_transientCanvas, blobRun, _transientConfigure, 0, 0, style.TextColor, style.HaloColor);
                blob.Dispose();
                return;
            }
            blobRun.Bounds = blob.Bounds;
            blobRun.Glyphs = run.Glyphs.AsSpan().Slice(glyphStart, glyphCount).ToArray();
            blobRun.Positions = run.GlyphPositions.AsSpan().Slice(glyphStart, glyphCount).ToArray();
            blobRun.Typeface = run.Typeface;
            blobRun.FontSize = font.Size;
            blobRun.Edging = font.Edging;
            blobRun.Effect = effect;
            blobRun.LetterX = letterX;
            _runs.Add(blobRun);
        }

        private void AddSegment(TextBlock block, bool hasMatrix, SKMatrix matrix, SKPoint offset, TextPaintOptions options)
        {
            int start = _runs.Count;
            SKTextBlobBuilder builder = _builder ??= new SKTextBlobBuilder();
            SKFont font = _font ??= new SKFont();
            // Indexed, since a foreach over the IReadOnlyList boxes its enumerator.
            IReadOnlyList<TextLine> lines = block.Lines;
            for (int l = 0; l < lines.Count; l++)
            {
                TextLine line = lines[l];
                float lineStartX = GetLineStartX(line) + (!hasMatrix && _lineShifts != null && l < _lineShifts.Count ? _lineShifts[l] : 0);
                IReadOnlyList<FontRun> lineRuns = line.Runs;
                for (int r = 0; r < lineRuns.Count; r++)
                {
                    FontRun run = lineRuns[r];
                    if (run.RunKind == FontRunKind.TrailingWhitespace)
                    {
                        continue;
                    }
                    IStyle style = run.Style;
                    if (style.Underline != UnderlineStyle.None || style.StrikeThrough != StrikeThroughStyle.None
                        || style.BackgroundColor != SKColor.Empty || (style.HaloColor != SKColor.Empty && style.HaloBlur > 0))
                    {
                        _isUnsupported = true;
                        return;
                    }
                    if (run.Glyphs.Length == 0)
                    {
                        continue;
                    }

                    float glyphScale = 1;
                    float verticalOffset = 0;
                    if (style.FontVariant == FontVariant.SuperScript)
                    {
                        glyphScale = 0.65f;
                        verticalOffset = -style.FontSize * 0.35f;
                    }
                    else if (style.FontVariant == FontVariant.SubScript)
                    {
                        glyphScale = 0.65f;
                        verticalOffset = style.FontSize * 0.1f;
                    }

                    font.Typeface = run.Typeface;
                    font.Size = style.FontSize * glyphScale;
                    font.Hinting = options.Hinting;
                    font.Edging = style is UnsmoothedStyle ? SKFontEdging.Alias : options.Edging;
                    font.Subpixel = options.SubpixelPositioning;
                    Content.Fonts.GumFontMapper.ApplySyntheticStyle(font, style, run.Typeface);

                    if (!hasMatrix && _effects != null && HasEffectGlyph(run))
                    {
                        // Each glyph of a run holding effect letters is its own blob, so each one moves and
                        // recolors on its own at draw time while the blobs stay cached.
                        for (int g = 0; g < run.Glyphs.Length; g++)
                        {
                            _effects.TryGetValue(run.Clusters[g], out ParameterizedLetterCustomizationCall? effect);
                            AddBlobRun(builder, font, run, g, 1, style, verticalOffset, effect, run.GlyphPositions[g].X - lineStartX);
                        }
                    }
                    else
                    {
                        AddBlobRun(builder, font, run, 0, run.Glyphs.Length, style, verticalOffset, null, 0);
                    }
                }
            }
            if (_transientCanvas != null)
            {
                return;
            }
            _segments.Add(new BlobSegment
            {
                HasMatrix = hasMatrix,
                Matrix = matrix,
                Offset = offset,
                RunStart = start,
                RunCount = _runs.Count - start,
            });
        }
    }

    // The drop shadow is the text drawn a second time, underneath, with its paint tinted to the shadow color and
    // blurred by a mask filter (RichTextKit's TextPaintOptions.ConfigurePaint), so no offscreen layer is needed (#7944).
    private SKMaskFilter? _shadowMaskFilter;
    private (SKColor Color, float Sigma) _shadowPassKey;
    private bool _hasShadowPassKey;
    private TextPaintOptions? _shadowPaintOptions;

    /// <summary>Test hook: always use the offscreen-layer shadow, to compare against the paint-based shadow.</summary>
    internal bool ForceLayerShadow { get; set; }

    /// <summary>Test hook: how many draws composed the shadow through an offscreen layer.</summary>
    internal int LayerShadowDrawCount { get; private set; }

    // A mask filter has one sigma, so unequal X and Y blur (and a non-finite value) keep the layer's drop-shadow filter.
    private bool CanDrawShadowAsPaint =>
        !ForceLayerShadow && DropshadowBlurX == DropshadowBlurY
        && float.IsFinite(global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurX))
        && float.IsFinite(DropshadowOffsetX) && float.IsFinite(DropshadowOffsetY);

    private void DrawShadowPass(SKCanvas canvas, TextBlock block)
    {
        float sigma = global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurX);
        (SKColor, float) key = (DropshadowColor, sigma);
        if (!_hasShadowPassKey || _shadowPassKey != key)
        {
            _shadowMaskFilter?.Dispose();
            _shadowMaskFilter = sigma > 0 ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, sigma) : null;
            _shadowPassKey = key;
            _hasShadowPassKey = true;
        }

        _shadowPaintOptions ??= new TextPaintOptions { ConfigurePaint = ConfigureShadowPaint };
        canvas.Save();
        canvas.Translate(DropshadowOffsetX, DropshadowOffsetY);
        _blobCache.Paint(canvas, block, _shadowPaintOptions);
        canvas.Restore();
    }

    // Keeps the run's own alpha, so translucent text casts a translucent shadow as the layer's drop-shadow filter did.
    private void ConfigureShadowPaint(SKPaint paint, IStyle style, bool isHalo)
    {
        SKColor shadow = DropshadowColor;
        byte alpha = (byte)(shadow.Alpha * paint.Color.Alpha / 255);
        paint.Color = shadow.WithAlpha(alpha);
        paint.MaskFilter = _shadowMaskFilter;
    }

    private SKPaint? _blendOnlyPaint;
    private Gum.RenderingLibrary.Blend? _blendOnlyPaintBlend;

    // The layer paint for the cached-shadow path: the blend alone, rebuilt only when the blend changes.
    private SKPaint GetBlendOnlyPaint()
    {
        if (_blendOnlyPaint == null || _blendOnlyPaintBlend != Blend)
        {
            _blendOnlyPaint ??= new SKPaint();
            _blendOnlyPaint.Reset();
            _blendOnlyPaint.ApplyBlend(Blend!.Value);
            _blendOnlyPaintBlend = Blend;
        }
        return _blendOnlyPaint;
    }

    private void PaintTextBlockCached(SKCanvas canvas, TextBlock block) => _blobCache.Paint(canvas, block, null);

    /// <summary>Paints <paramref name="block"/>, then its scaled or rotated <c>[Custom]</c> letters.</summary>
    private static void PaintTextBlock(SKCanvas canvas, TextBlock block, TextPaintOptions? options)
    {
        block.Paint(canvas, new SKPoint(0, 0), options);
        if (!_transformedLetters.TryGetValue(block, out List<TransformedLetter>? letters))
        {
            return;
        }
        foreach (TransformedLetter letter in letters)
        {
            canvas.Save();
            canvas.Concat(letter.Matrix);
            letter.Block.Paint(canvas, letter.PaintOffset, options);
            canvas.Restore();
        }
    }

    /// <summary>
    /// Splits the text into styled runs according to the inline BBCode variables parsed from the markup
    /// (issue #3679). Plain text (or text with no recognized tags) yields a single run carrying the base
    /// <see cref="GetStyle"/>, so the non-markup path is unchanged. Exposed internally for unit testing.
    /// </summary>
    internal List<StyledTextRun> GetStyledRuns()
    {
        var runs = new List<StyledTextRun>();
        FillStyledRuns(runs);
        return runs;
    }

    /// <summary><see cref="GetStyledRuns"/> into a list the caller owns and reuses, which is cleared first.</summary>
    internal void FillStyledRuns(List<StyledTextRun> runs)
    {
        runs.Clear();

        if (!_hasMarkup || string.IsNullOrEmpty(_layoutText))
        {
            runs.Add(new StyledTextRun(_layoutText ?? string.Empty, GetStyle()));
            return;
        }

        TextMarkupBuffers buffers = MarkupBuffers;
        List<StyledSubstring> substrings = buffers.Substrings;
        buffers.Splitter.GetStyledSubstringsReusing(0, _layoutText, _inlineVariables, substrings);
        if (substrings.Count == 0)
        {
            runs.Add(new StyledTextRun(_layoutText, GetStyle()));
            buffers.TrimToBounds();
            return;
        }

        for (int i = 0; i < substrings.Count; i++)
        {
            StyledSubstring substring = substrings[i];
            var (style, text, letter, isHeightRun) = BuildRunStyle(substring.Substring, substring.Variables);
            runs.Add(new StyledTextRun(text, style, letter, isHeightRun));
        }

        // The runs are built; the split's own runs and lists are not kept for the next change.
        buffers.TrimToBounds();
        AttachLineBreaksToPrecedingRun(runs);
    }

    /// <summary>
    /// RichTextKit sizes a line from every run on it, including the run holding its line-break character. The
    /// splitter puts the break after a line's last run at the start of the NEXT run, so a size-run line would
    /// be measured with the following (plain) run's metrics too and come out taller than on MonoGame and
    /// Raylib (#6459). This moves a run's leading line break onto the preceding run so each line is sized by its
    /// own runs. A run carrying a [Custom] letter transform is left alone, since transforms are keyed by run start.
    /// </summary>
    private static void AttachLineBreaksToPrecedingRun(List<StyledTextRun> runs)
    {
        for (int i = runs.Count - 1; i > 0; i--)
        {
            StyledTextRun run = runs[i];
            StyledTextRun previous = runs[i - 1];
            if (run.Text.Length == 0 || run.Text[0] != '\n' || !run.Letter.IsIdentity || !previous.Letter.IsIdentity)
            {
                continue;
            }

            runs[i - 1] = new StyledTextRun(previous.Text + "\n", previous.Style, isHeightRun: previous.IsHeightRun);
            if (run.Text.Length == 1)
            {
                runs.RemoveAt(i);
            }
            else
            {
                runs[i] = new StyledTextRun(run.Text.Substring(1), run.Style, isHeightRun: run.IsHeightRun);
            }
        }
    }

    /// <summary>
    /// <see cref="GetStyledRuns"/>, sliced to the prefix revealed by <see cref="MaxLettersToShow"/>
    /// (issue #3701) with the same hard line breaks <see cref="GetVisibleWrappedText"/> inserts, so the
    /// typewriter reveal keeps per-run BBCode styling instead of falling back to plain text. Both sources
    /// index into <see cref="_layoutText"/> code-point-for-code-point (a run's text is only ever replaced
    /// code-point-for-code-point by a <c>[Custom]</c> callback, so an emoji becomes one replacement character), so slicing runs
    /// by the visible lines' code-point counts lines up with the correct styled content. Exposed internally for unit
    /// testing.
    /// </summary>
    /// <param name="fullBlock">The full layout, whose line breaks the runs are fit to (see <see cref="FitRunsToLines"/>);
    /// the cached block when null.</param>
    internal List<StyledTextRun> GetVisibleStyledRuns(TextBlock? fullBlock = null)
    {
        var result = new List<StyledTextRun>();
        FillVisibleStyledRuns(fullBlock, result, new List<StyledTextRun>(), new List<StyledTextRun>());
        return result;
    }

    /// <summary><see cref="GetVisibleStyledRuns"/> into <paramref name="result"/>, which is cleared first, with the two lists the runs
    /// are built and fit in passed in so a reveal that advances every frame builds no list.</summary>
    private void FillVisibleStyledRuns(TextBlock? fullBlock, List<StyledTextRun> result, List<StyledTextRun> sourceRuns, List<StyledTextRun> fittedRuns)
    {
        TextMarkupBuffers buffers = MarkupBuffers;
        List<string> fullWrapped = WrappedText;
        List<int> visibleLengths = buffers.VisibleLineLengths;
        FillVisibleLineLengths(visibleLengths);
        FillStyledRuns(sourceRuns);
        List<StyledTextRun> fullRuns = sourceRuns;
        if (FitsRunsPerLine)
        {
            fullRuns = FitRunsToLines(sourceRuns, fullBlock ?? GetCachedTextBlock(), fittedRuns, buffers.LineRuns);
        }
        result.Clear();

        int runIndex = 0;
        int runOffset = 0;

        for (int lineIndex = 0; lineIndex < visibleLengths.Count; lineIndex++)
        {
            string wrappedLine = fullWrapped[lineIndex];
            int visibleLength = visibleLengths[lineIndex];
            int remaining = CountCodePoints(wrappedLine, visibleLength);
            Style? lineStyle = null;
            while (remaining > 0 && runIndex < fullRuns.Count)
            {
                StyledTextRun run = fullRuns[runIndex];
                if (runOffset >= run.Text.Length)
                {
                    runIndex++;
                    runOffset = 0;
                    continue;
                }

                // Counted in code points, as the layout's lines are: a [Custom] replacement is one character per code point,
                // so a replaced emoji is one char in the run but two in the line.
                int take = 0;
                int codePointsTaken = 0;
                while (runOffset + take < run.Text.Length && codePointsTaken < remaining)
                {
                    take += CodePointLength(run.Text, runOffset + take);
                    codePointsTaken++;
                }
                string text = run.Text.Substring(runOffset, take);
                result.Add(new StyledTextRun(text, run.Style, run.Letter, run.IsHeightRun));
                lineStyle = run.Style;

                runOffset += take;
                remaining -= codePointsTaken;
                if (runOffset >= run.Text.Length)
                {
                    runIndex++;
                    runOffset = 0;
                }
            }

            // A line ending in a hard break already carries its '\n'; a second one would add an empty line (#6484).
            if (lineIndex < visibleLengths.Count - 1 && !(visibleLength > 0 && wrappedLine[visibleLength - 1] == '\n'))
            {
                // The break sizes the line it ends (see AttachLineBreaksToPrecedingRun), so it takes that line's style.
                Style breakStyle = lineStyle ?? (runIndex < fullRuns.Count ? fullRuns[runIndex].Style : GetStyle());
                result.Add(new StyledTextRun("\n", breakStyle));
            }
        }
    }

    /// <summary>
    /// RichTextKit multiplies a run's own height by <see cref="Style.LineHeight"/>, but a size run
    /// ([FontScale]/[FontSize]) is an absolute size that <see cref="LineHeightMultiplier"/> must not multiply
    /// (#6459). The multiplier that makes the run's line <see cref="TextLineHeight.Compute"/> - the larger of
    /// the multiplied base and the run - which is 1 for a run at least as tall as the multiplied base and
    /// grows the line to the multiplied base for a smaller one, as on MonoGame and Raylib.
    /// </summary>
    /// <param name="runScale">The run's size in base-line units: its pixel size over <see cref="FontSize"/>.</param>
    private float GetSizeRunLineHeightMultiplier(float runScale)
    {
        if (runScale <= 0 || float.IsNaN(runScale) || float.IsInfinity(runScale))
        {
            return LineHeightMultiplier;
        }

        return TextLineHeight.Compute(1, FontScale, LineHeightMultiplier, runScale) / runScale;
    }

    /// <summary>The unmultiplied vertical metrics RichTextKit lays a run out with: ascent as a positive distance
    /// above the baseline, descent below it, and the font's leading.</summary>
    private readonly record struct FontLineMetrics(float Ascent, float Descent, float Leading)
    {
        public float TextHeight => Ascent + Descent;

        public bool IsValid => TextHeight > 0;

        /// <summary>The extra space RichTextKit adds above and below the glyphs for <paramref name="lineHeight"/>.</summary>
        public float HalfLeadingFor(float lineHeight) => (lineHeight - 1) * TextHeight / 2 + Leading / 2;

        /// <summary>The distance from the line top to the baseline.</summary>
        public float TopFor(float lineHeight) => Ascent + HalfLeadingFor(lineHeight);

        /// <summary>The distance from the baseline to the line bottom, which RichTextKit never lets go above the baseline.</summary>
        public float BottomFor(float lineHeight) => System.Math.Max(0, Descent + HalfLeadingFor(lineHeight));

        /// <summary>The <see cref="Style.LineHeight"/> that puts the run's top at <paramref name="top"/>.</summary>
        public float LineHeightForTop(float top) => 1 + (2 * (top - Ascent) - Leading) / TextHeight;

        /// <summary>The <see cref="Style.LineHeight"/> that puts the run's bottom at <paramref name="bottom"/> (above 0).</summary>
        public float LineHeightForBottom(float bottom) => 1 + (2 * (bottom - Descent) - Leading) / TextHeight;

        /// <summary>The height of one line of this font at a <see cref="Style.LineHeight"/> of 1.</summary>
        public float PlainHeight => TextHeight + Leading;

        /// <summary>The <see cref="Style.LineHeight"/> that makes the run's own line exactly <paramref name="height"/> tall.</summary>
        public float LineHeightForHeight(float height)
        {
            // Shrinking a line far enough pushes its bottom (descent plus half the extra leading) above the
            // baseline, where RichTextKit stops at the baseline and only the top keeps shrinking.
            return height >= Ascent - Descent
                ? (height - Leading) / TextHeight
                : LineHeightForTop(height);
        }
    }

    private readonly record struct FontLineMetricsKey(string? Family, float Size, int Weight, bool Italic);

    private readonly record struct StringWidthKey(FontLineMetricsKey Font, string Text);

    /// <summary>The metrics probed so far for one font mapper. Guarded by its own lock.</summary>
    private sealed class FontLineMetricsCache
    {
        public readonly Dictionary<FontLineMetricsKey, FontLineMetrics> Entries = new();
        public readonly Dictionary<FontLineMetricsKey, int> RawLineHeights = new();
        public readonly Dictionary<StringWidthKey, float> StringWidths = new();
        public int RegistrationVersion;

        /// <summary>Drops every entry when a font was registered since they were stored. Call with the lock held.</summary>
        public void DropEntriesIfFontsWereRegistered()
        {
            int version = Content.Fonts.GumFontMapper.RegistrationVersion;
            if (RegistrationVersion != version)
            {
                Entries.Clear();
                RawLineHeights.Clear();
                StringWidths.Clear();
                RegistrationVersion = version;
            }
        }
    }

    // The metrics depend only on the font a style resolves to, so one probe per distinct font serves every
    // rebuild and every typewriter frame. The cache belongs to the font mapper (weakly, so a replaced mapper and
    // its entries go away) and is dropped when a font is registered again, since the same family name may then
    // resolve to a different font. The key is the style's own values, so a lookup resolves no typeface and
    // allocates nothing.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<FontMapper, FontLineMetricsCache> _fontLineMetricsCaches = new();
    private const int MaxCachedFontLineMetrics = 256;
    private static int _fontLineMetricsProbeCount;

    /// <summary>How many one-glyph probes have been laid out, so tests can assert a font is probed once.</summary>
    internal static int FontLineMetricsProbeCount => System.Threading.Volatile.Read(ref _fontLineMetricsProbeCount);

    private static FontLineMetrics GetFontLineMetrics(Style style) =>
        GetFontLineMetrics(new FontLineMetricsKey(style.FontFamily, style.FontSize, style.FontWeight, style.FontItalic));

    private static FontLineMetrics GetFontLineMetrics(FontLineMetricsKey key)
    {
        FontLineMetricsCache cache = _fontLineMetricsCaches.GetValue(FontMapper.Default, static _ => new FontLineMetricsCache());
        lock (cache)
        {
            cache.DropEntriesIfFontsWereRegistered();

            if (cache.Entries.TryGetValue(key, out FontLineMetrics cached))
            {
                return cached;
            }

            FontLineMetrics metrics = ProbeFontLineMetrics(key);
            if (cache.Entries.Count >= MaxCachedFontLineMetrics)
            {
                cache.Entries.Clear();
            }
            cache.Entries[key] = metrics;
            return metrics;
        }
    }

    /// <summary>
    /// The height of a plain line of the font in <paramref name="key"/>, in whole pixels, as <see cref="LineHeightInPixels"/>
    /// reports it: a probe of "My" at the default line height, ceiled, or <paramref name="fallbackSize"/> when the
    /// probe lays out no line. Probed once per font; the entries go with the other font metrics.
    /// </summary>
    private static int GetRawLineHeight(FontLineMetricsKey key, float fallbackSize)
    {
        FontLineMetricsCache cache = _fontLineMetricsCaches.GetValue(FontMapper.Default, static _ => new FontLineMetricsCache());
        lock (cache)
        {
            cache.DropEntriesIfFontsWereRegistered();

            if (cache.RawLineHeights.TryGetValue(key, out int cached))
            {
                return cached;
            }

            var probe = new TextBlock();
            probe.AddText("My", new Style()
            {
                FontFamily = key.Family,
                FontSize = key.Size,
                FontWeight = key.Weight,
                FontItalic = key.Italic,
            });
            if (probe.Lines.Count == 0)
            {
                // The fallback depends on the Text's FontSize rather than the font, so it is never stored.
                return (int)MathF.Ceiling(fallbackSize);
            }

            int height = (int)MathF.Ceiling(probe.Lines[0].Height);
            if (cache.RawLineHeights.Count >= MaxCachedFontLineMetrics)
            {
                cache.RawLineHeights.Clear();
            }
            cache.RawLineHeights[key] = height;
            return height;
        }
    }

    private static FontLineMetrics ProbeFontLineMetrics(FontLineMetricsKey key)
    {
        System.Threading.Interlocked.Increment(ref _fontLineMetricsProbeCount);

        // Measured at the default line height of 1, whatever the style's own is.
        var probe = new TextBlock();
        probe.AddText("x", new Style()
        {
            FontFamily = key.Family,
            FontSize = key.Size,
            FontWeight = key.Weight,
            FontItalic = key.Italic,
        });
        return probe.FontRuns.Count == 0
            ? default
            : new FontLineMetrics(-probe.FontRuns[0].Ascent, probe.FontRuns[0].Descent, probe.FontRuns[0].Leading);
    }

    /// <summary>
    /// RichTextKit gives a line the height <c>(ascent + descent) * LineHeight + leading</c> (the leading is not
    /// multiplied), and never lets the descent side go negative, so setting <see cref="Style.LineHeight"/> to
    /// <paramref name="lineHeightFactor"/> lands a little off <c>factor * plainLineHeight</c> (1.486 instead of
    /// 1.5 plain lines at 1.5) (#6467). This returns the <see cref="Style.LineHeight"/> that makes the line exactly
    /// <paramref name="lineHeightFactor"/> times the plain line height of <paramref name="style"/>, matching the
    /// other runtimes. A factor of 1 is already exact and is returned untouched.
    /// </summary>
    /// <param name="font">The run's font.</param>
    /// <param name="lineHeightFactor">The wanted line height in plain lines of <paramref name="font"/>.</param>
    private static float GetLeadingCompensatedLineHeight(FontLineMetricsKey font, float lineHeightFactor)
    {
        if (lineHeightFactor == 1 || float.IsNaN(lineHeightFactor) || float.IsInfinity(lineHeightFactor))
        {
            return lineHeightFactor;
        }

        FontLineMetrics metrics = GetFontLineMetrics(font);
        if (!metrics.IsValid)
        {
            return lineHeightFactor;
        }

        return metrics.LineHeightForHeight(lineHeightFactor * metrics.PlainHeight);
    }

    /// <summary>The number of UTF-16 chars of the code point at <paramref name="index"/>, counted the way the layout counts
    /// them: a high surrogate and the char after it are one code point (an emoji; a lone high surrogate takes its neighbor
    /// with it), else 1. The line mapping must follow this rule or WrappedText loses the end of a malformed text.</summary>
    private static int CodePointLength(string text, int index) =>
        char.IsHighSurrogate(text[index]) && index + 1 < text.Length ? 2 : 1;

    private static int CountCodePoints(string text) => CountCodePoints(text, text.Length);

    /// <summary>The code points in the first <paramref name="length"/> chars of <paramref name="text"/>, counted as the whole
    /// text would count them (a high surrogate at the end of the prefix takes the char after it).</summary>
    private static int CountCodePoints(string text, int length)
    {
        int count = 0;
        for (int i = 0; i < length; i += CodePointLength(text, i))
        {
            count++;
        }
        return count;
    }

    /// <summary>
    /// Sizes every line of a text with a size or font run on its own (#6475). A run's <see cref="Style.LineHeight"/>
    /// applies to every line the run reaches, and a line takes its top and its bottom from whichever of its runs
    /// reaches furthest, so one factor per run cannot make each line <see cref="TextLineHeight.Combine"/> of the
    /// multiplied base and the tallest size or font run on it (that run's own plain line, never multiplied, as on
    /// MonoGame). This splits the runs at the line breaks of <paramref name="layout"/> (laid out from the same runs, so the breaks are where the glyphs land; a line height never moves them) and
    /// fits each line: its tallest font is set to the line's height, and every other run on the line is lowered
    /// until it reaches no higher and no lower than that one.
    /// </summary>
    private List<StyledTextRun> FitRunsToLines(List<StyledTextRun> runs, TextBlock layout, List<StyledTextRun> result, List<StyledTextRun> lineRuns)
    {
        IReadOnlyList<TextLine> lines = layout.Lines;
        if (lines.Count < 1)
        {
            return runs;
        }

        FontLineMetrics baseMetrics = GetFontLineMetrics(GetStyle());
        if (!baseMetrics.IsValid)
        {
            return runs;
        }

        result.Clear();
        lineRuns.Clear();
        int lineIndex = 0;
        int lineEnd = lines[0].Start + lines[0].Length;
        int position = 0;
        foreach (StyledTextRun run in runs)
        {
            int charIndex = 0;
            while (charIndex < run.Text.Length)
            {
                while (position >= lineEnd && lineIndex < lines.Count - 1)
                {
                    FitLine(lineRuns, baseMetrics, result);
                    lineIndex++;
                    lineEnd = lines[lineIndex].Start + lines[lineIndex].Length;
                }

                // The last line also takes anything a MaxLines/MaxHeight truncation left off the block.
                int codePointsLeft = lineIndex == lines.Count - 1 ? int.MaxValue : lineEnd - position;
                int pieceStart = charIndex;
                while (charIndex < run.Text.Length && codePointsLeft > 0)
                {
                    charIndex += CodePointLength(run.Text, charIndex);
                    codePointsLeft--;
                    position++;
                }

                lineRuns.Add(new StyledTextRun(run.Text.Substring(pieceStart, charIndex - pieceStart), run.Style, run.Letter, run.IsHeightRun));
            }
        }

        FitLine(lineRuns, baseMetrics, result);
        return result;
    }

    /// <summary>Gives the runs of one line the line heights described on <see cref="FitRunsToLines"/>, adding them
    /// to <paramref name="result"/>, and clears <paramref name="lineRuns"/>.</summary>
    private void FitLine(List<StyledTextRun> lineRuns, FontLineMetrics baseMetrics, List<StyledTextRun> result)
    {
        float tallestHeightRun = 0;
        FontLineMetrics tallest = default;
        foreach (StyledTextRun run in lineRuns)
        {
            FontLineMetrics metrics = GetFontLineMetrics(run.Style);
            if (run.IsHeightRun)
            {
                tallestHeightRun = System.Math.Max(tallestHeightRun, metrics.PlainHeight);
            }
            if (metrics.PlainHeight > tallest.PlainHeight)
            {
                tallest = metrics;
            }
        }

        float lineHeight = TextLineHeight.Combine(LineHeightMultiplier * baseMetrics.PlainHeight, tallestHeightRun);
        bool canFit = tallest.IsValid && lineHeight > 0 && !float.IsNaN(lineHeight) && !float.IsInfinity(lineHeight);
        float tallestLineHeight = canFit ? tallest.LineHeightForHeight(lineHeight) : 1;
        float top = tallest.TopFor(tallestLineHeight);
        float bottom = tallest.BottomFor(tallestLineHeight);

        foreach (StyledTextRun run in lineRuns)
        {
            FontLineMetrics metrics = GetFontLineMetrics(run.Style);
            float runLineHeight = !canFit || !metrics.IsValid ? run.Style.LineHeight
                : metrics == tallest ? tallestLineHeight
                : System.Math.Min(metrics.LineHeightForTop(top), metrics.LineHeightForBottom(bottom));
            result.Add(new StyledTextRun(run.Text, WithLineHeight(run.Style, runLineHeight), run.Letter, run.IsHeightRun));
        }

        lineRuns.Clear();
    }

    /// <summary>A copy of a style built by <see cref="BuildRunStyle"/> with another <see cref="Style.LineHeight"/>.</summary>
    private Style WithLineHeight(Style style, float lineHeight)
    {
        RunStyle runStyle = (RunStyle)style;
        return GetCachedStyle(new StyleKey(
            style.FontFamily, style.FontSize, style.FontItalic, style.FontWeight, lineHeight,
            UseFontSmoothing: style is not UnsmoothedStyle, style.LetterSpacing, runStyle.Colors));
    }

    /// <summary>The values of a <see cref="Style"/> this Text builds. Colors and outline are kept as where they come
    /// from, not as values, so a change of the Text's color or outline recolors the style instead of building another.</summary>
    private readonly record struct StyleKey(string? FontFamily, float FontSize, bool FontItalic,
        int FontWeight, float LineHeight, bool UseFontSmoothing, float LetterSpacing, RunColors Colors);

    /// <summary>
    /// Where a run's text color and outline come from: each color channel and the outline thickness are the run's
    /// own (a BBCode tag or a [Custom] callback) or -1 to follow the Text's <see cref="Color"/> and
    /// <see cref="OutlineThickness"/>. The outline width is scaled by the run's GlobalTextScale and FontScale.
    /// </summary>
    private readonly record struct RunColors(short Red, short Green, short Blue, short Alpha, int OutlineThickness,
        float GlobalTextScale, float FontScale);

    /// <summary>
    /// A style this Text builds. RichTextKit reads a style's text color and halo only when it paints, and keeps runs
    /// apart by style object, so the Text's color and outline setters recolor these in place and keep the laid-out
    /// block and its cached blobs (#8738).
    /// </summary>
    private class RunStyle : Style
    {
        public RunColors Colors;

        public void ApplyColors(SKColor baseColor, int baseOutlineThickness, SKColor outlineColor)
        {
            RunColors c = Colors;
            TextColor = new SKColor(
                c.Red < 0 ? baseColor.Red : (byte)c.Red,
                c.Green < 0 ? baseColor.Green : (byte)c.Green,
                c.Blue < 0 ? baseColor.Blue : (byte)c.Blue,
                c.Alpha < 0 ? baseColor.Alpha : (byte)c.Alpha);
            int outlineThickness = c.OutlineThickness < 0 ? baseOutlineThickness : c.OutlineThickness;
            // HaloWidth is a stroke centered on the glyph edge, so at width N the fill covers the
            // inner half and only ~N/2 shows -- doubled here so the requested thickness shows in
            // full outward. That doubling used to hit RichTextKit's hardcoded miter join and spike
            // at acute vertices, which is why this used to be a separate whole-image recolor+dilate
            // pass instead; the join is now a vendored round-join fix (issue #4068), so the native
            // per-run halo is used directly, which is also what makes per-run [OutlineThickness]
            // possible (issue #4037) -- RichTextKit paints per-run halo natively in one pass.
            // The thickness is stretched by the scale the glyphs get (GlobalTextScale and the run's FontScale)
            // and not by FontSize, as on MonoGame and Raylib where the outline is baked into the font (#6669).
            HaloWidth = outlineThickness > 0 ? outlineThickness * 2f * c.GlobalTextScale * c.FontScale : 0f;
            // RichTextKit's halo gate (`Style.HaloColor != SKColor.Empty`) ignores HaloWidth, and a
            // Stroke-style SKPaint with StrokeWidth 0 draws as a 1px hairline instead of nothing -- so
            // passing OutlineColor through unconditionally drew a thin outline on every glyph whenever
            // OutlineColor was non-transparent, even with no outline requested (issue #4077 follow-up).
            // Suppress to Empty whenever there's no actual outline thickness.
            HaloColor = outlineThickness > 0 ? outlineColor : SKColor.Empty;
        }
    }

    /// <summary>
    /// The style of a run drawn with hard (aliased) glyph edges (#8344). RichTextKit's Style has no edging, and its
    /// <see cref="TextPaintOptions.Edging"/> covers a whole block, so the type marks the run and the cached blobs
    /// give it <see cref="SKFontEdging.Alias"/>.
    /// </summary>
    private sealed class UnsmoothedStyle : RunStyle
    {
    }

    // Text that changes every frame builds the same few styles again on each change, so they are kept by value and
    // shared by the blocks built from them (#7818). Only the color and outline of a kept style change, and every
    // block holding it is recolored together.
    private Dictionary<StyleKey, RunStyle> _styleCache = new();
    private const int MaxCachedStyles = 64;

    private Style GetCachedStyle(StyleKey key)
    {
        if (_styleCache.TryGetValue(key, out RunStyle? cached))
        {
            // A kept style no live block holds missed the recolor of the last color or outline change.
            cached.ApplyColors(_color, _outlineThickness, _outlineColor);
            return cached;
        }

        if (_styleCache.Count >= MaxCachedStyles)
        {
            _styleCache.Clear();
        }

        RunStyle style = key.UseFontSmoothing ? new RunStyle() : new UnsmoothedStyle();
        style.FontFamily = key.FontFamily;
        style.FontSize = key.FontSize;
        style.FontItalic = key.FontItalic;
        style.FontWeight = key.FontWeight;
        style.LineHeight = key.LineHeight;
        style.LetterSpacing = key.LetterSpacing;
        style.Colors = key.Colors;
        style.ApplyColors(_color, _outlineThickness, _outlineColor);
        _styleCache[key] = style;
        return style;
    }

    /// <summary>
    /// Applies a changed <see cref="Color"/>, <see cref="OutlineThickness"/> or <see cref="OutlineColor"/> to the
    /// styles of the cached block, keeping its layout and cached blobs (#8738). The reveal block is built from the same
    /// kept styles. A [Custom] callback, which is handed the color, runs again on the next draw, fetching its styles
    /// through <see cref="GetCachedStyle"/>, and lays the text out again if its answer changed.
    /// </summary>
    private void OnColorsChanged()
    {
        if (_cachedTextBlock == null)
        {
            return;
        }
        IReadOnlyList<FontRun> runs = _cachedTextBlock.FontRuns;
        for (int i = 0; i < runs.Count; i++)
        {
            if (runs[i].Style is RunStyle style)
            {
                style.ApplyColors(_color, _outlineThickness, _outlineColor);
            }
        }
    }

    /// <summary>
    /// Builds the RichTextKit <see cref="Style"/> for one run: the base font/color/weight/italic from
    /// this Text's properties, overridden by the run's inline BBCode <paramref name="variables"/>
    /// (Font, Color / Red / Green / Blue / Alpha, FontSize, FontScale, IsBold, IsItalic). A <c>[Custom]</c> variable
    /// (issue #3692) additionally resolves its callback against <see cref="Customizations"/> /
    /// <see cref="ContextCustomizations"/> and can override the color, substitute the run's text (via
    /// <see cref="LetterCustomization.ReplacementCharacter"/>), and produce a glyph offset the caller
    /// applies after layout. A null or empty <paramref name="variables"/> reproduces <see cref="GetStyle"/>
    /// exactly.
    /// </summary>
    private (Style Style, string Text, LetterDrawTransform Letter, bool IsHeightRun) BuildRunStyle(string runText, List<InlineVariable>? variables)
    {
        var color = this.Color;
        string? fontFamily = EffectiveFontFamily;
        float fontSizePixels = FontSize;
        float fontScale = FontScale;
        bool italic = this.IsItalic;
        int weight = (int)(400 * BoldWeight);
        // The run's own color channels and outline thickness, or -1 where the Text's apply (RunColors).
        short red = -1, green = -1, blue = -1, alpha = -1;
        int outlineThickness = -1;
        bool useFontSmoothing = UseFontSmoothing;
        LetterDrawTransform letter = LetterDrawTransform.Identity;
        string text = runText;
        bool isSizeRun = false;
        bool isFontRun = false;

        if (variables != null)
        {
            foreach (var variable in variables)
            {
                switch (variable.VariableName)
                {
                    case "Font":
                        fontFamily = (string)variable.Value;
                        isFontRun = true;
                        break;
                    case "Color":
                        if (variable.Value is System.Drawing.Color drawingColor)
                        {
                            color = new SKColor(drawingColor.R, drawingColor.G, drawingColor.B, drawingColor.A);
                            red = color.Red;
                            green = color.Green;
                            blue = color.Blue;
                            alpha = color.Alpha;
                        }
                        break;
                    case "Red":
                        color = new SKColor((byte)variable.Value, color.Green, color.Blue, color.Alpha);
                        red = color.Red;
                        break;
                    case "Green":
                        color = new SKColor(color.Red, (byte)variable.Value, color.Blue, color.Alpha);
                        green = color.Green;
                        break;
                    case "Blue":
                        color = new SKColor(color.Red, color.Green, (byte)variable.Value, color.Alpha);
                        blue = color.Blue;
                        break;
                    case "Alpha":
                        color = color.WithAlpha((byte)variable.Value);
                        alpha = color.Alpha;
                        break;
                    case "FontSize":
                        fontSizePixels = (float)variable.Value;
                        isSizeRun = true;
                        break;
                    case "FontScale":
                        fontScale = (float)variable.Value;
                        isSizeRun = true;
                        break;
                    case "IsBold":
                        weight = (bool)variable.Value ? 700 : (int)(400 * BoldWeight);
                        break;
                    case "IsItalic":
                        italic = (bool)variable.Value;
                        break;
                    case "OutlineThickness":
                        outlineThickness = (int)variable.Value;
                        break;
                    case "UseFontSmoothing":
                        useFontSmoothing = (bool)variable.Value;
                        break;
                    case "Custom":
                        if (variable.Value is ParameterizedLetterCustomizationCall { BuiltInEffect: not null })
                        {
                            // A built-in effect is applied at draw time from the glyph's laid-out position
                            // (BlockBlobCache), so it changes neither the style nor the layout.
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
                                        XOffset = letter.XOffset,
                                        YOffset = letter.YOffset,
                                        Color = System.Drawing.Color.FromArgb(color.Alpha, color.Red, color.Green, color.Blue),
                                        ScaleX = letter.ScaleX,
                                        ScaleY = letter.ScaleY,
                                    };
                                    response = contextFunction(call.CharacterIndex, call.TextBlock, context);
                                }
                                else
                                {
                                    response = function!(call.CharacterIndex, call.TextBlock);
                                }

                                letter = letter.With(response);
                                if (response.Color != null)
                                {
                                    var c = response.Color.Value;
                                    color = new SKColor(c.R, c.G, c.B, c.A);
                                    red = c.R;
                                    green = c.G;
                                    blue = c.B;
                                    alpha = c.A;
                                }
                                if (response.ReplacementCharacter != null)
                                {
                                    text = response.ReplacementCharacter.Value.ToString();
                                }
                            }
                        }
                        break;
                }
            }
        }

        float scaledFontSize = fontSizePixels * (float)GlobalTextScale * fontScale;

        // Style.LineHeight multiplies a run's ascent and descent but not its leading, so the factor is
        // adjusted until the line is exactly the multiplier times a plain line of this run (#6467). In text with a
        // size or font run, every factor is replaced line by line in FitRunsToLines (#6475).
        float lineHeight = isSizeRun
            ? GetSizeRunLineHeightMultiplier(fontSizePixels * fontScale / FontSize)
            : GetLeadingCompensatedLineHeight(new FontLineMetricsKey(fontFamily, scaledFontSize, weight, italic), LineHeightMultiplier);

        Style style = GetCachedStyle(new StyleKey(
            fontFamily,
            scaledFontSize,
            italic,
            weight,
            lineHeight,
            useFontSmoothing,
            // Stretched by the scale the glyphs get, as MonoGame spaces a [FontScale] run at its scale.
            _letterSpacing * (float)GlobalTextScale * fontScale,
            new RunColors(red, green, blue, alpha, outlineThickness, (float)GlobalTextScale, fontScale)));

        return (style, text, letter, isSizeRun || isFontRun);
    }

    /// <summary>
    /// Re-parses <see cref="mRawText"/> into BBCode inline-styling state (issue #3679): sets
    /// <see cref="_hasMarkup"/>, the tag-stripped <see cref="_layoutText"/> the TextBlock is built from,
    /// and <see cref="_inlineVariables"/>. Plain text (no recognized tags) leaves _layoutText equal to
    /// mRawText so the render/measure path is byte-for-byte unchanged. Called whenever RawText changes.
    /// </summary>
    // Control characters become spaces one for one (so indexes into RawText still line up) to match
    // MonoGame's blank glyph (#6835). A tab is kept: RichTextKit gives it its own tab stop.
    // Callers have already turned "\r\n" into "\n", so a "\r\n" left here (from "\r\r\n") would be
    // read by RichTextKit as one character; blank its '\r' so the length stays one per char (#6991).
    private static string? BlankControlCharacters(string? text) =>
        text == null ? null : ControlCharacterBlanker.Blank(text, expandTabs: false).Replace("\r\n", " \n");

    /// <summary>
    /// Parses <see cref="RawText"/> again although it did not change, for tags whose value comes from outside the
    /// string (a design token). The caller lays the element out.
    /// </summary>
    internal void ReparseMarkup()
    {
        ParseMarkup();
        _cachedTextBlock = null;
    }

    private void ParseMarkup()
    {
        ParseMarkupCore();

        // The one exit of every parse (plain, empty, no recognized tag, or markup): what the parse left is brought down to
        // its bound, and a text without tags keeps none of the last one's. A Text that never had markup has no buffers to create.
        if (_hasMarkup)
        {
            _markupBuffers?.TrimToBounds();
        }
        else
        {
            _markupBuffers?.DiscardParse();
        }

        if (_inlineVariables.Capacity > TextMarkupBuffers.MaxRetainedRuns)
        {
            _inlineVariables.Capacity = _inlineVariables.Count;
        }
    }

    private void ParseMarkupCore()
    {
        _inlineVariables.Clear();
        _hasHeightRun = false;
        _hasCustomRun = false;
        _effectLetters = null;
        _hasCustomRunsThisDraw = false;
        _customRunsAtLayout.Clear();
        ParsedBbCodeTags = null;

        if (!_isBbCodeEnabled || string.IsNullOrEmpty(mRawText) || mRawText.IndexOf('[') < 0)
        {
            _hasMarkup = false;
            // CRLF counts as one character everywhere (#6991), as on MonoGame/Raylib.
            _layoutText = BlankControlCharacters(mRawText?.Replace("\r\n", "\n"));
            return;
        }

        // [Glyph=...] tags become their character first, as in the MonoGame/Raylib SetBbCodeText path.
        string withGlyphs = BbCodeParser.ReplaceGlyphTags(mRawText);

        // The rendering/wrapping code ignores '\r', so normalize CRLF to LF before computing indexes,
        // mirroring the MonoGame/Raylib SetBbCodeText path. Parsing and stripping from the same
        // normalized string keeps InlineVariable indexes aligned with the layout text.
        var normalized = withGlyphs.Replace("\r\n", "\n");
        TextMarkupBuffers buffers = MarkupBuffers;
        List<FoundTag> tags = buffers.Tags;
        BbCodeParser.Parse(normalized, SupportedTags, tags, buffers.ActiveTags);
        ParsedBbCodeTags = tags;
        if (tags.Count == 0)
        {
            _hasMarkup = false;
            _layoutText = BlankControlCharacters(normalized);
            return;
        }

        _hasMarkup = true;
        _layoutText = BlankControlCharacters(BbCodeParser.RemoveTags(normalized, tags, ref buffers.SortScratch, buffers.Builder));
        BuildInlineVariables(BbCodeFontStacks.ExpandTags(tags, FindState));
        foreach (InlineVariable variable in _inlineVariables)
        {
            _hasHeightRun |= variable.VariableName == "FontSize" || variable.VariableName == "FontScale" || variable.VariableName == "Font";
            if (variable.Value is ParameterizedLetterCustomizationCall { BuiltInEffect: not null } effectCall)
            {
                // Effects never change layout, so the blob cache draws them; they are not re-run as [Custom] letters.
                (_effectLetters ??= new())[CountCodePoints(_layoutText!, variable.StartIndex)] = effectCall;
            }
            else
            {
                _hasCustomRun |= variable.VariableName == "Custom";
            }
        }
    }

    /// <summary>
    /// Converts the parsed BBCode <paramref name="tags"/> into <see cref="_inlineVariables"/> keyed by
    /// their character range in the stripped <see cref="_layoutText"/>. Each supported tag maps to a
    /// value the shared <see cref="StyledSubstringSplitter"/> and <see cref="BuildRunStyle"/> understand:
    /// Font -> resolved family-name string (via <see cref="Content.Fonts.GumFontMapper.ResolveFontFamily"/>),
    /// Color -> System.Drawing.Color, Red/Green/Blue/Alpha -> byte, FontSize -> float, FontScale -> float,
    /// IsBold/IsItalic -> bool, OutlineThickness -> int. Tags whose argument fails to parse are skipped
    /// (rendered with base style).
    /// </summary>
    private void BuildInlineVariables(List<FoundTag> tags)
    {
        foreach (var tag in tags)
        {
            var argument = tag.Open.Argument;
            string variableName;
            object? value;
            InlineVariable slot = MarkupBuffers.GetInlineVariable(_inlineVariables.Count);
            object? existing = slot.Value;

            // Every tag that was parsed is in SupportedTags, so Name is the PascalCase spelling listed there.
            switch (tag.Name)
            {
                case "Font":
                    variableName = "Font";
                    value = string.IsNullOrEmpty(argument)
                        ? null
                        : Content.Fonts.GumFontMapper.ResolveFontFamily(useCustomFont: false, customFontFile: null, font: argument);
                    break;
                case "Color":
                    variableName = "Color";
                    System.Drawing.Color? parsedColor = BbCodeFontStacks.ParseColor(argument);
                    value = parsedColor.HasValue ? Box(existing, parsedColor.Value) : null;
                    break;
                case "Red":
                    variableName = "Red";
                    value = byte.TryParse(argument, out var red) ? Box(existing, red) : null;
                    break;
                case "Alpha":
                    variableName = "Alpha";
                    value = byte.TryParse(argument, out var alpha) ? Box(existing, alpha) : null;
                    break;
                case "Green":
                    variableName = "Green";
                    value = byte.TryParse(argument, out var green) ? Box(existing, green) : null;
                    break;
                case "Blue":
                    variableName = "Blue";
                    value = byte.TryParse(argument, out var blue) ? Box(existing, blue) : null;
                    break;
                case "FontSize":
                    variableName = "FontSize";
                    value = float.TryParse(argument, NumberStyles.Float, CultureInfo.InvariantCulture, out var size)
                        ? Box(existing, size)
                        : null;
                    break;
                case "FontScale":
                    variableName = "FontScale";
                    value = float.TryParse(argument, NumberStyles.Float, CultureInfo.InvariantCulture, out var scale)
                        ? Box(existing, scale)
                        : null;
                    break;
                case "IsBold":
                    variableName = "IsBold";
                    value = bool.TryParse(argument, out var bold) ? Box(existing, bold) : null;
                    break;
                case "IsItalic":
                    variableName = "IsItalic";
                    value = bool.TryParse(argument, out var italic) ? Box(existing, italic) : null;
                    break;
                case "UseFontSmoothing":
                    variableName = "UseFontSmoothing";
                    value = bool.TryParse(argument, out var smoothing) ? Box(existing, smoothing) : null;
                    break;
                case "OutlineThickness":
                    variableName = "OutlineThickness";
                    value = int.TryParse(argument, NumberStyles.Integer, CultureInfo.InvariantCulture, out var outlineThickness)
                        ? Box(existing, outlineThickness)
                        : null;
                    break;
                case "Wave":
                case "Shake":
                case "Tornado":
                case "Fade":
                case "Rainbow":
                case "Pulse":
                    {
                        // One InlineVariable per letter, as for [Custom] and as on MonoGame/raylib.
                        Gum.Wireframe.BbCodeTextEffect? effect = Gum.Wireframe.BbCodeTextEffect.Create(tag.Name, argument);
                        int startStripped = tag.Open.StartStrippedIndex;
                        int length = tag.Close.StartStrippedIndex - startStripped;
                        if (effect != null && !string.IsNullOrEmpty(_layoutText) && length > 0 && startStripped + length <= _layoutText.Length)
                        {
                            effect.SpanStart = startStripped;
                            string taggedSubstring = _layoutText.Substring(startStripped, length);
                            for (int i = 0; i < length; i++)
                            {
                                InlineVariable letterVariable = MarkupBuffers.GetInlineVariable(_inlineVariables.Count);
                                letterVariable.VariableName = "Custom";
                                letterVariable.StartIndex = startStripped + i;
                                letterVariable.CharacterCount = 1;
                                letterVariable.Value = new ParameterizedLetterCustomizationCall
                                {
                                    BuiltInEffect = effect,
                                    CharacterIndex = startStripped + i,
                                    TextBlock = taggedSubstring,
                                };
                                _inlineVariables.Add(letterVariable);
                            }
                        }
                    }
                    continue;
                case "Custom":
                    // A [Custom=Name] callback applies per letter (issue #3692), so -- unlike every other
                    // tag above, which adds a single InlineVariable spanning the whole tagged range --
                    // this adds one InlineVariable per character, each with its own CharacterIndex/
                    // TextBlock context. Mirrors the shared MonoGame/Raylib SetBbCodeText per-letter loop
                    // (Gum/Wireframe/CustomSetPropertyOnRenderable.cs).
                    if (!string.IsNullOrEmpty(argument) && !string.IsNullOrEmpty(_layoutText))
                    {
                        var startStripped = tag.Open.StartStrippedIndex;
                        var length = tag.Close.StartStrippedIndex - startStripped;
                        if (length > 0 && startStripped + length <= _layoutText.Length)
                        {
                            var taggedSubstring = _layoutText.Substring(startStripped, length);
                            int letterLength;
                            for (int i = 0; i < taggedSubstring.Length; i += letterLength)
                            {
                                // A surrogate pair (an emoji) is one letter: splitting it in two draws two glyphs (issue #7108).
                                letterLength = char.IsHighSurrogate(taggedSubstring[i])
                                    && i + 1 < taggedSubstring.Length
                                    && char.IsLowSurrogate(taggedSubstring[i + 1]) ? 2 : 1;
                                InlineVariable letterVariable = MarkupBuffers.GetInlineVariable(_inlineVariables.Count);
                                letterVariable.VariableName = "Custom";
                                letterVariable.StartIndex = startStripped + i;
                                letterVariable.CharacterCount = letterLength;
                                letterVariable.Value = new ParameterizedLetterCustomizationCall
                                {
                                    FunctionName = argument,
                                    CharacterIndex = startStripped + i,
                                    TextBlock = taggedSubstring,
                                };
                                _inlineVariables.Add(letterVariable);
                            }
                        }
                    }
                    continue;
                default:
                    continue;
            }

            if (value == null)
            {
                continue;
            }

            slot.VariableName = variableName;
            slot.StartIndex = tag.Open.StartStrippedIndex;
            slot.CharacterCount = tag.Close.StartStrippedIndex - tag.Open.StartStrippedIndex;
            slot.Value = value;
            _inlineVariables.Add(slot);
        }
    }

    /// <summary>
    /// <paramref name="value"/> as an object, which is <paramref name="existing"/> itself when it already boxes an equal value,
    /// so a variable parsed again with the same value (a tag whose text did not change) boxes nothing.
    /// </summary>
    private static object Box<T>(object? existing, T value) where T : struct =>
        existing is T current && EqualityComparer<T>.Default.Equals(current, value) ? existing : value;

    /// <summary>
    /// The text-local rectangle the blend is limited to: the measured block plus room for the outline
    /// and drop shadow.
    /// </summary>
    internal SKRect GetBlendLayerBounds(TextBlock textBlock)
    {
        // The halo is a stroke centered on the glyph edge, so half its width shows outward; the widest run decides.
        float outlinePadding = 0;
        foreach (StyledTextRun run in GetStyledRuns())
        {
            outlinePadding = System.Math.Max(outlinePadding, run.Style.HaloWidth / 2f);
        }
        float padding = 2 + outlinePadding;
        if (HasDropshadow)
        {
            padding += System.Math.Max(System.Math.Abs(DropshadowOffsetX), System.Math.Abs(DropshadowOffsetY))
                + System.Math.Max(DropshadowBlurX, DropshadowBlurY);
        }

        // Center and Right alignment shift each line inside the text's width, so the lines' drawn extent
        // can start past 0 and end past MeasuredWidth (the widest line's width). A line's Width leaves out
        // its trailing whitespace, as MeasuredWidth does.
        float left = 0;
        float right = textBlock.MeasuredWidth;
        bool hasLine = false;
        foreach (TextLine line in textBlock.Lines)
        {
            if (line.Runs.Count == 0)
            {
                continue;
            }
            float lineLeft = GetLineStartX(line);
            float lineRight = lineLeft + line.Width;
            left = hasLine ? System.Math.Min(left, lineLeft) : lineLeft;
            right = hasLine ? System.Math.Max(right, lineRight) : lineRight;
            hasLine = true;
        }
        SKRect bounds = new SKRect(left, 0, right, textBlock.MeasuredHeight);
        // A scaled or rotated [Custom] letter can draw outside the measured block.
        if (_transformedLetters.TryGetValue(textBlock, out List<TransformedLetter>? letters))
        {
            foreach (TransformedLetter letter in letters)
            {
                SKRect letterRect = SKRect.Create(letter.PaintOffset.X, letter.PaintOffset.Y,
                    letter.Block.MeasuredWidth, letter.Block.MeasuredHeight);
                // The letter's outline scales with it.
                letterRect.Inflate(outlinePadding, outlinePadding);
                bounds.Union(letter.Matrix.MapRect(letterRect));
            }
        }
        bounds.Inflate(padding, padding);
        return bounds;
    }

    /// <summary>
    /// Builds the <see cref="SKPaint"/> used to composite the text when a render-time effect is
    /// active, carrying the drop-shadow <see cref="SKPaint.ImageFilter"/> (when
    /// <see cref="HasDropshadow"/>) and/or the <see cref="SKPaint.BlendMode"/> (when
    /// <see cref="Blend"/> is set) so the two compose in one <c>canvas.SaveLayer</c>. Returns
    /// <c>null</c> when neither effect is active, leaving <see cref="Render"/>'s fast path
    /// unchanged. The caller owns the returned paint and must dispose it. The blur values are
    /// converted to a sigma with <see cref="DropshadowBlur.GetSigma"/>, the same convention <see cref="RenderableShapeBase"/> uses for Skia shapes.
    /// </summary>
    private SKPaint? _cachedRenderPaint;
    private bool _hasCachedRenderPaint;
    private (bool HasDropshadow, float OffsetX, float OffsetY, float BlurX, float BlurY, SKColor Color, Gum.RenderingLibrary.Blend? Blend) _cachedRenderPaintKey;

    /// <summary>
    /// <see cref="GetRenderPaint"/>, kept until one of the values it reads changes. The renderable owns
    /// the returned paint; callers must not dispose it.
    /// </summary>
    private SKPaint? GetCachedRenderPaint()
    {
        (bool, float, float, float, float, SKColor, Gum.RenderingLibrary.Blend?) key =
            (HasDropshadow, DropshadowOffsetX, DropshadowOffsetY, DropshadowBlurX, DropshadowBlurY, DropshadowColor, Blend);

        if (!_hasCachedRenderPaint || _cachedRenderPaintKey != key)
        {
            // The paint object is rebuilt in place, so animating a shadow value allocates no new paint.
            _cachedRenderPaintKey = key;
            _hasCachedRenderPaint = true;
            _hasActiveRenderPaint = HasDropshadow || HasActiveBlend;
            if (_hasActiveRenderPaint)
            {
                _cachedRenderPaint ??= new SKPaint();
                _cachedRenderPaint.Reset();
                ConfigureRenderPaint(_cachedRenderPaint);
            }
        }

        return _hasActiveRenderPaint ? _cachedRenderPaint : null;
    }

    private bool _hasActiveRenderPaint;

    private void ConfigureRenderPaint(SKPaint paint)
    {
        if (HasDropshadow)
        {
            using SKImageFilter dropshadow = SKImageFilter.CreateDropShadow(
                DropshadowOffsetX,
                DropshadowOffsetY,
                global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurX),
                global::Gum.Wireframe.DropshadowBlur.GetSigma(DropshadowBlurY),
                DropshadowColor);
            paint.ImageFilter = dropshadow;
        }

        if (HasActiveBlend)
        {
            paint.ApplyBlend(Blend.Value);
        }
    }

    internal SKPaint? GetRenderPaint()
    {
        if (!HasDropshadow && !HasActiveBlend)
        {
            return null;
        }

        SKPaint paint = new SKPaint();
        ConfigureRenderPaint(paint);
        return paint;
    }

    /// <summary>
    /// Same font/weight/italics as <see cref="GetStyle"/>, but sized at the base
    /// <see cref="FontSize"/> * <see cref="GlobalTextScale"/> only -- <see cref="FontScale"/>
    /// and <see cref="LineHeightMultiplier"/> are left out because <see cref="MeasureString(string)"/>
    /// and <see cref="LineHeightInPixels"/> return raw glyph-pixel values that callers (e.g.
    /// <c>TextBoxBase</c>) scale by those factors themselves.
    /// </summary>
    private FontLineMetricsKey GetRawMeasurementFontKey() =>
        new FontLineMetricsKey(EffectiveFontFamily, FontSize * (float)GlobalTextScale, (int)(400 * BoldWeight), this.IsItalic);

    // The block and style every MeasureString call lays its text out into, one pair per thread (#7863). Each call
    // clears the block and sets every style value it uses, so a call never sees an earlier one's text or font, and
    // no Text holds a block of its own. A text longer than MaxScratchMeasureLength gets a block of its own, so the
    // shared one never keeps buffers sized for a long text.
    [ThreadStatic] private static TextBlock? _scratchMeasureBlock;
    [ThreadStatic] private static Style? _scratchMeasureStyle;
    private const int MaxScratchMeasureLength = 512;
    // The widths kept per font mapper: strings up to this long, this many at most (a line of a wrapped TextBox and
    // its prefixes), so what is retained stays small whatever is measured.
    private const int MaxMemoizedMeasureLength = 128;
    private const int MaxMemoizedMeasures = 512;

    /// <inheritdoc/>
    public float MeasureString(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        FontLineMetricsKey font = GetRawMeasurementFontKey();
        if (_letterSpacing != 0)
        {
            // The memo is keyed by font and text only, so spaced text is laid out each time.
            return WithoutTrailingLetterSpacing(LayOutAndMeasure(text, font), true, _letterSpacing * (float)GlobalTextScale);
        }
        if (text.Length > MaxMemoizedMeasureLength)
        {
            return LayOutAndMeasure(text, font);
        }

        // A TextBox measures the same prefixes of its lines on every caret move and drag frame, and a width depends
        // only on the font values and the text, so a repeat is a lookup instead of a layout (#7872).
        StringWidthKey key = new StringWidthKey(font, text);
        FontLineMetricsCache cache = _fontLineMetricsCaches.GetValue(FontMapper.Default, static _ => new FontLineMetricsCache());
        int version;
        lock (cache)
        {
            cache.DropEntriesIfFontsWereRegistered();
            if (cache.StringWidths.TryGetValue(key, out float cached))
            {
                return cached;
            }
            version = cache.RegistrationVersion;
        }

        float width = LayOutAndMeasure(text, font);
        lock (cache)
        {
            cache.DropEntriesIfFontsWereRegistered();
            // A font registered while the text was measured may have changed the answer, so it is not kept.
            if (cache.RegistrationVersion == version)
            {
                if (cache.StringWidths.Count >= MaxMemoizedMeasures)
                {
                    cache.StringWidths.Clear();
                }
                cache.StringWidths[key] = width;
            }
        }
        return width;
    }

    private float LayOutAndMeasure(string text, FontLineMetricsKey font)
    {
        bool useScratch = text.Length <= MaxScratchMeasureLength;
        Style style = useScratch ? (_scratchMeasureStyle ??= new Style()) : new Style();
        style.FontFamily = font.Family;
        style.FontSize = font.Size;
        style.TextColor = this.Color;
        style.FontItalic = font.Italic;
        style.FontWeight = font.Weight;
        style.LetterSpacing = _letterSpacing * (float)GlobalTextScale;

        TextBlock textBlock;
        if (useScratch)
        {
            textBlock = _scratchMeasureBlock ??= new TextBlock();
            textBlock.Clear();
        }
        else
        {
            textBlock = new TextBlock();
        }
        textBlock.AddText(text, style);
        return textBlock.MeasuredWidth;
    }

    // One string per Latin-1 character, so asking for a character's advance builds no string.
    private static readonly string[] _latin1Strings = BuildLatin1Strings();

    private static string[] BuildLatin1Strings()
    {
        string[] strings = new string[256];
        for (int i = 0; i < strings.Length; i++)
        {
            strings[i] = ((char)i).ToString();
        }
        return strings;
    }

    /// <summary>
    /// The advance of one character, which is <see cref="MeasureString(string)"/> of the one-character string, so it
    /// is measured once per font and character and a repeat is a lookup. A click or a drag on a TextBox adds up one
    /// of these per character of a line (#7872), and each used to be a RichTextKit layout of its own. A surrogate half
    /// is measured on its own like any other char, as the hit test asks for it.
    /// </summary>
    public float GetCharacterAdvance(char character) =>
        MeasureString(character < _latin1Strings.Length ? _latin1Strings[character] : character.ToString());

    /// <summary>
    /// Measures <paramref name="text"/> using this Text's active font. The
    /// <paramref name="style"/> parameter is advisory on the SkiaGum runtime and is
    /// ignored -- RichTextKit's own measurement is used regardless of the requested
    /// style. This overload exists so callers can write platform-agnostic code that
    /// also works on runtimes (such as the MonoGame runtime) where the style is honored.
    /// </summary>
    public float MeasureString(string text, HorizontalMeasurementStyle style) => MeasureString(text);

    /// <inheritdoc/>
    /// <remarks>
    /// RichTextKit's kerning is already inside <see cref="MeasureString(string)"/>, which also leaves out the
    /// spacing after the last letter, so the pair a caret or click adds between two letters is <see cref="LetterSpacing"/>.
    /// </remarks>
    public float GetDrawnKerning(char first, char second) =>
        _letterSpacing * (float)GlobalTextScale * ((IWrappedText)this).WordWrapFontScale;

    void IRenderableIpso.SetParentDirect(IRenderableIpso? parent)
    {
        mParent = parent;
    }

    public void PreRender() { }

    public void StartBatch(ISystemManagers systemManagers)
    {
    }

    public void EndBatch(ISystemManagers systemManagers)
    {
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
    IVisible? IVisible.Parent =>((IRenderableIpso)this).Parent as IVisible;

    public string BatchKey => string.Empty;
    public object? BatchSortKey => null;

    #endregion

    public Text Clone()
    {
        var newInstance = (Text)this.MemberwiseClone();
        newInstance.mParent = null;
        newInstance.mChildren = new();
        newInstance._cachedTextBlock = null;
        // The copied blobs, reveal block and render paint belong to the source.
        newInstance._blobCache = new();
        newInstance._shadowMaskFilter = null;
        newInstance._hasShadowPassKey = false;
        newInstance._shadowPaintOptions = null;
        newInstance._blendOnlyPaint = null;
        newInstance._revealBlock = null;
        newInstance._revealBlockSource = null;
        newInstance._revealLineShifts = new();
        newInstance._lineBreakLayout = null;
        newInstance._reusedBlocks = new TextBlock?[2];
        newInstance._plainRuns = new(1);
        // WrappedText refills its list in place, so a shared list would let one instance overwrite the other's lines.
        newInstance._cachedWrappedTextList = new();
        newInstance._wrappedTextSourceBlock = null;
        newInstance._cachedRenderPaint = null;
        newInstance._hasCachedRenderPaint = false;
        newInstance._hasActiveRenderPaint = false;
        // MemberwiseClone shares the list reference; give the clone its own copy so re-parsing markup
        // on one instance (via RawText) doesn't mutate the other's inline-styling runs (issue #3679).
        // The variables themselves are reused by the next parse of the source, so the clone gets copies, with
        // its own buffers and its own list of tags.
        newInstance._markupBuffers = null;
        newInstance.Owner = null;
        newInstance._inlineVariables = new List<InlineVariable>(_inlineVariables.Count);
        foreach (InlineVariable variable in _inlineVariables)
        {
            newInstance._inlineVariables.Add(new InlineVariable
            {
                VariableName = variable.VariableName,
                StartIndex = variable.StartIndex,
                CharacterCount = variable.CharacterCount,
                Value = variable.Value,
            });
        }
        if (ParsedBbCodeTags != null)
        {
            newInstance.ParsedBbCodeTags = new List<FoundTag>(ParsedBbCodeTags);
        }
        // A Dictionary is not safe to share between Texts that may be built on different threads.
        // Its styles are recolored by the Text that built them, so a clone builds its own.
        newInstance._styleCache = new Dictionary<StyleKey, RunStyle>();

        return newInstance;
    }

    object ICloneable.Clone() => Clone();
}
