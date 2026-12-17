using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AmberIndex;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Messages;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using ToolsUtilities;
using WpfDataUi.DataTypes;

namespace Gum.Plugins.InternalPlugins.DesignTokens;

/// <summary>
/// Writes design token files for Save as Token and the Tokens tab (#9018). AmberIndex is the only writer: an edit runs on
/// a copy, and only an applied one is written. Tokens tab edits keep one undo history per token file (byte snapshots,
/// like <see cref="BehaviorUndoStrategy"/>'s per-behavior history).
/// </summary>
public interface IDesignTokenWriter
{
    /// <summary>
    /// Writes <paramref name="bytes"/> to the token file at <paramref name="fullPath"/> (null deletes it), telling the file
    /// watcher to ignore the change, so it is not re-read as an outside edit. False with the reason when the file cannot be
    /// written (read-only, locked, disk full); the watcher then ignores nothing.
    /// </summary>
    bool TryWriteFile(string fullPath, byte[]? bytes, out string? error);

    /// <summary>
    /// Writes <paramref name="replacement"/> only while the file still holds <paramref name="expected"/> (null: no file),
    /// so an edit made outside Gum since is kept and reported in Output. Save as Token's undo and redo use it.
    /// </summary>
    bool ReplaceFile(string fullPath, byte[]? expected, byte[]? replacement);

    /// <summary>
    /// Applies <paramref name="edit"/> to the file at <paramref name="fullPath"/>; when AmberIndex applies it, writes the
    /// file, re-bakes the rows that read tokens, and records the step in that file's history. False with AmberIndex's
    /// <paramref name="refusal"/> when it refuses, or with why the file could not be written, leaving it as it was.
    /// <paramref name="description"/> names the step in the History tab, such as <c>Set colors.primary to #33CC99</c>.
    /// <paramref name="rename"/> is set for a rename or move: every element row and older element undo step that reads the
    /// old path takes the new one in the same step, so undo and redo move the file and the rows together. A read-only
    /// element file refuses it before anything is written.
    /// <paramref name="commitType"/> works as it does for a Variables tab drag: an <see cref="SetPropertyCommitType.Intermediate"/>
    /// edit is previewed in memory (<see cref="DesignTokenResolution.SetPreview"/>) and re-baked for the canvas, with nothing
    /// written, saved or recorded; the next <see cref="SetPropertyCommitType.Full"/> edit ends the preview, writes the file,
    /// saves the elements the preview changed and records one step (none when the value ends where it began).
    /// </summary>
    bool TryEdit(string fullPath, string description, Func<TokenDocument, TokenEditResult> edit, out string? refusal,
        DesignTokenReferenceRename? rename = null, SetPropertyCommitType commitType = SetPropertyCommitType.Full);

    /// <summary>
    /// The descriptions of the file's steps, oldest first, and the index of the last applied one (-1 when none is), for
    /// the History tab.
    /// </summary>
    IReadOnlyList<string> GetHistory(string fullPath, out int undoIndex);

    /// <summary>Raised with the file's path when its history gains a step, is undone or redone, or is cleared (null).</summary>
    event Action<string?>? HistoryChanged;

    /// <summary>Whether the file at <paramref name="fullPath"/> has a step to undo.</summary>
    bool CanUndo(string fullPath);

    /// <summary>Whether the file at <paramref name="fullPath"/> has a step to redo.</summary>
    bool CanRedo(string fullPath);

    /// <summary>Puts back the bytes before the file's last step and re-bakes.</summary>
    void Undo(string fullPath);

    /// <summary>Writes the bytes of the file's next undone step again and re-bakes.</summary>
    void Redo(string fullPath);

    /// <summary>Forgets every file's history, as a project load does for elements.</summary>
    void ClearHistory();
}

/// <inheritdoc/>
public class DesignTokenWriter : IDesignTokenWriter
{
    private readonly IProjectState _projectState;
    private readonly IFileCommands _fileCommands;
    private readonly IGuiCommands _guiCommands;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly IUndoManager _undoManager;
    private readonly IFileWatchIgnoreList _fileWatchIgnoreList;
    private readonly IOutputManager _outputManager;
    private readonly IMessenger? _messenger;
    private readonly Dictionary<string, TokenFileHistory> _histories;
    // The elements the open preview (DesignTokenResolution.GetPreview) changed in memory, saved by the full commit.
    private readonly HashSet<ElementSave> _previewChanged = new HashSet<ElementSave>();

