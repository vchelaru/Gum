---
name: gum-tool-undo
description: Gum undo/redo. Triggers: History tab, UndoManager, UndoPlugin, UndoSnapshot, UndoHistory, HistoryAction, stale references after undo.
---

# Gum Undo/Redo System Reference

## Overview

Gum keeps one snapshot-based undo history for the whole project (`UndoManager.History`, an `UndoHistory`), shown in the **History tab**. ADR 0024 records why it is one history.

## Key Characteristics

### One Time-Ordered History
Each step (`HistoryAction`) names a primary target: an element (`Element`), a behavior (`Behavior`), or neither for a project-only step. Ctrl+Z always undoes the newest step and Ctrl+Y redoes the oldest undone one, whatever is selected. `UndoManager.Apply` first selects the step's target through `ISelectedState` (a project-only step leaves the selection alone), then applies it. Any new step drops the redo tail. Selection changes are never steps.

**One edit is one step.** Everything a lock's release records becomes one step: the primary target is the first changed element (the selected element when it changed), else the behavior, and every other element or behavior the same lock changed (`RequestLock(element)`, `RecordBehaviorState(behavior)`) rides along in `HistoryAction.Parts`. Undo applies the parts in reverse, redo forward. `UndoManager.Apply` restores every part first; `FinishStep` then sends `AfterUndoMessage` and saves the project once per step, and saves each restored element and behavior. The History tab shows one row per step with an indented line per part (`HistoryAction.DisplayDescription`).

**Cross-element and project changes (ADR 0016).** An action that removes or rewrites variables on OTHER elements (deleting a component variable or a state/category that instances elsewhere set, renaming a state/category, a design token re-bake) records them with `IUndoManager.RecordCrossElementVariableChanges` **while holding its lock**; a change to the project rather than an element (the token picker adding a file to the .gumx `DesignTokenFiles`, Save as Token writing a token file) uses `RecordProjectChange(undo, redo)` the same way. Both join the first element step the release records; a project change's optional description (`RecordProjectChange(undo, redo, description, whyCannotApply)`) becomes a line of the step's History text. With no element step they make a project-only step, but cross-element changes only when at least one of them `ChangesAnything` (before differs from after), so a cancelled action leaves no empty step. `RecordAnimationRename` needs an element step and is dropped without one. Each `CrossElementVariableChange` holds before/after copies (`CaptureBefore`/`CaptureAfter`). Replay skips deleted targets (an instance or category state the other element's own undo swapped for a clone is found again by name), restores a removal only if the name is absent, reverses a modification only if the variable still holds what the action left, saves via `TryAutoSaveElement` and fires `VariableSet`. Mutating other elements directly is safe because Gum has no tabs: only the selected element (plus elements named by `RequestLock(element)` for the current lock) has a baseline at any moment.

### No Persistence
Undo history is entirely in-memory and is lost when Gum closes. Loading a different project clears it. Reloading the same project file (Import .gumx, Add Forms, an on-disk `.gumx` change) keeps the steps of each element and behavior whose file and animations the reload left unchanged, re-pointed at the reloaded objects (`UndoManager.CarryOverTo`). When any step of a target fails that check (its target, a part, or a cross-element container changed), every step touching that target is dropped. A project change that acts on elements or behaviors passes them as `ProjectChangeTargets` and reads them from there in its callbacks, or it keeps the replaced objects after a reload; an add and a delete do, and refuse when the reload changed their element. An add's undo also refuses when the reload left another element using it (`DeleteLogic.WhyStillInUse`).

An undone add and a delete keep their objects only in the history, not in the project. A project change must name such an object in its `ProjectChangeTargets`, or the next project reload drops that object's older and undone steps. `isDelete` tells `UndoManager.FindStepsThatPutBack` which one step brings the object back; a reload that drops that step drops all of the object's steps.

When only one file is read again, `HandleElementReloaded` or `HandleBehaviorReloaded` moves the steps if the contents are unchanged; otherwise undo and redo skip them, because applying them would write the old object over the newer file. An animation file that changes on disk replaces no element: `HandleAnimationsChangedOnDisk` refreshes the element's baseline and marks its steps so far (`HistoryAction.AnimationsChangedOnDisk`). An unmarked step writes its snapshot's animations exactly and follows no renames, even when a keyframe then names something missing. A marked one restores animation by animation, with the keyframes following the step's renames (`AnimationStepReplay`). When the file cannot be read, or a marked step meets two animations with one name, only the element part is undone and Output says so. `AnimationCollectionViewModelManager.TakeDiskChange` tells a disk change from the tool's own write by the file's contents. It is also the only place that writes a `.ganx` in the tool: `Save` and `SaveElementAnimations` write nothing and return why (`AnimationSaveResult`) when the file cannot be read or written, or when it became readable after the tab loaded; the tab then loads the file again and names it in one message. While a file cannot be read, reads give its last readable contents. Undo and redo of a step whose animations cannot be written move on, restore the element part, and say so in Output. Undo and redo read a changed file before they apply. Never skip a single step and then apply older ones: their snapshots name what the skipped step renamed. tool.log explains each case (`undo.reload`, `undo.refused`, `undo.skipped`, and `redo.` for the last two).

### Adding, Duplicating or Deleting a Screen, Component or Behavior Is a Step
A confirmed delete records one project change (`DeleteLogic.RecordUndoableDelete`, History row `Project: Delete component: Card`): undo puts the removed objects back at their indexes (`ElementRemovalLogic.RestoreElement`, `BehaviorRemovalLogic.Restore`), then fires `ElementAdd`/`BehaviorCreated` and selects them; redo runs the delete again without the dialog. When a deleted name is taken again (a reload or an import, which are not steps) the undo changes nothing and says why in Output: a project change can refuse its step through `RecordProjectChange(undo, redo, description, whyCannotApply)`, checked in `UndoManager.Apply` before anything changes. A deleted object's older steps stay in the history: they are only reachable after the delete's undo brought the same object back.

An add is the same step inverted (`DeleteLogic.RecordUndoableAdd`, called under the add's lock from `ProjectCommands.AddScreen`/`AddComponent`/`AddCopy` (duplicate and paste, before `ElementDuplicate` writes the copy's sidecars) and `EditCommands.AddBehavior`; History row `Project: Add component: Card`, `Duplicate ...`, `Paste ...`): undo is a confirmed delete with the delete dialog's default options, leaving any file that was on disk before the add (`CaptureFilesThereBeforeTheAdd`, a filter on `CollectRecycles`), and reselects what was selected before, redo is the delete's undo. A recycle made while undo applies cannot record a step, so the add's undo collects its recycles with `IFileCommands.CollectRecycles(list)` and redo writes them back first. Creating a project is not undoable: `NewProjectLogic` clears the history after its starting screen.

