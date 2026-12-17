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
/// The behavior undo/redo track: whole-object clone snapshots, an <see cref="FileManager.AreSaveObjectsEqual"/>
/// diff, and a wholesale apply. Redo uses the explicit per-action <see cref="BehaviorHistoryAction.RedoState"/>.
/// Extracted verbatim from UndoManager's <c>#region Behavior Undo/Redo</c> in #3403.
/// </summary>
public class BehaviorUndoStrategy : IUndoStrategy
{
    private readonly ISelectedState _selectedState;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly IMessenger _messenger;
    private readonly IUndoRenameLogic _renameLogic;
    private readonly IUndoPluginNotifier _pluginNotifier;
    private readonly Func<bool> _areUndoLocksActive;
    private readonly Action<UndoOperation> _raiseUndosChanged;
    private readonly Action<string, string> _renameBehaviorInElementSnapshots;

    bool isRecordingUndos = true;

    Dictionary<BehaviorSave, BehaviorHistory> _behaviorUndos = new Dictionary<BehaviorSave, BehaviorHistory>();

    BehaviorSnapshot? _recordedBehaviorSnapshot;

    public BehaviorHistory? CurrentBehaviorHistory
    {
        get
        {
            var behavior = _selectedState.SelectedBehavior;
            if (behavior != null && _behaviorUndos.TryGetValue(behavior, out var history))
            {
                return history;
            }
            return null;
        }
    }

    public bool AppliesToCurrentSelection => _selectedState.SelectedBehavior != null;

    public BehaviorUndoStrategy(ISelectedState selectedState,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        IMessenger messenger,
        IUndoRenameLogic renameLogic,
        IUndoPluginNotifier pluginNotifier,
        Func<bool> areUndoLocksActive,
        Action<UndoOperation> raiseUndosChanged,
        Action<string, string> renameBehaviorInElementSnapshots)
    {
        _selectedState = selectedState;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _messenger = messenger;
        _renameLogic = renameLogic;
        _pluginNotifier = pluginNotifier;
        _areUndoLocksActive = areUndoLocksActive;
        _raiseUndosChanged = raiseUndosChanged;
        _renameBehaviorInElementSnapshots = renameBehaviorInElementSnapshots;
    }

    public void CaptureBaseline()
    {
        if (_areUndoLocksActive())
        {
            return;
        }

        _recordedBehaviorSnapshot = null;

        var behavior = _selectedState.SelectedBehavior;
        if (behavior != null)
        {
            if (!_behaviorUndos.ContainsKey(behavior))
            {
                _behaviorUndos.Add(behavior, new BehaviorHistory());
            }

            _recordedBehaviorSnapshot = new BehaviorSnapshot
            {
                Behavior = CloneBehavior(behavior)
            };
        }
    }

    /// <inheritdoc cref="IUndoManager.RecordBehaviorState(BehaviorSave)"/>
    public void CaptureBaseline(BehaviorSave behavior)
    {
        if (!_behaviorUndos.ContainsKey(behavior))
        {
            _behaviorUndos.Add(behavior, new BehaviorHistory());
        }

        _recordedBehaviorSnapshot = new BehaviorSnapshot
        {
            Behavior = CloneBehavior(behavior)
        };
    }

    public void TryRecord()
    {
        var canUndo = _recordedBehaviorSnapshot != null &&
            _selectedState.SelectedBehavior != null &&
            isRecordingUndos &&
            !_areUndoLocksActive();

        if (!canUndo)
        {
            return;
        }

        var behavior = _selectedState.SelectedBehavior!;
        bool didChange = !FileManager.AreSaveObjectsEqual(_recordedBehaviorSnapshot!.Behavior, behavior);

        if (didChange && _behaviorUndos.ContainsKey(behavior))
        {
            var history = _behaviorUndos[behavior];

            var isAtEnd = history.UndoIndex == history.Actions.Count - 1;
            if (!isAtEnd)
            {
                while (history.Actions.Count > history.UndoIndex + 1)
                {
                    history.Actions.RemoveAt(history.Actions.Count - 1);
                }
            }

            var action = new BehaviorHistoryAction
            {
                UndoState = new BehaviorSnapshot { Behavior = CloneBehavior(_recordedBehaviorSnapshot.Behavior) },
                RedoState = new BehaviorSnapshot { Behavior = CloneBehavior(behavior) }
            };

            history.Actions.Add(action);
            if (history.Actions.Count > ElementHistory.MaxActions)
            {
                history.Actions.RemoveRange(0, history.Actions.Count - ElementHistory.MaxActions);
            }
            history.UndoIndex = history.Actions.Count - 1;

            // The rename already rewrote the elements' references; their stored history must follow.
            if (_recordedBehaviorSnapshot.Behavior.Name != behavior.Name)
            {
                _renameBehaviorInElementSnapshots(_recordedBehaviorSnapshot.Behavior.Name, behavior.Name);
            }

            CaptureBaseline();

            _raiseUndosChanged(UndoOperation.HistoryAppended);
        }
    }

    public bool CanUndo()
    {
        var behavior = _selectedState.SelectedBehavior;
        if (behavior != null && _behaviorUndos.TryGetValue(behavior, out var history))
        {
            return history.Actions.Count > 0 && history.UndoIndex > -1;
        }
        return false;
    }

    public bool CanRedo()
    {
        var behavior = _selectedState.SelectedBehavior;
        if (behavior != null && _behaviorUndos.TryGetValue(behavior, out var history))
        {
            var indexToApply = history.UndoIndex + 1;
            return indexToApply < history.Actions.Count &&
                   history.Actions[indexToApply].RedoState != null;
        }
        return false;
    }

