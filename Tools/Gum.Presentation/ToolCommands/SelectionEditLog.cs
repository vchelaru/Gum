using Gum.Converters;
using Gum.DataTypes;
using Gum.Diagnostics;
using Gum.ProjectServices.Editing;
using Gum.ToolStates;
using Gum.Wireframe;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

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
                $"{instance.ParentContainer!.Name}/{selectedState.GetStateFor(instance.ParentContainer)?.Name}: {instance.Name}{DescribeLocks(instance)}{DescribeRotation(instance)}");
        }
        if (parts.Count == 0)
        {
            parts.Add($"{selectedState.SelectedElement?.Name}/{selectedState.SelectedStateSave?.Name}: the element itself{DescribeLocks(null)}");
        }
        ToolLog.Write(stage, detail: string.Join("; ", parts));

        // Inside a rotated parent only.
        string DescribeRotation(InstanceSave instance)
        {
            Vector2 right = elementCommands.GetPositionChange(instance, 1, 0);
            Vector2 down = elementCommands.GetPositionChange(instance, 0, 1);
            return right.Y == 0 && down.X == 0 && right.X >= 0 && down.Y >= 0
                ? ""
                : $" (rotated parent: 1 right adds X {right.X:0.###}, Y {right.Y:0.###}; 1 down adds X {down.X:0.###}, Y {down.Y:0.###})";
        }

        string DescribeLocks(InstanceSave? instance)
        {
            VariableLocks? locks = selectedState.GetVariableLocks(instance);
            return string.Concat(new[] { "X", "Y" }.Select(name => locks?.Find(name) is { } found ? $" ({name} stays: {found.Describe()})" : ""));
        }
    }

    /// <summary>
    /// Writes one line with the values a resize left. <paramref name="gridSize"/> is null when snap to grid is off.
    /// </summary>
    public static void WriteResize(string side, int? gridSize, ISelectedState selectedState, IEnumerable<GraphicalUiElement> visuals)
    {
        if (!ToolLog.IsEnabled)
        {
            return;
        }

        IEnumerable<string> parts = visuals.Select(visual =>
            $"{visual.Name} X {visual.X}, Y {visual.Y}, Width {visual.Width} {visual.WidthUnits}, Height {visual.Height} {visual.HeightUnits}" +
            (visual.Tag is InstanceSave { Locked: true } ? " (skipped, locked)" : "") +
            (gridSize != null && !(visual.XUnits.GetIsPixelBased() && visual.WidthUnits.GetIsPixelBased()) ? " (X and Width not in pixels, not snapped)" : "") +
            (gridSize != null && !(visual.YUnits.GetIsPixelBased() && visual.HeightUnits.GetIsPixelBased()) ? " (Y and Height not in pixels, not snapped)" : ""));
        ToolLog.Write("edit.resize", detail:
            $"{selectedState.SelectedElement?.Name}/{selectedState.SelectedStateSave?.Name}, {side}, snap to grid {gridSize?.ToString() ?? "off"}: {string.Join("; ", parts)}");
    }
}