**Folder rename, move and delete are project-only steps too** (`Project: Rename folder: Widgets → Controls`). `FolderMover` (Rename Folder and a folder drag in the tree) records one project change whose undo and redo run the same move with the paths swapped (element renames through `HandleRename`, then `MoveDirectory`); `DeleteLogic.DeleteFolders` recreates or deletes the empty folder. Both refuse when the target folder exists again (or, for redo of a delete, is no longer empty).

**Files a delete recycles undo through `IFileCommands.RecordRecyclesForUndo()`.** Inside that scope every `MoveToRecycleBin` keeps the file's bytes as a project change (`RecycledFile`): undo writes them back, leaving a file that exists again with other bytes alone (Output says so), and redo recycles again. The delete command records its own change before opening anything, so its undo runs last and `ElementAdd` sees the element's files (its `.codsj` among them) already back. A recycle outside the scope is not undoable.

### Bounded History
The history keeps at most `UndoHistory.MaxActions` (300) steps; recording past it drops the oldest and moves `UndoIndex` with it. Every element step holds element clones, so an unbounded history grows by hundreds of KB per edit on a large component.

### Behaviors
A behavior's own changes (required instances, categories, states, required variables) are whole-behavior clone steps (`BehaviorUndoState`/`BehaviorRedoState`) applied in place to the same `BehaviorSave` by `BehaviorUndoStrategy`. Behavior-instance and category/state changes record through the `UndoPlugin` handlers; the selected behavior and the behavior of every selected instance get a baseline from the selection, and any other needs `RecordBehaviorState(behavior)` before it changes. Adding or removing a behavior *reference* on an element is an element change. A restore replaces the behavior's states with copies, so `BehaviorUndoStrategy.ReselectRestoredState` selects them again by name, as `ElementUndoStrategy` does for elements.

