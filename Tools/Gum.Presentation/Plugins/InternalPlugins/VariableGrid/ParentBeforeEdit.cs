using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using System.Collections.Generic;
using System.Linq;
using ToolsUtilities;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// An instance's stored Parent values before the Variables tab writes one. The setter and the plugins refuse a
/// parent after it is written, and put back only its value in one state; this restores every state exactly.
/// </summary>
internal class ParentBeforeEdit
{
    private readonly List<(StateSave State, VariableSave? Stored)> _states;

    /// <summary>The element the Parent is stored in.</summary>
    public ElementSave Element { get; }

    /// <summary>The state the Parent is written in.</summary>
    public StateSave EditedState { get; }

    /// <summary>The qualified name, such as "Front.Parent".</summary>
    public string VariableName { get; }

    /// <summary>The parent now stored in the edited state; null when there is none, or an empty one.</summary>
    public string? CurrentValue =>
        EditedState.GetVariableSave(VariableName)?.Value is string { Length: > 0 } value and not "<NONE>" ? value : null;

    public ParentBeforeEdit(ElementSave element, StateSave editedState, string variableName)
    {
        Element = element;
        VariableName = variableName;
        EditedState = editedState;
        // An edit of a category's state also adds the variable to the category's other states.
        _states = element.AllStates
            .Select(state => (state, state.GetVariableSave(variableName)?.Clone()))
            .ToList();
    }

    /// <summary>The log line for the edit: the parent written, and why it was refused.</summary>
    public string Describe(string? written, bool isRefused, GeneralResponse response)
    {
        string parent = written == null ? "<NONE>" : $"\"{written}\"";
        if (!isRefused)
        {
            return $"{Element.Name}: {VariableName} set to {parent} in {EditedState.Name}";
        }
        string? reason = response.Message;
        if (response.Succeeded)
        {
            InstanceSave? instance = VariableBehindName.FindInstance(Element, VariableSave.GetSourceObject(VariableName));
            reason = (instance == null ? null : new ParentRule().GetWhyCannotContain(instance, VariableSave.GetRootName(VariableName), EditedState, written))
                ?? "a plugin put the old parent back";
        }
        return $"{Element.Name}: {VariableName} refused {parent} in {EditedState.Name}: {reason}";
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