    /// <summary>Creates the writer.</summary>
    public DesignTokenWriter(IProjectState projectState, IFileCommands fileCommands, IGuiCommands guiCommands,
        IWireframeObjectManager wireframeObjectManager, IUndoManager undoManager, IFileWatchIgnoreList fileWatchIgnoreList,
        IOutputManager outputManager, IMessenger? messenger = null)
    {
        _projectState = projectState;
        _fileCommands = fileCommands;
        _guiCommands = guiCommands;
        _wireframeObjectManager = wireframeObjectManager;
        _undoManager = undoManager;
        _fileWatchIgnoreList = fileWatchIgnoreList;
        _outputManager = outputManager;
        _messenger = messenger;
        _histories = new Dictionary<string, TokenFileHistory>(StringComparer.Ordinal);
    }

    /// <inheritdoc/>
    public bool TryWriteFile(string fullPath, byte[]? bytes, out string? error)
    {
        FilePath filePath = new FilePath(fullPath);
        _fileWatchIgnoreList.IgnoreNextChangeUntil(filePath);
        try
        {
            if (bytes == null)
            {
                File.Delete(fullPath);
            }
            else
            {
                File.WriteAllBytes(fullPath, bytes);
                _fileWatchIgnoreList.RecordWrittenContent(filePath, bytes);
            }
            // The file watch ignores the tool's own write, so the GUM0051 and GUM0053 rows reading this file are checked again
            // here, against the new file.
            DesignTokenResolution.Invalidate();
            _messenger?.Send(new RequestErrorRefreshMessage { IncludesProject = true });
            error = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Nothing was written, so only the bytes on disk now are the tool's own: an outside edit is not ignored.
            _fileWatchIgnoreList.RecordWrittenContent(filePath);
            string name = Path.GetFileName(fullPath);
            error = exception is UnauthorizedAccessException
                ? $"Could not write \"{name}\": it is read-only or Gum may not write it."
                : $"Could not write \"{name}\": {exception.Message}";
            return false;
        }
    }

    /// <inheritdoc/>
    public bool ReplaceFile(string fullPath, byte[]? expected, byte[]? replacement)
    {
        byte[]? current = File.Exists(fullPath) ? File.ReadAllBytes(fullPath) : null;
        bool unchanged = current == null ? expected == null : expected != null && current.AsSpan().SequenceEqual(expected);
        if (!unchanged)
        {
            _outputManager.AddOutput($"Kept \"{Path.GetFileName(fullPath)}\": it changed outside Gum since the token was saved.");
            return false;
        }
        if (!TryWriteFile(fullPath, replacement, out string? error))
        {
            _outputManager.AddError(error!);
            return false;
        }
        DesignTokenResolution.Invalidate();
        return true;
    }

    /// <inheritdoc/>
    public bool TryEdit(string fullPath, string description, Func<TokenDocument, TokenEditResult> edit, out string? refusal,
        DesignTokenReferenceRename? rename = null, SetPropertyCommitType commitType = SetPropertyCommitType.Full)
    {
        if (!File.Exists(fullPath))
        {
            refusal = Path.GetFileName(fullPath) + " was not found.";
            return false;
        }
        // A preview is never written, so the disk holds the bytes from before the pick.
        byte[] before = File.ReadAllBytes(fullPath);
        // Anything that changes the token data ends a preview (DesignTokenResolution.Invalidate), and re-bakes or reloads
        // the elements it changed, so a preview that is gone leaves nothing here to save.
        byte[]? shown = DesignTokenResolution.GetPreview(fullPath);
        if (shown == null)
        {
            _previewChanged.Clear();
        }
        if (commitType == SetPropertyCommitType.Intermediate)
        {
            TokenDocument previewed = TokenDocument.Load(shown ?? before);
            if (!Apply(previewed, edit, out refusal))
            {
                return false;
            }
            DesignTokenResolution.SetPreview(fullPath, previewed.ToUtf8Bytes());
            RebakePreview();
            return true;
        }
        if (shown == null)
        {
            return TryCommit(fullPath, before, description, edit, out refusal, rename, out _);
        }
        DesignTokenResolution.Invalidate();
        bool committed = TryCommit(fullPath, before, description, edit, out refusal, rename, out bool rebaked);
        if (!rebaked)
        {
            // Nothing new was written, so the elements take the file's values back from the preview's.
            Rebake();
        }
        _previewChanged.Clear();
        return committed;
    }

