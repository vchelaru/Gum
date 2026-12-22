using System;
using System.Collections.Generic;

namespace RenderingLibrary.Graphics;

/// <summary>
/// Hit testing shared by every backend's Text: <c>TextExtensions.GetCharacterIndexAtPosition</c>
/// (MonoGame, KNI, FNA, raylib), <c>TextBoxBase.GetCaretIndexAtPosition</c>, and Skia's
/// <c>Text.GetCharacterIndexAtPosition</c>.
/// </summary>
internal static class TextHitTesting
{
    /// <summary>
    /// Turns a screen point back by the text's absolute rotation about the text's top-left, the
    /// point every renderer rotates text around, so the unrotated hit-test math finds the character
    /// drawn under the point. Unrotated text leaves the point unchanged.
    /// </summary>
    public static void UnrotatePoint(IRenderableIpso text, ref float screenX, ref float screenY)
    {
        float rotation = text.GetAbsoluteRotation();
        if (rotation == 0)
        {
            return;
        }

        float pivotX = text.GetAbsoluteX();
        float pivotY = text.GetAbsoluteY();
        double radians = rotation * System.Math.PI / 180;
        float cos = (float)System.Math.Cos(radians);
        float sin = (float)System.Math.Sin(radians);
        float offsetX = screenX - pivotX;
        float offsetY = screenY - pivotY;

        screenX = pivotX + offsetX * cos - offsetY * sin;
        screenY = pivotY + offsetX * sin + offsetY * cos;
    }

    /// <summary>
    /// The distance from the top of a Text's box down to the top of its wrapped lines, as every
    /// renderer draws them: centered text splits the leftover height, bottom-aligned text takes all of it.
    /// </summary>
    public static float GetVerticalAlignmentOffset(VerticalAlignment verticalAlignment, float boxHeight, float wrappedTextHeight)
    {
        switch (verticalAlignment)
        {
            case VerticalAlignment.Center:
                return (boxHeight - wrappedTextHeight) / 2.0f;
            case VerticalAlignment.Bottom:
                return boxHeight - wrappedTextHeight;
            default:
                return 0;
        }
    }

    /// <summary>
    /// Whether <see cref="GetHorizontalAlignmentOffset"/> reads the line's width. A caller that must measure the
    /// line to get it skips the measurement when this is false (left alignment), where the offset is 0.
    /// </summary>
    public static bool PlacesLineByWidth(HorizontalAlignment horizontalAlignment) =>
        horizontalAlignment == HorizontalAlignment.Center || horizontalAlignment == HorizontalAlignment.Right;

    /// <summary>
    /// The distance from the left of a Text's box to the start of a line drawn <paramref name="lineWidth"/>
    /// wide: centered lines split the leftover width, right-aligned lines take all of it.
    /// </summary>
    public static float GetHorizontalAlignmentOffset(HorizontalAlignment horizontalAlignment, float boxWidth, float lineWidth)
    {
        switch (horizontalAlignment)
        {
            case HorizontalAlignment.Center:
                return (boxWidth - lineWidth) / 2.0f;
            case HorizontalAlignment.Right:
                return boxWidth - lineWidth;
            default:
                return 0;
        }
    }

    /// <summary>
    /// True when <paramref name="index"/> is the high half of a surrogate pair (an emoji), which is
    /// one character stored as two chars.
    /// </summary>
    public static bool IsSurrogatePairAt(string text, int index) =>
        index >= 0 && index + 1 < text.Length && char.IsHighSurrogate(text[index]) && char.IsLowSurrogate(text[index + 1]);

    /// <summary>
    /// Returns the index in <paramref name="text"/> nearest <paramref name="cursorOffset"/>, an x offset in
    /// drawn units from the start of the line. A surrogate pair is one character, so the result is never
    /// between its halves.
    /// </summary>
    /// <param name="text">The line.</param>
    /// <param name="cursorOffset">The x offset from the line's start, in drawn units.</param>
    /// <param name="getAdvance">The drawn advance of the characters from a start index for a length.</param>
    public static int GetIndexInLine(string? text, float cursorOffset, Func<string, int, int, float> getAdvance)
    {
        text ??= string.Empty;
        int start = FindCharacterInLine(text, cursorOffset, getAdvance, out int characterLength, out bool isPastMiddle);
        if (start < 0)
        {
            return text.Length;
        }
        return isPastMiddle ? start + characterLength : start;
    }

