using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// The references that depend on where an instance is: rows that read <c>Index</c> (its position among its siblings) or
/// <c>Parent</c>, and behavior lines that read <c>Index</c> or an ancestor (a tab's
/// <c>FindAncestor&lt;TabControlBehavior&gt;().SelectedIndex == @Index</c>). They go stale when an instance is added,
/// removed, reordered or given another parent. The tool and <c>gumcli edit</c> both re-apply them through here.
/// </summary>
public static class SiblingDependentReferences
{
    private static readonly Regex PlaceInRow = new Regex(@"\b(Index|Parent)\b");
    private static readonly Regex PlaceInBehaviorLine = new Regex(@"\bIndex\b|\bFindAncestor\s*<");

    /// <summary>Whether <paramref name="element"/> has a row or a behavior line that depends on an instance's place.</summary>
    public static bool Any(ElementSave element) =>
        FindStatesWithRow(element, PlaceInRow).Any() || BehaviorToolOnlyReferencesApplier.AnyInstanceLineMatches(element, PlaceInBehaviorLine);

    /// <summary>The states of <paramref name="element"/> with a <c>VariableReferences</c> row that matches <paramref name="rowPattern"/>.</summary>
    public static IEnumerable<StateSave> FindStatesWithRow(ElementSave element, Regex rowPattern) =>
        element.AllStates.Where(state => state.VariableLists.Any(list =>
            list.GetRootName() == "VariableReferences" && list.ValueAsIList.OfType<string>().Any(row => rowPattern.IsMatch(row))));

    /// <summary>
    /// Re-applies the rows that depend on a place, then the behaviors of the instances those rows reached and of the
    /// instances with a line that depends on it. Every other instance keeps its saved values.
    /// </summary>
    /// <param name="element">The element whose instances changed places.</param>
    /// <param name="liveRoot">The element's displayed tree, or null to read the saved data.</param>
    /// <param name="movedInstance">The instances that changed places. Only their lines derive again, and one that left the
    /// ancestor its line reads loses the value that line wrote. Null derives every instance and removes nothing.</param>
    public static void Apply(ElementSave element, GraphicalUiElement? liveRoot, Func<InstanceSave, bool>? movedInstance = null) =>
        Apply(element, liveRoot, derivesInstance: movedInstance, leftInstance: movedInstance ?? (_ => false), skipsInherited: false);

    private static void Apply(ElementSave element, GraphicalUiElement? liveRoot, Func<InstanceSave, bool>? derivesInstance,
        Func<InstanceSave, bool> leftInstance, bool skipsInherited)
    {
        StateSave? defaultState = element.DefaultState;
        Dictionary<string, object?> valuesBefore = defaultState == null
            ? new Dictionary<string, object?>()
            : VariableReferenceCascade.SnapshotValues(defaultState);
        foreach (StateSave state in FindStatesWithRow(element, PlaceInRow).ToList())
        {
            ElementSaveExtensions.ApplyVariableReferences(element, state, liveRoot);
        }

        if (defaultState != null)
        {
            HashSet<string> changedNames = new VariableReferenceCascade().GetChangedNames(defaultState, valuesBefore, Enumerable.Empty<string>());
            BehaviorToolOnlyReferencesApplier.ApplyAffectedBy(element, defaultState, changedNames);
            foreach (InstanceSave instance in element.Instances.Where(leftInstance))
            {
                BehaviorToolOnlyReferencesApplier.RemoveValuesWithoutAncestor(instance, defaultState);
            }
            BehaviorToolOnlyReferencesApplier.ApplyToInstancesWithLineMatching(element, defaultState, PlaceInBehaviorLine,
                derivesInstance, skipsInherited);
        }
    }

    /// <summary>
    /// The whole reaction to instances of <paramref name="element"/> having changed places: <see cref="Apply(ElementSave, GraphicalUiElement?, Func{InstanceSave, bool}?)"/>
    /// on it, then on every element that inherits from it, bases first, and everything that reads a value this changed.
    /// An inheriting element derives again only the instances whose place there changed, so a value it stores for an
    /// instance that stayed where it was is kept, and it stores nothing it already inherits.
    /// </summary>
    /// <param name="element">The element the edit was made in.</param>
    /// <param name="beforeEdit">An element as it was before the edit, or null when it was not changed by it.</param>
    /// <param name="cascade">Re-applies what reads the changed values.</param>
    /// <param name="liveRootFor">An element's displayed tree, or null when nothing is displayed.</param>
    /// <returns>The elements whose values changed, which the caller saves.</returns>
    public static IReadOnlyCollection<ElementSave> ApplyWithInheritingElements(ElementSave element, Func<ElementSave, ElementSave?> beforeEdit,
        IVariableReferenceCascade cascade, Func<ElementSave, GraphicalUiElement?> liveRootFor)
    {
        HashSet<ElementSave> changedElements = new HashSet<ElementSave>();
        HashSet<string> changedNames = new HashSet<string>();
        foreach (ElementSave target in GetInheritingElements(element).Prepend(element))
        {
            ApplyToMoved(target, target != element, beforeEdit, cascade, liveRootFor, changedNames, changedElements);
        }
        return changedElements;
    }

