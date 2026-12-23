using Gum.DataTypes;
using Gum.DataTypes.Variables;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// An instance's stored Parent values before the Variables tab writes one. The setter and the plugins refuse a
/// parent after it is written, and put back only its value in one state; this restores every state exactly.
/// </summary>
internal class ParentBeforeEdit
{
    private readonly StateSave _editedState;
    private readonly List<(StateSave State, VariableSave? Stored)> _states;

    /// <summary>The element the Parent is stored in.</summary>
    public ElementSave Element { get; }

    /// <summary>The qualified name, such as "Front.Parent".</summary>
    public string VariableName { get; }

    /// <summary>The parent now stored in the edited state; null when there is none.</summary>
    public string? CurrentValue =>
        _editedState.GetVariableSave(VariableName)?.Value is string { Length: > 0 } value and not "<NONE>" ? value : null;

    public ParentBeforeEdit(ElementSave element, StateSave editedState, string variableName)
    {
        Element = element;
        VariableName = variableName;
        _editedState = editedState;
        // An edit of a category's state also adds the variable to the category's other states.
        _states = element.AllStates
            .Select(state => (state, state.GetVariableSave(variableName)?.Clone()))
            .ToList();
    }

    /// <summary>Puts each state's variable back, or removes it where none was stored.</summary>
    public void Restore()
    {
        foreach ((StateSave state, VariableSave? stored) in _states)
        {
            if (stored == null)
            {
                state.Variables.RemoveAll(variable => variable.Name == VariableName);
            }
            else if (state.GetVariableSave(VariableName) is { } current)
            {
                current.Value = stored.Value;
                current.SetsValue = stored.SetsValue;
            }
        }
    }
}
