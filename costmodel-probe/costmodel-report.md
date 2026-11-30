# #8615 cost model: building BallGum by name

Gum `31e458dfc` + local probe commit `b2de808ed` on `F:\GitHub\gum-wt-8615-costmodel` (branch `8615-bygname-cost-model`, not pushed).
Repro: `C:\Users\VICPER~1\AppData\Local\Temp\claude\19d6586ccd8bfce0\8c8d7535-4ff2-435e-bbbe-3806895272c0\scratchpad\repro-costmodel` (`Common/CostModelBench.cs`, `Common/PlanPrototype.cs`; raw outputs `costmodel-*.txt`).
Desktop = Release, TieredCompilation off, KniGum Release (FULL_DIAGNOSTICS on), 4000 builds per row, two rounds. "Build" = `new BallGum { BallColorCategoryState = ... }`, as IGB4 does.

## Headline

| | Desktop µs | Web µs (r1) | vs base |
|---|---|---|---|
| Base by-name build | 92–96 | 2190 | 1x |
| Prototype P3: per-type plan, typed setters, only values that differ from the ctor, + Forms wrap + category | 25.7–26.4 | 609 | 3.6x desktop, 3.6x web |
| Same without Forms wrap / category | 19.9–21.0 | 354 | 4.6x / 6.2x |
| Floor (raw ctors + typed sets, layout suspended, 1 `UpdateLayout`) | 13.2–13.5 | 208 | 7x / 10.5x |

**10x on desktop (≈9.3 µs) is below today's floor.** The 5 constructors alone cost ≈9.3 µs (1.5 + 3×1.75 + 2.5). No build-pipeline change reaches 10x; it needs lighter shape constructors as well as the plan. Web gets 10x at the floor.

## 1. Floor (`CostModelBench.Floor`/`FloorSuspended`, desktop)

| Row | µs | B/call |
|---|---|---|
| Floor, layout suspended + 1 UpdateLayout | 13.2–13.5 | 13 752 |
| Floor, unsuspended (each typed set lays out) | 32.1–33.1 | 13 752 |
| `new ContainerRuntime()` | 1.5–2.2 | 1 728 |
| `new CircleRuntime()` | 1.7–2.2 | 2 712 |
| `new RectangleRuntime()` | 2.5–2.8 | 2 816 |
| `new GraphicalUiElement()` | 0.24–0.32 | 1 080 |
| `new CircleRuntime(false)` (no renderables) | 0.26–0.32 | 1 216 |

`CircleRuntime()` (MonoGameGum/GueDeriving/CircleRuntime.cs:1857-1922) does, beyond the GUE base ctor (GumRuntime/GraphicalUiElement.cs:475, which sets Width/Height = 32): two `RenderableRegistry.Create` calls for the Apos fill and stroke renderables (:1867-1869; each runs `AposShapeRuntime.WireOnPreRender`, a delegate subscription), `SetContainedObject` + parenting the stroke to the fill (:1875-1886), color/radius on both slots, `Width = 32; Height = 32` again (:1899-1900, a second time after the base ctor), gradient seeding `PushGradientStart` (:1905), three Dropshadow setters (:1911-1913), and the stroke size mirror. Measured: full ctor 1.75 µs vs 0.26 µs with `fullInstantiation:false`, so ≈1.5 µs (85%) is the renderable slots and their setup. Per-line split not verified (would need a ctor probe; the sampling profiler below attributes ≈14% of the build to `RenderableRegistry.Create`, but that profiler is biased, see §2).

## 2. Cost tree of one base build (desktop, 92 µs)

Counts from `CostProbe` (CM_COUNT=1, 100 builds), times from removal or from the prototypes:

| Step | Per build | µs | How measured |
|---|---|---|---|
| Object construction (root + 4 children, incl. renderables) | 5 ctors | ≈9.3 | isolated ctor rows above |
| `SetProperty` | 374 calls (309 plain, 65 dotted forwards) | ≈60 (the rest) | base − plan P1 with the same ctors/layout/Forms: 92 − 28 = 64 µs for 374 → 107 sets plus the state work around them |
| …of which no-op sets (value already what the ctor/earlier set left) | 206 of 309 plain | | before/after `TryGetProperty` around each plain set |
| Variable-reference system (`GetReferenceAudience`, `RecordReferenceInput`, `ApplyVariableReferences`, chain/live re-eval) | 834 `GetReferenceAudience` calls, all return None | 3.5–6 (4–6%) | removal, CM_SKIP_REFS, 2×2 runs; saves 864 B/build |
| Per-child "outermost build" ConditionalWeakTable work (`ApplyReferencesOfProjectAwaitingFirstBuild` CWT.Remove + `GumContext.StampBuiltBy` CWT.AddOrUpdate) | 4 children × 2 | 2–3 (3%) | removal, CM_SKIP_CWT; saves 102 B |
| `ObjectFinder.GetElementSave` (uncached) | 76 calls | not isolated | count only |
| `ApplyState` / `AddStates` | 7 / 6 | | count |
| `UpdateLayout(ParentUpdateType,…)` entries | 63 | | count; prototype runs 1 |
| Forms wrap (`new BallGum(visual)`, 4 `GetGraphicalUiElementByName`) | 1 | 3.1 | P3 with vs without wrap |
| Category set (`BallColorCategoryState`: dictionary/LINQ lookup + `ApplyState`, 3 vars) | 1 | 2.5 | isolated row |
| Allocations | | 18 030 B/build (base), 16 505 (P3), 13 752 (floor) | `GC.GetAllocatedBytesForCurrentThread` |