    /// <summary>Whether <see cref="ApplyWithInheritingElements"/> has anything to do for <paramref name="element"/>.</summary>
    public static bool AnyWithInheritingElements(ElementSave element, Func<ElementSave, ElementSave?> beforeEdit) =>
        GetInheritingElements(element).Prepend(element).Any(target => Any(target) || (beforeEdit(target) is { } before && Any(before)));

    private static IEnumerable<ElementSave> GetInheritingElements(ElementSave element) =>
        ObjectFinder.Self.GumProjectSave == null
            ? Enumerable.Empty<ElementSave>()
            : ObjectFinder.Self.GetElementsInheritingFrom(element).OrderBy(item => ObjectFinder.Self.GetBaseElements(item).Count).ToList();

    // changedNames holds what changed in the elements the target inherits from, and gets what changes here.
    private static void ApplyToMoved(ElementSave target, bool isInheriting, Func<ElementSave, ElementSave?> beforeEdit,
        IVariableReferenceCascade cascade, Func<ElementSave, GraphicalUiElement?> liveRootFor, HashSet<string> changedNames,
        HashSet<ElementSave> changedElements)
    {
        if (target.DefaultState is not { } defaultState)
        {
            return;
        }

        ElementSave? before = beforeEdit(target);
        if (isInheriting && StoresNothingForInstances(target) && (before == null || StoresNothingForInstances(before)) && HasInstancesOfBase(target))
        {
            return;
        }

        Dictionary<string, (string Parent, int Index)> placesBefore = GetPlacesByName(target, beforeEdit);
        Dictionary<string, (string Parent, int Index)> placesNow = GetPlacesByName(target, _ => null);
        HashSet<string> moved = placesNow
            .Where(place => !placesBefore.TryGetValue(place.Key, out (string Parent, int Index) old) || old != place.Value)
            .Select(place => place.Key).ToHashSet();
        List<InstanceSave> removed = before?.Instances.Where(instance => target.GetInstance(instance.Name) == null).ToList()
            ?? new List<InstanceSave>();

        Dictionary<StateSave, Dictionary<string, object?>> valuesBefore =
            target.AllStates.ToDictionary(state => state, VariableReferenceCascade.SnapshotValues);

        foreach (InstanceSave instance in removed)
        {
            foreach (string name in BehaviorToolOnlyReferencesApplier.GetVariableNamesWrittenByLinesMatching(instance, PlaceInBehaviorLine))
            {
                BehaviorToolOnlyReferencesApplier.RemoveValue(defaultState, $"{instance.Name}.{name}");
            }
        }

        if (!isInheriting)
        {
            Apply(target, liveRootFor(target), derivesInstance: null, instance => moved.Contains(instance.Name), skipsInherited: false);
        }
        else if (moved.Count > 0 || removed.Count > 0)
        {
            if (before?.DefaultState is { } defaultBefore)
            {
                RestoreInstancesInPlace(target, defaultState, defaultBefore, moved);
            }
            Apply(target, liveRootFor(target), instance => moved.Contains(instance.Name), instance => moved.Contains(instance.Name), skipsInherited: true);
        }

        HashSet<string> changedHere = cascade.GetChangedNames(defaultState, valuesBefore[defaultState], Enumerable.Empty<string>());
        changedHere.UnionWith(valuesBefore[defaultState].Keys.Where(name => defaultState.Variables.All(variable => variable.Name != name)));
        if (changedHere.Count > 0)
        {
            List<EditedMember> edits = changedHere
                .Select(name => new EditedMember(target.GetInstance(VariableSave.GetSourceObject(name) ?? ""), VariableSave.GetRootName(name), name, KeepsValue: true))
                .ToList();
            EditReaction reaction = cascade.ReactToEdit(target, defaultState, valuesBefore[defaultState], edits, liveRootFor);
            changedElements.UnionWith(reaction.Cascade.Changes.Select(change => change.Element));
        }
        if (isInheriting && changedNames.Count > 0)
        {
            // The rows stored here that read a value inherited from the element that changed. No state is the edited one.
            cascade.ApplyOtherStatesReading(target, new StateSave(), changedNames, liveRootFor(target), isFullCommit: true);
        }

        changedNames.UnionWith(changedHere);
        if (valuesBefore.Any(pair => !HoldsSameValues(pair.Key, pair.Value)))
        {
            changedElements.Add(target);
        }
    }

