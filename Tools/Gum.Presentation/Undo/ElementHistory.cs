using System.Collections.Generic;
using Gum.DataTypes;

namespace Gum.Undo;

public class HistoryAction
{
    public required UndoSnapshot UndoState { get; set; }

    /// <summary>Null when the action has nothing to redo.</summary>
    public UndoSnapshot? RedoState { get; set; }

    /// <summary>
    /// Variable changes on OTHER elements made by this action (e.g. deleting a state removes the
    /// variables that set it elsewhere). Null when this action has none. Undo reverses each entry;
    /// redo re-applies it. See ADR 0016.
    /// </summary>
    public List<CrossElementVariableChange>? CrossElementVariableChanges { get; set; }

    /// <summary>
    /// Animation renames this action made, whose references in other elements undo and redo re-point
    /// by running the rename again. Null when this action has none.
    /// </summary>
    public List<CrossElementAnimationRename>? AnimationRenames { get; set; }

    /// <summary>
    /// Changes this action made to the project (not to an element), such as a token file added to the .gumx. Undo runs
    /// each one's undo in reverse order; redo runs each one's redo. Null when this action has none.
    /// </summary>
    public List<ProjectUndoChange>? ProjectChanges { get; set; }

    /// <summary>
    /// The History tab's text for this action, set when the action is recorded and refreshed when its
    /// history's snapshots are rewritten, so listing the history does not re-diff every action.
    /// </summary>
    public string Description { get; set; } = string.Empty;

    public override string ToString()
    {
        return $"Undo:{UndoState}";
    }
}

/// <summary>A change to the project an undo step reverses and redoes, as a pair of callbacks.</summary>
/// <param name="Undo">Reverses the change.</param>
/// <param name="Redo">Makes the change again.</param>
public record ProjectUndoChange(System.Action Undo, System.Action Redo);

public class ElementHistory
{
    /// <summary>The most actions an element or behavior history keeps; recording past it drops the oldest.</summary>
    public const int MaxActions = 300;

    /// <summary>The element as it was before the first undo from the end of the history; null until then.</summary>
    public ElementSave? FinalState { get; set; }

    /// <summary>
    /// A list of actions for the current element, where the most recent action is at the end of the list.
    /// </summary>
    public List<HistoryAction> Actions { get; set; } = new List<HistoryAction>();

    /// <summary>
    /// The index of the next undo to perform. If this is -1, then there are no undos to perform.
    /// Note that this means that the next redo to perform is at UndoIndex + 1.
    /// </summary>
    public int UndoIndex { get; set; } = -1;
}
