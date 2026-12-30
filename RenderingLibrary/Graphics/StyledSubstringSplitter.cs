using System;
using System.Collections.Generic;
using System.Linq;

namespace RenderingLibrary.Graphics;

/// <summary>
/// A single styling directive parsed from a BBCode tag, covering a contiguous range of characters in the
/// "stripped" (tags-removed) text. Produced when markup text is assigned to a Text renderable and consumed
/// by <see cref="StyledSubstringSplitter"/> to break a line into styled runs. Lives here (rather than in a
/// specific Text renderable) so every rendering backend can share both the model and the splitter.
/// </summary>
public class InlineVariable
{
    /// <summary>
    /// Variable name, such as "Font". This translates to the left-side of the assignment in the tag. For example
    /// [Font=Arial] would have a VariableName of "Font".
    /// </summary>
    public string VariableName = null!;

    /// <summary>
    /// The start index of the tag in the "stripped" text (after all tags have been removed).
    /// </summary>
    public int StartIndex;

    /// <summary>
    /// The number of characters covered by this inline variable. This is the character count on the "stripped" text.
    /// </summary>
    public int CharacterCount;
    public object Value = null!;

    /// <summary>
    /// For a font run while its text is oversampled, the larger font its letters are drawn from, or null to draw
    /// them from <see cref="Value"/>. Drawn at <see cref="OversampledFontScale"/> it is the size of the normal font.
    /// </summary>
    internal object? OversampledFont;

    /// <summary>The scale that brings <see cref="OversampledFont"/> back to the size of <see cref="Value"/>.</summary>
    internal float OversampledFontScale = 1;

    /// <summary>
    /// For a font run, how much of <c>GlobalFontScale</c> the size of <see cref="Value"/> already holds: the scale it
    /// was made for, or 1 when no font of that size could be found and drawing stretches it instead.
    /// </summary>
    internal float GlobalFontScaleInFont = 1;

    /// <summary>
    /// For a font run on raylib, what <see cref="Value"/> was made from, so the font can grow. Null when it came from
    /// no font creator.
    /// </summary>
    internal Fonts.BmfcSave? FontSource;

    internal InlineVariable Clone() => (InlineVariable)MemberwiseClone();

    public override string ToString()
    {
        return $"{VariableName} = {Value} at [{StartIndex}] for {CharacterCount} characters";
    }
}

/// <summary>
/// A single run of text within a line that shares the same set of active <see cref="InlineVariable"/>s,
/// as produced by <see cref="StyledSubstringSplitter.GetStyledSubstrings(int, string, List{InlineVariable})"/>.
/// </summary>
public class StyledSubstring
{
    /// <summary>
    /// The inline variables (color, font scale, custom callbacks, etc.) active over this run.
    /// </summary>
    public List<InlineVariable> Variables = new List<InlineVariable>();

    /// <summary>
    /// The text content of this run.
    /// </summary>
    public string Substring = string.Empty;

    public override string ToString()
    {
        var toReturn = Substring ?? "<null>";

        foreach (var variable in Variables)
        {
            toReturn += $" {variable.VariableName} = {variable.Value}";
        }
        return toReturn;
    }
}

/// <summary>
/// Splits a single line of already-wrapped, BBCode-stripped text into runs ("styled substrings") according
/// to which <see cref="InlineVariable"/>s (color, font scale, custom callbacks, etc.) are active over each
/// character. This has no dependency on any particular rendering backend - it only reasons about the
/// stripped text and the character index ranges the inline variables cover, so any Text renderable
/// (MonoGame's BitmapFont-based renderer, raylib's native-Font renderer, etc.) can share it instead of
/// reimplementing the run-splitting logic per backend.
/// </summary>
public class StyledSubstringSplitter
{
    // What the cached runs were built from: each inline variable and the fields the split reads. A
    // variable's Value is not part of it, because the runs only point at the variable and the draw loop
    // reads Value when it draws.
    private struct VariableSnapshot
    {
        public InlineVariable Variable;
        public string VariableName;
        public int StartIndex;
        public int CharacterCount;
    }

    private class CachedLine
    {
        public int StartOfLineIndex;
        public string Line = string.Empty;
        public List<StyledSubstring> Substrings = null!;
    }

    private VariableSnapshot[] _snapshot = new VariableSnapshot[0];
    private int _snapshotCount;
    private readonly Dictionary<int, CachedLine> _cachedLines = new();

