# Shared pieces for headless tab harnesses

Each tab harness (Animations, Variables grid, and later the tree view and canvas selection) hosts
one tool view in a headless window and drives it with real input. These are the parts that do not
depend on the tab.

| File | Role |
|---|---|
| `HeadlessWindowDriver.cs` | The window: clicks, right-click menus, drags, keys, typing, pixel reads, `SaveFrame`. Fails fast when the window hit-tests nothing (see `Animations/README.md`, "Gotchas"). `RightClick` returns with the menu open: it repeats a right-click that raised no context request on the control (the press landed elsewhere) and waits up to 5 s, by the real clock, for a menu a request claimed; a control with no menu returns at once. A helper that reads UI state after a gesture whose result can arrive later waits on that condition the same way, never a fixed sleep. |
| `HeadlessDragLoop.cs` | Stands in for the platform's drag loop in any headless window: `Begin` presses a control and moves past the threshold so the control starts its own drag, `Over`/`Drop`/`Leave` deliver the drag events, `End` finishes it. `ProjectTreeHarness` and `StatesTabHarness` drag through it. |
| `ToolProjectFixture.cs` | A new project in a temp folder (`.gumx` or `.gumj`, optionally with a shared per-user folder), built through the tool's own commands (`AddComponent`, `AddInstance`, `AddCategory`, `AddState`), with every dialog answered by `Dialogs`. The editor tab and Texture Coordinates plugins sit out meanwhile: they need canvases the headless run never builds. Dispose waits for error checks still reading the folder, then deletes it. It restores the tool, including the plugin set, so a harness that swaps plugins in need not put them back itself. |
| `ScriptedDialogService.cs` | Answers dialogs from a queue, file pickers included (`AnswerNextOpenFile`, `AnswerNextSaveFile`); an unanswered dialog fails the test instead of hanging. One raised while the harness closes is canceled, and `UnansweredDialogGuardAttribute` fails the test for it. |
| `DialogWindowDriver.cs` | A dialog in the head's own `DialogWindow` and registered view, driven with clicks, typing, keys and the copy gesture. `ScriptedDialogService.AnswerNextInWindow<T>` and `AnswerNextMessageInWindow` answer the next dialog through one, so the view's bindings are tested too. |
| `NewProjectDialogDriver.cs` | The New Project dialog's own controls in its `DialogWindowDriver`: type the name and location, tick check boxes by label, pick drop-down entries with the arrow keys, Browse, the Folders rows, the Command line text, OK (waits for the close) and Cancel. `ScriptedDialogService.AnswerNextFolder` answers the Browse picker; `SwitchableNewProjectService.Restore` stands in for `dotnet restore`. Press OK through it, not with `AffirmativeCommand.Execute`: OK is off while a check of the old name is still shown, and the press is lost. `ToolProjectFixture.TakeDefaultNewProjectName` opens the dialog in that state. |
| `HeadDialogScript.cs` | Routes dialogs to the head's real `AvaloniaDialogService` for its lifetime, so they open as owned windows with nested modal loops. `When(depth, interact)` drives the dialog open at that nesting depth (2 is a prompt the first dialog raises); `AssertFinished` fails on a step that never ran. |
| `RecordingFilePickers.cs` | An `IFilePickers` for an `AvaloniaDialogService` built in a test: records which window each picker opens over and what it was asked to show; `Throw` makes every picker fail. |
| `SwitchableDialogService.cs` | The test container's `IDialogService`. `ToolProjectFixture` points it at its scripted dialogs, so services built once for the whole run (grid manager, delete service) open scripted dialogs too. |
| `RecordingClipboardService.cs` | The test container's `IClipboardService`. The headless app has no main window to copy to, so it also keeps the last text copied (`LastText`). |
| `RecordingFileSystemRevealService.cs` | The test container's `IFileSystemRevealService`. View in explorer, Open Settings Folder and the Help links are recorded (`Requests`) instead of starting a file manager or browser. |

## PR screenshots

