namespace RenderingLibrary.Graphics;

/// <summary>
/// A place where a line may end, shaped like RichTextKit's <c>LineBreak</c> so Gum's breaker can step up Unicode
/// versions in lockstep with it. Positions are UTF-16 indices into the text.
/// </summary>
internal readonly struct LineBreakOpportunity
{
    /// <summary>Where the text before the break ends when measuring it, before the spaces and zero-width spaces the break consumes.</summary>
    public readonly int PositionMeasure;

    /// <summary>Where the next line starts, after the spaces the break consumes.</summary>
    public readonly int PositionWrap;

    /// <summary>
    /// True for a mandatory break after a hard line break (LF, CR, CRLF, FF, LS, PS). Unlike RichTextKit, the
    /// hard break stays before <see cref="PositionMeasure"/>, because Gum keeps it in the wrapped line.
    /// </summary>
    public readonly bool Required;

    public LineBreakOpportunity(int positionMeasure, int positionWrap, bool required = false)
    {
        PositionMeasure = positionMeasure;
        PositionWrap = positionWrap;
        Required = required;
    }
}

/// <summary>
/// The characters that force a new line (UAX #14 classes BK, CR and LF in Unicode 3.0): LF, CR, FF, LS and PS.
/// A line ending in one keeps it, but it has no width.
/// </summary>
public static class MandatoryLineBreak
{
    private const char LineSeparator = (char)0x2028;
    private const char ParagraphSeparator = (char)0x2029;

    public static bool IsBreak(char character) =>
        character == '\n' || character == '\r' || character == '\f' || character == LineSeparator || character == ParagraphSeparator;

    /// <summary>Whether <paramref name="text"/> holds any mandatory break. Allocates nothing.</summary>
    public static bool Contains(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            if (IsBreak(text[i]))
            {
                return true;
            }
        }
        return false;
    }
}

/// <summary>
/// Finds where a line may break following UAX #14 as published with Unicode 3.0 (tr14-6): its classes and pair
/// table (<see cref="UnicodeLineBreakData"/>), with spaces and hard breaks handled in the loop as its sample code
/// does. A run of spaces is one break, after the run. SA resolves to AL (LB 1), so there is no dictionary.
/// Reports each opportunity in order, then once at the end of the text. A struct, so iterating allocates nothing.
/// </summary>
internal struct UnicodeLineBreaker
{
    private readonly string _text;
    private int _position;
    private bool _isDone;

    public UnicodeLineBreaker(string text)
    {
        _text = text;
        _position = 0;
        _isDone = false;
    }

    /// <summary>Returns the next break opportunity, or false after the one at the end of the text.</summary>
    public bool NextBreak(out LineBreakOpportunity lineBreak)
    {
        string text = _text;
        int length = text.Length;
        int start = _position;

        if (start >= length)
        {
            if (_isDone)
            {
                lineBreak = default;
                return false;
            }
            _isDone = true;
            lineBreak = new LineBreakOpportunity(length, length);
            return true;
        }

        LineBreakClass before = UnicodeLineBreakData.GetClass(text[start]);
        if (IsHardBreak(before))
        {
            lineBreak = Required(start, before);
            return true;
        }

        // Spaces at the start of the text or of a line have no base, so they count as ID (LB 7): a break after
        // the run, except before the classes LB 8 never breaks before.
        int spaceStart = -1;
        if (before == LineBreakClass.SP)
        {
            before = LineBreakClass.ID;
            spaceStart = start;
        }
        // Where a run of zero-width spaces before the break starts. Like spaces, they are not measured, so a
        // line that breaks after one does not end in it.
        int zeroWidthStart = before == LineBreakClass.ZW ? start : -1;

        for (int i = start + 1; i < length; i++)
        {
            LineBreakClass after = UnicodeLineBreakData.GetClass(text[i]);
            if (after == LineBreakClass.SP)
            {
                // LB 4: never before a space; the break, if any, comes after the run.
                if (spaceStart < 0)
                {
                    spaceStart = i;
                }
                continue;
            }
            if (IsHardBreak(after))
            {
                // LB 3b: never before a hard break, LB 3a: always after it.
                lineBreak = Required(i, after);
                return true;
            }

            byte pair = UnicodeLineBreakData.GetPair(before, after);
            if (pair == UnicodeLineBreakData.Direct || (pair == UnicodeLineBreakData.Indirect && spaceStart >= 0))
            {
                _position = i;
                int measureEnd = zeroWidthStart >= 0 ? zeroWidthStart : spaceStart >= 0 ? spaceStart : i;
                lineBreak = new LineBreakOpportunity(measureEnd, i);
                return true;
            }
            if (after == LineBreakClass.ZW)
            {
                if (zeroWidthStart < 0 || spaceStart >= 0)
                {
                    zeroWidthStart = i;
                }
            }
            else
            {
                zeroWidthStart = -1;
            }
            before = after;
            spaceStart = -1;
        }

        _position = length;
        if (spaceStart >= 0)
        {
            // Trailing spaces get their own break before the one at the end, so the last word is empty.
            lineBreak = new LineBreakOpportunity(spaceStart, length);
            return true;
        }
        _isDone = true;
        lineBreak = new LineBreakOpportunity(length, length);
        return true;
    }

    private LineBreakOpportunity Required(int index, LineBreakClass hardBreak)
    {
        int end = index + 1;
        // LB 3a: never between CR and LF.
        if (hardBreak == LineBreakClass.CR && end < _text.Length && _text[end] == '\n')
        {
            end++;
        }
        _position = end;
        return new LineBreakOpportunity(end, end, required: true);
    }

    private static bool IsHardBreak(LineBreakClass lineBreakClass) =>
        lineBreakClass == LineBreakClass.BK || lineBreakClass == LineBreakClass.CR || lineBreakClass == LineBreakClass.LF;
}
