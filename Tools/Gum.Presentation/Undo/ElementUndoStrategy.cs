using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.PropertyGridHelpers.Converters;
using Gum.StateAnimation.SaveClasses;
using Gum.ToolStates;
using System;
using System.Collections.Generic;
using System.Linq;
using ToolsUtilities;
using Gum.ProjectServices;
using System.Diagnostics.CodeAnalysis;

namespace Gum.Undo;

/// <summary>
/// The element undo/redo track: granular per-state / per-instance diffing, category and behavior
/// list changes, rename propagation, hidden-variable changes, selection restore, and redo via the
/// explicit per-action <see cref="HistoryAction.RedoState"/>. Extracted verbatim from UndoManager in
/// #3403; this is the complex domain and is the orchestrator's fallback strategy.
/// </summary>
public class ElementUndoStrategy : IUndoStrategy
{
    private readonly ISelectedState _selectedState;
    private readonly IUndoRenameLogic _renameLogic;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly IMessenger _messenger;
    private readonly IUndoPluginNotifier _pluginNotifier;
    private readonly IAnimationUndoProvider _animationUndoProvider;
    private readonly IReferenceFinderProjectProvider _projectProvider;
    private readonly Lazy<IVariableReferenceLogic> _variableReferenceLogic;
    private readonly Func<bool> _areUndoLocksActive;
    private readonly Action<UndoOperation> _raiseUndosChanged;

    bool isRecordingUndos = true;

    Dictionary<ElementSave, ElementHistory> mUndos = new Dictionary<ElementSave, ElementHistory>();

    UndoSnapshot? recordedSnapshot;

    // The element recordedSnapshot was taken from. The selection can change while a lock is held
    // (a tree drop selects the element it lands in), and a baseline of one element must never be
    // diffed against another.
    private ElementSave? _baselineElement;

    // Baselines of elements changed under a lock while another element is selected (#4692),
    // keyed by the element; recorded into that element's history when the last lock is released.
    private readonly Dictionary<ElementSave, UndoSnapshot> _targetedBaselines = new Dictionary<ElementSave, UndoSnapshot>();

    // Changes to other elements made under the current lock; attached to the action TryRecord appends
    // when the last lock is released, then discarded.
    private readonly List<CrossElementVariableChange> _pendingCrossElementChanges;
    private readonly List<CrossElementAnimationRename> _pendingAnimationRenames = new List<CrossElementAnimationRename>();
    private readonly List<ProjectUndoChange> _pendingProjectChanges = new List<ProjectUndoChange>();

    public UndoSnapshot? RecordedSnapshot => recordedSnapshot;

    public ElementHistory? CurrentElementHistory
    {
        get
        {
            ElementHistory? history = null;

            if (_selectedState.SelectedElement != null && mUndos.ContainsKey(_selectedState.SelectedElement))
            {
                history = mUndos[_selectedState.SelectedElement];
            }

            return history;
        }
    }

    public bool AppliesToCurrentSelection => true;

    public ElementUndoStrategy(ISelectedState selectedState,
        IUndoRenameLogic renameLogic,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        IMessenger messenger,
        IUndoPluginNotifier pluginNotifier,
        IAnimationUndoProvider animationUndoProvider,
        IReferenceFinderProjectProvider projectProvider,
        Lazy<IVariableReferenceLogic> variableReferenceLogic,
        Func<bool> areUndoLocksActive,
        Action<UndoOperation> raiseUndosChanged)
    {
        _selectedState = selectedState;
        _renameLogic = renameLogic;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _messenger = messenger;
        _pluginNotifier = pluginNotifier;
        _animationUndoProvider = animationUndoProvider;
        _projectProvider = projectProvider;
        _variableReferenceLogic = variableReferenceLogic;
        _areUndoLocksActive = areUndoLocksActive;
        _raiseUndosChanged = raiseUndosChanged;
        _pendingCrossElementChanges = new List<CrossElementVariableChange>();
    }

    /// <summary>
    /// Records the current state, which serves as the "restore point" when an undo occurs. This state will be compared
    /// with the current state in the RecordUndo call to see if any changes should be made.
    /// </summary>
    public void CaptureBaseline()
    {
        if (_areUndoLocksActive())
        {
            return;
        }
        recordedSnapshot = null;
        _baselineElement = _selectedState.SelectedElement;

        if (_baselineElement != null)
        {
            EnsureHistory(_baselineElement);
            recordedSnapshot = BuildSnapshot(_baselineElement,
                _selectedState.SelectedStateSave?.Name, _selectedState.SelectedStateCategorySave?.Name);
        }
    }

    private void EnsureHistory(ElementSave element)
    {
        if (!mUndos.ContainsKey(element))
        {
            mUndos.Add(element, new ElementHistory());
        }
    }

    // A baseline of element: a clone with its enumerations fixed, the state names the diff compares,
    // and the element's animations (the live tab when loaded, else the .ganx, else null; a freshly
    // produced object, so safe to hold as-is).
    private UndoSnapshot BuildSnapshot(ElementSave element, string? stateName, string? categoryName)
    {
        return new UndoSnapshot
        {
            Element = CloneWithFixedEnumerations(element),
            StateName = stateName,
            CategoryName = categoryName,
            Animations = _animationUndoProvider.GetCurrentAnimations(element),
        };
    }

    /// <summary>
    /// Captures a baseline of <paramref name="element"/> ahead of a change made to it while another
    /// element is selected, so <see cref="TryRecordTargeted"/> can record the change in its own
    /// history. Ignores the selected element (its baseline is the plain <see cref="CaptureBaseline()"/>)
    /// and an element already captured for the current lock. Unlike the plain capture this runs
    /// while locks are held: the caller holds the lock that brackets the change.
    /// </summary>
    public void CaptureBaseline(ElementSave element)
    {
        if (element == _selectedState.SelectedElement || _targetedBaselines.ContainsKey(element))
        {
            return;
        }

        EnsureHistory(element);
        // The element is not being edited through the states panel, so its default state stands
        // in for the "selected" state the diff compares.
        _targetedBaselines[element] = BuildSnapshot(element, element.DefaultState?.Name, null);
    }

    /// <summary>
    /// Records, for every element captured by <see cref="CaptureBaseline(ElementSave)"/>, an action
    /// in that element's history if it changed. A no-op while locks are held.
    /// </summary>
    public void TryRecordTargeted()
    {
        if (_targetedBaselines.Count == 0 || _areUndoLocksActive())
        {
            return;
        }

        foreach (KeyValuePair<ElementSave, UndoSnapshot> pair in _targetedBaselines)
        {
            if (isRecordingUndos)
            {
                RecordTargeted(pair.Key, pair.Value);
            }
        }
        _targetedBaselines.Clear();
    }

    private void RecordTargeted(ElementSave element, UndoSnapshot baseline)
    {
        StateSave? newState = element.DefaultState;
        StateSave? oldState = baseline.Element.DefaultState;
        ElementAnimationsSave? baselineAnimations = baseline.Animations;
        ElementAnimationsSave? currentAnimations = _animationUndoProvider.GetCurrentAnimations(element);

        UndoSnapshot? undoSnapshot = TryGetUndoSnapshotToAdd(newState, element, oldState, baseline.Element,
            baseline.CategoryName, baseline.StateName, baselineAnimations, currentAnimations);
        if (undoSnapshot == null || !mUndos.TryGetValue(element, out ElementHistory? history))
        {
            return;
        }

        UndoSnapshot? redoSnapshot = TryGetUndoSnapshotToAdd(oldState, baseline.Element, newState, element,
            baseline.CategoryName, baseline.StateName, currentAnimations, baselineAnimations);
        AppendAction(element, history, undoSnapshot, redoSnapshot);

        // The History tab and the Undo menu follow the selected element's history only.
        if (element == _selectedState.SelectedElement)
        {
            _raiseUndosChanged(UndoOperation.HistoryAppended);
        }
    }