    // Where the drawn last line's "..." begins and which character's style it takes; -1 when there is none (#8340).
    private int _ellipsisStartIndex = -1;
    private int _ellipsisStyleSourceIndex = -1;

    /// <summary>
    /// Where the "..." that replaced cut text begins, in the index space the drawn lines add up to, or null when
    /// no line ends with one.
    /// </summary>
    internal int? LastLineEllipsisStart => _ellipsisStartIndex >= 0 ? _ellipsisStartIndex : null;

    /// <summary>
    /// Makes the drawn-line runs (<see cref="GetStyledSubstrings(int, int, string, List{InlineVariable})"/>) style
    /// every character from <paramref name="ellipsisStartIndex"/> on like the character at
    /// <paramref name="styleSourceIndex"/>, so an ellipsis that replaced cut text is drawn like the text before it.
    /// Pass -1 for both when no line ends with an ellipsis. Measuring is not affected.
    /// </summary>
    public void SetLastLineEllipsis(int ellipsisStartIndex, int styleSourceIndex)
    {
        if (_ellipsisStartIndex != ellipsisStartIndex || _ellipsisStyleSourceIndex != styleSourceIndex)
        {
            _ellipsisStartIndex = ellipsisStartIndex;
            _ellipsisStyleSourceIndex = styleSourceIndex;
            _cachedLines.Clear();
        }
    }

    /// <summary>
    /// Returns the runs of line <paramref name="lineIndex"/> from a cache, so a Text that draws the same
    /// lines every frame splits them once instead of allocating the runs every frame. The cache drops a line
    /// when its text or start index differs from the one it was built for, and drops every line when any of
    /// <paramref name="inlineVariables"/> was added, removed, replaced or changed its name, start or length,
    /// so no explicit invalidation is needed when the text, a colour tag, the font or the wrap width changes.
    /// Call it for the lines of the wrapped text only (not for measuring arbitrary fragments, which is
    /// <see cref="GetStyledSubstrings(int, string, List{InlineVariable})"/>), and treat the returned list and
    /// its runs as read-only: they are shared until the line or the variables change.
    /// </summary>
    /// <param name="lineIndex">The index of the line in the wrapped text.</param>
    /// <param name="startOfLineIndex">See <see cref="GetStyledSubstrings(int, string, List{InlineVariable})"/>.</param>
    /// <param name="lineOfText">The already-wrapped, BBCode-stripped line.</param>
    /// <param name="inlineVariables">The full set of inline variables for the text.</param>
    public List<StyledSubstring> GetStyledSubstrings(int lineIndex, int startOfLineIndex, string lineOfText, List<InlineVariable> inlineVariables)
    {
        if (!SnapshotMatches(inlineVariables))
        {
            TakeSnapshot(inlineVariables);
            _cachedLines.Clear();
        }

        if (_cachedLines.TryGetValue(lineIndex, out CachedLine? cached))
        {
            if (cached.StartOfLineIndex == startOfLineIndex && string.Equals(cached.Line, lineOfText))
            {
                return cached.Substrings;
            }
        }
        else
        {
            cached = new CachedLine();
            _cachedLines[lineIndex] = cached;
        }

        cached.StartOfLineIndex = startOfLineIndex;
        cached.Line = lineOfText;
        List<StyledSubstring> substrings = new();
        Split(startOfLineIndex, lineOfText, inlineVariables, substrings, new List<InlineVariable>(), new List<InlineVariable>(), pooled: false,
            applyEllipsis: true);
        cached.Substrings = substrings;
        return cached.Substrings;
    }

    private bool SnapshotMatches(List<InlineVariable> inlineVariables)
    {
        if (inlineVariables.Count != _snapshotCount)
        {
            return false;
        }

        for (int i = 0; i < _snapshotCount; i++)
        {
            InlineVariable variable = inlineVariables[i];
            ref VariableSnapshot entry = ref _snapshot[i];
            if (!ReferenceEquals(variable, entry.Variable) ||
                variable.StartIndex != entry.StartIndex ||
                variable.CharacterCount != entry.CharacterCount ||
                !string.Equals(variable.VariableName, entry.VariableName))
            {
                return false;
            }
        }

        return true;
    }

