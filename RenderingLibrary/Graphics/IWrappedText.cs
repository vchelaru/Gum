using RenderingLibrary.Math;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace RenderingLibrary.Graphics;

public interface IWrappedText : IText
{
    int? MaxNumberOfLines { get; }


    float Height { get; }

    int LineHeightInPixels { get; }
    bool IsTruncatingWithEllipsisOnLastLine { get; }

    /// <summary>
    /// Whether this text's Height is derived from its own lines (content), as opposed to being an
    /// independent constraint. When true, <see cref="TextOverflowVerticalMode.TruncateLine"/> must NOT
    /// limit the number of lines by Height — doing so would be a circular dependency (the height comes
    /// from the lines, so capping the lines by that height progressively collapses the text). This is
    /// pushed by the layout (GraphicalUiElement) and is true when the element's HeightUnits is
    /// RelativeToChildren. The renderable itself has no concept of HeightUnits, which is why the layout
    /// sets this, mirroring how a RelativeToChildren width pushes a null wrap Width onto the renderable.
    /// </summary>
    bool IsHeightDependentOnLines { get; set; }

    /// <summary>
    /// The width the lines wrap at in place of <see cref="IText.Width"/>, or null to wrap at Width.
    /// <see cref="float.PositiveInfinity"/> means no wrapping. Pushed by the layout (GraphicalUiElement) when
    /// the element's Width is RelativeToChildren and negative: the box is then narrower than the lines it was
    /// measured from, so the lines keep their unwrapped (or MaxWidth) shape and draw past the box instead of
    /// wrapping at it (#8993). Read it through <see cref="IWrappedTextExtensions.GetLineWrapWidth"/>.
    /// Default: always null, for a text that does not support it.
    /// </summary>
    float? WrapWidthOverride { get => null; set { } }

    float MeasureString(string text);

    /// <summary>
    /// Measures <paramref name="text"/>, which begins at <paramref name="absoluteStartIndexInStrippedText"/>
    /// within the full stripped (tags-removed) text, honoring any inline BBCode runs (a [FontSize] font swap
    /// or a [FontScale] multiplier) active over that character range so line wrapping breaks where the text
    /// actually renders rather than where the base font would. The returned width is in the same base units
    /// as <see cref="MeasureString(string)"/> (font scale factored out), so it compares directly against the
    /// wrap width. The default implementation ignores inline runs (measures at the base font); a backend
    /// opts in to font-aware wrapping by overriding it.
    /// </summary>
    float MeasureString(string text, int absoluteStartIndexInStrippedText) => MeasureString(text);

    /// <summary>
    /// Full-advance width of <paramref name="text"/> (every glyph at full advance, no trailing-glyph trim),
    /// or negative if the backend can't guarantee that equals measuring the concatenated candidate line —
    /// e.g. when an inline BBCode run is active and the whole line must be sized together. Lets the wrapping
    /// loop size a candidate incrementally instead of concatenating currentLine + currentWord just to measure.
    /// Default: -1 (opt out).
    /// </summary>
    float MeasureStringFullAdvance(string text) => -1;

    /// <summary>
    /// Span form of <see cref="MeasureString(string)"/>, so the wrapping loop can measure a word or a line
    /// that lives inside the raw text without cutting a string out for it. The default makes the string;
    /// a backend that measures glyph by glyph overrides it to measure the span in place.
    /// </summary>
    float MeasureString(ReadOnlySpan<char> text) => MeasureString(text.ToString());

    /// <summary>Span form of <see cref="MeasureString(string, int)"/>; the default makes the string.</summary>
    float MeasureString(ReadOnlySpan<char> text, int absoluteStartIndexInStrippedText) =>
        MeasureString(text.ToString(), absoluteStartIndexInStrippedText);

    /// <summary>Span form of <see cref="MeasureStringFullAdvance(string)"/>. Default: -1 (opt out).</summary>
    float MeasureStringFullAdvance(ReadOnlySpan<char> text) => -1;

    /// <summary>
    /// The kerning between <paramref name="first"/> and the <paramref name="second"/> that follows it, in the
    /// units of <see cref="MeasureStringFullAdvance(string)"/>. The wrapping loop adds it at the join between a
    /// line's full advance and the next word, so the sum equals measuring the joined text. Default: 0.
    /// </summary>
    float GetKerning(char first, char second) => 0;

    bool IsMidWordLineBreakEnabled { get; }

