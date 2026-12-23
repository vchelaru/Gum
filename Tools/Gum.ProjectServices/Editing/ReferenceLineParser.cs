using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using GumRuntime;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// One name in a line: where it is, and the element it is a member of (the containing element for <c>Front</c> in
/// <c>Front.X</c>, Front's type for <c>X</c>).
/// </summary>
/// <param name="Start">The position of the first character in the line.</param>
/// <param name="Text">The name as written.</param>
/// <param name="Owner">The element the name is looked up in, or null when the names before it lead nowhere.</param>
/// <param name="IsInstance">Whether the name is an instance (or <c>Parent</c>) something is read from, rather than a variable.</param>
public sealed record ReferenceLineName(int Start, string Text, ElementSave? Owner, bool IsInstance);

/// <summary>
/// A dotted path in a line, such as <c>Components/Card.Front.X</c>. <paramref name="ElementName"/> is the element's
/// name in it (<c>Card</c>), whose owner is that element, or null for a path without one.
/// </summary>
public sealed record ReferenceLinePath(ReferenceLineName? ElementName, IReadOnlyList<ReferenceLineName> Names)
{
    /// <summary>The variable the path reads or writes, or null for one that names only instances.</summary>
    public ReferenceLineName? Variable => Names.FirstOrDefault(item => !item.IsInstance);
}

/// <summary>The names in one <c>VariableReferences</c> line.</summary>
public sealed class ParsedReferenceLine
{
    /// <summary>The variable the line sets.</summary>
    public required ReferenceLinePath Left { get; init; }

    /// <summary>The paths the right side reads, in order. Text in quotes, function names and comments are not among them.</summary>
    public required IReadOnlyList<ReferenceLinePath> Right { get; init; }

    /// <summary>
    /// Each string in quotes that is given to or compared with a variable, with that variable's path: <c>On</c> in
    /// <c>ModeState = "On"</c> and in <c>Front.ModeState == "On"</c>. The name's owner is null.
    /// </summary>
    public required IReadOnlyList<(ReferenceLinePath Variable, ReferenceLineName Text)> Strings { get; init; }

    /// <summary>Both sides' paths.</summary>
    public IEnumerable<ReferenceLinePath> Paths => Right.Prepend(Left);
}

/// <summary>
/// Reads the names out of a <c>VariableReferences</c> line with their positions, so a rename can replace a name and leave
/// the rest of the line as typed.
/// </summary>
public interface IReferenceLineParser
{
    /// <summary>
    /// Parses <paramref name="line"/>, item of <paramref name="list"/> in a state of <paramref name="container"/>.
    /// Returns null for a line that assigns nothing, such as a comment.
    /// </summary>
    ParsedReferenceLine? Parse(ElementSave container, StateSave state, VariableListSave list, string line, IReferenceNameScope scope);
}

/// <inheritdoc/>
public class ReferenceLineParser : IReferenceLineParser
{
    private const string GlobalPrefix = "global::";

    /// <summary>What a folder slash is written as in the <c>global::</c> form, see <see cref="EvaluatedSyntax.ConvertToCSharpSyntax"/>.</summary>
    internal const char GlobalPathSlash = '\u1234';

    private static readonly string[] Subfolders =
    {
        ElementReference.ComponentSubfolder,
        ElementReference.ScreenSubfolder,
        ElementReference.StandardSubfolder
    };

    /// <inheritdoc/>
    public ParsedReferenceLine? Parse(ElementSave container, StateSave state, VariableListSave list, string line, IReferenceNameScope scope)
    {
        int equals = line.IndexOf('=');
        if (equals < 0 || line.StartsWith("//"))
        {
            return null;
        }
        return new LineReader(container, state, list, line, scope).Read(equals);
    }

    private sealed class LineReader
    {
        private readonly ElementSave _container;
        private readonly StateSave _state;
        private readonly string _line;
        private readonly IReferenceNameScope _scope;
        // The instance whose row this is; null on the element's own rows.
        private readonly InstanceSave? _rowInstance;
        private readonly ElementSave? _rowElement;
        // Element paths by the position they start at, which the parsed text shows as one identifier.
        private readonly Dictionary<int, ReferenceLineName> _elementPaths = new Dictionary<int, ReferenceLineName>();
        private readonly List<ReferenceLinePath> _right = new List<ReferenceLinePath>();
        private readonly Dictionary<SyntaxNode, ReferenceLinePath> _pathsByNode = new Dictionary<SyntaxNode, ReferenceLinePath>();
        private readonly List<(ReferenceLinePath, ReferenceLineName)> _strings = new List<(ReferenceLinePath, ReferenceLineName)>();

