namespace RenderingLibrary.Graphics;

/// <summary>
/// A place where a line may end, shaped like RichTextKit's <c>LineBreak</c> so a UAX #14 line breaker can
/// stand in for <see cref="SpaceHyphenLineBreaker"/>. Positions are UTF-16 indices into the text.
/// </summary>
internal readonly struct LineBreakOpportunity
{
    /// <summary>Where the text before the break ends when measuring it, before the space the break consumes.</summary>
    public readonly int PositionMeasure;

    /// <summary>Where the next line starts, after the space the break consumes.</summary>
    public readonly int PositionWrap;

    public LineBreakOpportunity(int positionMeasure, int positionWrap)
    {
        PositionMeasure = positionMeasure;
        PositionWrap = positionWrap;
    }
}

/// <summary>
/// Finds where Gum's own wrapping may break a line: after every space (one break per space, so a run of spaces
/// gives several) and after a hyphen <see cref="IsBreakAfterHyphen"/> allows, then once at the end of the text.
/// This is not UAX #14. Newlines are not reported; the wrap loop cuts at them itself. A struct, so iterating
/// allocates nothing.
/// </summary>
internal struct SpaceHyphenLineBreaker
{
    private readonly string _text;
    private int _position;
    private bool _isDone;

    public SpaceHyphenLineBreaker(string text)
    {
        _text = text;
        _position = 0;
        _isDone = false;
    }

    /// <summary>Returns the next break opportunity, or false after the one at the end of the text.</summary>
    public bool NextBreak(out LineBreakOpportunity lineBreak)
    {
        for (int i = _position; i < _text.Length; i++)
        {
            if (_text[i] == ' ')
            {
                _position = i + 1;
                lineBreak = new LineBreakOpportunity(i, i + 1);
                return true;
            }
            if (IsBreakAfterHyphen(i))
            {
                _position = i + 1;
                lineBreak = new LineBreakOpportunity(i + 1, i + 1);
                return true;
            }
        }

        if (_isDone)
        {
            lineBreak = default;
            return false;
        }

        _isDone = true;
        _position = _text.Length;
        lineBreak = new LineBreakOpportunity(_text.Length, _text.Length);
        return true;
    }

    /// <summary>
    /// Whether a line may break after the hyphen-minus at <paramref name="index"/>, following UAX #14: not
    /// after a hyphen that starts a word (LB20a), not before a digit (LB25), and not before a space, newline
    /// or another hyphen, which break or join on their own. U+2011 (non-breaking hyphen) is not '-', so it
    /// never breaks.
    /// </summary>
    private bool IsBreakAfterHyphen(int index)
    {
        if (_text[index] != '-' || index == 0 || index == _text.Length - 1)
        {
            return false;
        }
        char before = _text[index - 1];
        char after = _text[index + 1];
        return !char.IsWhiteSpace(before)
            && !char.IsWhiteSpace(after)
            && after != '-'
            && !char.IsDigit(after);
    }
}
