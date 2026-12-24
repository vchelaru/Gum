using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Managers;
using Gum.ToolStates;
using System;
using System.Collections.Generic;
using System.Linq;
using ToolsUtilities;

namespace Gum.Undo;

/// <summary>
/// The behavior side of undo: whole-behavior clone baselines, an <see cref="FileManager.AreSaveObjectsEqual"/> diff,
/// and a wholesale apply. Steps go into the project's one <see cref="UndoHistory"/>, which <see cref="UndoManager"/> owns.
/// </summary>
public class BehaviorUndoStrategy
{
    private readonly ISelectedState _selectedState;
    private readonly IUndoRenameLogic _renameLogic;
    private readonly Func<bool> _areUndoLocksActive;

    // The baseline of each behavior that may change before the next record: the selected one, those of the selected
    // instances, and any a caller named with CaptureBaseline(behavior).
    private readonly Dictionary<BehaviorSave, Baseline> _baselines = new Dictionary<BehaviorSave, Baseline>();

    // A copy of a behavior, and the category and state selected in it.
    private readonly record struct Baseline(BehaviorSave Copy, (string? CategoryName, string? StateName) SelectedState);

    public BehaviorUndoStrategy(ISelectedState selectedState,
        IUndoRenameLogic renameLogic,
        Func<bool> areUndoLocksActive)
    {
        _selectedState = selectedState;
        _renameLogic = renameLogic;
        _areUndoLocksActive = areUndoLocksActive;
    }

    /// <summary>Starts over with the selected behavior's baseline. A no-op while undo locks are held.</summary>
    public void CaptureSelectionBaseline()
    {
        if (_areUndoLocksActive())
        {
            return;
        }

        _baselines.Clear();
        if (_selectedState.SelectedBehavior is { } behavior)
        {
            CaptureBaseline(behavior);
        }

        // The Variables tab edits every selected instance, and those can live in other behaviors.
        foreach (BehaviorInstanceSave instance in _selectedState.SelectedInstances.OfType<BehaviorInstanceSave>())
        {
            if (ObjectFinder.Self.GetBehaviorContainerOf(instance) is { } owner)
            {
                CaptureBaseline(owner);
            }
        }
    }

    /// <inheritdoc cref="IUndoManager.RecordBehaviorState(BehaviorSave)"/>
    public void CaptureBaseline(BehaviorSave behavior)
    {
        if (!_baselines.ContainsKey(behavior))
        {
            _baselines[behavior] = new Baseline(CloneBehavior(behavior), GetSelectedStateNames(behavior));
        }
    }

    private (string? CategoryName, string? StateName) GetSelectedStateNames(BehaviorSave behavior) =>
        _selectedState.SelectedBehavior == behavior
            ? (_selectedState.SelectedStateCategorySave?.Name, _selectedState.SelectedStateSave?.Name)
            : (null, null);

    /// <summary>Adds a step for each baseline behavior that changed, then starts over with the selected behavior's baseline.</summary>
    public void CollectSteps(List<HistoryAction> steps)
    {
        foreach (KeyValuePair<BehaviorSave, Baseline> pair in _baselines)
        {
            BehaviorSave behavior = pair.Key;
            if (!FileManager.AreSaveObjectsEqual(pair.Value.Copy, behavior))
            {
                HistoryAction step = new HistoryAction
                {
                    Behavior = behavior,
                    BehaviorUndoState = pair.Value.Copy,
                    BehaviorRedoState = CloneBehavior(behavior),
                    BehaviorStateBeforeEdit = pair.Value.SelectedState,
                    BehaviorStateAfterEdit = GetSelectedStateNames(behavior),
                };
                step.Description = GetBehaviorActionDescription(step);
                steps.Add(step);
            }
        }
        CaptureSelectionBaseline();
    }

