using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Wireframe;
using GumRuntime;

namespace Gum.ProjectServices.Editing;

/// <summary>
/// A variable or variable list that propagation added to a state.
/// </summary>
/// <param name="State">The state the variable was added to.</param>
/// <param name="Name">The variable's name.</param>
public record PropagatedVariable(StateSave State, string Name);

/// <summary>
/// Keeps a category's states consistent: a variable any state in a category sets is set in all of them, so
/// interpolating between the states always has a value to start from. The tool runs it when a categorized
/// variable is set or a state is added; <c>gumcli edit</c> does the same.
/// </summary>
public interface ICategoryVariablePropagator
{
    /// <summary>
    /// Adds <paramref name="memberName"/> to every state in <paramref name="states"/> that lacks it, with the value
    /// the state shows for it, and marks an existing unset entry as setting its value. A state that
    /// is given a value that a line of the default state writes gets the line too, so it keeps following what it followed.
    /// A state that lacks a <c>VariableReferences</c> list gets an empty one, plus those lines. A variable a reference line
    /// writes gets the line's value for that state in place of the default state's. A variable that follows a line in the
    /// type of an instance is not added while only reference lines set it in <paramref name="states"/>.
    /// </summary>
    /// <returns>The variables that were added.</returns>
    IReadOnlyList<PropagatedVariable> PropagateVariablesInCategory(string memberName, ElementSave element, IList<StateSave> states);

    /// <summary>
    /// Propagates every variable and variable list that any state in the category sets to all the category's
    /// states, so a state that was just added or moved in is consistent with its siblings.
    /// </summary>
    /// <returns>The variables that were added.</returns>
    IReadOnlyList<PropagatedVariable> PropagateAllVariablesInCategory(ElementSave element, StateSaveCategory category);

    /// <summary>
    /// Runs <see cref="PropagateAllVariablesInCategory"/> on each category of <paramref name="element"/> in which an
    /// edit added a state or gave a state a new or different value since <paramref name="before"/> was copied. A
    /// removal, a rename or a reset to the default state's value is not such an edit, so it adds nothing, and a
    /// variable the edit removed from a state is never put back. The tool calls it when it records or saves an
    /// edit, <c>gumcli edit</c> after each operation, so no edit has to call it itself and selecting a state adds
    /// nothing.
    /// </summary>
    /// <param name="element">The edited element.</param>
    /// <param name="before">A copy of the element from before the edit.</param>
    /// <returns>The variables that were added.</returns>
    IReadOnlyList<PropagatedVariable> CompleteEditedCategories(ElementSave element, ElementSave before);

    /// <summary>
    /// Removes the variable or variable list named <paramref name="variableName"/> from every state in
    /// <paramref name="category"/>: the data change behind the X on a category's variable.
    /// </summary>
    /// <returns>The states it was removed from.</returns>
    IReadOnlyList<StateSave> RemoveVariableFromCategory(string variableName, StateSaveCategory category);
}

/// <inheritdoc/>
public class CategoryVariablePropagator : ICategoryVariablePropagator
{
    /// <inheritdoc/>
    public IReadOnlyList<PropagatedVariable> PropagateAllVariablesInCategory(ElementSave element, StateSaveCategory category) =>
        PropagateVariablesInCategory(GetIncompleteNames(category), element, category.States);

    // The variables and lists that some states of the category have and others don't set. Tools and hand-edited files
    // leave variables set in only some states, so every state's names count, not just the first state's.
    private static List<string> GetIncompleteNames(StateSaveCategory category)
    {
        Dictionary<string, int> statesSetting = new Dictionary<string, int>();
        foreach (StateSave state in category.States)
        {
            HashSet<string> setHere = new HashSet<string>();
            foreach (VariableSave variable in state.Variables)
            {
                statesSetting.TryAdd(variable.Name, 0);
                if (variable.SetsValue)
                {
                    setHere.Add(variable.Name);
                }
            }
            foreach (VariableListSave variableList in state.VariableLists)
            {
                statesSetting.TryAdd(variableList.Name, 0);
                setHere.Add(variableList.Name);
            }
            foreach (string name in setHere)
            {
                statesSetting[name]++;
            }
        }
        return statesSetting.Where(pair => pair.Value < category.States.Count).Select(pair => pair.Key).ToList();
    }

