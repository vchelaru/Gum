using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The <c>VariableReferences</c> rows an element inherits, read with the element's own values. The element stores a
/// row's result only when it differs from the value it inherits (#9608).
/// </summary>
internal sealed class InheritedReferenceRows
{
    /// <summary>
    /// What a row gives <see cref="Row"/>'s variable in the element. <see cref="IsInherited"/> is false for the element's own row.
    /// </summary>
    internal readonly record struct Result(ReferenceRow Row, object Value, bool IsInherited);

    /// <summary>
    /// The rows in effect on the Default state of <paramref name="element"/>, its own and the inherited ones, in dependency
    /// order. A row closer to the element hides one of a base that writes the same variable. Empty when it inherits none,
    /// or stores nothing they read or write, so that each gives the value the element inherits.
    /// </summary>
    public IReadOnlyList<ReferenceRow> GetRowsInEffect(ElementSave element)
    {
        if (element.DefaultState is not { } state)
        {
            return Array.Empty<ReferenceRow>();
        }
        // Loops through other elements are left out here too.
        VariableReferenceGraph graph = VariableReferenceGraph.GetForApply(element, state);
        if (!graph.HasInheritedRows)
        {
            return Array.Empty<ReferenceRow>();
        }

        // A standard element's rows are styling, which only an explicit call re-applies. A row that sets Name or BaseType
        // would change the element itself.
        List<ReferenceRow> rows = graph.LoadOrderRows
            .Where(row => row.IsLiveEvaluable && row.DeclaredIn is not StandardElementSave)
            .ToList();
        // The graph numbers the rows of a closer element higher.
        Dictionary<string, ElementSave?> closestWriter = rows.GroupBy(row => row.WrittenName)
            .ToDictionary(group => group.Key, group => group.OrderByDescending(row => row.AuthoredIndex).First().DeclaredIn);
        rows.RemoveAll(row => row.DeclaredIn != closestWriter[row.WrittenName]);

        List<ReferenceRow> inherited = rows.Where(row => IsInherited(element, row)).ToList();
        return inherited.Count == 0 || !StoresAnythingFor(state, inherited) ? Array.Empty<ReferenceRow>() : rows;
    }

    /// <summary>Whether <paramref name="row"/> of <paramref name="element"/> is declared in one of its bases.</summary>
    public static bool IsInherited(ElementSave element, ReferenceRow row) => row.DeclaredIn != element;

    /// <summary>The <c>VariableReferences</c> lists in the Default states of the components <paramref name="element"/> inherits from.</summary>
    public static IEnumerable<VariableListSave> GetBaseRowLists(ElementSave element) =>
        string.IsNullOrEmpty(element.BaseType)
            ? Enumerable.Empty<VariableListSave>()
            : ObjectFinder.Self.GetBaseElements(element)
                .Where(baseElement => baseElement is not StandardElementSave)
                .SelectMany(baseElement => baseElement.DefaultState?.VariableLists ?? Enumerable.Empty<VariableListSave>())
                .Where(list => list.GetRootName() == "VariableReferences");

    /// <summary>What each of <paramref name="rows"/> gives in <paramref name="element"/>, without storing it. A row with no value is left out.</summary>
    public List<Result> Evaluate(ElementSave element, IEnumerable<ReferenceRow> rows, GraphicalUiElement? liveRoot)
    {
        StateSave state = element.DefaultState!;
        List<ReferenceRow> toEvaluate = rows.ToList();
        HashSet<string> written = toEvaluate.Select(row => row.WrittenName).ToHashSet();
        // A row reads the results of the rows before it, so they are written to a copy.
        StateSave copy = new StateSave { Name = state.Name, ParentContainer = element };
        copy.Variables.AddRange(state.Variables.Select(variable => written.Contains(variable.Name) ? variable.Clone() : variable));
        copy.VariableLists.AddRange(state.VariableLists);

        List<Result> results = new List<Result>();
        foreach (ReferenceRow row in toEvaluate)
        {
            object? value = ElementSaveExtensions.ApplyVariableReferencesOnSpecificOwner(row.Instance, row.Line, copy, liveRoot).NewValue;
            if (value != null)
            {
                results.Add(new Result(row, value, IsInherited(element, row)));
            }
        }
        return results;
    }

