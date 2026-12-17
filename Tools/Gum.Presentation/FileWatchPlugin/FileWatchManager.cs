using Gum.Commands;
using Gum.DataTypes;
using Gum.Diagnostics;
using Gum.Managers;
using Gum.Services;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using ToolsUtilities;

namespace Gum.Logic.FileWatch;

/// <summary>
/// Owns the tool's <see cref="FileSystemWatcher"/>s and queues external file changes for
/// <see cref="Flush"/>.
/// </summary>
/// <remarks>
/// Watchers raise events on thread-pool threads, but everything here (the watcher list, the
/// debounce timestamp, the project model that the reappearance check reads) belongs to the UI
/// thread. Each watcher callback therefore only posts its work through <see cref="IDispatcher"/>.
/// An exception from a callback is reported instead of escaping, because one escaping a
/// thread-pool thread ends the process.
/// </remarks>
public class FileWatchManager : IFileWatchManager
{
    #region Fields/Properties

    public IReadOnlyDictionary<FilePath, DateTime> TimedChangesToIgnore => _ignoreList.TimedChangesToIgnore;

    /// <summary>
    /// These are the files that are waiting to be flushed by passing the
    /// change to the Gum main system and plugins. If a file is ignored (either
    /// directly or by time) then it should not appear here.
    /// </summary>
    ConcurrentDictionary<FilePath, byte> _changedFilesWaitingForFlush = new();
    public IEnumerable<FilePath> ChangedFilesWaitingForFlush => _changedFilesWaitingForFlush.Keys;

    List<FileSystemWatcher> fileSystemWatchers = new();
    public bool Enabled =>
        fileSystemWatchers.FirstOrDefault()?.EnableRaisingEvents == true;

    DateTime LastFileChange;

    bool IsFlushing;
    private readonly IGuiCommands _guiCommands;
    private readonly IProjectManager _projectManager;
    private readonly FileChangeReactionLogic _fileChangeReactionLogic;
    private readonly IFileWatchIgnoreList _ignoreList;
    private readonly IDispatcher _dispatcher;
    private readonly IFileSystemWatcherFactory _watcherFactory;
    private readonly ICrashReporter? _crashReporter;

    public bool PrintFileChangesToOutput { get; set; }

    public IEnumerable<FilePath> CurrentFilePathsWatching
    {
        get
        {
            foreach(var item in fileSystemWatchers)
            {
                yield return item.Path;
            }
        }
    }

    #endregion

    public FileWatchManager(
        IGuiCommands guiCommands,
        IProjectManager projectManager,
        FileChangeReactionLogic fileChangeReactionLogic,
        IFileWatchIgnoreList ignoreList,
        IDispatcher dispatcher,
        IFileSystemWatcherFactory watcherFactory,
        // Only the Avalonia head registers a crash reporter; without one, errors go to Output only.
        ICrashReporter? crashReporter = null)
    {
        _guiCommands = guiCommands;
        _projectManager = projectManager;
        _fileChangeReactionLogic = fileChangeReactionLogic;
        _ignoreList = ignoreList;
        _dispatcher = dispatcher;
        _watcherFactory = watcherFactory;
        _crashReporter = crashReporter;
    }

    public void EnableWithDirectories(HashSet<FilePath> directories)
    {
        var gumProject = _projectManager.GumProjectSave;
        if(gumProject == null)
        {
            return;
        }

        foreach(var item in this.fileSystemWatchers)
        {
            item.EnableRaisingEvents = false;
        }
        fileSystemWatchers.Clear();

        foreach(var item in directories)
        {
            var filePathAsString = item.StandardizedCaseSensitive;

            var fileWatcher = CreateFileSystemWatcher();

            // Gum standard is to have a trailing slash,
            // but FileSystemWatcher expects no trailing slash:
            var pathToAssign = filePathAsString.Substring(0, filePathAsString.Length - 1);
            try
            {
                // The directory may not exist yet (e.g. FontCache/ before the first font has been
                // generated) - create it rather than letting FileSystemWatcher throw (#4259).
                if (!Directory.Exists(pathToAssign))
                {
                    Directory.CreateDirectory(pathToAssign);
                }

                fileWatcher.Path = pathToAssign;
                fileWatcher.EnableRaisingEvents = true;
                fileSystemWatchers.Add(fileWatcher);
            }
            catch (Exception e)
            {
                _guiCommands.PrintOutput($"Error trying to watch \"{filePathAsString}\":\n{e.Message}");
            }
        }
    }

