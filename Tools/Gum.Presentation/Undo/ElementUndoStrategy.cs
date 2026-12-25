using Gum.Commands;
using Gum.DataTypes;
using Gum.ProjectServices.Editing;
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

namespace Gum.Undo;

/// <summary>
/// The element side of undo: granular per-state / per-instance diffing, category and behavior list
/// changes, rename propagation, hidden-variable changes, and the replay of a step's cross-element and
/// project changes. Steps go into the project's one <see cref="UndoHistory"/>, which
/// <see cref="UndoManager"/> owns; this class also applies project-only steps.
/// </summary>
public class ElementUndoStrategy
{
    private readonly ISelectedState _selectedState;
    private readonly IUndoRenameLogic _renameLogic;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileCommands _fileCommands;
    private readonly IUndoPluginNotifier _pluginNotifier;
    private readonly IAnimationUndoProvider _animationUndoProvider;
    private readonly IReferenceFinderProjectProvider _projectProvider;
    private readonly Lazy<IVariableReferenceLogic> _variableReferenceLogic;
    private readonly Func<bool> _areUndoLocksActive;
    private readonly UndoHistory _history;
    private readonly ICategoryVariablePropagator _categoryVariablePropagator;

    // The baseline of each element that may change before the next record: the selected element's
    // (captured on selection) and any a caller named with RequestLock(element) (#4692).
    private readonly Dictionary<ElementSave, UndoSnapshot> _baselines = new Dictionary<ElementSave, UndoSnapshot>();

    // The element the selection baseline was taken from. The selection can change while a lock is held
    // (a tree drop selects the element it lands in), and that baseline then records nothing.
    private ElementSave? _selectionBaselineElement;

    // The elements a caller named with RequestLock(element), and those included because they inherit from a changed one.
    // Both record even when the selection has moved off them.
    private readonly HashSet<ElementSave> _namedElements = new HashSet<ElementSave>();
    private readonly HashSet<ElementSave> _inheritingElements = new HashSet<ElementSave>();

    /// <summary>The selected element's baseline; null when nothing is selected.</summary>
    public UndoSnapshot? RecordedSnapshot =>
        _selectionBaselineElement != null && _baselines.TryGetValue(_selectionBaselineElement, out UndoSnapshot? snapshot) ? snapshot : null;

    public ElementUndoStrategy(ISelectedState selectedState,
        IUndoRenameLogic renameLogic,
        IGuiCommands guiCommands,
        IFileCommands fileCommands,
        IUndoPluginNotifier pluginNotifier,
        IAnimationUndoProvider animationUndoProvider,
        IReferenceFinderProjectProvider projectProvider,
        Lazy<IVariableReferenceLogic> variableReferenceLogic,
        Func<bool> areUndoLocksActive,
        UndoHistory history,
        ICategoryVariablePropagator categoryVariablePropagator)
    {
        _categoryVariablePropagator = categoryVariablePropagator;
        _selectedState = selectedState;
        _renameLogic = renameLogic;
        _guiCommands = guiCommands;
        _fileCommands = fileCommands;
        _pluginNotifier = pluginNotifier;
        _animationUndoProvider = animationUndoProvider;
        _projectProvider = projectProvider;
        _variableReferenceLogic = variableReferenceLogic;
        _areUndoLocksActive = areUndoLocksActive;
        _history = history;
    }

    /// <summary>
    /// Starts over with the selected element's baseline, the "restore point" the next record compares
    /// against. A no-op while undo locks are held.
    /// </summary>
    public void CaptureSelectionBaseline()
    {
        if (_areUndoLocksActive())
        {
            return;
        }
        _baselines.Clear();
        _namedElements.Clear();
        _inheritingElements.Clear();
        _selectionBaselineElement = _selectedState.SelectedElement;

        if (_selectionBaselineElement != null)
        {
            _baselines[_selectionBaselineElement] = BuildSnapshot(_selectionBaselineElement,
                _selectedState.SelectedStateSave?.Name, _selectedState.SelectedStateCategorySave?.Name);
        }

        // The Variables tab edits every selected instance, and those can live in other elements.
        foreach (InstanceSave instance in _selectedState.SelectedInstances)
        {
            if (instance.ParentContainer is { } owner && owner != _selectionBaselineElement)
            {
                CaptureBaselineIfMissing(owner);
            }
        }
    }

