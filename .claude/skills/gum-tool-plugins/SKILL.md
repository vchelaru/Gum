---
name: gum-tool-plugins
description: Gum tool plugin system, including visualization plugins (EditorTabPlugin.Core/EditorTabPlugin_XNA, TextureCoordinatePlugin.Core). Triggers: plugin registration, PluginBase, PriorityPlugin, PluginManager, plugin events, finding which internal plugin owns a feature.
---

# Gum Tool Plugin System Reference

## Architecture

The plugin system uses MEF (Managed Extensibility Framework) for discovery. All plugins are marked with `[Export(typeof(PluginBase))]` and auto-discovered at startup.

### Class Hierarchy

- `IPlugin` — minimal interface: `StartUp()`, `ShutDown(PluginShutDownReason)`, `FriendlyName`, `UniqueId`, `Version`
- `PluginBase` (`Gum.Presentation`, framework-neutral) — concrete base with all event declarations and pre-injected helper services (`_guiCommands`, `_fileCommands`, `_tabManager`, `_dialogService`, plus the `Menu` model). Menus: `AddMenuEntry(Action click, params string[] path)` returns a `MenuItemModel` whose `Header`/`IsEnabled`/`IsChecked` drive the rendered item under both heads. Tabs: `CreateTab(object content, …)` takes a control the head can show or a ViewModel.
- `IPriorityPlugin` — marker interface for plugins that should receive events before others (checked by `PluginManager`, no framework type involved).
- `WpfPluginBase` (WPF tool only) — adds the `DeleteOptionsWindow` event pair and an `[Obsolete]` `AddMenuItem` shim over the model for external WPF plugins (ADR-0018). Nothing in the repo should call the shim.
- `PriorityPlugin` (WPF tool) — `WpfPluginBase` + `IPriorityPlugin`; provides default `ShutDown()` returning `false` and auto-generates `FriendlyName`. Built-in plugins shared by both heads derive `CorePriorityPlugin` (Gum.Presentation) instead, which has the same defaults without the WPF base; the Avalonia head's own plugins implement `IPriorityPlugin` on `PluginBase` directly.

### Origin vs. Priority