    FileSystemWatcher CreateFileSystemWatcher()
    {
        var fileSystemWatcher = _watcherFactory.Create();
        fileSystemWatcher.Filter = "*.*";
        fileSystemWatcher.IncludeSubdirectories = true;
        fileSystemWatcher.NotifyFilter =
            NotifyFilters.LastWrite |
            NotifyFilters.DirectoryName
            // This causes 2 events to fire for changes on files like screens
            // ... but it's needed for file names on PNG
            | NotifyFilters.FileName;

        fileSystemWatcher.Deleted += HandleFileSystemDelete;
        fileSystemWatcher.Changed += HandleFileSystemChange;
        // Gum files get deleted and then created, rather than changed
        fileSystemWatcher.Created += HandleFileSystemChange;
        fileSystemWatcher.Renamed += HandleRename;
        fileSystemWatcher.Error += HandleWatcherError;

        return fileSystemWatcher;
    }

    public void Disable()
    {
        foreach (var item in this.fileSystemWatchers)
        {
            item.EnableRaisingEvents = false;
        }
        fileSystemWatchers.Clear();
    }

    /// <inheritdoc/>
    public event Action? FilesAddedOrRemoved;

    // Watcher-thread entry points: each only hands its event to the UI thread.
    internal void HandleRename(object? sender, RenamedEventArgs e)
        => RunOnUiThread(isOnIgnoreList =>
        {
            RaiseFilesAddedOrRemoved(e.FullPath, isOnIgnoreList);
            ReactToRename(e, isOnIgnoreList);
        }, e.FullPath);

    internal void HandleFileSystemDelete(object? sender, FileSystemEventArgs e)
        => RunOnUiThread(isOnIgnoreList =>
        {
            RaiseFilesAddedOrRemoved(e.FullPath, isOnIgnoreList);
            ReactToDelete(e, isOnIgnoreList);
        }, e.FullPath);

    internal void HandleFileSystemChange(object? sender, FileSystemEventArgs e)
        => RunOnUiThread(isOnIgnoreList =>
        {
            if (e.ChangeType == WatcherChangeTypes.Created)
            {
                RaiseFilesAddedOrRemoved(e.FullPath, isOnIgnoreList);
            }
            ReactToChangeOrCreate(e, isOnIgnoreList);
        }, e.FullPath);

    // Gum's own saves (every auto-saved edit) and atomic-save temp files add or remove nothing anyone picks.
    private void RaiseFilesAddedOrRemoved(string path, bool isOnIgnoreList)
    {
        if (!isOnIgnoreList && !IsTransientTempFile(new FilePath(path)))
        {
            FilesAddedOrRemoved?.Invoke();
        }
    }

    // Raised on a watcher thread when the watcher overflows its buffer or loses a watch (e.g. the
    // Linux inotify limit), after which external changes can go unnoticed.
    private void HandleWatcherError(object? sender, ErrorEventArgs e)
    {
        try
        {
            string path = (sender as FileSystemWatcher)?.Path ?? "a watched directory";
            _guiCommands.PrintOutput(
                $"File watching failed for {path}, so external changes there may not reload: {e.GetException().Message}");
        }
        catch
        {
            // Watcher thread: an escaping exception would end the process.
        }
    }

    private void RunOnUiThread(Action<bool> reaction, string path)
    {
        try
        {
            // The ignore window is measured from when the event fired, so read it here: checked on
            // a UI thread busy past the window, Gum's own save would reload as an external edit.
            // The ignore list is thread-safe.
            bool isOnIgnoreList = _ignoreList.TryGetIgnoreFileChange(new FilePath(path));
            if (isOnIgnoreList)
            {
                // Not in Output (one line per save would be noise), but a self-save that leaks through as an
                // outside edit is found by the missing line here and a reload line in Output (#8414).
                Gum.Diagnostics.ToolLog.Write("filewatch.ownsave", detail: path);
            }
            _dispatcher.Post(() =>
            {
                try
                {
                    reaction(isOnIgnoreList);
                }
                catch (Exception e)
                {
                    ReportCallbackException(e, path);
                }
            });
        }
        catch (Exception e)
        {
            // The ignore check or Post itself failed (e.g. the dispatcher is shutting down). This is
            // still the watcher thread, so the exception must not propagate.
            ReportCallbackException(e, path);
        }
    }