    /// <inheritdoc/>
    public IReadOnlyList<PropagatedVariable> CompleteEditedCategories(ElementSave element, ElementSave before)
    {
        List<PropagatedVariable> added = new List<PropagatedVariable>();
        CategoryEditDetector? detector = null;
        foreach (StateSaveCategory category in element.Categories)
        {
            // Checked first because it is cheap and nearly every category is complete.
            List<string> incompleteNames = GetIncompleteNames(category);
            if (incompleteNames.Count == 0)
            {
                continue;
            }
            detector ??= new CategoryEditDetector(element, before,
                (state, name) => GetFillValue(element, state, name));
            if (detector.HasNewStateOrValue(category))
            {
                added.AddRange(PropagateVariablesInCategory(
                    incompleteNames, element, category.States, detector.GetRemovedNames(category), leavesOutUnknownValues: true));
            }
        }
        // The order they are saved in. Appended, they would be sorted after the edit's undo step was recorded and
        // that would count as another change.
        foreach (StateSave state in added.Select(addition => addition.State).Distinct())
        {
            state.Variables.Sort((first, second) => GumProjectSave.CompareNames(first.Name, second.Name));
        }
        return added;
    }

    /// <inheritdoc/>
    public IReadOnlyList<StateSave> RemoveVariableFromCategory(string variableName, StateSaveCategory category)
    {
        List<StateSave> changed = new List<StateSave>();
        foreach (StateSave state in category.States)
        {
            VariableSave? variable = state.Variables.FirstOrDefault(item => item.Name == variableName);
            VariableListSave? variableList = state.VariableLists.FirstOrDefault(item => item.Name == variableName);
            if (variable != null)
            {
                state.Variables.Remove(variable);
                changed.Add(state);
            }
            else if (variableList != null)
            {
                state.VariableLists.Remove(variableList);
                changed.Add(state);
            }
        }
        return changed;
    }

    private static bool IsReferenceList(string name) => VariableSave.GetRootName(name) == "VariableReferences";

    // What a state that lacks the variable or list is given, and the default state's (or its type's) entry for it.
    private static object? GetDefaultValue(string memberName, ElementSave element,
        out VariableSave? defaultVariable, out VariableListSave? defaultVariableList, out bool isUnsetSelector)
    {
        isUnsetSelector = false;
        var defaultState = element.GetDefaultStateOrThrow();
        defaultVariable = defaultState.GetVariableSave(memberName);
        if (defaultVariable == null)
        {
            defaultVariable = defaultState.GetVariableRecursive(memberName);
        }
        if (defaultVariable == null)
        {
            defaultVariable = ObjectFinder.Self.GetRootVariable(memberName, element);
        }
        defaultVariableList = defaultState.GetVariableListSave(memberName);
        if (defaultVariableList == null && defaultVariable == null)
        {
            defaultVariableList = defaultState.GetVariableListRecursive(memberName);
        }

        // If the variable is a categorized state, the default may be null. If so, the first state is the
        // default so that values are always set.
        if (defaultVariable != null && defaultVariable.Value == null)
        {
            ElementSave? variableContainer = element;

            var sourceObjectName = VariableSave.GetSourceObject(memberName);
            if (!string.IsNullOrEmpty(sourceObjectName))
            {
                var instance = variableContainer.GetInstance(sourceObjectName);
                if (instance != null)
                {
                    variableContainer = ObjectFinder.Self.GetElementSave(instance);
                }
            }

            StateSaveCategory? category = null;
            var isState = false;
            if (variableContainer != null)
            {
                isState = defaultVariable.IsState(variableContainer, out _, out category);
            }

            if (isState)
            {
                isUnsetSelector = true;
                // A value is assigned below, so clone rather than modify the original.
                defaultVariable = defaultVariable.Clone();
                if (category != null)
                {
                    defaultVariable.Value = category.States.FirstOrDefault()?.Name;
                }
                // isState is only set when there is a container.
                else if (variableContainer != null)
                {
                    defaultVariable.Value = variableContainer.DefaultState?.Name;
                }
            }
        }

        object? defaultValue = defaultVariable?.Value ?? defaultVariableList?.ValueAsIList;
        if (defaultValue == null)
        {
            defaultValue = defaultState.GetValueRecursive(memberName);
        }

        // A custom variable has no default value until one is typed in, but every state in the category
        // must hold an explicit value, or interpolating between its states has nothing to start from.
        if (defaultValue == null && defaultVariable != null)
        {
            defaultValue = TypeZeroValue.For(defaultVariable.Type);
        }
        return defaultValue;
    }

