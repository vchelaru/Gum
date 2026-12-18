using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Logic;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ToolStates;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;
using ToolsUtilities;

namespace Gum.Undo;

/// <summary>
/// Undo and redo over the project's one time-ordered <see cref="UndoHistory"/>. Owns the history, the
/// undo-lock lifecycle, the parts of the next step that are not an element's own change (cross-element
/// variable changes, animation renames, project changes) and the <see cref="UndosChanged"/> event. The
/// element and behavior strategies capture baselines, diff them into steps and apply steps.
/// </summary>
public class UndoManager : IUndoManager
{
    #region Fields

    private readonly ISelectedState _selectedState;
    private readonly ElementUndoStrategy _elementStrategy;
    private readonly BehaviorUndoStrategy _behaviorStrategy;
    private readonly UndoHistory _history = new UndoHistory();

    internal ObservableCollection<UndoLock> UndoLocks { get; private set; }

    // Parts of the next recorded step made under the current lock; attached when the last lock is released.
    private readonly List<CrossElementVariableChange> _pendingCrossElementChanges = new List<CrossElementVariableChange>();
    private readonly List<CrossElementAnimationRename> _pendingAnimationRenames = new List<CrossElementAnimationRename>();
    private readonly List<ProjectUndoChange> _pendingProjectChanges = new List<ProjectUndoChange>();

    // True while an undo or redo applies a step: what it changes, and what plugins change in reaction, is
    // not a new step.
    private bool _isApplying;

    // The project of the last load. Its file name is read at the next load, not stored now: a new
    // project gets its file only when first saved.
    private GumProjectSave? _loadedProject;

    public UndoSnapshot? RecordedSnapshot => _elementStrategy.RecordedSnapshot;

    /// <inheritdoc/>
    public UndoHistory History => _history;

    #endregion

    #region Events/Invokations

    public event EventHandler<UndoOperationEventArgs>? UndosChanged;

    public void BroadcastUndosChanged() => InvokeUndosChanged(UndoOperation.EntireHistoryChange);

    void InvokeUndosChanged(UndoOperation operation) => UndosChanged?.Invoke(this, new UndoOperationEventArgs { Operation = operation });

    #endregion

    public UndoManager(ISelectedState selectedState,
        IUndoRenameLogic renameLogic,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        IMessenger messenger,
        IUndoPluginNotifier pluginNotifier,
        IAnimationUndoProvider animationUndoProvider,
        IReferenceFinderProjectProvider projectProvider,
        Lazy<IVariableReferenceLogic> variableReferenceLogic)
    {
        _selectedState = selectedState;
        UndoLocks = new ObservableCollection<UndoLock>();
        UndoLocks.CollectionChanged += HandleUndoLockChanged;

        bool AreUndoLocksActive() => UndoLocks.Count > 0;

        _elementStrategy = new ElementUndoStrategy(selectedState, renameLogic, guiCommands, fileCommands,
            messenger, pluginNotifier, animationUndoProvider, projectProvider, variableReferenceLogic, AreUndoLocksActive,
            InvokeUndosChanged, _history);
        _behaviorStrategy = new BehaviorUndoStrategy(selectedState, guiCommands, fileCommands,
            messenger, renameLogic, pluginNotifier, AreUndoLocksActive, InvokeUndosChanged);
    }

