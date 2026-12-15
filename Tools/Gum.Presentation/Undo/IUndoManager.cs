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
    ElementHistory? CurrentElementHistory { get; }
    BehaviorHistory? CurrentBehaviorHistory { get; }

    event EventHandler<UndoOperationEventArgs> UndosChanged;

    void RecordUndo();

    void BroadcastUndosChanged();

    UndoLock RequestLock();

    /// <summary>
    /// As <see cref="RequestLock()"/>, for a change made to <paramref name="element"/> while it is
    /// not necessarily the selected element (a tree drop into another element, say). The change
    /// records in that element's own history when the lock is released. Must be requested before
    /// the element is changed. For the selected element this is the same as a plain lock.
    /// </summary>
    UndoLock RequestLock(ElementSave element);

    void ClearAll();

    /// <summary>Frees a deleted element's history.</summary>
    void DiscardHistory(ElementSave element);

    /// <summary>Frees a deleted behavior's history.</summary>
    void DiscardHistory(BehaviorSave behavior);

    /// <summary>
    /// Reacts to a project load. Reopening the file that was already open (an import or Add Forms
    /// saves and reopens the project) keeps the history of every element and behavior the reload
    /// left unchanged, moved onto the reloaded objects; anything else clears all history.
    /// </summary>
    void HandleProjectLoaded(GumProjectSave project);

    void RecordState();
    void RecordBehaviorState();
    /// <summary>
    /// Records the current state of a specific behavior for undo purposes, bypassing the
    /// undo lock. Use this when the caller is already inside an undo lock but must capture
    /// the pre-change state (for example, during drag+drop operations targeting a behavior
    /// that may not be the currently selected one).
    /// </summary>
    void RecordBehaviorState(BehaviorSave behavior);
    void RecordBehaviorUndo();

    void ApplyUndoSnapshotToElement(UndoSnapshot undoSnapshot, ElementSave toApplyTo, bool propagateNameChanges);

    /// <summary>
    /// Records variable changes made on OTHER elements as part of the selected element's current edit,
    /// so undoing that edit reverses them and redoing it re-applies them. Call while holding the
    /// <see cref="RequestLock()"/> that brackets the edit; the changes attach to the action recorded
    /// when the lock is released. Ignored when no lock is held. See ADR 0016.
    /// </summary>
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

    void RecordCrossElementVariableChanges(IEnumerable<CrossElementVariableChange> changes);

    /// <summary>
    /// As <see cref="RecordCrossElementVariableChanges"/>, but the changes make an action of the selected element
    /// even when that element itself did not change, so a change that touches only other elements (a design token
    /// re-bake) is still one undo step. Ignored when no lock is held or nothing is selected.
    /// </summary>
    void RecordCrossElementVariableChangesAsAction(IEnumerable<CrossElementVariableChange> changes);

    /// <summary>
    /// Notes that the selected element's animation was renamed, so undoing the action recorded when the
    /// held <see cref="RequestLock()"/> is released renames the other elements' keyframes that play it
    /// back, and redo renames them forward again. Ignored when no lock is held.
    /// </summary>
    void RecordAnimationRename(string oldName, string newName);

    /// <summary>
    /// Notes a change to the project (not to an element) made under the held <see cref="RequestLock()"/>, so undoing the
    /// action recorded when the lock is released runs <paramref name="undo"/> and redoing it runs <paramref name="redo"/>.
    /// Ignored when no lock is held.
    /// </summary>
    void RecordProjectChange(System.Action undo, System.Action redo);

    void PerformUndo();

    void PerformRedo();

    bool CanUndo();
    bool CanRedo();
}