    private void TakeSnapshot(List<InlineVariable> inlineVariables)
    {
        if (_snapshot.Length < inlineVariables.Count)
        {
            _snapshot = new VariableSnapshot[inlineVariables.Count];
        }

        for (int i = 0; i < inlineVariables.Count; i++)
        {
            InlineVariable variable = inlineVariables[i];
            _snapshot[i] = new VariableSnapshot
            {
                Variable = variable,
                VariableName = variable.VariableName,
                StartIndex = variable.StartIndex,
                CharacterCount = variable.CharacterCount,
            };
        }
        _snapshotCount = inlineVariables.Count;
    }

    /// <summary>
    /// Splits <paramref name="lineOfText"/> into runs according to which <paramref name="inlineVariables"/>
    /// are active over each character. Builds a new list every call; per-frame drawing uses the cached
    /// <see cref="GetStyledSubstrings(int, int, string, List{InlineVariable})"/> instead.
    /// </summary>
    /// <param name="startOfLineIndex">The index of the line's first character within the full (stripped) text, used to look up which inline variables are active.</param>
    /// <param name="lineOfText">The already-wrapped, BBCode-stripped line to split.</param>
    /// <param name="inlineVariables">The full set of inline variables for the text, keyed by absolute character index.</param>
    public List<StyledSubstring> GetStyledSubstrings(int startOfLineIndex, string lineOfText, List<InlineVariable> inlineVariables)
    {
        List<StyledSubstring> substrings = new();
        Split(startOfLineIndex, lineOfText, inlineVariables, substrings, new List<InlineVariable>(), new List<InlineVariable>(), pooled: false);
        return substrings;
    }

    // What GetStyledSubstringsReusing keeps between calls, so text split on every change allocates no run objects,
    // lists or temporary lists. Bounded by MaxPooledSubstrings.
    private const int MaxPooledSubstrings = 32;

    // The most variables a pooled run's list, or either temporary list, keeps room for once a split is over.
    internal const int MaxRetainedVariables = 16;
    private readonly List<StyledSubstring> _pooledSubstrings = new();
    private readonly List<InlineVariable> _currentlyActiveInlines = new();
    private readonly List<InlineVariable> _inlinesForThisCharacter = new();

    /// <summary>
    /// <see cref="GetStyledSubstrings(int, string, List{InlineVariable})"/> into <paramref name="substrings"/>, which is
    /// cleared first, with the run objects reused from the previous call. The runs are valid until the next call on
    /// this splitter (a Text that changes every frame splits the line again before drawing it).
    /// </summary>
    internal void GetStyledSubstringsReusing(int startOfLineIndex, string lineOfText, List<InlineVariable> inlineVariables, List<StyledSubstring> substrings)
    {
        substrings.Clear();
        _currentlyActiveInlines.Clear();
        _inlinesForThisCharacter.Clear();
        Split(startOfLineIndex, lineOfText, inlineVariables, substrings, _currentlyActiveInlines, _inlinesForThisCharacter, pooled: true);
        _currentlyActiveInlines.Clear();
        _inlinesForThisCharacter.Clear();
    }

    /// <summary>
    /// Drops what the last <see cref="GetStyledSubstringsReusing"/> left in the pooled runs (their variables and text), and
    /// the room their lists and the temporary lists grew past <see cref="MaxRetainedVariables"/>, so a deeply nested text
    /// does not leave its depth behind. The runs it returned are not valid afterwards.
    /// </summary>
    internal void ReleaseSplit()
    {
        foreach (StyledSubstring substring in _pooledSubstrings)
        {
            substring.Substring = string.Empty;
            ReleaseVariables(substring.Variables);
        }

        ReleaseVariables(_currentlyActiveInlines);
        ReleaseVariables(_inlinesForThisCharacter);
    }

    private static void ReleaseVariables(List<InlineVariable> variables)
    {
        variables.Clear();
        if (variables.Capacity > MaxRetainedVariables)
        {
            variables.Capacity = 0;
        }
    }

    /// <summary>How many variables the pooled runs and the temporary lists still point at.</summary>
    internal int RetainedVariableCount
    {
        get
        {
            int count = _currentlyActiveInlines.Count + _inlinesForThisCharacter.Count;
            foreach (StyledSubstring substring in _pooledSubstrings)
            {
                count += substring.Variables.Count;
            }
            return count;
        }
    }

    /// <summary>The largest array any pooled run's variable list or a temporary list holds on to.</summary>
    internal int RetainedVariableCapacity
    {
        get
        {
            int capacity = System.Math.Max(_currentlyActiveInlines.Capacity, _inlinesForThisCharacter.Capacity);
            foreach (StyledSubstring substring in _pooledSubstrings)
            {
                capacity = System.Math.Max(capacity, substring.Variables.Capacity);
            }
            return capacity;
        }
    }