    // A baseline of element: a clone with its enumerations fixed, the state names to reselect on undo,
    // and the element's animations (as last recorded, or the .ganx when nothing was; null when it
    // has none; never changed afterwards, so safe to hold as-is).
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
    /// element may be selected, so the next record adds a step for it. Ignores an element that already
    /// has a baseline (the selected one, or one captured for the current lock). Unlike the selection
    /// capture this runs while locks are held: the caller holds the lock that brackets the change.
    /// </summary>
    public void CaptureBaseline(ElementSave element)
    {
        _namedElements.Add(element);
        CaptureBaselineIfMissing(element);
    }

    /// <summary>
    /// As <see cref="CaptureBaseline"/>, for an element about to follow a change to one it inherits from.
    /// </summary>
    public void CaptureInheritingBaseline(ElementSave element)
    {
        _inheritingElements.Add(element);
        CaptureBaselineIfMissing(element);
    }

    /// <summary>Reads the animations of the element's baseline again, after its animation file changed on disk.</summary>
    public void RefreshBaselineAnimations(ElementSave element)
    {
        if (_baselines.TryGetValue(element, out UndoSnapshot? baseline))
        {
            baseline.Animations = _animationUndoProvider.GetCurrentAnimations(element);
        }
    }

    /// <summary>The element's baseline, or null when it has none.</summary>
    public ElementSave? GetBaseline(ElementSave element) =>
        _baselines.TryGetValue(element, out UndoSnapshot? snapshot) ? snapshot.Element : null;

    private bool OnlyFollowsBase(ElementSave element) => _inheritingElements.Contains(element) && !_namedElements.Contains(element);

    // The selection moved while a lock was held: that baseline is not one the caller asked for.
    private bool IsLeftOverSelectionBaseline(ElementSave element) =>
        element == _selectionBaselineElement && element != _selectedState.SelectedElement &&
        !_namedElements.Contains(element) && !_inheritingElements.Contains(element);

    private void CaptureBaselineIfMissing(ElementSave element)
    {
        if (_baselines.ContainsKey(element))
        {
            return;
        }

        // The element is not being edited through the states panel, so its default state stands
        // in for the selected state undo reselects.
        _baselines[element] = BuildSnapshot(element, element.DefaultState?.Name, null);
    }

    /// <summary>Runs <see cref="CompleteEditedCategories(ElementSave)"/> on every element with a baseline.</summary>
    public void CompleteEditedCategories()
    {
        foreach (ElementSave element in _baselines.Keys.ToList())
        {
            CompleteEditedCategories(element);
        }
    }

    /// <inheritdoc cref="IUndoManager.CompleteEditedCategories"/>
    public void CompleteEditedCategories(ElementSave element)
    {
        if (!_baselines.TryGetValue(element, out UndoSnapshot? baseline) || IsLeftOverSelectionBaseline(element))
        {
            return;
        }

        IReadOnlyList<PropagatedVariable> added =
            _categoryVariablePropagator.CompleteEditedCategories(element, baseline.Element);
        foreach (PropagatedVariable addition in added)
        {
            _guiCommands.PrintOutput($"Adding \"{addition.Name}\" to \"{addition.State.Name}\"");
        }
        if (added.Any(addition => addition.State == _selectedState.SelectedStateSave))
        {
            _guiCommands.RefreshVariables(force: true);
        }
    }

    /// <summary>
    /// Adds a step for each baseline element that changed, the selected element's first and those that only follow
    /// their base last, then starts over with the selected element's baseline. Returns the inheriting elements that did
    /// not change. Called with no lock held.
    /// </summary>
    public IReadOnlyList<ElementSave> CollectSteps(List<HistoryAction> steps)
    {
        List<ElementSave> unchangedInheriting = new List<ElementSave>();
        foreach (KeyValuePair<ElementSave, UndoSnapshot> pair in _baselines.OrderBy(pair => OnlyFollowsBase(pair.Key)))
        {
            if (IsLeftOverSelectionBaseline(pair.Key))
            {
                continue;
            }
            HistoryAction? step = TryCreateStep(pair.Key, pair.Value);
            if (step != null)
            {
                step.FollowsBase = OnlyFollowsBase(pair.Key);
                steps.Add(step);
            }
            else if (_inheritingElements.Contains(pair.Key))
            {
                unchangedInheriting.Add(pair.Key);
            }
        }
        CaptureSelectionBaseline();
        return unchangedInheriting;
    }

