---
name: gum-tool-selection
description: Gum editor selection — click/drag, marquee, input handlers (move/resize/rotate/polygon points), IsActive flag, locked instances, SelectionManager coordination, selection event cascade (plugin events, forced default state, tree view sync).
---

# Gum Editor Selection System Reference

## Overview

Selection in the wireframe (XNA) editor is coordinated by `SelectionManager`. It delegates specific interactions to a set of **input handlers**, each responsible for one type of gesture (move, resize, rotate, polygon point editing). A separate **rectangle selector** handles marquee/rubber-band multi-selection. Locking (`InstanceSave.Locked`) cuts across all of these.

This migrated in two parts: `MoveInputHandler`/`ResizeInputHandler`/`RotationInputHandler`/`InputHandlerBase`, `EditorContext`, `SelectionManager`, and `RectangleSelector` now live under the headless `Tools/Gum.Presentation/...`; `PolygonPointInputHandler` and `LockedSelectionVisual` are under `Tool/EditorTabPlugin.Core/Editors/...` (net10.0, the canvas core both heads share).

## Input Handlers

**Base class:** `Tools/Gum.Presentation/Plugins/InternalPlugins/EditorTab/Editors/Handlers/InputHandlerBase.cs`

Each handler represents one interaction mode. Concrete handlers:

| Handler | File | Responsibility |
|---------|------|----------------|
| `MoveInputHandler` | `Tools/Gum.Presentation/Plugins/InternalPlugins/EditorTab/Editors/Handlers/MoveInputHandler.cs` | Drag-to-move selected instance(s) |
| `ResizeInputHandler` | `Tools/Gum.Presentation/Plugins/InternalPlugins/EditorTab/Editors/Handlers/ResizeInputHandler.cs` | Resize handle dragging |
| `RotationInputHandler` | `Tools/Gum.Presentation/Plugins/InternalPlugins/EditorTab/Editors/Handlers/RotationInputHandler.cs` | Rotation handle dragging |
| `PolygonPointInputHandler` | `Tool/EditorTabPlugin.Core/Editors/Handlers/PolygonPointInputHandler.cs` | Polygon vertex select/move/add/delete |
| `PolygonScaleInputHandler` | `Tool/EditorTabPlugin.Core/Editors/Handlers/PolygonScaleInputHandler.cs` | Scale a polygon's points from handles on their bounding box |

`PolygonPointInputHandler` delegates the drag math to `PolygonPointDrag`. With Snap to Grid on, it snaps the point's absolute (world) position to the nearest grid line via `PolygonPointSnapper`, not its offset from the polygon, so it lands on the grid when the polygon is off-grid or rotated.

`PolygonScaleInputHandler` rewrites `Points` and shifts X/Y so the opposite edge stays fixed; the math is `PolygonScaler`, applied from the points captured at grab by `PolygonScaleDrag`. Its handles sit on edge midpoints where the add-point marker also appears, so it outranks `PolygonPointInputHandler` (96 vs 95), yields to a point node under the cursor, and `PolygonWireframeEditor.UpdateHover` hides the marker over a handle.

### Handler Lifecycle

```
Mouse down  → HandlePush(x, y)  → returns true to claim gesture; sets IsActive = true
Mouse drag  → OnDrag()          → only meaningful when IsActive; applies transform
Mouse up    → OnRelease()       → cleans up; resets IsActive to false
```

A drag writes into the selected state on every frame, and category propagation copies each variable it writes into the category's other states. So a value that moves and then returns (an axis-lock flip, a drag back to where it started) still leaves an override behind. On release, `EditorContext.DoEndOfSettingValuesLogic` (and `PolygonPointInputHandler.OnRelease`) calls `GrabbedState.RemoveVariablesAddedWithoutChange` (shared with the arrow-key nudge through `GestureStartState`). That method removes each variable that was missing at the push and now holds null or the inherited value, along with its propagated copies. A new handler's release must go through it. A step that writes a variable without `ElementCommands.ModifyVariable` calls `ApplyReferencesAfterChange`; otherwise values that reference the variable stay old until the release.

