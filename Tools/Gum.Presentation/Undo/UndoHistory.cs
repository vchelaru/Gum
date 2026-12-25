using System.Collections.Generic;
using System.Linq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;

namespace Gum.Undo;

/// <summary>
/// One undo step of the project's history. Its target is an element (<see cref="Element"/>), a behavior
/// (<see cref="Behavior"/>), or neither for a project-only step; undo and redo select the target before applying.
/// </summary>
public class HistoryAction
{
    /// <summary>The element the step changed; null for a behavior or project-only step.</summary>
    public ElementSave? Element { get; set; }

    /// <summary>The behavior the step changed; null for an element or project-only step.</summary>
    public BehaviorSave? Behavior { get; set; }

    /// <summary>What undo restores on <see cref="Element"/>; null for a behavior or project-only step.</summary>
    public UndoSnapshot? UndoState { get; set; }

    /// <summary>What redo restores on <see cref="Element"/>; null for a behavior or project-only step.</summary>
    public UndoSnapshot? RedoState { get; set; }

    /// <summary>A whole copy of <see cref="Behavior"/> as undo restores it; null unless this is a behavior step.</summary>
    public BehaviorSave? BehaviorUndoState { get; set; }

    /// <summary>A whole copy of <see cref="Behavior"/> as redo restores it; null unless this is a behavior step.</summary>
    public BehaviorSave? BehaviorRedoState { get; set; }

    /// <summary>
    /// The category and state selected before the edit of <see cref="Behavior"/>, which undo and redo select again; both
    /// null when neither was or this is no behavior step.
    /// </summary>
    public (string? CategoryName, string? StateName) BehaviorStateBeforeEdit { get; set; }

    /// <summary>
    /// The category and state selected once the edit of <see cref="Behavior"/> was done, selected when the restored
    /// behavior does not have <see cref="BehaviorStateBeforeEdit"/>.
    /// </summary>
    public (string? CategoryName, string? StateName) BehaviorStateAfterEdit { get; set; }

    /// <summary>
    /// The other elements and behaviors the same edit changed, each with its own target and snapshots, undone and redone
    /// with this step. Null when the edit changed only <see cref="Element"/> or <see cref="Behavior"/>.
    /// </summary>
    public List<HistoryAction>? Parts { get; set; }

    /// <summary>
    /// Whether <see cref="Element"/> changed only because an element it inherits from did. Undo and redo then tell plugins
    /// about the base's instances alone, as the edit itself did.
    /// </summary>
    public bool FollowsBase { get; set; }

    /// <summary>
    /// Whether the animation file of <see cref="Element"/> changed on disk since the step was recorded. Undo and redo then
    /// match its animations one by one (<see cref="AnimationStepReplay"/>) instead of writing the snapshot's.
    /// </summary>
    public bool AnimationsChangedOnDisk { get; set; }

    /// <summary>This step and its <see cref="Parts"/>.</summary>
    public IEnumerable<HistoryAction> SelfAndParts
    {
        get
        {
            yield return this;
            foreach (HistoryAction part in Parts ?? new List<HistoryAction>())
            {
                yield return part;
            }
        }
    }

    /// <summary>The History tab's text: <see cref="Description"/>, then a line naming each part and its change.</summary>
    public string DisplayDescription => Parts == null
        ? Description
        : Description + string.Concat(Parts.Select(part => $"\n    {part.TargetName}: {part.Description}"));

    /// <summary>
    /// The inheriting elements the edit reached without changing them, such as one with its own instance of an added name.
    /// Undo and redo leave them alone.
    /// </summary>
    public IReadOnlyList<ElementSave> UnchangedInheritingElements { get; set; } = System.Array.Empty<ElementSave>();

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
    /// snapshots are rewritten, so listing the history does not re-diff every action.
    /// </summary>
    public string Description { get; set; } = string.Empty;

    /// <summary>What the History tab names the step's target by: the element's or behavior's current name, else "Project".</summary>
    public string TargetName => Element?.Name ?? Behavior?.Name ?? "Project";

    public override string ToString() => $"{TargetName}: {DisplayDescription}";
}

