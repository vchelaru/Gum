---
name: gum-tool-variable-grid
description: Gum Variables tab and DataUiGrid. Triggers: Variables tab, DataUiGrid control, MemberCategory, InstanceMember, category population, property grid refresh, expansion state persistence.
---

# Gum Variables Tab & DataUiGrid Reference

## Overview

The **Variables tab** displays and edits properties of the selected element, instance, state, or behavior. The grid's model is framework-neutral in `DataUi.Core` (net10.0: `InstanceMember`, `MemberCategory`, `DataUiGridModel`, `DisplayerRegistry`, and the editor logic classes, still in the `WpfDataUi.*` namespaces). `WpfDataUi` holds only the WPF views (`DataUiGrid`, an `ItemsControl` over a `DataUiGridModel`, plus the editors) and `AvaloniaDataUi` the Avalonia ones (`DataUiGrid.cs`, `SingleDataUiContainer.cs`, editors under `Controls/`, all built in C#); the Avalonia head is the shipped tool, the WPF head is frozen. Categories render as collapsible `Expander` sections.

Headless Variables grid scenarios and their harness: `Tests/Gum.Avalonia.Tests/VariableGrid/README.md`.

> Icons rendered inside the Variables grid (unit selectors, alignment, dock/anchor, origin/sizing toggle-button option displays) come from the `GumIcon`/`PathGeometry` pipeline. For authoring or replacing them see [gum-icons](../gum-icons/SKILL.md).

---

## Architecture Layers

```
[User selects object]
        ↓
[VariableGridPluginBase] (event subscription; each head exports a MainVariableGridPlugin subclass)
        ↓
[PropertyGridManager.RefreshDataGrid()]
        ↓
[ElementSaveDisplayer.GetCategories()]
        ↓ (produces List<MemberCategory>)
[DataUiGrid.SetCategories()]
        ↓
[WPF Expander per MemberCategory, rows per InstanceMember]
```

---

## Key Files

| Purpose | File Path |
|---------|-----------|
| Grid logic (categories, filter, expansion memory, multi-select) | `DataUi.Core/DataUiGridModel.cs` |
| Editor choice (preferred displayer, custom options, type, text) | `DataUi.Core/DisplayerRegistry.cs`, keys in `DataUi.Core/DataTypes/StandardDisplayers.cs` |
| WPF DataUiGrid control (renders the model) | `WpfDataUi/DataUiGrid.cs` |
| DataUiGrid XAML template | `WpfDataUi/Themes/Generic.xaml` |
| Avalonia DataUiGrid control and row host | `AvaloniaDataUi/DataUiGrid.cs`, `AvaloniaDataUi/SingleDataUiContainer.cs` |
| Avalonia editors | `AvaloniaDataUi/Controls/SimpleDisplays.cs`, `CompositeDisplays.cs`, `TextBoxDisplay.cs` over `DataUiDisplayBase` |
| Avalonia drag/scrub capture (ends once on release or capture loss) and wheel-ignoring closed combo | `AvaloniaDataUi/Controls/CapturedPointerDrag.cs`, `WheelIgnoringComboBox` in `SimpleDisplays.cs` |
| MemberCategory / InstanceMember models | `DataUi.Core/DataTypes/` |
| Gum-specific member subclass | `Tools/Gum.Presentation/PropertyGridHelpers/StateReferencingInstanceMember.cs` |
| Plugin wiring selection events | `Tools/Gum.Presentation/Plugins/InternalPlugins/VariableGrid/VariableGridPluginBase.cs` (each head exports a `MainVariableGridPlugin` subclass) |
| Category population manager | `Tools/Gum.Presentation/Plugins/InternalPlugins/VariableGrid/PropertyGridManager.cs` |
| Category factory | `Tools/Gum.Presentation/Plugins/InternalPlugins/VariableGrid/ElementSaveDisplayer.cs` |
| Behavior categories | `Tools/Gum.Presentation/Plugins/InternalPlugins/VariableGrid/BehaviorShowingLogic.cs` |
| What a head supplies (tab view, Gum displayer controls) | `IVariableGridHead` / `IVariablesTabView`; `Gum/.../VariableGrid/WpfVariableGridHead.cs` and `Tool/Gum.Avalonia/Plugins/VariableGrid/` |
| WPF host UserControl | `Gum/Plugins/InternalPlugins/VariableGrid/MainPropertyGrid.xaml(.cs)` |
| Composite member model | `DataUi.Core/DataTypes/CompositeInstanceMember.cs` |
| Composite descriptor registry | `Tools/Gum.Presentation/Plugins/InternalPlugins/VariableGrid/CompositeMemberRegistry.cs`, `CompositeMemberDescriptor.cs`, `CompositeMemberLogic.cs` |