    private HistoryAction? TryCreateStep(ElementSave element, UndoSnapshot baseline)
    {
        ElementAnimationsSave? currentAnimations = _animationUndoProvider.GetCurrentAnimations(element);

        ElementDifferences differences = Compare(baseline.Element, element, baseline.Animations, currentAnimations);
        if (!differences.Any)
        {
            return null;
        }
        UndoSnapshot undoSnapshot = BuildDifferenceSnapshot(baseline.Element, differences,
            baseline.CategoryName, baseline.StateName, baseline.Animations);
        UndoSnapshot redoSnapshot = BuildDifferenceSnapshot(element, differences,
            baseline.CategoryName, baseline.StateName, currentAnimations);
        if (element == _selectedState.SelectedElement)
        {
            redoSnapshot.StateNameAfterEdit = _selectedState.SelectedStateSave?.Name;
            redoSnapshot.CategoryNameAfterEdit = _selectedState.SelectedStateCategorySave?.Name;
        }

        HistoryAction step = new HistoryAction { Element = element, UndoState = undoSnapshot, RedoState = redoSnapshot };
        step.Description = DescribeAction(step, CloneWithFixedEnumerations(element));
        return step;
    }

    // The History tab's text for an element step: its element diff against the element as the step left
    // it, plus its animation change.
    private static string DescribeAction(HistoryAction action, ElementSave elementAfter)
    {
        string elementDisplay = UndoSnapshot.CompareAgainst(action.UndoState!.Element, elementAfter,
            comparesBaseType: action.UndoState.RestoresBaseType).ToString();

        // The element diff ignores animations (they live in the .ganx, not the element). UndoState.Animations
        // is the pre-change state, RedoState.Animations the post-change state.
        string animationDisplay = DescribeAnimationChange(action.UndoState.Animations, action.RedoState?.Animations);

        List<string> parts = new List<string>();
        if (!string.IsNullOrEmpty(elementDisplay)) parts.Add(elementDisplay);
        if (!string.IsNullOrEmpty(animationDisplay)) parts.Add(animationDisplay);

        return parts.Count > 0 ? string.Join("\n    ", parts) : "Unknown Undo";
    }

    /// <summary>The History tab's text for a project-only step: the elements its variable changes touched.</summary>
    internal static string DescribeProjectStep(HistoryAction action)
    {
        List<string> parts = new List<string>();
        if (action.CrossElementVariableChanges is { Count: > 0 } changes)
        {
            parts.Add("Modify variables in: " + string.Join(", ", changes.Select(change => change.Container.Name).Distinct()));
        }
        if (action.ProjectChanges is { Count: > 0 })
        {
            List<string> described = DescribeProjectChanges(action).ToList();
            parts.AddRange(described.Count > 0 ? described : new List<string> { "Modify project" });
        }
        return string.Join("\n    ", parts);
    }

    /// <summary>The History tab's text of each project change of the step that has one (<c>Delete component: Card</c>).</summary>
    internal static IEnumerable<string> DescribeProjectChanges(HistoryAction action) =>
        (action.ProjectChanges ?? new List<ProjectUndoChange>())
            .Select(change => change.Description)
            .OfType<string>();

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

    // Recomputes the descriptions of element's steps after their snapshots were rewritten: replays the
    // undone steps forward on a clone to reach the element as its last step left it, then walks back,
    // diffing each step against the element it left and then undoing it on the clone.
    private void RefreshDescriptions(ElementSave element)
    {
        List<(int Index, HistoryAction Part)> parts = _history.IndexedParts().Where(item => item.Part.Element == element).ToList();
        if (parts.Count == 0)
        {
            return;
        }

        ElementSave clone = CloneWithFixedEnumerations(element);
        foreach ((int index, HistoryAction part) in parts.Where(item => item.Index > _history.UndoIndex))
        {
            ApplyUndoSnapshotToElement(part.RedoState!, clone, false);
        }
        for (int j = parts.Count - 1; j > -1; j--)
        {
            HistoryAction action = parts[j].Part;
            action.Description = DescribeAction(action, clone);
            ApplyUndoSnapshotToElement(action.UndoState!, clone, false);
        }
    }

