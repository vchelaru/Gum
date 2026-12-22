using System;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using ToolsUtilities;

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
    /// the default state (or the type) gives it, and marks an existing unset entry as setting its value.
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
    /// edit added a state or changed a state's variables since <paramref name="before"/> was copied. The tool calls it
    /// when it records or saves an edit, <c>gumcli edit</c> after each operation, so no edit has to call it itself and
    /// selecting a state adds nothing.
    /// </summary>
    /// <param name="element">The edited element.</param>
    /// <param name="before">A copy of the element's categories from before the edit.</param>
    /// <returns>The variables that were added.</returns>
    IReadOnlyList<PropagatedVariable> CompleteEditedCategories(ElementSave element, IReadOnlyList<StateSaveCategory> before);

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
    public IReadOnlyList<PropagatedVariable> PropagateAllVariablesInCategory(ElementSave element, StateSaveCategory category)
    {
        // Tools and hand-edited files leave variables set in only some states, so take the union
        // of every state's names, not just the first state's.
        List<PropagatedVariable> added = new List<PropagatedVariable>();
        foreach (string name in GetIncompleteNames(category))
        {
            added.AddRange(PropagateVariablesInCategory(name, element, category.States));
        }
        return added;
    }

    // The variables and lists that some states of the category set and others don't.
    private static List<string> GetIncompleteNames(StateSaveCategory category)
    {
        HashSet<string> names = new HashSet<string>();
        foreach (StateSave state in category.States)
        {
            foreach (VariableSave variable in state.Variables)
            {
                names.Add(variable.Name);
            }
            foreach (VariableListSave variableList in state.VariableLists)
            {
                names.Add(variableList.Name);
            }
        }

        return names
            .Where(name => category.States.Any(state =>
                state.GetVariableSave(name)?.SetsValue != true && state.GetVariableListSave(name) == null))
            .ToList();
    }

    /// <inheritdoc/>
    public IReadOnlyList<PropagatedVariable> CompleteEditedCategories(ElementSave element, IReadOnlyList<StateSaveCategory> before)
    {
        List<PropagatedVariable> added = new List<PropagatedVariable>();
        for (int i = 0; i < element.Categories.Count; i++)
        {
            StateSaveCategory category = element.Categories[i];
            // Checked first because it is cheap and nearly every category is complete.
            if (GetIncompleteNames(category).Count > 0 &&
                WasEdited(category, FindBefore(before, item => item.Name, category.Name, i, element.Categories.Count)))
            {
                added.AddRange(PropagateAllVariablesInCategory(element, category));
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

    private static bool WasEdited(StateSaveCategory category, StateSaveCategory? before)
    {
        if (before == null)
        {
            return true;
        }
        for (int i = 0; i < category.States.Count; i++)
        {
            StateSave state = category.States[i];
            StateSave? stateBefore = FindBefore(before.States, item => item.Name, state.Name, i, category.States.Count);
            if (stateBefore == null ||
                !FileManager.AreSaveObjectsEqual(stateBefore.Variables, state.Variables) ||
                !FileManager.AreSaveObjectsEqual(stateBefore.VariableLists, state.VariableLists))
            {
                return true;
            }
        }
        return false;
    }

    // A rename keeps the position and changes no value, so it does not count as an edit.
    private static T? FindBefore<T>(IReadOnlyList<T> before, Func<T, string> getName, string name, int index, int countNow)
        where T : class =>
        before.FirstOrDefault(item => getName(item) == name) ?? (before.Count == countNow ? before[index] : null);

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

    /// <inheritdoc/>
    public IReadOnlyList<PropagatedVariable> PropagateVariablesInCategory(string memberName, ElementSave element, IList<StateSave> states)
    {
        List<PropagatedVariable> added = new List<PropagatedVariable>();

        // A category's own selector in its own states is circular (GUM0003), so it never spreads.
        if (OwnCategorySelector.IsOwnSelector(element, states, memberName))
        {
            return added;
        }

        var defaultState = element.GetDefaultStateOrThrow();
        var defaultVariable = defaultState.GetVariableSave(memberName);
        if (defaultVariable == null)
        {
            defaultVariable = defaultState.GetVariableRecursive(memberName);
        }
        if (defaultVariable == null)
        {
            defaultVariable = ObjectFinder.Self.GetRootVariable(memberName, element);
        }
        var defaultVariableList = defaultState.GetVariableListSave(memberName);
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

        var defaultValue = defaultVariable?.Value ?? defaultVariableList?.ValueAsIList;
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

        foreach (var state in states)
        {
            if (defaultVariable != null)
            {
                var existingVariable = state.GetVariableSave(memberName);
                if (existingVariable == null)
                {
                    VariableSave newVariable = defaultVariable.Clone();
                    newVariable.AssignValue(defaultValue);
                    newVariable.Name = memberName;
                    state.Variables.Add(newVariable);
                    added.Add(new PropagatedVariable(state, memberName));
                }
                else if (existingVariable.SetsValue == false)
                {
                    // A non-nullable entry with no value takes the default, as a new entry does.
                    object? value = existingVariable.Value;
                    if (value == null && VariableSave.IsNonNullableValueType(existingVariable.Type, defaultValue))
                    {
                        value = defaultValue;
                    }
                    existingVariable.AssignValue(value, knownValue: defaultValue);
                }
            }
            else if (defaultVariableList != null)
            {
                if (state.GetVariableListSave(memberName) == null)
                {
                    var newVariableList = defaultVariableList.Clone();
                    newVariableList.Name = memberName;
                    state.VariableLists.Add(newVariableList);
                    added.Add(new PropagatedVariable(state, memberName));
                }
            }
        }

        return added;
    }
}