    // Appends an action after the current position, dropping any redo tail past it and, past
    // ElementHistory.MaxActions, the oldest action. element is the live element the action changed.
    private void AppendAction(ElementSave element, ElementHistory history, UndoSnapshot undoSnapshot, UndoSnapshot? redoSnapshot)
    {
        while (history.Actions.Count > history.UndoIndex + 1)
        {
            history.Actions.RemoveAt(history.Actions.Count - 1);
        }

        HistoryAction action = new HistoryAction { UndoState = undoSnapshot };
        if (redoSnapshot != null)
        {
            action.RedoState = redoSnapshot;
        }
        action.Description = DescribeAction(action, CloneWithFixedEnumerations(element));
        history.Actions.Add(action);
        if (history.Actions.Count > ElementHistory.MaxActions)
        {
            history.Actions.RemoveRange(0, history.Actions.Count - ElementHistory.MaxActions);
        }
        history.UndoIndex = history.Actions.Count - 1;
    }

    // The History tab's text for action: its element diff against the element as the action left it,
    // plus its animation change.
    private static string DescribeAction(HistoryAction action, ElementSave elementAfter)
    {
        string elementDisplay = UndoSnapshot.CompareAgainst(action.UndoState.Element, elementAfter,
            comparesBaseType: action.UndoState.RestoresBaseType).ToString();

        // The element diff ignores animations (they live in the .ganx, not the element). UndoState.Animations
        // is the pre-change state, RedoState.Animations the post-change state.
        string animationDisplay = DescribeAnimationChange(action.UndoState.Animations, action.RedoState?.Animations);

        List<string> parts = new List<string>();
        if (!string.IsNullOrEmpty(elementDisplay)) parts.Add(elementDisplay);
        if (!string.IsNullOrEmpty(animationDisplay)) parts.Add(animationDisplay);

        return parts.Count > 0 ? string.Join("\n    ", parts) : "Unknown Undo";
    }

    /// <summary>
    /// Describes how an action changed an element's animations, for the History tab. Compares the
    /// snapshot's pre-change animations (<see cref="UndoSnapshot.Animations"/> on the undo state)
    /// against the post-change animations (on the redo state). Returns an empty string when the
    /// action did not touch animations.
    /// </summary>
    internal static string DescribeAnimationChange(ElementAnimationsSave? before, ElementAnimationsSave? after)
    {
        if (before == null && after == null)
        {
            return string.Empty;
        }

        var beforeAnimations = before?.Animations ?? new List<AnimationSave>();
        var afterAnimations = after?.Animations ?? new List<AnimationSave>();

        var beforeNames = beforeAnimations.Select(item => item.Name).ToHashSet();
        var afterNames = afterAnimations.Select(item => item.Name).ToHashSet();

        var added = afterAnimations.Where(item => !beforeNames.Contains(item.Name)).Select(item => item.Name).ToList();
        var removed = beforeAnimations.Where(item => !afterNames.Contains(item.Name)).Select(item => item.Name).ToList();
        var modified = afterAnimations
            .Where(item => beforeNames.Contains(item.Name)
                && !FileManager.AreSaveObjectsEqual(item, beforeAnimations.First(other => other.Name == item.Name)))
            .Select(item => item.Name)
            .ToList();

        var lines = new List<string>();
        if (added.Count > 0) lines.Add($"Add animation: {string.Join(", ", added)}");
        if (removed.Count > 0) lines.Add($"Remove animation: {string.Join(", ", removed)}");
        if (modified.Count > 0) lines.Add($"Modify animation: {string.Join(", ", modified)}");

        return string.Join("\n    ", lines);
    }

    // Recomputes every action's description after the history's snapshots were rewritten: walks back
    // from the element as it is (or, partway through the history, as it was at the end), diffing each
    // action against the element it left and then undoing it on a clone.
    private void RefreshDescriptions(ElementSave element, ElementHistory history)
    {
        ElementSave? start = history.UndoIndex < history.Actions.Count - 1 ? history.FinalState : element;
        if (start == null)
        {
            return;
        }

        ElementSave clone = CloneWithFixedEnumerations(start);
        for (int i = history.Actions.Count - 1; i > -1; i--)
        {
            HistoryAction action = history.Actions[i];
            action.Description = DescribeAction(action, clone);
            ApplyUndoSnapshotToElement(action.UndoState, clone, false);
        }
    }

    /// <summary>Forgets <paramref name="element"/>'s history and baselines, as when the element is deleted.</summary>
    public void DiscardHistory(ElementSave element)
    {
        mUndos.Remove(element);
        _targetedBaselines.Remove(element);
        if (_baselineElement == element)
        {
            recordedSnapshot = null;
            _baselineElement = null;
        }
    }

    /// <summary>
    /// Records an undo if any values have changed. This should be called whenever some editing activity has finished.
    /// For example, whenever a value changes in a text box or whenever a drag has finished.
    /// </summary>
    public void TryRecord()
    {
        var canUndo = recordedSnapshot != null &&
            _selectedState.SelectedElement != null &&
            isRecordingUndos &&
            // We should allow undos when selected state is null. This can happen when
            // the user deletes an existing state
            //_selectedState.SelectedStateSave != null &&
            !_areUndoLocksActive();

        ///////////////////////////////////////Early Out//////////////////////////////////////
        if(!canUndo)
        {
            return;
        }
        /////////////////////////////////////End Early Out////////////////////////////////////

        if (_baselineElement != _selectedState.SelectedElement)
        {
            // The selection moved while a lock was held: the baseline describes another element, so
            // there is nothing to diff; start the new element's baseline instead.
            CaptureBaseline();
            return;
        }

        // canUndo above requires both of these.
        UndoSnapshot baseline = recordedSnapshot!;
        ElementSave newElement = _selectedState.SelectedElement!;

        StateSave? newStateSave = _selectedState.SelectedStateSave;
        var currentCategory = _selectedState.SelectedStateCategorySave;

        StateSave? oldState = null;

        if (newStateSave != null)
        {
            if (currentCategory != null)
            {
                var category = baseline.Element.Categories.Find(item => item.Name == currentCategory.Name);
                oldState = category?.States.Find(item => item.Name == newStateSave.Name);
            }
            else
            {
                var stateName = newStateSave.Name;
                oldState = baseline.Element.States.Find(item => item.Name == stateName);
            }
        }

        // The live animation state, diffed against the baseline captured on selection / after the
        // previous record. baselineAnimations restores on undo; currentAnimations re-applies on redo.
        var baselineAnimations = baseline.Animations;
        var currentAnimations = _animationUndoProvider.GetCurrentAnimations(newElement);

        // Changes queued through RecordCrossElementVariableChangesAsAction make an action even when the selected
        // element did not change (a design token re-bake that touches only other elements).
        bool hasCrossElementChanges = _pendingCrossElementChangesMakeAction && _pendingCrossElementChanges.Count > 0;
        UndoSnapshot? undoSnapshot = TryGetUndoSnapshotToAdd(newStateSave, newElement, oldState,
            baseline.Element, baseline.CategoryName, baseline.StateName,
            baselineAnimations, currentAnimations, force: hasCrossElementChanges);

        if (undoSnapshot != null)
        {
            if(mUndos.ContainsKey(newElement))
            {
                var history = mUndos[newElement];

                var redoSnapshot = TryGetUndoSnapshotToAdd(oldState, baseline.Element, newStateSave, newElement, baseline.CategoryName, baseline.StateName,
                    currentAnimations, baselineAnimations, force: hasCrossElementChanges);

                AppendAction(newElement, history, undoSnapshot, redoSnapshot);

                if (_pendingCrossElementChanges.Count > 0)
                {
                    history.Actions[history.Actions.Count - 1].CrossElementVariableChanges = _pendingCrossElementChanges.ToList();
                    _pendingCrossElementChanges.Clear();
                    _pendingCrossElementChangesMakeAction = false;
                }

                if (_pendingAnimationRenames.Count > 0)
                {
                    history.Actions[history.Actions.Count - 1].AnimationRenames = _pendingAnimationRenames.ToList();
                    _pendingAnimationRenames.Clear();
                }

                if (_pendingProjectChanges.Count > 0)
                {
                    history.Actions[history.Actions.Count - 1].ProjectChanges = _pendingProjectChanges.ToList();
                    _pendingProjectChanges.Clear();
                }

                CaptureBaseline();

                _raiseUndosChanged(UndoOperation.HistoryAppended);
            }
            else
            {
                // This can happen when copy/pasting a new element and selecting it, so let's record the state
                // so future work an be undone
                CaptureBaseline();

            }
        }
    }