    private void ReportCallbackException(Exception exception, string path)
    {
        try
        {
            _crashReporter?.ReportRecoverable(exception, "File watch");
            _guiCommands.PrintOutput($"Error handling file change for \"{path}\":\n{exception}");
        }
        catch
        {
            // Reporting is the last line of defense on a watcher thread. If it fails as well there
            // is nowhere left to report to, and rethrowing would end the process.
        }
    }

    private void ReactToRename(RenamedEventArgs e, bool isOnIgnoreList)
    {
        var fileName = new FilePath(e.FullPath);
        // Atomic-save pattern: editors (Vim, JetBrains, some VS Code modes) and
        // tools that write files programmatically often write to a temp file
        // and rename it over the target. The FileSystemWatcher then fires a
        // Renamed event rather than a Changed event, so we forward renames for
        // every extension we know how to react to.
        var extension = fileName.Extension;
        if(ImageFileExtensions.Contains(extension)
            || extension is "csv" or "resx"
            or "gumx" or "gumj" or "gusx" or "gusj" or "gutx" or "gutj" or "gucx" or "gucj"
            or "ganx" or "ganj" or "behx" or "behj" or "fnt"
            or "achx" or "achj"
            or "codsj"
            // Any other file an element references or the canvas cached (a shader in any extension, svg, lottie json,
            // a decoder plugin's format, ...).
            || _fileChangeReactionLogic.IsReferencedFile(fileName)
            || _fileChangeReactionLogic.IsEngineProfile(fileName))
        {
            HandleFileSystemChange(fileName, isOnIgnoreList);
        }
    }

    private void ReactToDelete(FileSystemEventArgs e, bool isOnIgnoreList)
    {
        var fileName = new FilePath(e.FullPath);
        // Detect deletion of an element file so the tool can flag the element's source as missing
        // (red "!" / GUM0004) instead of silently diverging from disk (issue #3367). Enqueue it
        // like a change - the flush re-checks existence, so a delete-then-recreate (atomic save)
        // within the debounce window collapses back into a normal reload. A file an element references or the
        // canvas cached (picture, svg, font, shader, ...) is queued the same way so the canvas stops showing the cached
        // copy; other deletes are left unhandled.
        if (IsElementFileExtension(fileName) || _fileChangeReactionLogic.IsReferencedFile(fileName) ||
            _fileChangeReactionLogic.IsEngineProfile(fileName))
        {
            HandleFileSystemChange(fileName, isOnIgnoreList);
        }
    }

    // internal (not private) so tests can pin the recognized extension set directly.
    internal static bool IsElementFileExtension(FilePath file)
    {
        var extension = file.Extension;
        return extension == GumProjectSave.ScreenExtension
            || extension == GumProjectSave.ScreenJsonExtension
            || extension == GumProjectSave.ComponentExtension
            || extension == GumProjectSave.ComponentJsonExtension
            || extension == GumProjectSave.StandardExtension
            || extension == GumProjectSave.StandardJsonExtension;
    }

    private void ReactToChangeOrCreate(FileSystemEventArgs e, bool isOnIgnoreList)
    {
        var fileName = new FilePath(e.FullPath);
        var extension = fileName.Extension;

        var isGum = IsGumFileExtension(extension);

        if (e.ChangeType != WatcherChangeTypes.Created || !isGum)
        {
            HandleFileSystemChange(fileName, isOnIgnoreList);
        }
        // A Created for a Gum file the project holds is an edit like any other: macOS reports an atomic
        // swap over the target (TextEdit's safe save) as Created with no Changed and no Renamed, and a
        // delete-then-create save ends in a Created too. A repeat of the same path (Created plus Changed
        // for one save) collapses in the queue, so it reloads once. The ignore list is checked first,
        // so Gum's own saves still reload nothing.
        else if (isOnIgnoreList || _fileChangeReactionLogic.IsKnownToProject(fileName))
        {
            HandleFileSystemChange(fileName, isOnIgnoreList);
        }
        // A Created for a Gum file nothing has loaded (a new file dropped into the folder) has
        // nothing to reload.
        else
        {
            PrintSkipped("Created event for a Gum file the project does not contain", fileName);
        }
    }

    private static bool IsGumFileExtension(string extension) =>
        extension is "gumx" or "gumj" or "gusx" or "gusj" or "gutx" or "gutj"
            or "gucx" or "gucj" or "ganx" or "ganj" or "behx" or "behj";

