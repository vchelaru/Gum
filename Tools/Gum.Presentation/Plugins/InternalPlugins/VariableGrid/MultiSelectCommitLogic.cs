using Gum.Diagnostics;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Managers;
using Gum.PropertyGridHelpers;
using Gum.Undo;
using System;
using System.Collections.Generic;
using System.Linq;
using WpfDataUi.DataTypes;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// Owns the batch-level side effects of a multi-select edit: one undo record and one structural
/// refresh per commit, instead of one per selected instance.
/// </summary>
public interface IMultiSelectCommitLogic
{
    /// <summary>
    /// Wires <paramref name="member"/> so its wrapped rows defer refresh/undo to the batch, and the
    /// batch performs them once after every row has been set.
    /// </summary>
    void Attach(MultiSelectInstanceMember member);
}

/// <inheritdoc cref="IMultiSelectCommitLogic"/>
public class MultiSelectCommitLogic : IMultiSelectCommitLogic
{
    private readonly IUndoManager _undoManager;
    private readonly ISetVariableLogic _setVariableLogic;
    private readonly IPluginManager _pluginManager;
    private readonly IFileCommands _fileCommands;
    private readonly IVariableReferenceLogic _variableReferenceLogic;

    /// <summary>Creates the logic over the undo manager and the set logic that decides refreshes.</summary>
    public MultiSelectCommitLogic(IUndoManager undoManager, ISetVariableLogic setVariableLogic,
        IPluginManager pluginManager, IFileCommands fileCommands, IVariableReferenceLogic variableReferenceLogic)
    {
        _undoManager = undoManager;
        _setVariableLogic = setVariableLogic;
        _pluginManager = pluginManager;
        _fileCommands = fileCommands;
        _variableReferenceLogic = variableReferenceLogic;
    }

    /// <inheritdoc/>
    public void Attach(MultiSelectInstanceMember member)
    {
        foreach (StateReferencingInstanceMember row in member.InstanceMembers.OfType<StateReferencingInstanceMember>())
        {
            row.IsCallingRefresh = false;
        }

        IDisposable? batch = null;
        IDisposable? fileCopyBatch = null;

        ToolLog.Scope commitLog = default;
        member.BeforeMultiSet += (args) =>
        {
            commitLog = ToolLog.Begin("MultiSelectCommit", count: member.InstanceMembers.Count(), detail: args.CommitType.ToString());
            // Only lock for Full commits to avoid locking during intermediate changes (like dragging sliders)
            if (args.CommitType == SetPropertyCommitType.Full)
            {
                batch = BeginBatch(_undoManager, _pluginManager, _fileCommands, _variableReferenceLogic);
                fileCopyBatch = _setVariableLogic.BeginFileCopyBatch();
            }
        };

        member.AfterMultiSet += (args) =>
        {
            fileCopyBatch?.Dispose();
            fileCopyBatch = null;
            // Disposing records the batch's one undo step.
            batch?.Dispose();
            batch = null;
            commitLog.Dispose();
            commitLog = default;

            if (args.CommitType != SetPropertyCommitType.Full)
            {
                return;
            }

            // The instances can live in several elements and behaviors, and each one's tree nodes are refreshed once.
            HashSet<IInstanceContainer> refreshed = new HashSet<IInstanceContainer>();
            foreach (StateReferencingInstanceMember row in member.InstanceMembers.OfType<StateReferencingInstanceMember>().ToList())
            {
                if (GetContainer(row) is { } container && refreshed.Add(container))
                {
                    _setVariableLogic.RefreshInResponseToVariableChange(row.RootVariableName, container, row.InstanceSave);
                }
            }
        };
    }

    private static IInstanceContainer? GetContainer(StateReferencingInstanceMember row) =>
        row.ElementSave ?? (row.InstanceSave is { } instance ? (IInstanceContainer?)ObjectFinder.Self.GetBehaviorContainerOf(instance) : null);

    /// <summary>
    /// Opens the batch one edit of several selected instances runs in: an undo lock, and the element-wide work (the
    /// error check, code generation, the file save, re-applying the state's references) deferred to run once.
    /// Disposing it runs that work and records the one undo step.
    /// </summary>
    public static IDisposable BeginBatch(IUndoManager undoManager, IPluginManager pluginManager, IFileCommands fileCommands,
        IVariableReferenceLogic variableReferenceLogic)
    {
        IDisposable? undoLock = undoManager.RequestLock();
        IDisposable? pluginBatch = pluginManager.BeginVariableSetBatch();
        IDisposable? saveBatch = fileCommands.BeginAutoSaveBatch();
        IDisposable? referenceBatch = variableReferenceLogic.BeginReferenceBatch();
        return new Batch(() =>
        {
            // The reference reaction runs first, still inside the plugin and save batches, so what it changes
            // is announced and saved once.
            referenceBatch?.Dispose();
            pluginBatch?.Dispose();
            saveBatch?.Dispose();
            undoLock?.Dispose();
            using (ToolLog.Begin("RecordUndo"))
            {
                undoManager.RecordUndo();
            }
        });
    }

    private sealed class Batch : IDisposable
    {
        private Action? _end;

        public Batch(Action end) => _end = end;

        public void Dispose()
        {
            _end?.Invoke();
            _end = null;
        }
    }
}