    /// <summary>
    /// Checks if anything has changed and if so returns an UndoSnapshot
    /// </summary>
    private UndoSnapshot? TryGetUndoSnapshotToAdd(StateSave? newState, ElementSave newElement,
        StateSave? oldState, ElementSave oldElement, string? categoryName, string? stateName,
        ElementAnimationsSave? oldAnimations, ElementAnimationsSave? newAnimations, bool force = false)
    {
        // The uncategorized states too, not just the selected one: adding, renaming or deleting a
        // category changes the default state's <Category>State variable while the category is selected.
        bool doStatesDiffer = FileManager.AreSaveObjectsEqual(oldState, newState) == false ||
            FileManager.AreSaveObjectsEqual(oldElement.States, newElement.States) == false;
        bool doStateCategoriesDiffer =
            FileManager.AreSaveObjectsEqual(oldElement.Categories, newElement.Categories) == false;
        bool doInstanceListsDiffer = FileManager.AreSaveObjectsEqual(oldElement.Instances, newElement.Instances) == false;
        bool doTypesDiffer = oldElement.BaseType != newElement.BaseType;
        bool doNamesDiffer = oldElement.Name != newElement.Name;
        bool doBehaviorsDiffer = FileManager.AreSaveObjectsEqual(oldElement.Behaviors, newElement.Behaviors) == false;
        bool doVariablesHiddenFromInstancesDiffer =
            FileManager.AreSaveObjectsEqual(oldElement.VariablesHiddenFromInstances, newElement.VariablesHiddenFromInstances) == false;
        bool doEventsDiffer = FileManager.AreSaveObjectsEqual(oldElement.Events, newElement.Events) == false;
        bool doAnimationsDiffer = FileManager.AreSaveObjectsEqual(oldAnimations, newAnimations) == false;

        // Why do we care if the user selected a different state?
        // This seems to cause bugs, and we don't care about undoing selections...
        //bool doesSelectedStateDiffer = recordedSnapshot.CategoryName != currentCategory?.Name ||
        //    recordedSnapshot.StateName != currentStateSave?.Name;

        // todo : need to add behavior differences
        UndoSnapshot? snapshotToAdd = null;

        bool didAnythingChange = doStatesDiffer || doStateCategoriesDiffer || doInstanceListsDiffer || doTypesDiffer || doNamesDiffer ||
            doBehaviorsDiffer || doVariablesHiddenFromInstancesDiffer || doEventsDiffer || doAnimationsDiffer
            //|| doesSelectedStateDiffer
            ;
        if (didAnythingChange || force)
        {
            // A null member means "unchanged, don't apply" when this snapshot is applied, which
            // the ElementSave types don't declare, so these nulls are forgiven. That works only for
            // members whose real value is never null; BaseType is null for an element with no base
            // type, so its change is marked by RestoresBaseType instead.
            var clone = CloneWithFixedEnumerations(oldElement);
            if (!doInstanceListsDiffer)
            {
                clone.Instances = null!;
            }
            if (!doStatesDiffer)
            {
                clone.States = null!;
            }

            if (!doStateCategoriesDiffer)
            {
                clone.Categories = null!;
            }
            if (!doNamesDiffer)
            {
                clone.Name = null!;
            }
            if (!doTypesDiffer)
            {
                clone.BaseType = null;
            }
            if(!doBehaviorsDiffer)
            {
                clone.Behaviors = null!;
            }
            if (!doVariablesHiddenFromInstancesDiffer)
            {
                clone.VariablesHiddenFromInstances = null!;
            }
            if (!doEventsDiffer)
            {
                clone.Events = null!;
            }

            snapshotToAdd = new UndoSnapshot
            {
                Element = clone,
                RestoresBaseType = doTypesDiffer,
                CategoryName = categoryName,
                StateName = stateName,
                // Null when unchanged (mirrors the States/Instances trick); otherwise the animations
                // to restore. oldAnimations being null but differing means the element had no
                // animations before, so restore to an empty save rather than null (null would read as
                // "no animation change to apply").
                Animations = doAnimationsDiffer
                    ? (oldAnimations != null ? FileManager.CloneSaveObject(oldAnimations) : new ElementAnimationsSave())
                    : null
            };
        }

        return snapshotToAdd;
    }

    public static ElementSave CloneWithFixedEnumerations(ElementSave elementSave)
    {
        ElementSave cloned = elementSave switch
        {
            ScreenSave screenSave => FileManager.CloneSaveObject(screenSave),
            ComponentSave componentSave => FileManager.CloneSaveObject(componentSave),
            StandardElementSave standard => FileManager.CloneSaveObject(standard),
            _ => throw new ArgumentException($"Unexpected element type {elementSave.GetType()}", nameof(elementSave))
        };
        {
            // Keep an undo snapshot's "unchanged" nulls (see TryGetUndoSnapshotToAdd), which the
            // serializer round trip would otherwise turn into empty lists.
            if(elementSave.States == null)
            {
                cloned.States = null!;
            }
            if(elementSave.Instances == null)
            {
                cloned.Instances = null!;
            }
            if(elementSave.Categories == null)
            {
                cloned.Categories = null!;
            }
            if(elementSave.Events == null)
            {
                cloned.Events = null!;
            }
            if(elementSave.Behaviors == null)
            {
                cloned.Behaviors = null!;
            }
            if (elementSave.VariablesHiddenFromInstances == null)
            {
                cloned.VariablesHiddenFromInstances = null!;
            }

            foreach (var state in cloned.AllStates)
            {
                state.FixEnumerations();
            }

        }
        return cloned;
    }

    public bool CanUndo()
    {
        var elementHistory = GetValidUndosForElement(_selectedState.SelectedElement);
        return CanUndo(elementHistory);
    }

    private bool CanUndo(ElementHistory? elementHistory)
    {
        if (elementHistory != null && elementHistory.Actions.Count != 0 && elementHistory.UndoIndex > -1)
        {
            return true;
        }

        return false;
    }

