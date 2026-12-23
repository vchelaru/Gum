using Gum.DataTypes;
using Gum.Diagnostics;
using Gum.ProjectServices.Editing;
using Gum.ToolStates;
using System.Collections.Generic;
using System.Linq;

namespace Gum.ToolCommands;

/// <summary>
/// The diagnostic log's lines for an edit of the selected instances: the element and state each one is
/// written in, or why it is left alone.
/// </summary>
internal static class SelectionEditLog
{
    /// <summary>Writes one line for a move under <paramref name="stage"/>. Call it once per gesture, never per frame.</summary>
    public static void WriteMove(string stage, ISelectedState selectedState, IElementCommands elementCommands)
    {
        if (!ToolLog.IsEnabled)
        {
            return;
        }

        List<string> parts = new List<string>();
        foreach (InstanceSave instance in selectedState.SelectedInstances)
        {
            string? whyNot = instance.ParentContainer == null ? "a behavior's instance has no position"
                : instance.Locked ? "locked"
                : new[] { "X", "Y" }.All(name => elementCommands.ShouldSkipDraggingMovementOn(instance, name)) ? "moves with its selected parent"
                : null;
            whyNot = whyNot == null ? null : $"skipped {instance.Name} ({whyNot})";
            parts.Add(whyNot ??
                $"{instance.ParentContainer!.Name}/{selectedState.GetStateFor(instance.ParentContainer)?.Name}: {instance.Name}{DescribeLocks(instance)}");
        }
        if (parts.Count == 0)
        {
            parts.Add($"{selectedState.SelectedElement?.Name}/{selectedState.SelectedStateSave?.Name}: the element itself{DescribeLocks(null)}");
        }
        ToolLog.Write(stage, detail: string.Join("; ", parts));

        string DescribeLocks(InstanceSave? instance)
        {
            VariableLocks? locks = selectedState.GetVariableLocks(instance);
            return string.Concat(new[] { "X", "Y" }.Select(name => locks?.Find(name) is { } found ? $" ({name} stays: {found.Describe()})" : ""));
        }
    }
}
