---
name: gum-service
description: GumService — runtime entry point for MonoGame/Raylib/KNI/FNA. Triggers: GumService init, Uninitialize, DeferredQueue, hot reload, Root/PopupRoot/ModalRoot containers.
---

# GumService Reference

## What It Is

`GumService` is the runtime-facing API that game developers use to initialize, update, and draw Gum UI. It lives in `MonoGameGum/GumService.cs` (compiled for XNALIKE, RAYLIB via `#if`) under the `Gum` namespace (since issue #3119 / syntax version 3). New code, docs and skills use `Gum.GumService` (`using Gum;`); the `MonoGameGum.GumService` / `RaylibGum.GumService` names are permanent `[Obsolete]` subclass shims in `MonoGameGum/GumServiceCompat.cs` (linked into `RaylibGum.csproj`), kept only so old code compiles, and are never recommended outside the migration pages. `WindowZoomMode`, `GumHotReloadManager`, and related hot-reload types also live in `namespace Gum`.

**The soft migration is intentional and finished — do not flag it as incomplete.** What matters is what the **user types**: new code uses `using Gum;` and types the service as `GumService` (= `Gum.GumService`) with no `using MonoGameGum;` / `using RaylibGum;` — that is 100% future-proof. `GumService.Default` is typed as `Gum.GumService` and lazily creates a plain `Gum.GumService`, so it can hold any service; a legacy `MonoGameGum.GumService x = GumService.Default;` no longer compiles (migration entry on `docs/gum-tool/upgrading/migrating-to-2027-january.md`). The `GumService` shim stays and keeps warning; the other shims in that file are removed no earlier than November 2027.

**Not the CLI.** `Gum.Cli` / `Gum.ProjectServices` are separate tools for headless project validation and codegen.

## Lifecycle

```
GumService.Default.Initialize(game)   // one-time setup
  ↓ per frame:
GumService.Default.Update(gameTime)
GumService.Default.Draw()
  ↓ on teardown (optional):
GumService.Default.Uninitialize()
```

`Initialize` throws if called twice without an intervening `Uninitialize`. A failed `Initialize` (missing `.gumx`) rolls itself back, so the service can be initialized again. `Draw()` with no `SystemManagers` throws `InvalidOperationException` ("not been initialized"), except that a never-initialized service draws `SystemManagers.Default` when a host assigned one by hand. `Update()` has no service check of its own: it throws `InvalidOperationException` only because `FormsUtilities.Update` finds no cursor or keyboard, so it does not throw once those are installed without `Initialize` (the unit-test base class does this) while `Draw()` still does.

**Optional packages hook the lifecycle through `GumServiceEvents`** (`GumCommon/HostServices/GumServiceEvents.cs`), `Initializing` (XNA-like, raylib and Skia services) and `GraphicsDeviceReady` (XNA-like and raylib) run lowest `GumAddOnOrder` first inside `Initialize`, before the project loads; `ProjectLoading` (all services) runs right after the `.gumx` is read, before its rows apply; `Uninitializing` (XNA-like, raylib and Skia) runs highest first at the start of `Uninitialize` with `isLastService` (always true on Skia, which is single-service; raised only when the service is initialized). `RaiseProjectLoading` also throws when the project lists design token files and no resolver is set, naming the Gum.DesignTokens package (`DesignTokenRequirement`). ShadowDusk, Shapes, KernSmith, Expressions and Gum.DesignTokens each register from a module initializer that their buildTransitive targets compile into the game's Exe project, so none needs a `Use*()` call (`Runtimes/GumShapes/build/` is a model). A project reference from source must `<Import>` that targets file itself. `GumServiceEvents.DescribeHandlers` lists the registered hooks in run order for tests.

`Draw()` draws everything through `SystemManagers.Default` in one call — for manual control over what's drawn when/to-which-target (e.g. compositing onto multiple `RenderTarget2D`s in one frame), use `GumBatch`'s immediate-mode `Begin`/`Draw`/`End` instead (`docs/code/rendering/gumbatch.md`; internals in the **gum-monogame-rendering** skill).

**Only the `gumProjectFile` overload loads a project.** `Initialize(game, gumProjectFile)` loads the `.gumx` and runs the project-load path — which applies project-level settings (standard-element defaults, localization, and the project's `TextureFilter` → `Renderer.TextureFilter`, issue #3199, and `SnapLayoutToWholePixels` → the three roots, and `UseFontOversampling` → `TextRuntime.UseFontOversamplingFromProject`, KernSmith projects only, all through `GumProjectSettings`, which hot reload also calls). The `Initialize(game, DefaultVisualsVersion)` / parameterless overloads are **code-only** and never touch that path. So when manually verifying anything that depends on a loaded project, you must pass the `.gumx` path or the behavior under test never runs. The cheapest from-file smoke test is `Initialize(game, "GumProject/GumProject.gumx")` plus a `SpriteRuntime` (`SourceFileName` set, scaled up) added to `Root`.

## GumService vs IGumService

Both stay supported long term. `GumService` is strongly typed and the more convenient choice for most games. `IGumService` (`RenderingLibrary/IGumService.cs`) is for code that should be truly cross-platform, for users who expect to migrate or support several runtimes, and it exposes interfaces. Neither replaces the other; each should be as fully featured as it can be, so a platform-neutral capability a game gets from `GumService` should also be reachable through `IGumService`.

**Design rule.** Gum offers a concrete class and an interface for its runtime services (`GumService`/`IGumService`, `Cursor`/`ICursor`, `Keyboard`/`IInputReceiverKeyboard`). The concrete class uses the platform's own types (XNA `Keys` and `Matrix` on MonoGame, KNI and FNA) and is the most convenient choice for most users. The interface uses platform-neutral types (Gum `Keys`, `System.Numerics`) for cross-platform code and users who expect to migrate or support several runtimes. Gum's own internal code should depend on the interfaces, which removes platform `#if`s. So a concrete member keeps its platform type (`Keyboard.KeysTyped` stays XNA-typed; the interface exposes Gum `Keys`), and a platform-typed concrete member is never a reason to break existing code.

**Cursor and keyboard accessors.** `GumService.Cursor` / `Keyboard` return the concrete `Cursor` / `Keyboard` and stay that way, so they are null while a custom `ICursor` / `IInputReceiverKeyboard` is installed with `FormsUtilities.SetCursor` / `SetKeyboard`. `IGumService.Cursor` / `Keyboard` and `FormsUtilities.Cursor` / `Keyboard` return whatever is installed. `FormsUtilities.SetCursor` / `SetKeyboard` only assign `FrameworkElement.MainCursor` / `MainKeyboard` (no event is raised), and the MonoGame service reads them per service (process statics for the first service, `GumContext` for later ones). A new `IGumService` implementation reads `FormsUtilities.Cursor` / `Keyboard`; never forward to the typed property.

**Adding a member to `IGumService`.** A member belongs on the interface when a game reasonably calls it on `GumService` and its natural type is not engine specific. Add it as a default interface member so existing implementers (mocks, Moq proxies, FRB2 automation) keep compiling, and give it a default that is correct for a custom implementer: build it from other interface members when possible (`UseKeyboardDefaults`, `RefreshStyles`, `PopupRoot`), otherwise a no-op or `null` that the doc comment states. Members whose natural type is engine specific stay concrete-only: `Game`, `GameTime` (the typed one), `ContentLoader`, `SystemManagers`, the `Initialize(...)` overloads, `Update(GameTime ...)`, `Draw(Camera2D)` / `Draw(SKCanvas)`. `IGumService.Update(double totalSeconds)` is total seconds since startup; MonoGame/KNI/FNA and KNI Skia build a `GameTime` from it (elapsed is the gap since the previous Update, zero on the first after every Initialize; raylib does the same through the shared `FrameClock`). The concrete members that match an interface member by signature implement it implicitly, so most hosts need no code; a host that lacks the member gets the default.

## Singleton Pattern

`Default` is lazily initialized via `??=`. `Uninitialize()` sets `_default = null`, so after teardown `GumService.Default` creates a **fresh instance** — any stored reference to the old instance is now orphaned.

## Uninitialize — Non-Obvious Details

`Uninitialize()` resets a large amount of shared static state across multiple singletons. Key things it does that are surprising:

- Nulls `GraphicalUiElement.SetPropertyOnRenderable`, `AddRenderableToManagers`, etc. — delegates wired by `FormsUtilities.InitializeDefaults`
- Calls `ElementSaveExtensions.ClearRegistrations()` — clears `RegisterGueInstantiation` / `RegisterDefaultInstantiationType` callbacks
- Calls `LoaderManager.Self.DisposeAndClear()` — disposes GPU content and empties the cache
- Nulls and removes `FrameworkElement.PopupRoot` and `FrameworkElement.ModalRoot` from managers
- Resets `FileManager.RelativeDirectory` to `"Content/"` (only meaningful if a project was loaded)
- Calls `_systemManagers.Renderer.Uninitialize()` (XNALIKE only)
- Sets `_default = null` — next access to `Default` creates a new `GumService`
- Skips the teardown when this service is not initialized and a different service is live, so a stray or repeated `Uninitialize` cannot reset the live service's statics
- Clears `SystemManagers.Default`/`ISystemManagers.Default`/`IGumService.Default` only when they belong to this service; restores `FileManager.CustomGetStreamFromFile` only if nobody replaced the bundle hook since; drops the language-change subscription
- A service given its own `SystemManagers` (`Initialize(game, managers)`) adopts them as `SystemManagers.Default` only when none exists

`FormsUtilities.Uninitialize()` is `internal`; tests access it via `InternalsVisibleTo`.

**Skia differs:** `GumServiceSkiaBase` (`Runtimes/SkiaGum/GumServiceSkiaBase.cs`) wires the runtime-type registrations and property/renderable delegates once per process, so its `Uninitialize` keeps them and removes only what the loaded project added. Clearing them the way MonoGame does leaves a later `Initialize` without them.

## Roots

| Property | Purpose |
|----------|---------|
| `Root` | Main scene container; sized to canvas on each `Update` |
| `PopupRoot` | Overlaid above Root; for non-modal popups |
| `ModalRoot` | Topmost layer; blocks input to everything below |

`PopupRoot` and `ModalRoot` are `FrameworkElement` statics shared across all `GumService` instances. Every `Update` (MonoGame/KNI/FNA, raylib, Skia) animates them and any `AdditionalPopupRootPairs` through `FormsUtilities.AnimateRoots`, even when explicit roots are passed, matching the input pump.

## Batching Layout

`SuspendLayout()` / `ResumeLayout()` (on `GumService` and as `IGumService` default members) are the documented way to batch a layout change. They forward to `GraphicalUiElement.SuspendAllLayout` / `ResumeAllLayout` (`GumRuntime/GraphicalUiElement.Suspension.cs`), the same recording that `RunWithAllLayoutSuspended` uses: resume lays out only the elements recorded while suspended. Each suspend remembers whether layout was already suspended and its resume restores that, so an inner pair (or a pair inside a raw `IsAllLayoutSuspended = true`) flushes nothing and leaves the outer suspension on. The per-element `SuspendLayout`/`ResumeLayout` does not nest: any resume ends the element's suspension.

## Multiple GumService Instances

The constructor is public (`new GumService()`) and each XNA-like instance owns its project lookup, cursor, canvas and element registrations through a `GumContext` (`GumRuntime/GumContext.cs`). `IGumService.Default` is the current service: `Initialize` sets it only when none exists, `Update`/`Draw` set it for the call and restore it, and code that builds or changes another service's elements outside those calls must assign it first (a sample doing this: `Samples/MultiGumServiceSample/`). Raylib, Skia and Silk stay single-service. User docs: the "More Than One GumService" section of `docs/code/gum-code-reference/gumservice-gumui/README.md`; the remaining shared state is listed in `Direction/multi-gum-service-audit.md`.

## Key Files

| File | Purpose |
|------|---------|
| `MonoGameGum/GumService.cs` | Main class (`namespace Gum`) |
| `MonoGameGum/GumServiceCompat.cs` | `[Obsolete]` subclass shims for `MonoGameGum.GumService` / `RaylibGum.GumService` (permanent); also holds the `AddChild` and `ToGraphicalUiElement` forwarders (obsolete, dated retention, not permanent) |
| `MonoGameGum/Forms/FormsUtilities.cs` | Input/cursor/gamepad setup; `Uninitialize()` lives here |
| `GumRuntime/ElementSaveExtensions.GumRuntime.cs` | `ClearRegistrations()` called during Uninitialize |
| `RenderingLibrary/Content/LoaderManager.cs` | `DisposeAndClear()` called during Uninitialize |
| `Tests/MonoGameGum.Tests.V3/GumServiceUninitializeTests.cs` | Tests for GPU-accessible Uninitialize behavior |
| `Tests/Gum.ProjectServices.Tests/UninitializeTests.cs` | Tests for non-GPU Uninitialize behavior |

## Testing Split

Uninitialize tests are split across two projects because `FormsUtilities`, `LoaderManager`, and `ElementSaveExtensions` don't all require a GPU:

- `Gum.ProjectServices.Tests` — `LoaderManager`, `ElementSaveExtensions`, `ObjectFinder` (no GPU needed)
- `MonoGameGum.Tests.V3` — `FormsUtilities`, root containers, `FrameworkElement` statics (require test setup with a mock `SystemManagers`)

## Draw on Demand

`IsRedrawNeeded` (also an `IGumService` default member returning true) reads `SystemManagers.IsRedrawNeeded`, which compares `Renderer.ComputeRedrawFingerprint()` (`Renderer.RedrawFingerprint.cs`) with the fingerprint recorded by the last full `SystemManagers.Draw()`. The fingerprint walks the same draw list `RenderLayer` builds (`SortRenderables` + `SiblingOrdering.BuildDrawList`), so hidden and culled renderables never count, and hashes each drawn renderable's draw values plus camera, viewport and layer settings. State lives on the service's own `SystemManagers`, never a static. A `Draw()` with no read that frame computes the fingerprint itself once the game has read it; `Activity` clears a read from a frame whose draw was skipped. **The per-type value list is kept by hand**: a new draw property on Sprite/Text/NineSlice/line types goes in the renderer's switch, and an Apos shape adds it to its `MixOwnRedrawFingerprint` override (`IRedrawFingerprintRenderable` on `RenderableShapeBase`; stroke values are read from the `CoreShapeRuntime` when it is known, because a draw at another zoom resolves the shape's own again). A value that `CircleRuntime`, `RectangleRuntime`, `PolygonRuntime` or `CoreShapeRuntime` (Arc and Gum.Shapes' older shapes) resolves in PreRender is also pushed by its setter (the outline's size on Circle and Rectangle, by `SizeChanged`), because the draw list leaves out a shape that draws nothing with the values it still holds. Unknown types and shapes without an override (Line, FilledPolygon, Svg) count as changed every frame. A change the fingerprint cannot see calls `SystemManagers.RequestRedraw()`, which keeps the flag true until the next full draw; hot reload does this when it writes new pixels into a cached texture or reparses token markup (`GumService.ReplaceCachedImageForHotReload`, `ReparseTextMarkupForHotReload`). MonoGame/KNI/FNA only; raylib and Skia return the interface default (true). User docs: `docs/code/performance-and-optimization/skipping-idle-frames.md`.

## Hot Reload

`GumService.EnableHotReload(absoluteGumxSourcePath)` wires up a `GumHotReloadManager` that watches the source project directory and rebuilds `Root.Children` when `.gumx`/`.gusx`/`.gucx`/`.gutx`/`.fnt` files change. `GumService.Update` ticks it each frame; `Uninitialize` stops and nulls it. For details on the reload pipeline, debounce, font cache eviction, and gotchas, load the **gum-runtime-hot-reload** skill. Public docs: `docs/code/hot-reload.md`.
