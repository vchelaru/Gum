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
    /// <summary>A base class or interface and where it is in the file.</summary>
    public sealed record BaseType(string Name, int Index);

    private readonly string _contents;
    private readonly int _start;
    private readonly int _nameEnd;
    private readonly int _listEnd;

    /// <summary>The base list in file order; empty when the class declares none.</summary>
    public IReadOnlyList<BaseType> Bases { get; }

    /// <summary>The declaration on one line, from <c>partial class</c> to the end of its base list.</summary>
    public string Text => string.Join(" ",
        _contents.Substring(_start, _listEnd - _start).Split('\n').Select(line => line.Trim()));

    private CustomCodeClassHeader(string contents, int start, int nameEnd, List<BaseType> bases)
    {
        _contents = contents;
        _start = start;
        _nameEnd = nameEnd;
        Bases = bases;
        _listEnd = bases.Count == 0 ? nameEnd : EndOf(bases[bases.Count - 1]);
    }

    /// <summary>Reads the first partial class in <paramref name="contents"/>, or null when it has none.</summary>
    public static CustomCodeClassHeader? Find(string contents)
    {
        int start = CustomCodeNamespace.FindPartialClass(contents);
        if (start < 0)
        {
            return null;
        }

        bool[] isCode = CSharpCodeMask.Create(contents);
        int nameStart = contents.IndexOf("class", start, System.StringComparison.Ordinal) + "class".Length;
        while (nameStart < contents.Length && char.IsWhiteSpace(contents[nameStart]))
        {
            nameStart++;
        }
        int nameEnd = nameStart;
        while (nameEnd < contents.Length && (char.IsLetterOrDigit(contents[nameEnd]) || contents[nameEnd] == '_' || contents[nameEnd] == '@'))
        {
            nameEnd++;
        }

        int colon = nameEnd;
        while (colon < contents.Length && (!isCode[colon] || char.IsWhiteSpace(contents[colon])))
        {
            colon++;
        }
        List<BaseType> bases = colon < contents.Length && contents[colon] == ':'
            ? ReadBases(contents, isCode, colon + 1)
            : new List<BaseType>();
        return new CustomCodeClassHeader(contents, start, nameEnd, bases);
    }

    // Splits at top-level commas only, so a generic base such as IFoo<A, B> stays one entry.
    private static List<BaseType> ReadBases(string contents, bool[] isCode, int index)
    {
        List<BaseType> bases = new List<BaseType>();
        int depth = 0;
        int first = -1;
        int last = -1;

        void EndEntry()
        {
            if (first >= 0)
            {
                bases.Add(new BaseType(contents.Substring(first, last - first + 1), first));
            }
            first = -1;
        }

        for (int i = index; i < contents.Length; i++)
        {
            char c = contents[i];
            if (!isCode[i] || char.IsWhiteSpace(c))
            {
                continue;
            }
            if (c == '{' || c == ';' || c == '#')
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
            depth += c == '<' || c == '(' ? 1 : c == '>' || c == ')' ? -1 : 0;
            first = first < 0 ? i : first;
            last = i;
        }
        EndEntry();
        return bases;
    }

    private static bool IsWhere(string contents, int index) =>
        string.CompareOrdinal(contents, index, "where", 0, 5) == 0 &&
        index + 5 < contents.Length && char.IsWhiteSpace(contents[index + 5]);

    private static int EndOf(BaseType entry) => entry.Index + entry.Name.Length;

    /// <summary>The file with <paramref name="nameDeclaration"/> (<c>partial class Name</c>) in place of the current one.</summary>
    public string WithNameDeclaration(string nameDeclaration) => Replace(_start, _nameEnd, nameDeclaration);

    /// <summary>The file with <paramref name="entry"/>'s name replaced.</summary>
    public string WithBaseReplaced(BaseType entry, string name) => Replace(entry.Index, EndOf(entry), name);

    /// <summary>The file with <paramref name="name"/> added in front of the base list.</summary>
    public string WithBaseAdded(string name) => Bases.Count == 0
        ? _contents.Insert(_nameEnd, " : " + name)
        : _contents.Insert(Bases[0].Index, name + ", ");

    /// <summary>The file without <paramref name="entry"/>, and without the colon when it was the only one.</summary>
    public string WithBaseRemoved(BaseType entry)
    {
        int position = Bases.ToList().IndexOf(entry);
        if (Bases.Count == 1)
        {
            return Replace(_nameEnd, EndOf(entry), "");
        }
        return position == 0
            ? Replace(entry.Index, Bases[1].Index, "")
            : Replace(EndOf(Bases[position - 1]), EndOf(entry), "");
    }

    private string Replace(int start, int end, string text) =>
        _contents.Substring(0, start) + text + _contents.Substring(end);
}
