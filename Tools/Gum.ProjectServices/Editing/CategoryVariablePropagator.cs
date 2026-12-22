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
                    incompleteNames.Except(detector.GetRemovedNames(category)), element, category.States));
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
        out VariableSave? defaultVariable, out VariableListSave? defaultVariableList)
    {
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

    // A fill never changes a value a state stores or shows, or what the state follows. Two exceptions: a selector with no
    // value gets its category's first state, and a plain value stops states from following a line in an instance's type.
    // One pass: the only names added to the given ones are those reference lines of the category write, and every state
    // gets them here.
    private static List<PropagatedVariable> PropagateVariablesInCategory(IEnumerable<string> names, ElementSave element, IList<StateSave> states)
    {
        List<PropagatedVariable> added = new List<PropagatedVariable>();
        HashSet<string> referenceLists = new HashSet<string>();
        Queue<string> variableNames = new Queue<string>();
        foreach (string name in names)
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

            object? defaultValue = GetDefaultValue(name, element, out VariableSave? defaultVariable, out VariableListSave? defaultList);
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
                object? shownValue = shown.GetShownValue(name) ?? defaultValue;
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

    private static bool IsWrittenByOwnLine(StateSave state, string name) =>
        state.GetVariableListSave(GetReferenceListName(name)) is { } list &&
        SelectedStateReferenceMerger.GetVariablesWrittenBy(list, state).Contains(name);

    // Whether the instance's value for the variable comes from a reference line inside its type: in the type state that
    // the shown state selects, in the type's default state or a base's, or further down through an exposed variable.
    private static bool IsDrivenByInstanceType(ElementSave element, StateSave shown, string name)
    {
        InstanceSave? instance = VariableSave.GetSourceObject(name) is { Length: > 0 } instanceName ? element.GetInstance(instanceName) : null;
        if (instance == null || ObjectFinder.Self.GetElementSave(instance) is not { DefaultState: { } typeDefault } type ||
            // An exposed variable without a value of its own has an entry with no value.
            GetDefaultStates(element).Any(state => state.GetVariableSave(name) is { SetsValue: true, Value: not null }))
        {
            return false;
        }

        List<StateSave> typeStates = GetDefaultStates(type);
        string rootName = VariableSave.GetRootName(name);
        string typeName = typeStates.SelectMany(state => state.Variables).FirstOrDefault(variable => variable.ExposedAsName == rootName)?.Name ?? rootName;
        StateSave? selected = ObjectFinder.Self.GetBaseElements(type).Prepend(type).SelectMany(item => item.Categories)
            .Select(category => category.States.FirstOrDefault(state =>
                state.Name == shown.GetValueRecursive($"{instance.Name}.{category.Name}State") as string))
            .FirstOrDefault(state => state?.GetVariableSave(typeName)?.SetsValue == true);
        if (selected != null)
        {
            return IsWrittenByOwnLine(selected, typeName);
        }
        return typeStates.Any(state => IsWrittenByOwnLine(state, typeName)) || IsDrivenByInstanceType(type, typeDefault, typeName);
    }

    // The element's default state and those of its base elements.
    private static List<StateSave> GetDefaultStates(ElementSave element) =>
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
        return new ShownState(element, withoutIt).GetShownValue(name) ?? GetDefaultValue(name, element, out _, out _);
    }

    /// <summary>
    /// A state as the canvas shows it: its own values and the default state's for what it does not set, with the reference
    /// lines of both read with those values.
    /// </summary>
    private class ShownState
    {
        private readonly ElementSave _element;
        private readonly StateSave _default;
        private readonly StateSave _shown;
        private readonly HashSet<string> _setByState;
        private readonly HashSet<string> _writtenByState = new HashSet<string>();
        private readonly Dictionary<string, ReferenceRow> _rows = new Dictionary<string, ReferenceRow>();
        private readonly Dictionary<string, object> _values = new Dictionary<string, object>();

        public ShownState(ElementSave element, StateSave state)
        {
            _element = element;
            _default = element.GetDefaultStateOrThrow();
            _setByState = SelectedStateReferenceMerger.GetVariablesSetBy(state, _default);
            foreach (VariableListSave list in state.VariableLists)
            {
                _writtenByState.UnionWith(SelectedStateReferenceMerger.GetVariablesWrittenBy(list, state));
            }

            _shown = new SelectedStateReferenceMerger().Merge(_default, state);
            foreach (ReferenceRow row in SelectedStateReferenceMerger.GetRowsToEvaluate(element, _shown, new[] { state }))
            {
                _rows[row.WrittenName] = row;
                ElementSaveExtensions.VariableReferenceAssignmentResult result =
                    ElementSaveExtensions.ApplyVariableReferencesOnSpecificOwner(row.Instance, row.Line, _shown);
                if (result.VariableName != null && result.NewValue != null)
                {
                    _values[result.VariableName] = _shown.GetValue(result.VariableName) ?? result.NewValue;
                }
            }

            // GetValueRecursive reads the instance states a state selects before the type's default only for the default
            // state of an element, so the shown values are made one.
            ElementSave shownElement = element is ScreenSave ? new ScreenSave() : new ComponentSave();
            shownElement.Name = element.Name;
            shownElement.BaseType = element.BaseType;
            shownElement.Instances = element.Instances;
            shownElement.Categories = element.Categories;
            shownElement.States.Add(_shown);
            _shown.ParentContainer = shownElement;
        }

        /// <summary>
        /// The value the state shows for the variable: its own, a line's, the default state's, or that of the instance's
        /// type in the type state that is selected. Null when none of them has one.
        /// </summary>
        public object? GetShownValue(string name) => _shown.GetValueRecursive(name);

        /// <inheritdoc cref="CategoryVariablePropagator.IsDrivenByInstanceType"/>
        public bool IsDrivenByInstanceType(string name) => CategoryVariablePropagator.IsDrivenByInstanceType(_element, _shown, name);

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
