using Gum.DataTypes;
using Gum.ToolStates;
using System.Linq;

namespace Gum.PropertyGridHelpers.Converters;

/// <summary>Which instances a drop-down of instance names leaves out.</summary>
internal static class RowInstances
{
    /// <summary>
    /// Whether a row of <paramref name="rowInstance"/> edits <paramref name="candidate"/>: it is that instance, or both
    /// are selected. A row behind an exposed name belongs to an instance inside a component, which is not selected.
    /// </summary>
    /// <param name="rowInstance">The instance that has the row's variable; null when only the selection tells.</param>
    public static bool IsEditedWith(this ISelectedState selectedState, InstanceSave? rowInstance, InstanceSave candidate)
    {
        bool IsSelected(InstanceSave instance) =>
            instance == selectedState.SelectedInstance || selectedState.SelectedInstances.Contains(instance);

        return candidate == rowInstance || ((rowInstance == null || IsSelected(rowInstance)) && IsSelected(candidate));
    }
}