    /// <inheritdoc/>
    public IReadOnlyList<PropagatedVariable> PropagateVariablesInCategory(string memberName, ElementSave element, IList<StateSave> states) =>
        PropagateVariablesInCategory(new[] { memberName }, element, states);

    // A fill aims to never change a value a state stores or shows, or what the state follows. Exceptions: an unset selector
    // gets its category's first state, a plain value stops states from following a line in an instance's type, and
    // selectors inside an instance's type are not followed.
    // One pass: the only names added to the given ones are those reference lines of the category write and those kept
    // for a selector, and every state gets them here.
    // removedNames: variables the edit removed, which are never put back.
    // leavesOutUnknownValues: skips a variable whose shown value can't be told, for names the edit itself did not set.
    private static List<PropagatedVariable> PropagateVariablesInCategory(IEnumerable<string> names, ElementSave element, IList<StateSave> states,
        IReadOnlySet<string>? removedNames = null, bool leavesOutUnknownValues = false)
    {
        List<PropagatedVariable> added = new List<PropagatedVariable>();
        HashSet<string> referenceLists = new HashSet<string>();
        Queue<string> variableNames = new Queue<string>();
        HashSet<string> namesKeptForSelectors = new HashSet<string>();
        foreach (string name in names.Where(name => removedNames?.Contains(name) != true))
        {
            if (!IsReferenceList(name))
            {
                variableNames.Enqueue(name);
                continue;
            }
            referenceLists.Add(name);
            foreach (StateSave state in states)
            {
                if (state.GetVariableListSave(name) is { } list)
                {
                    EnqueueAll(variableNames, SelectedStateReferenceMerger.GetVariablesWrittenBy(list, state));
                }
            }
        }

        Dictionary<StateSave, ShownState> shownStates = new Dictionary<StateSave, ShownState>();
        HashSet<string> handledNames = new HashSet<string>();
        while (variableNames.Count > 0)
        {
            string name = variableNames.Dequeue();
            // A category's own selector in its own states is circular (GUM0003), so it never spreads.
            if (!handledNames.Add(name) || OwnCategorySelector.IsOwnSelector(element, states, name))
            {
                continue;
            }

            object? defaultValue = GetDefaultValue(name, element, out VariableSave? defaultVariable, out VariableListSave? defaultList, out bool isUnsetSelector);
            // Read before the states are filled.
            bool isSetOnlyByLines = states.All(state => state.GetVariableSave(name)?.SetsValue != true || IsWrittenByOwnLine(state, name));
            foreach (StateSave state in states)
            {
                VariableSave? existingVariable = state.GetVariableSave(name);
                if (existingVariable?.SetsValue == true || state.GetVariableListSave(name) != null)
                {
                    continue;
                }

                // Read before anything is added to the state.
                if (!shownStates.TryGetValue(state, out ShownState? shown))
                {
                    shown = new ShownState(element, state);
                    shownStates[state] = shown;
                }
                // A state can't be given a line of an instance's type, so storing the value would stop it from following
                // that line. When only lines set the variable, it is left as it is.
                if (isSetOnlyByLines && !shown.HasLine(name) && shown.IsDrivenByInstanceType(name))
                {
                    continue;
                }
                object? shownValue = namesKeptForSelectors.Contains(name) ? shown.GetAppliedValue(name) : shown.GetShownValue(name);
                if (shownValue == null && leavesOutUnknownValues && (isUnsetSelector || IsExposedFromInnerInstance(element, name)))
                {
                    continue;
                }
                bool isFirstState = shownValue == null && isUnsetSelector;
                shownValue ??= defaultValue;
                if ((existingVariable?.Value ?? shownValue) is string selectedState)
                {
                    bool canKeepAll = shown.TryGetValuesToKeep(name, selectedState, out List<AppliedValue> valuesToKeep);
                    if (isFirstState)
                    {
                        // The first state is meant to change what is shown, but not a variable the category sets.
                        valuesToKeep.RemoveAll(kept => !states.Any(item => item.GetVariableSave(kept.Name!)?.SetsValue == true));
                    }
                    else if (!canKeepAll || valuesToKeep.Any(kept => removedNames?.Contains(kept.Name!) == true))
                    {
                        continue;
                    }
                    foreach (AppliedValue kept in valuesToKeep)
                    {
                        KeepShownValue(element, state, kept, added);
                        // Every state gets it, also when it was left out of them before.
                        namesKeptForSelectors.Add(kept.Name!);
                        handledNames.Remove(kept.Name!);
                        variableNames.Enqueue(kept.Name!);
                    }
                }
                if (shown.TryGetValue(name, out object? valueFromLine))
                {
                    if (existingVariable == null)
                    {
                        added.Add(new PropagatedVariable(state, name));
                    }
                    string? instanceName = VariableSave.GetSourceObject(name);
                    state.SetValue(name, valueFromLine, string.IsNullOrEmpty(instanceName) ? null : element.GetInstance(instanceName), defaultVariable?.Type);
                }
                else if (defaultVariable != null && existingVariable == null)
                {
                    VariableSave newVariable = defaultVariable.Clone();
                    newVariable.AssignValue(shownValue);
                    newVariable.Name = name;
                    state.Variables.Add(newVariable);
                    added.Add(new PropagatedVariable(state, name));
                }
                else if (defaultVariable != null && existingVariable!.SetsValue == false)
                {
                    // A non-nullable entry with no value takes the shown value, as a new entry does.
                    object? value = existingVariable.Value;
                    if (value == null && VariableSave.IsNonNullableValueType(existingVariable.Type, shownValue))
                    {
                        value = shownValue;
                    }
                    existingVariable.AssignValue(value, knownValue: shownValue);
                }
                else if (defaultVariable == null && defaultList != null)
                {
                    VariableListSave newList = defaultList.Clone();
                    newList.Name = name;
                    state.VariableLists.Add(newList);
                    added.Add(new PropagatedVariable(state, name));
                    continue;
                }

                if (shown.FindInheritedLine(name) is { } line)
                {
                    string listName = GetReferenceListName(name);
                    referenceLists.Add(listName);
                    VariableListSave list = GetOrAddReferenceList(state, listName, added);
                    if (!SelectedStateReferenceMerger.GetVariablesWrittenBy(list, state).Contains(name))
                    {
                        list.ValueAsIList.Add(line);
                        EnqueueAll(variableNames, SelectedStateReferenceMerger.GetVariablesWrittenBy(list, state));
                    }
                }
            }
        }

        foreach (string listName in referenceLists)
        {
            foreach (StateSave state in states)
            {
                GetOrAddReferenceList(state, listName, added);
            }
        }
        return added;
    }

