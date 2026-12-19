using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Services;
using Gum.ToolStates;
using ToolsUtilities;

namespace Gum.Plugins.InternalPlugins.EditorTab.Services;

/// <inheritdoc cref="IPreviewLauncher"/>
public class PreviewLauncher : IPreviewLauncher
{
    private readonly ISelectedState _selectedState;
    private readonly IProjectManager _projectManager;
    private readonly IOutputManager _outputManager;
    private readonly IPreviewGumxProjectionService _previewGumxProjectionService;
    private readonly IDispatcher _dispatcher;
    private readonly Func<bool> _isSortByBatchKey;
    private readonly Func<Func<IPreviewProcess?>, Task<IPreviewProcess?>> _runOffThread;

    private IPreviewProcess? _process;
    private PendingStart? _pendingStart;
    private ExitWatch? _exitWatch;
    private string? _selectionFilePath;
    private bool _isConvertedGumxPreview;
    private string? _launchedProjectPath;
    private static bool _hasRotatedPreviewLog;
    private ElementSave? _shownElement;
    private ElementSave? _pinnedElement;

    /// <param name="processStarter">Finds and starts the preview executable.</param>
    /// <param name="dispatcher">Brings a finished start and the preview's exit back to the UI thread.</param>
    /// <param name="isSortByBatchKey">
    /// Whether the tool's canvas currently renders with <c>BatchKeyGroupedOrderer</c> (the
    /// Performance panel's "Sort by batch" option), so the preview renders the same way.
    /// </param>
    /// <param name="runOffThread">
    /// Runs the process start; null runs it on the thread pool. A test runs it where it can see it.
    /// </param>
    public PreviewLauncher(
        ISelectedState selectedState,
        IProjectManager projectManager,
        IOutputManager outputManager,
        IPreviewGumxProjectionService previewGumxProjectionService,
        IPreviewProcessStarter processStarter,
        IDispatcher dispatcher,
        Func<bool> isSortByBatchKey,
        Func<Func<IPreviewProcess?>, Task<IPreviewProcess?>>? runOffThread = null)
    {
        _selectedState = selectedState;
        _projectManager = projectManager;
        _outputManager = outputManager;
        _previewGumxProjectionService = previewGumxProjectionService;
        ProcessStarter = processStarter;
        _dispatcher = dispatcher;
        _isSortByBatchKey = isSortByBatchKey;
        _runOffThread = runOffThread ?? (work => Task.Run(work));
    }

    /// <summary>Finds and starts the preview executable; a test swaps it for a stand-in.</summary>
    internal IPreviewProcessStarter ProcessStarter { get; set; }

    /// <inheritdoc/>
    public bool IsRunning => _process is { HasExited: false };

    /// <inheritdoc/>
    public event Action? PinnedChanged;

    /// <inheritdoc/>
    public event Action? RunningChanged;

    /// <inheritdoc/>
    public ElementSave? PinnedElement => IsRunning ? _pinnedElement : null;

