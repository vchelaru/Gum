using System.Collections.Generic;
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
    private readonly VariableSave? _variable;
    private readonly VariableSave? _original;

    /// <summary>Captures <paramref name="state"/> before <paramref name="variableName"/> is written into it.</summary>
    public StateBeforeEdit(StateSave state, string variableName)
    {
        _state = state;
        _variables = new List<VariableSave>(state.Variables);
        _variable = state.GetVariableSave(variableName);
        _original = _variable?.Clone();
    }

    /// <summary>Puts the state's variables back.</summary>
    public void Restore()
    {
        _state.Variables.Clear();
        _state.Variables.AddRange(_variables);
        if (_variable == null || _original == null)
        {
            return;
        }
        // Everything StateSave.SetValue writes, on the same object, because the grid and the selection can hold it.
        _variable.Name = _original.Name;
        _variable.ExposedAsName = _original.ExposedAsName;
        _variable.Type = _original.Type;
        _variable.Value = _original.Value;
        _variable.SetsValue = _original.SetsValue;
        _variable.IsFile = _original.IsFile;
        _variable.IsFont = _original.IsFont;
        _variable.ShaderParameter = _original.ShaderParameter;
    }
}
