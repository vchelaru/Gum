---
name: gum-tool-delete-logic
description: Gum delete architecture. Triggers: delete commands, IEditCommands delete methods, IDeleteLogic, DeleteLogic, DeleteOptionsWindow, HandleDeleteCommand, AskToDeleteState, AskToDeleteStateCategory, DeleteSelection.
---

# Gum Delete Logic Reference

## Two Delete Patterns

There are two distinct delete flows depending on the object type being deleted.

### Pattern 1 — AskTo* (states and categories)

Used for states and state categories. These types have blocking conditions that must be checked before any dialog is shown, so they have their own typed methods on `IEditCommands`.

**Flow**: `IEditCommands.AskTo*` → validate (behavior deps, plugin hooks, default-state check) → simple Yes/No dialog → undo lock → `IDeleteLogic.Remove*`

**Entry points**:
- `IEditCommands.AskToDeleteState(stateSave, stateContainer)`
- `IEditCommands.AskToDeleteStateCategory(category, container)`

**Why not DeleteOptionsWindow**: States and categories are in-memory only — no XML files, no child hierarchy — so plugins have nothing to contribute to the delete dialog.

### Pattern 2 — DeleteSelection (elements, behaviors, instances)

Used for screens, components, behaviors, and instances. All go through one shared entry point that dispatches based on what is currently selected.

**Flow**: `IEditCommands.DeleteSelection` → undo lock → `IDeleteLogic.HandleDeleteCommand` → `DoDeletingLogic` → `ShowDeleteDialog` (creates `DeleteOptionsWindow`) → `IDeleteLogic.Remove*`

**Entry point**: `IEditCommands.DeleteSelection()`

**Why DeleteOptionsWindow**: Plugins contribute runtime UI to this dialog (e.g. `DeleteObjectPlugin` adds "Delete XML file?" and "Delete children?" options via the `DeleteOptionsWindowShow` plugin event).

## Responsibility Split

| Class | Responsibility |
|-------|---------------|
| `IEditCommands` / `EditCommands` | All user-triggered deletes. Shows dialogs, acquires undo locks, then delegates to `IDeleteLogic`. Only entry point callers should use. |
| `IDeleteLogic` / `DeleteLogic` | Pure data mutation after confirmation. `Remove*` methods do not show dialogs; their data change is in `Tools/Gum.ProjectServices/Editing/` (`ElementRemovalLogic`, `InstanceRemovalLogic`, `StateRemovalLogic`), shared with `gumcli edit`, and `DeleteLogic` adds undo records and saves. `HandleDeleteCommand` is the exception — it orchestrates the DeleteOptionsWindow flow and is only called from `EditCommands.DeleteSelection`. |

## What deleting a state or category does to values

Deleting a state clears the values that select it at every depth (`ReferenceFinder.GetReferencesToState`, which Rename State also uses) and keeps exposures, because the category still exists. Deleting a category removes the exposures too. `DeleteLogic.ReactToRemovedVariables` then re-reads the variable reference lines, as `ProjectEditService.ReactToRemoved` does for `gumcli edit`.

## What a removal does to children and inheriting elements

`InstanceRemovalLogic.RemoveInstance` holds the rules for Delete and `gumcli edit`; add no second copy in a caller.

