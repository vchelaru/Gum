using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// Reads and changes the namespace that a custom code file declares its partial class in. Comments
/// and string literals are skipped, so a namespace or class named inside one is never matched. The
/// tool's header rewriter and <c>gumcli codegen</c>'s stale-namespace warning both read files through
/// this class, so they agree on what a file declares.
/// </summary>
public static class CustomCodeNamespace
{
    private static readonly Regex NamespaceRegex = new Regex(
        @"^[ \t]*(?<keyword>namespace)[ \t]+(?<name>[@A-Za-z_][@\w.]*)", RegexOptions.Multiline);

    private static readonly Regex PartialClassRegex = new Regex(@"\bpartial[ \t]+class[ \t]+(?<name>@?\w*)");

    /// <summary>
    /// The namespace the file's first partial class is declared in, nested namespaces joined with dots,
    /// or an empty string for the global namespace. Null when it cannot tell: no partial class, or a
    /// namespace declaration inside <c>#if</c>.
    /// </summary>
    /// <param name="className">Reads the partial class of this name instead of the first one.</param>
    public static string? GetDeclaredNamespace(string contents, string? className = null)
    {
        CodeFile file = new CodeFile(contents, className);
        if (file.ClassIndex < 0 || file.HasConditionalNamespace)
        {
            return null;
        }
        return string.Join(".", file.Enclosing.Select(declaration => declaration.Name));
    }

    /// <summary>
    /// The index of the first <c>partial class</c> outside comments and strings, or of the one named
    /// <paramref name="className"/> when given; -1 when there is none.
    /// </summary>
    public static int FindPartialClass(string contents, string? className = null) => new CodeFile(contents, className).ClassIndex;

    /// <summary>Whether the file has a <c>using Name = ...;</c> for <paramref name="name"/>.</summary>
    public static bool HasUsingAlias(string contents, string name)
    {
        bool[] isCode = CSharpCodeMask.Create(contents);
        return Regex.Matches(contents, @"\busing\s+@?" + Regex.Escape(name.TrimStart('@')) + @"\s*=").Any(match => isCode[match.Index]);
    }

    /// <summary>
    /// Returns <paramref name="contents"/> with its partial class declared in <paramref name="newNamespace"/>.
    /// An existing declaration keeps its own form (block or file-scoped); a missing one is added, file-scoped
    /// when <paramref name="useFileScopedWhenAdding"/> and the file has no other namespace. An empty
    /// <paramref name="newNamespace"/> removes the declaration and unindents what it held. A class inside nested
    /// namespaces, or a file with a namespace declaration inside <c>#if</c>, is left as it is.
    /// </summary>
    /// <param name="className">Changes the namespace of the partial class of this name instead of the first one.</param>
    public static string SetNamespace(string contents, string newNamespace, bool useFileScopedWhenAdding, string? className = null)
    {
        CodeFile file = new CodeFile(contents, className);

        ///////////////////Early Out///////////////////
        if (file.ClassIndex < 0 || file.Enclosing.Count > 1 || file.HasConditionalNamespace)
        {
            return contents;
        }
        /////////////////End Early Out/////////////////

        if (file.Enclosing.Count == 1)
        {
            NamespaceDeclaration declaration = file.Enclosing[0];
            if (string.IsNullOrEmpty(newNamespace))
            {
                return declaration.IsFileScoped ? RemoveFileScoped(file, declaration) : RemoveBlock(file, declaration);
            }
            if (declaration.Name == newNamespace)
            {
                return contents;
            }
            return contents.Remove(declaration.NameIndex, declaration.Name.Length).Insert(declaration.NameIndex, newNamespace);
        }

        if (string.IsNullOrEmpty(newNamespace))
        {
            return contents;
        }

        // File-scoped and block namespaces cannot share a file.
        bool fileScoped = useFileScopedWhenAdding && file.Declarations.Count == 0;
        return Add(file, newNamespace, fileScoped);
    }

    private static string RemoveFileScoped(CodeFile file, NamespaceDeclaration declaration)
    {
        string contents = file.Contents;
        int start = LineStart(contents, declaration.KeywordIndex);
        int end = AfterLine(contents, declaration.EndIndex);
        // The blank line that separated it from the class goes with it.
        if (end < contents.Length && IsBlank(contents, end, AfterLine(contents, end)))
        {
            end = AfterLine(contents, end);
        }
        return contents.Remove(start, end - start);
    }

