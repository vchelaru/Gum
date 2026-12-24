using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Gum.Undo;
public interface IUndoManager
{
    /// <summary>The project's one undo history, every element, behavior and project-only step in the order recorded.</summary>
    UndoHistory History { get; }

    event EventHandler<UndoOperationEventArgs> UndosChanged;

    /// <summary>Records a step for each element and behavior that changed since its baseline. A no-op while locks are held.</summary>
    void RecordUndo();

    /// <summary>
    /// When the edit in progress added a state or set a value in one of <paramref name="element"/>'s categories, sets every
    /// variable that category's states are missing, so they are saved and undone with the edit. Recording a step
    /// does this too; a save calls it because some edits save before they record. Does nothing for an element with
    /// no baseline and while an undo or redo applies.
    /// </summary>
    void CompleteEditedCategories(ElementSave element);

    void BroadcastUndosChanged();

    UndoLock RequestLock();

    /// <summary>
    /// As <see cref="RequestLock()"/>, for a change made to <paramref name="element"/> while it is
    /// not necessarily the selected element (a tree drop into another element, say). The change
    /// records as a step of that element when the lock is released. Must be requested before
    /// the element is changed. For the selected element this is a plain lock whose change still records when
    /// the selection moves to another element before the lock is released.
    /// </summary>
    UndoLock RequestLock(ElementSave element);

    /// <summary>
    /// Makes every element that inherits from <paramref name="container"/>, at any depth, part of the step the held lock
    /// records, so undo and redo restore each one's exact instance order and values. Call it before a change to the
    /// container's instances reaches them; the inheritance plugin follows the container with no undo record of its own.
    /// Such an element never heads the step. Ignored when no lock is held.
    /// </summary>
    void IncludeInheritingElements(ElementSave container);

    /// <summary>
    /// As <see cref="IncludeInheritingElements"/>, for <paramref name="elements"/>: the ones an edit of another element is
    /// about to change. Call it before they change.
    /// </summary>
    void IncludeDependentElements(IEnumerable<ElementSave> elements);

    /// <summary>
    /// The elements the undo or redo in progress restores, with those its edit reached without changing them; null when
    /// none is applying. A reaction that changes other
    /// elements must leave these alone: they get back exactly what they had.
    /// </summary>
    IReadOnlyCollection<ElementSave>? ElementsBeingRestored { get; }

    /// <summary>
    /// A copy of <paramref name="element"/> as it was before the edit in progress, or null when the next step does not
    /// cover it or an undo or redo is applying. Never change it.
    /// </summary>
    ElementSave? GetElementBeforeEdit(ElementSave element);

    void ClearAll();

    /// <summary>
    /// Reacts to a project load. Reopening the file that was already open (an import or Add Forms
    /// saves and reopens the project) keeps the steps of every element and behavior the reload
    /// left unchanged, moved onto the reloaded objects; anything else clears all history.
    /// </summary>
    void HandleProjectLoaded(GumProjectSave project);

    /// <summary>
    /// Reacts to an element's file having been read again. When its contents are what the history left them as, the
    /// element's steps move onto the reloaded object; otherwise undo and redo skip them.
    /// </summary>
    void HandleElementReloaded(ElementSave reloaded);

    /// <summary>
    /// Reacts to the animation file of <paramref name="element"/> having changed on disk, once it was read again. The change
    /// is not an edit, so the next step starts from the animations as they are now, and undoing or redoing the element's
    /// steps so far leaves it alone.
    /// </summary>
    void HandleAnimationsChangedOnDisk(ElementSave element);

    /// <summary>
    /// Reacts to a behavior's file having been read again, as <see cref="HandleElementReloaded"/> does for an element.
    /// </summary>
    void HandleBehaviorReloaded(BehaviorSave reloaded);

    /// <summary>Records the selected element's and behavior's baselines, which the next record compares against.</summary>
    void RecordState();
    /// <summary>
    /// Records the current state of a specific behavior for undo purposes, bypassing the
    /// undo lock. Use this when the caller is already inside an undo lock but must capture
    /// the pre-change state (for example, during drag+drop operations targeting a behavior
    /// that may not be the currently selected one).
    /// </summary>
    void RecordBehaviorState(BehaviorSave behavior);

    void ApplyUndoSnapshotToElement(UndoSnapshot undoSnapshot, ElementSave toApplyTo, bool propagateNameChanges);