    private readonly List<InlineVariable> _measuredRunVariables = new();

    /// <summary>
    /// Reads the runs <see cref="GetStyledSubstrings(int, string, List{InlineVariable})"/> would return, in place and
    /// without allocating. For measuring; only one reader per splitter can be in use at a time.
    /// </summary>
    /// <param name="startOfLineIndex">The index of the line's first character within the stripped text.</param>
    /// <param name="lineOfText">The letters to read.</param>
    /// <param name="inlineVariables">The full set of inline variables for the text.</param>
    /// <param name="isDrawnLine">Whether this is a line as drawn, whose "..." takes its style from
    /// <see cref="SetLastLineEllipsis"/>.</param>
    internal StyledRunReader ReadRuns(int startOfLineIndex, ReadOnlySpan<char> lineOfText, List<InlineVariable> inlineVariables, bool isDrawnLine) =>
        new(startOfLineIndex, lineOfText, inlineVariables, _measuredRunVariables, isDrawnLine ? _ellipsisStartIndex : -1, _ellipsisStyleSourceIndex);

    internal static void AddToRun(List<InlineVariable> runVariables, InlineVariable variable)
    {
        // Custom variables can stack (e.g. [Custom=A][Custom=B]), so several may share the name. Any other
        // variable, like Color, replaces the previous value.
        if (variable.VariableName != "Custom")
        {
            for (int i = 0; i < runVariables.Count; i++)
            {
                if (runVariables[i].VariableName == variable.VariableName)
                {
                    runVariables.RemoveAt(i);
                    break;
                }
            }
        }
        runVariables.Add(variable);
    }

    private StyledSubstring CreateSubstring(List<StyledSubstring> substrings, bool pooled)
    {
        if (!pooled || substrings.Count >= MaxPooledSubstrings)
        {
            return new StyledSubstring();
        }

        if (substrings.Count == _pooledSubstrings.Count)
        {
            _pooledSubstrings.Add(new StyledSubstring());
        }

        StyledSubstring reused = _pooledSubstrings[substrings.Count];
        reused.Variables.Clear();
        reused.Substring = string.Empty;
        return reused;
    }

    private void Split(int startOfLineIndex, string lineOfText, List<InlineVariable> inlineVariables, List<StyledSubstring> substrings,
        List<InlineVariable> currentlyActiveInlines, List<InlineVariable> inlinesForThisCharacter, bool pooled,
        bool applyEllipsis = false)
    {
        int currentSubstringStart = 0;

        int relativeLetterIndex = 0;
        for (; relativeLetterIndex < lineOfText.Length; relativeLetterIndex++)
        {
            inlinesForThisCharacter.Clear();
            var absoluteIndex = startOfLineIndex + relativeLetterIndex;
            if (applyEllipsis && _ellipsisStartIndex >= 0 && absoluteIndex >= _ellipsisStartIndex)
            {
                absoluteIndex = _ellipsisStyleSourceIndex;
            }

            var startNewRun = relativeLetterIndex == 0;
            var endLastRun = false;
            foreach (var variable in inlineVariables)
            {
                if (absoluteIndex >= variable.StartIndex && absoluteIndex < variable.StartIndex + variable.CharacterCount)
                {
                    if (currentlyActiveInlines.Contains(variable) == false)
                    {
                        startNewRun = true;
                        endLastRun = true;
                    }
                    inlinesForThisCharacter.Add(variable);
                }
            }

            foreach (var variable in currentlyActiveInlines)
            {
                if (absoluteIndex >= variable.StartIndex + variable.CharacterCount)
                {
                    startNewRun = true;
                    endLastRun = true;
                }
            }

            if (endLastRun && substrings.Count > 0)
            {
                var lastSubstring = substrings.Last();
                lastSubstring.Substring = lineOfText.Substring(currentSubstringStart, relativeLetterIndex - currentSubstringStart);
            }

            if (startNewRun)
            {
                currentSubstringStart = relativeLetterIndex;

                var styledSubstring = CreateSubstring(substrings, pooled);
                foreach (var item in inlinesForThisCharacter)
                {
                    AddToRun(styledSubstring.Variables, item);
                }

                if (relativeLetterIndex == lineOfText.Length - 1)
                {
                    styledSubstring.Substring = lineOfText.Substring(currentSubstringStart);
                }

                substrings.Add(styledSubstring);

                currentlyActiveInlines.Clear();
                currentlyActiveInlines.AddRange(inlinesForThisCharacter);
            }
        }

        var endSubstring = substrings.LastOrDefault();
        if (endSubstring != null)
        {
            endSubstring.Substring = lineOfText.Substring(currentSubstringStart, relativeLetterIndex - currentSubstringStart);
        }
    }
}