    private ElementHistory? GetValidUndosForElement(ElementSave? elementSave)
    {
        ElementHistory? elementHistory = null;

        if (elementSave != null && mUndos.ContainsKey(elementSave))
        {
            elementHistory = mUndos[elementSave];
        }

        return elementHistory;
    }

    public void PerformUndo()
    {
        var elementHistory = GetValidUndosForElement(_selectedState.SelectedElement);

        //////////////////////////////////////Early Out///////////////////////////////////////
        if (!CanUndo(elementHistory))
        {
            return;
        }
        if (!CanReplayAnimationRenames(elementHistory!.Actions[elementHistory.UndoIndex].AnimationRenames,
            _selectedState.SelectedElement!, isUndo: true))
        {
            return;
        }
        ////////////////////////////////////End Early Out/////////////////////////////////////

        var isLast = elementHistory!.UndoIndex == elementHistory.Actions.Count - 1;

        // CanUndo found this element's history, so an element is selected.
        ElementSave toApplyTo = _selectedState.SelectedElement!;

        if(isLast)
        {
            elementHistory.FinalState = CloneWithFixedEnumerations(toApplyTo);
        }

        var undoSnapshot = elementHistory.Actions.ElementAt(elementHistory.UndoIndex);

        AddedAndRemovedInstances? addedAndRemovedInstances = null;

        if (toApplyTo != null)
        {
            ElementSave beforeRestore = CloneWithFixedEnumerations(toApplyTo);
            addedAndRemovedInstances = ApplyUndoSnapshotToElement(undoSnapshot.UndoState, toApplyTo, true,
                out bool shouldRefreshWireframe,
                out bool shouldRefreshStateTreeView,
                out bool shouldRefreshBehaviorView);

            ReplayCrossElementVariableChanges(undoSnapshot.CrossElementVariableChanges, isUndo: true);
            ReplayAnimationRenames(undoSnapshot.AnimationRenames, toApplyTo, isUndo: true);
            ReplayProjectChanges(undoSnapshot.ProjectChanges, isUndo: true);

            //if (undoSnapshot.UndoState.CategoryName != _selectedState.SelectedStateCategorySave?.Name ||
            //    undoSnapshot.UndoState.StateName != _selectedState.SelectedStateSave?.Name)
            //{

            ReselectRestoredState(toApplyTo, undoSnapshot.UndoState);

            var newIndex = elementHistory.UndoIndex - 1;

            //if (isLast)
            //{
            //    RecordUndo();
            //}

            elementHistory.UndoIndex = newIndex;
            DoAfterUndoLogic(toApplyTo, shouldRefreshWireframe, shouldRefreshStateTreeView,
                shouldRefreshBehaviorView,
                addedAndRemovedInstances, beforeRestore, undoSnapshot.RedoState?.Element);
        }
    }

    /// <summary>
    /// Restoring a snapshot replaces the element's states and categories with clones, so the selected
    /// state or category is a stale object. Select the live one with the snapshot's names; a category
    /// selected without a state is reselected as the category.
    /// </summary>
    private void ReselectRestoredState(ElementSave element, UndoSnapshot snapshot)
    {
        StateSave? state;
        StateSaveCategory? category = null;
        if (!string.IsNullOrEmpty(snapshot.CategoryName))
        {
            category = element.Categories.FirstOrDefault(item => item.Name == snapshot.CategoryName);
            state = category?.States.FirstOrDefault(item => item.Name == snapshot.StateName);
        }
        else
        {
            state = element.States.FirstOrDefault(item => item.Name == snapshot.StateName);
        }

        isRecordingUndos = false;
        if (state != null)
        {
            _selectedState.SelectedStateSave = state;
        }
        else if (category != null && string.IsNullOrEmpty(snapshot.StateName))
        {
            _selectedState.SelectedStateCategorySave = category;
        }
        isRecordingUndos = true;
    }

    private void DoAfterUndoLogic(ElementSave toApplyTo,
        bool shouldRefreshWireframe,
        bool shouldRefreshStateTreeView,
        bool shouldRefreshBehaviorView,
        AddedAndRemovedInstances? addedAndRemovedInstances,
        ElementSave beforeRestore,
        ElementSave? otherSide)
    {
        // An undo or redo has the same effect on the rest of the app as typing the value: whatever the
        // snapshot held for a variable a reference row feeds, the row's followers re-read their sources
        // (#6868). Before the baseline, so the next edit starts from the cascaded values, and with no undo
        // lock held, so no history entry is added.
        _variableReferenceLogic.Value.ReapplyReferences(toApplyTo, beforeRestore, otherSide);

        _raiseUndosChanged(UndoOperation.Undo);

        _messenger.Send(new AfterUndoMessage());

        // After AfterUndo, not before: the animation plugin repaints its tab from the restored .ganx
        // there, and the baseline reads the tab's live animations. A baseline taken first holds the
        // pre-undo ones, so the InstanceAdd / InstancesDelete notifications below (the undo plugin
        // answers each with RecordUndo) diffed them as an edit, appended it, and dropped the redo tail.
        CaptureBaseline();

        _guiCommands.RefreshElementTreeView(toApplyTo);

        if(addedAndRemovedInstances != null)
        {
            foreach(var addedInstance in addedAndRemovedInstances.Value.Added)
            {
                _pluginNotifier.InstanceAdd(toApplyTo, addedInstance);
            }
            _pluginNotifier.InstancesDelete(toApplyTo, addedAndRemovedInstances.Value.Removed);
        }

        if (shouldRefreshStateTreeView)
        {
            _guiCommands.RefreshStateTreeView();
        }

        if(shouldRefreshBehaviorView)
        {
            _guiCommands.BroadcastRefreshBehaviorView();
        }

        //PrintStatus("PerformUndo");

        // If an instance is removed
        // through an undo and if that
        // instance is the selected instance
        // then we want to refresh that.
        if (toApplyTo != null && _selectedState.SelectedElement == null)
        {
            _selectedState.SelectedElement = toApplyTo;
        }

        _fileCommands.TryAutoSaveProject();
        _fileCommands.TryAutoSaveCurrentElement();
    }

    public bool CanRedo()
    {
        var elementHistory = GetValidUndosForElement(_selectedState.SelectedElement);
        UndoSnapshot? redoSnapshot = GetRedoSnapshot(elementHistory);
        return CanRedo(elementHistory, redoSnapshot);
    }

    // A redo snapshot only comes from an existing history.
    private bool CanRedo([NotNullWhen(true)] ElementHistory? elementHistory, [NotNullWhen(true)] UndoSnapshot? redoSnapshot)
    {
        return elementHistory != null && redoSnapshot != null;
    }

    private UndoSnapshot? GetRedoSnapshot(ElementHistory? elementHistory) => GetActionToRedo(elementHistory)?.RedoState;

    private HistoryAction? GetActionToRedo(ElementHistory? elementHistory)
    {
        if (elementHistory == null)
        {
            return null;
        }

        var indexToApply = elementHistory.UndoIndex + 1;

        return indexToApply < elementHistory.Actions.Count ? elementHistory.Actions[indexToApply] : null;
    }

