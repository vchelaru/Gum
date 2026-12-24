---
name: gum-tool-animations
description: How the Gum tool authors state-based animations — StateAnimationPlugin, Animations tab, .ganx sidecars. Triggers: Animations tab, StateAnimationPlugin, ElementAnimationsSave, AnimationSave, AnimatedStateSave, .ganx, named events.
---

# Gum Tool Animations

State-based animation authoring in the **editor**: timeline animations that interpolate
between named **States** over time. NOT the same as runtime AnimationChains (see Landmines).

## Where it lives
- Split like the editor tab (phase 80 of the Avalonia migration): the neutral
  `Tool/StateAnimationPlugin.Core` (net10.0) holds `StateAnimationPluginBase` (all event wiring,
  menu, tab, undo, delete option), the load/save and settings managers, the shared list hotkeys
  (`AnimationTabKeyHandler`), and the timeline math (`Timeline/TimelineLayout`,
  `InterpolationCurve`). Each head derives the exported plugin: WPF `MainStateAnimationPlugin`
  (`Gum/StateAnimationPlugin/`, views `Views/MainWindow.xaml`, `Timeline.xaml`, `StateView.xaml`)
  and Avalonia `AvaloniaStateAnimationPlugin` (`Tool/Gum.Avalonia/Plugins/StateAnimation/`, whose
  `TimelineView` draws natively in `Render`). A behavior change to the tab belongs in the core, not
  in either view. Tab is hidden until View ▸ View Animations.
- VMs (in Gum.Presentation): `ElementAnimationsViewModel` → `AnimationViewModel` →
  `AnimatedKeyframeViewModel`; the business logic is `AnimationTabController`.
- Rules the tab shares with `gumcli edit` live in `Gum.ProjectServices/Editing/` (`AnimationNameRules`, `AnimationKeyframeOrder`, `AnimationTopLevelNames`, `ElementAnimationFiles`); change them there, not in the VMs.
- A changed `.ganx` replaces the tab's `ElementAnimationsViewModel`, also while one of its dialogs is open. Code that
  shows a dialog applies the result to `Shown` (the view model now in the tab), never to itself.

## Data model & serialization
- Persisted as a **per-element `.ganx` sidecar**: `<ElementName>Animations.ganx` next to
  the element's `.gucx/.gusx` (path: `Managers/AnimationFilePathService.cs`). NOT embedded
  in the element file or `.gumx`. Load/save: `Managers/AnimationCollectionViewModelManager.cs`.
- Save classes live in `GumDataTypes/SaveClasses/*`, namespace `Gum.StateAnimation.SaveClasses`.
  `ElementAnimationsSave` → `List<AnimationSave>`; each `AnimationSave` holds **three parallel
  keyframe lists**: state keyframes, sub-animation refs, named events.
- A state keyframe binds to a state **by name string**, `"Category/State"` convention
  (uncategorized = no slash). Resolution: `AnimationViewModel.GetStateFromCategorizedName`.
- Keyframes are **cumulative** — each combines with prior ones; preview rebuilds via
  `RefreshCumulativeStates`.

## Adding a state keyframe
The keyframe **+** menu and the keyframe list's right-click **Add Keyframe** share one State cascade
(`ElementAnimationsViewModel.CreateStateKeyframeMenuItem`: uncategorized states, then a submenu per
category), which reaches `AnimationTabController.AddStateKeyframe(stateName)`. `AddStateKeyframeDialog`
is opened only by the frozen WPF head's button; its Avalonia view stays registered because
`DialogViewRegistryTests` and `DialogWindowScenarioTests` require a view for every dialog view model.

## Keyframe detail panel and playback tracks
`AnimationRuntime` builds one track per category from state names containing `/`; a keyframe eases
toward the next keyframe in its own track using its own `InterpolationType`/`Easing`, and
uncategorized state keyframes are in no track, so playback ignores them. The Avalonia
`KeyframeDetailView` mirrors this: `AnimatedKeyframeViewModel.TransitionTarget` (set by
`AnimationViewModel.RefreshTransitionTargets`) drives the **Transition to** row, and the Easing
row (type picker plus In/Out/In-Out toggle) shows only when there is a target. The State picker
lists `StatePickerRow.Build(AvailableStates)` and is not editable, so tests that need a missing
state set `StateName` directly.

## Named events
The keyframe **+** menu's "Named Event" authors a `NamedEventSave` (name + time) in the `.ganx`. Gum's runtime raises
`AnimationController.NamedEventOccurred` when playback crosses an event's time, once per loop for
looping animations, including the events of its sub-animations, with `Time` on the played animation's timeline
(`RaiseNamedEvents` in `GumCommon/Runtime/AnimationController.cs`). FlatRedBall
consumes them too. User docs: the Named Events section of `docs/code/animationruntime.md`.

## Runtime relationship (do NOT conflate)
- **State animations (this skill)** — `.ganx`, interpolate between states. Runtime driver:
  `GumCommon/Runtime/AnimationController.cs` + `AnimationRuntime.cs` (undocumented elsewhere).
  Runtime loading is `GumCommon/HostServices/GumAnimationLoader.cs`: a v11+ project's listed
  `AnimationFiles` load during every host's project load (`LoadProjectReferencedAnimations`);
  `GumService.LoadAnimations` only enumerates for older projects and is a no-op on v11+.
- **Inheritance differs between tool and runtime.** At runtime a derived element's visual gets its base chain's
  animations too, its own first and winning a name clash (`AssignAnimationsFromProject` in
  `GumRuntime/ElementSaveExtensions.GumRuntime.cs`), and keyframe states resolve through base categories
  (`AnimationRuntime.GetStateFromCategorizedName`). The tool's Animations tab shows only the element's own `.ganx`
  and own categories.