    private readonly object _skippedSummaryLock = new();
    private readonly Dictionary<string, (int Count, List<FilePath> Examples)> _skippedSummary = new();

    /// <summary>
    /// Reports a skipped event while "Print file changes" is on. A skipped Gum file prints at once, since
    /// that is the line that explains a save that never reloaded. Everything else (a build touching
    /// hundreds of files) is counted per reason and printed once per flush.
    /// </summary>
    private void PrintSkipped(string reason, FilePath fileName)
    {
        if (!PrintFileChangesToOutput)
        {
            return;
        }

        if (IsGumFileExtension(fileName.Extension))
        {
            _guiCommands.PrintOutput($"File change skipped ({reason}): \"{fileName}\"");
            return;
        }

        lock (_skippedSummaryLock)
        {
            _skippedSummary.TryGetValue(reason, out var entry);
            entry.Examples ??= new List<FilePath>();
            entry.Count++;
            if (entry.Examples.Count < 3)
            {
                entry.Examples.Add(fileName);
            }
            _skippedSummary[reason] = entry;
        }
    }

    private void PrintSkippedSummaries()
    {
        List<string> lines;
        lock (_skippedSummaryLock)
        {
            lines = _skippedSummary
                .Select(pair => $"File change skipped ({pair.Key}) x{pair.Value.Count}, e.g. {string.Join(", ", pair.Value.Examples)}")
                .ToList();
            _skippedSummary.Clear();
        }
        foreach (string line in lines)
        {
            _guiCommands.PrintOutput(line);
        }
    }

    private void HandleFileSystemChange(FilePath fileName, bool isOnIgnoreList)
    {
        bool wasIgnored = isOnIgnoreList;
        string? skipReason = wasIgnored ? "Gum saved this file itself" : null;

        if(!wasIgnored && IsTransientTempFile(fileName))
        {
            wasIgnored = true;
            skipReason = "atomic-save temp file";
        }

        // Subdirectory create/rename events surface here as well; queuing a
        // directory path would cause File.Open in Flush to throw. Folder
        // paths almost never have an extension, so gate the disk hit on
        // that — file events (which dominate by far) skip the syscall.
        if(!wasIgnored
            && string.IsNullOrEmpty(fileName.Extension)
            && Directory.Exists(fileName.FullPath))
        {
            wasIgnored = true;
            skipReason = "path is a directory";
        }

        if(!wasIgnored)
        {
            var directoryContainingThis = fileName.GetDirectoryContainingThis();
            var isFolderConsidered =
                CurrentFilePathsWatching.Any(item =>
                    item == directoryContainingThis ||
                    item.IsRootOf(fileName));

            if(!isFolderConsidered)
            {
                wasIgnored = true;
                skipReason = "directory not watched";
            }
        }

        if (wasIgnored)
        {
            PrintSkipped(skipReason!, fileName);
        }
        else
        {
            _changedFilesWaitingForFlush[fileName] = 0;
            LastFileChange = DateTime.Now;
        }
    }

    public void IgnoreNextChangeUntil(FilePath filePath, DateTime? time = null)
        => _ignoreList.IgnoreNextChangeUntil(filePath, time);

    public void RecordWrittenContent(FilePath filePath)
        => _ignoreList.RecordWrittenContent(filePath);

    public void InvalidateReferencedFiles()
        => _fileChangeReactionLogic.InvalidateReferencedFiles();

    public void InvalidateReferencedFilesNamedByVariables()
        => _fileChangeReactionLogic.InvalidateReferencedFilesNamedByVariables();

    public bool IsRelevantToProject(FilePath file)
        => _fileChangeReactionLogic.IsRelevantToProject(file);

    public TimeSpan TimeToNextFlush => (LastFileChange + TimeSpan.FromMilliseconds(500)) - DateTime.Now;

    private enum FileReadiness
    {
        Ready,
        Locked,
        Drop,
    }

    /// <summary>
    /// Determines whether a queued file change should be processed now, retried
    /// next flush, or dropped from the queue entirely.
    /// </summary>
    /// <remarks>
    /// Drop covers the normal atomic-save aftermath: an editor writes to a
    /// temp file and renames it over the target, so the original temp path
    /// no longer exists by the time we flush. Returning Locked there would
    /// keep the entry in the queue forever.
    /// </remarks>
    private FileReadiness GetFileReadiness(FilePath file)
    {
        // FullPath keeps the file's case; Standardized is lowercased and misses on a case-sensitive file system.
        var path = file.FullPath;
        if (Directory.Exists(path) || !File.Exists(path))
        {
            return FileReadiness.Drop;
        }

        try
        {
            using var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return FileReadiness.Ready;
        }
        catch (IOException)
        {
            return FileReadiness.Locked;
        }
        catch (UnauthorizedAccessException)
        {
            return FileReadiness.Drop;
        }
    }

