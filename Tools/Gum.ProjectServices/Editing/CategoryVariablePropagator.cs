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
    /// the default state (or the type) gives it, and marks an existing unset entry as setting its value. A state that
    /// lacks a <c>VariableReferences</c> list gets the default state's lines for variables the category's states set,
    /// except those that write a variable the state stores, so no stored value is overwritten. The other lines stay with
    /// the default state, which drives the state through them. Every state then stores each variable the added lines write. A variable a reference line writes gets the line's value for
    /// that state in place of the default state's.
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
        PropagateVariablesInCategory(GetIncompleteNames(category), element, category, detector: null);

    private static List<PropagatedVariable> PropagateVariablesInCategory(IEnumerable<string> names, ElementSave element,
        StateSaveCategory category, CategoryEditDetector? detector)
    {
        // Read before anything is added, because the values added here are not ones the states stored.
        Dictionary<StateSave, HashSet<string>> storedNames = category.States.ToDictionary(state => state, state =>
        {
            HashSet<string> stored = GetStoredNames(state, element);
            stored.ExceptWith(detector?.GetNamesSpreadByEdit(category, state) ?? Enumerable.Empty<string>());
            return stored;
        });

        return PropagateVariablesInCategory(names, element, category.States, state => storedNames[state]);
    }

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
                    incompleteNames.Except(detector.GetRemovedNames(category)), element, category, detector));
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

    private static HashSet<string> GetStoredNames(StateSave state, ElementSave element) =>
        SelectedStateReferenceMerger.GetVariablesSetBy(state, element.GetDefaultStateOrThrow());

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
        PropagateVariablesInCategory(new[] { memberName }, element, states, state => GetStoredNames(state, element));

    // One pass: the only names added to the given ones are those the filled lines write, and every state gets them here.
    private static List<PropagatedVariable> PropagateVariablesInCategory(IEnumerable<string> names, ElementSave element,
        IList<StateSave> states, Func<StateSave, HashSet<string>> getStoredNames)
    {
        List<PropagatedVariable> added = new List<PropagatedVariable>();
        List<string> variableNames = new List<string>();
        Dictionary<StateSave, HashSet<string>> writtenByFilledLines = states.ToDictionary(state => state, _ => new HashSet<string>());
        // Read before anything is added.
        HashSet<string> setInCategory = states.SelectMany(state => GetStoredNames(state, element)).ToHashSet();
        foreach (string name in names)
        {
            if (!IsReferenceList(name))
            {
                variableNames.Add(name);
                continue;
            }
            GetDefaultValue(name, element, out _, out VariableListSave? defaultLines);
            foreach (StateSave state in states.Where(item => item.GetVariableListSave(name) == null))
            {
                VariableListSave lines = defaultLines?.Clone() ?? new VariableListSave<string> { Type = "string" };
                lines.Name = name;
                lines.ValueAsIList = SelectedStateReferenceMerger.GetLinesToCopy(lines, state, setInCategory, getStoredNames(state));
                state.VariableLists.Add(lines);
                added.Add(new PropagatedVariable(state, name));
                writtenByFilledLines[state].UnionWith(SelectedStateReferenceMerger.GetVariablesWrittenBy(lines, state));
            }
        }

        variableNames.AddRange(writtenByFilledLines.Values.SelectMany(written => written));
        Dictionary<StateSave, Dictionary<string, object>> valuesFromLines = new Dictionary<StateSave, Dictionary<string, object>>();
        foreach (string name in variableNames.Distinct())
        {
            // A category's own selector in its own states is circular (GUM0003), so it never spreads.
            if (OwnCategorySelector.IsOwnSelector(element, states, name))
            {
                continue;
            }

            object? defaultValue = GetDefaultValue(name, element, out VariableSave? defaultVariable, out VariableListSave? defaultList);
            foreach (StateSave state in states)
            {
                VariableSave? existingVariable = state.GetVariableSave(name);
                // A value the same edit spread to the state is replaced by the one its new line gives.
                bool isWrittenByFilledLine = writtenByFilledLines[state].Contains(name);
                if ((existingVariable?.SetsValue == true && !isWrittenByFilledLine) || state.GetVariableListSave(name) != null)
                {
                    continue;
                }

                if (!valuesFromLines.TryGetValue(state, out Dictionary<string, object>? values))
                {
                    values = GetValuesFromLines(element, state);
                    valuesFromLines[state] = values;
                }
                if (values.TryGetValue(name, out object? valueFromLine))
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
                    newVariable.AssignValue(defaultValue);
                    newVariable.Name = name;
                    state.Variables.Add(newVariable);
                    added.Add(new PropagatedVariable(state, name));
                }
                else if (defaultVariable != null && existingVariable!.SetsValue == false)
                {
                    // A non-nullable entry with no value takes the default, as a new entry does.
                    object? value = existingVariable.Value;
                    if (value == null && VariableSave.IsNonNullableValueType(existingVariable.Type, defaultValue))
                    {
                        value = defaultValue;
                    }
                    existingVariable.AssignValue(value, knownValue: defaultValue);
                }
                else if (defaultVariable == null && defaultList != null)
                {
                    VariableListSave newList = defaultList.Clone();
                    newList.Name = name;
                    state.VariableLists.Add(newList);
                    added.Add(new PropagatedVariable(state, name));
                }
            }
        }
        return added;
    }

    // What the canvas shows for each variable a reference line writes in the state: the state's own lines, and those of
    // the default state for what the state does not set, read with the state's values. A line without a value is left out.
    private static Dictionary<string, object> GetValuesFromLines(ElementSave element, StateSave state)
    {
        Dictionary<string, object> values = new Dictionary<string, object>();
        StateSave shown = new SelectedStateReferenceMerger().Merge(element.GetDefaultStateOrThrow(), state);
        foreach (ReferenceRow row in SelectedStateReferenceMerger.GetRowsToEvaluate(element, shown, new[] { state }))
        {
            ElementSaveExtensions.VariableReferenceAssignmentResult result =
                ElementSaveExtensions.ApplyVariableReferencesOnSpecificOwner(row.Instance, row.Line, shown);
            if (result.VariableName != null && result.NewValue != null)
            {
                values[result.VariableName] = shown.GetValue(result.VariableName) ?? result.NewValue;
            }
        }
        return values;
    }

    // The value the state would be given for the variable or list if it did not set it.
    private static object? GetFillValue(ElementSave element, StateSave state, string name)
    {
        StateSave withoutIt = state.Clone();
        withoutIt.ParentContainer = element;
        withoutIt.Variables.RemoveAll(variable => variable.Name == name);
        return GetValuesFromLines(element, withoutIt).TryGetValue(name, out object? value) ? value : GetDefaultValue(name, element, out _, out _);
    }
}