The controller, the row adapter, the composites, and the standard-element displayer setup are all headless in `Gum.Presentation`; the heads only render. `PropertyGridManager` talks to the grid through `IDataUiGrid` and to the view through `IVariablesTabView`, which it gets from the head's `IVariableGridHead`. Gum-specific editors are named by `GumDisplayers` keys (units, alignment, origin toggles, color, corner radius, remove button); each head registers its controls for them (WPF in the static `SingleDataUiContainer.DisplayerRegistry`, Avalonia in `AvaloniaVariableGridHead.Displayers`). What those editors show is shared too: the toggles' options and icons come from `VariableGridToggleOptions` (including the standard-element exclusions for width units, height units, and Y origin) and the corner-radius field logic from `CornerRadiusDisplayLogic`, so change options there, never in a head's control.

Numeric drag-scrub reports every intermediate tick as `VariablePropertyCommitType.Intermediate` and only the mouse-up as `.Full` (`SetVariableLogic.ReactToPropertyValueChanged`'s `isFullCommit` param) — an expensive per-set side effect (e.g. font regeneration) must gate on `Full`, not fire per-tick; see `GraphicalUiElement.SuppressFontRegeneration`. The variable reference cascade (`VariableReferenceLogic.DoVariableReferenceReaction`) also waits for `Full`, so a drag editor must end with a `Full` commit on release and on pointer-capture loss, or the followers stay stale. Intermediate scrub ticks still raise `PluginManager.VariableSet` (from `SetVariableLogic`), so every `VariableSet` handler, the canvas's `HandleVariableSetLate` included, runs on each tick unless it checks `isFullCommit`.

---

## Deleting a Custom Variable

`DeleteVariableService` (`Tools/Gum.Presentation/Plugins/InternalPlugins/VariableGrid/DeleteVariableService.cs`) handles the right-click delete; the rules and the data change are in `VariableRemovalLogic` (`Tools/Gum.ProjectServices/Editing/`), shared with `gumcli edit`. It blocks when the variable is referenced through a `VariableReferences` binding, or when an inheriting element exposes a *different* inner variable under the same name. An instance-level value elsewhere in the project, or an inheriting element's own value for the variable, is instead cascaded through `InstanceOverrideRemover`: removed there too, and recorded via `IUndoManager.RecordCrossElementVariableChanges` so undo restores it there as well. See ADR 0016 and the `gum-tool-undo` skill's cross-element exception.

---

## Non-Obvious Behaviors

### SetCategories Expansion Preservation

`DataUiGridModel.SetCategories()` captures `{name → IsExpanded}` from existing categories, replaces the list, then re-applies the saved values by name. Category collapse state persists across selection changes within a session. `IsExpanded` is `Mode=TwoWay` in the XAML template so user gestures write back to the model immediately.

Landmine: the backing `_expansionStates` dictionary is **static** and keyed only by category name, so every `DataUiGrid` in the tool shares one expansion memory and same-named categories in different grids overwrite each other. Anything that expands a category programmatically must keep that out of the dictionary, or it persists as the user's preference for every later selection.

### Scroll Position per Kind of Selection

`VariableGridScrollMemory` (`Tools/Gum.Presentation/.../VariableGrid/`) keeps one topmost-row name and offset per kind of selection (any instance, an element's state, a category, a behavior), with the instance prefix stripped so a Rectangle and a Circle land on the same variable. It is written only from `DataUiGrid.UserScrolled` (wheel or scroll bar input) and read by `PropertyGridManager.KeepScrollPositionPerSelection` when the shown selection changes; with nothing stored, or the row missing, the grid keeps its offset. Landmine: scrolls from code (restores, `FocusMember`, content resizing) also raise `ScrollChanged`, so anything that should follow only the user must key off input, not that event.

### Detail Text Links

A reference-driven row's "Set by Other.X" names its source as a link: `VariableReferenceLinkLogic` (headless) builds an `InstanceMember.DetailLink` for plain variable paths only, and `DataUiDisplayBase.RefreshHint` draws it. Each category in a "Set by A, B" line is a link in `InstanceMember.MoreDetailLinks` that selects the category's first state setting the variable (`SubtextLogic.GetCategorySettings`), placed by `DetailTextLink.Start` on that line (`SubtextLogic.GetSetByNameStarts`), since a description may name the same category. Every link click ends in `PropertyGridManager.FocusVariableRow`, which focuses the target row after layout (a channel name finds its composite row), and that focus lights the variable on the canvas through `VariableRowHighlight`. The same class builds `InstanceMember.DetailAction` (Unlink, drawn as the Delete icon via the head's `DataUiDisplayBase.DetailIconFactory`; only when the selected state's own list holds the line), which comments the line out through `ISetVariableLogic.PropertyValueChanged`; the view appends it to the first line of the text. A row whose line lives in another state or a base element gets instead a "Set in Default state" / "Set in base Button" line (`GetDeclaration`) whose link selects that state and focuses the row; `CompositeMemberLogic` moves such placed links onto the swatch when the swatch repeats their line. The Variable References box holds only the selected state's own lines (`OwnReferenceLines`, shared with `gumcli edit`); lines from Default, a base, the instance's type or a state selected on the instance still lock their rows, and lock the variable for every other edit (`VariableLocks`, see `gum-tool-selection`). `ReferenceListDeclaration.FindSetters` finds the line that wins for each variable over all of those lists; don't use `GetVariableListRecursive` or `GetValueRecursive` for that, because they stop at the first list. An empty list hides nothing, on the canvas and in a game too. A line in the instance's type resolves in that type's scope, not the element shown. Hit-test links with `CharacterHit.FirstCharacterIndex`, not `TextPosition` (which counts a character's right half as the next one). Landmine: a read-only row disables its content, hint included, and a disabled control gets no pointer events, so the click is handled on the displayer itself (`HandleHintPointerPressed`), not on the hint's `TextBlock`.

### Leftover Variables

`VariableSaveLogic.GetIfVariableIsActive` hides variables the element's or instance's type does not define. Since #7191 a base type change deletes them (`BaseTypeVariablePruner`), so only projects saved by an earlier Gum still hold hidden leftovers; keep the hiding for those.

### Hiding a Row

A row is hidden by removing it from `category.Members`, not by a visibility flag — see `DataUiGridModel.RefreshDelegateBasedElementVisibility`. Row striping stays correct because removed rows no longer count toward `AlternationIndex`. Removal loses the row's position though, and that method re-adds with `Add` (appending), so anything that restores rows needs its own ordered snapshot: `MemberCategoryFilter` (`DataUi.Core/MemberCategoryFilter.cs`) does this for the Variables tab filter box, and `DataUiGridModel.ApplyMemberFilter` re-applies its predicate after every `SetCategories`.

Emptying a category hides its header only because each category `DataTemplate` binds the `Expander`'s `Visibility` to the neutral `MemberCategory.IsVisible` bool (computed from `Members.Count`) through a `BooleanToVisibilityConverter`. Those templates are the three `MemberCategory` `DataTemplate`s in `Gum/Themes/Frb.Styles.Defaults.xaml` and `WpfDataUi/Themes/Generic.xaml` — a new one that omits the binding leaves empty headers stacked on screen, with nothing in the model to indicate the mistake.

### Paired Rows (X/Y, Width/Height, texture rectangle, gradient points)

Avalonia only. `DataUiGrid.RowPairs` (the Variables tab sets `VariableGridRows.Pairs`) shows two members side by side, and it is purely a view concern: `category.Members` stays flat, so the filter, lookups by name, multi-select and copy/paste see ordinary rows. `RowProjection` folds a pair into one row at the first member's place, and `PairedRowView` hosts two ordinary rows, each framed by `RowDecorator`, so each cell keeps its own set-value marker and detail text. It stacks the cells when `DataUiDisplayBase.CompactMinimumWidth` says both cannot fit, and stacked cells clear `IsCompact` so they take the normal label column like single rows. Only plain numeric text fields in the same category that hide together belong in a pair; nullable members (the Min/Max sizes) stay out because their "Is Null" box needs the room.

### Structural Rebuild vs. Partial Refresh

`PropertyGridManager.RefreshDataGrid` tracks the previous display target (element, state, instances, behavior). If unchanged and `force=false`, it calls `Refresh()` to update values without recreating categories. If the target changed, it calls `SetCategories` with a fresh list from `ElementSaveDisplayer`. `force: true` builds fresh categories, but when the same target is showing (`IsSameTarget`: same element, instances and behavior, matched by name too; a click on another state of them counts) `KeepExistingRows` re-points each surviving row's member (`StateReferencingInstanceMember.Retarget`, `CopyDisplayFrom` of a composite or multi-select row) and only adds or removes the rows that changed, so an open editor (the color picker flyout, a focused field) survives. A recreated row closes any flyout open on it. Undo applies onto the existing StateSave (no new object) and a file reload clears the selection first, so only a state click hands this path a different StateSave; the Variables grid turns `IsAutoPopulateCategoriesEnabled` off, since setting `Instance` with it on would clear the rows first.

Landmine: `SetCategories` is not the only way the grid's categories change. `PropertyGridManager.ReconcileCategories` retargets, swaps (`RemoveAt` plus `Insert`), appends, and drops categories **one at a time** on the live `Categories` collection, so it fires `Add`/`Remove` and never the `Reset` that `SetCategories` produces. Anything deriving state from the category list has to handle both shapes — hooking `SetCategories` alone leaves the state stale after an ordinary selection change, with no error anywhere.

Landmine: a row's editor kind can change without the row being replaced. `PreferredDisplayer` is computed live (a converter's options, such as Current Chain Name's chains, read the current selection), so `CanRetargetTo` compares two values that both read the new target and keeps the row. The Avalonia `SingleDataUiContainer.RefreshDisplayerType` swaps the editor when the member raises `PreferredDisplayer` (`Retarget` does) and on every `DataUiGrid.Refresh`. A variable that changes another row's options must ask for at least a value refresh in `SetVariableLogic.VariablesRequiringRefresh`, as `SourceFile` does.

A step of a canvas drag calls `IGuiCommands.RefreshChangedVariableValues`, which compares the selected state with the values at the last refresh and updates only the rows whose variables differ. It sees no edit outside that state, so any other edit calls `RefreshVariableValues`. An unforced `RefreshVariables` with several instances selected rebuilds every row each time, so never call it per step.

Landmine: a value refresh keeps the row's editor, so an editor's `Refresh` must show a null value (selected objects that differ) as blank. One that skips null keeps the old value on screen. An editor that changes one part of a composite value commits a `MemberValueEdit`, so each selected object keeps the rest of its own value.

### Control Recycling (SingleDataUiContainer)

WPF only. The Avalonia grid does not pool: rows are rebuilt (Avalonia editors are cheap) and a displayer re-bound to a new member resets its per-member state, which is what the pooling fix below requires anyway. In WPF, `SingleDataUiContainer` maintains a static `Dictionary<Type, Stack<UserControl>>` pool. When a container is removed from the visual tree (`Unloaded`), its inner displayer control is detached and pushed onto the type-keyed stack. When a new container needs a displayer, `CreateInternalControl` first checks if the existing control already matches the needed type (reuse in-place — preserves focus), then tries the pool via `TryGetFromPool`, and only falls back to `Activator.CreateInstance` if both miss. Pooled controls must clean up stale state when reassigned to a new `InstanceMember` (e.g., `TextBoxDisplay` detaches old event handlers, resets error/multiline state, and calls `Refresh`). `SetCategories` uses `BulkObservableCollection.ReplaceAll` (single `Reset` notification) which triggers WPF to unload old containers (returning controls to the pool) and create new ones (pulling from the pool).

### Multi-Select Path

When multiple instances are selected, `DataUiGridModel.BuildMultipleCategoryLists` merges their categories into one list. `MultiSelectInstanceMember` wrappers change every wrapped row in a loop, for a typed value and for Make Default alike (`SetEachMember`, the one place that raises the batch events); `MultiSelectCommitLogic` (`Tools/Gum.Presentation/.../VariableGrid/`) marks the rows `IsCallingRefresh = false` and does the undo record and the structural refresh (`ISetVariableLogic.RefreshInResponseToVariableChange`) once per batch.

A row shows only when every wrapped member has the same choices in any order, or without choices the same type (`DataUiGridModel.GetIfShouldExclude`; `float` next to `float?` shows and edits as `float`); otherwise it is hidden, so no instance stores a value it can't have. That compares nothing when the choices come from the selection: a converter shared by a standard or category variable must implement `IPerRowTypeConverter`.

Landmine: a Ctrl+click in the tree can select instances of different elements and behaviors, while `SelectedElement`, `SelectedStateSave` and `SelectedInstance` describe only one of them. Code that builds or edits a row, or reacts to the edit (`SetVariableLogic`), uses the row's own instance, element and state (`PropertyGridManager.GetInstanceCategories`, `VariableGridEntry.GetStateToEdit`). A behavior's instance has no element at all (`ParentContainer` is null).

Landmine: a commit that rebuilds the grid detaches its own editor, and that editor's focus-loss handler then commits again from inside the first commit. `IDataUiExtensionMethods.TrySetValueOnInstance` skips a commit from an editor whose own commit is still running; without that skip, a nested multi-select commit overwrites `MultiSelectCommitLogic`'s single stored undo lock and leaks the first one, which stops undo recording for the rest of the session.

Landmine: `IsCallingRefresh = false` only defers the grid/tree rebuild and undo. Everything else in `VariableGridEntry.NotifyVariableLogic` → `SetVariableLogic.ReactToPropertyValueChanged` (autosave, plugin `VariableSet`, codegen) still runs once per selected instance, so a new per-set side effect added there runs N times on a multi-select edit unless it is gated on `IsCallingRefresh` or moved into the batch.

Landmine: a multi-select edit runs the whole set pipeline once per selected instance, and each pass asked for a grid rebuild (a `VariableReferences` edit asked twice: the line expansion's `RefreshVariables(force)` and the grid plugin's `VariableSet` handler), about 0.7 s each on 19 Rectangles. `MultiSelectCommitLogic`, every canvas drag frame and release (`InputHandlerBase`), an arrow-key press and its release, and the Alignment tab open `IPluginManager.BeginVariableSetBatch`; while it is open `VariableGridPluginBase` defers those rebuilds (and `PropertyGridManager` the value refresh) and does one when `VariableSetBatchEnded` fires. `VariableSetBatchCompleted` fires per changed element, so it can name one that is not selected. A new plugin reaction that covers the whole element must do the same (`PluginBase.IsVariableSetBatchOpen`). To find where an edit's time goes, run the tool with `GUM_TOOL_LOG=<absolute path>` (`Gum.Diagnostics.ToolLog`: timed stages, plugin callbacks of 1 ms or more, flushed per line, off and free otherwise) and add a `ToolLog.Begin` around the suspect stage.

### StateReferencingInstanceMember

All members in the Variables tab use `StateReferencingInstanceMember` (subclass of `InstanceMember`), not the generic reflection path. Its `IsReadOnly` returns `true` when `InstanceSave?.Locked == true`. Its `IsDefault` returns `true` when the value is absent from the selected state (not inherited from defaults).

A row is also read-only, with a tooltip naming the category, when a forced category state sets its variable: the state a Forms behavior line picks (`ButtonCategoryState = IsEnabled ? ...`), which the canvas layers over Default. `ElementSaveDisplayer.DisableRowsSetByForcedCategories` reads `BehaviorToolOnlyReferencesApplier.GetVariablesSetByForcedCategories`, the states `WireframeObjectManager.ApplySelectedStateAfterCreation` applies, minus those a game applies before the values (`OrientationCategory` and `LineModeCategory`, where the control is used) or never (`TreeViewCategory`): a value that shows in a game is never refused. `ValueUnderCategoryStateCase` checks every stock category in a game and against the lock. A row for an exposed variable follows the variable behind it, through any number of components, in the Default state only: a state of another category shows its value once a game applies it. Make Default still works on such a row, since new states of the category take the stored value: `VariableLock.AllowsClear` says which locks allow a clear, and `gumcli edit`'s `clearVariable` asks the same through `VariableLocks.FindForClear`. Checking one state of a category is enough: setting a variable in one state adds it to every state of the category (`VariableInCategoryPropagationLogic`), and a partly set category exists only in hand-edited files, which Gum does not support.

---

## Custom Displayers (how a variable gets non-default UI)

Most variables render with a default control inferred from their type. A variable gets a *different* control — slider, angle dial, alignment/origin toggles, parent dropdown — through three knobs on `InstanceMember`:

- **`PreferredDisplayer`** (a `Type`) — selects which control renders the row. Neutral code assigns a key type (`StandardDisplayers.Slider`, ...) that each head's `DisplayerRegistry` resolves to its own control; a concrete WPF control type still works inside the WPF head. The row host (`SingleDataUiContainer`) instantiates the resolved control.
- **`PropertiesToSetOnDisplayer`** (a `Dictionary<string, object>`) — after the control exists, the container *reflectively* sets each named property on it. A slider's `MinValue`/`MaxValue` (the "range") are just two such pushes onto a control already chosen by `PreferredDisplayer` — they do **not** create the slider on their own.
- **`UiCreated` event** — for config that must be computed per-instance instead of a constant (see `MakeDegreesAngle`, and the WpfDataUi sample's per-character `MaxValue`).

Gum's built-in variables are wired in `Tools/Gum.Presentation/Plugins/InternalPlugins/VariableGrid/StandardElementsManager.GumTool.cs` (slider for color channels, angle dial, alignment, origin, parent dropdown), as neutral `StandardDisplayers`/`GumDisplayers` keys. That file is where to look or add.

> Naming trap: `MinWidth`/`MaxWidth`/`MinHeight`/`MaxHeight` in `StandardElementsManager.cs` are real runtime layout clamps — unrelated to a displayer's slider `MinValue`/`MaxValue`.

The icon-based displayers (origin/alignment/dock toggles) get their glyphs from the `GumIcon` pipeline — see [gum-icons](../gum-icons/SKILL.md). **A new toggle-button strip gets an icon on every option (`GumIconName` in `VariableGridToggleOptions`), like every existing strip; do not ship text-only buttons.** Load `gum-icons` before adding the option set. The Font drop-down lists installed families through `IInstalledFontProvider` (SkiaSharp on every OS).

**Landmine: a new custom `IDataUi` displayer must wire its own right-click menu and default-value highlighting — nothing does either for you.** `SingleDataUiContainer`/`DataUiGrid` never touch `ContextMenu` or background color. Every existing displayer (`ColorDisplay`, `SliderDisplay`, `TextBoxDisplay`, ...) attaches a WPF `ContextMenu` to its root element in XAML and calls `this.RefreshContextMenu(yourRoot.ContextMenu)` from `Refresh()` — skip it and `InstanceMember.ContextMenuEvents` (Make Default, Copy Qualified Variable Name, expose/un-expose) silently never reach an actual menu; right-click does nothing. Default-value background tinting (driven by `InstanceMember.ValueState`; the WPF brushes are `DataUiBrushes.DefaultValueBackground` / `IndeterminateValueBackground`) is likewise opt-in per displayer — copy the pattern from `WpfDataUiTextBox.ApplyValueState`, don't assume a new control gets it for free. Both gaps compile fine and only show up as "this row behaves differently from every other row" in manual testing.

In the Avalonia head the Variables tab's row frame (`VariableGridRows.Frame`: set-value marker, category bar, separators) opens the same menu as the row's editor, through `DataUiContextMenus.Attach(row, () => displayer)`; the marker's "Set in <state> state" tooltip comes from `SetMarkerToolTip`.

Same opt-in-per-displayer trap for click-drag-over-label-to-scrub a numeric value: the value math is `LabelDragScrubLogic` (`DataUi.Core/Controls/`), wired by `TextBoxDisplay` (`EnableLabelDragValueChange`, `LabelDragValueRounding`/`LabelDragChangeMultiplier`), not by `DataUiGrid`/`SingleDataUiContainer`. The view feeds it relative pointer deltas from pointer capture; nothing warps the cursor. `CapturedPointerDrag` handles the press, so when a grid editor holds focus it focuses the handle for that press only; without that, a field holding typed text never loses focus and never applies it. Focus elsewhere (the canvas's arrow-key nudge) is left alone, and a handle left `Focusable` would take focus on every press. `MultiLineTextBoxDisplay.Refresh` keeps unapplied typed text while the field is focused, as `TextBoxDisplay` does, and drops it when the row moves to another member or instance. A custom or composite displayer gets no drag-scrub on its fields unless it drives the same logic.

---

## Composite Members (several variables, one row)

A separate mechanism from `PreferredDisplayer` above: `CompositeMemberLogic.Apply` runs after categories are built and collapses a fixed set of sibling "channel" `InstanceMember`s into a single `CompositeInstanceMember` row, driven by an `IDataUi` control bound to one composed value (not a raw variable). The registered descriptors, all in `CompositeMemberRegistry`, are color (`Red`/`Green`/`Blue` → one swatch row, key `GumDisplayers.Color`), corner radius, and the two NineSlice per-side rows (border scale and source cut), which share `NineSliceSidesComposite` and the Avalonia `NineSliceSidesDisplay`. A new value-plus-four-overrides row reuses `LinkedOverridesDisplay`; register a control for each new key in each head.

Landmine: `CompositeMemberLogic.GroupTriples` (through `CompositeMemberDescriptor.GroupChannels`) matches channels by finding the **first channel's root name as a literal substring** inside a candidate member's root name, splitting off the prefix/suffix, then requiring every other `ChannelRootNames` entry to exist verbatim at that same prefix/suffix. **All channels must be present as real, non-excluded `VariableSave`s in the same category** (mind `MinimumGumxVersion` gating in `ShapeVariableVersionGate.cs`) — if even one is missing, no composite forms and the rest render as ordinary individual rows, silently, with no error.

The grouping rule itself is `CompositeMemberDescriptor.GroupChannels`, shared with the category view (a state category selected): `StateSaveCategoryDisplayer` groups each instance's variables by root name the same way and shows one remove row per complete set (`Thumb.Color`), whose trash removes every channel in one undo step through `IVariableInCategoryPropagationLogic.AskRemoveVariablesFromAllStatesInCategory`.

Landmine: `CompositeInstanceMember.HandleCustomSet` writes **every** channel on every commit, but skips a channel whose decomposed value already equals its current value — this guard matters. It's harmless to omit for Color (an edit there is always "set all of R/G/B explicitly"), but a composite whose channels carry inherit-vs-explicit semantics via nullability (e.g. corner radius's per-corner overrides, where `null` means "inherit the uniform value") would otherwise force-write `null` onto every hidden/untouched channel on every commit, silently flipping it from inherited to explicitly-set and corrupting `IsDefault` bookkeeping for a value nobody touched. "Linked vs. unlinked" for such a composite isn't a stored flag either — it's derived purely from whether the override channels currently resolve to null, recomputed from `ChannelMembers` on every `Compose`.

### Shader Parameter Rows: Expose

A scalar shader parameter row (`VariableGridEntry.ShaderBinding`) is not saved until something names it, so `VariableGridEntry.ExposeVariable` first adds a marked `SetsValue = false` placeholder (`ShaderParameterVariableBinding.AddNamedPlaceholder`) because `ExposeVariableService` and `ObjectFinder.GetRootVariable` only find saved entries. It removes the placeholder again if the name prompt is cancelled. The generated exposed property is write-only and goes through `SetProperty` (`CodeGenerator`, `isShaderParameter`), since the runtime has no property of that name.

---

## Category Copy/Paste (whole-group values)

Right-clicking a category header offers Copy Values / Paste Values (#4455). The gather/apply logic is headless: `VariableCategoryCopyPasteService` in `Tools/Gum.Presentation/.../VariableGrid/`, fed by `IVariableCategoryRow` rows that `VariableCategoryRowAdapter` wraps around the grid's `InstanceMember`s (both headless in `Tools/Gum.Presentation/.../VariableGrid/`). Paste only applies to the category the values were copied from, records as one undo (single `RequestLock` across all writes), and skips rather than fails: absent variables, read-only/reference-assigned rows, type mismatches (numeric mismatches convert), and state names the target doesn't declare.

Category-header menus are `MemberCategory.ContextMenuItems` (`MemberCategoryContextMenuItem` is its own `ICommand`), rendered by the header template in `Frb.Styles.Defaults.xaml`. Landmines:

- **`DataUiGridModel.BuildMultipleCategoryLists` copies only `Name` and `HeaderColor`** onto the fresh `MemberCategory` objects it creates for multi-select — any other category-level state (`ContextMenuItems`, `HideHeader`, `Width`) is silently dropped. `PropertyGridManager.RefreshCategoryContextMenus` re-populates after every refresh (guarded to only fill empty categories) for exactly this reason.
- **A `ContextMenu` on a shared template reaches every grid.** The header template serves all `DataUiGrid`s (Code tab, project properties, behaviors), and even a visually-collapsed empty menu still opens and takes mouse capture, eating the next click. Suppress with `ContextMenuService.IsEnabled=False` (via DataTrigger on item count), not `Visibility`.
- **`Type.IsInstanceOfType` is always false against `Nullable<T>`** for a boxed value — variables declared `int?`/`float?` (`MaxLettersToShow`, `MinWidth`, ...) need `Nullable.GetUnderlyingType` before any reflection type gate.
- **A state name is just a string** — any automated write to a state row (`State`, `<Category>State`) must validate against the row's `CustomOptions`/available states or it saves a dangling state name that renders as a blank combo.
- **Write units before values.** Setting `XUnits`/`WidthUnits`/... can convert the target's current `X`/`Width` ("convert variables on unit type change"), so a value written before its unit gets converted away.
- **`MultiSelectInstanceMember.Value` returns null when the wrapped instances disagree** (indeterminate) — indistinguishable from "unset" by value alone; check `IsIndeterminate` before treating null as absent.
- Right-clicking inside a value text field can pop an empty-looking white box (#4457): the native text-editing menu, unthemed — disabled Cut/Copy/Paste entries render invisibly faint, so with no selection and an empty clipboard the menu looks blank. Pre-existing on main; don't chase it as a regression of grid work.

---

## Refresh Trigger Flow

```
Selection changed
  → VariableGridPluginBase.Handle*Selected()
  → PropertyGridManager.RefreshEntireGrid(force: true)
  → RefreshDataGrid(...)
     ├─ Target changed?
     │   yes → ElementSaveDisplayer.GetCategories()
     │          → DataUiGrid.SetCategories()     ← preserves IsExpanded by name
     └─ Target same?
             → DataUiGrid.Refresh()              ← only updates member values
```

A change to categories or states (add, rename, delete, move, reorder) reaches the tab through its plugin event, which `VariableGridPluginBase.HandleStatesChanged` turns into one forced refresh. Raise the event once the data is final (references renamed, converters fixed), and don't add a `RefreshVariables` call beside it.

### Double-Refresh Guard (Instance Selection)

When an instance is selected, two events fire in sequence: the default state is force-selected first (via `PerformAfterSelectInstanceLogic`), then the instance-selected event fires. Without a guard, the grid rebuilds twice.

```
Selection changed (instance)
  → HandleStateSelected()       (state force-selected first)
  → RefreshEntireGrid(force: true) + the selection coordinator notes the SelectedInstances list
  → HandleInstanceSelected()    (fires second)
  → ShouldRefreshOnInstanceSelected is false → skip redundant refresh
```

`VariableGridSelectionCoordinator` (`Tools/Gum.Presentation/Plugins/InternalPlugins/VariableGrid/`, headless and unit-tested) owns that state; `HandleElementSelected` and `HandleTreeNodeSelected` reset it so it does not suppress legitimate refreshes during unrelated selections.

Variable set by UI:
```
InstanceMember.AfterSetByUi
  → StateReferencingInstanceMember.NotifyVariableLogic()
  → PropertyGridManager.RefreshEntireGrid(force: false)
  → DataUiGrid.Refresh()   (no structural rebuild needed)
```

### Reactions to an exposed name (`SetVariableLogic`)

On an instance, `ReactToChangedMember` gets the exposed name. Decide by `VariableBehindName.RootName`, never by comparing the name itself, and store a value that follows from the edit under `GetStorableName` (null: not exposed, so there is nowhere to store it). `GetReadableName` and `GetVisual` read the inner instance's value and its laid-out visual. A state picked through a second exposed variable can set the value too, and the save-data lookup misses it, so read the visual when the instance stores none. A Parent goes through `ParentRule` (shared with `gumcli edit` and `check`), because its value names an instance inside the component. Picking `<NONE>` stores an empty Parent when something below gives one (`ReactIfNoneWasPicked`); a null Parent sets nothing. What another variable of an inner instance ends up with (exposed values and category states at any level) is read with `InnerInstanceValueReader`, not from the component's default state. A drop-down whose choices depend on the element implements `IPerRowTypeConverter`: `ForRow` gets the instance that has the variable and the component it is in, resolved by `VariableBehindName.ForRow`, so never read the selection for them. `VariableBehindName` is in `Tools/Gum.ProjectServices/Editing/`. Row visibility (`ExclusionsLogic`) resolves names the same way: every rule reads its deciding variable through the local `GetValue`.

### Post-set Selective Refresh (`SetVariableLogic`)

After a variable is set, `SetVariableLogic.RefreshInResponseToVariableChange` decides whether the grid needs a structural rebuild, a value-only refresh, or nothing. By default *nothing happens* — most variable edits only need the value-only refresh that already ran upstream. The decision rule is:

1. **Hardcoded name in `VariablesRequiringRefresh` dictionary** (e.g. `Parent`, `BaseType`, `Font`, `TextureAddress`) — these change which other variables exist on the grid, so they trigger a `FullGridRefresh` (rebuild + tree view) or `FullGridValueRefresh` per the dictionary entry.
2. **State variable on the element or an instance** (detected dynamically via `SetVariableLogic.IsStateVariable` → `VariableSave.IsState`) — assigning a categorized state doesn't add/remove variables, but it does change which rows are reference-driven, their `IsDefault` status, and their subtext. Those are computed at category-build time, so a value-only refresh isn't enough → `RefreshVariables(force: true)`.

State variables can't be in the hardcoded dictionary because their names are dynamic (`<CategoryName>State`). Use `IsStateVariable(unqualifiedMember, parentElement, instance)` rather than string-matching.

The trailing-else branch of the dictionary-handling block (`RefreshVariables(force: true)`) is the "rebuild grid, don't touch the tree" path. It's not named in the `VariableRefreshType` enum — it's the fallthrough behavior. Watch for it when reading the code.

---

## Common Patterns

### Making a category collapsed by default

Set `IsExpanded = false` on the `MemberCategory` before passing to `SetCategories`. The first time the category appears it uses the incoming value; subsequent appearances restore the user's last state.

### Forcing a full grid rebuild

Call `PropertyGridManager.RefreshEntireGrid(force: true)`. The `force` flag bypasses the same-target optimization and always recreates categories.

### Writing a variable's `DetailText` (the grid help blurb)

A `VariableSave.DetailText` renders as the help text under that variable in the Variables tab. It is **end-user authoring help shown inside the running tool**, so write it from the tool user's perspective and keep it to what they're choosing right now. Three recurring mistakes when adding a standard variable in `StandardElementsManager`:

- **Keep it to one short line that states the effect.** No "When true", no restating the variable's name, no examples or explanation the docs page covers. A needed warning (such as "Overrides Source File.") stays; everything else goes.
- **Don't restate a visibility condition the exclusion logic already enforces.** If the variable is hidden unless some other variable is set (via `ExclusionsPlugin`), the user only ever sees it when that condition holds — "only used when X is checked" is redundant noise.
- **Don't leak runtime/integration/implementation details the tool user neither sees nor controls** — e.g. "requires a consumer-registered resolver," codegen specifics, or platform backends. Those belong in code-side XML docs or the runtime skill, not in tool UI help. (`SourceShaderFile` originally carried both mistakes because the text was lifted from the runtime/issue framing.)

### Version gate

`ElementSaveDisplayer` hides a standard variable when the project `Version` is older than the variable's `MinimumGumxVersion` tag in `StandardElementsManager`, for every standard element type (`ShapeVariableVersionGate`, which also keeps a legacy name map and keeps `Stroke*`/`Blend` visible). Tagging a new standard variable is all it takes; there is no grid-side list.

### Shader parameter rows

`PropertyGridManager.AdjustShaderParameters` replaces the `ShaderParameters` text row with one row per parameter the compiled shader declares. A single valued parameter gets a normal `VariableGridEntry` over the real saved variable `Instance.<shader file stem>_<Parameter>` (`ShaderVariableNaming`): `VariableGridEntry.ShaderBinding` (a `ShaderParameterVariableBinding`) types and marks the first write, shows the compiled default while nothing is saved (an untouched row saves nothing), and treats a value still in the legacy text as set until the row is edited (that parameter then leaves the text) or made default. `GridName` keeps the member named by the plain parameter name. Every parameter row takes its read-only state and `Lock` from the text row, so Make Default follows the same rule. A float vector is ONE composite row (`ShaderVectorRow.Create`, a `CompositeInstanceMember` named `Tint`, displayer key `GumDisplayers.ShaderVector`) over its component members (`ChannelMembers`, `Tint X` by `GridName`, labeled `X` by `DisplayName`), each over its own variable `Instance.<stem>_Tint__X` with a component binding. The Avalonia `ShaderVectorDisplay` hosts one compact `TextBoxDisplay` per component (letter left of the field, like Width/Height; the fields wrap to a second line when the label column cannot shrink further) and gives every field the row's menu. The composite is not built by `CompositeMemberLogic`, so no channel-name grouping applies. Writing one component saves all of them as one undo step (`PinComponents`: siblings take their current value, else the legacy text, else the compiled default; in a category state they go into that state). The row's Make Default (`ShaderVectorRow`, one undo lock) clears the whole parameter through a component's reset (`ResetOtherComponents` removes the other components, `RemoveLegacyValue` the legacy text), and the row is default only while no component is saved or in the legacy text. A file with only some components saved still loads (the row shows as set) and the first edit saves the rest. The row has no Expose item yet: whole-vector expose (N exposures, one prompt, one grouped `VectorN` property in codegen) is the rest of #7519, and the per-component expose code in `VariableGridEntry.ExposeVariable` is reachable only from tests until it replaces that path. A multi-selection has no shader rows. These rows are added after `CompositeMemberLogic` runs, so a composite never groups them. Parameters with no shader file, an unsupported name, or a non-float vector stay on `ShaderParameterRows` over the text.