    private static string RemoveBlock(CodeFile file, NamespaceDeclaration declaration)
    {
        string contents = file.Contents;
        StringBuilder builder = new StringBuilder(contents);

        // From the end backwards, so earlier indexes stay valid.
        int closeLineStart = LineStart(contents, declaration.CloseBraceIndex);
        int closeLineEnd = AfterLine(contents, declaration.CloseBraceIndex);
        bool closeAlone = IsBlank(contents, closeLineStart, declaration.CloseBraceIndex)
            && IsBlank(contents, declaration.CloseBraceIndex + 1, closeLineEnd);
        if (closeAlone)
        {
            builder.Remove(closeLineStart, closeLineEnd - closeLineStart);
        }
        else
        {
            builder.Remove(declaration.CloseBraceIndex, 1);
        }

        int openEnd = declaration.EndIndex + 1;
        int bodyStart = IsBlank(contents, openEnd, AfterLine(contents, openEnd)) ? AfterLine(contents, openEnd) : openEnd;
        int bodyEnd = closeAlone ? closeLineStart : declaration.CloseBraceIndex;

        string declarationIndent = contents.Substring(LineStart(contents, declaration.KeywordIndex),
            declaration.KeywordIndex - LineStart(contents, declaration.KeywordIndex));
        string? unit = FindBodyIndentUnit(file, bodyStart, bodyEnd, declarationIndent);
        if (unit != null)
        {
            List<int> lineStarts = LineStartsIn(contents, bodyStart, bodyEnd);
            for (int i = lineStarts.Count - 1; i >= 0; i--)
            {
                int lineStart = lineStarts[i];
                int indexOfUnit = lineStart + declarationIndent.Length;
                if (file.StartsInCode(lineStart) && string.CompareOrdinal(contents, lineStart, declarationIndent + unit, 0, declarationIndent.Length + unit.Length) == 0)
                {
                    builder.Remove(indexOfUnit, unit.Length);
                }
            }
        }

        int start = LineStart(contents, declaration.KeywordIndex);
        builder.Remove(start, bodyStart - start);
        return builder.ToString();
    }

    // The extra indentation the body's first non-blank code line has over the namespace line.
    private static string? FindBodyIndentUnit(CodeFile file, int bodyStart, int bodyEnd, string declarationIndent)
    {
        string contents = file.Contents;
        foreach (int lineStart in LineStartsIn(contents, bodyStart, bodyEnd))
        {
            int lineEnd = LineEnd(contents, lineStart);
            if (!file.StartsInCode(lineStart) || IsBlank(contents, lineStart, lineEnd))
            {
                continue;
            }
            int indentEnd = lineStart;
            while (indentEnd < lineEnd && (contents[indentEnd] == ' ' || contents[indentEnd] == '\t'))
            {
                indentEnd++;
            }
            string indent = contents.Substring(lineStart, indentEnd - lineStart);
            return indent.Length > declarationIndent.Length && indent.StartsWith(declarationIndent)
                ? indent.Substring(declarationIndent.Length)
                : null;
        }
        return null;
    }

    private static string Add(CodeFile file, string newNamespace, bool fileScoped)
    {
        string contents = file.Contents;
        string newLine = contents.Contains("\r\n") ? "\r\n" : "\n";
        int insertAt = FindInsertionPoint(file);

        if (fileScoped)
        {
            return contents.Insert(insertAt, $"namespace {newNamespace};{newLine}{newLine}");
        }

        string unit = DetectIndentUnit(file);
        StringBuilder body = new StringBuilder();
        foreach (int lineStart in LineStartsIn(contents, insertAt, contents.Length))
        {
            int lineEnd = LineEnd(contents, lineStart);
            if (file.StartsInCode(lineStart) && !IsBlank(contents, lineStart, lineEnd))
            {
                body.Append(unit);
            }
            body.Append(contents, lineStart, AfterLine(contents, lineStart) - lineStart);
        }
        string bodyText = body.ToString();
        if (bodyText.Length > 0 && !bodyText.EndsWith("\n"))
        {
            bodyText += newLine;
        }
        return contents.Substring(0, insertAt) +
            $"namespace {newNamespace}{newLine}{{{newLine}" + bodyText + "}" + newLine;
    }

