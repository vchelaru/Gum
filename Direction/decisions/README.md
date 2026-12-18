# Decision Records (ADRs)

An **Architecture Decision Record (ADR)** captures one significant decision: the context that
forced it, the decision made, and the consequences. ADRs are **append-only** — once accepted, a
record is not rewritten. If a decision is reversed or changed, write a *new* ADR and mark this
one `Superseded by NNNN`.

This convention exists so the *reasoning* behind direction survives context clears, the passage
of time, and new collaborators — you can always answer "why is it this way?" without
re-litigating it.

## Conventions

- Filename: `NNNN-short-kebab-title.md`, zero-padded and sequential (`0001-…`, `0002-…`).
- Copy `0000-template.md` to start a new record.
- Status flow: `Proposed` → `Accepted` → optionally `Superseded by NNNN` / `Deprecated`.
- One decision per ADR. Small and focused beats comprehensive.

## Index

| #    | Title                                            | Status   | Date       |
|------|--------------------------------------------------|----------|------------|
| [0001](0001-track-direction-in-checked-in-markdown.md) | Track project direction in checked-in Markdown | Accepted | 2026-06-20 |
| [0002](0002-target-code-first-frameworks-not-engines.md) | Target code-first C# frameworks, not full engines | Accepted | 2026-06-20 |
| [0003](0003-decouple-tool-ui-from-logic.md) | Decouple the Gum tool's UI from its application logic | Accepted | 2026-06-20 |
| [0004](0004-viewmodels-expose-neutral-presentation-state.md) | ViewModels expose resolved display state in neutral types | Accepted | 2026-06-20 |
| [0005](0005-headless-presentation-assembly.md) | Home for the headless presentation layer: a dedicated `Gum.Presentation` assembly | Accepted | 2026-06-24 |
| [0006](0006-runtimes-declare-capabilities-through-igumservice.md) | Runtimes declare platform capabilities through `IGumService` | Accepted | 2026-07-10 |
| [0007](0007-converge-skia-property-dispatch.md) | Converge the Skia property dispatcher via runtime-type-first dispatch | Accepted | 2026-07-13 |
| [0008](0008-sequence-runtime-dispatch-convergence.md) | Sequence the runtime-type-first dispatch convergence: parity, then redispatch, then converge | Accepted | 2026-07-13 |
| [0009](0009-converge-text-dispatch-onto-textruntime.md) | Converge Text's SetProperty dispatch onto TextRuntime, phased by risk | Accepted | 2026-07-15 |
| [0010](0010-converge-skia-text-dispatch-onto-textruntime.md) | Converge Skia's Text dispatch onto TextRuntime, without merging the two dispatcher files | Accepted | 2026-07-16 |
| [0011](0011-route-skia-sprite-nineslice-container-polygon-dispatch.md) | Route Skia's Sprite/NineSlice/Container/Polygon dispatch through their Runtimes | Accepted | 2026-07-29 |
| [0012](0012-converge-backends-on-one-shared-render-walk.md) | Converge every backend on one shared render walk, including render-target bakes | Accepted | 2026-07-31 |
| [0013](0013-adopt-json-project-format-for-native-aot.md) | Adopt JSON as an AOT-safe project file format, phased in alongside XML | Accepted | 2026-07-31 |
| [0014](0014-clarify-engine-scope-cost-to-integrate-not-owns-ui.md) | Clarify the engine-scope boundary: cost-to-integrate, not "ships its own UI" | Accepted | 2026-09-04 |
| [0015](0015-treat-dispatcher-merge-as-incremental-goal.md) | Treat the Skia/core dispatcher merge as an incremental long-term goal, not a rejected option | Accepted | 2026-09-04 |
| [0016](0016-cross-element-undo-transactions-for-cascading-deletes.md) | Cross-element undo transactions for cascading deletes | Accepted | 2026-09-09 |
| [0017](0017-commit-to-avalonia-full-cutover.md) | Commit to a full Avalonia cutover for the Gum tool | Accepted | 2026-09-09 |
| [0018](0018-external-wpf-plugins-break-at-avalonia-cutover.md) | External WPF plugins break at the Avalonia cutover, with notice | Accepted | 2026-09-10 |
| [0019](0019-end-to-end-regression-suite.md) | An end-to-end regression suite, run per PR and nightly | Accepted | 2026-09-28 |
| [0020](0020-bring-unity-and-godot-into-scope.md) | Bring Unity and Godot into scope, and widen the mission beyond UI-less frameworks | Accepted | 2026-09-30 |
| [0021](0021-converge-sprite-nineslice-container-polygon-dispatch.md) | Converge Sprite/NineSlice/Container/Polygon dispatch onto their Runtimes, smallest-first | Accepted | 2026-07-16 |
| [0022](0022-reactive-variable-references-within-a-component.md) | Re-evaluate variable references live, within one component | Accepted | 2026-10-05 |
| [0023](0023-ui-performance-direction.md) | UI performance direction: sub-millisecond full redraw, drawn straight to the back buffer | Accepted | 2026-11-15 |
| [0024](0024-one-undo-history-for-the-project.md) | One undo history for the project | Accepted | 2026-12-17 |
