using System;

namespace Gum.Undo;

/// <summary>
/// Which history Edit > Undo, Edit > Redo and the History tab act on (#9018): the selected element's, or the
/// <see cref="IUndoTarget"/> of the view that last held focus, such as the Tokens tab. The head sets
/// <see cref="ActiveTarget"/> as focus moves; a menu or the History tab taking focus leaves it, so they act on the history
/// the user was in.
/// </summary>
public interface IUndoContext
{
    /// <summary>The view history in use; null for the selected element's.</summary>
    IUndoTarget? ActiveTarget { get; set; }

    /// <summary>Raised when <see cref="ActiveTarget"/> changes or its history does.</summary>
    event Action? Changed;

    /// <summary>Whether the history in use has a step to undo.</summary>
    bool CanUndo();

    /// <summary>Whether the history in use has a step to redo.</summary>
    bool CanRedo();

    /// <summary>Undoes a step of the history in use.</summary>
    void PerformUndo();

    /// <summary>Redoes a step of the history in use.</summary>
    void PerformRedo();
}

/// <inheritdoc/>
public class UndoContext : IUndoContext
{
    private readonly IUndoManager _undoManager;
    private IUndoTarget? _activeTarget;

    /// <summary>Creates the context over the element history.</summary>
    public UndoContext(IUndoManager undoManager)
    {
        _undoManager = undoManager;
    }

    /// <inheritdoc/>
    public event Action? Changed;

    /// <inheritdoc/>
    public IUndoTarget? ActiveTarget
    {
        get => _activeTarget;
        set
        {
            if (ReferenceEquals(_activeTarget, value))
            {
                return;
            }
            if (_activeTarget != null)
            {
                _activeTarget.HistoryChanged -= RaiseChanged;
            }
            _activeTarget = value;
            if (_activeTarget != null)
            {
                _activeTarget.HistoryChanged += RaiseChanged;
            }
            RaiseChanged();
        }
    }

    /// <inheritdoc/>
    public bool CanUndo() => _activeTarget?.CanUndo ?? _undoManager.CanUndo();

    /// <inheritdoc/>
    public bool CanRedo() => _activeTarget?.CanRedo ?? _undoManager.CanRedo();

    /// <inheritdoc/>
    public void PerformUndo()
    {
        if (_activeTarget != null)
        {
            _activeTarget.PerformUndo();
        }
        else
        {
            _undoManager.PerformUndo();
        }
    }

    /// <inheritdoc/>
    public void PerformRedo()
    {
        if (_activeTarget != null)
        {
            _activeTarget.PerformRedo();
        }
        else
        {
            _undoManager.PerformRedo();
        }
    }

    private void RaiseChanged() => Changed?.Invoke();
}
