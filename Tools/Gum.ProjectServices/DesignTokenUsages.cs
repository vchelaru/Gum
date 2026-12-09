using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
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
/// Finds the rows of a project that read design tokens (#9018): the Tokens tab's Used by count, and the rows a delete
/// would leave without a value. A row reading one token several times counts once.
/// </summary>
public static class DesignTokenUsages
{
    // A token in a text value: BBCode tags are not expressions, so string literals do not apply there.
    private static readonly Regex TextToken = new Regex(@"\{[^{}:]+:[^{}]+\}", RegexOptions.Compiled);

    /// <summary>The rows that read <paramref name="reference"/>, such as <c>{Design:colors.primary}</c>.</summary>
    public static IReadOnlyList<DesignTokenUsage> Find(GumProjectSave project, string reference) =>
        FindAll(project).Where(item => item.Reference == reference).Select(item => item.Usage).ToList();

    /// <summary>How many rows read each token, keyed by reference; a token no row reads is absent.</summary>
    public static IReadOnlyDictionary<string, int> CountByReference(GumProjectSave project) =>
        FindAll(project).GroupBy(item => item.Reference).ToDictionary(group => group.Key, group => group.Count());

    private static IEnumerable<(string Reference, DesignTokenUsage Usage)> FindAll(GumProjectSave project)
    {
        foreach (ElementSave element in project.AllElements)
        {
            foreach (StateSave state in element.AllStates)
            {
                foreach ((string reference, string variable, bool isTextTag) in FindInState(state))
                {
                    yield return (reference, new DesignTokenUsage(element, state, variable, isTextTag));
                }
            }
        }
    }

    private static IEnumerable<(string Reference, string Variable, bool IsTextTag)> FindInState(StateSave state)
    {
        foreach (VariableListSave list in state.VariableLists)
        {
            if (list.GetRootName() != "VariableReferences" || list.ValueAsIList == null)
            {
                continue;
            }
            string prefix = string.IsNullOrEmpty(list.SourceObject) ? string.Empty : list.SourceObject + ".";
            foreach (object? item in list.ValueAsIList)
            {
                if (item is not string line || line.TrimStart().StartsWith("//") || line.IndexOf('=') is not (int equals and > 0))
                {
                    continue;
                }
                HashSet<string> tokens = new HashSet<string>();
                DesignTokenReferences.ReplaceTokens(line.Substring(equals + 1), (token, _) =>
                {
                    tokens.Add(token);
                    return token;
                });
                string variable = prefix + line.Substring(0, equals).Trim();
                foreach (string token in tokens)
                {
                    yield return (token, variable, false);
                }
            }
        }
        foreach (VariableSave variable in state.Variables)
        {
            if (variable.Value is not string text || text.IndexOf('{') < 0)
            {
                continue;
            }
            foreach (string token in TextToken.Matches(text).Select(match => match.Value).Distinct())
            {
                yield return (token, variable.Name, true);
            }
        }
    }
}
