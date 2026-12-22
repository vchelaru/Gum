using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.Editing;
using Gum.Undo;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Gum.Services;

/// <summary>
/// The tool's <see cref="IExposedNameSync"/>: also records the changes in inheriting elements for undo and saves each of
/// those elements once. The edited element is covered by the caller's undo lock and save, so the caller of
/// <see cref="Sync"/> must hold a lock.
/// </summary>
public class UndoableExposedNameSync : IExposedNameSync
{
    private readonly ExposedNameSync _sync;
    // Lazy: the undo manager's own dependencies reach edits that use this.
    private readonly Lazy<IUndoManager> _undoManager;
    private readonly Lazy<IFileCommands> _fileCommands;

    public UndoableExposedNameSync(Lazy<IUndoManager> undoManager, Lazy<IFileCommands> fileCommands)
    {
        _sync = new ExposedNameSync();
        _undoManager = undoManager;
        _fileCommands = fileCommands;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ExposedNameChange> Sync(ElementSave element)
    {
        IReadOnlyList<ExposedNameChange> changes = _sync.Sync(element);
        List<ExposedNameChange> inherited = changes.Where(change => change.Element != element).ToList();
        if (inherited.Count > 0)
        {
            _undoManager.Value.RecordCrossElementVariableChanges(inherited.Select(ToUndoChange).ToList());
            foreach (ElementSave changed in inherited.Select(change => change.Element).Distinct())
            {
                _fileCommands.Value.TryAutoSaveElement(changed);
            }
        }
        return changes;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ExposedNameChange> SyncState(ElementSave element, StateSave state) => _sync.SyncState(element, state);

    private static CrossElementVariableChange ToUndoChange(ExposedNameChange change)
    {
        CrossElementVariableChange undoChange = CrossElementVariableChange.CaptureBefore(change.Element, change.State, change.Variable);
        undoChange.Before!.ExposedAsName = change.OldName;
        undoChange.CaptureAfter(change.Variable);
        return undoChange;
    }
}
