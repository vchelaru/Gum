using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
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
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly IMessenger _messenger;
    private readonly IUndoRenameLogic _renameLogic;
    private readonly IUndoPluginNotifier _pluginNotifier;
    private readonly Func<bool> _areUndoLocksActive;
    private readonly Action<UndoOperation> _raiseUndosChanged;

    // The baseline of each behavior that may change before the next record: the selected one, and any a caller named
    // with CaptureBaseline(behavior).
    private readonly Dictionary<BehaviorSave, BehaviorSave> _baselines = new Dictionary<BehaviorSave, BehaviorSave>();

    public BehaviorUndoStrategy(ISelectedState selectedState,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        IMessenger messenger,
        IUndoRenameLogic renameLogic,
        IUndoPluginNotifier pluginNotifier,
        Func<bool> areUndoLocksActive,
        Action<UndoOperation> raiseUndosChanged)
    {
        _selectedState = selectedState;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _messenger = messenger;
        _renameLogic = renameLogic;
        _pluginNotifier = pluginNotifier;
        _areUndoLocksActive = areUndoLocksActive;
        _raiseUndosChanged = raiseUndosChanged;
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
            _baselines[behavior] = CloneBehavior(behavior);
        }
    }

    /// <inheritdoc cref="IUndoManager.RecordBehaviorState(BehaviorSave)"/>
    public void CaptureBaseline(BehaviorSave behavior)
    {
        if (!_baselines.ContainsKey(behavior))
        {
            _baselines[behavior] = CloneBehavior(behavior);
        }
    }

    /// <summary>Adds a step for each baseline behavior that changed, then starts over with the selected behavior's baseline.</summary>
    public void CollectSteps(List<HistoryAction> steps)
    {
        foreach (KeyValuePair<BehaviorSave, BehaviorSave> pair in _baselines)
        {
            BehaviorSave behavior = pair.Key;
            if (!FileManager.AreSaveObjectsEqual(pair.Value, behavior))
            {
                HistoryAction step = new HistoryAction
                {
                    Behavior = behavior,
                    BehaviorUndoState = pair.Value,
                    BehaviorRedoState = CloneBehavior(behavior),
                };
                step.Description = GetBehaviorActionDescription(step);
                steps.Add(step);
            }
        }
        CaptureSelectionBaseline();
    }

    /// <summary>Restores <paramref name="step"/>'s behavior as undo (or redo) leaves it.</summary>
    public void Apply(HistoryAction step, bool isUndo)
    {
        BehaviorSave behavior = step.Behavior!;
        ApplyBehaviorSnapshot((isUndo ? step.BehaviorUndoState : step.BehaviorRedoState)!, behavior);

        CaptureSelectionBaseline();

        _raiseUndosChanged(isUndo ? UndoOperation.Undo : UndoOperation.Redo);

        _messenger.Send(new AfterUndoMessage());

        _guiCommands.RefreshStateTreeView();

        _pluginNotifier.BehaviorSelected(behavior);

        _fileCommands.TryAutoSaveBehavior(behavior);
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

    /// <summary>Forgets <paramref name="behavior"/>'s baseline, as when the behavior is deleted.</summary>
    public void DiscardBaseline(BehaviorSave behavior) => _baselines.Remove(behavior);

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
        return match != null && FileManager.AreSaveObjectsEqual(CloneBehavior(old), CloneBehavior(match)) ? match : null;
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

        return parts.Count > 0 ? string.Join("\n    ", parts) : "Behavior change";
    }
}