/// <summary>
/// The runs of a line as ranges of it, from <see cref="StyledSubstringSplitter.ReadRuns"/>. A run begins wherever an
/// inline variable starts or ends.
/// </summary>
internal ref struct StyledRunReader
{
    private readonly ReadOnlySpan<char> _line;
    private readonly int _startOfLineIndex;
    private readonly List<InlineVariable> _inlineVariables;
    private readonly int _ellipsisStartIndex;
    private readonly int _ellipsisStyleSourceIndex;
    private int _runEnd;

    public StyledRunReader(int startOfLineIndex, ReadOnlySpan<char> line, List<InlineVariable> inlineVariables, List<InlineVariable> runVariables,
        int ellipsisStartIndex, int ellipsisStyleSourceIndex)
    {
        _ellipsisStartIndex = ellipsisStartIndex;
        _ellipsisStyleSourceIndex = ellipsisStyleSourceIndex;
        _line = line;
        _startOfLineIndex = startOfLineIndex;
        _inlineVariables = inlineVariables;
        _runEnd = 0;
        Variables = runVariables;
        Run = default;
    }

    /// <summary>The letters of the current run, never empty.</summary>
    public ReadOnlySpan<char> Run { get; private set; }

    /// <summary>The variables active over the current run. Reused by the next one.</summary>
    public List<InlineVariable> Variables { get; }

    public readonly bool IsLastRun => _runEnd == _line.Length;

    public bool MoveNext()
    {
        Variables.Clear();
        int runStart = _runEnd;
        if (runStart >= _line.Length)
        {
            return false;
        }

        int absoluteStart = _startOfLineIndex + runStart;
        int lineEnd = _startOfLineIndex + _line.Length;
        int absoluteEnd = lineEnd;
        bool startsInEllipsis = _ellipsisStartIndex >= 0 && absoluteStart >= _ellipsisStartIndex;
        if (startsInEllipsis)
        {
            absoluteStart = _ellipsisStyleSourceIndex;
        }
        for (int i = 0; i < _inlineVariables.Count; i++)
        {
            InlineVariable variable = _inlineVariables[i];
            int variableEnd = variable.StartIndex + variable.CharacterCount;
            if (variable.CharacterCount <= 0 || variableEnd <= absoluteStart)
            {
                continue;
            }
            if (variable.StartIndex > absoluteStart)
            {
                absoluteEnd = System.Math.Min(absoluteEnd, variable.StartIndex);
            }
            else
            {
                absoluteEnd = System.Math.Min(absoluteEnd, variableEnd);
                StyledSubstringSplitter.AddToRun(Variables, variable);
            }
        }

        // The "..." is styled like one letter, the last kept one when there is any, so no run starts at or inside it.
        if (startsInEllipsis || (_ellipsisStartIndex >= 0 && absoluteEnd >= _ellipsisStartIndex))
        {
            absoluteEnd = lineEnd;
        }

        _runEnd = absoluteEnd - _startOfLineIndex;
        Run = _line.Slice(runStart, _runEnd - runStart);
        return true;
    }
}

/// <summary>A text that measures a line by its inline runs, for <see cref="StyledTextMeasurement.GetRequiredSize"/>.</summary>
internal interface IStyledLineMeasurer
{
    /// <summary>
    /// The width of <paramref name="line"/>, a line as drawn, in base units (the text's own font scale factored out).
    /// <paramref name="lineHeightFactor"/> is the tallest size run's height over the base scale, 0 without one.
    /// </summary>
    float MeasureDrawnLine(string line, int startOfLineIndex, out float lineHeightFactor);

    /// <summary>How far below the top of <paramref name="line"/>, a line as drawn, the next line is drawn.</summary>
    float GetDrawnLineHeight(int lineIndex, int startOfLineIndex, string line);
}

