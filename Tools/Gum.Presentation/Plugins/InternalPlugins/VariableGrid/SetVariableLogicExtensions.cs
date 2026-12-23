using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Wireframe.Editors;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>Reactions to edits that write into a state directly, such as a canvas drag or an arrow-key nudge.</summary>
public static class SetVariableLogicExtensions
{
    /// <summary>
    /// Runs the reaction of a typed edit for each variable of <paramref name="state"/> that differs from
    /// <paramref name="before"/>, and saves <paramref name="element"/> and every element that follows it. The caller holds
    /// the undo lock and the save batch.
    /// </summary>
    public static void ReactToChangedVariables(this ISetVariableLogic setVariableLogic, ElementSave element, StateSave state,
        StateSave before, bool refresh)
    {
        foreach (VariableSave variable in state.Variables.ToList())
        {
            // The stored value: GetValue gives null for one that is stored but not set.
            object? oldValue = before.GetVariableSave(variable.Name)?.Value;
            if (StateValueComparer.DoValuesDiffer(oldValue, variable.Value))
            {
                setVariableLogic.PropertyValueChanged(variable.GetRootName(), oldValue,
                    element.GetInstance(variable.SourceObject), state, refresh, recordUndo: false, trySave: true);
            }
        }
    }
}
