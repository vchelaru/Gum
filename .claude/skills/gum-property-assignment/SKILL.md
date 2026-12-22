---
name: gum-property-assignment
description: "How Gum instantiates runtime objects from save data and applies variables to renderables. Triggers: ToGraphicalUiElement, SetGraphicalUiElement, ApplyState, SetProperty, SetVariablesRecursively, CustomSetPropertyOnRenderable, font loading, IsAllLayoutSuspended, isFontDirty."
---

# Gum Property Assignment Reference

For the Forms, visual and Renderable layers this code moves between, see **gum-architecture-layers**.

## Save-to-Runtime Instantiation

When a game loads a Gum project, `ElementSave.ToGraphicalUiElement()` is the entry point that
creates a live `GraphicalUiElement` tree from a save element (screen, component, or standard).
Without a loaded Gum project, `ElementSave` classes are not used at runtime — but `StateSave`,
`StateSaveCategory`, and `VariableSave` are always used (they power the state system on GUE).

### ToGraphicalUiElement → SetGraphicalUiElement pipeline

`ToGraphicalUiElement` (in `ElementSaveExtensions.GumRuntime.cs`) creates a GUE and delegates
to `SetGraphicalUiElement`, which does the heavy lifting in this order:

1. **AddStatesAndCategoriesRecursivelyToGue** — walks the inheritance chain (via `BaseType`)
   and copies `StateSaveCategory` and `StateSave` entries onto the GUE.
2. **CreateGraphicalComponent** — creates the underlying renderable (`IRenderable`) via
   `CustomCreateGraphicalComponentFunc` and assigns it with `SetContainedObject`.
   It runs only while `RenderableComponent` is null, and it is where a screen gets its
   fill-the-parent size, so a screen that arrives with a renderable already set stays 32x32.
3. **AddExposedVariablesRecursively** — registers exposed variable bindings.
4. **CreateChildrenRecursively** — iterates `elementSave.Instances`, calls
   `instance.ToGraphicalUiElement()` for each, and parents the child GUE. For screens,
   children are not parented directly (they use `ElementGueContainingThis` instead).
5. **SetInitialState** — applies the default state's variables via `ApplyState`.
6. **Animations** — if the project has `ElementAnimations`, wires them up.

After this, the GUE tree is fully created and has its default state applied. The GUE's `Tag`
and `ElementSave` properties point back to the source `ElementSave`.

For a deep dive into the full variable lifecycle including Forms state updates and
`RefreshStyles`, see the **gum-variable-deep-dive** skill.

---

## Two Paths for Setting Properties on a GUE

**Direct property setters** (e.g. `textRuntime.Font = "Arial"`) — these are typed C# properties
on `TextRuntime` or `GraphicalUiElement` that immediately call helpers like `UpdateToFontValues()`.

**String-based path** (e.g. `SetProperty("Font", "Arial")`) — used by `ApplyState` and
`SetVariablesRecursively` when processing state variables. This path goes through:

```
ApplyState / SetVariablesRecursively
  → GraphicalUiElement.SetProperty(string, object)
  → CustomSetPropertyOnRenderable.SetPropertyOnRenderable(...)
      → TrySetPropertyOnText / TrySetPropertyOnSprite / etc.
          → modifies the underlying renderable directly
```

`CustomSetPropertyOnRenderable` is the bridge between the string-based variable system and the
actual renderable objects. It lives in `Gum/Wireframe/CustomSetPropertyOnRenderable.cs` (with
parallel copies in `Runtimes/SkiaGum/` and `Runtimes/RaylibGum/`).

The delegate `GraphicalUiElement.UpdateFontFromProperties` is wired to the static
`CustomSetPropertyOnRenderable.UpdateToFontValues(IText, GUE)` at startup. This is how the
string path and the instance method path both ultimately call the same font loading logic.

All `CustomSetPropertyOnRenderable` statics (including `FontService`) are wired by
`EditorTabPlugin_XNA.StartUp()` in the Gum tool. The class itself must not reference DI
containers or service locators. Game runtimes assign `FontService` directly.

`CustomSetPropertyOnRenderable`'s dispatch tree actually mixes renderable-type and Runtime-type
branches, and which one a property takes isn't obvious from this pipeline alone — see
**gum-architecture-layers** for why both exist and which one new branches should prefer.

**Standard variables never go through reflection.** A variable that neither `TrySetValueOnThis` nor the dispatch claims falls to `SetPropertyThroughReflection` / `TrySetCustomVariableOnThis`, which is slow on interpreted WASM and runs for every child of a by-name build. A new standard variable needs its typed case in the dispatch (a name nothing holds gets an explicit case too); `StandardDefaultStateDispatchTests` fails when one reaches the fallback. Reflection is only for custom variables on generated runtime classes.

---

## Combining Variables

Several independent variables can combine into one derived value — X/XUnits into position,
Font+FontSize+IsBold+... into a loaded `BitmapFont` (below), or a boolean opt-out flag alongside
a text/state value into the final displayed string. `SetProperty` never peeks across variables to
sequence or dedupe this: each contributing setter independently recomputes the full derived value
from whatever is currently live on the object, so any application order converges to the same
result, at the cost of tolerated redundant recomputation (e.g. re-deriving a font twice if both
`Font` and `FontSize` land in the same batch).

---

## Layout Runs on Every Assignment

Gum cannot tell when a run of assignments ends (an object initializer, `a.Font = ...; a.FontSize = ...;`, a state apply), so each setter finishes with its layout already done. Layout results are stored values: `AbsoluteWidth` returns the width the last layout wrote to the renderable ([GraphicalUiElement.Properties.cs](../../../GumRuntime/GraphicalUiElement.Properties.cs) `IPositionedSizedObject.Width`), and X/Y, a parent's size and a stacked sibling's position are stored the same way. Reads are plain field reads with no flush hook, so code may read any of them after any single assignment and must see a correct value.

