using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ToolStates;

namespace Gum.Undo;

internal static class UndoStateHelper
{
    /// <summary>
    /// Selects the state of <paramref name="container"/> with these names, or the category when
    /// <paramref name="stateName"/> is empty. Returns false, changing nothing, when the container has neither.
    /// </summary>
    public static bool TrySelectState(ISelectedState selectedState, IStateContainer container, string? categoryName, string? stateName)
    {
        StateSaveCategory? category = string.IsNullOrEmpty(categoryName)
            ? null
            : container.Categories.FirstOrDefault(item => item.Name == categoryName);
        if (category == null && !string.IsNullOrEmpty(categoryName))
        {
            return false;
        }

        if ((category?.States ?? container.UncategorizedStates).FirstOrDefault(item => item.Name == stateName) is { } state)
        {
            selectedState.SelectedStateSave = state;
            return true;
        }
        if (category != null && string.IsNullOrEmpty(stateName))
        {
            selectedState.SelectedStateCategorySave = category;
            return true;
        }
        return false;
    }

    // Copies a state's name, variables, and variable lists onto another state. This was the tool-only
    // StateSave.SetFrom extension; it moved into the headless layer along with UndoManager (ADR-0005
    // Phase 3) since UndoManager was its only caller. FixEnumerations is called unconditionally,
    // matching the tool's prior behavior (the extension guarded it with #if GUM, and GUM is defined in
    // the tool build). Shared by ElementUndoStrategy (applying state variables) and BehaviorUndoStrategy
    // (applying a behavior's RequiredVariables).
    public static void SetStateContentsFrom(StateSave stateSave, StateSave otherStateSave)
    {
        stateSave.Name = otherStateSave.Name;

        stateSave.Variables.Clear();
        stateSave.VariableLists.Clear();

        foreach (VariableSave variable in otherStateSave.Variables)
        {
            stateSave.Variables.Add(variable.Clone());
        }

        foreach (VariableListSave variableList in otherStateSave.VariableLists)
        {
            stateSave.VariableLists.Add(variableList.Clone());
        }

        stateSave.FixEnumerations();
    }
}
