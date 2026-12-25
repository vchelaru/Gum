using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.Diagnostics;
using Gum.DataTypes;
using Gum.ProjectServices.Editing;
using Gum.DataTypes.Behaviors;
using Gum.Logic;
using Gum.Managers;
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
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly IMessenger _messenger;
    private readonly IUndoPluginNotifier _pluginNotifier;
    private readonly IAnimationUndoProvider _animationUndoProvider;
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

    private (string Name, Action Finish, Action Drop)? _openGesture;

    // The project of the last load. Its file name is read at the next load, not stored now: a new
    // project gets its file only when first saved.
    private GumProjectSave? _loadedProject;

    // Elements and behaviors a reload replaced that undo or redo then passed a step of. What they hold no longer fits the
    // history's position, so a later reload with their contents does not take their steps over.
    private readonly HashSet<object> _passedWhileReplaced = new HashSet<object>();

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
        Lazy<IVariableReferenceLogic> variableReferenceLogic,
        ICategoryVariablePropagator categoryVariablePropagator)
    {
        _selectedState = selectedState;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _messenger = messenger;
        _pluginNotifier = pluginNotifier;
        _animationUndoProvider = animationUndoProvider;
        UndoLocks = new ObservableCollection<UndoLock>();
        UndoLocks.CollectionChanged += HandleUndoLockChanged;

        bool AreUndoLocksActive() => UndoLocks.Count > 0;

        _elementStrategy = new ElementUndoStrategy(selectedState, renameLogic, guiCommands, fileCommands,
            pluginNotifier, animationUndoProvider, projectProvider, variableReferenceLogic, AreUndoLocksActive, _history,
            categoryVariablePropagator);
        _behaviorStrategy = new BehaviorUndoStrategy(selectedState, renameLogic, AreUndoLocksActive);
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

        _elementStrategy.CompleteEditedCategories();
        List<HistoryAction> steps = new List<HistoryAction>();
        IReadOnlyList<ElementSave> unchangedInheriting = _elementStrategy.CollectSteps(steps);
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
        primary.UnchangedInheritingElements = unchangedInheriting;
        _history.Append(primary);
        InvokeUndosChanged(UndoOperation.HistoryAppended);
    }

    /// <inheritdoc/>
    public void CompleteEditedCategories(ElementSave element)
    {
        if (!_isApplying)
        {
            _elementStrategy.CompleteEditedCategories(element);
        }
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
            // A project-only step is described by its changes; an element step names its project changes after its own.
            owner.Description = owner.Element == null
                ? ElementUndoStrategy.DescribeProjectStep(owner)
                : string.Join("\n    ", ElementUndoStrategy.DescribeProjectChanges(owner).Prepend(owner.Description));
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
    public void RecordProjectChange(Action undo, Action redo) => AddPendingProjectChange(new ProjectUndoChange(undo, redo));

    /// <inheritdoc/>
    public void RecordProjectChange(Action undo, Action redo, string description, Func<bool, string?> whyCannotApply) =>
        AddPendingProjectChange(new ProjectUndoChange(undo, redo, description, (isUndo, _) => whyCannotApply(isUndo)));

    /// <inheritdoc/>
    public void RecordProjectChange(Action undo, Action redo, string description,
        Func<bool, IReadOnlyCollection<ElementSave>, string?> whyCannotApply, ProjectChangeTargets targets) =>
        AddPendingProjectChange(new ProjectUndoChange(undo, redo, description, whyCannotApply, targets));

    private void AddPendingProjectChange(ProjectUndoChange change)
    {
        if (UndoLocks.Count > 0)
        {
            _pendingProjectChanges.Add(change);
        }
    }

    /// <inheritdoc/>
    public void HoldOpenGesture(string name, Action finish, Action drop) => _openGesture = (name, finish, drop);

    /// <inheritdoc/>
    public void ReleaseOpenGesture() => _openGesture = null;

    /// <inheritdoc/>
    public void FinishOpenGesture(string reason)
    {
        if (_openGesture is not { } gesture || UndoLocks.Count > 0 || _isApplying)
        {
            return;
        }
        _openGesture = null;
        ToolLog.Write("gesture.finishedEarly", detail: $"{gesture.Name}: {reason}");
        gesture.Finish();
    }

    /// <inheritdoc/>
    public void DropOpenGesture(string reason)
    {
        if (_openGesture is not { } gesture)
        {
            return;
        }
        _openGesture = null;
        ToolLog.Write("gesture.dropped", detail: $"{gesture.Name}: {reason}");
        gesture.Drop();
    }

    public UndoLock RequestLock()
    {
        FinishOpenGesture("another edit");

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
        // Before the baseline, which must hold the gesture's result.
        FinishOpenGesture("another edit");
        // While a step applies nothing records, so a baseline would be left over for the next edit.
        if (!_isApplying)
        {
            _elementStrategy.CaptureBaseline(element);
        }
        return RequestLock();
    }

    /// <inheritdoc/>
    public void IncludeInheritingElements(ElementSave container) =>
        IncludeDependentElements(ObjectFinder.Self.GetElementsInheritingFrom(container));

    /// <inheritdoc/>
    public void IncludeDependentElements(IEnumerable<ElementSave> elements)
    {
        if (_isApplying || UndoLocks.Count == 0)
        {
            return;
        }
        foreach (ElementSave element in elements)
        {
            _elementStrategy.CaptureInheritingBaseline(element);
        }
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<ElementSave>? ElementsBeingRestored { get; private set; }

    /// <inheritdoc/>
    public ElementSave? GetElementBeforeEdit(ElementSave element) => _isApplying ? null : _elementStrategy.GetBaseline(element);

    public bool CanUndo() => _history.UndoIndex > -1;

    public bool CanRedo() => _history.UndoIndex + 1 < _history.Actions.Count;

    public void PerformUndo()
    {
        FinishOpenGesture("undo");
        if (CanUndo())
        {
            Apply(_history.Actions[_history.UndoIndex], isUndo: true);
        }
    }

    public void PerformRedo()
    {
        FinishOpenGesture("redo");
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
        if (UndoLocks.Count > 0)
        {
            return;
        }
        // A file changed on disk may not have been read yet.
        foreach (ElementSave element in step.SelfAndParts.Select(part => part.Element).OfType<ElementSave>())
        {
            _animationUndoProvider.ReadAnimationsChangedOnDisk(element);
        }
        if (!step.SelfAndParts.All(part => _elementStrategy.CanApply(part, isUndo)))
        {
            return;
        }
        // A project change or rename the project no longer allows (a name or animation file taken since) refuses the whole step,
        // which stays where it is.
        List<ElementSave> elementsOfTheStep = step.SelfAndParts.Select(part => part.Element).OfType<ElementSave>().ToList();
        string? whyNot = step.SelfAndParts
            .SelectMany(part => part.ProjectChanges ?? new List<ProjectUndoChange>())
            .Select(change => change.WhyCannotApply?.Invoke(isUndo, elementsOfTheStep))
            .Concat(step.SelfAndParts.Where(part => _loadedProject != null && !IsReplaced(part.Behavior))
                .Select(part => BehaviorUndoStrategy.WhyCannotRestore(part, isUndo, _loadedProject!)))
            .Concat(step.SelfAndParts.Where(part => _loadedProject != null && !IsReplaced(part.Element))
                .Select(part => ElementUndoStrategy.WhyCannotRestore(part, isUndo, _loadedProject!)))
            .FirstOrDefault(reason => reason != null);
        if (whyNot != null)
        {
            ToolLog.Write(isUndo ? "undo.refused" : "redo.refused", detail: whyNot);
            _guiCommands.PrintOutput(whyNot);
            return;
        }

        _passedWhileReplaced.UnionWith(step.SelfAndParts.SelectMany(ObjectsHeldBy).Where(IsReplaced));
        // A step whose own element or behavior changed on disk has nothing left to restore: its snapshots predate the file.
        if (step.SelfAndParts.FirstOrDefault(part => !part.FollowsBase && IsReplaced(TargetOf(part))) is { } outdated)
        {
            _history.UndoIndex += isUndo ? -1 : 1;
            ToolLog.Write(isUndo ? "undo.skipped" : "redo.skipped", detail: $"{outdated.TargetName} changed on disk since: {step.Description}");
            _guiCommands.PrintOutput($"Skipped {(isUndo ? "undoing" : "redoing")} an edit because {outdated.TargetName} changed on disk since: {step.Description}");
            InvokeUndosChanged(isUndo ? UndoOperation.Undo : UndoOperation.Redo);
            return;
        }

        _isApplying = true;
        try
        {
            // Undo takes the parts back before the primary target; redo makes them after it. An inheriting element that was
            // changed on disk follows its base instead (InheritanceLogic).
            List<HistoryAction> parts = step.SelfAndParts.Where(part => !IsReplaced(TargetOf(part))).ToList();
            ElementsBeingRestored = parts.Select(part => part.Element).OfType<ElementSave>().Concat(step.UnchangedInheritingElements).ToHashSet();
            SelectTarget(step);
            _history.UndoIndex += isUndo ? -1 : 1;
            if (isUndo)
            {
                parts.Reverse();
            }
            List<ElementUndoStrategy.RestoredElement> restoredElements = new List<ElementUndoStrategy.RestoredElement>();
            foreach (HistoryAction part in parts)
            {
                if (part.Behavior != null)
                {
                    _behaviorStrategy.Restore(part, isUndo);
                }
                else if (_elementStrategy.Restore(part, isUndo) is { } restored)
                {
                    restoredElements.Add(restored);
                }
            }
            // Bases before the elements that follow them, as the edit recorded them.
            _elementStrategy.ReapplyReferences(isUndo ? Enumerable.Reverse(restoredElements).ToList() : restoredElements);
            FinishStep(step, isUndo, restoredElements, parts.Select(part => part.Behavior).OfType<BehaviorSave>().ToList());
        }
        finally
        {
            _isApplying = false;
            ElementsBeingRestored = null;
            _messenger.Send(new UndoStepRestoredMessage(ElementsIn(step)));
        }
    }

    private static IReadOnlyCollection<ElementSave> ElementsIn(HistoryAction step) => step.SelfAndParts
        .SelectMany(part => (part.CrossElementVariableChanges ?? Enumerable.Empty<CrossElementVariableChange>())
            .Select(change => (ElementSave?)change.Container).Prepend(part.Element))
        .OfType<ElementSave>()
        .Distinct()
        .ToList();

    // Refreshes the tool and saves, once every part is restored. AfterUndo and the project save cover the whole
    // project, so a step with many parts does each once.
    private void FinishStep(HistoryAction step, bool isUndo, List<ElementUndoStrategy.RestoredElement> restoredElements,
        List<BehaviorSave> restoredBehaviors)
    {
        InvokeUndosChanged(isUndo ? UndoOperation.Undo : UndoOperation.Redo);

        _messenger.Send(new AfterUndoMessage());

        // After AfterUndo, not before: the animation plugin repaints its tab from the restored .ganx
        // there, which is when the animations the baseline reads are replaced.
        RecordState();

        foreach (ElementUndoStrategy.RestoredElement restored in restoredElements)
        {
            _elementStrategy.NotifyRestored(restored);
        }
        if (restoredBehaviors.Count > 0 || restoredElements.Any(restored => restored.ShouldRefreshStateTreeView))
        {
            _guiCommands.RefreshStateTreeView();
        }
        if (restoredElements.Any(restored => restored.ShouldRefreshBehaviorView))
        {
            _guiCommands.BroadcastRefreshBehaviorView();
        }
        foreach (BehaviorSave behavior in restoredBehaviors)
        {
            _pluginNotifier.BehaviorSelected(behavior);
        }

        // Restoring can remove the selected instance and leave nothing selected.
        if (step.Element != null && _selectedState.SelectedElement == null)
        {
            _selectedState.SelectedElement = step.Element;
        }

        // A behavior's contents are not in the project file.
        if (step.SelfAndParts.Any(part => part.Behavior == null))
        {
            _fileCommands.TryAutoSaveProject();
        }
        foreach (ElementUndoStrategy.RestoredElement restored in restoredElements)
        {
            _fileCommands.TryAutoSaveElement(restored.Element);
        }
        foreach (BehaviorSave behavior in restoredBehaviors)
        {
            _fileCommands.TryAutoSaveBehavior(behavior);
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
        _passedWhileReplaced.Clear();
        _elementStrategy.Clear();
        _behaviorStrategy.Clear();
    }

    /// <inheritdoc/>
    public void HandleProjectLoaded(GumProjectSave project)
    {
        // One still held edited the project this load replaced.
        DropOpenGesture("project load");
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
    // over when the elements its cross-element changes touch are unchanged; a project change whose own target changed
    // stays and refuses itself (WhyCannotApply).
    // An undone add and a delete keep what they put back in the history alone, where no reload can change it, so its steps
    // carry over as they are. They go when the one step that would put it back is dropped.
    private void CarryOverTo(GumProjectSave previous, GumProjectSave reloaded)
    {
        Dictionary<object, HistoryAction> putBackBy = FindStepsThatPutBack();
        Dictionary<ElementSave, ElementSave?> elementMatches = new Dictionary<ElementSave, ElementSave?>();
        ElementSave? ElementMatch(ElementSave old)
        {
            if (!elementMatches.TryGetValue(old, out ElementSave? match))
            {
                match = putBackBy.ContainsKey(old) ? old : ElementUndoStrategy.FindUnchangedMatch(old, previous, reloaded);
                if (match != null && match != old && !_elementStrategy.DoAnimationsMatchHistory(old, match))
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
                match = putBackBy.ContainsKey(old) ? old : BehaviorUndoStrategy.FindUnchangedMatch(old, previous, reloaded);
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
        HashSet<object> neverPutBack = new HashSet<object>();
        bool IsDropped(HistoryAction step) => failing.Contains(step) || step.SelfAndParts.Any(part =>
            (TargetOf(part) is { } target && (droppedTargets.Contains(target) || neverPutBack.Contains(target))) ||
            ProjectChangeTargetsOf(part).Any(neverPutBack.Contains));
        List<HistoryAction> dropped;
        int neverPutBackCount;
        do
        {
            neverPutBackCount = neverPutBack.Count;
            dropped = _history.Actions.Where(IsDropped).ToList();
            neverPutBack.UnionWith(putBackBy.Where(item => dropped.Contains(item.Value)).Select(item => item.Key));
        }
        while (neverPutBack.Count > neverPutBackCount);
        ToolLog.Write("undo.reload", count: _history.Actions.Count - dropped.Count,
            detail: dropped.Count == 0
            ? "every step kept"
            : $"dropped, a file they need changed: {string.Join("; ", failing)}; dropped with them: {string.Join("; ", dropped.Except(failing))}");
        _history.RemoveAll(dropped.Contains);

        MoveSteps(ElementMatch, BehaviorMatch);
        _passedWhileReplaced.Clear();

        _elementStrategy.Clear();
        _behaviorStrategy.Clear();
    }

    // The elements and behaviors that adds and deletes hold out of the project, each with the one step that puts it back:
    // the last applied delete's undo, else the first undone add's redo.
    private Dictionary<object, HistoryAction> FindStepsThatPutBack()
    {
        Dictionary<object, (HistoryAction Step, bool PutsBack)> nearest = new Dictionary<object, (HistoryAction, bool)>();
        for (int i = 0; i < _history.Actions.Count; i++)
        {
            HistoryAction step = _history.Actions[i];
            foreach (ProjectChangeTargets targets in step.SelfAndParts.SelectMany(TargetsOf))
            {
                foreach (object target in targets.All)
                {
                    if (i <= _history.UndoIndex)
                    {
                        nearest[target] = (step, targets.IsDelete);
                    }
                    else
                    {
                        nearest.TryAdd(target, (step, !targets.IsDelete));
                    }
                }
            }
        }
        // A standard element stays in the project when a mixed selection with it is deleted.
        return nearest.Where(item => item.Value.PutsBack && !(_loadedProject != null && IsInProject(_loadedProject, item.Key)))
            .ToDictionary(item => item.Key, item => item.Value.Step);
    }

    // Points every step at the element and behavior that take over its own.
    private void MoveSteps(Func<ElementSave, ElementSave?> elementMatch, Func<BehaviorSave, BehaviorSave?> behaviorMatch)
    {
        foreach (HistoryAction step in _history.Actions.SelectMany(action => action.SelfAndParts))
        {
            if (step.Element != null)
            {
                step.Element = elementMatch(step.Element)!;
            }
            if (step.Behavior != null)
            {
                step.Behavior = behaviorMatch(step.Behavior)!;
            }
            // One the reload changed follows its base, like an element added since.
            step.UnchangedInheritingElements = step.UnchangedInheritingElements.Select(elementMatch).OfType<ElementSave>().ToList();
            foreach (CrossElementVariableChange change in step.CrossElementVariableChanges ?? Enumerable.Empty<CrossElementVariableChange>())
            {
                // Instance and state are found again by name on replay.
                change.Container = elementMatch(change.Container)!;
            }
            foreach (ProjectUndoChange change in step.ProjectChanges ?? Enumerable.Empty<ProjectUndoChange>())
            {
                change.Targets?.Move(elementMatch, behaviorMatch);
            }
        }
    }

    /// <inheritdoc/>
    public void HandleElementReloaded(ElementSave reloaded)
    {
        ElementSave? old = FindReplacedBy<ElementSave>(reloaded.Name, element => element.Name, element =>
            ElementUndoStrategy.AreEqual(element, reloaded) && _elementStrategy.DoAnimationsMatchHistory(element, reloaded));
        if (old != null)
        {
            MoveSteps(element => element == old ? reloaded : element, behavior => behavior);
        }
    }

    /// <inheritdoc/>
    public void HandleAnimationsChangedOnDisk(ElementSave element)
    {
        foreach ((int _, HistoryAction part) in _history.IndexedParts().Where(item => item.Part.Element == element))
        {
            part.AnimationsChangedOnDisk = true;
        }
        _elementStrategy.RefreshBaselineAnimations(element);
    }

    /// <inheritdoc/>
    public void HandleBehaviorReloaded(BehaviorSave reloaded)
    {
        BehaviorSave? old = FindReplacedBy<BehaviorSave>(reloaded.Name, behavior => behavior.Name, behavior =>
            BehaviorUndoStrategy.AreEqual(behavior, reloaded));
        if (old != null)
        {
            MoveSteps(element => element, behavior => behavior == old ? reloaded : behavior);
        }
    }

    // The object in the history that a reload replaced with the same contents. The newest first: a file changed and changed
    // back matches the object from before both reloads.
    private T? FindReplacedBy<T>(string name, Func<T, string> getName, Func<T, bool> isUnchanged) where T : class
    {
        // One that a delete or an undone add holds was not in the project to be replaced.
        Dictionary<object, HistoryAction> putBackBy = FindStepsThatPutBack();
        List<T> replaced = _history.IndexedParts().SelectMany(item => ObjectsHeldBy(item.Part)).OfType<T>()
            .Where(item => getName(item) == name && IsReplaced(item) && !putBackBy.ContainsKey(item)).Reverse().ToList();
        T? old = replaced.FirstOrDefault(item => !_passedWhileReplaced.Contains(item) && isUnchanged(item));
        if (replaced.Count > 0)
        {
            ToolLog.Write("undo.reload", detail: old != null
                ? $"{name} is unchanged, its steps moved to the reloaded one"
                : $"{name} has other contents, undo and redo skip its older steps");
        }
        return old;
    }

    // The elements and behaviors a part changes or needs.
    private static IEnumerable<object> ObjectsHeldBy(HistoryAction part)
    {
        IEnumerable<object> others = (part.CrossElementVariableChanges ?? Enumerable.Empty<CrossElementVariableChange>())
            .Select(change => change.Container)
            .Concat(part.UnchangedInheritingElements)
            .Concat(ProjectChangeTargetsOf(part));
        return TargetOf(part) is { } target ? others.Append(target) : others;
    }

    private static IEnumerable<ProjectChangeTargets> TargetsOf(HistoryAction part) =>
        (part.ProjectChanges ?? Enumerable.Empty<ProjectUndoChange>()).Select(change => change.Targets).OfType<ProjectChangeTargets>();

    private static IEnumerable<object> ProjectChangeTargetsOf(HistoryAction part) => TargetsOf(part).SelectMany(targets => targets.All);

    private static bool IsInProject(GumProjectSave project, object target) =>
        project.AllElements.Contains(target) || project.Behaviors.Contains(target);

    // Whether the project holds another object in place of target, as after a reload of its file.
    private bool IsReplaced(object? target) =>
        target != null && _loadedProject != null && !IsInProject(_loadedProject, target) && target switch
        {
            ElementSave element => _loadedProject.AllElements.Any(other => other.Name == element.Name && other.GetType() == element.GetType()),
            BehaviorSave behavior => _loadedProject.Behaviors.Any(other => other.Name == behavior.Name),
            _ => false,
        };

    private static bool IsSameFile(string? first, string? second) =>
        !string.IsNullOrEmpty(first) && !string.IsNullOrEmpty(second) && new FilePath(first) == new FilePath(second);
}
