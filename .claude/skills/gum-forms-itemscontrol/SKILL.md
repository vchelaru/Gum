---
name: gum-forms-itemscontrol
description: ItemsControl and ListBox — Items/ListBoxItems relationship, templates, InnerPanel sync. Triggers: ItemsControl, ListBox, ListBoxItem, VisualTemplate, FrameworkElementTemplate, Items collection, ListBoxItems desync, list box item add/remove.
---

# ItemsControl and ListBox Reference

## Key Files

| File | Purpose |
|------|---------|
| `MonoGameGum/Forms/Controls/ItemsControl.cs` | Base class: Items property, template resolution, InnerPanel sync |
| `MonoGameGum/Forms/Controls/ListBox.cs` | Adds ListBoxItems tracking, selection, and ListBoxItem creation |
| `MonoGameGum/Forms/Controls/ListBoxItem.cs` | Individual row control; holds IsSelected, IsHighlighted, events |
| `MonoGameGum/Forms/VisualTemplate.cs` | Creates `GraphicalUiElement` instances (visual-first) |
| `MonoGameGum/Forms/FrameworkElementTemplate.cs` | Creates `FrameworkElement` instances (forms-first) |

## The Two Collections

`Items` and `ListBoxItems` are separate and can get out of sync.

- **`Items`** (`IList`, default `ObservableCollection<object>`) — the logical data collection. Can hold anything: strings, view models, `ListBoxItem` instances, or any `FrameworkElement` / `GraphicalUiElement`.
- **`ListBoxItems`** (`ReadOnlyCollection<ListBoxItem>`) — the visual row controls actually shown. Wraps `ListBoxItemsInternal` (a `List<ListBoxItem>`).

In normal usage (adding data objects to `Items`) they stay in sync. They diverge in several cases — see **Desync Gotchas** below.

## Data Flow: Items → InnerPanel → ListBoxItems

Adding to `Items` triggers a two-stage pipeline:

1. **`HandleItemsCollectionChanged`** — responds to `Items`. Creates or locates a visual and inserts it into `InnerPanel.Children`.
2. **`HandleInnerPanelCollectionChanged`** — responds to `InnerPanel.Children`. Calls `HandleCollectionNewItemCreated(frameworkElement, index)`.
3. **`HandleCollectionNewItemCreated`** (ListBox override) — if the item is a `ListBoxItem`, inserts it into `ListBoxItemsInternal` and calls `AssignListBoxEvents`.

`HandleCollectionNewItemCreated` is NOT called directly from step 1. It is only triggered by InnerPanel firing its own `CollectionChanged`. This indirection is intentional.

## What Gets Created Per Item Type

`HandleItemsCollectionChanged` dispatches based on what was added to `Items`:

| Item type added to `Items` | What happens |
|---------------------------|-------------|
| `FrameworkElement` | Its `.Visual` is inserted into InnerPanel directly — no new wrapper created |
| `GraphicalUiElement` | Inserted into InnerPanel directly — no wrapper |
| Any other data object AND `VisualTemplate` is set | `VisualTemplate.CreateContent(item, createFormsInternally:false)` is called; result inserted. ListBox's `HandleCreatedItemVisual` wraps a visual with no Forms control in a new `ItemFormsType` row; a plain ItemsControl leaves it bare |
| Any other data object, no `VisualTemplate` | `CreateNewItemFrameworkElement(item)` is called |

**ListBox overrides `CreateNewItemFrameworkElement`** with additional logic:

| Item type | ListBox behavior |
|-----------|----------------|
| `ListBoxItem` | Used as-is — no template, no wrapping |
| Anything else | Calls `CreateNewVisual(vm)` (uses `VisualTemplate` or `DefaultFormsTemplates[typeof(ListBoxItem)]`), then wraps result in a `ListBoxItem` via `CreateNewListBoxItem`. `BindingContext` and `UpdateToObject` are called on the result. |

## Templates

There are two template types with different roles:

**`VisualTemplate`** — produces a `GraphicalUiElement` (visual-first).
- Constructed with a `Type` (must have `(bool, bool)` or no-arg constructor), `Func<GraphicalUiElement>`, `Func<object, GraphicalUiElement>`, or `Func<object, bool, GraphicalUiElement>`.
- Used by `CreateNewVisual`. When constructed from a `Type`, calls it with `(true, false)` — `createFormsInternally:false` prevents the visual from creating its own Forms object, since the ListBox will wrap it.
- Set on `ItemsControl.VisualTemplate`. Changing it clears and rebuilds all visuals.

**`FrameworkElementTemplate`** — produces a `FrameworkElement` (forms-first).
- Constructed with a `Type` or `Func<FrameworkElement>`.
- Used by `CreateNewItemFrameworkElement`. For ListBox, the result must be a `ListBoxItem` subclass or an exception is thrown.
- Set on `ItemsControl.FrameworkElementTemplate`.

**Global fallback** — if neither template is set, `DefaultFormsTemplates[typeof(ListBoxItem)]` is used (set during app initialization). This is the normal path for default apps.

**Setting a template clears and rebuilds all existing items** — both `VisualTemplate` and `FrameworkElementTemplate` setters call `ClearVisualsInternal()` and replay the Items collection.

## Desync Gotchas

### 1. Adding a non-ListBoxItem FrameworkElement to Items

When a `Button`, `CheckBox`, or other `FrameworkElement` is added to `Items`, its Visual is inserted into InnerPanel. `HandleInnerPanelCollectionChanged` fires, but `asGue.FormsControlAsObject` is the `Button` (not a `ListBoxItem`), so `HandleCollectionNewItemCreated` is called with a `Button`. ListBox's override only inserts into `ListBoxItemsInternal` if the item `is ListBoxItem`, so the `Button` is silently skipped. **`Items.Count` increases but `ListBoxItems.Count` does not.**