    /// <summary>Restores <paramref name="step"/>'s behavior as undo (or redo) leaves it.</summary>
    public void Restore(HistoryAction step, bool isUndo)
    {
        BehaviorSave behavior = step.Behavior!;
        ApplyBehaviorSnapshot((isUndo ? step.BehaviorUndoState : step.BehaviorRedoState)!, behavior);
        if (_selectedState.SelectedBehavior == behavior)
        {
            ReselectRestoredState(behavior, step);
        }
    }

    /// <summary>
    /// Why <paramref name="step"/>'s behavior can't get its other name back, or null when it can: the file is named after
    /// the behavior, so renaming to a name another behavior of <paramref name="project"/> has would overwrite its file.
    /// </summary>
    public static string? WhyCannotRestore(HistoryAction step, bool isUndo, GumProjectSave project)
    {
        string? name = (isUndo ? step.BehaviorUndoState : step.BehaviorRedoState)?.Name;
        if (step.Behavior == null || name == step.Behavior.Name)
        {
            return null;
        }
        BehaviorSave? other = project.Behaviors.FirstOrDefault(behavior =>
            behavior != step.Behavior && string.Equals(behavior.Name, name, StringComparison.OrdinalIgnoreCase));
        string action = isUndo ? "undo" : "redo";
        return other == null ? null : $"Can't {action} the rename: a behavior named {other.Name} exists. Rename or delete it, then {action} again.";
    }

    // The restore replaced the behavior's categories and states with copies, so the selected one is stale.
    private void ReselectRestoredState(BehaviorSave behavior, HistoryAction step)
    {
        bool isSelected = new[] { step.BehaviorStateBeforeEdit, step.BehaviorStateAfterEdit, GetSelectedStateNames(behavior) }
            .Any(names => UndoStateHelper.TrySelectState(_selectedState, behavior, names.CategoryName, names.StateName));
        if (!isSelected)
        {
            _selectedState.SelectedStateSave = null;
            _selectedState.SelectedStateCategorySave = null;
        }
    }

    private void ApplyBehaviorSnapshot(BehaviorSave snapshot, BehaviorSave target)
    {
        // A copy, so undoing or redoing the same step again finds its snapshot unchanged.
        snapshot = CloneBehavior(snapshot);

        target.Categories.Clear();
        foreach (var category in snapshot.Categories)
        {
            target.Categories.Add(category);
        }

        UndoStateHelper.SetStateContentsFrom(target.RequiredVariables, snapshot.RequiredVariables);

        target.RequiredInstances.Clear();
        foreach (var instance in snapshot.RequiredInstances)
        {
            target.RequiredInstances.Add(instance);
        }

        // Every other field BehaviorSave serializes, so a change to one undoes like the rest (#7019).
        target.FormsProperties.Clear();
        target.FormsProperties.AddRange(snapshot.FormsProperties);
        target.ToolOnlyVariableReferences.Clear();
        target.ToolOnlyVariableReferences.AddRange(snapshot.ToolOnlyVariableReferences);
        target.RequiredAnimations.Clear();
        target.RequiredAnimations.AddRange(snapshot.RequiredAnimations);
        target.DefaultImplementation = snapshot.DefaultImplementation;

        // Last: renaming also renames what names the behavior (element references, the project's
        // reference, the file), and saves it with the contents restored above.
        if (target.Name != snapshot.Name)
        {
            _renameLogic.RenameBehavior(target, snapshot.Name);
        }
    }

    private static BehaviorSave CloneBehavior(BehaviorSave behavior)
    {
        return FileManager.CloneSaveObject(behavior);
    }

    public void Clear() => _baselines.Clear();

    /// <summary>
    /// The behavior in <paramref name="reloaded"/>, the same project reopened, that takes over <paramref name="old"/>'s
    /// steps: the one of the same name, when the reload left it unchanged; else null. Only behaviors still in
    /// <paramref name="previous"/> carry over: one a reload from disk replaced left its steps behind, and would match the
    /// same reloaded behavior as its replacement.
    /// </summary>
    public static BehaviorSave? FindUnchangedMatch(BehaviorSave old, GumProjectSave previous, GumProjectSave reloaded)
    {
        if (!previous.Behaviors.Contains(old))
        {
            return null;
        }
        BehaviorSave? match = reloaded.Behaviors.FirstOrDefault(behavior => behavior.Name == old.Name);
        return match != null && AreEqual(old, match) ? match : null;
    }