    // After the last using, extern alias, global attribute or closing #endif at the top of the file, outside
    // any #if, and past the blank lines after it, so the class's own leading comments and attributes move with it.
    private static int FindInsertionPoint(CodeFile file)
    {
        string contents = file.Contents;
        int insertAt = 0;
        int depth = 0;
        int lineStart = 0;
        while (lineStart < contents.Length)
        {
            int lineEnd = LineEnd(contents, lineStart);
            string line = contents.Substring(lineStart, lineEnd - lineStart).Trim();
            bool isCode = file.StartsInCode(lineStart) && file.IsCode(lineStart + IndentLength(contents, lineStart, lineEnd));
            int next = AfterLine(contents, lineStart);

            if (line.Length == 0 || !isCode || line.StartsWith("//"))
            {
                // Blank or comment line.
            }
            else if (line.StartsWith("#if"))
            {
                depth++;
            }
            else if (line.StartsWith("#endif"))
            {
                depth--;
                if (depth == 0)
                {
                    insertAt = next;
                }
            }
            else if (line.StartsWith("#"))
            {
                // #else, #region, #nullable and the like.
            }
            else if (line.StartsWith("using ") || line.StartsWith("global using ") || line.StartsWith("extern alias ")
                || line.StartsWith("[assembly:") || line.StartsWith("[module:"))
            {
                if (depth == 0)
                {
                    insertAt = next;
                }
            }
            else
            {
                break;
            }
            lineStart = next;
        }

        while (insertAt < contents.Length && IsBlank(contents, insertAt, LineEnd(contents, insertAt)) && AfterLine(contents, insertAt) < contents.Length)
        {
            insertAt = AfterLine(contents, insertAt);
        }
        return insertAt;
    }

    private static string DetectIndentUnit(CodeFile file)
    {
        string contents = file.Contents;
        int smallestSpaces = int.MaxValue;
        foreach (int lineStart in LineStartsIn(contents, 0, contents.Length))
        {
            int lineEnd = LineEnd(contents, lineStart);
            if (!file.StartsInCode(lineStart) || IsBlank(contents, lineStart, lineEnd))
            {
                continue;
            }
            if (contents[lineStart] == '\t')
            {
                return "\t";
            }
            int spaces = IndentLength(contents, lineStart, lineEnd);
            if (spaces > 0 && spaces < smallestSpaces)
            {
                smallestSpaces = spaces;
            }
        }
        return smallestSpaces == int.MaxValue ? "    " : new string(' ', smallestSpaces);
    }

    private static int IndentLength(string contents, int lineStart, int lineEnd)
    {
        int index = lineStart;
        while (index < lineEnd && (contents[index] == ' ' || contents[index] == '\t'))
        {
            index++;
        }
        return index - lineStart;
    }

    private static int LineStart(string contents, int index)
    {
        int newLine = index == 0 ? -1 : contents.LastIndexOf('\n', index - 1);
        return newLine + 1;
    }

    // The index of the line's \r\n or \n (or the end of the file).
    private static int LineEnd(string contents, int index)
    {
        int newLine = contents.IndexOf('\n', index);
        if (newLine < 0)
        {
            return contents.Length;
        }
        return newLine > index && contents[newLine - 1] == '\r' ? newLine - 1 : newLine;
    }

    // The start of the next line (or the end of the file).
    private static int AfterLine(string contents, int index)
    {
        int newLine = contents.IndexOf('\n', index);
        return newLine < 0 ? contents.Length : newLine + 1;
    }

    private static bool IsBlank(string contents, int start, int end)
    {
        for (int i = start; i < end && i < contents.Length; i++)
        {
            if (!char.IsWhiteSpace(contents[i]))
            {
                return false;
            }
        }
        return true;
    }

    private static List<int> LineStartsIn(string contents, int start, int end)
    {
        List<int> starts = new List<int>();
        int lineStart = start;
        while (lineStart < end)
        {
            starts.Add(lineStart);
            lineStart = AfterLine(contents, lineStart);
        }
        return starts;
    }

