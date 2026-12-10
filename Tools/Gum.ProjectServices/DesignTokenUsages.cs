using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using AmberIndex;
using GumRuntime;

namespace Gum.ProjectServices;

/// <summary>A row of an element that reads a design token: a <c>VariableReferences</c> line, or a BBCode tag in a text value.</summary>
/// <param name="Element">The element holding the row.</param>
/// <param name="State">The state holding the row.</param>
/// <param name="Variable">The variable the row sets, such as <c>Background.FillColor</c>.</param>
/// <param name="IsTextTag">Whether the token is in a BBCode tag of a text value (<c>[Color={Design:colors.primary}]</c>).</param>
public record DesignTokenUsage(ElementSave Element, StateSave State, string Variable, bool IsTextTag)
{
    /// <summary>The row as the Tokens tab lists it, such as <c>Components/Card · Background.FillColor (Highlighted)</c>.</summary>
    public string Describe()
    {
        string folder = Element switch
        {
            ScreenSave => "Screens",
            ComponentSave => "Components",
            _ => "Standards",
        };
        string text = $"{folder}/{Element.Name} · {Variable}";
        if (State != Element.DefaultState)
        {
            text += $" ({State.Name})";
        }
        return IsTextTag ? text + " (BBCode tag)" : text;
    }
}

/// <summary>
/// One row a token rename or move rewrites: a <c>VariableReferences</c> line (<paramref name="ListName"/> and
/// <paramref name="Index"/>) or a text value with BBCode tags (<paramref name="VariableName"/>). The row is found again by
/// name when applied, so it survives an element undo that replaced the element's objects.
/// </summary>
public record DesignTokenRowRewrite(string ElementName, string ElementFolder, string? CategoryName, string StateName,
    string? ListName, int Index, string? VariableName, string Before, string After);

/// <summary>
/// Finds the rows of a project that read design tokens (#9018): the Tokens tab's Used by count, and the rows a delete
/// would leave without a value. A row reading one token several times counts once.
/// </summary>
public static class DesignTokenUsages
{
    // A token in a text value: BBCode tags are not expressions, so string literals do not apply there.
    private static readonly Regex TextToken = new Regex(@"\{[^{}:]+:[^{}]+\}", RegexOptions.Compiled);

    /// <summary>The rows that read <paramref name="reference"/>, such as <c>{Design:colors.primary}</c>.</summary>
    public static IReadOnlyList<DesignTokenUsage> Find(GumProjectSave project, string reference) =>
        FindAll(project).Where(item => item.Reference == Canonical(reference)).Select(item => item.Usage).ToList();

    /// <summary>
    /// The <c>VariableReferences</c> rows reading <paramref name="reference"/> whose right side gives no value now, such as
    /// <c>{Design:colors.primary}.Missing</c>. A rename or move is refused while one exists (#9018 decision 3).
    /// </summary>
    public static IReadOnlyList<DesignTokenUsage> FindUnresolved(GumProjectSave project, string reference)
    {
        string canonical = Canonical(reference);
        List<DesignTokenUsage> unresolved = new List<DesignTokenUsage>();
        foreach (Row row in AllRows(project).Where(row => !row.IsTextTag))
        {
            string rightSide = row.Text.Substring(row.EqualsAt + 1);
            bool reads = false;
            DesignTokenReferences.ReplaceTokens(rightSide, (token, _) =>
            {
                reads |= Canonical(token) == canonical;
                return token;
            });
            if (reads && !DesignTokenResolution.Resolve(project, rightSide, out _, out _))
            {
                string prefix = string.IsNullOrEmpty(row.List!.SourceObject) ? string.Empty : row.List.SourceObject + ".";
                unresolved.Add(new DesignTokenUsage(row.Element, row.State, prefix + row.Text.Substring(0, row.EqualsAt).Trim(), false));
            }
        }
        return unresolved;
    }