    /// <summary>
    /// Builds the History-tab description for a behavior step by diffing its before and after copies.
    /// </summary>
    public static string GetBehaviorActionDescription(HistoryAction action)
    {
        var before = action.BehaviorUndoState!;
        var after = action.BehaviorRedoState;

        if (after == null)
        {
            return "Behavior change";
        }

        var parts = new List<string>();

        if (before.Name != after.Name)
        {
            parts.Add($"Rename behavior: \"{before.Name}\" to \"{after.Name}\"");
        }

        var beforeCategoryNames = before.Categories.Select(c => c.Name).ToHashSet();
        var afterCategoryNames = after.Categories.Select(c => c.Name).ToHashSet();

        var addedCategoryNames = afterCategoryNames.Except(beforeCategoryNames).ToList();
        var removedCategoryNames = beforeCategoryNames.Except(afterCategoryNames).ToList();

        if (addedCategoryNames.Count > 0)
        {
            parts.Add($"Add categories: {string.Join(", ", addedCategoryNames)}");
        }
        if (removedCategoryNames.Count > 0)
        {
            parts.Add($"Remove categories: {string.Join(", ", removedCategoryNames)}");
        }

        var addedStateNames = new List<string>();
        var removedStateNames = new List<string>();
        foreach (var afterCategory in after.Categories)
        {
            var beforeCategory = before.Categories.FirstOrDefault(c => c.Name == afterCategory.Name);
            if (beforeCategory == null)
            {
                continue;
            }

            var beforeStateNames = beforeCategory.States.Select(s => s.Name).ToHashSet();
            var afterStateNames = afterCategory.States.Select(s => s.Name).ToHashSet();

            addedStateNames.AddRange(afterStateNames.Except(beforeStateNames));
            removedStateNames.AddRange(beforeStateNames.Except(afterStateNames));
        }

        if (addedStateNames.Count > 0)
        {
            parts.Add($"Add states: {string.Join(", ", addedStateNames)}");
        }
        if (removedStateNames.Count > 0)
        {
            parts.Add($"Remove states: {string.Join(", ", removedStateNames)}");
        }

        var beforeInstanceNames = before.RequiredInstances.Select(i => i.Name).ToHashSet();
        var afterInstanceNames = after.RequiredInstances.Select(i => i.Name).ToHashSet();

        var addedInstanceNames = afterInstanceNames.Except(beforeInstanceNames).ToList();
        var removedInstanceNames = beforeInstanceNames.Except(afterInstanceNames).ToList();

        if (addedInstanceNames.Count > 0)
        {
            parts.Add($"Add instances: {string.Join(", ", addedInstanceNames)}");
        }
        if (removedInstanceNames.Count > 0)
        {
            parts.Add($"Remove instances: {string.Join(", ", removedInstanceNames)}");
        }
        foreach (BehaviorInstanceSave instance in after.RequiredInstances)
        {
            BehaviorInstanceSave? beforeInstance = before.RequiredInstances.FirstOrDefault(i => i.Name == instance.Name);
            if (beforeInstance != null && beforeInstance.BaseType != instance.BaseType)
            {
                parts.Add($"Change Base Type of {instance.Name}: {beforeInstance.BaseType} to {instance.BaseType}");
            }
        }

        return parts.Count > 0 ? string.Join("\n    ", parts) : "Behavior change";
    }

    /// <summary>Whether two behaviors hold the same contents, compared as <see cref="ElementUndoStrategy.AreEqual"/> does.</summary>
    public static bool AreEqual(BehaviorSave first, BehaviorSave second) =>
        FileManager.AreSaveObjectsEqual(CloneBehavior(first), CloneBehavior(second));
}