A value to save is worked out inside `IWireframeObjectManager.LayoutWithoutSnapping()`, or the project's whole-pixel rounding ends up in the file. `InputHandlerBase` wraps `OnPush`, `OnDrag` and `OnRelease` in it; an override of `HandlePush`, or a command outside the handlers that reads `Absolute*` or a parent's size, opens it itself.

`HandlePush` returns `bool`: `true` means this handler claims the gesture and sets `IsActive = true`; `false` passes to the next handler or the rectangle selector.

A frame handles input in samples: `WireframeCanvasCore.HandlePointerSample` runs the cursor, rulers and `SelectionManager` once for each press and release since the last frame (`AvaloniaInputHostAdapter.HandlePointerSamples`), and moves in between are one sample. Read the button, position and modifier keys through `IGumCursorState` and `IHotkeyManager.IsPressedInControl`, which report the sample; state read live from the control or window is the state after all of them. An input event that changes what a click means (a key, any camera change through `CameraController.CameraChanging`, a press in another panel) calls `HandleWaitingPointerSamples` first, between frames, so a sample carries its own time (`HostPointerState.Time`); never compare it with the frame clock. A test that sets the time between clicks sets `InputClockOverride`, not only `TimeManager`. A sample that throws or opens a dialog drops the rest and lets go of the buttons.

