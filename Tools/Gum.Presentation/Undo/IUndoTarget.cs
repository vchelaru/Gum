using System;
using System.Collections.Generic;

namespace Gum.Undo;

/// <summary>
/// A view with its own undo history, such as the Tokens tab's per-file history (#9018). While focus is inside it, the
/// head passes it to <see cref="Gum.Managers.IHotkeyManager.PreviewKeyDownAppWide(Gum.Input.GumKeyEventArgs, bool, IUndoTarget?)"/>,
/// so undo and redo step it instead of the selected element's history, and <see cref="IUndoContext"/> points Edit > Undo
/// and the History tab at it.
/// </summary>
public interface IUndoTarget
{
    /// <summary>Undoes the target's last step, if any.</summary>
    void PerformUndo();

    /// <summary>Redoes the target's last undone step, if any.</summary>
    void PerformRedo();

    /// <summary>Whether there is a step to undo.</summary>
    bool CanUndo { get; }

    /// <summary>Whether there is a step to redo.</summary>
    bool CanRedo { get; }

    /// <summary>What the History tab names above the steps, such as the token file.</summary>
    string? HistoryName { get; }

    /// <summary>The steps as the History tab lists them, oldest first.</summary>
    IReadOnlyList<string> HistoryItems { get; }

    /// <summary>The index in <see cref="HistoryItems"/> of the last applied step; -1 when none is.</summary>
    int UndoIndex { get; }

    /// <summary>Raised when a step is added, undone or redone, or the history is replaced.</summary>
    event Action? HistoryChanged;
}
