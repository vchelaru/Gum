using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes.Variables;
using Gum.Wireframe.Editors;

namespace Gum.Wireframe;

/// <summary>
/// What a state held when a gesture that writes into it on every step (a canvas drag, a held arrow key) began, so the
/// end of the gesture can take back what it wrote without changing a value, and a canceled gesture all it wrote.
/// </summary>
public class GestureStartState
{
    private readonly StateSave _state;

    // Each state of the category, with a copy from before the gesture.
    private readonly Dictionary<StateSave, StateSave> _categoryStatesBefore;

    /// <summary>A copy of the state from before the gesture.</summary>
    public StateSave Before { get; }

    /// <param name="state">The state the gesture writes to.</param>
    /// <param name="category">The category <paramref name="state"/> is in, whose other states get a copy of each
    /// variable the gesture adds. Null for a Default state.</param>
    public GestureStartState(StateSave state, StateSaveCategory? category)
    {
        _state = state;
        Before = state.Clone();
        _categoryStatesBefore = new Dictionary<StateSave, StateSave>();
        foreach (StateSave categoryState in category?.States ?? Enumerable.Empty<StateSave>())
        {
            _categoryStatesBefore[categoryState] = categoryState.Clone();
        }
    }

    /// <summary>Puts back everything the state and the other states of its category held before the gesture.</summary>
    public void Restore()
    {
        Restore(_state, Before);
        foreach ((StateSave state, StateSave before) in _categoryStatesBefore)
        {
            Restore(state, before);
        }
    }

    private static void Restore(StateSave state, StateSave before)
    {
        // Cloned, so a later edit of the state does not change the copy.
        StateSave copy = before.Clone();
        state.Variables = copy.Variables;
        state.VariableLists = copy.VariableLists;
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
            if (otherState == state || !_categoryStatesBefore.TryGetValue(otherState, out StateSave? otherBefore))
            {
                continue;
            }
            foreach (string name in removedNames.Where(name =>
                otherBefore.Variables.All(variable => variable.Name != name) && otherBefore.GetVariableListSave(name) == null))
            {
                otherState.Variables.RemoveAll(variable => variable.Name == name);
                otherState.VariableLists.RemoveAll(variableList => variableList.Name == name);
            }
        }

        return removedNames.Count > 0 || wasAnyUnset;
    }
}