Why the 374 sets exist: `SetVariablesRecursively` (GumRuntime/ElementSaveExtensions.GumRuntime.cs:718-765) applies every standard default state in full to each child (Container 25 vars, Circle ~45, Rectangle ~50), then the component's dotted overrides on top (65 forwards), then the category (3). 206 of the 309 plain sets leave the value unchanged (Dropshadow*, Gradient*Units, Blend, HasDropshadow…); per-name list in `costmodel-desk-counts.txt`.

Sampling profiler: `dotnet-trace` `dotnet-sampled-thread-time` (40 s, `costmodel-tree.txt`) is ~100 Hz and samples at safe points, so it over-weights allocation and lock sites (it put CWT at 16%; removal measured 3%). Used only for structure, not for numbers. Not verified: a per-step µs split of the 60 µs SetProperty block below "plan vs base" (needs an unbiased CPU sampler; ETW kernel sampling needs elevation).

## 3. Work done vs needed

- 107 (instance, variable) values differ from what the constructors set; only 55 of those are ones this component visibly needs (size, position, units, colors, fill, stroke, corner, rotation, visibility). The rest (Gradient X2/Y2/radii, *2 colors) differ from the ctor but are inert with `UseGradient=false`.
- 374 sets are done; 206 change nothing; P1 proves the 107-set plan produces identical results: 270 values compared, including laid-out `AbsoluteLeft/Top/Width/Height`, 0 mismatches.
- Same result on every build of the type: the merged variable list and its apply order, the diff against ctor defaults, the ElementSave lookups (76), the instance→base-type resolution, the reference graph question ("does anything read this?"), and the category/state dictionaries. Only the object graph itself is per build.

## 4. Variable references

- Cost here: 3.5–6 µs desktop (4–6%), 864 B; earlier web work measured 0.13–0.23 ms of 2.30 (6–10%). All 834 checks return None.
- Per-component flag ("this ElementSave and its instance types have no reference rows and nothing reads them"): computed once per ElementSave from `VariableReferenceGraph`, invalidated where the graph already invalidates (hot reload replaces ElementSaves; tool edits rebuild). Stays correct for runtime edits as long as adding a row at runtime clears the flag, which is the same event that invalidates the graph cache today. Saves the full 3.5–6 µs for BallGum.
- Project-wide switch ("no references anywhere"): cheaper check, same saving here, but any one reference anywhere (theming styles are the main use) turns it off for every component, and `ApplyAllVariableReferences` after a runtime style edit must flip it back. Per-component is the one to build; the project switch adds nothing the flag doesn't give.
- Inside the plan design, this cost disappears by construction: the plan records "no audience" per type and skips the checks.

## 5. Redesign, ranked by saving per risk