    public void PerformRedo()
    {
        var elementHistory = GetValidUndosForElement(_selectedState.SelectedElement);

        var actionToRedo = GetActionToRedo(elementHistory);
        UndoSnapshot? redoSnapshot = actionToRedo?.RedoState;

        //////////////////////////////////////Early Out//////////////////////////////////////////
        if (!CanRedo(elementHistory, redoSnapshot))
        {
            return;
        }
        if (!CanReplayAnimationRenames(actionToRedo!.AnimationRenames, _selectedState.SelectedElement!, isUndo: false))
        {
            return;
        }
        ////////////////////////////////////End Early Out////////////////////////////////////////

        ElementSave? toApplyTo = _selectedState.SelectedElement;

        AddedAndRemovedInstances? addedAndRemoved = null;

        if (toApplyTo != null)
        {
            ElementSave beforeRestore = CloneWithFixedEnumerations(toApplyTo);
            addedAndRemoved = ApplyUndoSnapshotToElement(redoSnapshot, toApplyTo, true,
                out bool shouldRefreshWireframe,
                out bool shouldRefreshStateTreeView,
                out bool shouldRefreshBehaviorView);

            ReplayCrossElementVariableChanges(actionToRedo!.CrossElementVariableChanges, isUndo: false);
            ReplayAnimationRenames(actionToRedo.AnimationRenames, toApplyTo, isUndo: false);
            ReplayProjectChanges(actionToRedo.ProjectChanges, isUndo: false);

            ReselectRestoredState(toApplyTo, redoSnapshot);

            elementHistory.UndoIndex++;

            DoAfterUndoLogic(toApplyTo, shouldRefreshWireframe,
                shouldRefreshStateTreeView,
                shouldRefreshBehaviorView,
                addedAndRemoved, beforeRestore, actionToRedo!.UndoState.Element);

        }

    }

    public void ApplyUndoSnapshotToElement(UndoSnapshot undoSnapshot, ElementSave toApplyTo, bool propagateNameChanges)
    {
        ApplyUndoSnapshotToElement(undoSnapshot, toApplyTo, propagateNameChanges, out bool _, out bool _, out bool _);
    }

    /// <summary>
    /// Queues changes made to elements other than the selected one, to be attached to the action
    /// recorded when the last undo lock is released. Ignored when no lock is held, since no action
    /// would record them.
    /// </summary>
    public void RecordCrossElementVariableChanges(IEnumerable<CrossElementVariableChange> changes)
    {
        if (_areUndoLocksActive())
        {
            _pendingCrossElementChanges.AddRange(changes);
        }
    }

    private bool _pendingCrossElementChangesMakeAction;

    /// <summary>
    /// As <see cref="RecordCrossElementVariableChanges"/>, but the changes are recorded as an action of the selected
    /// element even when that element itself did not change.
    /// </summary>
    public void RecordCrossElementVariableChangesAsAction(IEnumerable<CrossElementVariableChange> changes)
    {
        if (_areUndoLocksActive())
        {
            _pendingCrossElementChanges.AddRange(changes);
            _pendingCrossElementChangesMakeAction = true;
        }
    }

    /// <summary>
    /// Drops queued cross-element changes that no recorded action claimed. Called once the last lock
    /// is released and recording has run.
    /// </summary>
    public void DiscardPendingCrossElementChanges()
    {
        _pendingCrossElementChangesMakeAction = false;
        _pendingCrossElementChanges.Clear();
        _pendingAnimationRenames.Clear();
        _pendingProjectChanges.Clear();
    }

    /// <summary>
    /// Queues a project change to be attached to the action recorded when the last undo lock is released. Ignored when
    /// no lock is held, since no action would record it.
    /// </summary>
    public void RecordProjectChange(Action undo, Action redo)
    {
        if (_areUndoLocksActive())
        {
            _pendingProjectChanges.Add(new ProjectUndoChange(undo, redo));
        }
    }

    private static void ReplayProjectChanges(List<ProjectUndoChange>? changes, bool isUndo)
    {
        if (changes == null)
        {
            return;
        }
        foreach (ProjectUndoChange change in isUndo ? Enumerable.Reverse(changes) : changes)
        {
            (isUndo ? change.Undo : change.Redo)();
        }
    }

    /// <summary>
    /// Queues an animation rename to be attached to the action recorded when the last undo lock is
    /// released. Ignored when no lock is held, since no action would record it.
    /// </summary>
    public void RecordAnimationRename(string oldName, string newName)
    {
        if (_areUndoLocksActive())
        {
            _pendingAnimationRenames.Add(new CrossElementAnimationRename { OldName = oldName, NewName = newName });
        }
    }

    // Whether every animation rename of the action can run in the given direction. An animation
    // already using the name the rename would give back (or forward) is refused up front, so the
    // undo or redo changes nothing rather than half of it.
    private bool CanReplayAnimationRenames(List<CrossElementAnimationRename>? renames, ElementSave element, bool isUndo)
    {
        if (renames == null)
        {
            return true;
        }
        foreach (CrossElementAnimationRename rename in renames)
        {
            if (!_animationUndoProvider.CanRenameAnimation(element, isUndo ? rename.OldName : rename.NewName))
            {
                return false;
            }
        }
        return true;
    }

    // Runs the rename (undo: backwards, redo: forwards) over the other elements that play the
    // animation now, which includes copies made after the rename that no history entry records.
    private void ReplayAnimationRenames(List<CrossElementAnimationRename>? renames, ElementSave element, bool isUndo)
    {
        if (renames == null)
        {
            return;
        }
        foreach (CrossElementAnimationRename rename in isUndo ? Enumerable.Reverse(renames) : renames)
        {
            _animationUndoProvider.RenameAnimationReferences(element,
                isUndo ? rename.NewName : rename.OldName,
                isUndo ? rename.OldName : rename.NewName);
        }
    }

    /// <summary>
    /// Reverses (undo) or re-applies (redo) each cross-element change attached to an action, skipping
    /// an element, instance, or state deleted since the action was recorded. An instance or state the
    /// container's own undo replaced with a clone is found again by name. Mirrors a normal edit:
    /// saves each element it touches and notifies plugins via the same VariableSet event a live edit
    /// fires.
    /// </summary>
    private void ReplayCrossElementVariableChanges(List<CrossElementVariableChange>? changes, bool isUndo)
    {
        if (changes == null)
        {
            return;
        }

        IEnumerable<CrossElementVariableChange> ordered = isUndo ? Enumerable.Reverse(changes) : changes;

        foreach (var change in ordered)
        {
            // Whole-element deletion is a separate, non-undoable action (its own history is discarded
            // with it) - the deleted element's object can still be referenced here since C# references
            // don't get cleared by removing it from the project's element lists, so this must be
            // checked explicitly or a stale reference resurrects a file for a screen/component the
            // user already deleted.
            if (_projectProvider.GumProjectSave?.AllElements.Contains(change.Container) != true)
            {
                continue;
            }

            var instance = ResolveInstance(change);
            var state = ResolveState(change);
            if ((change.Instance != null && instance == null) || state == null)
            {
                continue;
            }

            bool didChange = change.BeforeList != null || change.AfterList != null
                ? ApplyCrossElementVariableListChange(state,
                    isUndo ? change.AfterList : change.BeforeList,
                    isUndo ? change.BeforeList : change.AfterList)
                : ApplyCrossElementVariableChange(state,
                    isUndo ? change.After : change.Before,
                    isUndo ? change.Before : change.After);

            if (didChange)
            {
                _fileCommands.TryAutoSaveElement(change.Container);
                _pluginNotifier.VariableSet(change.Container, instance, change.RootName, null);
            }
        }
    }

    // Undo on the container swaps its instances and category states for clones, so a captured
    // reference goes stale without the object being deleted; fall back to the same name.
    private static InstanceSave? ResolveInstance(CrossElementVariableChange change)
    {
        if (change.Instance == null || change.Container.Instances.Contains(change.Instance))
        {
            return change.Instance;
        }
        return change.Container.Instances.FirstOrDefault(item => item.Name == change.Instance.Name);
    }