The snapshot covers every serialized `BehaviorSave` field. Restoring a different name calls `IUndoRenameLogic.RenameBehavior` (the same `BehaviorRenamer` as the Rename Behavior command), which also renames the elements' `ElementBehaviorReference`s, the project's `BehaviorReference` and the `.behx`. Older element steps keep the name they had: an older step can only be undone after the rename's own undo put that name back, so stored element snapshots are never rewritten for a behavior rename. `NameVerifier.IsBehaviorNameValid` rejects a name another behavior already has (case-insensitively), because the file is named after the behavior.

## History Tab

The **History tab** lists every step of the project, oldest first, each row naming its target: `Card: Variables in Default: X=10`, `Clickable: Add states: Pressed`, `Project: Modify variables in: Main`. The row text is `UndoItemViewModel.Text` (`Target` + `Display`); tests usually assert `Display`, the description alone. While the Tokens tab is in use the tab lists that view's own history (`IUndoTarget`, `IUndoContext`) and names it in `HistorySource`.

Each step's text is computed once when it is recorded (`HistoryAction.Description`; element steps from `ElementUndoStrategy.DescribeAction`, behavior steps from `BehaviorUndoStrategy.GetBehaviorActionDescription`) and the tab only reads it. Code that rewrites stored element snapshots (`RewriteTokenReferenceInSnapshots`, `RebaseStoredValues`) must call `RefreshDescriptions` for the elements it touched, or the tab keeps showing the old names or values.

## What Is Tracked

