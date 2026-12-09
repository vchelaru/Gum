using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AmberIndex;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using ToolsUtilities;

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
    /// <paramref name="rewrites"/> are element rows a rename or move rewrites; they join the same step, so undo and redo
    /// move the file and the rows together.
    /// </summary>
    bool TryEdit(string fullPath, string description, Func<TokenDocument, TokenEditResult> edit, out string? refusal,
        IReadOnlyList<DesignTokenRowRewrite>? rewrites = null);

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
    private readonly Dictionary<string, TokenFileHistory> _histories;

    /// <summary>Creates the writer.</summary>
    public DesignTokenWriter(IProjectState projectState, IFileCommands fileCommands, IGuiCommands guiCommands,
        IWireframeObjectManager wireframeObjectManager, IUndoManager undoManager, IFileWatchIgnoreList fileWatchIgnoreList,
        IOutputManager outputManager)
    {
        _projectState = projectState;
        _fileCommands = fileCommands;
        _guiCommands = guiCommands;
        _wireframeObjectManager = wireframeObjectManager;
        _undoManager = undoManager;
        _fileWatchIgnoreList = fileWatchIgnoreList;
        _outputManager = outputManager;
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
            error = null;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Nothing was written, so only the bytes on disk now are the tool's own: an outside edit is not ignored.
            _fileWatchIgnoreList.RecordWrittenContent(filePath);
            string name = Path.GetFileName(fullPath);
            error = exception is UnauthorizedAccessException
                ? $"Could not write {name}: it is read-only or Gum may not write it."
                : $"Could not write {name}: {exception.Message}";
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
            _outputManager.AddOutput($"Kept {Path.GetFileName(fullPath)}: it changed outside Gum since the token was saved.");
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
        IReadOnlyList<DesignTokenRowRewrite>? rewrites = null)
    {
        if (!File.Exists(fullPath))
        {
            refusal = Path.GetFileName(fullPath) + " was not found.";
            return false;
        }
        byte[] before = File.ReadAllBytes(fullPath);
        TokenDocument document = TokenDocument.Load(before);
        TokenEditResult result = edit(document);
        refusal = result.Error?.Message;
        if (!result.Applied)
        {
            return false;
        }
        byte[] after = document.ToUtf8Bytes();
        if (after.AsSpan().SequenceEqual(before))
        {
            return true;
        }
        if (!TryWriteFile(fullPath, after, out refusal))
        {
            return false;
        }
        IReadOnlyList<DesignTokenRowRewrite> rows = rewrites ?? Array.Empty<DesignTokenRowRewrite>();
        ApplyRows(rows, forward: true);
        HistoryOf(fullPath).Record(description, before, after, rows);
        HistoryChanged?.Invoke(fullPath);
        Rebake();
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
        (_, byte[] before, byte[] after, IReadOnlyList<DesignTokenRowRewrite> rows) = history.Steps[history.Index - 1];
        if (ReplaceFile(fullPath, after, before))
        {
            ApplyRows(rows, forward: false);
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
        (_, byte[] before, byte[] after, IReadOnlyList<DesignTokenRowRewrite> rows) = history.Steps[history.Index];
        if (ReplaceFile(fullPath, before, after))
        {
            ApplyRows(rows, forward: true);
            history.Index++;
            HistoryChanged?.Invoke(fullPath);
            Rebake();
        }
    }

    /// <inheritdoc/>
    public void ClearHistory()
    {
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
        foreach (ElementSave element in DesignTokenReapplier.Reapply(project, _wireframeObjectManager.GetRepresentation))
        {
            _fileCommands.TryAutoSaveElement(element);
        }
        // A BBCode tag can read a token no row holds, so the canvas is rebuilt either way.
        _wireframeObjectManager.RefreshAll(forceLayout: true);
        _guiCommands.RefreshVariables(force: true);
        _undoManager.RecordState();
    }

    // Writes the rows of a rename or move (or puts them back) and saves their elements; Rebake follows and re-applies values.
    private void ApplyRows(IReadOnlyList<DesignTokenRowRewrite> rows, bool forward)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (rows.Count == 0 || project == null)
        {
            return;
        }
        IReadOnlyList<ElementSave> changed = DesignTokenUsages.ApplyRewrites(project, rows, forward, out int skipped);
        foreach (ElementSave element in changed)
        {
            _fileCommands.TryAutoSaveElement(element);
        }
        if (skipped > 0)
        {
            _outputManager.AddOutput($"Kept {skipped} token row(s) that changed since the rename.");
        }
        UpdateElementHistories(rows, forward);
    }

    // The seam for the element undo histories, whose snapshots still hold the rows' old text: what they should do is an
    // open design decision (#9018 PR5), so for now they are left as they are.
    private void UpdateElementHistories(IReadOnlyList<DesignTokenRowRewrite> rows, bool forward)
    {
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

    // One file's steps, each its description, the bytes before and after, and the element rows a rename or move rewrote;
    // Index is how many are applied.
    private sealed class TokenFileHistory
    {
        public TokenFileHistory()
        {
            Steps = new List<(string Description, byte[] Before, byte[] After, IReadOnlyList<DesignTokenRowRewrite> Rows)>();
        }

        public List<(string Description, byte[] Before, byte[] After, IReadOnlyList<DesignTokenRowRewrite> Rows)> Steps { get; }

        public int Index { get; set; }

        public bool CanUndo => Index > 0;

        public bool CanRedo => Index < Steps.Count;

        public void Record(string description, byte[] before, byte[] after, IReadOnlyList<DesignTokenRowRewrite> rows)
        {
            Steps.RemoveRange(Index, Steps.Count - Index);
            Steps.Add((description, before, after, rows));
            Index = Steps.Count;
        }
    }
}