`PrimaryClick` is a one-sample edge that needs the cursor on the canvas, so a release during a camera pan (`WireframeCanvasCore` skips `SelectionManager.Activity` while `CameraController.IsPanning`) or off the canvas is never seen. `WireframeEditor.ProcessHandleInput` treats an active handler with `PrimaryDownIgnoringIsInWindow == false` as that lost release, and `SelectionManager.ProcessInputForSelection` calls it on idle frames so the check runs; the texture-coordinate `RectangleSelector.ClickActivity` (`TextureCoordinatePlugin.Core`) does the same for `mSideGrabbed`. Losing the pointer capture is the same lost release: `AvaloniaInputHostAdapter` lets go of every button until the next press. A gesture that keeps its own held flag instead of reading the cursor (`CameraController`'s pan) must be told, through `HandleMouseCaptureLost`.

`SelectionManager.ProcessHandleInput` holds an active handler as the open gesture (see `gum-tool-undo`), so Ctrl+Z or another action can end a drag while the button is down. The rest of that press then does nothing (`_isPressUsedUp`); without that, the same press would start a marquee or change the selection.

Esc goes through `SelectionManager.TryCancelDrag`, one path for every handler and the marquee: it drops the open gesture, puts back the state and its category from the copies made at the push (`GestureStartState.Restore`) and rebuilds the canvas. So a drag writes only to the selected state and its category before release; anything else it writes would survive Esc.

A stored Width or Height is the size on the canvas only for Absolute units; for others it is padding, an offset or scaled. Resize math that writes one goes through `ResizeInputHandler.GetSizeFromStoredValue`.

### `IsActive` Flag

`IsActive = true` signals that a handler owns the current drag gesture. It suppresses the rectangle selector — `SelectionManager` passes `isHandlerActive = true` to `RectangleSelector.HandleDrag`, which returns immediately. Must be set in `HandlePush` when claiming a gesture and reset in `OnRelease`.

The base class `HandlePush` automatically checks `Context.IsSelectionLocked()` and returns `false` if locked. Handlers that **override** `HandlePush` must replicate or explicitly call this check.

A move is a movement on the canvas until `ElementCommands` writes it. `GetPositionChange` turns it into the X and Y of one instance: into its own parent's rotated space, minus what its selected parents carry it by (a parent with a locked X or Y carries only part), minus its own locks. Drag, nudge and grid snap all use it, so never rotate a movement in a handler or use one instance's parent for the whole selection. Code that reads a stored X or Y as a canvas position multiplies it by `GetPositionDirection` first: a larger Y is further up with the inverted center unit, and a larger X is further left in a flipped parent. `ShouldSkipDraggingMovementOn` says when no movement can change an instance's X or Y because its parents carry it; grid snap and rounding on release ask it. A resize does not: `ResizeInputHandler.ApplyCarriedResize` gives such an instance its own share of the drag after its parents have changed, then puts its edge opposite the handle back where it was on the canvas at the push.

A resize drag is turned into the axes of the resize handles (`SelectionBox`: the rotation all selected objects share, or upright when they differ), because Width and Height run along the object. The change of position it needs goes to X and Y through `GetObjectToParentRotation`, the rotation of the object relative to its parent; its rotation on the canvas is wrong there. Grid snap off the right angles puts only a dragged corner on the grid. The size comes from the whole cursor movement since the push and the keys held now, never from the live size: a key change puts the objects back to the push and applies the whole drag once. With several objects the cursor is at the corner of the box around them, not of each one, so each takes its share of the drag (`GetShare`), also with Shift, which then keeps each object's own ratio.

## Rectangle Selector (Marquee Selection)

**File:** `Tools/Gum.Presentation/Plugins/InternalPlugins/EditorTab/RectangleSelector.cs`

The rectangle selector activates on drag when no handler is active and the cursor is not over the element body (or Shift is held for additive selection), after a minimum drag distance is exceeded. `SelectionManager` passes `isHandlerActive` based on whether any handler's `IsActive` is `true`.

**Pixel thresholds scale with `ICanvasDisplayScale`.** Cursor positions are physical pixels (`AvaloniaInputHostAdapter` converts them), so a threshold constant is in device-independent pixels and is multiplied by `DisplayScale` where it is compared: `GrabbedState.PixelsToMoveBeforeDrag`, `RectangleSelector.MinimumDragDistance`, and `InputLibrary.Cursor`'s drag and double-click distances. A new threshold that skips this is half-size on a Retina display.

`GetElementsInRectangle()` finds visible elements whose bounds intersect the drag rectangle, skipping `ScreenSave` elements and instances where `Locked == true`. On release, it either replaces the selection or toggles additively (Shift held).

## Locking (`InstanceSave.Locked`)

`InstanceSave.Locked` is defined in `GumDataTypes/InstanceSave.cs`. The helper `EditorContext.IsSelectionLocked()` (in `Tools/Gum.Presentation/Plugins/InternalPlugins/EditorTab/Editors/EditorContext.cs`) returns `true` when every selected instance is locked; with some free, each handler skips the locked ones. `IsFirstSelectedLocked()` is for handlers that edit only one instance.

### Locked variables (`VariableLocks`)

A variable that is read-only in the Variables tab is read-only for every edit. `VariableLocks` (`Tools/Gum.ProjectServices/Editing/`) answers it for one object and state (reference line, forced category state, `Locked`); tool code asks through `ISelectedState.IsVariableLocked` / `GetVariableLocks`, and `gumcli edit` directly. Variables that share a grid row (Red, Green, Blue) lock together. F2, tree drops (`Parent`) and Make Default respect it too, but a route that clears a value asks `FindForClear`, which lets a value under a forced category state go. A new route that writes a variable asks it too, and never checks reference lines itself. The `EditorContext.Is...Enabled` flags are on when any selected object can change, so a handler also asks for each object. A handle that a lock hides (`EditorContext.Is...Locked`) still claims a push, sets `IsActive` and does nothing, so the push does not reach the object behind it or start a marquee.

Landmine: a test that locks through the instance's own line can pass with no check, because the edit's reaction applies that line again. Lock through a line in the instance's component.

### Where Locking Is Enforced

| Location | File | What It Prevents |
|----------|------|-----------------|
| `InputHandlerBase.HandlePush()` | `InputHandlerBase.cs` | Base lock check; handlers that don't override inherit this |
| `PolygonPointInputHandler.HandlePush()` | `PolygonPointInputHandler.cs` | Overrides base; manually checks lock before allowing vert select/add |
| `PolygonPointInputHandler.TryHandleDelete()` | `PolygonPointInputHandler.cs` | Prevents DEL key from deleting verts |
| `PolygonPointInputHandler.UpdateHover()` | `PolygonPointInputHandler.cs` | Hides the "add point" sprite on polygon edges |
| `ElementCommands.MoveSelectedObjectsBy()` | `Tools/Gum.Presentation/ToolCommands/ElementCommands.cs` | Skips locked instances in multi-selection moves |
| `ResizeInputHandler.ApplySizeChange()` | `ResizeInputHandler.cs` | Skips locked instances during resize |
| `MoveInputHandler.ReturnAxisToGrabPosition()` | `MoveInputHandler.cs` | Skips locked instances when returning the axis-locked axis to its grab position |
| `InputHandlerBase.RoundInstancesToUnitValues()` | `InputHandlerBase.cs` | Skips locked instances when a move or resize release rounds to whole numbers |
| `RectangleSelector.GetElementsInRectangle()` | `RectangleSelector.cs` | Excludes locked instances from marquee results |
| `SelectionManager.ReverseLoopToFindIpso()` | `SelectionManager.cs` | Prevents click-selection of locked instances on canvas |
| `AlignmentViewModel.ApplyToSelection()` / `CommonControlLogic.SetAndCallReact()` | `Tools/Gum.Presentation/Plugins/InternalPlugins/AlignmentButtons/` | Alignment tab skips locked instances and names them in Output; an axis with a locked variable is skipped as a whole (position, units, origin) |
| `ListBoxDisplay` (variable grid) | `WpfDataUi/Controls/ListBoxDisplay.xaml.cs` (WPF) and the list editor in `AvaloniaDataUi/Controls/CompositeDisplays.cs` (Avalonia), both over `ListBoxDisplayLogic` in `DataUi.Core` | Disables Add/Delete/Edit in list variables (e.g. polygon Points) |

### Locked + IsActive Interaction (Critical)

When a locked instance is selected and the cursor is over one of its polygon verts, `PolygonPointInputHandler.HandlePush` must: detect the vert, set `IsActive = true` (to suppress the rectangle selector), but not set `_grabbedIndex` (so `OnDrag` is a no-op), and return `true` to consume the push. Without setting `IsActive`, the rectangle selector activates on drag because the cursor over a vert is typically not "over body".

### Locked Selection Display

`LockedSelectionVisual` draws a dashed bounding rectangle for a locked selected instance, replacing the resize handles that would normally appear. It shows regardless of the instance's `Visible` property. Registered in `StandardWireframeEditor`; not used in `PolygonWireframeEditor`.

### Locked Instances Are Still Tree-Selectable

Locked instances cannot be canvas-clicked or rectangle-selected, but **can always be selected via the tree view** — the only way to select a locked instance to unlock it. Multi-selection of mixed locked/unlocked is supported; transforms apply only to unlocked members.

## `_lastPushWasOnLockedBody`

Tracked in `SelectionManager.ProcessInputForSelection()` — set to `true` when the selected instance is locked and the cursor is over the body. Used in `ProcessRectangleSelection()` to prevent deselection when the user releases the mouse over a locked body without dragging.

## Selection Event Cascade

When the user selects an instance (via tree view or wireframe), `SelectedState` orchestrates a synchronous cascade of plugin events:

```
User selects instance
  → SelectedState.HandleSelectedInstances()
    → PerformAfterSelectInstanceLogic()
      → SelectedStateSave = element.States[0]  (only when the current state is not in this element)
        → PluginManager.ReactToStateSaveSelected()  ← fires FIRST
    → PluginManager.InstanceSelected()               ← fires SECOND
```

**Key behaviors:**
- State selection fires BEFORE instance selection (from inside `PerformAfterSelectInstanceLogic`). State is only force-selected when the current state doesn't belong to the new element (checked via `AllStates.Contains`).
- Both events trigger `RefreshEntireGrid` in `VariableGridPluginBase`. `VariableGridSelectionCoordinator.ShouldRefreshOnInstanceSelected` (headless, tested) prevents the double refresh: `HandleStateSelected` records the whole `SelectedInstances` list it refreshed for, and `HandleInstanceSelected` skips only when the list still matches. Comparing only the first instance missed shift+click add or remove after a state click.
- `MainTreeViewPlugin` responds to `InstanceSelected` by syncing the tree view node. It sets `SuppressCallAfterClickSelect` on `ElementTreeViewManager` so the `Select` methods update the visual tree node without re-firing `CallAfterClickSelect`, which would cause a redundant plugin cascade.

**`IsInUiInitiatedSelection` vs `SuppressCallAfterClickSelect`:** `IsInUiInitiatedSelection` is set during `OnSelect` to prevent programmatic `Select` calls from re-entering while the tree view processes a user-initiated selection — but it's cleared before plugin events fire, so it doesn't prevent the `MainTreeViewPlugin` sync path. `SuppressCallAfterClickSelect` handles that case specifically.

### Cascade Key Files

| File | Purpose |
|------|---------|
| `Tools/Gum.Presentation/ToolStates/SelectedState.cs` | `HandleSelectedInstances`, `PerformAfterSelectInstanceLogic`, `HandleStateSaveSelected` |
| `Tools/Gum.Presentation/Plugins/PluginManager.cs` | `InstanceSelected`, `ReactToStateSaveSelected` event dispatch |
| `Tool/TreeViewPlugin.Core/MainTreeViewPlugin.cs` | Tree view sync with `SuppressCallAfterClickSelect` |
| `Tool/TreeViewPlugin.Core/ElementTreeViewManager.cs` | `Select` methods, `CallAfterClickSelect`, both suppression flags |
| `Tools/Gum.Presentation/Plugins/InternalPlugins/VariableGrid/VariableGridPluginBase.cs` | Selection handlers shared by both heads' `MainVariableGridPlugin` subclasses |

## Key Files Summary

| File | Purpose |
|------|---------|
| `Tools/Gum.Presentation/Wireframe/SelectionManager.cs` | Main coordinator; manages `IsOverBody`, routes events to handlers, passes `isHandlerActive` to rectangle selector |
| `Tools/Gum.Presentation/Plugins/InternalPlugins/EditorTab/RectangleSelector.cs` | Marquee selection; activation gated on `isHandlerActive` and `IsOverBody` |
| `Tools/Gum.Presentation/Plugins/InternalPlugins/EditorTab/Editors/Handlers/InputHandlerBase.cs` | Base class; provides default `HandlePush` with lock check |
| `Tools/Gum.Presentation/Plugins/InternalPlugins/EditorTab/Editors/Handlers/MoveInputHandler.cs` | Move gesture; also handles axis lock |
| `Tools/Gum.Presentation/Plugins/InternalPlugins/EditorTab/Editors/Handlers/ResizeInputHandler.cs` | Resize handle gestures |
| `Tool/EditorTabPlugin.Core/Editors/Handlers/PolygonPointInputHandler.cs` | Polygon vertex editing; overrides `HandlePush` (must manage lock manually) |
| `Tools/Gum.Presentation/Plugins/InternalPlugins/EditorTab/Editors/EditorContext.cs` | Provides `IsSelectionLocked()` helper used throughout handlers |
| `Tool/EditorTabPlugin.Core/Editors/Visuals/LockedSelectionVisual.cs` | Dashed bounding outline for locked selected instances; display-only, no interaction |
| `GumDataTypes/InstanceSave.cs` | `Locked` property definition |
| `Tools/Gum.Presentation/ToolCommands/ElementCommands.cs` | `MoveSelectedObjectsBy()`; skips locked instances in multi-move |
| `WpfDataUi/Controls/ListBoxDisplay.xaml.cs`, `AvaloniaDataUi/Controls/CompositeDisplays.cs` | Variable grid list editors (WPF, Avalonia); respect `IsReadOnly` (driven by `Locked`) |