### 2. Panel children that are not in Items

`InnerPanel.Children` can hold children with no place in `Items`: a decoration, or anything a project or code puts straight into the panel (a rectangle, a Button). A `ListBoxItem` put straight into a ListBox's panel becomes an item. A `MenuItem` or `TabItem` a screen puts in a Menu or TabControl becomes a row but not an item.

So an `Items` index is not a panel index. `ItemsControl._itemsByVisual` records which child shows which item; convert with `GetPanelIndexForItemIndex`, `GetItemIndexForPanelIndex` or `CountItemVisualsBefore`, and use `GetRowPlace` for a place in a row list. Read a panel index before removing the item's visual: afterwards its place among the other children is lost. An item appended to `Items` goes at the end of the panel. Tests: `PanelChildrenThatAreNotRowsTests`.

### 3. Gum tool pre-filled ListBox and Menu (IsAuthoredRow / AdoptAuthoredRow)

When a Visual with an InnerPanel is assigned, `ItemsControl.ReactToVisualChanged` finds the panel children whose control passes `IsAuthoredRow` (`ListBoxItem` in ListBox, `MenuItem` in Menu) and calls `AdoptAuthoredRow` for each, which puts them at the front of `Items` and the row list and hooks their events. Adopted items are tracked through `AdoptVisualAuthoredItem`; `MenuItem` adopts its `SubItemContainerInstance` children the same way. Adoption runs only on assignment, so later direct panel adds follow the normal panel path.

Adoption happens only while `Items` is the control's own default collection. Once `Items` has been assigned (a bound `ObservableCollection`, for example), `CanAdoptVisualAuthoredItems` is false: authored rows are taken out of the new panel (put back when the Visual is removed) and a MenuItem leaves its authored sub-items alone, so the assigned collection is never written to by a Visual swap.

On a Visual swap, the old Visual's adopted items are dropped from `Items` and items added in code are re-added after the new Visual's own children. Rows for data objects are recreated, and a ListBox keeps its selection by data object.

A direct `InnerPanel.Children.Move` reaches `HandleInnerPanelChildMovedExternally`. ListBox syncs `Items`/`ListBoxItems` for a row that is itself in `Items`, including an `Items` the caller assigned. A data-backed row's move, or an `Items` that is read-only or fixed-size (an array), leaves both collections untouched. During a hot reload a move only refreshes `ListBoxItems` from the panel; `ItemsControl.SyncAuthoredItemsAfterReload` puts `Items` in the panel's order afterwards. Code that moves the panel and syncs itself sets `IsMovingInnerPanelChildInternally` around the move so the sync doesn't run twice.

### 4. Row places and Items indexes differ

`Items` can hold controls that are not rows, so `ListBoxItems[SelectedIndex]` can be the wrong row. `HandleItemSelected` uses the clicked row's `DataObject`; from an `Items` index, use `ListBox.GetRowForItemsIndex`.

### 5. AssignListBoxEvents idempotency

`ListBoxItem.AssignListBoxEvents` is guarded by `hasHadListBoxEventsAssigned`. A `ListBoxItem` that bypasses normal item creation (e.g., added to InnerPanel directly without going through `Items`) may or may not have its events assigned. If events are missing, the item renders but clicking it produces no selection change.

### 6. Collection lifetime

`Items` and ComboBox's pending items are observed through `WeakCollectionChangedListener<TOwner>` (bottom of `ItemsControl.cs`), so a view model's collection never keeps a control alive. Its handler must be a `static` lambda that reaches the control only through the `owner` argument; a lambda that captures the control makes the subscription strong again.

## Authoring Items In The Gum Tool

Items placed in a ListBox, ComboBox or any container instance in the tool are parented to the instance's **Default Slot**, never to the instance itself: the demo screens set `ListBoxItemInstance.Parent` to `ResolutionBox.InnerPanelInstance`, not `ResolutionBox`. When writing a screen's `.gusj` or `.gusx` by hand (or generating one), read the component's Default Slot and parent to that child; a direct child of the control bypasses `InnerPanel` and the items never appear in the list. See `docs/gum-tool/gum-elements/component/default-child-container.md`.

## Selection

`SelectedItems` is an `ObservableCollection<object>` (not replaceable, only modified). `SelectedObject` and `SelectedIndex` are convenience properties that read/write the first entry in `SelectedItems`.

`SyncIsSelectedFromSelectedItems` walks `ListBoxItemsInternal` and reconciles `IsSelected` on each item. It runs whenever `SelectedItems` changes or `SelectedObject`/`SelectedIndex` are set.

`SelectionMode` controls click behavior: `Single` (default), `Multiple` (each click toggles), `Extended` (Ctrl/Shift modifier keys). Gamepad/keyboard input always uses single-selection behavior regardless of mode.

Selection resolves rows through `ListBoxItem.DataObject`, which is the entry in `Items` the row shows; for a `ListBoxItem` added to `Items` that is the row itself. `ListBox.HandleCollectionNewItemCreated` sets it for every row that enters the panel for an item. A row that removal discards while selected is reported through `HandleCollectionItemsRemoved`, which raises `SelectionChanged` with `RemovedItems`; `ComboBox` relies on that event to clear its text.

## DisplayMemberPath

When set, `DisplayMemberPath` causes `listBoxItem.UpdateToObject(property_value_as_string)` instead of `UpdateToObject(the_object_itself)`. This applies both on initial creation and when `DisplayMemberPath` is changed after items are already loaded.