- **AnimationChains** — `.achx`, sprite-sheet flipbook on Sprite/NineSlice; see
  [[gum-runtime-animation-chains]]. **Different concept, different file, different runtime.**

## The editor canvas redraws every frame
The canvas runs a continuous frame loop: a `DispatcherTimer` in
`Tool/Gum.Avalonia/Canvas/AvaloniaGraphicsDeviceControl.cs` calls `WireframeCanvasCore.Activity`,
which ticks `TimeManager` and `SpriteManager` each frame. Anything time-driven (.achx playback,
state animation preview, an animated text effect) animates in the editor with no new redraw support.

## Landmines
- **"Keyframe" is a union of 3 things.** `AnimatedKeyframeViewModel` is a state keyframe OR
  sub-animation ref OR named event, discriminated by which string is non-empty (StateName →
  state, else AnimationName → sub-anim, else event). No type enum; fans out into 3 lists on save.
- **Misleading names on `AnimationSave`.** `States` = state *keyframes* (not element states);
  `Animations` = sub-animation *keyframes* (not child animations).
- **Interpolation types come from a NuGet package, not Gum.** `InterpolationType`/`Easing`
  (state keyframes only) are `FlatRedBall.Glue.StateInterpolation` types from the standalone
  **`FlatRedBall.InterpolationCore`** package — an easing/tweening library under the FlatRedBall
  brand, NOT the FRB engine. The animation data model serializes these into `.ganx`.
- **Sidecar must follow the element.** Element rename/duplicate/delete must move the `.ganx`;
  wired via RenameManager/DuplicateService/ElementDeleteService in `AssignEvents`. A rename, move, undo or
  redo onto a sidecar that already exists is refused up front by `ElementAnimationFiles.WhyCannotRename`.
- **One user action, one undo step.** Hold `IUndoManager.RequestLock()` (ctor-injected into
  `ElementAnimationsViewModel`) around any action that changes the keyframe/animation lists more
  than once; the plugin's per-change undo flush then records once when the lock is released. Declare
  the lock before `CoalesceSaves()` (the private scope that makes a gesture report `AnyChange`, and
  so save the .ganx, once) so it is released after the final save. `AddKeyframe` inserts in time
  order so a list is never reported mid-sort.
- **A keyframe that plays an animation of its own element shares that animation's view model.**
  `ElementAnimationsViewModel.LinkPlayedAnimations` runs after every change to the lists and sets
  `SubAnimationViewModel` to the entry in `Animations`; an edit then marks each animation that plays the
  edited one stale, once. Link a keyframe before adding it: one that would play its own owner recurses
  forever. Removed keyframes and animations must be unhooked (`HookKeyframes`, `HookAnimations`), or an
  edit still reaches the tab through them. An instance's animation is a copy loaded from the other element's `.ganx`; the tab reloads when
  that file changes on disk.
- **A preview leaves no state to edit.** While the tab shows a time, `CustomCurrentStateSave` holds the default with
  keyframes merged in and `ISelectedState.SelectedStateSave` is null, so a writer finds nothing to write to, as with no
  state selected. Code that draws the canvas reads `ShownStateSave` (the preview, else the selected state). Writes that
  still reach the preview are refused in `SetVariableLogic.ReactToPropertyValueChanged`, and canvas drops in
  `DragDropManager`. Never read the preview to write a real state: it is thrown away when the preview ends. A test
  that mocks `ISelectedState` for `WireframeObjectManager` sets up `ShownStateSave`, not only `SelectedStateSave`.
- **Save is whitelist-filtered.** `HandleDataChange` only re-saves on specific property
  changes; a new persisted keyframe field won't save unless added there.

## Dogfooding the Avalonia tab headlessly
Full guide: `Tests/Gum.Avalonia.Tests/Animations/README.md`.
`Tests/Gum.Avalonia.Tests/Animations/AnimationEditorHarness.cs` hosts the real Animations tab (a
plugin instance of its own on the head's real service graph, over a temp project) in a headless
window and drives it with pointer and key input, so nothing reaches the desktop. Dialogs are
answered by `ScriptedDialogService` (`AnswerNext<T>`, `AnswerNextMessage`, `AnswerNextUserString`);
an unanswered dialog throws instead of hanging. Read results from `ViewModel`, the controls
(`AnimationList`, `KeyframeList`, `Timeline`, `Detail`, `DetailCombos`, `Scrubber`) and the saved
sidecar (`ReadSavedAnimations`). `KeyframeMarkerCenter` gives a marker's point on the timeline for a
click or hover; `SaveFrame` writes a PNG of the window (folder from `GUM_HEADLESS_FRAMES`, else
`%TEMP%\GumAnimationEditor\frames`) to look at, and `AnyPixelNear` reads the rendered pixels
(match thin antialiased lines by hue, not exact color). Scenarios live beside it, one file per
area (editor, list, reload, timeline, instance sub-animations, element lifecycle, playback,
keyframe editing, errors, tab lifecycle, JSON projects, detail column, external changes); add a
new gesture there first, then fix what it finds. `ThrowIfPluginFailed` surfaces a crash the
plugin manager would otherwise swallow by disabling the plugin. The plugin must be in
`PluginManager.PluginContainers` as well as `Plugins`, or no tool event reaches it; the harness
stands in for the head's own plugin instance while it runs, so events are not handled twice.

## Docs
- Tab reference: `docs/gum-tool/animations/README.md`.
- Tutorials: `docs/gum-tool/tutorials-and-examples/animation-tutorials/`.
- Runtime playback and named events: `docs/code/animationruntime.md`.
