using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The reference rows that read a layout result (<c>AbsoluteWidth</c>, <c>Box.AbsoluteRight</c>). What they write can move
/// what they read, so one evaluation is not enough to store what the finished layout gives.
/// </summary>
public static class LayoutReferences
{
    /// <summary>Whether <paramref name="state"/> has such a row, an inherited one included for a Default state.</summary>
    public static bool HasAny(ElementSave element, StateSave state)
    {
        // Only the graph of the default state is cached.
        VariableReferenceGraph graph = state == element.DefaultState
            ? VariableReferenceGraph.GetFor(element)
            : VariableReferenceGraph.GetForState(element, state);
        return graph.OrderedRows.Any(row => row.ReadsLiveLayout);
    }

    /// <summary>
    /// Evaluates the rows that read the layout, and the rows that read their results, and puts what they give on the
    /// displayed tree, until nothing changes. Rows that feed each other through the layout never get there: they keep the
    /// values they had.
    /// </summary>
    /// <param name="element">The displayed element.</param>
    /// <param name="state">The displayed state, whose stored values are brought up to date.</param>
    /// <param name="getLiveRoot">The element's displayed tree, which already shows the edit. A plugin can rebuild it meanwhile.</param>
    /// <param name="isFullCommit">False for a step of a drag.</param>
    /// <returns>The names of the stored values that changed.</returns>
    public static IReadOnlyCollection<string> Settle(ElementSave element, StateSave state, Func<GraphicalUiElement?> getLiveRoot,
        bool isFullCommit)
    {
        List<ReferenceRow> rows = new List<ReferenceRow>();
        VariableReferenceGraph.GetForApply(element, state).FindAffectedRows(Array.Empty<string>(), rows);
        Dictionary<string, VariableSave?> before = new Dictionary<string, VariableSave?>();
        foreach (ReferenceRow row in rows)
        {
            before[row.WrittenName] = state.GetVariableSave(row.WrittenName)?.Clone();
        }

        VariableReferenceCascade cascade = new VariableReferenceCascade();
        Dictionary<string, object?> shown = new Dictionary<string, object?>();
        GraphicalUiElement? shownRoot = null;
        // Without a loop each pass settles at least one more row; the last one finds nothing to do.
        for (int pass = 0; pass <= rows.Count + 1; pass++)
        {
            if (getLiveRoot() is not { } root)
            {
                break;
            }
            if (root != shownRoot)
            {
                shownRoot = root;
                shown.Clear();
            }
            if (!Show(element, state, rows, root, shown))
            {
                return before.Where(pair => !VariableReferenceCascade.IsSameValue(pair.Value?.Value, state.GetValue(pair.Key)))
                    .Select(pair => pair.Key).ToList();
            }
            cascade.ApplyRows(element, state, rows, root, isFullCommit);
        }

        foreach ((string name, VariableSave? variable) in before)
        {
            state.Variables.RemoveAll(item => item.Name == name);
            if (variable != null)
            {
                state.Variables.Add(variable);
            }
        }
        if (getLiveRoot() is { } lastRoot)
        {
            Show(element, state, rows, lastRoot, new Dictionary<string, object?>());
        }
        return Array.Empty<string>();
    }

    // Puts the rows' stored values that are not in shown yet on the tree. False when there is none.
    private static bool Show(ElementSave element, StateSave state, List<ReferenceRow> rows, GraphicalUiElement root,
        Dictionary<string, object?> shown)
    {
        bool didShow = false;
        foreach (ReferenceRow row in rows)
        {
            object? value = state.GetValueRecursive(row.WrittenName);
            if (value == null || (shown.TryGetValue(row.WrittenName, out object? last) && VariableReferenceCascade.IsSameValue(last, value)))
            {
                continue;
            }
            shown[row.WrittenName] = value;
            didShow = true;
            // A line of a category state applied on top of the Default state sets it instead.
            if (state == element.DefaultState && root.IsWrittenByPickedState(row.SourceObject, row.Left))
            {
                continue;
            }
            GraphicalUiElement? owner = string.IsNullOrEmpty(row.SourceObject) ? root : root.GetGraphicalUiElementByName(row.SourceObject!);
            owner?.SetProperty(row.Left, value);
        }
        return didShow;
    }
}
