using System;
using System.Collections.Generic;
using System.Text;

namespace RenderingLibrary.Graphics;

/// <summary>
/// Reads text as Unicode code points rather than UTF-16 chars, so a character outside the Basic
/// Multilingual Plane (an emoji), stored as a surrogate pair, stays one code point. Shared by font glyph
/// growth and missing-character detection on every backend that grows fonts (#8940).
/// </summary>
internal static class TextCodepoints
{
    /// <summary>
    /// Returns the code point starting at <paramref name="index"/> and advances <paramref name="index"/>
    /// past it. An unpaired surrogate is returned as its own value.
    /// </summary>
    public static int Read(string text, ref int index)
    {
        if (char.IsSurrogatePair(text, index))
        {
            int codepoint = char.ConvertToUtf32(text[index], text[index + 1]);
            index += 2;
            return codepoint;
        }
        return text[index++];
    }

    /// <summary>The code points of <paramref name="text"/>, in order.</summary>
    public static IEnumerable<int> Enumerate(string text)
    {
        int index = 0;
        while (index < text.Length)
        {
            yield return Read(text, ref index);
        }
    }

    /// <summary>
    /// Appends <paramref name="codepoint"/> as UTF-16, a surrogate pair when it is outside the Basic
    /// Multilingual Plane.
    /// </summary>
    public static void Append(StringBuilder builder, int codepoint)
    {
        if (codepoint > char.MaxValue)
        {
            builder.Append(char.ConvertFromUtf32(codepoint));
        }
        else
        {
            // An unpaired surrogate read from the text goes back out unchanged.
            builder.Append((char)codepoint);
        }
    }

    /// <summary>The UTF-16 text of <paramref name="codepoints"/>.</summary>
    public static string ToText(IEnumerable<int> codepoints)
    {
        StringBuilder builder = new();
        foreach (int codepoint in codepoints)
        {
            Append(builder, codepoint);
        }
        return builder.ToString();
    }

    /// <summary>Whether <paramref name="codepoint"/> is a control character. None lie outside the BMP.</summary>
    public static bool IsControl(int codepoint) => codepoint <= char.MaxValue && char.IsControl((char)codepoint);

    /// <summary>
    /// Returns the distinct code points in <paramref name="text"/> for which <paramref name="hasCodepoint"/>
    /// is false, in first-encounter order, as UTF-16 text; an empty string when there are none.
    /// </summary>
    /// <remarks>
    /// <paramref name="font"/> is passed through to <paramref name="hasCodepoint"/> so callers can pass a
    /// non-capturing lambda: this runs on every wrap, and a capturing lambda or method group would
    /// allocate a delegate each call.
    /// </remarks>
    public static string GetMissing<TFont>(string? text, TFont font, Func<TFont, int, bool> hasCodepoint)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        StringBuilder? missing = null;
        HashSet<int>? seen = null;
        int index = 0;
        while (index < text!.Length)
        {
            int codepoint = Read(text, ref index);
            if (!hasCodepoint(font, codepoint))
            {
                seen ??= new HashSet<int>();
                if (seen.Add(codepoint))
                {
                    missing ??= new StringBuilder();
                    Append(missing, codepoint);
                }
            }
        }

        return missing?.ToString() ?? string.Empty;
    }
}