    private static StateSave? ResolveState(CrossElementVariableChange change)
    {
        if (change.Container.AllStates.Contains(change.State))
        {
            return change.State;
        }
        var states = change.CategoryName == null
            ? change.Container.States
            : change.Container.Categories.FirstOrDefault(category => category.Name == change.CategoryName)?.States;
        return states?.FirstOrDefault(item => item.Name == change.State.Name);
    }

    /// <summary>
    /// Moves one variable in <paramref name="state"/> from <paramref name="from"/> to
    /// <paramref name="to"/> (null meaning absent). Returns whether anything changed. Restoring a
    /// removed variable is skipped if one with that name exists again; modifying one is skipped unless
    /// it still holds exactly what the action left, so an edit made since is never overwritten.
    /// </summary>
    private static bool ApplyCrossElementVariableChange(StateSave state, VariableSave? from, VariableSave? to)
    {
        var variables = state.Variables;

        // Match by name, not by the captured object reference: StateSave.SetValue creates a NEW
        // VariableSave when none exists under that name, so a value re-assigned since is a different
        // object with the same Name.
        var existing = variables.FirstOrDefault(v => v.Name == (from ?? to)!.Name);

        if (to == null)
        {
            if (existing == null)
            {
                return false;
            }
            variables.Remove(existing);
            return true;
        }

        if (from == null)
        {
            if (existing != null)
            {
                return false;
            }
            variables.Add(to.Clone());
            return true;
        }

        if (existing == null || existing.Type != from.Type || !Equals(existing.Value, from.Value))
        {
            return false;
        }
        existing.Name = to.Name;
        existing.Type = to.Type;
        existing.Value = to.Value;
        return true;
    }

    /// <summary>
    /// Moves one variable list in <paramref name="state"/> from <paramref name="from"/> to
    /// <paramref name="to"/> (null meaning absent). Restoring a removed list is skipped if one with that
    /// name exists again; removing or modifying one is skipped unless it still holds exactly what the
    /// action left, so an edit made since is never overwritten. Returns whether anything changed.
    /// </summary>
    private static bool ApplyCrossElementVariableListChange(StateSave state, VariableListSave? from, VariableListSave? to)
    {
        var existing = state.VariableLists.FirstOrDefault(list => list.Name == (from ?? to)!.Name);

        if (from == null)
        {
            if (existing != null)
            {
                return false;
            }
            state.VariableLists.Add(to!.Clone());
            return true;
        }

        if (existing == null || !existing.ValueAsIList.Cast<object>().SequenceEqual(from.ValueAsIList.Cast<object>()))
        {
            return false;
        }

        if (to == null)
        {
            state.VariableLists.Remove(existing);
            return true;
        }

        existing.ValueAsIList.Clear();
        foreach (var item in to.ValueAsIList)
        {
            existing.ValueAsIList.Add(item);
        }
        return true;
    }

    private AddedAndRemovedInstances? ApplyUndoSnapshotToElement(UndoSnapshot undoSnapshot, ElementSave toApplyTo,
        bool propagateNameChanges, out bool shouldRefreshWireframe,
        out bool shouldRefreshStateTreeView,
        out bool shouldRefreshBehaviorView)
    {

        var elementInUndoSnapshot = undoSnapshot.Element;

        // Undos can persist after they have been applied. When they persist, they are used
        // to figure out the undo history, and when this happens instances within the undo snapshot
        // may be modified. We want to make sure that we do not shrae any instances between the undo
        // snapshot and the actual instance, so we should clone it if it is a full applicatoin (propagateNameChanges == true);
        if(propagateNameChanges == true)
        {
            elementInUndoSnapshot = CloneWithFixedEnumerations(elementInUndoSnapshot);
        }

        shouldRefreshWireframe = false;
        shouldRefreshStateTreeView = false;
        shouldRefreshBehaviorView = false;

        Dictionary<string, string>? previousExposedNames = null;
        List<(string Name, string Type)>? previousCustomVariables = null;

        if (propagateNameChanges && elementInUndoSnapshot.States != null)
        {
            previousExposedNames = new Dictionary<string, string>();
            previousCustomVariables = new List<(string Name, string Type)>();
            foreach (var currentState in toApplyTo.States)
            {
                foreach (var variable in currentState.Variables)
                {
                    if (!string.IsNullOrEmpty(variable.ExposedAsName))
                        previousExposedNames[variable.Name] = variable.ExposedAsName;
                    if (variable.IsCustomVariable)
                        previousCustomVariables.Add((variable.Name, variable.Type));
                }
            }
        }

        if (elementInUndoSnapshot.States != null)
        {
            foreach (var state in elementInUndoSnapshot.States)
            {
                var matchingState = toApplyTo.States.Find(item => item.Name == state.Name);
                if (matchingState != null)
                {
                    ApplyStateVariables(state, matchingState, toApplyTo);
                }
            }

        }

        if (previousExposedNames != null)
        {
            PropagateVariableRenames(toApplyTo, previousExposedNames, previousCustomVariables!);
        }

        if (elementInUndoSnapshot.Categories != null)
        {
            AddAndRemoveCategories(elementInUndoSnapshot.Categories, toApplyTo.Categories, toApplyTo);
            shouldRefreshStateTreeView = true;
            // todo - need to handle renames
            if (propagateNameChanges)
            {

            }
        }

        if (propagateNameChanges && (elementInUndoSnapshot.States != null || elementInUndoSnapshot.Categories != null))
        {
            RestoreCategoryStateConverters(toApplyTo);
        }

        if(elementInUndoSnapshot.Behaviors != null)
        {
            AddAndRemoveBehaviors(elementInUndoSnapshot.Behaviors, toApplyTo.Behaviors, toApplyTo);
            shouldRefreshStateTreeView = true;
            shouldRefreshBehaviorView = true;
        }

        if (elementInUndoSnapshot.VariablesHiddenFromInstances != null)
        {
            toApplyTo.VariablesHiddenFromInstances.Clear();
            toApplyTo.VariablesHiddenFromInstances.AddRange(elementInUndoSnapshot.VariablesHiddenFromInstances);
        }

        AddedAndRemovedInstances? addedAndRemovedInstances = null;

        if (elementInUndoSnapshot.Instances != null)
        {
            addedAndRemovedInstances = AddAndRemoveInstances(elementInUndoSnapshot.Instances, toApplyTo.Instances, toApplyTo);
            shouldRefreshWireframe = true;
        }
        if (!string.IsNullOrEmpty(elementInUndoSnapshot.Name))
        {
            string oldName = toApplyTo.Name;
            toApplyTo.Name = elementInUndoSnapshot.Name;
            if (propagateNameChanges)
            {
                _renameLogic.HandleRename(toApplyTo, (InstanceSave?)null, oldName, NameChangeAction.Rename, askAboutRename: false);
            }
        }
        if (undoSnapshot.RestoresBaseType)
        {
            toApplyTo.BaseType = elementInUndoSnapshot.BaseType;
        }
        if (elementInUndoSnapshot.Events != null)
        {
            toApplyTo.Events.Clear();
            toApplyTo.Events.AddRange(elementInUndoSnapshot.Events);
        }

        // Restore animations only on a real apply. The History tab calls this with
        // propagateNameChanges == false to dry-run snapshots against a throwaway element clone; doing
        // the .ganx write there would corrupt the on-disk animations just to build a description.
        if (propagateNameChanges && undoSnapshot.Animations != null)
        {
            _animationUndoProvider.ApplyAnimations(toApplyTo, undoSnapshot.Animations);
        }

        return addedAndRemovedInstances;
    }