A tool UI change gets before/after PNGs from screenshot tests, shown to the reviewer in chat, not in the PR body. `PrScreenshot.cs` shows a dialog view
model in the head's `DialogWindow` (`ShowDialog`) or any control in a plain window (`Show`), with an
optional light or dark theme; the returned `ScreenshotWindow` pumps frames, finds and clicks
controls, hovers one for its tooltip (`HoverForToolTip`, a real-time wait), and saves a PNG.
`PrScreenshot.SaveWindow` captures a window another harness owns, such as `CanvasHarness.Input.Window`. That captures the whole window, so a harness window much larger than the control (the variable grid's is tall and narrow) gives a PNG that is mostly empty space; size the window to the control, or use `Show(control, width, height)`, and look at the image before attaching it.
`ManagePluginsScreenshotTests` is the example:

```csharp
[Trait("Category", PrScreenshot.Category)]
public class ManagePluginsScreenshotTests
{
    [SkippableFact]
    public void ManagePlugins() => PrScreenshot.Run(() =>
    {
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Dark);
        window.Save("manage-plugins-dark");
    });
}
```

Render the real window, or the real panel inside the real theme resources and background, never a bare control in an isolated window: the colors then differ from the tool (a harness window has no panel surface) and look like a regression. `Screenshots/StandardsPaletteScreenshotTests.cs` shows the pattern: empty the harness window, show the real `MainWindow` with its canvas hidden, and loop over both themes in one test.

The main window is one per process, and each tab view has one instance that harnesses host elsewhere. `PrScreenshot.Run` calls
`SharedMainWindow.Release` before and after a capture: the hidden window holds no tabs, takes them back when the test shows it, and
starts with its own size, theme, column widths and front tabs. Call `window.Show()` after the harness gave its view up
(`Input.Window.Content = null`), and leave the window as it is at the end. So all screenshot classes can run in one process, in any order.

Take every screenshot at 100%, zoomed in and zoomed out. The tool zooms by changing the base font size (default 12), so anything sized in fixed pixels (an icon, a margin) does not follow the text and an alignment that is right at 100% can break at 9 or 24. Call `PrScreenshot.SaveWindowAtZoomLevels(window, name)` instead of `SaveWindow`: it saves `name-zoom-9.png`, `-12`, `-16` and `-24` (`PrScreenshot.ZoomLevels`) and restores the zoom; `ReferenceSubtextScreenshotTests` is the example. Look at the smallest and largest. The `--exit-after --screenshot` launch shows only the user's current zoom.

`PrScreenshot.Run` skips the test unless `GUM_SCREENSHOT_DIR` names an output folder, so CI and
`Tools/verify.ps1` report it as skipped. A save fails when the window shows the user's profile
folder, user name in a path, temp folder or checkout; feed the view made-up paths (`MadeUpUserDataFolder` for
the settings folder, `SettingsWithMadeUpPluginFolder` for the Plugins page).

**Take the "before" first.** Write the screenshot test before the first source edit, run it with
`GUM_SCREENSHOT_DIR` pointing at a scratch folder, and keep those PNGs as the "before". After the
change, run the same test into a second folder for the "after". Nothing has to compile against
`main`, so the test may use any API in the branch. A brand-new UI has no "before".

If the source was already edited when you remembered the "before", render both sides with:

```
pwsh Tools/pr-screenshots.ps1 -Pr <num> -Filter ManagePluginsScreenshotTests
```

It renders the tests here (after) and in a reused sibling worktree at `origin/main` (before, `-Base`
to change, `-NoBefore` for new UI), copying the screenshot tests into it, so they must compile
against the base. It leaves the PNGs in `%TEMP%\gum-pr-screenshots\pr-<num>\{before,after}` and
changes nothing on GitHub; send them to the user in chat. `-Publish` uploads them to the
`pr-screenshots` branch and writes a table into the PR body, which is not how screenshots are shared
here.

## App-wide window wiring

A test window does not get the main window's app-wide hotkeys (Ctrl+Z, Ctrl+Plus) or its UI font
size on its own. Give it the main window's own wiring: `AppWideWindowInput.RouteHotkeys` and
`AppWideWindowInput.FollowBaseFontSize` (dispose the latter). `UiFontSizeEndToEndTests` shows both.

The harnesses built on these: `../Animations/AnimationEditorHarness.cs` (hosts its own plugin
instance), `../VariableGrid/VariableGridHarness.cs` (hosts the head's singleton tab) and
`../TextureCoordinates/TextureCoordinateTabHarness.cs` (the head's Texture Coordinates tab on a
graphics device, beside `CanvasHarness`, so selecting in the tree gives it the real visual).

## Plugins between tests

`PluginManager` disables a plugin that throws for the rest of the process. `../PluginFailureGuardAttribute.cs`
runs around every test in the assembly: it fails the test that disabled a guarded plugin, then
re-enables every plugin the test disabled (`PluginContainer.RestoreEnabled`, which keeps its
started state) and restores `PluginManager.Plugins` if the test left it changed. Each test starts with
the same plugins enabled, whatever ran before it.

## State that outlives a test

Head singletons (tabs, menus, the tree panel) live for the whole test process. A harness that wraps
them restores what a test can change when it is disposed (`ProjectTreeHarness` restores tab
visibility), rather than each test cleaning up in its own `finally`. The Avalonia application
itself is shared too (one per assembly), so a window, theme variant or focus a test changes stays
changed for the next test unless its harness puts it back. When an end-to-end test passes alone
but fails in a full run, it is usually state an earlier test left behind.

`HeldInputGuardAttribute` starts every test with no modifier key held, and the tool itself lets go of
modifiers and keys when a harness window closes. `Press(key, ..., RawInputModifiers.Alt)` still leaves
Alt held for the rest of the same test, until the next key or pointer event.

The canvases are singletons too. A test that shows a main window without needing them calls
`HiddenCanvases.HideUntilDetached(window)`; never set `IsVisible = false` on one, which kills it for every
later canvas test in the process. `CanvasHarness` checks its canvas before each scenario and fails with the
reason and its state (hidden, detached, covered, no frame, one solid color, device status). Test classes run in a random order per run;
`dotnet test ... --filter "<two classes>" -- xUnit.Seed=1` repeats one order.

## Hosting a singleton tab's view

A tab whose view the head builds once (the Variables tab, the Project tree) outlives the test.
`HeadlessWindowDriver` takes it out of whatever still holds it (the tab of a main window an earlier
test showed and closed) before hosting it, and detaches it again on dispose, so the next window can
host it. The shared application keeps each control's template across windows.

Create every harness with `using`, and close a window a test shows itself in a `finally`. A window
left open keeps its view parented, and a main window a later test shows then fails to put that view
in its tab. `LeakedWindowGuardAttribute` fails the test that leaves any window it opened still open,
then detaches its content and closes it.

## End-to-end suite (`../EndToEnd/`)

The regression pass from #5141: scenarios that drive whole tool features with real input, tagged
with the IDs of `Direction/avalonia-migration/functionality-inventory.md`
(`[Trait("Feature", "TREE-043")]`) and `[Trait("Category", "EndToEnd")]`, so the nightly run
(`.github/workflows/e2e-nightly.yaml`) can select them. Per-PR CI runs them too (ADR-0019).

```
dotnet test Tests/Gum.Avalonia.Tests --filter "Category=EndToEnd"
```

| File | Role |
|---|---|
| `ProjectTreeHarness.cs` | The head's own Project tab in a window with the main window's app-wide hotkeys, over a new project saved to disk. Row clicks, the tree's right-click menu (`PickMenu("Add object to Button", "Sprite")`), keys, Ctrl+Z and Ctrl+Y. A gesture that crashed fails at once. Its `Grid` is the Variables tab over the same project, in a second window (`../VariableGrid/VariableGridHarness.cs`). |
| `StatesTabHarness.cs` | The head's States tab in its own window over the same project (`tree.States`): row clicks and right-click menus (`PickMenu("Move to category", "Size")`), the "+" buttons, keys, state drags with the drop line (`Drag`, `DragOver`, `DropIndicatorBounds`), and the edited and behavior markers. |
| `ProjectOracles.cs` | The checks any scenario runs at its end: what the tool auto-saved equals Save All; the saved project passes the checks `gumcli check` runs; the tree shows exactly the saved folders, elements and instances; reopening reports no errors and re-saving changes no byte. |
| `ProjectFileSnapshot.cs` | Every project file's bytes, for "undo back to the start restores the files". A mismatch names each file and its first differing line, and copies both versions to `%TEMP%\GumEndToEnd\diffs`. |
| `ToolExceptionWatch.cs` | Output-tab errors, exceptions the head's UI-thread hook would write to the crash log, and plugins disabled after throwing. |
| `ProjectOracleTests.cs` | Each oracle fails on the damage it exists to catch. |
| `CanvasHarness.cs` | The head's Editor tab (toolbar, canvas, scroll bars) on a real graphics device, next to a `ProjectTreeHarness` over the same project, whose oracles it ends with. Pointer, key, wheel and drop input in window coordinates (`WindowPointOf(worldX, worldY)`), a drawn frame after every event, and `SavedValue` to read what reached disk. |
| `CanvasScenarioTests.cs` | The Editor canvas: selection, move, resize, rotate, nudge, polygon points, camera, rulers, drops. |
| `CanvasMenuAndToolbarScenarioTests.cs` | The canvas's right-click menu, its toolbar (grid snap, canvas size, font scale), resize edge cases, and what the canvas draws (hover highlight, dimension display, checkerboard, redraws, Skia shapes). |
| `DragDropScenarioTests.cs` | Drag and drop: tree rows onto rows, folders and the canvas, the drop indicator while a drag hovers (`DragOver`, `DropIndicatorBounds`, `CancelDrag`), search results onto the canvas, files from the file manager onto the tree, the canvas and the window. |
| `TreeScenarioTests.cs`, `TreeNavigationScenarioTests.cs`, `EditMenuScenarioTests.cs`, `VariableScenarioTests.cs`, `StateScenarioTests.cs`, `CopyPasteRenameScenarioTests.cs` | The scenarios: the Project tree (menus, keys, search; selecting, expanding, icons, file menus, importing); the main menu's Edit menu; the Variables tab, states and edits that cascade into other elements; the States tab; copy, paste, rename and delete where they meet references, parents, states and animations. |
| `AnimationScenarioTests.cs` | The Animations tab on `../Animations/AnimationEditorHarness.cs`: `StartScenario()` after setup (saves, routes Ctrl+Z/Ctrl+Y, starts the exception watch, returns the start snapshot), `Undo`/`Redo`, and `AssertOracles()`, which also checks the saved sidecar holds exactly what the tab shows, before and after the reload. |
| `DialogScenarioTests.cs` | Dialogs reached from the main menu (`ProjectTreeHarness.PickMainMenu("File", "New Project")`) and the Project tree: New Project, Load Project and Load Recent, Import Components, Theming, Manage Plugins, Add Skia Standard Elements, Project Properties, the Help menu. An async menu action is followed by `WaitUntil`. |
| `NewProjectHappyPathScenarioTests.cs` | File > New Project through the real dialog window: Gum-only in both formats, Forms off, a theme with and without the demo screen, the C# project (MonoGame, raylib, KNI) with a stand-in restore, Cancel, Browse, the command line per option group, and replacing an open project only after OK. A script that fails inside the async menu action only faults its task, so `RunDialog` rethrows it. |
| `DialogWindowScenarioTests.cs` | Dialogs answered in their own window and view (`AnswerNextInWindow`): rename folder, create component, delete (Y/N keys), view references, expose color, add variable, the read-only file choice, the freeze diagnostics prompt. |
| `NestedDialogScenarioTests.cs` | A prompt raised from inside a dialog (rename, Add Forms overwrite) is owned by that dialog, run on the head's real dialog service through `HeadDialogScript`. |
| `FileMenuScenarioTests.cs`, `ContentMenuScenarioTests.cs` | The File menu (save with auto-save off, Load Recent, reopening the last project on launch, legacy and JSON projects, external file changes, Export as Image) and the Content menu (file references, font cache, orphaned code scan, Convert to JSON, HTML import options, and the HTML import itself with `MainHtmlToGumPlugin.ProcessRunner` swapped for a stand-in converter, since CI has no Node.js guarantee). A project with no watched folders reacts to no file change: reload it first (`SaveAndReload`); the test calls `IFileWatchManager.Flush` where the tool's timer would. |
| `CodeTabHarness.cs`, `CodeGenScenarioTests.cs` | The head's Code tab in its own window beside a `ProjectTreeHarness`: settings rows, Generate, and the generated files read back from disk. |
| `MainWindowScenarioTests.cs` | The main window's placement across two launches (two real hosts over one temp user-data folder) and the startup failure panel. The container's `MainWindow` cannot be shown again, so each gives a plain window the objects the head wires the main window with (`WindowPlacementTracker`, `StartupFailureReporter`, `HeadStartupRun`) and exits through `ApplicationTeardown`, as `App` does. Keep that wiring inside those classes, so a scenario never copies a line of `MainWindow` or `App`. The Preview toolbar button's scenario is in `CanvasMenuAndToolbarScenarioTests`, with `PreviewLauncher.ProcessStarter` swapped for a stand-in so no GumPreview opens. |
| `HeadCommandLineScenarioTests.cs` | The head's command line without a window: `HeadOptions` and `CommandLineManager` parse a launch line, and the test hands what they read to the services startup uses. gumcli's process-level scenarios are in `Tests/Gum.Cli.Tests/EndToEnd/`. |
| `ComboScenarioTests.cs`, `ComboCanvasScenarioTests.cs` | Long workflows across tabs (inherit, rebase, promote, drag between elements, codegen after moves and renames, Convert to JSON, outside file edits). Each undoes every element back to its starting files (`UndoEverything`) and redoes to the finished ones. A scenario that follows the tool to another project file (Convert to JSON) calls `ToolProjectFixture.FollowProjectFile` so the oracles read that file. |
| `DisplayPropertiesScenarioTests.cs` | The grid's editors on real rows (slider, angle, file, list, toggles, corner radius, remove button), the Project Properties tab hosted in its own window and edited through its grid, and the Standards palette's chips (menu, drop on a tree row, drop on the canvas). A guide that changes rendering is checked with pixel reads of the canvas window. |
| `TabViewScenarioTests.cs` | The other tabs (Output, Errors, History, Alignment, Behaviors, Hotkeys, File Watch, Performance) and the View menu. A tab's view is the head's singleton. Theme, font size, renderer options and the standards palette outlive the test, so a scenario puts them back in a `finally`. The File Watch tab lists folders only after a project load (`SaveAndReload`). |

A scenario builds its project with the fixture, clicks the starting node, takes a snapshot, does
the gesture with its dialogs queued, asserts the model and the tree, undoes back and compares the
snapshot, redoes, then calls `AssertOracles()`. The project has one undo history: Ctrl+Z undoes
the newest step whatever is selected and selects its element, so a scenario undoes in the order it edited and
setup recorded before its start snapshot is in that history too. Adding, duplicating or deleting a whole element through a gesture is a
step; the fixture's `AddComponent` and `AddScreen` drop the step they record, so setup stays out of the history. A Variables-tab scenario selects through the tree (`tree.Click`), edits
through `tree.Grid`, and undoes with `tree.Undo()`.

`ToolProjectFixture.AddCategory` and `AddState` record undo as the tool's dialogs do. Setup that
edits an element some other way without an undo lock leaves the element's undo baseline behind, and
the scenario's first Ctrl+Z then undoes the setup too.

Gotchas in scenario setup:

- The Animations tab reads an element's `.ganx` when the element is selected. A scenario that
  writes a sidecar after adding the element (which selects it) selects something else and back
  before the gesture, or the tab keeps its empty copy and writes that over the file.
- The delete dialog remembers the last "delete children" choice for the session. Each fixture starts
  on "Delete only parent(s)"; a scenario that deletes a second parent instance sets both options itself.
- The Standard folder is hidden while the Standards palette is on (the default), so a standard
  element has no tree row to right-click.
- The search box and "Include Variables" belong to the head's panel, which outlives the test; the
  harness clears both on dispose.
- An Animations scenario builds its elements in memory and selects one, so `StartScenario()` must
  come after setup: it saves everything, or the "auto-saved equals Save All" oracle fails on setup.
  Setup edits in the tab (adding the animations to edit) are in the undo history too; undo only as
  many steps as the scenario's own gestures.
- A scripted Import .gumx answer must wait for the dialog's posted dependency recompute before it
  returns true; answering at once imports without the dependencies.
- Add Forms and Import .gumx end by reloading the project, so read it from `IProjectManager`
  afterwards; `tree.Project.Project` is the stale pre-reload copy.
- The Code Output plugin reads `ProjectCodeSettings.codsj` only when a project loads, and
  `ToolProjectFixture` loads its project before the project has a folder. A scenario that needs
  code settings or a `.csproj` in place passes them to `CodeTabHarness`'s `beforeLoad`, which
  writes them and then reopens the project.
- A nullable number field (the single pixel texture bounds) is disabled while its value is null;
  click its "Is Null" check box before typing, or the typed Enter lands on whatever kept focus.
- The editor tab, which sits out, fills a project's canvas sizes when the tool opens it; a scenario
  that makes a new project through the tool sets `CustomCanvasSizes` itself before the oracles.
- A tree node object can be rebuilt after a drop or a redo, so a scenario calls `NodeFor` again
  instead of keeping an old reference.
- A wait on async or thread-pool work is bounded by the real clock, never by pump or tick counts.
- Gesture timing (a canvas cursor's double-click window) runs on a `ManualTimeProvider` the harness
  advances one frame per drawn frame, never on the real clock: on a slow CI renderer the frames
  between two clicks outlast the 0.25 s window, and the double click reads as two clicks.
- A canvas's cursor outlives each test. A canvas harness calls `HeadlessWindowDriver.ClickUnusedCorner` when it starts,
  so an earlier test's last click cannot make the new test's first click a double click.

### Canvas scenarios

The canvas needs a display and a GL driver, so its scenarios are `[Fact]`s that run on
the Avalonia UI thread through `CanvasHarness.OnUiThread` (an `[AvaloniaFact]` cannot skip). Off CI
they run wherever there is a display: `pwsh Tools/fast-test.ps1 <Class>`, on macOS too, where
`MainThreadHeadlessSession` makes the process main thread the UI thread. No window shows. On CI they
run only in the Linux Xvfb step, which sets `GUM_RUN_CANVAS_DEVICE_TESTS=1` and runs every
test marked `[NeedsDisplay]`. Mark the class, or only the canvas tests of a class that has others;
`CanvasHarness.CanRun` fails a test without the mark.

- The canvas polls its input once per frame, and `CanvasHarness` draws one after each event. The
  editor tab plugin, its canvas and the shared device are built once and live for the rest of the
  process, as in the tool; the fixture lets the plugin back in for the harness's lifetime. The
  Texture Coordinates plugin builds its tab at the same moment and sits out and comes back with it.
- The Texture Coordinates tab's view model (zoom, snap to grid, exposed source) is a singleton.
  `TextureCoordinateTabHarness` resets the zoom; snap to grid follows each new project's settings.
- A drag is ignored until it is more than 6 pixels from the press, and movement before that is
  lost (#5257). `Drag` moves in 10 to 20 pixel steps so nothing is lost; pass `steps` to test
  small moves.
- Shift on the press adds to the selection instead of moving (#5258): for an axis-locked move,
  `PressButton`, `DragTo`, then `HoldKey` Shift and `DragTo` again.
- A drop onto the canvas is the platform's drag events with the payload the source would build
  (`DropOnCanvas`); headless Avalonia has no drag source. A drop parents the new instance only to
  the selected instance under it.
- A drag out of the tree or its search results starts for real (press, then a move past the
  threshold): `ProjectTreeHarness.BeginDrag` replaces `AvaloniaDragSource.Start`, the head's one
  call into the platform's drag loop, and stands in for that loop. `DropOn` (a tree row) or
  `DropOnCanvas` with `CurrentDrag` delivers the drop, and `EndDrag` ends the loop the way the
  platform does: the pressed row loses the pointer capture and never sees the button come up.
  No pointer move reaches a window while a drag or a file drop is under way, as on a desktop.
- The canvas's right-click menu opens after the frame that reads the press, so `RightClick` then
  `PickMenu` acts on what is under the pointer.
- The canvas draws on its own frame timer only when the app's input hook asks for a frame; the head
  installs `CanvasInputRedrawHook` at startup and a harness does not, so a scenario that waits for a
  redraw without `Frame()` installs it for its duration.
- `WireframeCanvasCore.Draw` raises `FrameUpdate` (where the editor tab runs
  `BackgroundManager.Activity`) before `BeforeRender`. A tool step that hides editor visuals for
  one frame from a `BeforeRender` handler must apply the change immediately, as
  `BackgroundManager.IsHiddenForExport` does; a flag that waits for the next update shows up one
  frame late.
- A new project has no ColoredRectangle standard; a filled `Rectangle` (`IsFilled`) is the solid
  shape to look for in pixels, white over the gray checkerboard.
- Undo replaces an element's instances with copies; after an undo, find instances again by name.
- Read pixels through `HeadlessWindowDriver` (`PixelAt`, `PixelsAlong`, `AnyPixelNear`,
  `SaveFrame`), never `CaptureRenderedFrame` directly. The compositor keeps one frame in flight,
  so a single render tick can return the frame before the canvas's latest one; the driver ticks,
  runs the jobs and ticks again first.

`pwsh Tools/e2e-coverage.ps1` lists the inventory IDs no non-skipped test tags, per area.