/// <summary>What the runtimes that wrap with <see cref="IWrappedTextExtensions"/> share to measure styled text.</summary>
internal static class StyledTextMeasurement
{
    /// <summary>Test hook: how many line heights <see cref="GetDrawnLineTop"/> has read on this thread.</summary>
    [ThreadStatic]
    internal static int LineHeightsRead;

    /// <summary>
    /// The drawn top of line <paramref name="lineIndex"/>, the sum of the heights of the lines above it. Lines past the
    /// last one are <paramref name="plainLineHeight"/> tall. When given, <paramref name="tops"/> receives the top of
    /// every line passed and of <paramref name="lineIndex"/> itself.
    /// </summary>
    public static float GetDrawnLineTop<TText>(TText text, List<string> lines, int lineIndex, float plainLineHeight,
        float[]? tops = null) where TText : IStyledLineMeasurer
    {
        float top = 0;
        int startOfLineIndex = 0;
        for (int i = 0; i < lineIndex; i++)
        {
            if (tops != null)
            {
                tops[i] = top;
            }

            if (i < lines.Count)
            {
                LineHeightsRead++;
                top += text.GetDrawnLineHeight(i, startOfLineIndex, lines[i]);
                startOfLineIndex += lines[i].Length;
            }
            else
            {
                top += plainLineHeight;
            }
        }

        if (tops != null)
        {
            tops[lineIndex] = top;
        }
        return top;
    }

    /// <summary>
    /// Reads the drawn top of any line, or of <c>lines.Count</c>, from one pass over the lines. A text whose lines are
    /// all <paramref name="uniformLineHeight"/> tall needs no pass.
    /// </summary>
    public static Func<int, float> GetDrawnLineTopReader<TText>(TText text, List<string> lines, float? uniformLineHeight)
        where TText : IStyledLineMeasurer
    {
        if (uniformLineHeight is float lineHeight)
        {
            return lineIndex => lineIndex * lineHeight;
        }

        float[] tops = new float[lines.Count + 1];
        GetDrawnLineTop(text, lines, lines.Count, plainLineHeight: 0, tops);
        return lineIndex => tops[lineIndex];
    }

    /// <summary>
    /// The size in base units of wrapped lines with inline runs. Each line is <see cref="TextLineHeight.Compute"/> tall,
    /// as it is drawn, so the result already includes <paramref name="lineHeightMultiplier"/> (#3481, #6450, #6459).
    /// </summary>
    public static void GetRequiredSize<TText>(TText text, List<string> lines, float lineHeight, float lineHeightMultiplier,
        out int requiredWidth, out int requiredHeight) where TText : IStyledLineMeasurer
    {
        float maxWidth = 0;
        float totalHeight = 0;

        int startOfLineIndex = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            maxWidth = System.Math.Max(maxWidth, text.MeasureDrawnLine(line, startOfLineIndex, out float lineHeightFactor));
            totalHeight += TextLineHeight.Compute(lineHeight, 1, lineHeightMultiplier, lineHeightFactor);
            startOfLineIndex += line.Length;
        }

        // Width rounds up: a RelativeToChildren text wraps at this width, and rounding a fractional width (from a
        // scaled run) down would wrap the very line it came from (#3645).
        // No upper limit, so siblings and parents lay out after every drawn line (#8506).
        requiredWidth = (int)System.Math.Ceiling(maxWidth);
        requiredHeight = (int)(totalHeight + .5f);
    }

    /// <summary>
    /// Whether <paramref name="line"/> measures the same whole as run by run when no run changes its letters' size:
    /// a break inside it, or a surrogate pair a run could split, makes the two differ.
    /// </summary>
    public static bool CanMeasureAsOneRun(ReadOnlySpan<char> line)
    {
        for (int i = 0; i < line.Length; i++)
        {
            if (char.IsSurrogate(line[i]) || (i < line.Length - 1 && MandatoryLineBreak.IsBreak(line[i])))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Whether a run starts or ends at <paramref name="absoluteIndex"/> in the stripped text.</summary>
    public static bool IsRunBoundary(List<InlineVariable> inlineVariables, int absoluteIndex)
    {
        for (int i = 0; i < inlineVariables.Count; i++)
        {
            InlineVariable variable = inlineVariables[i];
            if (variable.CharacterCount > 0 &&
                (variable.StartIndex == absoluteIndex || variable.StartIndex + variable.CharacterCount == absoluteIndex))
            {
                return true;
            }
        }
        return false;
    }
}