Fonts are part of this. Text measure (`WrappedTextWidth`, `WrappedTextHeight`, `DescenderHeight`) reads the loaded `BitmapFont`, so a font setter loads the font before it lays out (`LoadFontFromProperties`). Only a caller-declared batch (`SuspendLayout`, or `IsAllLayoutSuspended` during load) defers the font and the layout. Do not propose building the font or running layout "later" (next layout, next draw, first read): that leaves stored layout results stale for the element, its parent and its siblings.

---

## Font Deferred-Loading System

Loading a `.fnt` file is expensive. A text element has ~6 font-related properties (Font,
FontSize, IsBold, IsItalic, UseFontSmoothing, OutlineThickness), so without deferral each
property assignment during a screen load triggers a separate disk read.

### The Flag: `isFontDirty`

`GraphicalUiElement.isFontDirty` is set to `true` instead of loading the font when layout is
suspended. It is consumed (font loaded, flag cleared) by `UpdateFontRecursive()`.

### Where deferral happens

Both paths defer for `IsAllLayoutSuspended` and instance-level `IsLayoutSuspended` (#4567): the
direct setters through `GUE.UpdateToFontValues()`, and the string path because it now calls that
same method.

### Where fonts actually load

Three code paths consume `isFontDirty`:

1. **`WireframeObjectManager`** (Gum tool screen load): after `IsAllLayoutSuspended = false`,
   calls `RootGue.UpdateFontRecursive()` then `RootGue.UpdateLayout()`. At this point all
   elements have `mIsLayoutSuspended = false` (because `ApplyState` skips `SuspendLayout` when
   the global flag is set), so every dirty text element loads its font in one pass.

2. **`ResumeLayoutUpdateIfDirtyRecursive`** (instance-level suspension): sets
   `mIsLayoutSuspended = false` on the current element *before* calling `UpdateFontRecursive()`,
   then recurses to children. This ordering is critical — if `mIsLayoutSuspended` were still true
   when `UpdateFontRecursive` runs, that element's font load would be skipped.

3. **`UpdateLayout` itself** (#2999): each node realizes its own deferred font at the top of its
   layout body, *before* it measures itself. So a bare `UpdateLayout()` after lifting
   `IsAllLayoutSuspended` loads deferred fonts too — callers don't have to also call
   `UpdateFontRecursive`. The load's own follow-up `UpdateLayout` is suppressed during this flush
   via `GraphicalUiElement.SuppressLayoutFromFontChange`, since the in-progress pass already sizes
   the element; `isFontDirty` is cleared *before* the load so the suppressed re-layout can't
   re-trigger it.

Backend font loaders (the `UpdateFontFromProperties` delegate) never lay out. The element does it in
`GraphicalUiElement.LoadFontFromProperties`, once, when the text's measured size or descender
changed. The string path reaches it through `graphicalUiElement.UpdateToFontValues()`.

### Why deferral is font-specific: 1:1 file references load immediately

Deferral exists only because ~6 font properties (Font, FontSize, IsBold, IsItalic,
UseFontSmoothing, OutlineThickness) collapse into a *single* cache filename — without
`isFontDirty`, each property assignment during a load would trigger a redundant intermediate disk
read of the same `.fnt`.

A 1:1 file-reference asset has no such many-to-one mapping: one property holds one path that maps
to one file. So textures (`SourceFile` → `AssignSourceFileOnSprite`) and render-target shaders
(`SourceShaderFile` → `AssignSourceShaderFileOnContainer`, #3206) resolve **immediately** on
assignment — no dirty flag, no deferral. Both cache the resolved asset in `LoaderManager` by
normalized path so a file referenced by multiple elements loads once.

**Shader parameter variables (#7010).** A Container variable named `<stem>_<Param>` (or `..__X`..`__W`
per component, `ShaderVariableNaming`) is claimed by the container dispatch's default branch and
routed by `ShaderParameterVariables` onto the renderable's `ShaderParameters`. It sees only a name
and value, so it keeps a per-container layer (raw variable values, shader file, and for each driven
parameter the value it covered) and recomputes per parameter whenever a variable, `SourceShaderFile` or the legacy
`ShaderParameters` text changes: any arrival order gives the same result, the variable beats the text
for its parameter, and a variable with another shader's stem is inert. The stem matches ignoring case,
so names differing only in stem case address one parameter. A value set in code over a driven
parameter survives the variable going away. A container with an underscore-named unknown variable and
no shader file still pays a small layer allocation (accepted; deferring it would break order
independence). Never call
`ShaderParameterText.Assign` from a dispatcher; call `ShaderParameterVariables.AssignText`.

---

## Key Files

| File | Role |
|------|------|
| `GumRuntime/GraphicalUiElement.SetValuesAndStates.cs` | `SetProperty`, `ApplyState` |
| `GumRuntime/GraphicalUiElement.Text.cs` | `UpdateToFontValues` (instance), `UpdateFontRecursive` (`isFontDirty` is declared in `GraphicalUiElement.cs`) |
| `Gum/Wireframe/CustomSetPropertyOnRenderable.cs` | String-path dispatch + static `UpdateToFontValues(IText, GUE)` |
| `GumRuntime/ElementSaveExtensions.cs` | `SetVariablesRecursively` — iterates state variables and calls `ApplyState` |
| `Gum/Wireframe/WireframeObjectManager.cs` | Sets `IsAllLayoutSuspended` around screen load, calls `UpdateFontRecursive` after |
| `Tool/EditorTabPlugin_XNA/MainEditorTabPlugin.cs` | Wires all `CustomSetPropertyOnRenderable` statics in `StartUp()` |