    public void PerformUndo()
    {
        var behavior = _selectedState.SelectedBehavior;
        if (behavior == null || !_behaviorUndos.TryGetValue(behavior, out var history))
        {
            return;
        }

        if (history.UndoIndex < 0)
        {
            return;
        }

        var action = history.Actions[history.UndoIndex];
        ApplyBehaviorSnapshot(action.UndoState, behavior);
        history.UndoIndex--;

        DoAfterBehaviorUndoLogic(behavior, UndoOperation.Undo);
    }

    public void PerformRedo()
    {
        var behavior = _selectedState.SelectedBehavior;
        if (behavior == null || !_behaviorUndos.TryGetValue(behavior, out var history))
        {
            return;
        }

        var indexToApply = history.UndoIndex + 1;
        if (indexToApply >= history.Actions.Count)
        {
            return;
        }

        var action = history.Actions[indexToApply];
        if (action.RedoState == null)
        {
            return;
        }

        ApplyBehaviorSnapshot(action.RedoState, behavior);
        history.UndoIndex++;

        DoAfterBehaviorUndoLogic(behavior, UndoOperation.Redo);
    }

    private void ApplyBehaviorSnapshot(BehaviorSnapshot snapshot, BehaviorSave target)
    {
        target.Categories.Clear();
        foreach (var category in snapshot.Behavior.Categories)
        {
            target.Categories.Add(category);
        }

        UndoStateHelper.SetStateContentsFrom(target.RequiredVariables, snapshot.Behavior.RequiredVariables);

        target.RequiredInstances.Clear();
        foreach (var instance in snapshot.Behavior.RequiredInstances)
        {
            target.RequiredInstances.Add(instance);
        }

        // Every other field BehaviorSave serializes, so a change to one undoes like the rest (#7019).
        target.FormsProperties.Clear();
        target.FormsProperties.AddRange(snapshot.Behavior.FormsProperties);
        target.ToolOnlyVariableReferences.Clear();
        target.ToolOnlyVariableReferences.AddRange(snapshot.Behavior.ToolOnlyVariableReferences);
        target.RequiredAnimations.Clear();
        target.RequiredAnimations.AddRange(snapshot.Behavior.RequiredAnimations);
        target.DefaultImplementation = snapshot.Behavior.DefaultImplementation;

        // Last: renaming also renames what names the behavior (element references, the project's
        // reference, the file), and saves it with the contents restored above.
        if (target.Name != snapshot.Behavior.Name)
        {
            string oldName = target.Name;
            _renameLogic.RenameBehavior(target, snapshot.Behavior.Name);
            _renameBehaviorInElementSnapshots(oldName, snapshot.Behavior.Name);
        }
    }

    private void DoAfterBehaviorUndoLogic(BehaviorSave behavior, UndoOperation operation)
    {
        CaptureBaseline();

        _raiseUndosChanged(operation);

        _messenger.Send(new AfterUndoMessage());

        _guiCommands.RefreshStateTreeView();

        _pluginNotifier.BehaviorSelected(behavior);

        _fileCommands.TryAutoSaveBehavior(behavior);
    }

    private static BehaviorSave CloneBehavior(BehaviorSave behavior)
    {
        return FileManager.CloneSaveObject(behavior);
    }

    public void Clear()
    {
        _behaviorUndos.Clear();
        _recordedBehaviorSnapshot = null;
    }

    /// <summary>Forgets <paramref name="behavior"/>'s history, as when the behavior is deleted.</summary>
    public void DiscardHistory(BehaviorSave behavior) => _behaviorUndos.Remove(behavior);

    /// <summary>
    /// Moves each behavior's history onto the behavior of the same name in <paramref name="reloaded"/>,
    /// the same project reopened, when the reload left it unchanged; drops the rest. Only behaviors
    /// still in <paramref name="previous"/> carry over: one a reload from disk replaced left its
    /// history behind, and would match the same reloaded behavior as its replacement.
    /// </summary>
    public void CarryOverTo(GumProjectSave previous, GumProjectSave reloaded)
    {
        List<KeyValuePair<BehaviorSave, BehaviorHistory>> carried = new List<KeyValuePair<BehaviorSave, BehaviorHistory>>();
        foreach (KeyValuePair<BehaviorSave, BehaviorHistory> pair in _behaviorUndos)
        {
            if (!previous.Behaviors.Contains(pair.Key))
            {
                continue;
            }
            BehaviorSave? match = reloaded.Behaviors.FirstOrDefault(behavior => behavior.Name == pair.Key.Name);
            if (match != null && FileManager.AreSaveObjectsEqual(CloneBehavior(pair.Key), CloneBehavior(match)))
            {
                carried.Add(new KeyValuePair<BehaviorSave, BehaviorHistory>(match, pair.Value));
            }
        }

        Clear();
        foreach (KeyValuePair<BehaviorSave, BehaviorHistory> pair in carried)
        {
            _behaviorUndos.Add(pair.Key, pair.Value);
        }
    }

    /// <summary>
    /// Builds the History-tab description for a single behavior undo action by diffing its before/after
    /// snapshots. The behavior domain owns its own wording here (moved out of UndosViewModel in #3403)
    /// so each domain's descriptions live next to its undo logic.
    /// </summary>
    public static string GetBehaviorActionDescription(BehaviorHistoryAction action)
    {
        var before = action.UndoState.Behavior;
        var after = action.RedoState?.Behavior;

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