    private static bool Apply(TokenDocument document, Func<TokenDocument, TokenEditResult> edit, out string? refusal)
    {
        TokenEditResult result = edit(document);
        refusal = result.Error == null ? null : GumRuntime.DesignTokenFileSet.PlainMessage(result.Error.Message);
        return result.Applied;
    }

    private bool TryCommit(string fullPath, byte[] before, string description, Func<TokenDocument, TokenEditResult> edit,
        out string? refusal, DesignTokenReferenceRename? rename, out bool rebaked)
    {
        rebaked = false;
        TokenDocument document = TokenDocument.Load(before);
        if (!Apply(document, edit, out refusal))
        {
            return false;
        }
        byte[] after = document.ToUtf8Bytes();
        if (after.AsSpan().SequenceEqual(before))
        {
            return true;
        }
        GumProjectSave? project = _projectState.GumProjectSave;
        IReadOnlyList<DesignTokenRowRewrite> rows = rename == null || project == null
            ? Array.Empty<DesignTokenRowRewrite>()
            : DesignTokenUsages.PlanRewrite(project, rename.OldReference, rename.NewReference);
        if ((refusal = ReadOnlyElementRefusal(project, rows)) != null || !TryWriteFile(fullPath, after, out refusal))
        {
            return false;
        }
        Step step = new Step(description, before, after, rows, rename);
        ApplyRows(step, forward: true);
        HistoryOf(fullPath).Record(step);
        HistoryChanged?.Invoke(fullPath);
        Rebake();
        rebaked = true;
        return true;
    }

    /// <inheritdoc/>
    public bool CanUndo(string fullPath) => _histories.TryGetValue(Key(fullPath), out TokenFileHistory? history) && history.CanUndo;

    /// <inheritdoc/>
    public bool CanRedo(string fullPath) => _histories.TryGetValue(Key(fullPath), out TokenFileHistory? history) && history.CanRedo;

    /// <inheritdoc/>
    public void Undo(string fullPath)
    {
        if (!CanUndo(fullPath))
        {
            return;
        }
        TokenFileHistory history = HistoryOf(fullPath);
        Step step = history.Steps[history.Index - 1];
        if (ReplaceFile(fullPath, step.After, step.Before))
        {
            ApplyRows(step, forward: false);
            history.Index--;
            HistoryChanged?.Invoke(fullPath);
            Rebake();
        }
    }

    /// <inheritdoc/>
    public void Redo(string fullPath)
    {
        if (!CanRedo(fullPath))
        {
            return;
        }
        TokenFileHistory history = HistoryOf(fullPath);
        Step step = history.Steps[history.Index];
        if (ReplaceFile(fullPath, step.Before, step.After))
        {
            ApplyRows(step, forward: true);
            history.Index++;
            HistoryChanged?.Invoke(fullPath);
            Rebake();
        }
    }

    /// <inheritdoc/>
    public void ClearHistory()
    {
        // A project load replaces the token data, so an open preview ends with it.
        DesignTokenResolution.Invalidate();
        _previewChanged.Clear();
        _histories.Clear();
        HistoryChanged?.Invoke(null);
    }

    /// <inheritdoc/>
    public event Action<string?>? HistoryChanged;

    /// <inheritdoc/>
    public IReadOnlyList<string> GetHistory(string fullPath, out int undoIndex)
    {
        if (!_histories.TryGetValue(Key(fullPath), out TokenFileHistory? history))
        {
            undoIndex = -1;
            return Array.Empty<string>();
        }
        undoIndex = history.Index - 1;
        return history.Steps.Select(step => step.Description).ToList();
    }