    /// <summary>How many rows read each token, keyed by reference; a token no row reads is absent.</summary>
    public static IReadOnlyDictionary<string, int> CountByReference(GumProjectSave project) =>
        FindAll(project).GroupBy(item => item.Reference).ToDictionary(group => group.Key, group => group.Count());

    /// <summary>
    /// The rows a rename or move of <paramref name="oldReference"/> to <paramref name="newReference"/> rewrites, in every
    /// element and state, without changing anything. A member after the token (<c>.Red</c>) stays.
    /// </summary>
    public static IReadOnlyList<DesignTokenRowRewrite> PlanRewrite(GumProjectSave project, string oldReference, string newReference)
    {
        List<DesignTokenRowRewrite> rewrites = new List<DesignTokenRowRewrite>();
        foreach (Row row in AllRows(project))
        {
            string after = Rewrite(row, oldReference, newReference);
            if (after != row.Text)
            {
                rewrites.Add(new DesignTokenRowRewrite(row.Element.Name, Folder(row.Element), CategoryOf(row.Element, row.State),
                    row.State.Name, row.List?.Name, row.Index, row.Variable?.Name, row.Text, after));
            }
        }
        return rewrites;
    }

    /// <summary>
    /// Writes <paramref name="newReference"/> over <paramref name="oldReference"/> in every row of <paramref name="element"/>,
    /// for an undo snapshot of it, whose States and Categories may be null.
    /// </summary>
    public static void RewriteInElement(ElementSave element, string oldReference, string newReference)
    {
        foreach (Row row in ElementRows(element).ToList())
        {
            string after = Rewrite(row, oldReference, newReference);
            if (after == row.Text)
            {
                continue;
            }
            if (row.List != null)
            {
                row.List.ValueAsIList![row.Index] = after;
            }
            else
            {
                row.Variable!.Value = after;
            }
        }
    }

    // A reference as AmberIndex reads it, so one written with spaces (`{ Design: colors.primary }`) matches its plain form.
    private static string Canonical(string token) =>
        TokenReference.TryParse(token, out TokenReference? reference) && reference != null && reference.Property == null
            ? "{" + reference.Alias + ":" + reference.Path + "}"
            : token;

    private static string Rewrite(Row row, string oldReference, string newReference) => row.IsTextTag
        ? TextToken.Replace(row.Text, match => Canonical(match.Value) == Canonical(oldReference) ? newReference : match.Value)
        : row.Text.Substring(0, row.EqualsAt + 1) + DesignTokenReferences.ReplaceTokens(row.Text.Substring(row.EqualsAt + 1),
            (token, member) => (Canonical(token) == Canonical(oldReference) ? newReference : token) + (member == null ? string.Empty : "." + member));

    /// <inheritdoc cref="ApplyRewrites(GumProjectSave, IReadOnlyList{DesignTokenRowRewrite}, bool, out int)"/>
    public static IReadOnlyList<ElementSave> ApplyRewrites(GumProjectSave project, IReadOnlyList<DesignTokenRowRewrite> rewrites, bool forward) =>
        ApplyRewrites(project, rewrites, forward, out _);