    /// <inheritdoc/>
    public void Launch()
    {
        if (_process is { HasExited: true })
        {
            DeleteSelectionFileQuietly();
            _process = null;
            SetPinned(null);
        }

        GumProjectSave? project = _projectManager.GumProjectSave;
        if (project == null || string.IsNullOrEmpty(project.FullFileName))
        {
            _outputManager.AddError("Preview requires a saved Gum project.");
            return;
        }

        ElementSave? element = _selectedState.SelectedElement;
        if (element == null)
        {
            _outputManager.AddError("Select a screen or component to preview.");
            return;
        }

        if (_pendingStart != null)
        {
            // Still starting: a second click must not start another preview.
            return;
        }

        if (IsRunning)
        {
            // Re-clicking Preview is an explicit ask to bring the window forward, unlike a passive
            // tree-selection change (issue #4717 follow-up).
            BringToFront(PinnedElement ?? element);
            return;
        }

        bool isJsonFormat = GumProjectSave.IsJsonFormat(project.FullFileName);
        ResolvedPreviewExecutable? resolved = ProcessStarter.Resolve();
        if (resolved == null)
        {
            _outputManager.AddError(
                $"Preview executable not found. Publish {PreviewExecutableLocator.DevBuildProjectPath} " +
                $"into the head's {PreviewExecutableLocator.PreviewFolderName}/ folder, or build it locally for development.");
            return;
        }

        string contentRootDirectory = FileManager.GetDirectory(project.FullFileName);
        string projectPathForLaunch = project.FullFileName;

        // The Native AOT build can't load .gumx directly (XmlSerializer isn't Native-AOT-safe) -
        // convert to a temporary JSON copy first and launch against that instead (issue #4748).
        // Content (fonts, textures) still resolves from the original directory: --content-root below.
        _isConvertedGumxPreview = !isJsonFormat && resolved.Value.IsNativeAot;
        if (_isConvertedGumxPreview)
        {
            projectPathForLaunch = _previewGumxProjectionService.Project(project).ProjectFilePath;
        }

        _selectionFilePath = Path.Combine(Path.GetTempPath(), $"GumPreviewSelection_{Guid.NewGuid():N}.txt");

        string? logPath = PreviewProcessStartInfoBuilder.ResolveLogPath(
            Environment.GetEnvironmentVariable(PreviewProcessStartInfoBuilder.LogPathEnvironmentVariable),
            Gum.Diagnostics.DiagnosticLogFile.IsDebugBuild);
        if (logPath != null && !_hasRotatedPreviewLog)
        {
            // Once per tool session: Preview is relaunched while the user works and appends to the same file.
            _hasRotatedPreviewLog = true;
            Gum.Diagnostics.DiagnosticLogFile.Rotate(logPath);
        }

        ProcessStartInfo startInfo = PreviewProcessStartInfoBuilder.Build(
            resolved.Value.ExecutablePath, projectPathForLaunch, element.Name, _selectionFilePath, contentRootDirectory, Environment.ProcessId,
            logPath: logPath);

        try
        {
            PreviewSelectionFile.TryWrite(_selectionFilePath, BuildMessage(element, activate: false).Serialize());
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            ReportStartFailure(exception);
            return;
        }

        _shownElement = element;
        _launchedProjectPath = project.FullFileName;

        // Starting a process can take seconds (two freeze dumps show the UI thread inside CreateProcess,
        // #9396), so it runs off the UI thread and the result comes back through the dispatcher.
        PendingStart pending = new PendingStart(element.Name, resolved.Value.ExecutablePath);
        _pendingStart = pending;
        IPreviewProcessStarter starter = ProcessStarter;
        _runOffThread(() => starter.Start(startInfo)).ContinueWith(
            started => OnStartFinished(pending, started),
            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    /// <summary>Runs on the thread that finished the start.</summary>
    private void OnStartFinished(PendingStart pending, Task<IPreviewProcess?> started)
    {
        // Closed while starting: close it here rather than through the dispatcher, which no longer
        // runs anything once the tool has shut down.
        if (pending.IsCancelled)
        {
            CloseQuietly(started);
            return;
        }
        _dispatcher.Post(() => FinishStart(pending, started));
    }

    private void FinishStart(PendingStart pending, Task<IPreviewProcess?> started)
    {
        if (pending.IsCancelled)
        {
            CloseQuietly(started);
            return;
        }
        _pendingStart = null;

        if (started.IsFaulted)
        {
            ReportStartFailure(started.Exception!.GetBaseException());
            return;
        }

        IPreviewProcess? process = started.Result;
        if (process == null)
        {
            _outputManager.AddError($"Could not launch the preview: the process did not start ({pending.ExecutablePath}).");
            DeleteSelectionFileQuietly();
            return;
        }

        _process = process;
        _outputManager.AddOutput($"Launched preview for \"{pending.ElementName}\".");
        WatchForExit(process);
        RunningChanged?.Invoke();
    }

    private void ReportStartFailure(Exception exception)
    {
        _outputManager.AddError($"Could not launch the preview: {exception.Message}");
        DeleteSelectionFileQuietly();
    }

    private static void CloseQuietly(Task<IPreviewProcess?> started)
    {
        if (started.IsFaulted)
        {
            // Observed, or the finalizer reports it as an unobserved task exception (a crash report).
            _ = started.Exception;
            return;
        }
        if (started.IsCompletedSuccessfully && started.Result is { } process)
        {
            process.Close();
        }
    }

    /// <summary>A process start running off the UI thread. Cancelled on the UI thread, read on the starting thread.</summary>
    private sealed class PendingStart
    {
        private volatile bool _isCancelled;

        public PendingStart(string elementName, string executablePath)
        {
            ElementName = elementName;
            ExecutablePath = executablePath;
        }

        public string ElementName { get; }

        public string ExecutablePath { get; }

        public bool IsCancelled => _isCancelled;

        public void Cancel() => _isCancelled = true;
    }

    /// <summary>
    /// Reports the process's exit when it ends by itself with a nonzero code. The exit is raised on
    /// a thread-pool thread, so it is posted to the UI thread before touching the output panel.
    /// </summary>
    private void WatchForExit(IPreviewProcess process)
    {
        ExitWatch watch = new ExitWatch(process);
        watch.Handler = exit => _dispatcher.Post(() => ReportExit(watch, exit));
        _exitWatch = watch;
        process.Exited += watch.Handler;
    }

    private void ReportExit(ExitWatch watch, PreviewProcessExit exit)
    {
        if (watch.IsDone)
        {
            return;
        }
        watch.Stop();
        if (exit.ExitCode == 0)
        {
            return;
        }
        string detail = string.IsNullOrWhiteSpace(exit.ErrorText) ? "no error output" : exit.ErrorText.Trim();
        _outputManager.AddError($"The preview exited with code {exit.ExitCode}: {detail}");
    }

    private sealed class ExitWatch
    {
        private readonly IPreviewProcess _process;

        public ExitWatch(IPreviewProcess process)
        {
            _process = process;
        }

        public Action<PreviewProcessExit>? Handler { get; set; }

        public bool IsDone { get; private set; }

        public void Stop()
        {
            IsDone = true;
            if (Handler != null)
            {
                _process.Exited -= Handler;
            }
        }
    }

    /// <inheritdoc/>
    public void Close()
    {
        if (_pendingStart != null)
        {
            // The process is closed as soon as its start finishes.
            _pendingStart.Cancel();
            _pendingStart = null;
            DeleteSelectionFileQuietly();
        }

        if (_process == null)
        {
            return;
        }

        // A preview the tool closes itself is not an error.
        _exitWatch?.Stop();
        _exitWatch = null;
        if (!_process.HasExited)
        {
            _process.Close();
        }
        DeleteSelectionFileQuietly();
        _process = null;
        SetPinned(null);
    }

    /// <inheritdoc/>
    public bool Pin()
    {
        if (!IsRunning || _shownElement == null)
        {
            _outputManager.AddError("Open the preview first, then pin it.");
            return false;
        }
        SetPinned(_shownElement);
        BringToFront(_shownElement);
        return true;
    }

    /// <summary>
    /// Shows <paramref name="element"/> in the running preview and raises its window. Called from a
    /// button click: the tool holds the foreground then, so it can raise the window on Windows, where
    /// the preview's own raise is refused as a background process (#7542).
    /// </summary>
    private void BringToFront(ElementSave? element)
    {
        PushSelection(element, activate: true);
        _process?.Activate();
    }

    /// <inheritdoc/>
    public void Unpin()
    {
        if (_pinnedElement == null)
        {
            return;
        }
        SetPinned(null);
        BringToFront(_selectedState.SelectedElement);
    }

    private void SetPinned(ElementSave? element)
    {
        if (_pinnedElement != element)
        {
            _pinnedElement = element;
            PinnedChanged?.Invoke();
        }
    }

    /// <inheritdoc/>
    public void PushSelection(ElementSave? element, bool activate = false)
    {
        // While the process starts, the file it will read on startup is updated instead.
        if (element == null || _selectionFilePath == null || (!IsRunning && _pendingStart == null))
        {
            return;
        }
        // A pinned preview ignores every other element. This also keeps a state picked on another
        // element (a button's Pressed) from reaching the pinned screen.
        if (_pinnedElement != null && element != _pinnedElement)
        {
            return;
        }
        if (!PreviewSelectionFile.TryWrite(_selectionFilePath, BuildMessage(element, activate).Serialize()))
        {
            _outputManager.AddError("Could not update the running preview: its selection file is locked.");
            return;
        }
        _shownElement = element;
    }

    /// <inheritdoc/>
    public void ReactToElementRenamed(ElementSave element)
    {
        // A pinned preview shows its pinned element, so this covers the pin too: the renamed
        // element is the same object, and pushing it keeps the pin and updates the name.
        if (element == _shownElement)
        {
            PushSelection(element);
        }
    }

    /// <inheritdoc/>
    public void ReactToProjectLoaded(GumProjectSave project)
    {
        // Preview is started against one project file and cannot switch, so it would keep showing
        // the old project's elements (#7541). Close it, as the tool does when it exits. A reload of
        // the same file stays: Preview hot-reloads that file itself. The loaded project is read from
        // the project manager because a new project only gets its file name after this event.
        if ((IsRunning || _pendingStart != null) && !IsLaunchedProject(_projectManager.GumProjectSave))
        {
            Close();
            return;
        }

        _shownElement = FindSameNamed(project, _shownElement);
        SetPinned(FindSameNamed(project, _pinnedElement));
    }

    private bool IsLaunchedProject(GumProjectSave? loaded) =>
        loaded != null
        && !string.IsNullOrEmpty(loaded.FullFileName)
        && !string.IsNullOrEmpty(_launchedProjectPath)
        && new FilePath(loaded.FullFileName) == new FilePath(_launchedProjectPath);

    private static ElementSave? FindSameNamed(GumProjectSave project, ElementSave? element) =>
        element == null
            ? null
            : project.AllElements.FirstOrDefault(candidate => candidate.GetType() == element.GetType() && candidate.Name == element.Name);

    /// <inheritdoc/>
    public void RefreshIfRunning()
    {
        if (!IsRunning || !_isConvertedGumxPreview)
        {
            return;
        }

        GumProjectSave? project = _projectManager.GumProjectSave;
        if (project == null || string.IsNullOrEmpty(project.FullFileName))
        {
            return;
        }

        _previewGumxProjectionService.Project(project);
    }

    /// <summary>
    /// The message for <paramref name="element"/> in the tool's currently selected state (none when
    /// the default state is selected), with the tool's current sibling orderer.
    /// </summary>
    internal PreviewSelectionMessage BuildMessage(ElementSave element, bool activate)
    {
        PreviewSelectionMessage message = new PreviewSelectionMessage(element.Name)
        {
            SortByBatchKey = _isSortByBatchKey(),
            Activate = activate,
        };

        StateSave? state = _selectedState.SelectedStateSave;
        if (state != null && state != element.DefaultState && element.AllStates.Contains(state))
        {
            message.StateName = state.Name;
            message.CategoryName = element.Categories.FirstOrDefault(category => category.States.Contains(state))?.Name;
        }
        return message;
    }

    private void DeleteSelectionFileQuietly()
    {
        if (_selectionFilePath == null)
        {
            return;
        }
        try
        {
            File.Delete(_selectionFilePath);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
