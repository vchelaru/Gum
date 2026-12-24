using System.Collections.Generic;
using System.Linq;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>
/// The declaration of a custom code file's partial class: its name and base list, wherever they are laid out
/// (brace on the same line, base list on the next one). Comments are skipped, so an edit made through this
/// class leaves them, and all other text, as they are.
/// </summary>
public sealed class CustomCodeClassHeader
{
    /// <summary>A base class or interface: its name, where that is, and where the entry ends, after any constructor arguments.</summary>
    public sealed record BaseType(string Name, int Index, int End);

    private readonly string _contents;
    private readonly int _start;
    private readonly int _nameEnd;
    // After the name's type parameters and primary constructor.
    private readonly int _beforeList;

    /// <summary>The base list in file order; empty when the class declares none. It ends at a <c>#</c> directive.</summary>
    public IReadOnlyList<BaseType> Bases { get; }

    /// <summary>Whether the class has type parameters.</summary>
    public bool IsGeneric { get; }

    /// <summary>Whether a directive such as <c>#if</c> comes before the class body.</summary>
    public bool HasDirective { get; }

    /// <summary>What comes between the class name and its body, without comments.</summary>
    public string CodeAfterName { get; }

    /// <summary>The declaration on one line, from <c>partial class</c> to the end of its base list.</summary>
    public string Text => string.Join(" ",
        _contents.Substring(_start, ListEnd - _start).Split('\n').Select(line => line.Trim()));

    private int ListEnd => Bases.Count == 0 ? _beforeList : Bases[Bases.Count - 1].End;

    private CustomCodeClassHeader(string contents, int start)
    {
        _contents = contents;
        _start = start;
        bool[] isCode = CSharpCodeMask.Create(contents);

        int nameStart = contents.IndexOf("class", start, System.StringComparison.Ordinal) + "class".Length;
        while (nameStart < contents.Length && char.IsWhiteSpace(contents[nameStart]))
        {
            nameStart++;
        }
        _nameEnd = nameStart;
        while (_nameEnd < contents.Length && (char.IsLetterOrDigit(contents[_nameEnd]) || contents[_nameEnd] == '_' || contents[_nameEnd] == '@'))
        {
            _nameEnd++;
        }

        int bodyStart = _nameEnd;
        while (bodyStart < contents.Length && !(isCode[bodyStart] && (contents[bodyStart] == '{' || contents[bodyStart] == ';')))
        {
            bodyStart++;
        }
        CodeAfterName = new string(Enumerable.Range(_nameEnd, bodyStart - _nameEnd).Where(i => isCode[i]).Select(i => contents[i]).ToArray());
        HasDirective = CodeAfterName.Contains('#');

        _beforeList = _nameEnd;
        int next = NextCode(_nameEnd);
        if (next < bodyStart && contents[next] == '<')
        {
            IsGeneric = true;
            _beforeList = AfterBrackets(next);
            next = NextCode(_beforeList);
        }
        if (next < bodyStart && contents[next] == '(')
        {
            _beforeList = AfterBrackets(next);
            next = NextCode(_beforeList);
        }
        Bases = next < bodyStart && contents[next] == ':'
            ? ReadBases(contents, isCode, next + 1, bodyStart)
            : new List<BaseType>();

        int NextCode(int index)
        {
            while (index < bodyStart && (!isCode[index] || char.IsWhiteSpace(contents[index])))
            {
                index++;
            }
            return index;
        }

        int AfterBrackets(int index)
        {
            int depth = 0;
            for (; index < bodyStart; index++)
            {
                depth += isCode[index] ? DepthChange(contents[index]) : 0;
                if (depth == 0)
                {
                    return index + 1;
                }
            }
            return index;
        }
    }

    /// <summary>
    /// Reads the partial class named <paramref name="className"/> in <paramref name="contents"/>, or null when it
    /// has none. The file may declare others.
    /// </summary>
    public static CustomCodeClassHeader? Find(string contents, string className)
    {
        int start = CustomCodeNamespace.FindPartialClass(contents, className);
        return start < 0 ? null : new CustomCodeClassHeader(contents, start);
    }

    private static int DepthChange(char c) => c == '<' || c == '(' ? 1 : c == '>' || c == ')' ? -1 : 0;

    // Splits at top-level commas only, so a generic base such as IFoo<A, B> stays one entry.
    private static List<BaseType> ReadBases(string contents, bool[] isCode, int index, int end)
    {
        List<BaseType> bases = new List<BaseType>();
        int depth = 0;
        int first = -1;
        int last = -1;
        int nameEnd = -1;

        void EndEntry()
        {
            if (first >= 0)
            {
                int endOfName = nameEnd < 0 ? last + 1 : nameEnd;
                bases.Add(new BaseType(contents.Substring(first, endOfName - first), first, last + 1));
            }
            first = -1;
            nameEnd = -1;
        }

        for (int i = index; i < end; i++)
        {
            char c = contents[i];
            if (!isCode[i] || char.IsWhiteSpace(c))
            {
                continue;
            }
            if (c == '#')
            {
                break;
            }
            if (c == ',' && depth == 0)
            {
                EndEntry();
                continue;
            }
            // A constraint clause follows the list.
            if (first >= 0 && last < i - 1 && IsWhere(contents, i))
            {
                break;
            }
            if (c == '(' && depth == 0 && first >= 0)
            {
                nameEnd = last + 1;
            }
            depth += DepthChange(c);
            first = first < 0 ? i : first;
            last = i;
        }
        EndEntry();
        return bases;
    }

    private static bool IsWhere(string contents, int index) =>
        string.CompareOrdinal(contents, index, "where", 0, 5) == 0 &&
        index + 5 < contents.Length && char.IsWhiteSpace(contents[index + 5]);

    /// <summary>The file with <paramref name="nameDeclaration"/> (<c>partial class Name</c>) in place of the current one.</summary>
    public string WithNameDeclaration(string nameDeclaration) => Replace(_start, _nameEnd, nameDeclaration);

    /// <summary>The file with <paramref name="entry"/>'s name replaced.</summary>
    public string WithBaseReplaced(BaseType entry, string name) => Replace(entry.Index, entry.Index + entry.Name.Length, name);

    /// <summary>The file with <paramref name="name"/> added in front of the base list.</summary>
    public string WithBaseAdded(string name) => Bases.Count == 0
        ? _contents.Insert(_beforeList, " : " + name)
        : _contents.Insert(Bases[0].Index, name + ", ");

    /// <summary>The file without <paramref name="entry"/>, and without the colon when it was the only one.</summary>
    public string WithBaseRemoved(BaseType entry)
    {
        int position = Bases.ToList().IndexOf(entry);
        if (Bases.Count == 1)
        {
            return Replace(_beforeList, entry.End, "");
        }
        return position == 0
            ? Replace(entry.Index, Bases[1].Index, "")
            : Replace(Bases[position - 1].End, entry.End, "");
    }

    private string Replace(int start, int end, string text) =>
        _contents.Substring(0, start) + text + _contents.Substring(end);
}