    /// <summary>
    /// The start of the first character in <paramref name="text"/> that ends past <paramref name="cursorOffset"/>,
    /// or -1 when the offset is past the end of the line. An offset left of the line gives the first character.
    /// </summary>
    private static int FindCharacterInLine(string text, float cursorOffset, Func<string, int, int, float> getAdvance,
        out int characterLength, out bool isPastMiddle)
    {
        float distanceMeasuredSoFar = 0;

        for (int i = 0; i < text.Length; i += characterLength)
        {
            characterLength = IsSurrogatePairAt(text, i) ? 2 : 1;
            float advance = getAdvance(text, i, characterLength);

            distanceMeasuredSoFar += advance;

            if (distanceMeasuredSoFar > cursorOffset)
            {
                isPastMiddle = distanceMeasuredSoFar - (advance / 2.0f) <= cursorOffset;
                return i;
            }
        }

        characterLength = 0;
        isPastMiddle = false;
        return -1;
    }

    /// <summary>
    /// Returns the index in <paramref name="text"/> of the character drawn at <paramref name="cursorOffset"/>, or
    /// -1 when the offset is left or right of the line.
    /// </summary>
    /// <inheritdoc cref="GetIndexInLine(string?, float, Func{string, int, int, float})" path="/param"/>
    public static int GetCharacterInLine(string? text, float cursorOffset, Func<string, int, int, float> getAdvance) =>
        cursorOffset < 0 ? -1 : FindCharacterInLine(text ?? string.Empty, cursorOffset, getAdvance, out _, out _);

    /// <summary>
    /// Whether the character at <paramref name="index"/> is drawn: not a line break, and revealed by
    /// <paramref name="maxLettersToShow"/>.
    /// </summary>
    public static bool IsCharacterDrawn(char character, int index, int? maxLettersToShow) =>
        !MandatoryLineBreak.IsBreak(character) && (maxLettersToShow == null || index < maxLettersToShow.Value);

    /// <inheritdoc cref="GetIndexInLine(string?, float, Func{string, int, int, float})"/>
    /// <param name="text">The line.</param>
    /// <param name="cursorOffset">The x offset from the line's start, in drawn units.</param>
    /// <param name="getCharacterAdvance">The drawn advance of one character; a surrogate pair sums its halves.</param>
    /// <param name="getKerning">The drawn kerning between a character and the next one on the line, added to the
    /// first character's advance so each character starts where it is drawn; null when the font has no kerning.</param>
    public static int GetIndexInLine(string? text, float cursorOffset, Func<char, float> getCharacterAdvance,
        Func<char, char, float>? getKerning = null) =>
        GetIndexInLine(text, cursorOffset, SumAdvances(getCharacterAdvance, getKerning));

    /// <summary>
    /// The drawn advance of a run of characters from per-character advances, including the kerning to the next one.
    /// </summary>
    public static Func<string, int, int, float> SumAdvances(Func<char, float> getCharacterAdvance,
        Func<char, char, float>? getKerning = null) =>
        (line, start, length) =>
        {
            float advance = 0;
            for (int i = 0; i < length; i++)
            {
                advance += getCharacterAdvance(line[start + i]);
            }
            int next = start + length;
            if (getKerning != null && next < line.Length)
            {
                advance += getKerning(line[next - 1], line[next]);
            }
            return advance;
        };

    /// <summary>
    /// Returns the index into the concatenation of <paramref name="lines"/> nearest a point given
    /// relative to the top-left of the first line, before horizontal alignment.
    /// </summary>
    /// <param name="lines">The wrapped lines, as drawn.</param>
    /// <param name="cursorXOffset">The point's x offset from the text's left edge.</param>
    /// <param name="cursorYOffset">The point's y offset from the top of the first line.</param>
    /// <param name="getLineTop">The distance from the top of the first line to the top of a line.</param>
    /// <param name="getLineXOffset">The horizontal alignment offset of a line.</param>
    /// <param name="getIndexInLine">The index in a line nearest an x offset from the line's start.</param>
    public static int GetIndexInWrappedLines(
        List<string> lines,
        float cursorXOffset,
        float cursorYOffset,
        Func<int, float> getLineTop,
        Func<string, float> getLineXOffset,
        Func<float, string, int> getIndexInLine) =>
        GetIndexInWrappedLines(lines, cursorXOffset, cursorYOffset, getLineTop,
            (_, lineText) => getLineXOffset(lineText),
            (offset, _, lineText) => getIndexInLine(offset, lineText));