    private static bool StoresNothingForInstances(ElementSave element) =>
        element.AllStates.All(state => state.VariableLists.Count == 0 &&
            state.Variables.All(variable => variable.Value == null || string.IsNullOrEmpty(variable.SourceObject)));

    // Every place is then the base's, which is already done, so there is nothing to derive.
    private static bool HasInstancesOfBase(ElementSave element) =>
        ObjectFinder.Self.GetElementSave(element.BaseType) is { } baseElement &&
        element.Instances.Select(instance => instance.Name).SequenceEqual(baseElement.Instances.Select(instance => instance.Name));

    // One gesture can change the places in steps (a drop sets the parent, then the order), so an instance that is back
    // where it was may hold what an earlier step derived.
    private static void RestoreInstancesInPlace(ElementSave target, StateSave state, StateSave stateBefore, HashSet<string> moved)
    {
        foreach (InstanceSave instance in target.Instances.Where(instance => !moved.Contains(instance.Name)))
        {
            foreach (string variable in BehaviorToolOnlyReferencesApplier.GetVariableNamesWrittenByLinesMatching(instance, PlaceInBehaviorLine))
            {
                string name = $"{instance.Name}.{variable}";
                VariableSave? stored = stateBefore.Variables.FirstOrDefault(item => item.Name == name);
                if (stored?.Value == null)
                {
                    BehaviorToolOnlyReferencesApplier.RemoveValue(state, name);
                }
                else if (!Equals(state.GetValue(name), stored.Value))
                {
                    state.SetValue(name, stored.Value, instance);
                }
            }
        }
    }

    private static bool HoldsSameValues(StateSave state, Dictionary<string, object?> values) =>
        state.Variables.Count == values.Count &&
        state.Variables.All(variable => values.TryGetValue(variable.Name, out object? value) && Equals(value, variable.Value));

    /// <summary>
    /// Each instance's parents and position among the children of its parent, to compare before and after an edit.
    /// Empty when nothing in <paramref name="element"/> depends on a place.
    /// </summary>
    public static Dictionary<InstanceSave, (string Parent, int Index)> GetPlaces(ElementSave element) =>
        GetPlacesByName(element, _ => null).ToDictionary(place => element.GetInstance(place.Key)!, place => place.Value);

    // Parent is the path of parents up to the element, so moving a container moves what is inside it.
    private static Dictionary<string, (string Parent, int Index)> GetPlacesByName(ElementSave element, Func<ElementSave, ElementSave?> beforeEdit)
    {
        Dictionary<string, (string Parent, int Index)> places = new Dictionary<string, (string Parent, int Index)>();
        ElementSave shown = beforeEdit(element) ?? element;
        if (shown.DefaultState == null || !Any(shown))
        {
            return places;
        }

        // The same places Index reads, so an instance counts as moved exactly when its index or parent changed.
        Dictionary<string, (string Parent, int Index)> direct = InstancePlaces.Get(shown.Instances, GetDefaultStatesBaseFirst(element, beforeEdit));
        foreach (KeyValuePair<string, (string Parent, int Index)> place in direct)
        {
            places[place.Key] = (GetParentPath(place.Key, direct), place.Value.Index);
        }
        return places;
    }

    private static string GetParentPath(string instanceName, Dictionary<string, (string Parent, int Index)> places)
    {
        List<string> path = new List<string>();
        for (string parent = places[instanceName].Parent; parent != "" && !path.Contains(parent);
            parent = places[InstancePlaces.GetFirstSegment(parent)].Parent)
        {
            path.Add(parent);
        }
        return string.Join("/", path);
    }

    private static List<StateSave> GetDefaultStatesBaseFirst(ElementSave element, Func<ElementSave, ElementSave?> beforeEdit)
    {
        List<StateSave> states = new List<StateSave>();
        HashSet<ElementSave> visited = new HashSet<ElementSave>();
        ElementSave? current = element;
        while (current != null && visited.Add(current))
        {
            ElementSave shown = beforeEdit(current) ?? current;
            if (shown.DefaultState != null)
            {
                states.Add(shown.DefaultState);
            }
            current = string.IsNullOrEmpty(shown.BaseType) ? null : ObjectFinder.Self.GetElementSave(shown.BaseType);
        }
        states.Reverse();
        return states;
    }
}
