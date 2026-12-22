namespace Gum.Undo;

/// <summary>
/// Sent before an undo or redo changes anything. <see cref="UndoStepRestoredMessage"/> always follows.
/// </summary>
public record UndoStepRestoringMessage;