    /// <summary>
    /// The scale a Width constraint is divided by to compute the word-wrap width, in the same base
    /// units as <see cref="MeasureString(string)"/>. Distinct from <see cref="IText.FontScale"/> when a
    /// backend composes a display-only compensation into FontScale (e.g. MonoGame's camera-zoom font
    /// oversampling, issue #4309/#4317) -- that compensation must not affect where text wraps, since
    /// wrap decisions measure words against a pinned, stable font in native units (issue #4370: an
    /// Absolute-width box re-wrapped every time oversampling recomputed its compensation ratio, even at
    /// a fixed zoom, because the wrap width was still being computed with the compensated scale).
    /// Defaults to <see cref="IText.FontScale"/> for backends with no such compensation.
    /// </summary>
    float WordWrapFontScale => FontScale;

    /// <summary>
    /// True when an inline run changes the size a line is drawn at ([FontScale] or a [FontSize] font swap), so
    /// lines can differ in height and <see cref="TextOverflowVerticalMode.TruncateLine"/> counts them by
    /// <see cref="GetDrawnLineHeightInBaseLines"/> instead of one base line each. Default: false.
    /// </summary>
    bool HasSizeRun => false;

    /// <summary>
    /// How far a line with no size run advances when drawn, in the units of <see cref="Height"/>: the line height
    /// times the font scale times the line height multiplier. <see cref="TextOverflowVerticalMode.TruncateLine"/>
    /// keeps the lines whose advances fit within Height (#8997). Default: <see cref="LineHeightInPixels"/>.
    /// </summary>
    float PlainLineAdvance => LineHeightInPixels;

    /// <summary>
    /// How many base lines tall <paramref name="line"/> (starting at
    /// <paramref name="absoluteStartIndexInStrippedText"/> in the stripped text) is drawn: 1 for a line with no
    /// size run, more for a line a larger run makes taller. Default: 1.
    /// </summary>
    float GetDrawnLineHeightInBaseLines(string line, int absoluteStartIndexInStrippedText) => 1;

    /// <summary>
    /// Called after the drawn lines are rebuilt. When the last line ends with an ellipsis that replaced cut text,
    /// <paramref name="ellipsisStartIndex"/> is where the "..." begins (in the index space the drawn lines add up
    /// to) and <paramref name="styleSourceIndex"/> is the character whose inline style the "..." takes, so it is
    /// drawn like the text before it rather than like whatever run the cut text had (#8340). Both are -1 when no
    /// line ends with an ellipsis. Default: ignored.
    /// </summary>
    void SetLastLineEllipsis(int ellipsisStartIndex, int styleSourceIndex) { }
}

/// <summary>
/// Counts changes to process-wide settings that decide where text wraps (MonoGame's
/// <c>Text.IsMidWordLineBreakEnabled</c>). Text wrapped under an older count wraps again on its next layout.
/// </summary>
internal static class TextWrapSettings
{
    /// <summary>Changes every time <see cref="NotifyChanged"/> is called.</summary>
    public static int Version { get; private set; }

    /// <summary>Call after changing a process-wide setting that wrapping reads.</summary>
    public static void NotifyChanged() => Version++;
}

/// <summary>A text that can wrap and measure itself again, for <see cref="TextWrapInput"/>.</summary>
internal interface IRewrappableText : IWrappedText
{
    /// <summary>Rebuilds the wrapped lines.</summary>
    void UpdateWrappedText();

    /// <summary>Measures the wrapped lines.</summary>
    void UpdatePreRenderDimensions();
}

/// <summary>
/// The setter of a property that the wrap or the measured size reads. A plain auto-property there leaves the lines
/// and size of the old value in place.
/// </summary>
internal static class TextWrapInput
{
    /// <summary>Stores a changed value, then wraps and measures again, or only measures when no line depends on it.</summary>
    public static void Set<T>(IRewrappableText text, ref T field, T value, bool affectsLines = true, bool affectsSize = true)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return;
        }

        field = value;
        if (affectsLines)
        {
            text.UpdateWrappedText();
            text.UpdatePreRenderDimensions();
        }
        else if (affectsSize)
        {
            text.UpdatePreRenderDimensions();
        }
    }

    /// <summary>
    /// Whether the overflow mode cuts lines at the height. Only then does the wrap read the height and what decides
    /// how many lines fit in it.
    /// </summary>
    public static bool IsTruncatingLines(this IWrappedText text) =>
        text.TextOverflowVerticalMode == TextOverflowVerticalMode.TruncateLine;

    /// <summary>Whether lines can be cut, by the height or by a line cap. Only then does the wrap read the ellipsis setting.</summary>
    public static bool CanCutLines(this IWrappedText text) =>
        text.IsTruncatingLines() || text.MaxNumberOfLines != null;
}