- A child that stays (inherited, or a derived element's own) moves to the removed instance's parent. A child in a slot path (`Box.Slot`) loses its parent. "Delete children" in a base never deletes a derived element's own instances.
- Inheriting elements at any depth lose what they stored for the instance: values, lists, events, exposures. It runs before the base's data goes, because the parent can be stored only there. `InheritanceSync.RemoveInstance` later takes out only their instance copies.
- An element with its own instance of that name (`DefinedByBase` false), and what derives from it, is left alone (`InheritsInstance`).
- `RemoveInstanceKeepingInheritingValues` leaves inheriting elements' data: for Cut, so pasting back restores it. `RemoveReplacedInstance`, for Create Component's replacement of the same name, also leaves what other elements set through their instances (`DerivedInst.Box.Y`).
- Create Component with replace leaves an inherited child in the element, inside the replacement, and out of the new component (`ComponentExtractionLogic`, `willReplace`).
- A base type change calls `CleanUpAfterBaseTypeChange` for the instances and variables that went with the old base.

## Contributing an option to DeleteOptionsWindow

`DeleteOptionsWindowShow` and `DeleteConfirmed` are declared on `WpfPluginBase`, not `PluginBase` — a
plugin contributing a delete option must derive from it.

Both fire **once per batch** with the full `objectsToDelete` array, while `ElementDelete` fires **once
per element**. Their relative order is not stable either: `NotifyConfirmed` runs before removal in
`PerformConfirmedMixedTypeDelete` and after it in `DoDeletingLogic`'s elements-only branch. Keep both
handlers pure functions of the element rather than relying on ordering across them.

A confirmed element or behavior delete runs removal and `NotifyConfirmed` (where files are recycled)
inside `IDeleteProjectProvider.ForceAutoSave()`, so the project is written even with Auto Save off and
never lists a file that is gone. Any new path that deletes or moves a file on disk needs the same scope
(element and behavior rename already take it).

The same confirmed delete is one undo step (see `gum-tool-undo`). A plugin that removes a file in reaction to it (`DeleteOptionsConfirmed` or `ElementDelete`) must use `IFileCommands.MoveToRecycleBin`: the command opens `RecordRecyclesForUndo()` around both events, so the file comes back on undo. A file deleted any other way stays lost after undo. Undoing an add runs the same two events with the dialog's default options (no dialog), so a plugin option that defaults to checked also applies there.

A checkbox cached in a plugin field leaks state across deletes: a cancelled delete never fires
`DeleteConfirmed`, and `DeleteOptionsWindow.CloseWithResultFalse` clears `MainStackPanel.Children`
without touching the plugin's field, so the next delete reads a stale checked value. Reset the field at
the top of `DeleteOptionsWindowShow`.

## Post-delete selection

After removing instances, selection must fall back to a surviving sibling → parent instance → owning element, or the editor goes blank. Both the single-instance (`PerformConfirmedSingleInstanceDelete`) and multi-instance (`PerformConfirmedMixedTypeDelete`) paths funnel through one helper, `SelectAfterInstanceRemoval`.

## Callers

All delete actions funnel through `IEditCommands`:
- **Delete key** → `HotkeyManager` → `IEditCommands.DeleteSelection`
- **Element tree right-click Delete** → `ElementTreeViewManager` → `IEditCommands.DeleteSelection`
- **State tree right-click Delete state** → `StateTreeViewRightClickService` → `IEditCommands.AskToDeleteState`
- **State tree right-click Delete category** → `StateTreeViewRightClickService` → `IEditCommands.AskToDeleteStateCategory`
- **Menu strip Remove > Element** → `MenuStripManager` → `IEditCommands.DeleteSelection`
- **Menu strip Remove > State/Category** → `MenuStripManager` → `IEditCommands.AskToDeleteState` / `AskToDeleteStateCategory`

Do not call `IDeleteLogic` methods directly from UI code — always go through `IEditCommands`.

A key handler that deletes matches through `IHotkeyManager.IsDeletePressed` (or `PlatformKeys.IsDelete` in `AvaloniaDataUi`), never `Delete.IsPressed` or `Key.Delete`. A Mac keyboard's "delete" key arrives as Backspace, which only those helpers accept.

## Testability

`DeleteLogic` (headless, `Tools/Gum.Presentation/Managers/DeleteLogic.cs`) delegates dialog display to the head-provided `IDeleteDialogService`: the WPF `DeleteDialogService` (`Gum/Services/Dialogs/DeleteDialogService.cs`) creates the `DeleteOptionsWindow` and calls `ShowDialog()`, and `AvaloniaDeleteDialogService` (`Tool/Gum.Avalonia/Dialogs/`) shows the neutral `DeleteOptionsDialogViewModel` through `IDialogService` — neither can be unit-tested directly. The `internal BuildDeleteDialogMessage(Array, List<InstanceSave>?)` method on `DeleteLogic` is the testable seam for asserting dialog message content (`InternalsVisibleTo("GumToolUnitTests")` is already configured).

## Key Files

| File | Purpose |
|------|---------|
| `Gum/Commands/IEditCommands.cs` | Interface with architecture overview comment |
| `Gum/Commands/EditCommands.cs` | Implementation; AskTo* dialog logic lives here |
| `Tools/Gum.Presentation/Managers/IDeleteLogic.cs` | Interface for pure data-mutation operations |
| `Tools/Gum.Presentation/Managers/DeleteLogic.cs` | Data mutation + delete-dialog orchestration via `IDeleteDialogService` |
| `Gum/Services/Dialogs/DeleteDialogService.cs` | WPF shell (frozen): creates/shows `DeleteOptionsWindow`, calls the concrete `PluginManager` |
| `Tool/Gum.Avalonia/Dialogs/AvaloniaDeleteDialogService.cs` | Avalonia head: shows `DeleteOptionsDialogViewModel` through `IDialogService` |
| `Tools/Gum.ProjectServices/Editing/ReferenceTypes.cs` | `ElementReferences` class; `GetDeleteImpactDetails()` and `ExcludeContainersBeingDeleted()` used to build impact warnings in the delete dialog |
| `Tools/Gum.ProjectServices/Editing/ReferenceFinder.cs` | `GetReferencesToVariable()` — enumerates every instance-level assignment of a variable project-wide, including through the inheritance chain; used by `VariableRemovalLogic.GetWhyCannotRemoveCustomVariable` to block variable deletes |
| `Gum/Plugins/InternalPlugins/Delete/DeleteObjectPlugin.cs` | Contributes "Delete XML?" and "Delete children?" to DeleteOptionsWindow |
| `Gum/Plugins/InternalPlugins/StatePlugin/StateTreeViewRightClickService.cs` | State/category right-click menu; calls AskTo* methods |
| `Gum/Plugins/InternalPlugins/TreeView/ElementTreeViewManager.RightClick.cs` | Element tree right-click; calls DeleteSelection |
| `Gum/Managers/HotkeyManager.cs` | Delete key handler; calls DeleteSelection |