    // Which parts of an element differ between two copies of it. The same either way round, so one comparison
    // (each serializes both copies) serves the undo and the redo snapshot.
    private readonly record struct ElementDifferences(bool States, bool Categories, bool Instances, bool BaseType, bool Name,
        bool Behaviors, bool VariablesHiddenFromInstances, bool Events, bool Animations)
    {
        public bool Any => States || Categories || Instances || BaseType || Name || Behaviors || VariablesHiddenFromInstances ||
            Events || Animations;
    }

    private static ElementDifferences Compare(ElementSave first, ElementSave second,
        ElementAnimationsSave? firstAnimations, ElementAnimationsSave? secondAnimations) => new ElementDifferences(
            // Whole lists, not just the selected state: adding, renaming or deleting a category changes the
            // default state's <Category>State variable while the category is selected.
            States: !AreStatesEqual(first, second, element => element.States),
            Categories: !AreStatesEqual(first, second, element => element.Categories),
            Instances: !FileManager.AreSaveObjectsEqual(first.Instances, second.Instances),
            BaseType: first.BaseType != second.BaseType,
            Name: first.Name != second.Name,
            Behaviors: !FileManager.AreSaveObjectsEqual(first.Behaviors, second.Behaviors),
            VariablesHiddenFromInstances: !FileManager.AreSaveObjectsEqual(first.VariablesHiddenFromInstances, second.VariablesHiddenFromInstances),
            Events: !FileManager.AreSaveObjectsEqual(first.Events, second.Events),
            Animations: !FileManager.AreSaveObjectsEqual(firstAnimations, secondAnimations));

    // A save sorts each state's variables, which is no edit, so states that differ are compared again in saved order.
    private static bool AreStatesEqual<T>(ElementSave first, ElementSave second, Func<ElementSave, T> getStates)
    {
        if (FileManager.AreSaveObjectsEqual(getStates(first), getStates(second)))
        {
            return true;
        }
        return FileManager.AreSaveObjectsEqual(getStates(CloneInSavedOrder(first)), getStates(CloneInSavedOrder(second)));
    }

    private static ElementSave CloneInSavedOrder(ElementSave element)
    {
        ElementSave clone = CloneWithFixedEnumerations(element);
        new StateVariableSorter().SortStateVariables(clone);
        return clone;
    }