public static class IWrappedTextExtensions
{
    const string ellipsis = "...";
    const char ZeroWidthSpace = (char)0x200B;

    /// <summary>
    /// The number of letter-spacing gaps in <paramref name="text"/>: one between each pair of adjacent letters,
    /// none after the last one (#8587). Mandatory line breaks are not letters.
    /// </summary>
    public static int GetLetterSpacingGapCount(ReadOnlySpan<char> text)
    {
        int letters = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (!MandatoryLineBreak.IsBreak(text[i]))
            {
                letters++;
            }
        }
        return letters > 1 ? letters - 1 : 0;
    }

    /// <summary>
    /// The width <paramref name="textInstance"/>'s lines wrap at, or null for no wrapping:
    /// <see cref="IWrappedText.WrapWidthOverride"/> when set, otherwise <see cref="IText.Width"/>.
    /// </summary>
    public static float? GetLineWrapWidth(this IWrappedText textInstance)
    {
        float? width = textInstance.WrapWidthOverride ?? textInstance.Width;
        return width == null || float.IsPositiveInfinity(width.Value) ? null : width;
    }

    // A word of the raw text as a range into it, so tokenizing makes no strings. SeparatorLength is the run of
    // spaces between the word and the next one, 0 when the break is not at a space. EndsWithHardBreak means the
    // word's last character (LF, CR, FF, LS or PS; CRLF ends at its LF) forces a new line.
    private struct WordRange
    {
        public int Start;
        public int Length;
        public int SeparatorLength;
        public bool EndsWithHardBreak;
    }

    // Reused word buffer for the wrapping path, avoiding a fresh List each layout frame.
    // Thread-static so parallel layout doesn't share it; null means "rented", so a reentrant call on the
    // same thread falls back to a fresh list rather than corrupting the shared one.
    [ThreadStatic]
    static List<WordRange>? _pooledWordList;

    /// <summary>
    /// Rebuilds <paramref name="lines"/> for the current text. The previous contents are kept in
    /// <paramref name="previousLinesBuffer"/> (a list the caller owns and reuses) while wrapping, so a
    /// line whose text did not change keeps its string and a text that changes every frame only makes
    /// strings for the lines that did change (#6420).
    /// </summary>
    public static void RebuildLines(this IWrappedText textInstance, List<string> lines, List<string> previousLinesBuffer)
    {
        previousLinesBuffer.Clear();
        previousLinesBuffer.AddRange(lines);
        lines.Clear();
        try
        {
            int ellipsizedKeptLength = UpdateLinesCore(textInstance, lines, previousLinesBuffer);
            if (ellipsizedKeptLength >= 0 && lines.Count > 0)
            {
                int ellipsisStart = ellipsizedKeptLength;
                for (int i = 0; i < lines.Count - 1; i++)
                {
                    ellipsisStart += lines[i].Length;
                }
                // The "..." takes the style of the last kept character, or of the cut character when none is kept.
                textInstance.SetLastLineEllipsis(ellipsisStart, ellipsizedKeptLength > 0 ? ellipsisStart - 1 : ellipsisStart);
            }
            else
            {
                textInstance.SetLastLineEllipsis(-1, -1);
            }
        }
        finally
        {
            // Even when wrapping throws, so the scratch never keeps strings alive or leaks into a later wrap.
            previousLinesBuffer.Clear();
        }
    }

    // Kept with exactly this signature: it is already compiled into consumers (for example FRB game DLLs).
    public static void UpdateLines(this IWrappedText textInstance, List<string> lines)
    {
        textInstance.UpdateLines(lines, previousLines: null);
    }

    /// <param name="textInstance">The text to wrap.</param>
    /// <param name="lines">Receives the wrapped lines.</param>
    /// <param name="previousLines">Lines from the last wrap, or null. A new line equal to the line at the
    /// same index is replaced by that string, so it is not allocated again.</param>
    public static void UpdateLines(this IWrappedText textInstance, List<string> lines, List<string>? previousLines)
    {
        UpdateLinesCore(textInstance, lines, previousLines);
    }

    [ThreadStatic]
    static List<string>? _countedLines;

    /// <summary>
    /// The number of lines <paramref name="textInstance"/> would wrap to at <paramref name="width"/>, without changing
    /// it. Not limited by its Height. Lines equal to <paramref name="currentLines"/> reuse those strings.
    /// </summary>
    internal static int CountLinesAtWidth(this IRewrappableText textInstance, float width, List<string> currentLines)
    {
        List<string> lines = _countedLines ??= new List<string>();
        try
        {
            WrapLines(textInstance, lines, currentLines, textInstance.MaxNumberOfLines, width);
            return lines.Count;
        }
        finally
        {
            lines.Clear();
        }
    }

    // Returns how many characters of cut text the last line keeps before its ellipsis, or -1 when no line ends
    // with an ellipsis.
    static int UpdateLinesCore(IWrappedText textInstance, List<string> lines, List<string>? previousLines)
    {
        var effectiveMaxNumberOfLines = textInstance.MaxNumberOfLines;

        // The Height-derived line cap only makes sense when Height is an independent constraint. When
        // Height is derived from the lines (RelativeToChildren), capping the lines by that height is a
        // circular dependency that collapses the text (issue #3372), so skip it — an explicit
        // MaxNumberOfLines still applies below.
        if (textInstance.TextOverflowVerticalMode == TextOverflowVerticalMode.TruncateLine
            && !textInstance.IsHeightDependentOnLines)
        {

            // An infinite Height is no limit, as an infinite Width is no wrapping below. Cast as is, the result
            // depends on the platform (#6478).
            // Counted in plain line advances, so the font scale and line height multiplier are included (#8997),
            // and GetDrawnLineHeightInBaseLines is relative to the same advance.
            // A zero advance (FontScale 0) draws nothing, so it is no limit rather than a division by zero.
            float plainLineAdvance = textInstance.PlainLineAdvance;
            float linesFromHeight = plainLineAdvance > 0 ? textInstance.Height / plainLineAdvance : float.PositiveInfinity;
            if (textInstance.HasSizeRun && !float.IsPositiveInfinity(linesFromHeight))
            {
                // A size run makes lines differ in height, and which lines it lands on is known only after
                // wrapping (#8338). Wrap without the height cap, count the lines whose drawn heights fit, and if
                // some do not, wrap again capped at that count so the ellipsis lands on the new last line.
                int uncappedEllipsizedKeptLength = WrapLines(textInstance, lines, previousLines, effectiveMaxNumberOfLines);
                int linesThatFit = CountLinesFittingHeight(textInstance, lines, linesFromHeight);
                // A box one base line tall keeps its first line even when a run makes it taller, so a line taller
                // than the box (a paginated DialogBox gives one its own page) still shows.
                if (linesThatFit == 0 && linesFromHeight >= 1)
                {
                    linesThatFit = 1;
                }
                if (linesThatFit >= lines.Count)
                {
                    return uncappedEllipsizedKeptLength;
                }
                lines.Clear();
                effectiveMaxNumberOfLines = linesThatFit;
            }
            else
            {
                var maxLinesFromHeight = float.IsPositiveInfinity(linesFromHeight) ? int.MaxValue : (int)linesFromHeight;
                if (maxLinesFromHeight < effectiveMaxNumberOfLines || effectiveMaxNumberOfLines == null)
                {
                    effectiveMaxNumberOfLines = maxLinesFromHeight;
                }
            }
        }

        return WrapLines(textInstance, lines, previousLines, effectiveMaxNumberOfLines);
    }

    // The number of leading lines whose summed drawn heights, in base lines, fit within linesFromHeight.
    static int CountLinesFittingHeight(IWrappedText textInstance, List<string> lines, float linesFromHeight)
    {
        // Absorbs float error in the sum, so a line that exactly fills the box is kept.
        const float tolerance = 0.0001f;
        float usedBaseLines = 0;
        int absoluteStart = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            usedBaseLines += textInstance.GetDrawnLineHeightInBaseLines(lines[i], absoluteStart);
            if (usedBaseLines > linesFromHeight + tolerance)
            {
                return i;
            }
            absoluteStart += lines[i].Length;
        }
        return lines.Count;
    }

    // Returns how many characters of cut text the ellipsized last line keeps, or -1 when no line has an ellipsis.
    static int WrapLines(IWrappedText textInstance, List<string> lines, List<string>? previousLines, int? effectiveMaxNumberOfLines) =>
        WrapLines(textInstance, lines, previousLines, effectiveMaxNumberOfLines, textInstance.GetLineWrapWidth());

    static int WrapLines(IWrappedText textInstance, List<string> lines, List<string>? previousLines, int? effectiveMaxNumberOfLines,
        float? lineWrapWidth)
    {
        if (string.IsNullOrEmpty(textInstance.RawText) || effectiveMaxNumberOfLines == 0)
        {
            return -1;
        }
        /////////END EARLY OUT///////////

        float ellipsisWidth = (effectiveMaxNumberOfLines > 0 && textInstance.IsTruncatingWithEllipsisOnLastLine)
            ? ellipsisWidth = textInstance.MeasureString(ellipsis)
            : 0;

        // Past the early-out above, RawText is non-empty. Multiline text editing in Gum can add \r's,
        // so normalize CRLF once here; both the fast path and the wrapping loop consume this form.
        string stringToUse = textInstance.RawText!.Replace("\r\n", "\n");


        int wrappingWidth = int.MaxValue;
        if (lineWrapWidth != null && textInstance.WordWrapFontScale > 0)
        {
            wrappingWidth = MathFunctions.RoundToInt(System.Math.Ceiling(lineWrapWidth.Value / textInstance.WordWrapFontScale));
        }

        wrappingWidth = System.Math.Max(0, wrappingWidth);

        // FAST PATH (issue #1934): a string with no mandatory line break that already fits within the wrap
        // width wraps to exactly one line equal to itself, so short-circuit the word-by-word algorithm
        // below and add it directly with zero managed allocation. The general algorithm reproduces
        // stringToUse verbatim in this case — interior/leading/trailing spaces included (see #2617) — so
        // this is behavior-preserving. This is the common case, and specifically the natural-size
        // (unconstrained-width) measurement pass a RelativeToChildren Text runs every layout frame, which
        // was the dominant full-relayout allocation source (it re-tokenized/Split/concatenated an
        // unchanged, unwrapped string ~60x/second). MeasureString is allocation-free when the text has no
        // inline runs (it sums glyph advances); inline-BBCode text still measures correctly, just not for
        // free. Ellipsis/truncation only engages on a word that overflows, so it never applies when the
        // whole string fits — safe to skip.
        if (!MandatoryLineBreak.Contains(stringToUse)
            && textInstance.MeasureString(stringToUse, 0) <= wrappingWidth)
        {
            lines.Add(stringToUse);
            return -1;
        }

        // Every line is a run of characters in stringToUse (the words and the single spaces between them
        // stay in order), so the loop tracks the current line and the current word as ranges into it and
        // measures them as spans. Only a committed line becomes a string (AddLine), and a line equal to the
        // previous wrap's line at the same index reuses that string (#6420).
        //
        // The current line is [currentLineStart, currentLineStart + currentLineLength). When it is not
        // empty it ends right where the current word starts, because every word that joins a line brings
        // the space after it along.
        int currentLineStart = 0;
        int currentLineLength = 0;

        // The absolute character index (in the stripped text) where the current line begins. It equals the
        // total length of the lines already committed, so it stays in sync with the inline-variable indexing
        // the styled measurement uses (the same accounting DrawWithInlineVariables/size passes do with
        // `startOfLineIndex += line.Length`). We advance it whenever a line is committed below, and pass it
        // to the styled MeasureString overload so a line containing an inline [FontSize]/[FontScale] run is
        // measured at the run's real size while wrapping.
        int absoluteLineStartIndex = 0;

        // The words left to process are words[firstWord..]. Pooled, returned at the single exit point.
        List<WordRange> words = RentWordList();
        SplitIntoWords(words, stringToUse);
        int firstWord = 0;
        int ellipsizedKeptLength = -1;

        bool isLastLine = false;
        while (firstWord < words.Count)
        {
            // A mid-word break adds a line without checking the cap, so check it here for every branch.
            if (lines.Count >= effectiveMaxNumberOfLines)
            {
                break;
            }
            isLastLine = effectiveMaxNumberOfLines != null && lines.Count == effectiveMaxNumberOfLines - 1;

            // The current word. A hard break can only be its last character, which stays in the line: the user
            // might have typed it in a TextBox, and it can be deleted.
            WordRange wholeWord = words[firstWord];
            int wordStart = wholeWord.Start;
            int wordLength = wholeWord.Length;
            bool containsNewline = wholeWord.EndsWithHardBreak;
            // A word ending in a hard break ends its line, so like the last word it only has to fit; when text
            // follows the break, the newline branch below adds the ellipsis.
            var isLastWord = firstWord == words.Count - 1 || containsNewline;

            if (currentLineLength == 0)
            {
                currentLineStart = wordStart;
            }

            // If it's not the last word, we show ellipsis, and the last word plus ellipsis won't fit, then we need
            // to include part of the word:

            // Measure the candidate line (the current line plus the word, which is one range of stringToUse)
            // to decide whether the word fits: an empty line => the word is the candidate; else if the
            // backend reports a full-advance width (no inline run), measure incrementally; otherwise measure
            // the whole candidate.
            int candidateLength = currentLineLength + wordLength;
            float linePlusWordWidth;
            if (currentLineLength == 0)
            {
                linePlusWordWidth = textInstance.MeasureString(stringToUse.AsSpan(wordStart, wordLength), absoluteLineStartIndex);
            }
            else
            {
                float lineFullAdvance = textInstance.MeasureStringFullAdvance(stringToUse.AsSpan(currentLineStart, currentLineLength));
                if (lineFullAdvance >= 0)
                {
                    // No inline run active: the candidate width is the committed line's full advance (its
                    // last glyph isn't trimmed because the word follows it) plus the word's own width.
                    // An empty word (a trailing or doubled space) has no first character, so no pair at the join.
                    linePlusWordWidth = lineFullAdvance
                        + (wordLength > 0 ? textInstance.GetKerning(stringToUse[currentLineStart + currentLineLength - 1], stringToUse[wordStart]) : 0)
                        + textInstance.MeasureString(stringToUse.AsSpan(wordStart, wordLength));
                }
                else
                {
                    linePlusWordWidth = textInstance.MeasureString(stringToUse.AsSpan(currentLineStart, candidateLength), absoluteLineStartIndex);
                }
            }

            var shouldAddEllipsis =
                textInstance.IsTruncatingWithEllipsisOnLastLine &&
                isLastLine &&
                // If it's the last word, then we don't care if the ellipsis fit, we only want to see if the last word fits...
                ((isLastWord && linePlusWordWidth > wrappingWidth) ||
                 // it's not the last word so we need to see if ellipsis fit
                 (!isLastWord && linePlusWordWidth + ellipsisWidth > wrappingWidth));
            if (shouldAddEllipsis)
            {
                var addedEllipsis = false;
                for (int i = 1; i < wordLength; i++)
                {
                    int lengthWithoutEnd = currentLineLength + wordLength - i;

                    float linePlusWordSub = textInstance.MeasureString(stringToUse.AsSpan(currentLineStart, lengthWithoutEnd), absoluteLineStartIndex);

                    if (linePlusWordSub + ellipsisWidth <= wrappingWidth)
                    {
                        lines.Add(stringToUse.Substring(currentLineStart, lengthWithoutEnd) + ellipsis);
                        ellipsizedKeptLength = lengthWithoutEnd;
                        addedEllipsis = true;
                        break;
                    }
                }

                if (!addedEllipsis && currentLineLength > 0 && stringToUse[currentLineStart + currentLineLength - 1] == ' ')
                {
                    lines.Add(stringToUse.Substring(currentLineStart, currentLineLength - 1) + ellipsis);
                    ellipsizedKeptLength = currentLineLength - 1;

                }
                else if (!addedEllipsis)
                {
                    // Not even the word's first letter fits beside the ellipsis, so the line is the ellipsis alone.
                    ellipsizedKeptLength = AddLineWithEllipsis(textInstance, lines, stringToUse, currentLineStart, currentLineLength, absoluteLineStartIndex, wrappingWidth, ellipsisWidth);
                }
                break;
            }

            bool handledByLineTooLong = false;

            if (linePlusWordWidth > wrappingWidth)
            {
                if (currentLineLength > 0)
                {
                    handledByLineTooLong = true;
                    // We already have a line started, so let's add it and start the next line. Zero-width
                    // spaces at the break are dropped from the line (they still count toward the next
                    // line's start index).
                    int keptLength = currentLineLength;
                    while (keptLength > 0 && stringToUse[currentLineStart + keptLength - 1] == ZeroWidthSpace)
                    {
                        keptLength--;
                    }
                    AddLine(lines, previousLines, stringToUse, currentLineStart, keptLength);
                    absoluteLineStartIndex += currentLineLength;
                    if (lines.Count == effectiveMaxNumberOfLines)
                    {
                        break;
                    }

                    currentLineLength = 0;
                }
                // we don't have a line started, but we have a word that is too
                // long. if we're not using ellipses, then we should measure the
                // string, add what we can, and go to the next line:
                else if (textInstance.IsMidWordLineBreakEnabled)
                {
                    handledByLineTooLong = true;
                    if (wordLength == 1)
                    {
                        AddLine(lines, previousLines, stringToUse, wordStart, 1);
                        absoluteLineStartIndex += 1;
                        firstWord++;
                    }
                    else
                    {
                        // A zero-width space is a break opportunity of its own (UAX #14 LB 5), so a word never
                        // holds one to prefer here.
                        for (int i = 1; i < wordLength; i++)
                        {
                            // currentLine is empty in this mid-word-break branch, so the substring begins at
                            // the current line's absolute start.
                            float substringLength = textInstance.MeasureString(stringToUse.AsSpan(wordStart, i + 1), absoluteLineStartIndex);

                            if (substringLength >= wrappingWidth)
                            {
                                // The first part of the word goes on its own line; the rest stays in
                                // words[firstWord] for the next line. When the word fits perfectly, add it whole.
                                int lengthToAdd = substringLength == wrappingWidth ? i + 1 : i;

                                AddLine(lines, previousLines, stringToUse, wordStart, lengthToAdd);
                                absoluteLineStartIndex += lengthToAdd;
                                words[firstWord] = new WordRange
                                {
                                    Start = wordStart + lengthToAdd,
                                    Length = wholeWord.Length - lengthToAdd,
                                    SeparatorLength = wholeWord.SeparatorLength,
                                    EndsWithHardBreak = wholeWord.EndsWithHardBreak
                                };
                                break;
                            }

                        }
                    }

                    currentLineLength = 0;
                }
            }
            if (!handledByLineTooLong)
            {
                // If it's the first word and it's empty, don't add anything
                // update - but this prevents the word from starting with a space, which it should be able to
                //if ((!string.IsNullOrEmpty(word) || !string.IsNullOrEmpty(line)))
                {

                    if (words.Count - firstWord > 1 &&
                        // Update Feb 19, 2023
                        // don't insert space after if it's a newline. That messes up indexes.
                        !containsNewline)
                    {
                        // A trailing empty word (from RawText ending in a space) used to also
                        // hit this branch via `currentWord == ""`, appending a phantom extra
                        // space. That made WrappedText longer than RawText and pushed TextBox
                        // caretIndex past Text.Length on click — see issue #2617.
                        // The separator is the space between this word and the next, or nothing after a hyphen break.
                        currentLineLength = candidateLength + wholeWord.SeparatorLength;
                    }
                    else
                    {
                        currentLineLength = candidateLength;
                    }
                }

                firstWord++;

                if (containsNewline)
                {
                    int afterNewline = wholeWord.Start + wholeWord.Length;
                    if (lines.Count == effectiveMaxNumberOfLines - 1
                        && textInstance.IsTruncatingWithEllipsisOnLastLine
                        && afterNewline < stringToUse.Length)
                    {
                        // The cut falls at this newline, so the last kept line ends with the ellipsis (#8340).
                        ellipsizedKeptLength = AddLineWithEllipsis(textInstance, lines, stringToUse, currentLineStart, currentLineLength, absoluteLineStartIndex, wrappingWidth, ellipsisWidth);
                    }
                    else
                    {
                        AddLine(lines, previousLines, stringToUse, currentLineStart, currentLineLength);
                    }
                    absoluteLineStartIndex += currentLineLength;


                    if (lines.Count == effectiveMaxNumberOfLines)
                    {
                        break;
                    }
                    currentLineLength = 0;
                }

            }

        }

        if (effectiveMaxNumberOfLines == null || lines.Count < effectiveMaxNumberOfLines)
        {
            AddLine(lines, previousLines, stringToUse, currentLineStart, currentLineLength);
        }

        // Single exit point (no early return threads past this), so returning the buffer once is enough.
        ReturnWordList(words);
        return ellipsizedKeptLength;

        // This is up to the implementer to set:
        //mNeedsBitmapFontRefresh = true;
    }

    /// <summary>
    /// Adds <c>source[start..start + length]</c> as the last kept line of cut text, as Skia draws it: without its
    /// newline and trailing spaces, then without as many last characters as the ellipsis needs to fit the width.
    /// Returns how many characters it kept.
    /// </summary>
    static int AddLineWithEllipsis(IWrappedText textInstance, List<string> lines, string source, int start, int length,
        int absoluteStartIndex, int wrappingWidth, float ellipsisWidth)
    {
        while (length > 0 && (MandatoryLineBreak.IsBreak(source[start + length - 1]) || source[start + length - 1] == ' '))
        {
            length--;
        }
        while (length > 0 && textInstance.MeasureString(source.AsSpan(start, length), absoluteStartIndex) + ellipsisWidth > wrappingWidth)
        {
            length--;
        }
        lines.Add(source.Substring(start, length) + ellipsis);
        return length;
    }

    /// <summary>
    /// Adds <c>source[start..start + length]</c> as a line, using the string already at this line's index in
    /// <paramref name="previousLines"/> when it holds the same text.
    /// </summary>
    static void AddLine(List<string> lines, List<string>? previousLines, string source, int start, int length)
    {
        if (length == 0)
        {
            lines.Add(string.Empty);
            return;
        }

        int index = lines.Count;
        if (previousLines != null && index < previousLines.Count)
        {
            string previous = previousLines[index];
            if (previous.Length == length && string.CompareOrdinal(previous, 0, source, start, length) == 0)
            {
                lines.Add(previous);
                return;
            }
        }

        lines.Add(source.Substring(start, length));
    }

    /// <summary>
    /// Fills <paramref name="destination"/> with the words between consecutive break opportunities. Trailing
    /// spaces end in an empty last word, which the wrapping algorithm depends on (a trailing space matters for
    /// TextBox caret indexing, #2617).
    /// </summary>
    static void SplitIntoWords(List<WordRange> destination, string value)
    {
        UnicodeLineBreaker breaker = new(value);
        int start = 0;
        while (breaker.NextBreak(out LineBreakOpportunity lineBreak))
        {
            destination.Add(new WordRange
            {
                Start = start,
                Length = lineBreak.PositionMeasure - start,
                SeparatorLength = lineBreak.PositionWrap - lineBreak.PositionMeasure,
                EndsWithHardBreak = lineBreak.Required
            });
            start = lineBreak.PositionWrap;
        }
    }

    /// <summary>Rents the per-thread word buffer (cleared for reuse); a reentrant call gets a fresh list.</summary>
    static List<WordRange> RentWordList()
    {
        List<WordRange>? rented = _pooledWordList;
        if (rented == null)
        {
            return new List<WordRange>();
        }

        _pooledWordList = null;
        rented.Clear();
        return rented;
    }

    /// <summary>Returns a rented list to the per-thread pool; a reentrant-fallback list is simply dropped.</summary>
    static void ReturnWordList(List<WordRange> list)
    {
        list.Clear();
        _pooledWordList ??= list;
    }

}