    /// <summary>
    /// Brings every undo and redo snapshot of the changed elements up to date with values written outside
    /// an undoable edit (a reference re-evaluated after a reload from disk). The history stays; undoing an
    /// earlier edit no longer restores the replaced value. No history entry is added.
    /// </summary>
    void RebaseStoredValues(IReadOnlyList<StoredValueChange> changes);

    /// <summary>
    /// Writes <paramref name="newReference"/> over <paramref name="oldReference"/> (<c>{Design:colors.primary}</c>) in the
    /// token rows and BBCode tags of every snapshot of every element, so undoing or redoing an older edit after a token was
    /// renamed or moved keeps the new name (#9018). No history entry is added.
    /// </summary>
    void RewriteTokenReferenceInSnapshots(string oldReference, string newReference);

    /// <summary>
    /// Records variable changes made on OTHER elements as part of the current edit, so undoing that edit reverses them
    /// and redoing it re-applies them. Call while holding the <see cref="RequestLock()"/> that brackets the edit; the
    /// changes join the first element step recorded when the lock is released, or, with none, make a project-only step
    /// when any of them changed something. Ignored when no lock is held. See ADR 0016.
    /// </summary>
    void RecordCrossElementVariableChanges(IEnumerable<CrossElementVariableChange> changes);

    /// <summary>
    /// Notes that the selected element's animation was renamed, so undoing the action recorded when the
    /// held <see cref="RequestLock()"/> is released renames the other elements' keyframes that play it
    /// back, and redo renames them forward again. Ignored when no lock is held.
    /// </summary>
    void RecordAnimationRename(string oldName, string newName);

    /// <summary>
    /// Notes a change to the project (not to an element) made under the held <see cref="RequestLock()"/>, so undoing the
    /// step recorded when the lock is released runs <paramref name="undo"/> and redoing it runs <paramref name="redo"/>. With no
    /// element changed it is a project-only step. Ignored when no lock is held.
    /// </summary>
    void RecordProjectChange(System.Action undo, System.Action redo);

    /// <summary>
    /// As <see cref="RecordProjectChange(System.Action, System.Action)"/>, with <paramref name="description"/> as the
    /// History tab's text for the change (<c>Delete component: Card</c>). Before the step is undone (argument true) or
    /// redone, <paramref name="whyCannotApply"/> may return why the project no longer allows it; the step then changes
    /// nothing, stays where it is, and the reason goes to Output.
    /// </summary>
    void RecordProjectChange(System.Action undo, System.Action redo, string description, System.Func<bool, string?> whyCannotApply);

    /// <summary>
    /// As <see cref="RecordProjectChange(System.Action, System.Action, string, System.Func{bool, string?})"/>, for a change
    /// whose callbacks act on <paramref name="targets"/>, which follow a reload that left them as they were.
    /// <paramref name="whyCannotApply"/> also gets the elements the same step restores.
    /// </summary>
    void RecordProjectChange(System.Action undo, System.Action redo, string description,
        System.Func<bool, IReadOnlyCollection<ElementSave>, string?> whyCannotApply,
        ProjectChangeTargets targets);

    /// <summary>
    /// Holds a canvas gesture that has changed the project and not recorded it yet (an arrow key still down, a drag with
    /// the button down). Anything that starts another action runs <paramref name="finish"/> first, so the gesture is a
    /// step of its own. Replaces the gesture held before. The gesture releases its hold while it writes, or a lock its
    /// own edit takes would finish it.
    /// </summary>
    /// <param name="name">What the log calls the gesture.</param>
    /// <param name="finish">Saves the gesture's result and records its step. Runs at most once.</param>
    /// <param name="drop">Ends the gesture so that nothing later, such as the button's release, saves or records it.</param>
    void HoldOpenGesture(string name, System.Action finish, System.Action drop);

    /// <summary>Lets go of the held gesture without finishing it.</summary>
    void ReleaseOpenGesture();

    /// <summary>
    /// Finishes the held gesture, if there is one. Undo, redo and <see cref="RequestLock()"/> do this themselves; call it
    /// before anything else that must see the gesture's result, such as a selection change or a save. Does nothing while
    /// a lock is held or a step applies.
    /// </summary>
    /// <param name="reason">What ends the gesture, for the log.</param>
    void FinishOpenGesture(string reason);

    /// <summary>
    /// Drops the held gesture, if there is one, without saving or recording it. Call it before a reload from disk
    /// replaces what the gesture edits: finishing it would save the replaced object over the file.
    /// </summary>
    /// <param name="reason">What ends the gesture, for the log.</param>
    void DropOpenGesture(string reason);

    void PerformUndo();

    void PerformRedo();

    bool CanUndo();
    bool CanRedo();
}