    private static void KeepShownValue(ElementSave element, StateSave state, AppliedValue kept, List<PropagatedVariable> added)
    {
        string name = kept.Name!;
        if (state.GetVariableSave(name) == null)
        {
            added.Add(new PropagatedVariable(state, name));
        }
        string? instanceName = VariableSave.GetSourceObject(name);
        GetDefaultValue(name, element, out VariableSave? defaultVariable, out _, out _);
        state.SetValue(name, kept.Value, string.IsNullOrEmpty(instanceName) ? null : element.GetInstance(instanceName), defaultVariable?.Type);
        state.GetVariableSave(name)!.SetsValue = true;
    }

    private static bool IsWrittenByOwnLine(StateSave state, string name) =>
        state.GetVariableListSave(GetReferenceListName(name)) is { } list &&
        SelectedStateReferenceMerger.GetVariablesWrittenBy(list, state).Contains(name);

    // The value the first of the layers that has one gives the variable. A layer's own value beats that of the type state
    // it selects. TypeState is the selected state the value is from. A selector the type exposes from an instance of its
    // own, or one inside the type state, is not followed.
    private static (object? Value, StateSave? TypeState) FindInLayers(ElementSave element, IEnumerable<StateSave> layers, string name)
    {
        string? instanceName = VariableSave.GetSourceObject(name);
        bool isOnInstance = !string.IsNullOrEmpty(instanceName);
        ElementSave? owner = isOnInstance ? GetInstanceType(element, instanceName!) : element;
        string nameInOwner = isOnInstance && owner != null ? GetNameInType(owner, name) : name;
        foreach (StateSave layer in layers)
        {
            // An exposed variable without a value of its own has an entry with no value.
            if (layer.GetVariableSave(name) is { SetsValue: true, Value: { } ownValue })
            {
                return (ownValue, null);
            }
            // The last selector applied wins.
            foreach (VariableSave selector in layer.Variables
                .Where(item => item.SetsValue && item.Value is string && (item.SourceObject ?? "") == (instanceName ?? ""))
                .OrderByDescending(item => item.Name, AppliedStateValues.SavedOrder))
            {
                string stateName = (string)selector.Value!;
                StateSave? selected = owner == null ? null : FindTypeState(owner, selector.GetRootName(), stateName);
                if (selected?.GetVariableSave(nameInOwner) is { SetsValue: true, Value: { } selectedValue })
                {
                    return (selectedValue, selected);
                }
            }
        }
        return (null, null);
    }