    /// <summary>Builds a snapshot of <paramref name="restoreTo"/> holding only what <paramref name="differences"/> names.</summary>
    private static UndoSnapshot BuildDifferenceSnapshot(ElementSave restoreTo, ElementDifferences differences,
        string? categoryName, string? stateName, ElementAnimationsSave? restoreAnimations)
    {
        // A null member means "unchanged, don't apply" when this snapshot is applied, which
        // the ElementSave types don't declare, so these nulls are forgiven. That works only for
        // members whose real value is never null; BaseType is null for an element with no base
        // type, so its change is marked by RestoresBaseType instead.
        var clone = CloneWithFixedEnumerations(restoreTo);
        if (!differences.Instances)
        {
            clone.Instances = null!;
        }
        if (!differences.States)
        {
            clone.States = null!;
        }
        if (!differences.Categories)
        {
            clone.Categories = null!;
        }
        if (!differences.Name)
        {
            clone.Name = null!;
        }
        if (!differences.BaseType)
        {
            clone.BaseType = null;
        }
        if (!differences.Behaviors)
        {
            clone.Behaviors = null!;
        }
        if (!differences.VariablesHiddenFromInstances)
        {
            clone.VariablesHiddenFromInstances = null!;
        }
        if (!differences.Events)
        {
            clone.Events = null!;
        }

        return new UndoSnapshot
        {
            Element = clone,
            RestoresBaseType = differences.BaseType,
            CategoryName = categoryName,
            StateName = stateName,
            // Null when unchanged (mirrors the States/Instances trick); otherwise the animations
            // to restore. restoreAnimations being null but differing means the element had no
            // animations, so restore to an empty save rather than null (null would read as
            // "no animation change to apply").
            Animations = differences.Animations
                ? (restoreAnimations != null ? FileManager.CloneSaveObject(restoreAnimations) : new ElementAnimationsSave())
                : null
        };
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
            // Keep an undo snapshot's "unchanged" nulls (see BuildDifferenceSnapshot), which the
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

    /// <summary>
    /// Whether <paramref name="step"/> can be applied in the given direction. An animation already using
    /// the name a rename would give back (or forward) refuses it up front, so the undo or redo changes
    /// nothing rather than half of it. A name two animations already shared when the step was recorded is not taken
    /// since, so it refuses nothing.
    /// </summary>
    public bool CanApply(HistoryAction step, bool isUndo)
    {
        if (step.AnimationRenames == null || step.Element == null || WhyLeaveAnimationsAlone(step, step.Element, isUndo) != null)
        {
            return true;
        }
        ElementAnimationsSave? leftByTheStep = (isUndo ? step.RedoState : step.UndoState)?.Animations;
        foreach (CrossElementAnimationRename rename in step.AnimationRenames)
        {
            string toName = isUndo ? rename.OldName : rename.NewName;
            bool wasAlreadyShared = leftByTheStep?.Animations.Any(animation => animation.Name == toName) == true;
            if (!wasAlreadyShared && !_animationUndoProvider.CanRenameAnimation(step.Element, toName))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Why <paramref name="step"/>'s element can't get its other name back, or null when it can. See
    /// <see cref="ElementAnimationFiles.WhyCannotRename"/>.
    /// </summary>
    public static string? WhyCannotRestore(HistoryAction step, bool isUndo, GumProjectSave project)
    {
        // The snapshot's name is null when the step didn't rename the element.
        string? name = (isUndo ? step.UndoState : step.RedoState)?.Element?.Name;
        return step.Element == null || string.IsNullOrEmpty(name)
            ? null
            : ElementAnimationFiles.WhyCannotRename(step.Element, step.Element.Name, name, project);
    }

    /// <summary>
    /// Restores what an element or project-only <paramref name="step"/> changed: undo restores its undo snapshot and
    /// reverses its cross-element and project changes, redo the other way round. Returns the restored element for
    /// <see cref="NotifyRestored"/> once every part of the step is restored; null for a project-only step.
    /// </summary>
    public RestoredElement? Restore(HistoryAction step, bool isUndo)
    {
        ElementSave? toApplyTo = step.Element;
        if (toApplyTo == null)
        {
            ReplayCrossElementVariableChanges(step.CrossElementVariableChanges, isUndo);
            ReplayProjectChanges(step.ProjectChanges, isUndo);
            return null;
        }

        UndoSnapshot snapshot = (isUndo ? step.UndoState : step.RedoState)!;
        ElementSave beforeRestore = CloneWithFixedEnumerations(toApplyTo);
        AddedAndRemovedInstances? addedAndRemovedInstances = ApplyUndoSnapshotToElement(snapshot, toApplyTo, true,
            out bool shouldRefreshStateTreeView,
            out bool shouldRefreshBehaviorView);

        bool leftAnimationsAlone = RestoreAnimations(step, toApplyTo, isUndo);
        ReplayCrossElementVariableChanges(step.CrossElementVariableChanges, isUndo);
        if (!leftAnimationsAlone)
        {
            ReplayAnimationRenames(step.AnimationRenames, toApplyTo, isUndo);
        }
        ReplayProjectChanges(step.ProjectChanges, isUndo);

        if (toApplyTo == _selectedState.SelectedElement)
        {
            ReselectRestoredState(toApplyTo, snapshot);
        }

        // The base's own events cover an element that only follows it.
        return new RestoredElement(toApplyTo, step.FollowsBase ? null : addedAndRemovedInstances, shouldRefreshStateTreeView,
            shouldRefreshBehaviorView, beforeRestore, (isUndo ? step.RedoState : step.UndoState)?.Element, step.FollowsBase);
    }

    /// <summary>
    /// Re-reads the reference rows of <paramref name="restoredElements"/>, all of one step, then those of the elements that
    /// read them. Called once every part of the step is restored: a row can read an instance another part renames, and
    /// would find nothing under its name before that.
    /// </summary>
    public void ReapplyReferences(IReadOnlyCollection<RestoredElement> restoredElements)
    {
        // An undo or redo has the same effect on the rest of the app as typing the value: whatever the
        // snapshot held for a variable a reference row feeds, the row's followers re-read their sources
        // (#6868). Before the baseline, so the next edit starts from the cascaded values, and with no undo
        // lock held, so no history entry is added.
        Dictionary<ElementSave, IReadOnlyCollection<string>> changed = new Dictionary<ElementSave, IReadOnlyCollection<string>>();
        foreach (RestoredElement item in restoredElements)
        {
            string[] names = _variableReferenceLogic.Value.ReapplyReferences(item.Element, item.Before, item.OtherSide,
                derivesBehaviorValues: !item.FollowsBase);
            if (names.Length > 0)
            {
                changed[item.Element] = names;
            }
        }
        foreach (RestoredElement item in restoredElements)
        {
            string[] names = _variableReferenceLogic.Value.SettleLayoutReferences(item.Element);
            if (names.Length > 0)
            {
                changed[item.Element] = changed.TryGetValue(item.Element, out IReadOnlyCollection<string>? others)
                    ? others.Union(names).ToArray()
                    : names;
            }
        }
        if (changed.Count > 0)
        {
            _variableReferenceLogic.Value.ApplyReferencesToElementsReadingRestored(changed,
                restoredElements.Select(item => item.Element).ToHashSet());
        }
    }

    /// <summary>
    /// Restoring a snapshot replaces the element's states and categories with clones, so the selected
    /// state or category is a stale object. Select the live one with the snapshot's names; a category
    /// selected without a state is reselected as the category. A redone rename, move or delete leaves
    /// nothing with the names from before the edit, so it selects what the edit left selected.
    /// </summary>
    private void ReselectRestoredState(ElementSave element, UndoSnapshot snapshot)
    {
        if (!UndoStateHelper.TrySelectState(_selectedState, element, snapshot.CategoryName, snapshot.StateName))
        {
            UndoStateHelper.TrySelectState(_selectedState, element, snapshot.CategoryNameAfterEdit, snapshot.StateNameAfterEdit);
        }
    }

    /// <summary>Refreshes the element's tree nodes and tells plugins which instances the restore added and removed.</summary>
    public void NotifyRestored(RestoredElement restored)
    {
        _guiCommands.RefreshElementTreeView(restored.Element);

        if (restored.Instances is { } instances)
        {
            foreach (InstanceSave addedInstance in instances.Added)
            {
                _pluginNotifier.InstanceAdd(restored.Element, addedInstance);
            }
            _pluginNotifier.InstancesDelete(restored.Element, instances.Removed);
        }
    }

    public void ApplyUndoSnapshotToElement(UndoSnapshot undoSnapshot, ElementSave toApplyTo, bool propagateNameChanges)
    {
        ApplyUndoSnapshotToElement(undoSnapshot, toApplyTo, propagateNameChanges, out bool _, out bool _);
    }

    public static void ReplayProjectChanges(List<ProjectUndoChange>? changes, bool isUndo)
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

    // Returns whether the file was left alone although the step changed the animations.
    private bool RestoreAnimations(HistoryAction step, ElementSave element, bool isUndo)
    {
        string? whyNot = WhyLeaveAnimationsAlone(step, element, isUndo);
        string? nothingToRestore = null;
        List<string> keptFromDisk = new List<string>();
        bool isWritten = true;
        if (whyNot == null && !step.AnimationsChangedOnDisk)
        {
            if ((isUndo ? step.UndoState : step.RedoState)!.Animations is { } recorded)
            {
                isWritten = _animationUndoProvider.ApplyAnimations(element, recorded);
            }
        }
        // An element that only follows its base had no keyframes rewritten by the edit.
        else if (whyNot == null && !step.FollowsBase)
        {
            ElementAnimationsSave current = _animationUndoProvider.GetCurrentAnimations(element) ?? new ElementAnimationsSave();
            AnimationStepReplay replay = new AnimationStepReplay(step, isUndo);
            if (replay.Apply(current, out keptFromDisk) is { } animations)
            {
                isWritten = _animationUndoProvider.ApplyAnimations(element, animations);
            }
            else if (keptFromDisk.Count == 0 && !replay.IsDone(current))
            {
                nothingToRestore = "their file changed on disk";
            }
        }

        if (!isWritten)
        {
            whyNot = "their file cannot be written. It may be in use by another program";
        }

        string operation = isUndo ? "Undo" : "Redo";
        if ((whyNot ?? nothingToRestore) is { } reason)
        {
            _guiCommands.PrintOutput($"{operation} left the animations of \"{element.Name}\" alone because {reason}");
        }
        else if (keptFromDisk.Count > 0)
        {
            string names = string.Join(", ", keptFromDisk.Select(name => $"\"{name}\""));
            _guiCommands.PrintOutput($"{operation} left these animations of \"{element.Name}\" alone because they changed on disk: {names}");
        }
        return whyNot != null;
    }

    private string? WhyLeaveAnimationsAlone(HistoryAction step, ElementSave element, bool isUndo)
    {
        AnimationStepReplay replay = new AnimationStepReplay(step, isUndo);
        bool changesAnimations = step.AnimationsChangedOnDisk ? replay.ChangesAnimations : step.UndoState!.Animations != null;
        if (!changesAnimations)
        {
            return null;
        }
        if (_animationUndoProvider.IsAnimationFileUnreadable(element))
        {
            return "their file on disk cannot be read";
        }
        ElementAnimationsSave current = _animationUndoProvider.GetCurrentAnimations(element) ?? new ElementAnimationsSave();
        return step.AnimationsChangedOnDisk && !replay.CanMatch(current)
            ? "their file changed on disk and two of them share a name"
            : null;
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
            // Whole-element deletion is a separate, non-undoable action (its steps are discarded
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
        existing.SetsValue = to.SetsValue;
        if (from.ExposedAsName != to.ExposedAsName && existing.ExposedAsName == from.ExposedAsName)
        {
            existing.ExposedAsName = to.ExposedAsName;
        }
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
        bool propagateNameChanges, out bool shouldRefreshStateTreeView,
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

    /// <summary>The instances a restore added to and removed from an element.</summary>
    public record struct AddedAndRemovedInstances(InstanceSave[] Added, InstanceSave[] Removed);

    /// <summary>
    /// An element a step restored, and what the rest of the tool has to refresh for it. <paramref name="Before"/> is a copy
    /// from before the restore, <paramref name="OtherSide"/> the step's snapshot for the opposite direction, and
    /// <paramref name="FollowsBase"/> is <see cref="HistoryAction.FollowsBase"/>.
    /// </summary>
    public record RestoredElement(ElementSave Element, AddedAndRemovedInstances? Instances,
        bool ShouldRefreshStateTreeView, bool ShouldRefreshBehaviorView, ElementSave Before, ElementSave? OtherSide,
        bool FollowsBase);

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

    // Every element snapshot the undo system holds for element (its baseline and both sides of its steps).
    private IEnumerable<ElementSave> SnapshotsOf(ElementSave? element)
    {
        foreach (KeyValuePair<ElementSave, UndoSnapshot> pair in _baselines)
        {
            if (element == null || pair.Key == element)
            {
                yield return pair.Value.Element;
            }
        }
        foreach ((int _, HistoryAction action) in _history.IndexedParts())
        {
            if (action.Element != null && (element == null || action.Element == element))
            {
                yield return action.UndoState!.Element;
                yield return action.RedoState!.Element;
            }
        }
    }

    /// <summary>
    /// Writes each change into every snapshot taken of its element (its baselines and both sides of each
    /// of its steps), so applying one later restores the new value.
    /// </summary>
    public void RebaseStoredValues(IReadOnlyList<StoredValueChange> changes)
    {
        foreach (StoredValueChange change in changes)
        {
            foreach (ElementSave snapshotElement in SnapshotsOf(change.Element))
            {
                Rebase(snapshotElement, change);
            }
        }
        // The cached descriptions can show a rebased value.
        foreach (ElementSave element in changes.Select(change => change.Element).Distinct())
        {
            RefreshDescriptions(element);
        }
    }

    /// <summary>
    /// Writes <paramref name="newReference"/> over <paramref name="oldReference"/> in the token rows and BBCode tags of every
    /// snapshot taken of every element (#9018). A token rename is not an undo step of this history, so an older step would
    /// otherwise bring the old name back.
    /// </summary>
    public void RewriteTokenReferenceInSnapshots(string oldReference, string newReference)
    {
        foreach (ElementSave snapshotElement in SnapshotsOf(null))
        {
            DesignTokenUsages.RewriteInElement(snapshotElement, oldReference, newReference);
        }
        foreach (ElementSave element in _history.IndexedParts().Select(item => item.Part.Element).OfType<ElementSave>().Distinct().ToList())
        {
            RefreshDescriptions(element);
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
        _baselines.Clear();
        _selectionBaselineElement = null;
    }

    /// <summary>
    /// The element in <paramref name="reloaded"/>, the same project reopened, that takes over
    /// <paramref name="old"/>'s steps: the element of the same type and name, when the reload left its file
    /// unchanged; else null. Only elements still in <paramref name="previous"/> carry over: one a reload
    /// from disk replaced left its steps behind, and would match the same reloaded element as its replacement.
    /// </summary>
    public static ElementSave? FindUnchangedMatch(ElementSave old, GumProjectSave previous, GumProjectSave reloaded)
    {
        if (!previous.AllElements.Contains(old))
        {
            return null;
        }
        ElementSave? match = reloaded.AllElements.FirstOrDefault(element => element.GetType() == old.GetType() && element.Name == old.Name);
        return match != null && AreEqual(old, match) ? match : null;
    }

    /// <summary>
    /// Whether <paramref name="reloaded"/>'s animations are the ones the history holds for <paramref name="old"/> at its
    /// current position: those after the nearest applied step of the element that changed them, else those before the
    /// nearest undone one. Steps that never touched animations never write them, so any animations match them.
    /// </summary>
    public bool DoAnimationsMatchHistory(ElementSave old, ElementSave reloaded)
    {
        List<(int Index, HistoryAction Part)> parts = _history.IndexedParts().Where(item => item.Part.Element == old).ToList();
        ElementAnimationsSave? expected = parts.Where(item => item.Index <= _history.UndoIndex)
            .Select(item => item.Part.RedoState!.Animations).LastOrDefault(animations => animations != null)
            ?? parts.Where(item => item.Index > _history.UndoIndex)
            .Select(item => item.Part.UndoState!.Animations).FirstOrDefault(animations => animations != null);
        if (expected == null)
        {
            return true;
        }

        // A snapshot stores "no animations" as an empty save; the provider returns null for it.
        ElementAnimationsSave current = _animationUndoProvider.GetCurrentAnimations(reloaded) ?? new ElementAnimationsSave();
        return FileManager.AreSaveObjectsEqual(FileManager.CloneSaveObject(expected), FileManager.CloneSaveObject(current));
    }

    /// <summary>Whether two elements hold the same contents.</summary>
    // Compares round-tripped copies: an element edited in memory and the same element read back from
    // its file serialize differently (a variable's empty Type, say) until both have been through the
    // serializer once.
    public static bool AreEqual(ElementSave first, ElementSave second) => (first, second) switch
    {
        (ScreenSave a, ScreenSave b) => FileManager.AreSaveObjectsEqual(FileManager.CloneSaveObject(a), FileManager.CloneSaveObject(b)),
        (ComponentSave a, ComponentSave b) => FileManager.AreSaveObjectsEqual(FileManager.CloneSaveObject(a), FileManager.CloneSaveObject(b)),
        (StandardElementSave a, StandardElementSave b) => FileManager.AreSaveObjectsEqual(FileManager.CloneSaveObject(a), FileManager.CloneSaveObject(b)),
        _ => false,
    };
}