    /// <inheritdoc cref="GetIndexInWrappedLines(List{string}, float, float, Func{int, float}, Func{string, float}, Func{float, string, int})"/>
    /// <param name="lines">The wrapped lines, as drawn.</param>
    /// <param name="cursorXOffset">The point's x offset from the text's left edge.</param>
    /// <param name="cursorYOffset">The point's y offset from the top of the first line.</param>
    /// <param name="getLineTop">The distance from the top of the first line to the top of a line.</param>
    /// <param name="getLineXOffset">The horizontal alignment offset of a line, given the index of its first
    /// character in the concatenated lines (where its inline runs start) and its text.</param>
    /// <param name="getIndexInLine">The index in a line nearest an x offset from the line's start, given the
    /// x offset, the index of the line's first character in the concatenated lines, and its text.</param>
    public static int GetIndexInWrappedLines(
        List<string> lines,
        float cursorXOffset,
        float cursorYOffset,
        Func<int, float> getLineTop,
        Func<int, string, float> getLineXOffset,
        Func<float, int, string, int> getIndexInLine)
    {
        int index = 0;
        int lineOn = FindLine(lines, cursorYOffset, getLineTop, out int startOfLine);

        if (lineOn < lines.Count)
        {
            string lineText = lines[lineOn];
            int indexInThisLine = getIndexInLine(cursorXOffset - getLineXOffset(startOfLine, lineText), startOfLine, lineText);

            // A click past the end of a wrapped line's trailing space puts the caret before the
            // space, so it stays on this line rather than jumping to the start of the next.
            bool isOnLastLine = lineOn == lines.Count - 1;
            if (!isOnLastLine &&
                indexInThisLine == lineText.Length &&
                indexInThisLine > 0 &&
                char.IsWhiteSpace(lineText[indexInThisLine - 1]))
            {
                index = indexInThisLine - 1;
            }
            else
            {
                index = indexInThisLine;
            }
        }

        return startOfLine + index;
    }

    // The line at a y offset, clamped to the first and last lines.
    private static int FindLine(List<string> lines, float cursorYOffset, Func<int, float> getLineTop, out int startOfLine)
    {
        startOfLine = 0;
        int lineOn = 0;
        while (lineOn < lines.Count - 1 && getLineTop(lineOn + 1) <= cursorYOffset)
        {
            startOfLine += lines[lineOn].Length;
            lineOn++;
        }
        return lineOn;
    }

    /// <summary>
    /// Returns the index into the concatenation of <paramref name="lines"/> of the character drawn at a point given
    /// relative to the top-left of the first line, or -1 when the point is over no drawn character.
    /// </summary>
    /// <param name="lines">The wrapped lines, as drawn.</param>
    /// <param name="cursorXOffset">The point's x offset from the text's left edge.</param>
    /// <param name="cursorYOffset">The point's y offset from the top of the first line.</param>
    /// <param name="getLineTop">The distance from the top of the first line to the top of a line.</param>
    /// <param name="getLineXOffset">The horizontal alignment offset of a line, given the index of its first
    /// character in the concatenated lines and its text.</param>
    /// <param name="getIndexInLine">The character in a line at an x offset from the line's start, or -1.</param>
    /// <param name="maxLettersToShow">The typewriter limit; a character it hides is not found.</param>
    /// <param name="ellipsisStart">Where the "..." that replaced cut text begins, or null. It stands for no single
    /// character, so it is not found.</param>
    public static int GetCharacterInWrappedLines(
        List<string> lines,
        float cursorXOffset,
        float cursorYOffset,
        Func<int, float> getLineTop,
        Func<int, string, float> getLineXOffset,
        Func<float, int, string, int> getIndexInLine,
        int? maxLettersToShow,
        int? ellipsisStart)
    {
        if (lines.Count == 0 || cursorYOffset < 0 || cursorYOffset >= getLineTop(lines.Count))
        {
            return -1;
        }

        int lineOn = FindLine(lines, cursorYOffset, getLineTop, out int startOfLine);
        string lineText = lines[lineOn];
        int indexInLine = getIndexInLine(cursorXOffset - getLineXOffset(startOfLine, lineText), startOfLine, lineText);

        int index = startOfLine + indexInLine;

        return indexInLine >= 0
            && (ellipsisStart == null || index < ellipsisStart.Value)
            && IsCharacterDrawn(lineText[indexInLine], index, maxLettersToShow)
            ? index
            : -1;
    }
}