        public LineReader(ElementSave container, StateSave state, VariableListSave list, string line, IReferenceNameScope scope)
        {
            _container = container;
            _state = state;
            _line = line;
            _scope = scope;
            _rowElement = container;
            if (!string.IsNullOrEmpty(list.SourceObject))
            {
                _rowInstance = scope.FindInstance(container, list.SourceObject);
                _rowElement = _rowInstance == null ? null : _scope.FindType(_rowInstance);
            }
        }

        public ParsedReferenceLine Read(int equals)
        {
            ReferenceLinePath left = ReadLeft(equals);

            // Same length as the line, so a position in the syntax tree is a position in the line.
            string text = new string(' ', equals + 1) + MaskForCSharp(_line.Substring(equals + 1), equals + 1);
            ExpressionSyntax root = SyntaxFactory.ParseExpression(text);
            CollectPaths(root);
            AddStrings(left, root);
            CollectComparedStrings(root);

            return new ParsedReferenceLine { Left = left, Right = _right, Strings = _strings };
        }

        private ReferenceLinePath ReadLeft(int equals)
        {
            string left = _line.Substring(0, equals);
            int start = left.Length - left.TrimStart().Length;
            List<(int Start, string Text)> segments = new List<(int, string)>();
            foreach (string segment in left.Trim().Split('.'))
            {
                segments.Add((start, segment));
                start += segment.Length + 1;
            }

            // A stored row can name another instance of the element on its left side.
            bool startsInRow = segments.Count == 1 || (_rowElement != null && _scope.FindInstance(_rowElement, segments[0].Text) != null);
            return new ReferenceLinePath(null, startsInRow
                ? Resolve(_rowElement, _rowInstance, segments)
                : Resolve(_container, null, segments));
        }

        private List<ReferenceLineName> Resolve(ElementSave? element, InstanceSave? instance, List<(int Start, string Text)> segments)
        {
            List<ReferenceLineName> names = new List<ReferenceLineName>();
            bool isInContainer = element == _container || instance == _rowInstance;
            for (int i = 0; i < segments.Count; i++)
            {
                (int start, string text) = segments[i];
                InstanceSave? next = i < segments.Count - 1 && element != null ? _scope.FindInstance(element, text) : null;
                bool isParent = next == null && i < segments.Count - 1 && text == "Parent" && instance != null && isInContainer;
                names.Add(new ReferenceLineName(start, text, element, next != null || isParent));

                if (isParent)
                {
                    (element, instance) = FindParent(instance!);
                }
                else
                {
                    isInContainer = element == _container && i == 0;
                    instance = next;
                    element = next == null ? null : _scope.FindType(next);
                }
            }
            return names;
        }

        // Front.Parent.X reads X from the instance Front's Parent names, or from the element when it names none.
        private (ElementSave? Element, InstanceSave? Instance) FindParent(InstanceSave child)
        {
            ElementSave? element = _container;
            InstanceSave? instance = null;
            string? parent = _scope.GetParent(_state, child);
            if (!string.IsNullOrEmpty(parent))
            {
                foreach (string name in parent!.Split('.'))
                {
                    instance = element == null ? null : _scope.FindInstance(element, name);
                    element = instance == null ? null : _scope.FindType(instance);
                }
            }
            return (element, instance);
        }

        /// <summary>
        /// Overwrites what is not C# with something that is, without changing the length: a state prefix with spaces, a
        /// design token with zeros, an element path or a name such as <c>gum-logo</c> with an identifier.
        /// </summary>
        private string MaskForCSharp(string right, int offset)
        {
            string trimmed = right.TrimStart();
            if (!trimmed.StartsWith(GlobalPrefix, StringComparison.Ordinal))
            {
                string rest = DesignTokenReferences.RemoveStatePrefix(trimmed, out _);
                right = new string(' ', right.Length - rest.Length) + rest;
            }
            right = DesignTokenReferences.ReplaceTokens(right,
                (token, member) => new string('0', token.Length + (member == null ? 0 : member.Length + 1)))!;

            char[] text = right.ToCharArray();
            int index = 0;
            while (index < right.Length)
            {
                char c = right[index];
                if (c == '"' || c == '\'')
                {
                    index = SkipLiteral(right, index);
                }
                else if (c == '@' && index + 1 < right.Length && right[index + 1] != '"')
                {
                    index = MaskPath(right, text, index + 1, offset, _rowElement, _rowInstance);
                }
                else if (c == '@')
                {
                    index = SkipVerbatimLiteral(right, index);
                }
                else if (c == '/' && index + 1 < right.Length && right[index + 1] is '/' or '*')
                {
                    int end = right[index + 1] == '/' ? -1 : right.IndexOf("*/", index + 2, StringComparison.Ordinal);
                    index = end < 0 ? right.Length : end + 2;
                }
                else if (char.IsDigit(c))
                {
                    index = SkipIdentifier(right, index);
                }
                else if (IsIdentifierCharacter(c))
                {
                    index = MaskPath(right, text, index, offset, _container, null);
                }
                else
                {
                    index++;
                }
            }
            return new string(text);
        }