    // Every row that reads a token takes the file's new value, as an outside edit does, but as the token file's step: no
    // element step is recorded, and the selected element's baseline is taken again so the re-bake does not join its next one.
    private void Rebake()
    {
        DesignTokenResolution.Invalidate();
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project == null)
        {
            return;
        }
        // An element a preview changed may already hold the final value, so the re-bake alone would not list it.
        foreach (ElementSave element in DesignTokenReapplier.Reapply(project, _wireframeObjectManager.GetRepresentation).Union(_previewChanged))
        {
            _fileCommands.TryAutoSaveElement(element);
        }
        // A BBCode tag can read a token no row holds, so the canvas is rebuilt either way.
        _wireframeObjectManager.RefreshAll(forceLayout: true);
        _guiCommands.RefreshVariables(force: true);
        _undoManager.RecordState();
    }

    // A picker drag step: the rows that read tokens take the previewed values in memory and the canvas shows them. Nothing
    // is saved and no baseline is taken; the full commit does both, as a Variables tab drag does.
    private void RebakePreview()
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project == null)
        {
            return;
        }
        _previewChanged.UnionWith(DesignTokenReapplier.Reapply(project, _wireframeObjectManager.GetRepresentation));
        _wireframeObjectManager.RefreshAll(forceLayout: true);
    }

    // A rename or move: writes its element rows (or puts them back) and saves their elements, then rewrites the reference in
    // every element undo snapshot, so undoing or redoing an older element edit keeps the name the file has now. A row edited
    // since the rename is left and noted in Output. Rebake follows and re-applies values.
    private void ApplyRows(Step step, bool forward)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (step.Rename == null || project == null)
        {
            return;
        }
        IReadOnlyList<ElementSave> changed = DesignTokenUsages.ApplyRewrites(project, step.Rows, forward, out int skipped);
        foreach (ElementSave element in changed)
        {
            _fileCommands.TryAutoSaveElement(element);
        }
        if (skipped > 0)
        {
            _outputManager.AddOutput($"Kept {skipped} token row(s) that changed since \"{step.Description}\".");
        }
        if (forward)
        {
            _undoManager.RewriteTokenReferenceInSnapshots(step.Rename.OldReference, step.Rename.NewReference);
        }
        else
        {
            _undoManager.RewriteTokenReferenceInSnapshots(step.Rename.NewReference, step.Rename.OldReference);
        }
    }

    // Why a rename cannot rewrite its rows: an element file that holds one is read-only. Null when every file can be written.
    private string? ReadOnlyElementRefusal(GumProjectSave? project, IReadOnlyList<DesignTokenRowRewrite> rows)
    {
        if (project == null)
        {
            return null;
        }
        foreach (ElementSave element in project.AllElements.Where(element =>
            rows.Any(row => row.ElementName == element.Name && row.ElementFolder == DesignTokenUsages.Folder(element))))
        {
            FilePath? file = _fileCommands.GetFullPathXmlFile(element, element.Name);
            if (file != null && File.Exists(file.FullPath) && new FileInfo(file.FullPath).IsReadOnly)
            {
                return $"{Path.GetFileName(file.FullPath)} is read-only, so its token rows can't be rewritten.";
            }
        }
        return null;
    }

    private TokenFileHistory HistoryOf(string fullPath)
    {
        string key = Key(fullPath);
        if (!_histories.TryGetValue(key, out TokenFileHistory? history))
        {
            history = new TokenFileHistory();
            _histories[key] = history;
        }
        return history;
    }

    private static string Key(string fullPath) => new FilePath(fullPath).StandardizedCaseSensitive;

    // One step of a file's history: its bytes before and after, and for a rename or move the element rows it rewrote.
    private sealed record Step(string Description, byte[] Before, byte[] After, IReadOnlyList<DesignTokenRowRewrite> Rows,
        DesignTokenReferenceRename? Rename);

    // One file's steps; Index is how many are applied.
    private sealed class TokenFileHistory
    {
        public List<Step> Steps { get; } = new List<Step>();

        public int Index { get; set; }

        public bool CanUndo => Index > 0;

        public bool CanRedo => Index < Steps.Count;

        public void Record(Step step)
        {
            Steps.RemoveRange(Index, Steps.Count - Index);
            Steps.Add(step);
            Index = Steps.Count;
        }
    }
}
