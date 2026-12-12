namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// Marks which characters of C# source are code, as opposed to comments, string literals and
/// character literals, so a text search can ignore a keyword that only appears inside one.
/// Preprocessor directive lines count as code. A lexical approximation: enough to find
/// declarations in a custom code file, not a parser.
/// </summary>
internal static class CSharpCodeMask
{
    public static bool[] Create(string text)
    {
        bool[] isCode = new bool[text.Length];
        int i = 0;
        bool atLineStart = true;
        while (i < text.Length)
        {
            char c = text[i];
            char next = i + 1 < text.Length ? text[i + 1] : '\0';

            if (c == '\n')
            {
                isCode[i++] = true;
                atLineStart = true;
                continue;
            }
            if (atLineStart && c == '#')
            {
                // A directive runs to the end of its line, quotes and all.
                while (i < text.Length && text[i] != '\n')
                {
                    isCode[i++] = true;
                }
                continue;
            }
            if (!char.IsWhiteSpace(c))
            {
                atLineStart = false;
            }

            if (c == '/' && next == '/')
            {
                while (i < text.Length && text[i] != '\n')
                {
                    i++;
                }
            }
            else if (c == '/' && next == '*')
            {
                int end = text.IndexOf("*/", i + 2, System.StringComparison.Ordinal);
                i = end < 0 ? text.Length : end + 2;
            }
            else if (c == '\'')
            {
                i = SkipQuoted(text, i + 1, '\'', verbatim: false);
            }
            else if (c == '"' || ((c == '@' || c == '$') && IsStringStart(text, i)))
            {
                i = SkipString(text, i);
            }
            else
            {
                isCode[i++] = true;
            }
        }
        return isCode;
    }

    // An @, $, $@ or @$ prefix followed by a quote.
    private static bool IsStringStart(string text, int index)
    {
        int i = index;
        while (i < text.Length && (text[i] == '@' || text[i] == '$'))
        {
            i++;
        }
        return i < text.Length && text[i] == '"';
    }

    // Returns the index after the string that starts (with any prefix) at index.
    private static int SkipString(string text, int index)
    {
        bool verbatim = false;
        bool interpolated = false;
        int i = index;
        while (text[i] == '@' || text[i] == '$')
        {
            verbatim |= text[i] == '@';
            interpolated |= text[i] == '$';
            i++;
        }

        int quotes = 0;
        while (i + quotes < text.Length && text[i + quotes] == '"')
        {
            quotes++;
        }
        if (quotes >= 3)
        {
            // Raw string: ends at the same run of quotes.
            string closing = new string('"', quotes);
            int end = text.IndexOf(closing, i + quotes, System.StringComparison.Ordinal);
            return end < 0 ? text.Length : end + quotes;
        }

        i++;
        int holeDepth = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (interpolated && c == '{')
            {
                if (holeDepth == 0 && i + 1 < text.Length && text[i + 1] == '{')
                {
                    i += 2;
                    continue;
                }
                holeDepth++;
            }
            else if (interpolated && c == '}' && holeDepth > 0)
            {
                holeDepth--;
            }
            else if (holeDepth > 0 && c == '"')
            {
                i = SkipQuoted(text, i + 1, '"', verbatim: false);
                continue;
            }
            else if (!verbatim && c == '\\')
            {
                i += 2;
                continue;
            }
            else if (c == '"')
            {
                if (verbatim && i + 1 < text.Length && text[i + 1] == '"')
                {
                    i += 2;
                    continue;
                }
                return i + 1;
            }
            else if (!verbatim && c == '\n')
            {
                // An unterminated regular string ends at the line.
                return i;
            }
            i++;
        }
        return i;
    }

    private static int SkipQuoted(string text, int index, char quote, bool verbatim)
    {
        int i = index;
        while (i < text.Length)
        {
            char c = text[i];
            if (!verbatim && c == '\\')
            {
                i += 2;
                continue;
            }
            if (c == quote)
            {
                return i + 1;
            }
            if (c == '\n')
            {
                return i;
            }
            i++;
        }
        return i;
    }
}