    /// <summary>
    /// Writes each rewrite's new text (<paramref name="forward"/>) or puts its old text back, and returns the elements that
    /// changed. A row that no longer holds the text the step expects (edited since, or gone) is left, and counted in
    /// <paramref name="skipped"/>.
    /// </summary>
    public static IReadOnlyList<ElementSave> ApplyRewrites(GumProjectSave project, IReadOnlyList<DesignTokenRowRewrite> rewrites, bool forward, out int skipped)
    {
        skipped = 0;
        List<ElementSave> changed = new List<ElementSave>();
        foreach (DesignTokenRowRewrite rewrite in rewrites)
        {
            string expected = forward ? rewrite.Before : rewrite.After;
            string replacement = forward ? rewrite.After : rewrite.Before;
            ElementSave? element = project.AllElements.FirstOrDefault(item => item.Name == rewrite.ElementName && Folder(item) == rewrite.ElementFolder);
            StateSave? state = element?.AllStates.FirstOrDefault(item => item.Name == rewrite.StateName && CategoryOf(element, item) == rewrite.CategoryName);
            bool applied = false;
            if (state != null && rewrite.ListName != null)
            {
                if (state.VariableLists.FirstOrDefault(list => list.Name == rewrite.ListName)?.ValueAsIList is { } lines
                    && rewrite.Index < lines.Count && lines[rewrite.Index] as string == expected)
                {
                    lines[rewrite.Index] = replacement;
                    applied = true;
                }
            }
            else if (state?.Variables.FirstOrDefault(variable => variable.Name == rewrite.VariableName) is { } variable
                && variable.Value as string == expected)
            {
                variable.Value = replacement;
                applied = true;
            }
            if (!applied)
            {
                skipped++;
            }
            else if (!changed.Contains(element!))
            {
                changed.Add(element!);
            }
        }
        return changed;
    }

    /// <summary>The folder an element is listed under: Screens, Components or Standards.</summary>
    public static string Folder(ElementSave element) => element switch
    {
        ScreenSave => "Screens",
        ComponentSave => "Components",
        _ => "Standards",
    };

    private static string? CategoryOf(ElementSave element, StateSave state) =>
        element.Categories.FirstOrDefault(category => category.States.Contains(state))?.Name;

    // A row that can read tokens: a VariableReferences line (List, Index, EqualsAt at its '=') or a text value (Variable).
    private sealed record Row(ElementSave Element, StateSave State, VariableListSave? List, int Index, VariableSave? Variable,
        string Text, int EqualsAt, bool IsTextTag);

    private static IEnumerable<Row> AllRows(GumProjectSave project) => project.AllElements.SelectMany(ElementRows);

    private static IEnumerable<Row> ElementRows(ElementSave element)
    {
        IEnumerable<StateSave> states = (element.States ?? new List<StateSave>())
            .Concat((element.Categories ?? new List<StateSaveCategory>()).SelectMany(category => category.States ?? new List<StateSave>()));
        foreach (StateSave state in states)
        {
            foreach (VariableListSave list in state.VariableLists)
            {
                if (list.GetRootName() != "VariableReferences" || list.ValueAsIList == null)
                {
                    continue;
                }
                for (int i = 0; i < list.ValueAsIList.Count; i++)
                {
                    if (list.ValueAsIList[i] is string line && !line.TrimStart().StartsWith("//") && line.IndexOf('=') is int equals and > 0)
                    {
                        yield return new Row(element, state, list, i, null, line, equals, false);
                    }
                }
            }
            foreach (VariableSave variable in state.Variables)
            {
                if (variable.Value is string text && text.IndexOf('{') >= 0)
                {
                    yield return new Row(element, state, null, 0, variable, text, -1, true);
                }
            }
        }
    }

    private static IEnumerable<(string Reference, DesignTokenUsage Usage)> FindAll(GumProjectSave project)
    {
        foreach (Row row in AllRows(project))
        {
            if (row.IsTextTag)
            {
                foreach (string token in TextToken.Matches(row.Text).Select(match => Canonical(match.Value)).Distinct())
                {
                    yield return (token, new DesignTokenUsage(row.Element, row.State, row.Variable!.Name, true));
                }
                continue;
            }
            HashSet<string> tokens = new HashSet<string>();
            DesignTokenReferences.ReplaceTokens(row.Text.Substring(row.EqualsAt + 1), (token, _) =>
            {
                tokens.Add(Canonical(token));
                return token;
            });
            string prefix = string.IsNullOrEmpty(row.List!.SourceObject) ? string.Empty : row.List.SourceObject + ".";
            string variable = prefix + row.Text.Substring(0, row.EqualsAt).Trim();
            foreach (string token in tokens)
            {
                yield return (token, new DesignTokenUsage(row.Element, row.State, variable, false));
            }
        }
    }
}