        private int MaskPath(string right, char[] text, int index, int offset, ElementSave? element, InstanceSave? instance)
        {
            if (TryReadElementPath(right, index, offset, out int end))
            {
                element = _elementPaths[index + offset].Owner;
                Mask(text, index, end);
                index = end;
                if (index >= right.Length || right[index] != '.')
                {
                    return index;
                }
                index++;
            }
            bool isInContainer = element == _container || instance == _rowInstance;
            bool isFirst = true;

            while (true)
            {
                end = SkipIdentifier(right, index);
                foreach (string name in element == null ? Enumerable.Empty<string>() : _scope.GetInstanceNames(element))
                {
                    int nameEnd = index + name.Length;
                    if (nameEnd > end && nameEnd < right.Length && right[nameEnd] == '.' && string.CompareOrdinal(right, index, name, 0, name.Length) == 0)
                    {
                        end = nameEnd;
                    }
                }
                if (end == index)
                {
                    return index;
                }

                string segment = right.Substring(index, end - index);
                InstanceSave? next = element == null ? null : _scope.FindInstance(element, segment);
                if (next != null && (!SyntaxFacts.IsValidIdentifier(segment) || SyntaxFacts.GetKeywordKind(segment) != SyntaxKind.None))
                {
                    Mask(text, index, end);
                }
                if (end >= right.Length || right[end] != '.')
                {
                    return end;
                }
                if (next == null && segment == "Parent" && instance != null && isInContainer)
                {
                    (element, instance) = FindParent(instance);
                }
                else
                {
                    isInContainer = isFirst && element == _container;
                    instance = next;
                    element = next == null ? null : _scope.FindType(next);
                }
                isFirst = false;
                index = end + 1;
            }
        }

        // Components/Folder/Card or global::Components.Folder<placeholder>Card, up to the dot before the member.
        private bool TryReadElementPath(string right, int index, int offset, out int end)
        {
            bool isGlobal = string.CompareOrdinal(right, index, GlobalPrefix, 0, GlobalPrefix.Length) == 0;
            int subfolderStart = isGlobal ? index + GlobalPrefix.Length : index;
            foreach (string subfolder in Subfolders)
            {
                string prefix = subfolder + (isGlobal ? "." : "/");
                if (string.CompareOrdinal(right, subfolderStart, prefix, 0, prefix.Length) != 0)
                {
                    continue;
                }
                int nameStart = subfolderStart + prefix.Length;
                end = right.IndexOf('.', nameStart);
                if (end > nameStart)
                {
                    string name = right.Substring(nameStart, end - nameStart);
                    ElementSave? element = _scope.FindElement(subfolder, name.Replace(GlobalPathSlash, '/'));
                    if (element == null)
                    {
                        // Not an element, so the text up to the dot can be more than a name.
                        end = nameStart;
                        while (end < right.Length && (IsIdentifierCharacter(right[end]) || right[end] == '/'))
                        {
                            end++;
                        }
                    }
                    _elementPaths[index + offset] = new ReferenceLineName(nameStart + offset, right.Substring(nameStart, end - nameStart), element, false);
                    return true;
                }
            }
            end = index;
            return false;
        }

        private void CollectPaths(SyntaxNode node)
        {
            List<SimpleNameSyntax> names = new List<SimpleNameSyntax>();
            if (TryFlatten(node, names))
            {
                AddPath(node, names);
                return;
            }
            foreach (SyntaxNode child in node.ChildNodes())
            {
                bool isCallee = node is InvocationExpressionSyntax invocation && child == invocation.Expression;
                bool isMemberName = node is MemberAccessExpressionSyntax access && child == access.Name;
                if (!isCallee && !isMemberName)
                {
                    CollectPaths(child);
                }
            }
        }