    /// <summary>
    /// Snapshots are serialized copies, which drop each "&lt;Category&gt;State" variable's converter
    /// (the list of the category's states); put it back on the variables an undo restored.
    /// </summary>
    private void RestoreCategoryStateConverters(ElementSave element)
    {
        StateSave? defaultState = element.DefaultState;
        if (defaultState == null)
        {
            return;
        }
        foreach (StateSaveCategory category in element.Categories)
        {
            if (defaultState.GetVariableSave(category.Name + "State") is { CustomTypeConverter: null } variable)
            {
                variable.CustomTypeConverter = new AvailableStatesConverter(category.Name, _selectedState);
            }
        }
    }

    void ApplyStateVariables(StateSave undoStateSave, StateSave toApplyTo, ElementSave parent)
    {
        UndoStateHelper.SetStateContentsFrom(toApplyTo, undoStateSave);
    }

    private void PropagateVariableRenames(ElementSave parent,
        Dictionary<string, string> previousExposedNames,
        List<(string Name, string Type)> previousCustomVariables)
    {
        var elementsNeedingSave = new HashSet<ElementSave>();

        // Handle exposed variable renames
        foreach (var state in parent.States)
        {
            foreach (var variable in state.Variables)
            {
                if (!string.IsNullOrEmpty(variable.ExposedAsName) &&
                    previousExposedNames.TryGetValue(variable.Name, out var previousExposedAsName) &&
                    previousExposedAsName != variable.ExposedAsName)
                {
                    var varChanges = _renameLogic.GetChangesForRenamedVariable(parent, variable.Name, previousExposedAsName);
                    _renameLogic.ApplyVariableRenameChanges(varChanges, previousExposedAsName, variable.ExposedAsName, elementsNeedingSave);
                }
            }
        }

        // Handle custom variable renames (matched by type heuristic)
        var currentCustomVariables = parent.States
            .SelectMany(s => s.Variables.Where(v => v.IsCustomVariable))
            .Select(v => (v.Name, v.Type))
            .Distinct()
            .ToList();

        var disappearedCustomVars = previousCustomVariables
            .Where(prev => !currentCustomVariables.Any(c => c.Name == prev.Name))
            .ToList();
        var appearedCustomVars = currentCustomVariables
            .Where(curr => !previousCustomVariables.Any(prev => prev.Name == curr.Name))
            .ToList();

        foreach (var disappeared in disappearedCustomVars)
        {
            var matchingAppeared = appearedCustomVars.FirstOrDefault(a => a.Type == disappeared.Type);
            if (matchingAppeared == default) continue;
            appearedCustomVars.Remove(matchingAppeared);
            var varChanges = _renameLogic.GetChangesForRenamedVariable(parent, disappeared.Name, disappeared.Name);
            _renameLogic.ApplyVariableRenameChanges(varChanges, disappeared.Name, matchingAppeared.Name, elementsNeedingSave);
        }

        foreach (var element in elementsNeedingSave)
        {
            _fileCommands.TryAutoSaveElement(element);
        }
    }

    private void AddAndRemoveBehaviors(List<ElementBehaviorReference> undoList, List<ElementBehaviorReference> listToApplyTo, ElementSave parent)
    {
        if (listToApplyTo != null && undoList != null)
        {
            listToApplyTo.Clear();

            foreach (var behavior in undoList)
            {
                listToApplyTo.Add(behavior);
            }
        }
    }

    private void AddAndRemoveCategories(List<StateSaveCategory> undoList, List<StateSaveCategory> listToApplyTo, ElementSave parent)
    {
        if (listToApplyTo != null && undoList != null)
        {
            listToApplyTo.Clear();

            foreach (var category in undoList)
            {
                foreach (var state in category.States)
                {
                    state.ParentContainer = parent;
                }
                listToApplyTo.Add(category);
            }
        }
    }

    record struct AddedAndRemovedInstances(InstanceSave[] Added, InstanceSave[] Removed);

    AddedAndRemovedInstances AddAndRemoveInstances(List<InstanceSave>? undoList, List<InstanceSave>? listToApplyTo, ElementSave parent)
    {
        InstanceSave[] added = Array.Empty<InstanceSave>();
        InstanceSave[] removed = Array.Empty<InstanceSave>();

        if (listToApplyTo != null && undoList != null)
        {
            var oldNames = new HashSet<string>(listToApplyTo.Select(item => item.Name));
            var newNames = new HashSet<string>(undoList.Select(item => item.Name));

            var namesToRemove = oldNames.Except(newNames).ToList();

            removed = listToApplyTo.Where(item => namesToRemove.Contains(item.Name)).ToArray();
            added = undoList.Where(item => !oldNames.Contains(item.Name)).ToArray();

            listToApplyTo.Clear();

            foreach (var undoItem in undoList)
            {
                undoItem.ParentContainer = parent;
                listToApplyTo.Add(undoItem);
            }
        }

        return new AddedAndRemovedInstances(added, removed);
    }

    /// <summary>
    /// Writes each change into every snapshot taken of its element (the baseline, the targeted baseline and
    /// both sides of every history action), so applying one later restores the new value.
    /// </summary>
    public void RebaseStoredValues(IReadOnlyList<StoredValueChange> changes)
    {
        HashSet<ElementSave> rebased = new HashSet<ElementSave>();
        foreach (StoredValueChange change in changes)
        {
            if (recordedSnapshot != null && _baselineElement == change.Element)
            {
                Rebase(recordedSnapshot.Element, change);
            }
            if (_targetedBaselines.TryGetValue(change.Element, out UndoSnapshot? targeted))
            {
                Rebase(targeted.Element, change);
            }
            if (mUndos.TryGetValue(change.Element, out ElementHistory? history))
            {
                foreach (HistoryAction action in history.Actions)
                {
                    Rebase(action.UndoState.Element, change);
                    if (action.RedoState != null)
                    {
                        Rebase(action.RedoState.Element, change);
                    }
                }
                rebased.Add(change.Element);
            }
        }
        // The cached descriptions can show a rebased value.
        foreach (ElementSave element in rebased)
        {
            RefreshDescriptions(element, mUndos[element]);
        }
    }

    /// <summary>
    /// Writes <paramref name="newReference"/> over <paramref name="oldReference"/> in the token rows and BBCode tags of every
    /// snapshot taken of every element, as <see cref="RenameBehaviorInSnapshots"/> does for behaviors (#9018).
    /// </summary>
    public void RewriteTokenReferenceInSnapshots(string oldReference, string newReference)
    {
        void Rewrite(ElementSave? snapshotElement)
        {
            if (snapshotElement != null)
            {
                DesignTokenUsages.RewriteInElement(snapshotElement, oldReference, newReference);
            }
        }

        Rewrite(recordedSnapshot?.Element);
        foreach (UndoSnapshot targeted in _targetedBaselines.Values)
        {
            Rewrite(targeted.Element);
        }
        foreach (KeyValuePair<ElementSave, ElementHistory> pair in mUndos)
        {
            ElementHistory history = pair.Value;
            Rewrite(history.FinalState);
            foreach (HistoryAction action in history.Actions)
            {
                Rewrite(action.UndoState.Element);
                Rewrite(action.RedoState?.Element);
            }
            RefreshDescriptions(pair.Key, history);
        }
    }