**Origin** (where the plugin's code lives) is independent of **priority** (whether it receives events early):

- **First-party plugins** live in `Tools/Gum.Presentation/Plugins/InternalPlugins/` when both heads share them, in `Gum/Plugins/InternalPlugins/` when only the WPF head has them (compiled into Gum.exe), or in `Tool/Gum.Avalonia/Plugins/` when only the Avalonia head has them. Each head lists its own assembly and Gum.Presentation in `IPluginHostConfiguration.InternalPluginAssemblies`.
- **External plugins** are separate .dlls loaded from `<app base directory>/Plugins/<PluginName>/` at runtime (`PluginManager.PluginFolder`, OS-neutral). They usually inherit from `PluginBase` directly, but may implement `IPriorityPlugin` if they need early event dispatch (e.g. `EditorTabPlugin_XNA`, which ships as an external DLL but needs priority for wireframe events). The Avalonia head refuses an external assembly that references WPF/WinForms, or that uses a type the head's own assemblies lack (built against the WPF `Gum.dll`, see `ToolTypeReferenceChecker`) (`AvaloniaPluginHostConfiguration.CanHostExternalAssembly`) and reports it as `PluginFileOutcome.NotHostable`.

The type check `is IPriorityPlugin` is used at runtime — priority plugins receive events before non-priority ones, regardless of origin.

## Key Files

| File | Purpose |
|------|---------|
| `Tools/Gum.Presentation/Plugins/BaseClasses/PluginBase.cs` | All event declarations + helper services + `AddMenuEntry` |
| `Tools/Gum.Presentation/Plugins/IPluginHostConfiguration.cs` | What a head supplies to the host: built-in assemblies, `AddHeadExports`, `CanHostExternalAssembly`, cursor state; also `IPriorityPlugin`, `IDeleteOptionsDialogPlugin` |
| `Tools/Gum.Presentation/Plugins/PluginManager.cs` | Loads plugins via MEF (`AddCoreExports` is the bridged core-service list), routes all events via `Call*` methods |
| `Tools/Gum.Presentation/Plugins/PluginContainer.cs` | Wraps each plugin; tracks enabled state and failure info |
| `Gum/Plugins/WpfPluginHostConfiguration.cs`, `Tool/Gum.Avalonia/Services/AvaloniaPluginHostConfiguration.cs` | The two heads' host configurations |
| `Gum/Plugins/BaseClasses/WpfPluginBase.cs`, `PriorityPlugin.cs` | WPF-only bases (delete dialog events, obsolete menu shim) |
| `Gum/Plugins/InternalPlugins/` | WPF head built-in plugin subfolders |
| `Tools/Gum.Presentation/Plugins/InternalPlugins/` | Built-in plugins shared by both heads (`CorePriorityPlugin`s) |
| `Tool/Gum.Avalonia/Plugins/` | Avalonia head plugins (`ShellTitlePlugin`, and the head subclasses of the editor tab, texture-coordinate and State Animation plugins) |
| `Tools/Gum.Presentation/Menus/` | `MenuModel`, `MenuItemModel`, `StandardMenuModelBuilder`; rendered by `MenuStripManager` (WPF) and `AvaloniaMenuBuilder` |

## Plugin Lifecycle

`StartUp()` is called once on load — subscribe to events and add menu entries here (the menu model is populated before plugins load). `ShutDown(PluginShutDownReason)` is called on unload. Service dependencies arrive through `[ImportingConstructor]` parameters or the inherited `[Import]` properties; a few legacy plugins still call `Locator.GetRequiredService<T>()` in their constructor (drain on touch). If any plugin handler throws, `PluginContainer` disables that plugin for the rest of the session. `CreateGraphicalUiElement` is the exception: a throw there comes from element data (a value the runtime object rejects), so it reaches `WireframeObjectManager.RefreshAll`'s catch, which reports it, and the plugin stays enabled. `PluginInstantiator` (`Tools/Gum.Presentation/Plugins/`) creates plugins one at a time; a plugin whose constructor throws or whose import is missing is reported in Output and skipped, and the rest still load. Skipped plugins are recorded (`PluginInstantiator.NotCreated`, carried into `PluginScanReport`) and show on the Settings window's Plugins page as "(not loaded)" rows. `PluginManager.ScanPluginFolder` takes the folder as a parameter, so a test can scan its own folder.

`StartUp()` runs once per plugin instance; turning a plugin off and on on the Plugins page only toggles `IsEnabled`, so `ShutDown(UserDisabled)` must not tear down what `StartUp` created. While a plugin is off, the tabs and menu items it added through its base are hidden and disabled. Nothing enforces the two ways around that: a plugin taking `ITabManager` in its constructor must wrap it with `TrackTabsFrom`, and menu items must go through `AddMenuEntry`, not straight into `Menu`. A plugin whose `ShutDown` always refuses must also override `CanUserDisable => false`, which greys its checkbox on the Plugins page and makes startup ignore a stored "disabled" entry for it.

## Internal Plugin Map

Each internal plugin has a `Main[FeatureName]Plugin.cs` entry point in `[FeatureName]/` under `Tools/Gum.Presentation/Plugins/InternalPlugins/` (shared) or `Gum/Plugins/InternalPlugins/` (WPF-only).

| Feature | Plugin Folder | Where |
|---------|--------------|-------|
| Element tree view | `TreeView/` | shared (`Tool/TreeViewPlugin.Core`, `MainTreeViewPlugin`); each head supplies an `IElementTreeView` |
| Variables/Properties tab | `VariableGrid/` | shared (`Gum.Presentation`'s `VariableGridPluginBase`); each head exports a thin `MainVariableGridPlugin` |
| State panel | `StatePlugin/` | shared (`StateTreePluginBase`); each head builds its tree view |
| Behaviors panel | `Behaviors/` | shared |
| Output panel | `Output/` | shared |
| Alignment controls | `AlignmentButtons/` | shared |
| Menu strip | `MenuStripPlugin/` | shared model, WPF renderer |
| Undo/History | `Undos/` | shared |
| Delete dialog | `Delete/` | shared |
| Errors, File Watch, Load Recent | per feature | shared |
| Settings window pages: Project Properties (Rendering, Canvas, Localization), Keyboard shortcuts (Hotkeys) | `ProjectPropertiesWindowPlugin/`, `Hotkey/` | shared |
| Settings window page: Fonts | `FontsPlugin/` (view model, logic); plugin in `Tool/Gum.Avalonia/Plugins/Fonts/` | Avalonia head only |

## Common Events

Most events are defined on `PluginBase` — subscribe in `StartUp()`. The full list is in `PluginBase.cs`; WPF-shell events such as the `DeleteOptionsWindow` pair live on `WpfPluginBase` instead. Most-used categories:

- **Selection**: `ElementSelected`, `InstanceSelected`, `ReactToStateSaveSelected`, `BehaviorSelected`, `TreeNodeSelected`
- **Variable changes**: `VariableSet`, `VariableSetLate`, `VariableSetThroughReference` (a variable reference re-applied the value, often on a non-selected element; plugins that don't subscribe get `VariableSet` instead)
- **Element lifecycle**: `ElementAdd`, `ElementDelete`, `ElementRename`, `ElementDuplicate`, `ElementReloaded`
- **Instance lifecycle**: `InstanceAdd`, `InstanceDelete`, `InstanceRename`, `InstanceReordered`
- **Project**: `ProjectLoad`, `BeforeProjectSave`, `AfterProjectSave`
- **Wireframe**: `WireframeRefreshed`, `BeforeRender`, `AfterRender`, `CameraChanged`

**Query events** (plugins return values to intercept behavior): `TryHandleDelete`, `GetSelectedIpsos`, `VariableExcluded`, `GetDeleteStateResponse`, `CreateGraphicalUiElement`, `GetTextureRegionsForFile` (named regions of a Source File for the Texture Coordinates tab; `PluginManager.GetTextureRegions` concatenates all plugins, and the tab caches per file)

## Visualization Plugins

Visualization/rendering is handled by plugin projects, not by Gum.csproj itself. Each canvas is a
framework-neutral core (net10.0) plus a thin plugin per head.

**Editor tab.** `Tool/EditorTabPlugin.Core` holds the wireframe canvas logic (`WireframeCanvasCore`),
editors, rulers, services, and the abstract `EditorTabPluginBase`, which owns all runtime/rendering
concerns: creating runtime instances for the wireframe preview, rendering, and wiring all
`CustomSetPropertyOnRenderable` statics in its `StartUp()` (SetPropertyOnRenderable,
UpdateFontFromProperties, ThrowExceptionsForMissingFiles, AddRenderableToManagers,
RemoveRenderableFromManagers, FontService, PropertyAssignmentError). The WPF head's plugin is
`Tool/EditorTabPlugin_XNA` (`MainEditorTabPlugin`, external DLL); the Avalonia head's is
`Tool/Gum.Avalonia/Plugins/EditorTab/AvaloniaEditorTabPlugin`. A head supplies only the canvas
control, tab layout, scroll bars, context menu and drop reader through the base class's hooks.

**Texture coordinates.** `Tool/TextureCoordinatePlugin.Core` (`TextureCoordinatePluginBase`,
`TextureCoordinateDisplayController`) over `ImageRegionSelectionCore`; heads in
`Gum/TextureCoordinateSelectionPlugin` (WPF) and `Tool/Gum.Avalonia/Plugins/TextureCoordinates`.
It piggybacks on the statics the editor tab sets up.

Both canvases draw through `ICanvasHost` (`XnaAndWinforms`, net10.0): `WpfGraphicsDeviceControl`
(`XnaAndWinforms.Wpf`) in the WPF head, `AvaloniaGraphicsDeviceControl` in the Avalonia head. Logic
added to a canvas goes in the core, never in one head's plugin.

**The Avalonia canvases draw on demand.** `AvaloniaGraphicsDeviceControl` skips a frame unless
`ICanvasRedrawScheduler` (`Tool/Gum.Avalonia/Canvas/`) asks for one. Input in any window, wireframe
refreshes and playback ticks already ask. A canvas change that arrives with none of these (a timer,
an async callback) must call `RequestRedraw()` or register a continuous source, or the canvas stays
stale until the next input.

**Gum.csproj is save-class territory.** It should operate purely on save classes (data model) without runtime/rendering dependencies. Runtime code that still exists in Gum.csproj (like `WireframeObjectManager`) is legacy being actively refactored out to plugins. Do not add new runtime/rendering code to Gum.csproj.

## Non-Obvious Behaviors

**Event ordering**: `PluginManager` sorts with `OrderBy(!(item is IPriorityPlugin))`, so priority plugins always handle events before non-priority ones. Note: "priority" is about dispatch order, not where the plugin's code lives — an external DLL can still be a priority plugin.

**Menu items are model entries, not controls**: never hold a WPF `MenuItem` in a plugin. Keep the `MenuItemModel` from `AddMenuEntry` and set `Header`/`IsEnabled` on it; to remove and re-add an entry (Forms does this on project load) manipulate `Menu.GetItem("Content").Items`. The WPF renderer maps each model item to exactly one `MenuItem` for its lifetime and re-applies the Content layout on every change.

**VariableSet vs. VariableSetLate**: Two events for the same change. Use `VariableSet` to respond to a change; use `VariableSetLate` for cleanup/refresh that should run after all other plugins have responded.

**Don't re-declare an injected helper**: a plugin taking `IDialogService` in its `[ImportingConstructor]` must not store it in a field named `_dialogService` — `PluginBase` already declares that one and the shadow is a CS0108 build break. Same for the other pre-injected helpers listed under Class Hierarchy.

**Finding which plugin owns a feature**: Search `StartUp()` methods for the event subscription. E.g., to find what handles `VariableSet`, grep for `VariableSet +=` in `InternalPlugins/`. The subscribing plugin is the owner.

**A stale same-named DLL in `Plugins/` surfaces as a `TypeLoadException` in an unrelated plugin** (#4693): `Assembly.LoadFrom` returns the first copy of an assembly identity it loaded, so a leftover at the root of the folder wins over the fresh copy beside the plugin that needs it. `PluginCatalogFactory.ReportMismatchedDuplicates` hashes the scanned files before loading and writes an Output-tab error naming every path of a name whose copies differ (identical per-plugin copies of a shared dependency are normal and stay quiet). If a plugin fails with "does not have an implementation" for a method that exists in source, read the Output tab first, then delete the stale copy.

## Composition is guarded by a headless test

`AllPluginsCompositionTests` (`Tool/Tests/GumToolUnitTests/Plugins/`) composes **every** WPF-head plugin through MEF exactly as `PluginManager.LoadPlugins` does — the automated replacement for manually launching Gum to confirm plugins load. A missing/typo'd bridge or a bad `[ImportingConstructor]` signature fails it as a red `CompositionException`. `Tests/Gum.Avalonia.Tests/PluginHostTests` does the same for the Avalonia head: its built-in plugins through the real `PluginManager`, and the neutral external plugins (`ConvertToJsonPlugin`, `EventOutputPlugin`, `GumFormsPlugin`, `ImportFromGumxPlugin`, `SkiaPlugin`) against `AddCoreExports` + the head's `AddHeadExports`.

**When draining a plugin to `[ImportingConstructor]`:** if the drain adds a *new* core service to `PluginManager.AddCoreExports`, mirror that type into `PluginBridgedServiceTypes.All` (same test folder) — it is a hand-maintained duplicate of that list and the test goes red otherwise. A service only one head has (`MenuStripManager`, `MainPanelViewModel`, `ShellViewModel`, …) is exported from that head's `IPluginHostConfiguration.AddHeadExports`, and a plugin that imports it is by definition head-specific. Reusing services already bridged needs no test change. (`ServiceProviderCompositionSpikeTests` resolves the same set from the real `Builder.cs` container, catching DI cycles / missing registrations.)

## Adding a new external plugin under `Gum/<PluginName>/`

Three places need a matching entry per plugin:

1. **`Gum.csproj`** — `<Compile Remove="<PluginName>\**" />` plus matching `EmbeddedResource`/`None`/`Page` removes. Without this, Gum.csproj's own default SDK glob also compiles the plugin's sources directly into Gum.exe. Since `Gum.exe`'s executing assembly is itself in `PluginManager`'s MEF catalog, the `[Export(typeof(PluginBase))]` class then composes twice as two distinct `Type` objects (one from Gum.exe, one from the plugin's own .dll) - `StartUp()` fires twice, and anything non-idempotent it does (e.g. `AddMenuItem` for the same path) crashes.
2. **`GumToolUnitTests.csproj`** — a `ProjectReference` to the plugin's `.csproj`.
3. **`AllPluginsCompositionTests.PluginAssemblies`** — an anchor `typeof(...).Assembly` entry (anchor on the plugin's own entry type and make it `public`; anchoring on a type from another assembly, as the Forms plugin once did with `FormsFileService` after it moved to `Gum.Presentation`, silently leaves the plugin uncomposed).

Missing (2)/(3) doesn't fail the build or the test - it just means the plugin's real composition, including a case like (1), is never actually exercised by this test.

And four more for the Avalonia head, which is the tool that ships:

4. **`Gum.slnx`** — add the project under the `Plugins` folder so the tool build and the three-OS CI job build it.
5. **`Tests/Gum.Avalonia.Tests/Gum.Avalonia.Tests.csproj`** — a `ProjectReference` marked `HeadPlugin="true"` (only marked plugins are copied into the test output's `Plugins/`, so the end-to-end tests load them), and an entry in `PluginHostTests`'s assembly list, so the head's composition test exercises it.
6. **`.github/workflows/build-and-release.yml`** — the `publish-avalonia` job builds each neutral plugin by csproj before publishing (`dotnet publish` does not run their post-builds); a plugin missing from that list ships in no package.
7. **The plugin's csproj post-build** copies into both heads' output folders and falls back to a repo-relative `$(SolutionDir)` when built outside a solution; copy the target from `Gum/ConvertToJsonPlugin/ConvertToJsonPlugin.csproj`. Target plain `net10.0` with the banned-API analyzer, never `net10.0-windows`.

## Built-in plugins shared by both heads (Gum.Presentation)

Most first-party internal plugins now live in `Tools/Gum.Presentation/Plugins/InternalPlugins/<Feature>/`
(and `FileWatchPlugin/`), derive from `CorePriorityPlugin` (neutral: `PluginBase` + `IPriorityPlugin`
with `PriorityPlugin`'s defaults), and load in both heads because each head lists Gum.Presentation in
`InternalPluginAssemblies`. Keep their class names and namespaces when moving one: the Plugins
page and the plugin-enablement store key on them.

**A shared plugin's tab is a ViewModel.** Pass the VM to `AddControl`/`CreateTab`; each head resolves it
through its own `TabViewRegistry` (`Gum/Controls/TabViewRegistry.cs` for WPF,
`Tool/Gum.Avalonia/Shell/TabViewRegistry.cs` for Avalonia), which also supplies an optional custom tab
header (the Errors count). The WPF head throws when a VM has no registered view;
`PluginHostTests.EveryTabASharedPluginAdds_ResolvesToAnAvaloniaView` fails for the Avalonia head. So a
new shared tab means one registration in **each** registry. View code-behind must not hold logic: move
it to the VM (with a test in `Gum.Presentation.Tests`) and bind.

**Settings belong in the Settings window, not in a tab or a menu item.** A plugin with options calls
`AddSettingsPage(new SettingsPage(id, title, section, content, order))` in `StartUp` (`PluginBase`,
`Tools/Gum.Presentation/SettingsWindow/`) and opens the window on a page with `ShowSettingsWindow(pageId)`.
`content` is a view model; the Avalonia head maps it to a view in `SettingsPageViewRegistry`
(`PluginHostTests.EveryPageAPluginAddsToTheSettingsWindow_ResolvesToAnAvaloniaView` fails when one is
missing). The Project section only lists while a project is loaded, and `Activated` runs each time the
page is shown, so refill the view model from the project there. The window's search matches a page's title,
`Keywords` and `SearchTerms` (a callback returning its setting labels, read per search), so give a page the
labels of its settings or a search will not find them. `ISettingsPageRegistry` and
`ISettingsWindowService` are bridged in `PluginManager.AddCoreExports`, so a new page needs no change there.

Still WPF-only in `Gum/Plugins/InternalPlugins/`: the tree view and state tree (phase 60), the Variables
tab (phase 70), and the menu strip renderer. A view that builds its rows from the view model's members
(the Settings pages' `DataUiGrid`) must hide any view-only member you add to that view model.

## Writing a plugin that runs under both heads

Target plain `net10.0`, reference `Tools/Gum.Presentation/Gum.Presentation.csproj` (not `Gum.csproj`), inherit `PluginBase`, use `AddMenuEntry` and `IDialogService`, and add the `Microsoft.CodeAnalysis.BannedApiAnalyzers` package with `BannedSymbols.CrossPlatform.txt` as an `AdditionalFiles` item so Windows-only calls fail the build. `Gum/ConvertToJsonPlugin/ConvertToJsonPlugin.csproj` is the template; its post-build copies the DLL into both `Gum/bin/<Config>/Plugins/` and `Tool/Gum.Avalonia/bin/<Config>/net10.0/Plugins/`, with a `$(SolutionDir)` fallback so building the test project alone (CI on macOS/Linux) works. Reference the plugin from `Tests/Gum.Avalonia.Tests` and add its assembly to `PluginHostTests.NeutralPluginAssemblies`.

**Dialogs in such a plugin.** Put the `DialogViewModel` in `Gum.Presentation` and show it with `IDialogService.Show`; never build a window in the plugin. The WPF view goes in the WPF head under `Gum/PluginViews/<Plugin>/` with `[Dialog(typeof(TheViewModel))]`, and the Avalonia view is registered in `Tool/Gum.Avalonia/Dialogs/DialogViewRegistry.cs` (`GumFormsPlugin` and `ImportFromGumxPlugin` are the examples). Give the view model a `Title`: the Avalonia dialog window binds it, and the WPF view binds `Dialog.DialogTitle` to it. Content a plugin stages at build time (the Forms themes) must be copied into both heads' output folders.

**NuGet dependencies.** The plugin host only resolves other plugin assemblies; a plugin's package dependencies load from the application folder. A plugin that needs packages the heads don't already carry (SkiaPlugin's `Svg.Skia`, `SkiaSharp.Skottie`, `SkiaSharp.Extended`) needs them referenced by both `Gum.csproj` and `Tool/Gum.Avalonia/Gum.Avalonia.csproj`, or it composes in tests but fails when it first touches the type.

**A plugin whose view differs per head.** When a plugin owns a panel (a tab, not just dialogs), put its whole body in an abstract base in `Gum.Presentation` and let each head export a thin subclass that only builds the view: `CodeOutputPluginBase` (subclasses `MainCodeOutputPlugin` in the WPF plugin assembly and in `Tool/Gum.Avalonia/Plugins/CodeOutput/`) and `VariableGridPluginBase` are the examples. Rows a panel shows through a DataUi grid belong in `Gum.Presentation` as neutral members (`CodeOutputSettingsMembers`), not in a view's code-behind. A WPF-only hook such as the delete dialog's options goes on the WPF subclass, implementing `IDeleteOptionsDialogPlugin` directly rather than through `WpfPluginBase`.

## A plugin built against a newer package revision still loads

The tool's assemblies are stamped `yyyy.M.d.0`, the NuGet packages `yyyy.M.d.N`, and the runtime refuses a reference to a higher version than the one it has. `PluginAssemblyResolver` (subscribed once to `AppDomain.AssemblyResolve` by `LoadPlugins` and kept for the process, since a plugin binds Gum types lazily after load) hands back the tool's own already-loaded copy of a Gum assembly when only the revision is higher; a later build date or a non-Gum assembly stays unbound and the Output line says why. A test of this must suspend the test host's `AssemblyLoadContext.Resolving` handler (see `PluginAssemblyResolverTests`), which otherwise binds any loaded assembly regardless of version and hides the defect.