    // Whether the instance's value for the variable comes from a reference line inside its type: in the type state that a
    // layer selects, in the type's default state or a base's, or further down through an exposed variable.
    private static bool IsDrivenByInstanceType(ElementSave element, IEnumerable<StateSave> layers, string name)
    {
        if (VariableSave.GetSourceObject(name) is not { Length: > 0 } instanceName || GetInstanceType(element, instanceName) is not { } type)
        {
            return false;
        }
        string typeName = GetNameInType(type, name);
        (object? value, StateSave? typeState) = FindInLayers(element, layers, name);
        if (value != null)
        {
            return typeState != null && IsWrittenByOwnLine(typeState, typeName);
        }
        List<StateSave> typeStates = GetDefaultStates(type);
        return typeStates.Any(state => IsWrittenByOwnLine(state, typeName)) || IsDrivenByInstanceType(type, typeStates, typeName);
    }

    internal static ElementSave? GetInstanceType(ElementSave element, string instanceName) =>
        element.GetInstance(instanceName) is { } instance ? ObjectFinder.Self.GetElementSave(instance) : null;

    // Such a variable can get its value from a state selected inside the type, which is not followed.
    private static bool IsExposedFromInnerInstance(ElementSave element, string name) =>
        VariableSave.GetSourceObject(name) is { Length: > 0 } instanceName && GetInstanceType(element, instanceName) is { } type &&
        GetNameInType(type, name).Contains('.');

    // The name the instance's variable has in its type, which differs for an exposed variable.
    internal static string GetNameInType(ElementSave type, string name)
    {
        string rootName = VariableSave.GetRootName(name);
        return GetDefaultStates(type).SelectMany(state => state.Variables).FirstOrDefault(variable => variable.ExposedAsName == rootName)?.Name ?? rootName;
    }

    // The state of the element or a base that the selector names. Looked up in the selector's own category: another one
    // can have a state of the same name.
    internal static StateSave? FindTypeState(ElementSave element, string selector, string stateName) =>
        ObjectFinder.Self.GetBaseElements(element).Prepend(element).SelectMany(item => item.Categories)
            .FirstOrDefault(category => category.Name + "State" == selector)?.States.FirstOrDefault(state => state.Name == stateName);

    // The element's default state and those of its base elements.
    internal static List<StateSave> GetDefaultStates(ElementSave element) =>
        ObjectFinder.Self.GetBaseElements(element).Prepend(element).Select(item => item.DefaultState).OfType<StateSave>().ToList();

    private static void EnqueueAll(Queue<string> queue, IEnumerable<string> names)
    {
        foreach (string name in names)
        {
            queue.Enqueue(name);
        }
    }

    private static string GetReferenceListName(string variableName) =>
        VariableSave.GetSourceObject(variableName) is { Length: > 0 } instanceName ? instanceName + ".VariableReferences" : "VariableReferences";

