using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes.Variables;
using Gum.Wireframe.Editors;

namespace Gum.Wireframe;

/// <summary>
/// What a state held when a gesture that writes into it on every step (a canvas drag, a held arrow key) began, so the
/// end of the gesture can take back what it wrote without changing a value.
/// </summary>
public class GestureStartState
{
    // The variable names each state of the category had.
    private readonly Dictionary<StateSave, HashSet<string>> _categoryVariableNames;

    /// <summary>A copy of the state from before the gesture.</summary>
    public StateSave Before { get; }

    /// <param name="state">The state the gesture writes to.</param>
    /// <param name="category">The category <paramref name="state"/> is in, whose other states get a copy of each
    /// variable the gesture adds. Null for a Default state.</param>
    public GestureStartState(StateSave state, StateSaveCategory? category)
    {
        Before = state.Clone();
        _categoryVariableNames = new Dictionary<StateSave, HashSet<string>>();
        foreach (StateSave categoryState in category?.States ?? Enumerable.Empty<StateSave>())
        {
            _categoryVariableNames[categoryState] = categoryState.Variables.Select(variable => variable.Name)
                .Concat(categoryState.VariableLists.Select(variableList => variableList.Name))
                .ToHashSet();
        }
    }

    /// <summary>
    /// Takes back what the gesture wrote to <paramref name="state"/> without changing a value: a variable that was
    /// absent or not set and now holds null or the value the state would inherit anyway. Category propagation copied
    /// each added one into the other states of <paramref name="category"/>, so a copy those states did not have goes
    /// too. Returns whether anything was taken back.
    /// </summary>
    public bool RemoveVariablesAddedWithoutChange(StateSave state, StateSaveCategory? category)
    {
        List<string> removedNames = new List<string>();
        bool wasAnyUnset = false;

        foreach (VariableSave variable in state.Variables.ToList())
        {
            VariableSave? before = Before.GetVariableSave(variable.Name);
            if (before != null && (before.SetsValue || !variable.SetsValue))
            {
                continue;
            }
            int index = state.Variables.IndexOf(variable);
            state.Variables.RemoveAt(index);
            // With the variable out of the state, this is the value the state inherits.
            object? inheritedValue = state.GetValueRecursive(variable.Name);
            bool isChanged = variable.Value != null && StateValueComparer.DoValuesDiffer(variable.Value, inheritedValue);
            if (before != null)
            {
                state.Variables.Insert(index, variable);
                if (!isChanged)
                {
                    // An exposed variable with no value of its own stays, as exposed as it was.
                    variable.Value = before.Value;
                    variable.SetsValue = false;
                    wasAnyUnset = true;
                }
            }
            else if (isChanged)
            {
                state.Variables.Insert(index, variable);
            }
            else
            {
                removedNames.Add(variable.Name);
            }
        }

        foreach (VariableListSave variableList in state.VariableLists.ToList())
        {
            if (Before.GetVariableListSave(variableList.Name) != null)
            {
                continue;
            }
            int index = state.VariableLists.IndexOf(variableList);
            state.VariableLists.RemoveAt(index);
            IList? inheritedList = state.GetVariableListRecursive(variableList.Name)?.ValueAsIList;
            if (StateValueComparer.DoValuesDiffer(variableList.ValueAsIList, inheritedList))
            {
                state.VariableLists.Insert(index, variableList);
            }
            else
            {
                removedNames.Add(variableList.Name);
            }
        }

        foreach (StateSave otherState in category?.States ?? Enumerable.Empty<StateSave>())
        {
            if (otherState == state || !_categoryVariableNames.TryGetValue(otherState, out HashSet<string>? names))
            {
                continue;
            }
            foreach (string name in removedNames.Where(name => !names.Contains(name)))
            {
                otherState.Variables.RemoveAll(variable => variable.Name == name);
                otherState.VariableLists.RemoveAll(variableList => variableList.Name == name);
            }
        }

        return removedNames.Count > 0 || wasAnyUnset;
    }
}
