namespace Gum.Undo;

/// <summary>
/// A view with its own undo history, such as the Tokens tab's per-file history (#9018). While focus is inside it, the
/// head passes it to <see cref="Gum.Managers.IHotkeyManager.PreviewKeyDownAppWide(Gum.Input.GumKeyEventArgs, bool, IUndoTarget?)"/>,
/// so undo and redo step it instead of the selected element's history.
/// </summary>
public interface IUndoTarget
{
    /// <summary>Undoes the target's last step, if any.</summary>
    void PerformUndo();

    /// <summary>Redoes the target's last undone step, if any.</summary>
    void PerformRedo();
}