    private static VariableListSave GetOrAddReferenceList(StateSave state, string listName, List<PropagatedVariable> added)
    {
        VariableListSave? list = state.GetVariableListSave(listName);
        if (list == null)
        {
            list = new VariableListSave<string> { Name = listName, Type = "string" };
            state.VariableLists.Add(list);
            added.Add(new PropagatedVariable(state, listName));
        }
        return list;
    }

    // The value the state would be given for the variable if it did not set it, or every line a fill can add to the list.
    private static object? GetFillValue(ElementSave element, StateSave state, string name)
    {
        if (IsReferenceList(name))
        {
            ElementSave? channelOwner = ElementSaveExtensions.ResolveChannelOwner(element.GetDefaultStateOrThrow(), VariableSave.GetSourceObject(name));
            return ShownState.GetInheritedLines(element, name)
                .SelectMany(line => ElementSaveExtensions.ExpandCompositeReferenceLine(line, channelOwner).Prepend(line)).ToList();
        }
        StateSave withoutIt = state.Clone();
        withoutIt.ParentContainer = element;
        withoutIt.Variables.RemoveAll(variable => variable.Name == name);
        return new ShownState(element, withoutIt).GetShownValue(name) ?? GetDefaultValue(name, element, out _, out _, out _);
    }

    /// <summary>
    /// A state as the canvas shows it: its own values and the default state's for what it does not set, with the reference
    /// lines of both read with those values.
    /// </summary>
    private class ShownState
    {
        private readonly ElementSave _element;
        private readonly StateSave _default;
        private readonly List<StateSave> _layers;
        private readonly HashSet<string> _setByState;
        private readonly HashSet<string> _writtenByState = new HashSet<string>();
        private readonly Dictionary<string, ReferenceRow> _rows = new Dictionary<string, ReferenceRow>();
        private readonly Dictionary<string, object> _values = new Dictionary<string, object>();
        private readonly Dictionary<string, Dictionary<string, object>> _appliedValues = new Dictionary<string, Dictionary<string, object>>();

        public ShownState(ElementSave element, StateSave state)
        {
            _element = element;
            _default = element.GetDefaultStateOrThrow();
            _setByState = SelectedStateReferenceMerger.GetVariablesSetBy(state, _default);
            foreach (VariableListSave list in state.VariableLists)
            {
                _writtenByState.UnionWith(SelectedStateReferenceMerger.GetVariablesWrittenBy(list, state));
            }

            _layers = GetDefaultStates(element).Prepend(state.Clone()).ToList();
            StateSave shown = new SelectedStateReferenceMerger().Merge(_default, state);
            foreach (ReferenceRow row in SelectedStateReferenceMerger.GetRowsToEvaluate(element, shown, new[] { state }))
            {
                _rows[row.WrittenName] = row;
                ElementSaveExtensions.VariableReferenceAssignmentResult result =
                    ElementSaveExtensions.ApplyVariableReferencesOnSpecificOwner(row.Instance, row.Line, shown);
                if (result.VariableName != null && result.NewValue != null)
                {
                    _values[result.VariableName] = shown.GetValue(result.VariableName) ?? result.NewValue;
                }
            }
        }

        /// <summary>
        /// The value the state shows for the variable, in the order values are applied: a reference line's, the state's own,
        /// that of the type state it selects, then the same two of the default state and of each base element. Null when
        /// none of them has one, so the value is the type's.
        /// </summary>
        public object? GetShownValue(string name) =>
            _values.TryGetValue(name, out object? value) ? value : FindInLayers(_element, _layers, name).Value;

        /// <summary>
        /// The value the state shows for the variable when selectors inside the types are followed too, down to the
        /// type's own value.
        /// </summary>
        public object? GetAppliedValue(string name) =>
            GetAppliedValues(VariableSave.GetSourceObject(name)).GetValueOrDefault(AppliedStateValues.GetPath(_element, name));