    private static bool IsTransientTempFile(FilePath file)
    {
        // Covers patterns like "Foo.gucx.tmp.17756.1777860550017" emitted by
        // tools that do atomic writes (write to .tmp, rename onto target).
        if (file.Extension == "tmp")
        {
            return true;
        }
        var fullName = System.IO.Path.GetFileName(file.FullPath);
        return fullName.Contains(".tmp.", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Attempts to processes all queued file changes
    /// </summary>
    public void Flush()
    {
        // early out
        if(IsFlushing || TimeToNextFlush.TotalSeconds > 0)
        {
            return;
        }
        // endif

        PrintSkippedSummaries();

        IsFlushing = true;
        try
        {
            var candidateFiles = _changedFilesWaitingForFlush.Keys.ToList();
            var filesToProcess = new List<FilePath>();
            var deletedFiles = new List<FilePath>();
            foreach (var file in candidateFiles)
            {
                var readiness = GetFileReadiness(file);
                if (readiness == FileReadiness.Ready)
                {
                    _changedFilesWaitingForFlush.TryRemove(file, out _);
                    filesToProcess.Add(file);
                }
                else if (readiness == FileReadiness.Drop)
                {
                    _changedFilesWaitingForFlush.TryRemove(file, out _);

                    // Drop usually means an atomic-save temp that was renamed away. But an element
                    // file that's still gone at flush time is a real deletion the user should see
                    // (issue #3367) — route it to the delete reaction instead of dropping silently.
                    if (!IsTransientTempFile(file)
                        && (IsElementFileExtension(file) || _fileChangeReactionLogic.IsReferencedFile(file) ||
                            _fileChangeReactionLogic.IsEngineProfile(file)))
                    {
                        deletedFiles.Add(file);
                    }
                }
                // else Locked: leave in queue and retry next cycle (e.g. git is writing it).
            }

            // The project file goes first: its reload replaces every element, so the element files after it in the
            // same batch are skipped instead of reloaded one by one (#8445).
            filesToProcess = filesToProcess
                .OrderByDescending(file => file.Extension == GumProjectSave.ProjectExtension || file.Extension == GumProjectSave.ProjectJsonExtension)
                .ToList();

            // Readers of the reloaded elements are updated once every file in the batch is back in memory.
            using (_fileChangeReactionLogic.DeferDependentUpdates())
            {
                foreach (var file in filesToProcess)
                {
                    try
                    {
                        if (PrintFileChangesToOutput)
                        {
                            var stopwatch = Stopwatch.StartNew();
                            _fileChangeReactionLogic.ReactToFileChanged(file);
                            stopwatch.Stop();
                            _guiCommands.PrintOutput($"File change processed: {file} (took {stopwatch.ElapsedMilliseconds}ms)");
                        }
                        else
                        {
                            _fileChangeReactionLogic.ReactToFileChanged(file);
                        }
                    }
                    catch (Exception ex)
                    {
                        // One bad reload must not poison the rest of the queue.
                        // Only surface this when the user has opted in to file-change
                        // diagnostics; otherwise it would just be noise.
                        if (PrintFileChangesToOutput)
                        {
                            _guiCommands.PrintOutput($"Error reacting to file change for \"{file}\": {ex.Message}");
                        }
                    }
                }
            }

            // Deleting a folder of pictures reloads the canvas once, not once per picture.
            using (_fileChangeReactionLogic.DeferDependentUpdates())
            {
                foreach (var file in deletedFiles)
                {
                    try
                    {
                        _fileChangeReactionLogic.ReactToFileDeleted(file);
                        if (PrintFileChangesToOutput)
                        {
                            _guiCommands.PrintOutput($"File deletion processed: {file}");
                        }
                    }
                    catch (Exception ex)
                    {
                        if (PrintFileChangesToOutput)
                        {
                            _guiCommands.PrintOutput($"Error reacting to file deletion for \"{file}\": {ex.Message}");
                        }
                    }
                }
            }
        }
        finally
        {
            IsFlushing = false;
        }
    }

}