| # | Idea | Measured saving (desktop) | Risk / user impact | Size |
|---|---|---|---|---|
| 1 | **Per-component-type build plan**: computed once per ElementSave (merged, ordered, diffed against ctor defaults), invalidated on hot reload / element edit; build = create objects, set only differing values through typed setters, one layout | 92 → 26 µs (3.6x), web 2190 → 609 µs (3.6x); P1 with plain SetProperty already 3.2x | Medium. Values identical (verified 270/270). Lost: per-variable `PropertyChanged`/reference reports during build (none have listeners at build), and custom-variable setters on generated runtime classes would need the plan to keep their SetProperty. Plan must key on the ctor defaults of the runtime type, so a user subclass with a different ctor needs its own diff. Hot reload: drop plans on reload. | M–L: plan builder + cache in GumRuntime, typed-setter table per standard (exists as dispatch cases) |
| 2 | **Lighter shape constructors**: drop the duplicate Width/Height = 32, the Dropshadow/gradient seeding when values equal defaults, lazy fill slot; or let the plan construct with `fullInstantiation:false` and create only needed slots | bound: 5 ctors 9.3 µs; a GUE-only ctor is 0.25 µs, so ≤7.5 µs (8% of base, 30–40% of the plan build) | Low–medium: renderable default values must stay identical; covered by existing shape tests | S–M |
| 3 | **Typed category states in the plan** (replace `Categories` dictionary + LINQ `Find` + `ApplyState`) | ≤2.4 µs (category set 2.5 µs for 3 values) | Low | S |
| 4 | **Per-component "no references" flag** (if the plan is not built) | 3.5–6 µs (4–6%) | Low: flag invalidated with the graph cache | S |
| 5 | **Hoist the per-child "outermost build" CWT work** to the real outermost call (children of `SetGraphicalUiElement` each count as outermost because the root does not enter through `ToGraphicalUiElement`, ElementSaveExtensions.GumRuntime.cs:437-447, 586-593) | 2–3 µs (3%) | Low | S |
| 6 | **Forms wrap without name lookups** (plan hands the generated class its instances directly instead of 4 `GetGraphicalUiElementByName`) | ≤3.1 µs | Low; generated code change, so a codegen syntax-version gate | S |

1+2+3+6 projected (not measured together): plan 26 µs − ctors ≤7.5 − category ≤2.4 − wrap ≤3 ≈ 13 µs ≈ 7x desktop; web at that point is past 10x (floor already 10.5x on web). Getting desktop to 10x needs the ctor floor itself below ~5 µs.

## 6. Web confirmation (headless Chrome, interpreted WASM Release, `costmodel-web.txt`)

| Row | r0 µs | r1 µs |
|---|---|---|
| Base | 2169 | 2190 |
| P1 plan SetProperty | 773 | 597 |
| P2 plan typed | 741 | 577 |
| P3 plan typed, no state copy | 693 | 609 |
| P3 without Forms/category | 486 | 354 |
| Floor | 367 | 208 |
| Category set alone | 65 | 36 |

r0 includes interpreter warm-up. Desktop ratio carries over: plan 3.6x on both; the floor gap is larger on web (10.5x vs 7x), so web gains more from the plan's set removal than desktop does.

## 7. Plan A (no skipping) vs plan B (skip constructor-equal values, decided at plan time)

Both are precompiled per type (instance index, setter, already-converted value); no string dispatch for typed entries, no apply-order work, no element lookups per build. `costmodel-desk-planA.txt`.

| Desktop | Sets per build | + Forms + category µs | without Forms/category µs | vs base (92–97) |
|---|---|---|---|---|
| A: every variable once, final merged value | 250 (101 typed, 149 through SetProperty: my typed table lacks Dropshadow*, Gradient*, Blend, HasEvents…) | 40.4–42.9 | 33.6–33.9 | 2.3x |
| A, all typed (bound) | 250 | ≈34–37 | ≈28 | ≈2.6x (typed vs SetProperty measured 0.04 µs/set: P1 vs P2, 2.2 µs over 55 sets) |
| B: only values that differ from the ctor | 107 (55 typed) | 26.5–30.9 | 22.1–22.3 | 3.0–3.6x |

A does not get most of the way: the setters themselves cost ≈0.09 µs each even typed (A−B ≈ 12–14 µs for 143 extra sets), so the 143 constructor-equal sets are ~40% of A's build. B's per-build cost is A's minus a list that is shorter; nothing is read or compared per build.

What keeps B correct (the plan's invalidation key):
- The ElementSave (hot reload replaces it; tool/runtime edits to its states): drop the plan on reload/edit, as for A.
- The runtime type each instance is created as: the diff is against a fresh object from the registered factory, so `RegisterGueInstantiation`/custom runtime types (a ctor that sets other defaults) must clear plans. A plain per-type cache keyed by (ElementSave, factory) covers it.
- Mutable constructor statics (`TextRuntime.DefaultFont`, `DefaultFontSize`, Default width/height statics and similar): changing one after a plan exists would make B skip a set the ctor no longer satisfies. There is no change event today. Options: snapshot those statics in the plan key and compare at build start (a few field reads), or route the statics through setters that clear plans. Not verified: I did not enumerate every mutable ctor static across runtimes; BallGum uses none (no Text).
- A constructor whose defaults are not deterministic (theme/service-dependent) can't be skipped against; such types would run plan A.
What B adds over A: one fresh-instance construction + compare per (type, instance) at plan time, and the ctor-static part of the key. A is the safe fallback for any instance type whose defaults can't be trusted.

Not rebased on main with #8624 (apply order): that only touches the by-name base path (`FillInApplyOrder`, <1% of desktop build in the trace), not the plan rows.