    private void HandleUndoLockChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (UndoLocks.Count == 0)
        {
            RecordUndo();
        }
    }

    /// <summary>
    /// Records the selected element's and behavior's current state, the "restore point" the next record
    /// compares against. A no-op while undo locks are held.
    /// </summary>
    public void RecordState()
    {
        _elementStrategy.CaptureSelectionBaseline();
        _behaviorStrategy.CaptureSelectionBaseline();
    }

    /// <summary>
    /// Records a step for each element and behavior that changed since its baseline, with the cross-element,
    /// animation-rename and project changes made under the lock attached to the first element step. With no
    /// element step those changes, if any of them changed something, make a project-only step. A no-op while
    /// undo locks are held.
    /// </summary>
    public void RecordUndo()
    {
        if (UndoLocks.Count > 0)
        {
            return;
        }
        if (_isApplying)
        {
            ClearPending();
            return;
        }

        List<HistoryAction> steps = new List<HistoryAction>();
        _elementStrategy.CollectSteps(steps);
        _behaviorStrategy.CollectSteps(steps);
        AttachPending(steps);
        if (steps.Count == 0)
        {
            return;
        }

        // One edit is one step: its primary target is the changed element (the selected one first), else the behavior;
        // everything else the edit changed comes along as parts.
        HistoryAction primary = steps.FirstOrDefault(step => step.Element != null) ?? steps.FirstOrDefault(step => step.Behavior != null) ?? steps[0];
        steps.Remove(primary);
        if (steps.Count > 0)
        {
            primary.Parts = steps;
        }
        _history.Append(primary);
        InvokeUndosChanged(UndoOperation.HistoryAppended);
    }

    private void AttachPending(List<HistoryAction> steps)
    {
        HistoryAction? owner = steps.FirstOrDefault(step => step.Element != null);
        if (owner == null && (_pendingCrossElementChanges.Any(change => change.ChangesAnything) || _pendingProjectChanges.Count > 0))
        {
            owner = new HistoryAction();
            steps.Add(owner);
        }

        if (owner != null)
        {
            if (_pendingCrossElementChanges.Count > 0)
            {
                owner.CrossElementVariableChanges = _pendingCrossElementChanges.ToList();
            }
            if (_pendingProjectChanges.Count > 0)
            {
                owner.ProjectChanges = _pendingProjectChanges.ToList();
            }
            // A rename re-points the keyframes of the element whose animation it renamed, so it needs that element.
            if (owner.Element != null && _pendingAnimationRenames.Count > 0)
            {
                owner.AnimationRenames = _pendingAnimationRenames.ToList();
            }
            if (owner.Element == null)
            {
                owner.Description = ElementUndoStrategy.DescribeProjectStep(owner);
            }
        }
        ClearPending();
    }

    private void ClearPending()
    {
        _pendingCrossElementChanges.Clear();
        _pendingAnimationRenames.Clear();
        _pendingProjectChanges.Clear();
    }

    /// <inheritdoc cref="IUndoManager.RecordBehaviorState(BehaviorSave)"/>
    public void RecordBehaviorState(BehaviorSave behavior) => _behaviorStrategy.CaptureBaseline(behavior);

    public void ApplyUndoSnapshotToElement(UndoSnapshot undoSnapshot, ElementSave toApplyTo, bool propagateNameChanges)
        => _elementStrategy.ApplyUndoSnapshotToElement(undoSnapshot, toApplyTo, propagateNameChanges);

    /// <inheritdoc/>
    public void RebaseStoredValues(IReadOnlyList<StoredValueChange> changes)
        => _elementStrategy.RebaseStoredValues(changes);

    /// <inheritdoc/>
    public void RewriteTokenReferenceInSnapshots(string oldReference, string newReference)
        => _elementStrategy.RewriteTokenReferenceInSnapshots(oldReference, newReference);

    /// <inheritdoc/>
    public void RecordCrossElementVariableChanges(IEnumerable<CrossElementVariableChange> changes)
    {
        if (UndoLocks.Count > 0)
        {
            _pendingCrossElementChanges.AddRange(changes);
        }
    }

    /// <inheritdoc/>
    public void RecordAnimationRename(string oldName, string newName)
    {
        if (UndoLocks.Count > 0)
        {
            _pendingAnimationRenames.Add(new CrossElementAnimationRename { OldName = oldName, NewName = newName });
        }
    }

    /// <inheritdoc/>
    public void RecordProjectChange(Action undo, Action redo)
    {
        if (UndoLocks.Count > 0)
        {
            _pendingProjectChanges.Add(new ProjectUndoChange(undo, redo));
        }
    }

    public UndoLock RequestLock()
    {
        // UndoLock lives in the headless Gum.Presentation assembly and can no longer reach back
        // into UndoManager directly, so we hand it the removal as a callback (ADR-0005 Phase 3).
        UndoLock undoLock = null!;
        undoLock = new UndoLock(() => UndoLocks.Remove(undoLock));

        UndoLocks.Add(undoLock);

        return undoLock;
    }

    /// <inheritdoc cref="IUndoManager.RequestLock(ElementSave)"/>
    public UndoLock RequestLock(ElementSave element)
    {
        _elementStrategy.CaptureBaseline(element);
        return RequestLock();
    }

    public bool CanUndo() => _history.UndoIndex > -1;

    public bool CanRedo() => _history.UndoIndex + 1 < _history.Actions.Count;

    public void PerformUndo()
    {
        if (CanUndo())
        {
            Apply(_history.Actions[_history.UndoIndex], isUndo: true);
        }
    }

    public void PerformRedo()
    {
        if (CanRedo())
        {
            Apply(_history.Actions[_history.UndoIndex + 1], isUndo: false);
        }
    }

    // Selects the step's target, moves the history position and applies the step.
    private void Apply(HistoryAction step, bool isUndo)
    {
        // An edit in progress holds a lock (a drop showing a message, whose modal loop leaves the macOS menu bar's
        // Edit > Undo clickable); applying a step then would mix it into that edit's step.
        if (UndoLocks.Count > 0 || !step.SelfAndParts.All(part => _elementStrategy.CanApply(part, isUndo)))
        {
            return;
        }

        _isApplying = true;
        try
        {
            SelectTarget(step);
            _history.UndoIndex += isUndo ? -1 : 1;
            // Undo takes the parts back before the primary target; redo makes them after it.
            List<HistoryAction> parts = step.SelfAndParts.ToList();
            if (isUndo)
            {
                parts.Reverse();
            }
            foreach (HistoryAction part in parts)
            {
                if (part.Behavior != null)
                {
                    _behaviorStrategy.Apply(part, isUndo);
                }
                else
                {
                    _elementStrategy.Apply(part, isUndo);
                }
            }
        }
        finally
        {
            _isApplying = false;
        }
    }

    // A project-only step leaves the selection alone.
    private void SelectTarget(HistoryAction step)
    {
        if (step.Element != null && _selectedState.SelectedElement != step.Element)
        {
            _selectedState.SelectedElement = step.Element;
        }
        else if (step.Behavior != null && _selectedState.SelectedBehavior != step.Behavior)
        {
            _selectedState.SelectedBehavior = step.Behavior;
        }
    }

    public void ClearAll()
    {
        _history.Clear();
        _elementStrategy.Clear();
        _behaviorStrategy.Clear();
    }

    /// <inheritdoc/>
    public void DiscardHistory(ElementSave element)
    {
        _history.Replace(step => WithoutTarget(step, part => part.Element == element));
        _elementStrategy.DiscardBaseline(element);
        BroadcastUndosChanged();
    }

    /// <inheritdoc/>
    public void DiscardHistory(BehaviorSave behavior)
    {
        _history.Replace(step => WithoutTarget(step, part => part.Behavior == behavior));
        _behaviorStrategy.DiscardBaseline(behavior);
        BroadcastUndosChanged();
    }

    // The step without the parts isDeleted matches; null when nothing is left. When the primary target goes, its
    // cross-element and project changes move to the first surviving element part, else to a project-only step.
    private static HistoryAction? WithoutTarget(HistoryAction step, Func<HistoryAction, bool> isDeleted)
    {
        List<HistoryAction> parts = (step.Parts ?? new List<HistoryAction>()).Where(part => !isDeleted(part)).ToList();
        if (!isDeleted(step))
        {
            step.Parts = parts.Count > 0 ? parts : null;
            return step;
        }

        bool hasProjectChanges = step.ProjectChanges is { Count: > 0 } ||
            step.CrossElementVariableChanges?.Any(change => change.ChangesAnything) == true;
        HistoryAction? primary = parts.FirstOrDefault(part => part.Element != null)
            ?? (hasProjectChanges ? new HistoryAction() : parts.FirstOrDefault());
        if (primary == null)
        {
            return null;
        }
        parts.Remove(primary);
        primary.Parts = parts.Count > 0 ? parts : null;
        if (primary.Behavior == null)
        {
            primary.CrossElementVariableChanges = step.CrossElementVariableChanges;
            primary.ProjectChanges = step.ProjectChanges;
        }
        if (primary.Element == null && primary.Behavior == null)
        {
            primary.Description = ElementUndoStrategy.DescribeProjectStep(primary);
        }
        return primary;
    }

    /// <inheritdoc/>
    public void HandleProjectLoaded(GumProjectSave project)
    {
        if (_loadedProject != null && IsSameFile(_loadedProject.FullFileName, project.FullFileName))
        {
            CarryOverTo(_loadedProject, project);
        }
        else
        {
            ClearAll();
        }
        _loadedProject = project;
        BroadcastUndosChanged();
    }

    private static object? TargetOf(HistoryAction step) => (object?)step.Element ?? step.Behavior;

    // Moves every step onto the reloaded elements and behaviors. A target's steps carry over only when the
    // reload left the target (file, and an element's animations) and every element their cross-element
    // changes touch unchanged; otherwise all of that target's steps are dropped. A project-only step carries
    // over when the elements its changes touch are unchanged.
    private void CarryOverTo(GumProjectSave previous, GumProjectSave reloaded)
    {
        Dictionary<ElementSave, ElementSave?> elementMatches = new Dictionary<ElementSave, ElementSave?>();
        ElementSave? ElementMatch(ElementSave old)
        {
            if (!elementMatches.TryGetValue(old, out ElementSave? match))
            {
                match = ElementUndoStrategy.FindUnchangedMatch(old, previous, reloaded);
                if (match != null && !_elementStrategy.DoAnimationsMatchHistory(old, match))
                {
                    match = null;
                }
                elementMatches[old] = match;
            }
            return match;
        }
        Dictionary<BehaviorSave, BehaviorSave?> behaviorMatches = new Dictionary<BehaviorSave, BehaviorSave?>();
        BehaviorSave? BehaviorMatch(BehaviorSave old)
        {
            if (!behaviorMatches.TryGetValue(old, out BehaviorSave? match))
            {
                match = BehaviorUndoStrategy.FindUnchangedMatch(old, previous, reloaded);
                behaviorMatches[old] = match;
            }
            return match;
        }
        bool PartCarriesOver(HistoryAction step) =>
            (step.Element == null || ElementMatch(step.Element) != null) &&
            (step.Behavior == null || BehaviorMatch(step.Behavior) != null) &&
            (step.CrossElementVariableChanges ?? Enumerable.Empty<CrossElementVariableChange>()).All(change => ElementMatch(change.Container) != null);

        // Decided before anything is removed: matching an element reads its steps' positions.
        HashSet<HistoryAction> failing = _history.Actions.Where(step => !step.SelfAndParts.All(PartCarriesOver)).ToHashSet();
        HashSet<object> droppedTargets = failing.SelectMany(step => step.SelfAndParts).Select(TargetOf).OfType<object>().ToHashSet();
        _history.RemoveAll(step => failing.Contains(step) ||
            step.SelfAndParts.Any(part => TargetOf(part) is { } target && droppedTargets.Contains(target)));

        foreach (HistoryAction step in _history.Actions.SelectMany(action => action.SelfAndParts))
        {
            if (step.Element != null)
            {
                step.Element = ElementMatch(step.Element)!;
            }
            if (step.Behavior != null)
            {
                step.Behavior = BehaviorMatch(step.Behavior)!;
            }
            foreach (CrossElementVariableChange change in step.CrossElementVariableChanges ?? Enumerable.Empty<CrossElementVariableChange>())
            {
                // Instance and state are found again by name on replay.
                change.Container = ElementMatch(change.Container)!;
            }
        }

        _elementStrategy.Clear();
        _behaviorStrategy.Clear();
    }

    private static bool IsSameFile(string? first, string? second) =>
        !string.IsNullOrEmpty(first) && !string.IsNullOrEmpty(second) && new FilePath(first) == new FilePath(second);
}
