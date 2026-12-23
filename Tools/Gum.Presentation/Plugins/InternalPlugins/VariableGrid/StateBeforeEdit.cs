using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes.Variables;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// The variables a state holds before an edit writes one of them, so an edit that is canceled or rejected can put the
/// state back exactly: a variable that was not stored is gone again, and one that was has its value back.
/// </summary>
public class StateBeforeEdit
{
    private readonly StateSave _state;
    private readonly List<VariableSave> _variables;

    /// <summary>Captures <paramref name="state"/> before <paramref name="variableName"/> is written into it.</summary>
    public StateBeforeEdit(StateSave state, string variableName)
    {
        _state = state;
        VariableSave? edited = state.GetVariableSave(variableName);
        // The write changes the variable's own object, so a copy stands in for it.
        _variables = state.Variables.Select(variable => variable == edited ? variable.Clone() : variable).ToList();
    }

    /// <summary>Puts the state's variables back, in their order.</summary>
    public void Restore()
    {
        _state.Variables.Clear();
        _state.Variables.AddRange(_variables);
    }
}