        private static bool TryFlatten(SyntaxNode node, List<SimpleNameSyntax> names)
        {
            if (node is IdentifierNameSyntax identifier)
            {
                names.Add(identifier);
                return !identifier.IsMissing;
            }
            if (node is MemberAccessExpressionSyntax access && TryFlatten(access.Expression, names))
            {
                names.Add(access.Name);
                return true;
            }
            return false;
        }

        private void AddPath(SyntaxNode node, List<SimpleNameSyntax> names)
        {
            _elementPaths.TryGetValue(names[0].SpanStart, out ReferenceLineName? elementName);
            bool startsAtOwner = names[0].Identifier.Text.StartsWith("@", StringComparison.Ordinal);

            List<(int Start, string Text)> segments = new List<(int, string)>();
            foreach (SimpleNameSyntax name in names.Skip(elementName == null ? 0 : 1).Where(item => !item.IsMissing))
            {
                int start = name.SpanStart + (name.Identifier.Text.StartsWith("@", StringComparison.Ordinal) ? 1 : 0);
                segments.Add((start, _line.Substring(start, name.Span.End - start)));
            }

            ReferenceLinePath path = new ReferenceLinePath(elementName, elementName != null ? Resolve(elementName.Owner, null, segments)
                : startsAtOwner ? Resolve(_rowElement, _rowInstance, segments)
                : Resolve(_container, null, segments));
            _right.Add(path);
            _pathsByNode[node] = path;
        }

        private void CollectComparedStrings(ExpressionSyntax root)
        {
            foreach (BinaryExpressionSyntax comparison in root.DescendantNodesAndSelf().OfType<BinaryExpressionSyntax>()
                .Where(item => item.IsKind(SyntaxKind.EqualsExpression) || item.IsKind(SyntaxKind.NotEqualsExpression)))
            {
                if (_pathsByNode.TryGetValue(WithoutParentheses(comparison.Left), out ReferenceLinePath? left))
                {
                    AddStrings(left, comparison.Right);
                }
                if (_pathsByNode.TryGetValue(WithoutParentheses(comparison.Right), out ReferenceLinePath? right))
                {
                    AddStrings(right, comparison.Left);
                }
            }
        }

        // The strings the expression can give: itself, or either result of a condition.
        private void AddStrings(ReferenceLinePath variable, ExpressionSyntax expression)
        {
            expression = WithoutParentheses(expression);
            if (expression is ConditionalExpressionSyntax conditional)
            {
                AddStrings(variable, conditional.WhenTrue);
                AddStrings(variable, conditional.WhenFalse);
            }
            else if (expression.IsKind(SyntaxKind.StringLiteralExpression) && expression.Span.End <= _line.Length)
            {
                string written = _line.Substring(expression.SpanStart, expression.Span.Length);
                int quote = written.IndexOf('"');
                if (written.Length - quote >= 2 && written[written.Length - 1] == '"')
                {
                    _strings.Add((variable, new ReferenceLineName(expression.SpanStart + quote + 1,
                        written.Substring(quote + 1, written.Length - quote - 2), null, false)));
                }
            }
        }

        private static ExpressionSyntax WithoutParentheses(ExpressionSyntax expression)
        {
            while (expression is ParenthesizedExpressionSyntax parenthesized)
            {
                expression = parenthesized.Expression;
            }
            return expression;
        }

        private static void Mask(char[] text, int start, int end)
        {
            for (int i = start; i < end; i++)
            {
                text[i] = '_';
            }
        }

        private static int SkipLiteral(string text, int index)
        {
            char quote = text[index];
            index++;
            while (index < text.Length && text[index] != quote)
            {
                index += text[index] == '\\' ? 2 : 1;
            }
            return Math.Min(index + 1, text.Length);
        }

        private static int SkipVerbatimLiteral(string text, int index)
        {
            index += 2;
            while (index < text.Length && (text[index] != '"' || (index + 1 < text.Length && text[index + 1] == '"')))
            {
                index += text[index] == '"' ? 2 : 1;
            }
            return Math.Min(index + 1, text.Length);
        }

        private static int SkipIdentifier(string text, int index)
        {
            while (index < text.Length && IsIdentifierCharacter(text[index]))
            {
                index++;
            }
            return index;
        }

        private static bool IsIdentifierCharacter(char c) => char.IsLetterOrDigit(c) || c == '_';
    }
}
