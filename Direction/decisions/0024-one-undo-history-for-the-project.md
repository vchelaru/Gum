# 0024. One undo history for the project

- **Status:** Accepted
- **Date:** 2026-12-17
- **Deciders:** Victor Chelaru, Claude

## Context

The tool kept one undo history per element and per behavior, picked by the current selection. Undo could
therefore run out of order: after editing A and then B, selecting A and pressing Ctrl+Z undid A's edit,
not the newest one. An edit whose changes were not all in the selected element needed special cases to
attach those changes to some history: cross-element variable changes and project changes attached to the
selected element's next step and were dropped when it had none, a `RequestLock(element)` change recorded
into another history, and a behavior rename rewrote every stored element snapshot. Project-level actions
such as deleting an element (#9327) had no history to go into at all.

## Decision

The project has one time-ordered undo history (`UndoHistory`).

- Each step names a primary target (an element, a behavior, or none for a project-only step). Ctrl+Z
  undoes the newest step whatever is selected, selecting its target first; redo works the same way; any
  new step drops the redo tail. Selection changes are never steps.
- One edit is one step. Everything an undo lock's release records goes into one step: the other elements
  and behaviors it changed are parts of that step, and its cross-element variable changes and project
  changes join it. With no element changed those changes make a project-only step.
- ADR 0016's reason that direct mutation of other elements is safe still holds: only the selected element
  and the elements named for the current lock have baselines.

## Consequences

Undo order matches the order of edits, and the attachment special cases are gone: per-target history
dictionaries, the strategy dispatch on selection, and the behavior-rename snapshot rewrite. Rows in the
History tab name their target. Deleting a screen, component or behavior is a project-only step in this history
(#9327 phase 2), and so are adding and duplicating one (#9348); the deleted object's older steps stay, since only undoing the delete reaches them. The cap of 300 steps now covers the whole
project instead of each element.