/// <summary>
/// Maps control characters to the blanks MonoGame's <c>BitmapFont</c> draws for them (#6835), so a backend
/// whose native text engine would draw a missing-glyph box or '?' (raylib) or break a line (RichTextKit)
/// agrees with it: a control character becomes a space, '\t' becomes four spaces unless the caller keeps it
/// (a backend with its own tab stops, or a font with a tab glyph), '\n' is left alone, and '\r' directly
/// before '\n' stays part of that break. With <c>mapLineBreaks</c>, every other mandatory line break (a lone
/// '\r', FF, LS, PS) becomes '\n', which is how Gum's own wrapper treats them.
/// </summary>
public static class ControlCharacterBlanker
{
    public static string Blank(string text, bool expandTabs, bool mapLineBreaks = false)
    {
        int first = -1;
        for (int i = 0; i < text.Length; i++)
        {
            if (NeedsBlanking(text, i, expandTabs, mapLineBreaks))
            {
                first = i;
                break;
            }
        }
        if (first < 0)
        {
            return text;
        }

        StringBuilder builder = new(text.Length + 8);
        builder.Append(text, 0, first);
        for (int i = first; i < text.Length; i++)
        {
            if (!NeedsBlanking(text, i, expandTabs, mapLineBreaks))
            {
                builder.Append(text[i]);
            }
            else if (text[i] == '\t')
            {
                builder.Append("    ");
            }
            else if (mapLineBreaks && MandatoryLineBreak.IsBreak(text[i]))
            {
                builder.Append('\n');
            }
            else
            {
                builder.Append(' ');
            }
        }
        return builder.ToString();
    }

    private static bool NeedsBlanking(string text, int index, bool expandTabs, bool mapLineBreaks)
    {
        char c = text[index];
        if (c == '\n')
        {
            return false;
        }
        if (mapLineBreaks && MandatoryLineBreak.IsBreak(c))
        {
            return !(c == '\r' && index + 1 < text.Length && text[index + 1] == '\n');
        }
        if (c >= ' ')
        {
            return false;
        }
        if (c == '\t')
        {
            return expandTabs;
        }
        return !(c == '\r' && index + 1 < text.Length && text[index + 1] == '\n');
    }
}