The undo system records changes to:
- Element-level variable values (position, size, color, etc.)
- Instance additions and removals
- Instance reordering (tracked as index changes)
- State additions, removals, and variable changes within states
- Category additions and removals
- Variable exposure and unexposure
- Base type (including none) and element events (`ElementSave.Events`, which instance delete and rename change)
- **Element animations** (the `.ganx` sidecar) — folded into the element's `UndoSnapshot.Animations`
  so an animation edit undoes **atomically** with the state rename/delete it was made next to (#3406).
  Keyframes reference states by name, so the two are coupled and must restore together or the
  reference desyncs. `ElementUndoStrategy` captures/diffs/applies animations through the headless
  `IAnimationUndoProvider` seam; the animation plugin implements it (reading the live tab or the
  `.ganx`) and flushes a record from its `HandleDataChange` choke point via an empty `RequestLock`.
  `GetCurrentAnimations` returns the animations as of the last `HandleDataChange`, never the live view
  model: an animation edit can change the selection before it is recorded, and the new baseline would
  then already contain the edit.

## How Recording Works

The system uses a two-phase record approach:
1. **`RecordState()`** — Captures the baselines of the selected element and the selected behavior. Called by `UndoPlugin` on every selection change (element, instance, state, behavior). Do NOT call this manually from feature code.
2. **`RecordUndo()`** — Diffs every baseline against its live object and records one step for whatever changed, then starts over with the selection's baselines. Called automatically when the last `UndoLock` is disposed. While an undo or redo is applying, recording is off. Undo and redo do nothing while a lock is held: a drop holds its lock while it shows a message, and the macOS menu bar's Edit > Undo stays clickable during it. The order of a state's variables is not a change, because every save sorts them.

## Correct Pattern for Recording Undos

Always use `RequestLock()` — never call `RecordState()` or `RecordUndo()` manually:

```csharp
using var undoLock = _undoManager.RequestLock();
// make your changes here
// lock disposal fires RecordUndo() automatically
```

**Why not `RecordState()` manually?** `RecordState()` is a no-op when any locks are held, and calling it outside of that flow risks overwriting the correct baseline snapshot.

**A gesture that spans several input events** (an arrow key held, a mouse drag) registers with `IUndoManager.HoldOpenGesture(name, finish, drop)`. Undo, redo, `RequestLock`, a selection change, a shortcut, a save and a project close call `FinishOpenGesture`, which records the gesture as its own step first. The gesture must call `ReleaseOpenGesture` before each write and hold again after it, or a lock its own edit takes finishes it. A new way to interrupt one that takes no lock calls `FinishOpenGesture` itself. A reload from disk that replaces what the gesture edits calls `DropOpenGesture` first, because finishing would save the old object over the file.

When one edit holds a lock and batches past a single method (so `using` cannot release them), put them in one `CombinedScope`: it releases every one even when another throws. A lock left open stops undo for the rest of the session.

A Variables-tab edit's undo step is recorded when its lock is released after plugins react to `VariableSet` (`SetVariableLogic`), not before, so what plugins change in response (e.g. inherited instances after a BaseType change) undoes with the edit.

**An edit also completes its category.** `RecordUndo` and `FileCommands.TryAutoSaveElement` both call `CompleteEditedCategories`, which compares the element with its baseline and, in a category where a state is new or got a new value, gives every state the variables it lacks. A removal, an emptied list, a rename, a reset to the Default state's value and a reorder add nothing (`CategoryEditDetector`). A fill aims to never change a shown value, a stored value, or what a state follows. It stores what the state shows (`ShownState` in `CategoryVariablePropagator`), taken in the order values are applied: a reference line's, the state's own, that of the type state the state itself selects, the Default state's own, that of the type state the Default state selects, then the type's. Don't merge the state into Default first: Default's plain value would then beat the state's own selector. Selectors are followed at any depth, also inside the instance's type (`AppliedStateValues`). They apply in saved (sorted) order, not the order an edit appended them. Storing a selector never changes what the state shows: the state also stores each shown value that the selected type state would replace (`TryGetValuesToKeep`), and the selector is left out when one of them can't be set from outside the type. A value that comes from a Default state line brings that line along, even into an empty list; a variable the state already stores gets no line, which keeps a cleared line cleared. A `Color` line comes whole, or as single channels when the state stores one of them. A missing `VariableReferences` list is otherwise added empty. A line in an instance's own type can't be brought along, so a variable that follows one is left out while only reference lines set it in the category. Known gaps: a plain value in a sibling stores such a variable anyway, so the state stops following (#9534); a selector with no value gets its category's first state when it is set in a sibling or a state is added, so that switching states always resets it, and only the variables the category already sets keep their shown value; an edit to another variable leaves such a selector out, so that state shows what the previously applied state selected; and a state stores Default's plain value when a sibling gets a line, so it no longer follows Default. Completing variables the edit did not set leaves out unset selectors, and a variable exposed from an inner instance when nothing gives it a value. So an edit path needs no call of its own, and a selection must never write to a state. An element with no baseline (not selected, no `RequestLock(element)`) is not completed.

**Changing an element that is not the selected one** (a tree drop that reorders or reparents inside another element, #4692): request the lock for that element instead, `_undoManager.RequestLock(targetElement)`, **before** anything mutates it and at the outermost point of the operation. `ElementUndoStrategy.CaptureBaseline(element)` snapshots it then (bypassing the lock guard, since the caller holds the lock), and the release records its change as part of the edit's step. For the selected element the overload is the plain lock, so it is safe to call unconditionally. Undo does not re-run the inheritance sync, so an edit that also changes derived elements needs a lock for each of them (`ReorderLogic.NotifyInstanceReordered`). A lock taken after the mutation records nothing: the baseline already contains the change. When the selection moves while a lock is held, the old selection's baseline records nothing unless `RequestLock(element)` named it.

**Changing a container's instances reaches every element that inherits from it.** The inheritance plugin follows a delete, add, reorder or retype with no undo record of its own, so call `_undoManager.IncludeInheritingElements(container)` under the edit's lock before the change reaches them. Undo and redo restore the included elements exactly and never sync them (`IUndoManager.ElementsBeingRestored`): a sync by name would remove an element's own instance that has the same name as the base's. `InheritanceLogic` syncs only the live inheriting elements the step does not know: imported, or reloaded from disk, since the edit. A reload that leaves an element's contents as they were moves its steps onto the new object (`UndoManager.HandleElementReloaded`). Otherwise a step whose own element was replaced is skipped with a line in Output, so it never writes the replaced object to disk. Undoing further can then give an inheriting element an instance list from before the skipped step. An element included this way (`HistoryAction.FollowsBase`) never heads the step, and undo and redo raise no plugin events for it: the base's events cover it. An edit that writes into other elements that do not inherit (a tab control component's `SelectedIndex` changes the tabs in every element using it) passes them to `IncludeDependentElements` for the same effect.

## A Snapshot's Null Members Mean "Unchanged"

`ElementUndoStrategy.BuildDifferenceSnapshot` sets each element member the action did not change to null, and `ApplyUndoSnapshotToElement` skips null members. That works only for a member whose real value is never null: `BaseType` is null for an element with no base type, so its change is marked by `UndoSnapshot.RestoresBaseType` instead. A serialized `ElementSave` member that is missing from both the diff and the apply is silently left out of undo.

## Snapshots Are Deep Copies

Both element and behavior snapshots use `CloneElement`/`CloneBehavior`, so every saved snapshot contains **new object instances** with different references than the live data. When undo is applied, the restored instances replace the live ones — meaning any code holding a reference to the pre-undo instance now has a **stale reference** that no longer exists in the element or behavior.

Consequence: after an undo, `_selectedState.SelectedInstance` may point to a stale object. Reference-based lookups (e.g. tree node searches using `==`) will fail. Name-based fallback is required to re-locate the logically equivalent node. If undo also changes the instance's name, or removes it, the instance selection is dropped and, for a behavior, the behavior stays selected: `ElementTreeViewManager.SelectRecordedSelection` uses `GetBehaviorOfStaleInstance` instead of assigning the stale instance, because a behavior is found through its required instances and a stale one would clear `SelectedBehavior`. The element path is left as it was: selecting the element in place of a dropped instance sends no `SelectionChangedMessage`, so the add destination would stay anchored to the old container.

## Reacting To A Whole Undo Step

`UndoManager.Apply` sends `UndoStepRestoredMessage` (with the elements the step touched) once it is over, even when a reaction throws. `AfterUndo` comes earlier, before `InstanceAdd`/`InstancesDelete` are raised, so inherited instances may not match their base yet. Code that reads several elements together waits for `UndoStepRestoredMessage`. Code generation uses it because its `Elements` include ones that are not selected, which `AfterUndo` does not name (see `gum-tool-codegen`).

## Undo And Redo Re-Run The Reference Cascade

Once every part of the step is restored, `ElementUndoStrategy.ReapplyReferences` calls `IVariableReferenceLogic.ReapplyReferences` for each restored element (before the baseline is retaken, with recording off, so no history entry) so reference followers re-read the restored sources like a typed edit. A snapshot's follower values are therefore never trusted; do not put a second cascade in an `AfterUndo` plugin handler. It covers the restored elements' own rows, then the elements that read them. Never re-read a row while a part is still unrestored: a row that names a renamed instance finds nothing and stores 0. Restored elements keep their recorded values in that pass. `ReapplyReferences` also re-runs `BehaviorToolOnlyReferencesApplier.Apply` on every restore, so a snapshot's derived tool-only values (`ButtonCategoryState`) are never trusted either; `RebaseStoredValues` covers only reference-row values.

## Implementation Files

| File | Purpose |
|------|---------|
| `Tools/Gum.Presentation/Undo/UndoManager.cs` | Owns the history, the locks, the pending cross-element/project changes; records steps, selects a step's target and applies it, carries steps over a reload |
| `Tools/Gum.Presentation/Undo/UndoHistory.cs` | `UndoHistory` (steps, `UndoIndex`, cap) and `HistoryAction` (target, snapshots, `Parts`, cross-element and project changes) |
| `Tools/Gum.Presentation/Undo/ElementUndoStrategy.cs` | Element baselines, diff, apply, cross-element replay, project-only steps, snapshot rewrites |
| `Tools/Gum.Presentation/Undo/BehaviorUndoStrategy.cs` | Behavior baselines, diff, apply, descriptions |
| `Tools/Gum.Presentation/Undo/UndoPlugin.cs` | Event handlers that call `RecordState()` / `RecordUndo()` (shared by both heads) |
| `Tools/Gum.Presentation/Undo/UndoSnapshot.cs` | Snapshot structure and diff/comparison logic (`UndoComparison`) |
| `Tools/Gum.Presentation/Undo/CrossElementVariableChange.cs` | One variable removal or modification on another element, replayed with its step |
| `Tools/Gum.Presentation/Undos/UndosViewModel.cs` | History tab rows (shared) |
| `Tool/Gum.Avalonia/Panels/InternalPanelViews.cs` (`UndosView`) | Avalonia History tab (the shipped tool) |
| `Tests/Gum.Presentation.Tests/Undo/` | Real-`UndoManager` tests over `RealUndoManagerTestBase`; `OneHistoryTests` covers the global order |

## Known Limitations Summary

| Limitation | Details |
|------------|---------|
| No persistence | History is lost on app close or opening another project; a same-project reload keeps unchanged targets' steps |
| Token renames rewrite snapshots | A token rename is not a step of this history, so `RewriteTokenReferenceInSnapshots` writes the new name into every stored element snapshot |
