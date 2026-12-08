# Gum — Project Direction

This folder holds the **high-level direction** for Gum: the vision (north star), the
roadmap (priorities over time), open strategic questions, and a log of decisions.

It is the **strategy layer** — *what* we're building and *why*. That is distinct from:

- the **operational guidance** in `CLAUDE.md`, `.claude/agents/`, and `.claude/skills/`,
  which covers *how* to do the work correctly; and
- the **published, user-facing docs** in `docs/` — nothing here ships to users.

## Read this first (after a context clear)

If you are starting or resuming a discussion about Gum's direction, read this README,
then open only the file relevant to the topic. You do not need to load everything at once.

These docs set upstream Gum's priorities. They are not a reason to refuse an explicit request:
an agent asked to do out-of-scope work (a port to a host Gum doesn't target, say) does it, noting the conflict
at most once.

## Files

- **`history.md`** — brief grounding history: where Gum came from. Read-once context; append
  new eras as they happen.
- **`ecosystem.md`** — present-tense snapshot of how Gum grows (partnerships, integrations) and
  the runtimes that define its reach.
- **`vision.md`** — the north star: what Gum is for, who it serves, the principles we hold.
  *Living* — edited in place; git history is the record of how it evolved.
- **`roadmap.md`** — priorities across Now / Next / Later horizons.
  *Living* — revisited regularly; move items between horizons as reality changes.
- **`open-questions.md`** — unresolved strategic questions. When one is resolved, record the
  resolution as an ADR and link it.
- **`decisions/`** — **Architecture Decision Records (ADRs)**: append-only, numbered records
  of significant decisions. See `decisions/README.md`.
- **`ui-decoupling-plan.md`** — the phased UI/logic decoupling plan behind ADR-0003 (Phases 0–4b,
  now largely complete). Living; its Phase 5 "bet" was decided by ADR-0017.
- **`settings-design/`** — the design language for Settings window pages (page and row shape, hints,
  search-ready rules) with the mock and screenshots. Read before building or changing a Settings page.
- **`avalonia-migration/`** — the execution plan for ADR-0017: `README.md` (primary plan),
  `foundation.md` (what is already done on `main`), `coverage-matrix.md` (every Windows-only
  dependency in the tool graph and the phase that removes it), and one `phase-NN-*.md` per
  conversion area. Living. **Start here for any Avalonia / cross-platform editor work.**
- **`multi-gum-service-audit.md`** — state audit and refined design for running several `GumService`
  instances in one process (#6066): inventory of process-wide state, activation-context design,
  milestones, test strategy, open decisions. Living until the epic's ADR is written.
- **`multi-gum-service-ambient-state-scan.md`** — companion to the audit above: scan of shared state
  that is not a Gum static (thread, process, third-party, events), ranked by whether two services
  collide. Source for the unfixed items on #6066; written before #6077 merged, so check a row
  against the code before acting on it.
- **`treeview-wpf-port.md`** — design and progress record for the element tree view's WinForms → WPF
  port (#4228).
- **`skia-hosts.md`** — how to add a Skia-based platform: the GPU-only rule (SkiaGameRendering, no CPU
  path), the one-improvement-per-new-host rule, candidate shared-code improvements, current hosts, and a
  checklist. Living; append to its Log. **Read before adding or reviewing a Skia host.**
- **`unicode-line-breaking.md`** — where text wrapping stands against UAX #14, every Unicode release against
  both wrappers, and the plan to reach and track it (at Unicode 3.0; staying there until demand appears). Living; append to its Log.
- **`texture-edge-bleed.md`** — history and open problems of the load-time texture edge bleed
  (#3691). Living; append to its Log.

## Two lifecycles (why this is a collection, not one doc)

- **Living docs** (`vision`, `roadmap`, `open-questions`) change continuously. Edit them in
  place and rely on git for history.
- **Decisions** are point-in-time. Do **not** rewrite a past decision. If thinking changes,
  add a *new* ADR and mark the old one `Superseded by NNNN`. The trail of reasoning is the value.

## How to maintain

- Date significant changes. Use the real current date (provided in session context) — don't guess.
- Prefer short, direct prose. Link between files rather than duplicating content.
- When a roadmap item or open question is settled by a real decision, write an ADR and link it
  from the source.
- Improvements to *how* we work belong in the relevant skill / agent / `CLAUDE.md`, not here.
