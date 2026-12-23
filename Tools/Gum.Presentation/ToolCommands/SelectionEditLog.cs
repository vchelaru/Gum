using Gum.DataTypes;
using Gum.Diagnostics;
using Gum.ToolStates;
using System.Collections.Generic;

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
                : elementCommands.ShouldSkipDraggingMovementOn(instance) ? "moves with its selected parent"
                : null;
            parts.Add(whyNot == null
                ? $"{instance.ParentContainer!.Name}/{selectedState.GetStateFor(instance.ParentContainer)?.Name}: {instance.Name}"
                : $"skipped {instance.Name} ({whyNot})");
        }
        if (parts.Count == 0)
        {
            parts.Add($"{selectedState.SelectedElement?.Name}/{selectedState.SelectedStateSave?.Name}: the element itself");
        }
        ToolLog.Write(stage, detail: string.Join("; ", parts));
    }
}
