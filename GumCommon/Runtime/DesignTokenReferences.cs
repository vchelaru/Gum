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
        if (string.IsNullOrEmpty(rightSide))
        {
            return false;
        }

        char quote = '\0';
        int open = -1;
        int colon = -1;
        for (int i = 0; i < rightSide!.Length; i++)
        {
            char c = rightSide[i];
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
                        return true;
                    }
                    open = -1;
                    break;
            }
        }
        return false;
    }
}