    /// <summary>
    /// Stores what <paramref name="rows"/> give in the Default state of <paramref name="element"/>. An inherited row's
    /// result that the element inherits anyway is removed instead.
    /// </summary>
    /// <param name="element">The inheriting element.</param>
    /// <param name="rows">Rows from <see cref="GetRowsInEffect"/>.</param>
    /// <param name="liveRoot">The element's displayed tree, or null.</param>
    /// <param name="isFullCommit">Passed on to <see cref="ElementSaveExtensions.VariableChangedThroughReference"/>.</param>
    /// <param name="beforeChange">Gets the element before its first change, when there is one.</param>
    /// <returns>The names whose stored value changed.</returns>
    public IReadOnlyCollection<string> Apply(ElementSave element, IEnumerable<ReferenceRow> rows, GraphicalUiElement? liveRoot,
        bool isFullCommit = true, Action<IReadOnlyCollection<ElementSave>>? beforeChange = null)
    {
        StateSave state = element.DefaultState!;
        List<string> changed = new List<string>();
        foreach (Result result in Evaluate(element, rows, liveRoot))
        {
            string name = result.Row.WrittenName;
            object? stored = state.GetValue(name);
            bool drops = result.IsInherited && Inherits(state, name, result.Value);
            if (drops ? stored == null : ElementSaveExtensions.ValueEquality(stored, result.Value))
            {
                continue;
            }

            if (changed.Count == 0)
            {
                beforeChange?.Invoke(new[] { element });
            }
            changed.Add(name);
            if (drops)
            {
                BehaviorToolOnlyReferencesApplier.RemoveValue(state, name);
            }
            else
            {
                state.SetValue(name, result.Value, result.Row.Instance);
            }
            NotifyChanged(element, name, stored, isFullCommit);
        }
        return changed;
    }

    /// <summary>
    /// Removes from the elements that inherit from <paramref name="element"/> the results of rows that were removed from
    /// it. Nothing else could remove them: while the row was there, it alone set the variable.
    /// </summary>
    /// <param name="element">The element that had the rows.</param>
    /// <param name="removedNames">The variables the removed rows wrote.</param>
    /// <param name="isFullCommit">Passed on to <see cref="ElementSaveExtensions.VariableChangedThroughReference"/>.</param>
    /// <param name="beforeChange">Gets each element before it changes.</param>
    /// <returns>The elements that changed.</returns>
    public IReadOnlyCollection<ElementSave> RemoveResults(ElementSave element, IReadOnlyCollection<string> removedNames, bool isFullCommit,
        Action<IReadOnlyCollection<ElementSave>>? beforeChange)
    {
        List<ElementSave> changed = new List<ElementSave>();
        if (removedNames.Count == 0)
        {
            return changed;
        }
        foreach (ElementSave inheriting in SiblingDependentReferences.GetInheritingElements(element))
        {
            StateSave? state = inheriting.DefaultState;
            List<string> stored = removedNames.Where(name => state?.GetValue(name) != null).ToList();
            if (stored.Count == 0)
            {
                continue;
            }
            // A row on another level can still write it.
            VariableReferenceGraph graph = VariableReferenceGraph.GetFor(inheriting);
            stored.RemoveAll(name => graph.OrderedRows.Concat(graph.CyclicRows).Any(row => row.WrittenName == name));
            if (stored.Count == 0)
            {
                continue;
            }

            beforeChange?.Invoke(new[] { inheriting });
            changed.Add(inheriting);
            foreach (string name in stored)
            {
                object? oldValue = state!.GetValue(name);
                BehaviorToolOnlyReferencesApplier.RemoveValue(state, name);
                NotifyChanged(inheriting, name, oldValue, isFullCommit);
            }
        }
        return changed;
    }

    /// <summary>Whether <paramref name="state"/> gives the variable <paramref name="value"/> when it stores none itself.</summary>
    public static bool Inherits(StateSave state, string name, object value) =>
        ElementSaveExtensions.ValueEquality(state.GetValueRecursive(name, ignoreOwnValue: true), value);

    /// <summary>Reports a changed value as <see cref="ElementSaveExtensions.ApplyVariableReferences(ElementSave, StateSave, GraphicalUiElement, bool, bool, ICollection{ReferenceRow})"/> does.</summary>
    public static void NotifyChanged(ElementSave element, string name, object? oldValue, bool isFullCommit) =>
        ElementSaveExtensions.VariableChangedThroughReference?.Invoke(element, null, name.Substring(name.IndexOf('.') + 1), oldValue, isFullCommit);

    // Whether the element stores a value that can make one of the rows give another result than in the base. It answers yes
    // when it can't tell.
    private static bool StoresAnythingFor(StateSave state, List<ReferenceRow> rows)
    {
        if (state.VariableLists.Any(list => list.GetRootName() == "VariableReferences") || rows.Any(row => row.RerunsAfterLayout))
        {
            return true;
        }
        List<VariableSave> stored = state.Variables.Where(variable => variable.Value != null).ToList();
        if (stored.Count == 0)
        {
            return false;
        }

        HashSet<string> used = rows.SelectMany(row => row.Reads.Append(row.WrittenName)).Select(GetOwner).ToHashSet();
        return stored.Any(variable => used.Contains(GetOwner(variable.Name)) || variable.Name.EndsWith("State", StringComparison.Ordinal));

        // "Cap." for Cap.Width, and the name itself for a variable of the element.
        static string GetOwner(string name)
        {
            int dot = name.IndexOf('.');
            return dot < 0 ? name : name.Substring(0, dot + 1);
        }
    }
}
