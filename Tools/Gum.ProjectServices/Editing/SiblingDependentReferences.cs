using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The references that read <c>Index</c>, an instance's position among its siblings: typed rows and behavior lines
/// (a tab's <c>SelectedIndex == @Index</c>). They go stale when an instance is added, removed, reordered or given
/// another parent. The tool and <c>gumcli edit</c> both re-apply them through here.
/// </summary>
public static class SiblingDependentReferences
{
    private static readonly Regex IndexName = new Regex(@"\bIndex\b");

    /// <summary>Whether <paramref name="element"/> has a row or a behavior line that reads <c>Index</c>.</summary>
    public static bool Any(ElementSave element) =>
        FindStatesWithRow(element, IndexName).Any() || BehaviorToolOnlyReferencesApplier.AnyInstanceLineMatches(element, IndexName);

    /// <summary>The states of <paramref name="element"/> with a <c>VariableReferences</c> row that matches <paramref name="rowPattern"/>.</summary>
    public static IEnumerable<StateSave> FindStatesWithRow(ElementSave element, Regex rowPattern) =>
        element.AllStates.Where(state => state.VariableLists.Any(list =>
            list.GetRootName() == "VariableReferences" && list.ValueAsIList.OfType<string>().Any(row => rowPattern.IsMatch(row))));

    /// <summary>
    /// Re-applies the rows that read <c>Index</c>, then the behaviors of the instances those rows reached and of the
    /// instances with a line that reads <c>Index</c>. Every other instance keeps its saved values.
    /// </summary>
    /// <param name="element">The element whose instances changed places.</param>
    /// <param name="liveRoot">The element's displayed tree, or null to read the saved data.</param>
    /// <param name="includeInstance">Limits which instances' <c>Index</c> lines derive again; null for all.</param>
    public static void Apply(ElementSave element, GraphicalUiElement? liveRoot, Func<InstanceSave, bool>? includeInstance = null)
    {
        StateSave? defaultState = element.DefaultState;
        Dictionary<string, object?> valuesBefore = defaultState == null
            ? new Dictionary<string, object?>()
            : VariableReferenceCascade.SnapshotValues(defaultState);
        foreach (StateSave state in FindStatesWithRow(element, IndexName).ToList())
        {
            ElementSaveExtensions.ApplyVariableReferences(element, state, liveRoot);
        }

        if (defaultState != null)
        {
            HashSet<string> changedNames = new VariableReferenceCascade().GetChangedNames(defaultState, valuesBefore, Enumerable.Empty<string>());
            BehaviorToolOnlyReferencesApplier.ApplyAffectedBy(element, defaultState, changedNames);
            BehaviorToolOnlyReferencesApplier.ApplyToInstancesWithLineMatching(element, defaultState, IndexName, includeInstance);
        }
    }

    /// <summary>
    /// Each instance's parent and position among the children of that parent, to compare before and after an edit.
    /// Empty when nothing in <paramref name="element"/> reads <c>Index</c>.
    /// </summary>
    public static Dictionary<InstanceSave, (string Parent, int Index)> GetPlaces(ElementSave element)
    {
        Dictionary<InstanceSave, (string Parent, int Index)> places = new Dictionary<InstanceSave, (string Parent, int Index)>();
        if (element.DefaultState == null || !Any(element))
        {
            return places;
        }

        Dictionary<string, int> childCounts = new Dictionary<string, int>();
        foreach (InstanceSave instance in element.Instances)
        {
            // A slot path (TabControl1.TabStripInstance) counts as the instance it starts with, and a parent that
            // is not an instance counts as none, the way Index does.
            string parent = (element.DefaultState.GetValueRecursive($"{instance.Name}.Parent") as string ?? "").Split('.')[0];
            if (element.GetInstance(parent) == null)
            {
                parent = "";
            }
            childCounts.TryGetValue(parent, out int index);
            places[instance] = (parent, index);
            childCounts[parent] = index + 1;
        }
        return places;
    }
}
