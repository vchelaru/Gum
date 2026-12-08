using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using GumRuntime;

namespace Gum.ProjectServices;

/// <summary>
/// Re-applies the <c>VariableReferences</c> rows of every state that reads a design token, so the baked values follow
/// the token files (#8975). The tool runs it on project load and when a listed token file changes.
/// </summary>
public static class DesignTokenReapplier
{
    /// <summary>
    /// Re-applies every element holding a token row (<see cref="Reapply(ElementSave)"/>) and returns those whose saved
    /// values changed.
    /// </summary>
    public static IReadOnlyList<ElementSave> Reapply(GumProjectSave project) =>
        FindElementsWithTokenRows(project).Where(Reapply).ToList();

    /// <summary>The elements with a state holding a token row, the only ones a token file change can alter.</summary>
    public static IReadOnlyList<ElementSave> FindElementsWithTokenRows(GumProjectSave project) =>
        project.AllElements.Where(element => element.AllStates.Any(HasTokenRow)).ToList();

    /// <summary>
    /// Applies every row of each state of <paramref name="element"/> holding a token row (so rows reading a token row's
    /// result follow). Returns whether a saved value changed.
    /// </summary>
    public static bool Reapply(ElementSave element)
    {
        bool changed = false;
        foreach (StateSave state in element.AllStates)
        {
            if (!HasTokenRow(state))
            {
                continue;
            }
            List<(VariableSave Variable, object? Value)> before = state.Variables.Select(variable => (variable, variable.Value)).ToList();
            element.ApplyVariableReferences(state, notifyChanges: false);
            changed |= state.Variables.Count != before.Count
                || before.Any(item => !Equals(item.Value, item.Variable.Value) || !state.Variables.Contains(item.Variable));
        }
        return changed;
    }

    private static bool HasTokenRow(StateSave state)
    {
        foreach (VariableListSave list in state.VariableLists)
        {
            if (list.GetRootName() != "VariableReferences" || list.ValueAsIList == null)
            {
                continue;
            }
            foreach (object? item in list.ValueAsIList)
            {
                if (item is string line && !line.StartsWith("//") && line.IndexOf('=') is int equals and > 0
                    && DesignTokenReferences.IsTokenReference(line.Substring(equals + 1)))
                {
                    return true;
                }
            }
        }
        return false;
    }
}
