using System;
using System.Text;

namespace GumRuntime;

/// <summary>
/// Recognizes design token references (<c>{Alias:path}</c>, such as <c>{Brand:color.primary}</c>) in the right side of a
/// <c>VariableReferences</c> row. The Gum tool resolves a row holding one and bakes the value into the save; the runtime
/// skips the row and keeps that value.
/// </summary>
public static class DesignTokenReferences
{
    /// <summary>
    /// Whether <paramref name="rightSide"/> contains a token reference anywhere, alone (<c>{Brand:spacing.md}</c>) or
    /// mixed with an expression (<c>{Brand:spacing.md} * 2</c>). The alias is non-empty and has no <c>:</c>, <c>{</c>
    /// or <c>}</c>; the path is non-empty and has no <c>{</c> or <c>}</c>. Text inside string and char literals is
    /// not a token.
    /// </summary>
    public static bool IsTokenReference(string? rightSide)
    {
        return !string.IsNullOrEmpty(rightSide) && FindToken(rightSide!, 0, out _, out _, out _) >= 0;
    }

    /// <summary>
    /// Whether <paramref name="rightSide"/> is one token and nothing else, ignoring surrounding white space.
    /// </summary>
    public static bool IsSingleToken(string? rightSide)
    {
        if (string.IsNullOrEmpty(rightSide))
        {
            return false;
        }
        string trimmed = rightSide!.Trim();
        return FindToken(trimmed, 0, out int end, out _, out string? member) == 0 && end == trimmed.Length && member == null;
    }

    /// <summary>
    /// Returns <paramref name="rightSide"/> with each token replaced by what <paramref name="replace"/> returns for it.
    /// The callback gets the token text (<c>{Brand:color.primary}</c>) and the member written right after it
    /// (<c>Red</c> in <c>{Brand:color.primary}.Red</c>), or null when there is none; the member is replaced with the
    /// token. Returns null as soon as <paramref name="replace"/> does.
    /// </summary>
    public static string? ReplaceTokens(string rightSide, Func<string, string?, string?> replace)
    {
        StringBuilder? builder = null;
        int copiedTo = 0;
        while (true)
        {
            int start = FindToken(rightSide, copiedTo, out int end, out string token, out string? member);
            if (start < 0)
            {
                break;
            }
            string? replacement = replace(token, member);
            if (replacement == null)
            {
                return null;
            }
            builder ??= new StringBuilder(rightSide.Length);
            builder.Append(rightSide, copiedTo, start - copiedTo).Append(replacement);
            copiedTo = end;
        }

        if (builder == null)
        {
            return rightSide;
        }
        builder.Append(rightSide, copiedTo, rightSide.Length - copiedTo);
        return builder.ToString();
    }

    /// <summary>
    /// Whether <paramref name="rightSide"/> reads tokens and literals only (<c>{Brand:spacing.md} * 2</c>), no variable of
    /// any element, so the row means the same in every element.
    /// </summary>
    public static bool ReadsOnlyTokens(string? rightSide)
    {
        if (!IsTokenReference(rightSide))
        {
            return false;
        }
        foreach (char c in ReplaceTokens(rightSide!, (_, _) => "0")!)
        {
            if (char.IsLetter(c) || c == '_')
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Splits an optional state prefix (<c>Highlighted:</c> in <c>Highlighted:Box.X</c>) off <paramref name="rightSide"/>
    /// and returns the rest. Only a plain name before the first <c>:</c> is a prefix, so the <c>:</c> inside a token
    /// (<c>{Brand:spacing.md}</c>) is never read as one. <paramref name="statePrefix"/> keeps the <c>:</c>, or is empty.
    /// </summary>
    public static string RemoveStatePrefix(string rightSide, out string statePrefix)
    {
        statePrefix = string.Empty;
        int colon = rightSide.IndexOf(':');
        if (colon <= 0)
        {
            return rightSide;
        }
        for (int i = 0; i < colon; i++)
        {
            char c = rightSide[i];
            if (!char.IsLetterOrDigit(c) && c != '_' && !char.IsWhiteSpace(c))
            {
                return rightSide;
            }
        }
        statePrefix = rightSide.Substring(0, colon + 1);
        return rightSide.Substring(colon + 1);
    }

    // Finds the first token at or after startIndex, outside string and char literals. Returns its start, or -1. end is
    // the index after the token and its member (".Red"), if any.
    private static int FindToken(string text, int startIndex, out int end, out string token, out string? member)
    {
        end = -1;
        token = string.Empty;
        member = null;
        char quote = '\0';
        int open = -1;
        int colon = -1;
        for (int i = startIndex; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0')
            {
                if (c == '\\')
                {
                    i++;
                }
                else if (c == quote)
                {
                    quote = '\0';
                }
                continue;
            }

            switch (c)
            {
                case '"':
                case '\'':
                    quote = c;
                    open = -1;
                    break;
                case '{':
                    open = i;
                    colon = -1;
                    break;
                case ':':
                    if (open >= 0 && colon < 0)
                    {
                        colon = i;
                    }
                    break;
                case '}':
                    if (open >= 0 && colon > open + 1 && i > colon + 1)
                    {
                        token = text.Substring(open, i + 1 - open);
                        end = i + 1;
                        if (end + 1 < text.Length && text[end] == '.' && (char.IsLetter(text[end + 1]) || text[end + 1] == '_'))
                        {
                            int memberEnd = end + 1;
                            while (memberEnd < text.Length && (char.IsLetterOrDigit(text[memberEnd]) || text[memberEnd] == '_'))
                            {
                                memberEnd++;
                            }
                            member = text.Substring(end + 1, memberEnd - end - 1);
                            end = memberEnd;
                        }
                        return open;
                    }
                    open = -1;
                    break;
            }
        }
        return -1;
    }
}

/// <summary>
/// Why a design token in a <c>VariableReferences</c> row gives no value. Reported by the tool and <c>gumcli check</c>.
/// </summary>
public class DesignTokenFailure
{
    /// <summary>The token as written, such as <c>{Brand:color.primary}</c>.</summary>
    public string Reference { get; set; } = string.Empty;

    /// <summary>UnknownAlias, DuplicateAlias, MissingFile, UnreadableFile, MissingToken, TokenInError, WrongType or ProjectVersion.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>A sentence saying what is wrong.</summary>
    public string Message { get; set; } = string.Empty;
}

/// <summary>
/// Replaces each design token in <paramref name="rightSide"/> with a C# literal of its value. Returns false with
/// <paramref name="failure"/> set when a token gives no value.
/// </summary>
public delegate bool DesignTokenResolveHandler(string rightSide, out string resolved, out DesignTokenFailure? failure);