        /// <summary>
        /// The values the state has to store so that storing the selector doesn't change what it shows. False when there
        /// is another one that it can't store.
        /// </summary>
        public bool TryGetValuesToKeep(string selector, string selectedState, out List<AppliedValue> valuesToKeep)
        {
            valuesToKeep = new List<AppliedValue>();
            // The line already applies the selector.
            if (HasLine(selector))
            {
                return true;
            }
            bool canKeepAll = true;
            Dictionary<string, AppliedValue> changes = AppliedStateValues.GetForSelector(_element, selector, selectedState)
                .GroupBy(applied => applied.Path).ToDictionary(group => group.Key, group => group.Last());
            foreach (AppliedValue change in changes.Values)
            {
                if (change.Name != null && (_layers[0].GetVariableSave(change.Name) is { SetsValue: true, Value: not null } || HasLine(change.Name)))
                {
                    continue;
                }
                object? shownValue = GetAppliedValues(VariableSave.GetSourceObject(selector)).GetValueOrDefault(change.Path);
                if (Equals(shownValue, change.Value))
                {
                    continue;
                }
                if (shownValue == null || change.Name == null || IsDrivenByInstanceType(change.Name))
                {
                    canKeepAll = false;
                    continue;
                }
                valuesToKeep.Add(change with { Value = shownValue });
            }
            return canKeepAll;
        }

        // By path. instanceName: the instance whose type's values are needed, or null for the element's own.
        private Dictionary<string, object> GetAppliedValues(string? instanceName)
        {
            instanceName ??= "";
            if (!_appliedValues.TryGetValue(instanceName, out Dictionary<string, object>? values))
            {
                values = _element.GetInstance(instanceName) is { } instance
                    ? AppliedStateValues.GetTypeValues(_element, instance)
                    : new Dictionary<string, object>();
                foreach (StateSave layer in Enumerable.Reverse(_layers))
                {
                    foreach (AppliedValue applied in AppliedStateValues.Get(_element, layer))
                    {
                        values[applied.Path] = applied.Value;
                    }
                }
                _appliedValues[instanceName] = values;
            }
            return values;
        }

        /// <inheritdoc cref="CategoryVariablePropagator.IsDrivenByInstanceType"/>
        public bool IsDrivenByInstanceType(string name) => CategoryVariablePropagator.IsDrivenByInstanceType(_element, _layers, name);

        /// <summary>Whether a line of the state, the default state or a base element writes the variable.</summary>
        public bool HasLine(string name) => _rows.ContainsKey(name);

        /// <summary>The value a line gives the variable; false when no line writes it or the line has no value now.</summary>
        public bool TryGetValue(string name, [NotNullWhen(true)] out object? value) => _values.TryGetValue(name, out value);

        /// <summary>
        /// The line outside the state that drives the variable, or null when there is none or the state has its own. It is
        /// the whole line (<c>Color</c>) unless the state sets another variable the line writes.
        /// </summary>
        public string? FindInheritedLine(string name)
        {
            if (_writtenByState.Contains(name))
            {
                return null;
            }
            if (!_rows.TryGetValue(name, out ReferenceRow? row))
            {
                return null;
            }
            return FindWholeLine(GetReferenceListName(name), row.Line) ?? row.Line;
        }

        private string? FindWholeLine(string listName, string expandedLine)
        {
            string? instanceName = VariableSave.GetSourceObject(listName);
            ElementSave? channelOwner = ElementSaveExtensions.ResolveChannelOwner(_default, instanceName);
            return GetInheritedLines(_element, listName).FirstOrDefault(line =>
            {
                List<string> expanded = ElementSaveExtensions.ExpandCompositeReferenceLine(line, channelOwner).ToList();
                return expanded.Contains(expandedLine) && !expanded.Any(item =>
                    _setByState.Contains((string.IsNullOrEmpty(instanceName) ? "" : instanceName + ".") + item.Split('=')[0].Trim()));
            });
        }

        /// <summary>The lines that can drive a state from outside it: the default state's and those of the base elements.</summary>
        public static IEnumerable<string> GetInheritedLines(ElementSave element, string listName) =>
            GetDefaultStates(element).SelectMany(state => GetLines(state.GetVariableListSave(listName)));

        private static IEnumerable<string> GetLines(VariableListSave? list) =>
            list?.ValueAsIList.OfType<string>() ?? Enumerable.Empty<string>();
    }
}