    private sealed record NamespaceDeclaration(string Name, int KeywordIndex, int NameIndex, bool IsFileScoped,
        int EndIndex, int CloseBraceIndex);

    /// <summary>A file's namespace declarations and partial class, found outside comments and strings.</summary>
    private sealed class CodeFile
    {
        private readonly bool[] _isCode;

        public string Contents { get; }
        public List<NamespaceDeclaration> Declarations { get; } = new List<NamespaceDeclaration>();
        public int ClassIndex { get; } = -1;
        /// <summary>The namespaces that enclose the class, outermost first.</summary>
        public List<NamespaceDeclaration> Enclosing { get; } = new List<NamespaceDeclaration>();
        /// <summary>
        /// A namespace declaration sits inside <c>#if</c>, so which one applies depends on the build's symbols
        /// and the file's namespace cannot be read or changed.
        /// </summary>
        public bool HasConditionalNamespace { get; private set; }

        public CodeFile(string contents, string? className = null)
        {
            Contents = contents;
            _isCode = CSharpCodeMask.Create(contents);

            foreach (Match match in NamespaceRegex.Matches(contents))
            {
                int keywordIndex = match.Groups["keyword"].Index;
                if (!IsCode(keywordIndex))
                {
                    continue;
                }
                if (IsInsideIf(keywordIndex))
                {
                    HasConditionalNamespace = true;
                    continue;
                }
                Group name = match.Groups["name"];
                int after = SkipWhitespace(name.Index + name.Length);
                if (after >= contents.Length)
                {
                    continue;
                }
                if (contents[after] == ';')
                {
                    Declarations.Add(new NamespaceDeclaration(name.Value, keywordIndex, name.Index, true, after, -1));
                }
                else if (contents[after] == '{')
                {
                    int close = FindMatchingBrace(after);
                    if (close >= 0)
                    {
                        Declarations.Add(new NamespaceDeclaration(name.Value, keywordIndex, name.Index, false, after, close));
                    }
                }
            }

            foreach (Match match in PartialClassRegex.Matches(contents))
            {
                if (IsCode(match.Index) &&
                    (className == null || match.Groups["name"].Value.TrimStart('@') == className.TrimStart('@')))
                {
                    ClassIndex = match.Index;
                    break;
                }
            }

            if (ClassIndex >= 0)
            {
                Enclosing.AddRange(Declarations.Where(declaration => declaration.IsFileScoped
                    ? declaration.EndIndex < ClassIndex
                    : declaration.EndIndex < ClassIndex && ClassIndex < declaration.CloseBraceIndex));
            }
        }

        public bool IsCode(int index) => index >= 0 && index < _isCode.Length && _isCode[index];

        // Counts the #if and #endif directive lines before index.
        private bool IsInsideIf(int index)
        {
            int depth = 0;
            int lineStart = 0;
            while (lineStart < index)
            {
                int lineEnd = LineEnd(Contents, lineStart);
                if (IsCode(lineStart))
                {
                    string line = Contents.Substring(lineStart, lineEnd - lineStart).TrimStart();
                    if (line.StartsWith("#if"))
                    {
                        depth++;
                    }
                    else if (line.StartsWith("#endif"))
                    {
                        depth--;
                    }
                }
                lineStart = AfterLine(Contents, lineStart);
            }
            return depth > 0;
        }

        /// <summary>Whether the line starting at <paramref name="lineStart"/> begins outside a multi-line comment or string.</summary>
        public bool StartsInCode(int lineStart) => lineStart == 0 || IsCode(lineStart - 1);

        private int SkipWhitespace(int index)
        {
            while (index < Contents.Length && (char.IsWhiteSpace(Contents[index]) || !IsCode(index)))
            {
                index++;
            }
            return index;
        }

        private int FindMatchingBrace(int openIndex)
        {
            int depth = 0;
            for (int i = openIndex; i < Contents.Length; i++)
            {
                if (!IsCode(i))
                {
                    continue;
                }
                if (Contents[i] == '{')
                {
                    depth++;
                }
                else if (Contents[i] == '}')
                {
                    depth--;
                    if (depth == 0)
                    {
                        return i;
                    }
                }
            }
            return -1;
        }
    }
}