/// <summary>A change to the project an undo step reverses and redoes, as a pair of callbacks.</summary>
/// <param name="Undo">Reverses the change.</param>
/// <param name="Redo">Makes the change again.</param>
/// <param name="Description">The History tab's text for the change, such as <c>Delete component: Card</c>; null for none.</param>
/// <param name="WhyCannotApply">
/// Given true for undo and false for redo, and the elements the same step restores, why the project no longer allows the
/// change, or null when it does. Null for a change that always applies.
/// </param>
/// <param name="Targets">The elements and behaviors the callbacks act on, kept current across reloads; null for none.</param>
public record ProjectUndoChange(System.Action Undo, System.Action Redo, string? Description = null,
    System.Func<bool, IReadOnlyCollection<ElementSave>, string?>? WhyCannotApply = null, ProjectChangeTargets? Targets = null);

/// <summary>
/// The elements and behaviors a <see cref="ProjectUndoChange"/> acts on. Its callbacks read them from here, because a
/// reload that leaves one's contents as they were puts the reloaded object in its place.
/// </summary>
public class ProjectChangeTargets
{
    /// <param name="elements">The elements the change acts on.</param>
    /// <param name="behaviors">The behaviors the change acts on.</param>
    /// <param name="isDelete">Whether the change takes the targets out of the project; false when it adds them.</param>
    public ProjectChangeTargets(IEnumerable<ElementSave> elements, IEnumerable<BehaviorSave> behaviors, bool isDelete)
    {
        IsDelete = isDelete;
        Elements = elements.ToList();
        Behaviors = behaviors.ToList();
    }

    /// <summary>Whether undo puts the targets back in the project; false when redo does.</summary>
    public bool IsDelete { get; }

    public IReadOnlyList<ElementSave> Elements { get; private set; }

    public IReadOnlyList<BehaviorSave> Behaviors { get; private set; }

    /// <summary>The elements, then the behaviors.</summary>
    public IEnumerable<object> All => Elements.Concat<object>(Behaviors);

    /// <summary>Replaces each target with its match; one without a match stays.</summary>
    public void Move(System.Func<ElementSave, ElementSave?> elementMatch, System.Func<BehaviorSave, BehaviorSave?> behaviorMatch)
    {
        Elements = Elements.Select(element => elementMatch(element) ?? element).ToList();
        Behaviors = Behaviors.Select(behavior => behaviorMatch(behavior) ?? behavior).ToList();
    }
}

/// <summary>The project's one undo history: every step in the order it was recorded.</summary>
public class UndoHistory
{
    /// <summary>The most actions the history keeps; recording past it drops the oldest.</summary>
    public const int MaxActions = 300;

    /// <summary>The steps, the most recent at the end.</summary>
    public List<HistoryAction> Actions { get; } = new List<HistoryAction>();

    /// <summary>
    /// The index of the next undo to perform. If this is -1, then there are no undos to perform.
    /// Note that this means that the next redo to perform is at UndoIndex + 1.
    /// </summary>
    public int UndoIndex { get; set; } = -1;

    /// <summary>Appends a step after the current position, dropping the redo tail and, past <see cref="MaxActions"/>, the oldest step.</summary>
    public void Append(HistoryAction action)
    {
        Actions.RemoveRange(UndoIndex + 1, Actions.Count - (UndoIndex + 1));
        Actions.Add(action);
        if (Actions.Count > MaxActions)
        {
            Actions.RemoveRange(0, Actions.Count - MaxActions);
        }
        UndoIndex = Actions.Count - 1;
    }

    /// <summary>Removes every step <paramref name="shouldRemove"/> matches, keeping <see cref="UndoIndex"/> on the same applied step.</summary>
    public void RemoveAll(System.Predicate<HistoryAction> shouldRemove)
    {
        for (int i = Actions.Count - 1; i >= 0; i--)
        {
            if (!shouldRemove(Actions[i]))
            {
                continue;
            }
            Actions.RemoveAt(i);
            if (i <= UndoIndex)
            {
                UndoIndex--;
            }
        }
    }

    /// <summary>Every step and part with the index of the step it belongs to, oldest first.</summary>
    public IEnumerable<(int Index, HistoryAction Part)> IndexedParts() =>
        Actions.SelectMany((action, index) => action.SelfAndParts.Select(part => (index, part)));

    /// <summary>Removes every step.</summary>
    public void Clear()
    {
        Actions.Clear();
        UndoIndex = -1;
    }
}