    /// <summary>
    /// Writes <paramref name="newName"/> over <paramref name="oldName"/> in the behavior references of every
    /// snapshot taken of every element (the baseline, the targeted baselines, both sides of every history
    /// action and each history's final state), so replaying an older step after a behavior was renamed
    /// does not bring the old name back (#7019).
    /// </summary>
    public void RenameBehaviorInSnapshots(string oldName, string newName)
    {
        bool Rename(ElementSave? snapshotElement)
        {
            bool renamed = false;
            // A snapshot's Behaviors is null when its action did not change them.
            foreach (ElementBehaviorReference reference in snapshotElement?.Behaviors ?? new List<ElementBehaviorReference>())
            {
                if (reference.BehaviorName == oldName)
                {
                    reference.BehaviorName = newName;
                    renamed = true;
                }
            }
            return renamed;
        }

        Rename(recordedSnapshot?.Element);
        foreach (UndoSnapshot targeted in _targetedBaselines.Values)
        {
            Rename(targeted.Element);
        }
        foreach (KeyValuePair<ElementSave, ElementHistory> pair in mUndos)
        {
            ElementHistory history = pair.Value;
            bool renamed = Rename(history.FinalState);
            foreach (HistoryAction action in history.Actions)
            {
                renamed |= Rename(action.UndoState.Element);
                renamed |= Rename(action.RedoState?.Element);
            }
            // The cached descriptions name the old behavior.
            if (renamed)
            {
                RefreshDescriptions(pair.Key, history);
            }
        }
    }

    // A snapshot's States and Categories are null when its action did not change them, so there is
    // nothing stale to fix there.
    private static void Rebase(ElementSave snapshotElement, StoredValueChange change)
    {
        IEnumerable<StateSave>? states = change.CategoryName == null
            ? snapshotElement.States
            : snapshotElement.Categories?.FirstOrDefault(item => item.Name == change.CategoryName)?.States;
        StateSave? state = states?.FirstOrDefault(item => item.Name == change.StateName);
        if (state == null)
        {
            return;
        }

        // A snapshot from before the reference row existed has no row to give the variable a value, and
        // restoring it must take the variable away again.
        if (!HasReferenceRowFor(state, change.VariableName))
        {
            return;
        }

        VariableSave? variable = state.Variables.FirstOrDefault(item => item.Name == change.VariableName);
        if (variable == null)
        {
            variable = new VariableSave { Name = change.VariableName, Type = change.VariableType ?? "float" };
            state.Variables.Add(variable);
        }
        variable.Value = change.Value;
        variable.SetsValue = true;
    }

    // The row list of a variable's owner: "Background.Red" is fed by "Background.VariableReferences",
    // "Width" by "VariableReferences".
    private static bool HasReferenceRowFor(StateSave state, string variableName)
    {
        int dot = variableName.IndexOf('.');
        string owner = dot < 0 ? string.Empty : variableName.Substring(0, dot);
        return state.VariableLists.Any(list =>
            list.GetRootName() == "VariableReferences" &&
            (list.SourceObject ?? string.Empty) == owner &&
            list.ValueAsIList?.Count > 0);
    }

    public void Clear()
    {
        mUndos.Clear();
        recordedSnapshot = null;
        _baselineElement = null;
        _targetedBaselines.Clear();
    }

    /// <summary>
    /// Moves each element's history onto the element of the same name in <paramref name="reloaded"/>,
    /// the same project reopened, when the reload left it (file and animations) and every element its
    /// cross-element changes touch unchanged; drops the rest. Those changes are re-pointed at the reloaded elements, so undo
    /// still replays them in full. Only elements still in <paramref name="previous"/> carry over: one
    /// a reload from disk replaced left its history behind, and would match the same reloaded
    /// element as its replacement.
    /// </summary>
    public void CarryOverTo(GumProjectSave previous, GumProjectSave reloaded)
    {
        HashSet<ElementSave> live = previous.AllElements.ToHashSet();
        Dictionary<ElementSave, ElementSave?> matches = new Dictionary<ElementSave, ElementSave?>();
        ElementSave? UnchangedMatch(ElementSave old)
        {
            if (!matches.TryGetValue(old, out ElementSave? match))
            {
                match = reloaded.AllElements.FirstOrDefault(element => element.GetType() == old.GetType() && element.Name == old.Name);
                if (match != null && !AreEqual(old, match))
                {
                    match = null;
                }
                matches[old] = match;
            }
            return match;
        }

        List<KeyValuePair<ElementSave, ElementHistory>> carried = new List<KeyValuePair<ElementSave, ElementHistory>>();
        foreach (KeyValuePair<ElementSave, ElementHistory> pair in mUndos)
        {
            if (!live.Contains(pair.Key))
            {
                continue;
            }
            ElementSave? match = UnchangedMatch(pair.Key);
            // The element file alone does not cover its animations sidecar, which undo also writes.
            if (match != null && !DoAnimationsMatchHistory(pair.Value, match))
            {
                continue;
            }
            List<CrossElementVariableChange> changes = pair.Value.Actions
                .SelectMany(action => action.CrossElementVariableChanges ?? Enumerable.Empty<CrossElementVariableChange>())
                .ToList();
            // An undo that skipped a changed container would restore this element but not the other.
            if (match == null || changes.Any(change => UnchangedMatch(change.Container) == null))
            {
                continue;
            }
            foreach (CrossElementVariableChange change in changes)
            {
                // Instance and state are found again by name on replay.
                change.Container = UnchangedMatch(change.Container)!;
            }
            carried.Add(new KeyValuePair<ElementSave, ElementHistory>(match, pair.Value));
        }

        Clear();
        foreach (KeyValuePair<ElementSave, ElementHistory> pair in carried)
        {
            mUndos.Add(pair.Key, pair.Value);
        }
    }

    // Whether reloaded's animations are the ones the history holds at its current position: those
    // after the nearest applied action that changed them, else those before the nearest undone one.
    // A history that never touched animations never writes them, so any animations match it.
    private bool DoAnimationsMatchHistory(ElementHistory history, ElementSave reloaded)
    {
        ElementAnimationsSave? expected = null;
        for (int i = history.UndoIndex; i >= 0 && expected == null; i--)
        {
            expected = history.Actions[i].RedoState?.Animations;
        }
        for (int i = history.UndoIndex + 1; i < history.Actions.Count && expected == null; i++)
        {
            expected = history.Actions[i].UndoState.Animations;
        }
        if (expected == null)
        {
            return true;
        }

        // A snapshot stores "no animations" as an empty save; the provider returns null for it.
        ElementAnimationsSave current = _animationUndoProvider.GetCurrentAnimations(reloaded) ?? new ElementAnimationsSave();
        return FileManager.AreSaveObjectsEqual(FileManager.CloneSaveObject(expected), FileManager.CloneSaveObject(current));
    }

    // Compares round-tripped copies: an element edited in memory and the same element read back from
    // its file serialize differently (a variable's empty Type, say) until both have been through the
    // serializer once.
    private static bool AreEqual(ElementSave first, ElementSave second) => (first, second) switch
    {
        (ScreenSave a, ScreenSave b) => FileManager.AreSaveObjectsEqual(FileManager.CloneSaveObject(a), FileManager.CloneSaveObject(b)),
        (ComponentSave a, ComponentSave b) => FileManager.AreSaveObjectsEqual(FileManager.CloneSaveObject(a), FileManager.CloneSaveObject(b)),
        (StandardElementSave a, StandardElementSave b) => FileManager.AreSaveObjectsEqual(FileManager.CloneSaveObject(a), FileManager.CloneSaveObject(b)),
        _ => false,
    };
}
