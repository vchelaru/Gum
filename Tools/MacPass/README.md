# MacPass: replayable checks of the packaged macOS app

The headless end-to-end suite (`Tests/Gum.Avalonia.Tests/EndToEnd/`) covers every inventory item's
logic on all three OSes. It cannot see what only a real Mac shows: the native menu bar, Cmd mappings,
native open and save panels, real drag and drop, window persistence, quitting. `macpass.py` covers
those by launching the packaged `Gum.app`, driving it with real input, and checking outcomes without
looking at pixels. A green run costs a reader nothing; a screenshot is taken only for a failure.

```bash
Tools/MacPass/build-app.sh                  # once per change under test, 1 to 10 minutes
python3 Tools/MacPass/macpass.py            # all scenarios, about 5 minutes
python3 Tools/MacPass/macpass.py hotkeys    # scenarios whose name contains a word
python3 Tools/MacPass/macpass.py --list
```

Read `publish/macpass/report.txt`. `FAIL` lines carry the failed checks and the path of a screenshot of
the window; `KNOWN` is a scenario that reproduces an open issue (it does not fail the run); `FIXED?`
means a known bug no longer reproduces, so remove its `known_bug` argument.

## Prerequisites

- Accessibility permission for the app that runs the script (System Settings > Privacy & Security >
  Accessibility), for the synthetic input and the menu bar queries. Screen Recording permission for
  the failure screenshots.
- Xcode command line tools (`swiftc` builds `gumdrv.swift` into `~/Library/Caches/gum-macpass`).
- Nobody using the machine: the scripts move the real mouse and keyboard. It cannot run in CI, where
  a macOS runner has no Accessibility permission.

## What a scenario checks, cheapest first

1. **Disk.** Gum writes every edit to the project folder, so a new, renamed or deleted `.gucx`, an
   exported PNG, or an instance count in the element XML proves the gesture worked.
2. **The menu bar.** macOS exposes it fully through Accessibility: `Ctx.menu_items()` lists every item's
   path, enabled state and key equivalent, and `Gum.menu(...)` presses an item by its title path, with
   no coordinates.
3. **Window titles and frames** (`Gum.title()`, `Gum.windows()`).
4. **The clipboard** (`pbpaste`).

Window content (tabs, buttons, tree rows) is in the Accessibility tree. A Variables tab row is nested more than
40 levels deep, so dump it with `gumdrv tree <pid> 100` (the `window-content-in-ax-tree` scenario pins this). Scenarios still click points
relative to the main window in the default 1280x720 layout (`TREE_ROW_SELECTED`, `CHIP_CIRCLE`,
`CANVAS_DROP`). A moved control means updating one constant.

Prefer finding a control through the tree to a window-relative constant: `Gum.click_title(role, title)` clicks the
centre of the first match (tabs are `AXRadioButton`, buttons `AXButton`; tree rows and labels are `AXStaticText`
matched by value). The canvas is one `AXImage` (`Gum.canvas()`), so what is drawn in it is found by colour:
`Gum.find_color(rgb)` returns the bounding box of an element's rendered colour in screen points. Camera zoom
is never saved, so read it from the toolbar (`Gum.zoom()`), and `Gum.scale()` is the Retina factor (a point of
mouse travel is that many canvas pixels, divided by the zoom, in world units).

## Gotchas

- The canvas image's frame is not where the selection is drawn (rulers and margins), and Focus on
  Selection centres the element in the visible area, not in that frame. Locate edges with `find_color`.
  Selection handles sit just outside the element's edge (about 6 points), and at the zoom Focus on
  Selection picks the corner handles touch the view's edge; use a bottom-middle handle. Zooming out does
  not keep the element centred, so a corner point computed afterwards lands on something else.
- Camera hotkeys (Cmd+=, Cmd+-, arrows) need canvas focus; click the selected element's body for it.
  With tree focus the same keys change the app's font size. `View > Focus on Selection` works from any focus.
- Under load a native path sheet can swallow a Return; press Return until the expected file exists.

- `--select Element` selects after load but leaves keyboard focus nowhere, so hotkeys do nothing until `Gum.focus_tree()` (Cmd+F, Escape). Clicking the tree instead can clear the selection.
- A native panel's path field takes a typed path, then needs one Return to apply it and another to
  press Open or Save. Open panels: Cmd+Shift+G first.
- The drag in `gumdrv` is deliberately slow with a small wiggle. A fast one never starts the
  platform's drag session.
- Modifier keys must be real key events. A key event that only carries a Command flag leaves the
  system's modifier state stuck, every later mouse event then reports Command, and a Command drag is a
  move that the canvas's copy-only drop target rejects (the drag looks fine and the drop is cancelled,
  which read as a flaky drag for hours). `gumdrv key ... cmd` presses and releases the modifier;
  `gumdrv flags` shows the state and `gumdrv clearflags` releases everything. Three guards keep it from
  coming back: `macpass.py` clears modifiers before each scenario and fails if one is still held
  (a key physically down), fails any scenario that leaves one down, and the `driver-releases-modifiers`
  scenario pins the driver itself (it fails with the old flags-only key events). A failed drag also
  reports the modifiers held. `gumdrv listen N` prints the mouse
  events the session sees, with the process that posted each.
- Type with `gumdrv type` (real key codes); the unicode fallback is dropped by some focused text boxes.
- One launch per scenario, on a fresh copy of the sample project and a fresh `--user-data` folder, so
  the run never touches `Samples/` or the real settings. The settings start with crash reports answered "don't send";
  without that, Gum's first launch waits on the question and no project loads. Use `Ctx.launch()` again in a scenario to
  test what persists across a restart.
- A scenario for a bug that is not fixed yet passes `known_bug=<issue>` to `@scenario`.

## Adding a scenario

Write the check as an outcome table first (gesture, state, expected result), pick the cheapest
oracle above, and keep one launch to one behavior. Anything that is the same on every OS belongs in the
headless harness (`Tests/Gum.Avalonia.Tests/Harness/README.md`), not here.
