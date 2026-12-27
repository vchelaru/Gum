using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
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
    internal static readonly Regex PlaceInBehaviorLine = new Regex(@"\bIndex\b|\bFindAncestor\s*<");

    /// <summary>Whether <paramref name="element"/> has a row or a behavior line that depends on an instance's place.</summary>
    public static bool Any(ElementSave element) =>
        FindStatesWithRow(element, PlaceInRow).Any() || HasRow(InheritedReferenceRows.GetBaseRowLists(element), PlaceInRow) ||
        BehaviorToolOnlyReferencesApplier.AnyInstanceLineMatches(element, PlaceInBehaviorLine);

    /// <summary>The states of <paramref name="element"/> with a <c>VariableReferences</c> row that matches <paramref name="rowPattern"/>.</summary>
    public static IEnumerable<StateSave> FindStatesWithRow(ElementSave element, Regex rowPattern) =>
        element.AllStates.Where(state => HasRow(state.VariableLists.Where(list => list.GetRootName() == "VariableReferences"), rowPattern));

    private static bool HasRow(IEnumerable<VariableListSave> rowLists, Regex rowPattern) =>
        rowLists.Any(list => list.ValueAsIList.OfType<string>().Any(row => rowPattern.IsMatch(row)));

    /// <summary>
    /// Re-applies the rows that depend on a place, then the behaviors of the instances those rows reached and of the
    /// instances with a line that depends on it. Every other instance keeps its saved values.
    /// </summary>
    /// <param name="element">The element whose instances changed places.</param>
    /// <param name="liveRoot">The element's displayed tree, or null to read the saved data.</param>
    /// <param name="derivesInstance">The instances whose lines derive again; null for all.</param>
    /// <param name="leftInstance">The instances that lose what their lines wrote when they have no such ancestor anymore.</param>
    /// <param name="skipsInherited">Whether a value the element already inherits is not stored.</param>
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
            if (HasRow(InheritedReferenceRows.GetBaseRowLists(element), PlaceInRow))
            {
                new VariableReferenceCascade().ApplyRows(element, defaultState, liveRoot);
            }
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
    /// The whole reaction to instances of <paramref name="element"/> having changed places: <see cref="Apply"/>
    /// on it, then on every element that inherits from it, bases first, and everything that reads a value this changed.
    /// An inheriting element derives again only the instances whose place there changed, so a value it stores for an
    /// instance that stayed where it was is kept, and it stores nothing it already inherits.
    /// </summary>
    /// <param name="element">The element the edit was made in.</param>
    /// <param name="beforeEdit">An element as it was before the edit, or null when it was not changed by it.</param>
    /// <param name="cascade">Re-applies what reads the changed values.</param>
    /// <param name="liveRootFor">An element's displayed tree, or null when nothing is displayed.</param>
    /// <param name="beforeUsersChange">Gets the elements with an instance of <paramref name="element"/> before their tabs
    /// change with its strip, for a caller that records undo.</param>
    /// <param name="onlyMovedInstances">Whether <paramref name="element"/> too derives only the instances whose place changed,
    /// so a value written past its line on another instance is kept. It needs a <paramref name="beforeEdit"/> of the element.</param>
    /// <returns>The elements whose values changed, which the caller saves.</returns>
    public static IReadOnlyCollection<ElementSave> ApplyWithInheritingElements(ElementSave element, Func<ElementSave, ElementSave?> beforeEdit,
        IVariableReferenceCascade cascade, Func<ElementSave, GraphicalUiElement?> liveRootFor, Action<IReadOnlyCollection<ElementSave>>? beforeUsersChange = null,
        bool onlyMovedInstances = false)
    {
        HashSet<ElementSave> changedElements = new HashSet<ElementSave>();
        HashSet<string> changedNames = new HashSet<string>();
        foreach (ElementSave target in GetInheritingElements(element).Prepend(element))
        {
            ApplyToMoved(target, target != element, onlyMovedInstances || target != element, beforeEdit, cascade, liveRootFor, changedNames, changedElements);
        }

        if (ChangesInstancesOf(element, beforeEdit))
        {
            HashSet<ElementSave> components = GetInheritingElements(element).Prepend(element).ToHashSet();
            List<ElementSave> users = GetElementsWithInstanceOf(components);
            beforeUsersChange?.Invoke(users);
            ApplyToInstancesInside(users, (_, _, component) => components.Contains(component), cascade, liveRootFor, changedElements);
        }
        return changedElements;
    }

    // Whether the edit of a tab control's component changes the place or the selection of the tabs of its instances. One
    // edit can take a tab away and bring one back (Create Component replaces it), so a component that is as it was before
    // still counts when an earlier step of the edit reached its users: they hold what that step derived.
    private static bool ChangesInstancesOf(ElementSave element, Func<ElementSave, ElementSave?> beforeEdit)
    {
        if (beforeEdit(element) == null)
        {
            return false;
        }
        object? now = ShownTabs.GetComponentValues(element, _ => null);
        return !Equals(ShownTabs.GetComponentValues(element, beforeEdit), now) ||
            (now != null && GetElementsWithInstanceOf(GetInheritingElements(element).Prepend(element).ToHashSet())
                .Any(user => beforeEdit(user) != null));
    }

    /// <summary>Whether <see cref="ApplyWithInheritingElements"/> has anything to do for <paramref name="element"/>.</summary>
    public static bool AnyWithInheritingElements(ElementSave element, Func<ElementSave, ElementSave?> beforeEdit) =>
        GetInheritingElements(element).Prepend(element).Any(target => Any(target) || (beforeEdit(target) is { } before && Any(before))) ||
        ChangesInstancesOf(element, beforeEdit);

    /// <summary>The elements that inherit from <paramref name="element"/>, bases first.</summary>
    internal static IEnumerable<ElementSave> GetInheritingElements(ElementSave element) =>
        ObjectFinder.Self.GumProjectSave == null
            ? Enumerable.Empty<ElementSave>()
            : ObjectFinder.Self.GetElementsInheritingFrom(element).OrderBy(item => ObjectFinder.Self.GetBaseElements(item).Count).ToList();

    // changedNames holds what changed in the elements the target inherits from, and gets what changes here.
    private static void ApplyToMoved(ElementSave target, bool isInheriting, bool onlyMovedInstances, Func<ElementSave, ElementSave?> beforeEdit,
        IVariableReferenceCascade cascade, Func<ElementSave, GraphicalUiElement?> liveRootFor, HashSet<string> changedNames,
        HashSet<ElementSave> changedElements)
    {
        if (target.DefaultState is not { } defaultState)
        {
            return;
        }

        ElementSave? before = beforeEdit(target);
        if (isInheriting && FollowsBase(target) && (before == null || StoresNothingForInstances(before)))
        {
            return;
        }

        Dictionary<string, (string Parent, int Index, (int, int?)? Tab)> placesBefore = GetPlaces(target, beforeEdit);
        Dictionary<string, (string Parent, int Index, (int, int?)? Tab)> placesNow = GetPlaces(target, _ => null);
        // One replaced by an instance of another type is new: it holds nothing its own lines derived.
        HashSet<string> moved = placesNow
            .Where(place => !placesBefore.TryGetValue(place.Key, out (string Parent, int Index, (int, int?)? Tab) old) || old != place.Value
                || (before?.GetInstance(place.Key) is { } instanceBefore && instanceBefore.BaseType != target.GetInstance(place.Key)?.BaseType))
            .Select(place => place.Key).ToHashSet();
        if (isInheriting)
        {
            // One that stayed in place but inherits a value a base just derived for its own index.
            moved.UnionWith(GetInstanceNames(changedNames.Where(name => !IsStored(defaultState, name))).Where(placesNow.ContainsKey));
        }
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

        if (!onlyMovedInstances)
        {
            Apply(target, liveRootFor(target), derivesInstance: null, instance => moved.Contains(instance.Name), skipsInherited: false);
        }
        else if (moved.Count > 0 || removed.Count > 0)
        {
            if (isInheriting && before?.DefaultState is { } defaultBefore)
            {
                RestoreInstancesInPlace(target, defaultState, defaultBefore, moved);
            }
            Apply(target, liveRootFor(target), instance => moved.Contains(instance.Name), instance => moved.Contains(instance.Name), skipsInherited: isInheriting);
        }

        HashSet<string> changedHere = ReactToWrittenValues(target, defaultState, valuesBefore[defaultState], cascade, liveRootFor, changedElements);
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

    // Re-applies what reads the values the lines wrote or removed in state, and returns the names of those values.
    private static HashSet<string> ReactToWrittenValues(ElementSave target, StateSave state, Dictionary<string, object?> valuesBefore,
        IVariableReferenceCascade cascade, Func<ElementSave, GraphicalUiElement?> liveRootFor, HashSet<ElementSave> changedElements)
    {
        HashSet<string> changedHere = cascade.GetChangedNames(state, valuesBefore, Enumerable.Empty<string>());
        changedHere.UnionWith(valuesBefore.Keys.Where(name => state.Variables.All(variable => variable.Name != name)));
        if (changedHere.Count > 0)
        {
            List<EditedMember> edits = changedHere
                .Select(name => new EditedMember(target.GetInstance(VariableSave.GetSourceObject(name) ?? ""), VariableSave.GetRootName(name), name, KeepsValue: true))
                .ToList();
            EditReaction reaction = cascade.ReactToEdit(target, state, valuesBefore, edits, liveRootFor);
            changedElements.UnionWith(reaction.Cascade.Changes.Select(change => change.Element));
        }
        return changedHere;
    }

    /// <summary>
    /// The behavior lines of the elements that inherit from <paramref name="element"/>, after an edit of a value they inherit
    /// (<c>Tabs.SelectedIndex</c>). An inheriting element derives only the instances the change reaches, and stores nothing
    /// it already inherits. An edit of a value of the element itself (a tab control component's <c>SelectedIndex</c>) also
    /// reaches the tabs inside its instances in other elements, where the instance does not set its own. There, a value the
    /// instance's own line wrote (<c>Check.CheckBoxCategoryState</c>) follows too, and one the user stored stays.
    /// A <c>Parent</c> edit is <see cref="ApplyWithInheritingElements"/>'s.
    /// </summary>
    /// <param name="element">The edited element.</param>
    /// <param name="state">The edited state. Behavior lines write only a Default state, so another one reaches only the
    /// elements whose Default state selects it, <paramref name="element"/> included.</param>
    /// <param name="edits">What the edit set.</param>
    /// <param name="changedNames">What the edit changed in <paramref name="state"/>, from <see cref="EditReaction"/>.</param>
    /// <param name="valuesBeforeEdit">The values of <paramref name="state"/> before the edit.</param>
    /// <param name="cascade">Re-applies what reads the changed values.</param>
    /// <param name="liveRootFor">An element's displayed tree, or null when nothing is displayed.</param>
    /// <param name="beforeChange">Gets the elements this can change before it changes any, for a caller that records undo.</param>
    /// <returns>The elements whose values changed, which the caller saves.</returns>
    public static IReadOnlyCollection<ElementSave> ApplyEditToDependentElements(ElementSave element, StateSave state,
        IReadOnlyList<EditedMember> edits, IReadOnlyCollection<string> changedNames,
        IReadOnlyDictionary<string, object?> valuesBeforeEdit, IVariableReferenceCascade cascade,
        Func<ElementSave, GraphicalUiElement?> liveRootFor, Action<IReadOnlyCollection<ElementSave>>? beforeChange = null)
    {
        HashSet<ElementSave> changedElements = new HashSet<ElementSave>();
        bool isDefault = state == element.DefaultState;
        if (isDefault && edits.Any(edit => edit.UnqualifiedMember == "Parent"))
        {
            return changedElements;
        }
        HashSet<string> namesInLines = changedNames
            .Where(name => isDefault ? IsInBehaviorLine(name) : VariableSave.GetRootName(name) == ShownTabs.VariableName)
            .Concat(changedNames.SelectMany(name => ShownTabs.GetIndexesSetByCategory(element, name))).ToHashSet();
        List<ElementSave> inheriting = namesInLines.Count == 0 ? new List<ElementSave>() : GetInheritingElements(element).ToList();
        List<string> namesReadFromInside = namesInLines.Where(IsReadFromInside).ToList();
        List<ElementSave> users = namesReadFromInside.Count == 0
            ? new List<ElementSave>()
            : GetElementsWithInstanceOf(inheriting.Prepend(element).ToHashSet());
        List<string> ownNames = isDefault
            ? namesInLines.Where(name => string.IsNullOrEmpty(VariableSave.GetSourceObject(name)) &&
                BehaviorToolOnlyReferencesApplier.IsReadByAnyLine(name)).ToList()
            : new List<string>();
        List<ElementSave> holders = ownNames.Count == 0
            ? new List<ElementSave>()
            : GetElementsWithInstanceOf(inheriting.Prepend(element).ToHashSet())
                .Where(item => item.Instances.Any(instance => BehaviorToolOnlyReferencesApplier.StoresValueOfALine(item, instance))).ToList();
        if (!isDefault && namesInLines.Count > 0)
        {
            string stateVariable = element.Categories.FirstOrDefault(category => category.States.Contains(state))?.Name + "State";
            inheriting = inheriting.Prepend(element).Where(item => SelectsState(item, stateVariable, state)).ToList();
            users = users.Where(user => user.Instances.Any(instance => SelectsState(user, $"{instance.Name}.{stateVariable}", state) ||
                (ShownTabs.GetTabControl(instance) is { } component && SelectsState(component, stateVariable, state)))).ToList();
        }
        if (inheriting.Count == 0 && users.Count == 0 && holders.Count == 0)
        {
            return changedElements;
        }

        beforeChange?.Invoke(inheriting.Concat(users).Union(holders).ToList());
        List<string> keptNames = edits.Where(edit => edit.KeepsValue).Select(edit => edit.QualifiedName).ToList();
        // What changed in each element, for the ones that inherit from it directly.
        Dictionary<ElementSave, HashSet<string>> changedIn = new Dictionary<ElementSave, HashSet<string>> { [element] = namesInLines };
        foreach (ElementSave target in inheriting)
        {
            if (!isDefault)
            {
                Derive(target, namesInLines, skipsInherited: target != element);
                continue;
            }
            if (target.DefaultState is not { } defaultState || ObjectFinder.Self.GetElementSave(target.BaseType) is not { } directBase ||
                !changedIn.TryGetValue(directBase, out HashSet<string>? changedInBase))
            {
                continue;
            }

            // A SelectedIndex stored here that has no tab leaves the base's in effect.
            HashSet<string> reached = changedInBase
                .Where(name => !IsStored(defaultState, name)
                    || (VariableSave.GetRootName(name) == ShownTabs.VariableName && VariableSave.GetSourceObject(name) is { } tabControl
                        && ShownTabs.Find(InstancePlaces.GetChainBaseFirst(target), tabControl) is { } shown
                        && !Equals(defaultState.GetValue(name), shown.SelectedIndex)))
                .ToHashSet();
            changedIn[target] = reached;
            if (reached.Count == 0 || (FollowsBase(target) && reached.All(name => !string.IsNullOrEmpty(VariableSave.GetSourceObject(name)))))
            {
                continue;
            }

            Derive(target, reached, skipsInherited: true);
        }

        ApplyToInstancesInside(users, isDefault
                ? (chain, instance, component) => changedIn.TryGetValue(component, out HashSet<string>? changed) &&
                    namesReadFromInside.Any(name => changed.Contains(name) && IsFromComponent(chain, instance.Name, name))
                : (_, _, component) => ShownTabs.IsTabControl(component),
            cascade, liveRootFor, changedElements);
        if (holders.Count > 0)
        {
            ProjectBeforeReload before = GetProjectBeforeEdit(element, ownNames, valuesBeforeEdit);
            foreach (ElementSave holder in holders.Where(item => item.DefaultState != null))
            {
                Write(holder, state => BehaviorToolOnlyReferencesApplier.ApplyToInstances(holder, state,
                    instance => ObjectFinder.Self.GetElementSave(instance) is { } component &&
                        changedIn.TryGetValue(component, out HashSet<string>? changed) &&
                        ownNames.Any(name => changed.Contains(name) &&
                            BehaviorToolOnlyReferencesApplier.GetUnderlyingMembersDrivenBy(holder, instance, name).Count > 0),
                    StoredValuesToKeep.AfterReload(before, holder)));
            }
        }
        // The caller saves the edited element.
        changedElements.Remove(element);
        return changedElements;

        void Derive(ElementSave target, HashSet<string> reached, bool skipsInherited) =>
            Write(target, defaultState => BehaviorToolOnlyReferencesApplier.ApplyAffectedBy(target, defaultState, reached.ToHashSet(),
                keptNames, skipsInherited));

        void Write(ElementSave target, Action<StateSave> applyLines)
        {
            StateSave defaultState = target.DefaultState!;
            Dictionary<string, object?> valuesBefore = VariableReferenceCascade.SnapshotValues(defaultState);
            applyLines(defaultState);
            if (ReactToWrittenValues(target, defaultState, valuesBefore, cascade, liveRootFor, changedElements).Count > 0)
            {
                changedElements.Add(target);
            }
        }
    }

    // The project with the values of names in element as they were before the edit.
    private static ProjectBeforeReload GetProjectBeforeEdit(ElementSave element, IEnumerable<string> names,
        IReadOnlyDictionary<string, object?> valuesBeforeEdit)
    {
        ElementSave copy = CopyPlaces(element);
        foreach (string name in names)
        {
            if (valuesBeforeEdit.GetValueOrDefault(name) is { } value)
            {
                copy.DefaultState!.SetValue(name, value);
            }
            else
            {
                BehaviorToolOnlyReferencesApplier.RemoveValue(copy.DefaultState!, name);
            }
        }
        return new ProjectBeforeReload(ObjectFinder.Self.GumProjectSave!,
            new Dictionary<ElementSave, ElementSave> { [element] = copy }, new Dictionary<BehaviorSave, BehaviorSave>());
    }

    // Whether building element applies state through the selector, which a state that is selected can set too.
    private static bool SelectsState(ElementSave element, string selectorPath, StateSave state) =>
        InstancePlaces.GetChainBaseFirst(element).Any(item => item.DefaultState is { } defaultState &&
            AppliedStateValues.Get(element, defaultState).Any(applied =>
                applied.IsSelector && applied.Path == selectorPath && applied.Value as string == state.Name));

    // Whether the instance gets the variable from its component: nothing in the chain stores it, or each SelectedIndex
    // stored there has no tab.
    private static bool IsFromComponent(List<ElementSave> chainBaseFirst, string instanceName, string variable) =>
        variable == ShownTabs.VariableName && ShownTabs.Find(chainBaseFirst, instanceName) is { } shown
            ? shown.IsFromComponent
            : chainBaseFirst.All(element => element.DefaultState?.GetValue($"{instanceName}.{variable}") == null);

    // Derives what is inside each instance in users that isReached accepts (it gets the user's chain, the instance and its
    // component). Users come bases first: where a base wrote a value that a user inherits, the user derives it again,
    // since an index the user sets itself can give another one.
    private static void ApplyToInstancesInside(List<ElementSave> users, Func<List<ElementSave>, InstanceSave, ElementSave, bool> isReached,
        IVariableReferenceCascade cascade, Func<ElementSave, GraphicalUiElement?> liveRootFor, HashSet<ElementSave> changedElements)
    {
        Dictionary<ElementSave, HashSet<string>> writtenIn = new Dictionary<ElementSave, HashSet<string>>();
        foreach (ElementSave user in users)
        {
            if (user.DefaultState is not { } defaultState)
            {
                continue;
            }

            HashSet<string> written = ObjectFinder.Self.GetElementSave(user.BaseType) is { } directBase && writtenIn.TryGetValue(directBase, out HashSet<string>? inBase)
                ? inBase.Where(name => !IsStored(defaultState, name)).ToHashSet()
                : new HashSet<string>();
            writtenIn[user] = written;
            if (FollowsBase(user))
            {
                continue;
            }

            List<ElementSave> chain = InstancePlaces.GetChainBaseFirst(user);
            HashSet<string> reached = user.Instances
                .Where(instance => ObjectFinder.Self.GetElementSave(instance.BaseType) is { } component && isReached(chain, instance, component))
                .Select(instance => instance.Name).ToHashSet();
            HashSet<string> inherited = GetInstanceNames(written);
            if (reached.Count == 0 && inherited.Count == 0)
            {
                continue;
            }

            Dictionary<string, object?> valuesBefore = VariableReferenceCascade.SnapshotValues(defaultState);
            bool isInheriting = inherited.Count > 0 || chain.Any(element => element != user && reached.Any(name => element.GetInstance(name) != null));
            InstanceParents parents = new InstanceParents(defaultState);
            BehaviorToolOnlyReferencesApplier.ApplyToInstancesWithLineMatching(user, defaultState, PlaceInBehaviorLine,
                instance => inherited.Contains(instance.Name) || parents.IsOrIsInside(instance.Name, reached),
                skipsInherited: isInheriting, onApplied: parents.Clear);
            HashSet<string> changedHere = ReactToWrittenValues(user, defaultState, valuesBefore, cascade, liveRootFor, changedElements);
            written.UnionWith(changedHere);
            if (changedHere.Count > 0)
            {
                changedElements.Add(user);
            }
        }
    }

    private static bool IsStored(StateSave state, string name) => state.Variables.Any(variable => variable.Name == name && variable.Value != null);

    private static HashSet<string> GetInstanceNames(IEnumerable<string> variableNames) =>
        variableNames.Select(VariableSave.GetSourceObject).Where(name => !string.IsNullOrEmpty(name)).Select(name => name!).ToHashSet();

    // Bases first.
    private static List<ElementSave> GetElementsWithInstanceOf(HashSet<ElementSave> components) =>
        ObjectFinder.Self.GumProjectSave is { } project
            ? project.AllElements
                .Where(item => item.Instances.Any(instance => ObjectFinder.Self.GetElementSave(instance.BaseType) is { } type && components.Contains(type)))
                .OrderBy(item => ObjectFinder.Self.GetBaseElements(item).Count).ToList()
            : new List<ElementSave>();

    // Whether an instance's line reads this value of an ancestor's component: FindAncestor<TabControlBehavior>().SelectedIndex.
    private static bool IsReadFromInside(string variableName)
    {
        Regex read = new Regex($@"\bFindAncestor\s*<[^>]*>\s*\(\s*\)\s*\.\s*{Regex.Escape(variableName)}\b");
        return string.IsNullOrEmpty(VariableSave.GetSourceObject(variableName)) &&
            ObjectFinder.Self.GumProjectSave?.Behaviors.Any(behavior => behavior.ToolOnlyVariableReferences.Any(read.IsMatch)) == true;
    }

    private static bool IsInBehaviorLine(string variableName)
    {
        Regex member = new Regex($@"\b{Regex.Escape(VariableSave.GetRootName(variableName))}\b");
        return ObjectFinder.Self.GumProjectSave?.Behaviors.Any(behavior => behavior.ToolOnlyVariableReferences.Any(member.IsMatch)) == true;
    }

    /// <summary>
    /// Copies of <paramref name="element"/> and the elements that inherit from it, for a caller with no undo baseline to
    /// pass as <c>beforeEdit</c>. An element that only follows its base has none, because nothing is derived in it.
    /// </summary>
    public static IReadOnlyDictionary<ElementSave, ElementSave> CopyBeforeEdit(ElementSave element) =>
        GetInheritingElements(element).Where(item => !FollowsBase(item)).Prepend(element).ToDictionary(item => item, CopyPlaces);

    // What the places and the values of the lines are read from. ElementSave.Clone round trips through XML.
    private static ElementSave CopyPlaces(ElementSave element)
    {
        ElementSave copy = element switch
        {
            ComponentSave component => new ComponentSave { Behaviors = component.Behaviors.ToList() },
            StandardElementSave => new StandardElementSave(),
            _ => new ScreenSave(),
        };
        copy.Name = element.Name;
        copy.BaseType = element.BaseType;
        copy.States.AddRange(element.States.Select(state => state.Clone()));
        copy.Categories.AddRange(element.Categories.Select(category => category.Clone()));
        copy.Instances.AddRange(element.Instances.Select(instance =>
            new InstanceSave { Name = instance.Name, BaseType = instance.BaseType, ParentContainer = copy }));
        foreach (StateSave state in copy.AllStates)
        {
            state.ParentContainer = copy;
        }
        return copy;
    }

    // Every place is then the base's, which is already done, so there is nothing to derive.
    private static bool FollowsBase(ElementSave element) => StoresNothingForInstances(element) && HasInstancesOfBase(element);

    private static bool StoresNothingForInstances(ElementSave element) =>
        element.AllStates.All(state => state.VariableLists.Count == 0 &&
            state.Variables.All(variable => variable.Value == null || string.IsNullOrEmpty(variable.SourceObject)));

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

    // Each instance's parents and position among the children of its parent, empty when nothing in element depends on a
    // place. Parent is the path of parents up to the element, so moving a container moves what is inside it. Tab is the
    // selected index of its tab control and its own index there, which the other tabs change.
    private static Dictionary<string, (string Parent, int Index, (int, int?)? Tab)> GetPlaces(ElementSave element, Func<ElementSave, ElementSave?> beforeEdit)
    {
        Dictionary<string, (string Parent, int Index, (int, int?)? Tab)> places = new Dictionary<string, (string Parent, int Index, (int, int?)? Tab)>();
        ElementSave shown = beforeEdit(element) ?? element;
        if (shown.DefaultState == null || !Any(shown))
        {
            return places;
        }

        // The same places Index reads, so an instance counts as moved exactly when its index, parent or tab changed.
        List<ElementSave> chain = InstancePlaces.GetChainBaseFirst(element, beforeEdit);
        Dictionary<string, (string Parent, int Index)> direct = InstancePlaces.Get(chain);
        TabPlaces tabs = new TabPlaces(chain);
        foreach (KeyValuePair<string, (string Parent, int Index)> place in direct.Where(place => shown.GetInstance(place.Key) != null))
        {
            places[place.Key] = (GetParentPath(place.Key, direct), place.Value.Index, tabs.Find(place.Key));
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
}
