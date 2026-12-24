using CommunityToolkit.Mvvm.Input;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services;
using Gum.Services.Dialogs;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace OrphanCodeFilePlugin;

/// <summary>
/// Business logic behind the tool's orphaned-code-file reporting, kept out of the
/// <c>MainOrphanCodeFilePlugin</c> (mirrors <see cref="ConvertToJsonPlugin.ConvertToJsonLogic"/>)
/// so it can be unit tested headlessly. Holds the most recent scan result, turns it into Errors tab
/// entries, and resolves an entry by moving the file to the Recycle Bin.
/// </summary>
public class OrphanCodeFileReporter
{
    private readonly IOrphanCodeFileScanService _scanService;
    private readonly IFileCommands _fileCommands;
    private readonly IDialogService _dialogService;
    private readonly IDispatcher _dispatcher;
    private readonly IOutputManager _outputManager;
    private readonly List<OrphanCodeFile> _orphans;
    private readonly List<UnreadableCodeSettings> _unreadableSettings;
    private CancellationTokenSource? _currentScan;
    private GumProjectSave? _scannedProject;

    public OrphanCodeFileReporter(
        IOrphanCodeFileScanService scanService,
        IFileCommands fileCommands,
        IDialogService dialogService,
        IDispatcher dispatcher,
        IOutputManager outputManager)
    {
        _scanService = scanService;
        _fileCommands = fileCommands;
        _dialogService = dialogService;
        _dispatcher = dispatcher;
        _outputManager = outputManager;
        _orphans = new List<OrphanCodeFile>();
        _unreadableSettings = new List<UnreadableCodeSettings>();
    }

    /// <summary>
    /// Runs the project-wide code file migration. When set, an orphan whose element still exists
    /// (left at an old path by a code settings change) offers this instead of Delete File (#5846).
    /// </summary>
    public Action? MigrateAction { get; set; }

    /// <summary>
    /// The orphans found by the most recent <see cref="RefreshAsync"/>, minus any already resolved.
    /// </summary>
    public IReadOnlyList<OrphanCodeFile> Orphans => _orphans;

    /// <summary>
    /// Raised on the UI thread whenever <see cref="Orphans"/> changes, so the host can refresh
    /// whatever displays it.
    /// </summary>
    public event Action? OrphansChanged;

    /// <summary>
    /// Drops the rows and any running scan when <paramref name="project"/> is not the project they were
    /// found for, since they would offer to delete that other project's files. Call it on the UI thread
    /// as soon as a project loads, even when the scan for it waits.
    /// </summary>
    public void ForgetOtherProject(GumProjectSave? project)
    {
        if (project == _scannedProject)
        {
            return;
        }
        _scannedProject = project;
        _currentScan?.Cancel();
        _currentScan = null;
        if (_orphans.Count > 0 || _unreadableSettings.Count > 0)
        {
            _orphans.Clear();
            _unreadableSettings.Clear();
            OrphansChanged?.Invoke();
        }
    }

    /// <summary>
    /// Re-runs the scan and replaces <see cref="Orphans"/>. The list clears as soon as the refresh
    /// starts when <paramref name="project"/> is a different project (or none) from the last refresh.
    /// Call it on the UI thread: the project is read there, the disk walk runs on the thread pool, and
    /// the result is posted back through <see cref="IDispatcher"/>, where <paramref name="onApplied"/>
    /// also runs. Starting a new refresh cancels the previous one and discards its result or failure. The
    /// returned task completes once the result has been posted, not applied. Read-only — nothing is
    /// deleted until <see cref="Resolve"/> is called.
    /// </summary>
    public async Task RefreshAsync(GumProjectSave? project, CodeOutputProjectSettings projectSettings,
        Action<OrphanCodeFileScanResult>? onApplied = null, CodeOutputProjectSettings? previousSettings = null)
    {
        // Rows found for another project go now rather than when this scan's result arrives. A rescan
        // of the same project keeps them.
        ForgetOtherProject(project);
        _currentScan?.Cancel();
        CancellationTokenSource scan = new CancellationTokenSource();
        _currentScan = scan;

        if (project == null)
        {
            return;
        }

        // Previous settings also walk the code root a settings edit moved away from.
        OrphanCodeFileScanPlan plan = previousSettings == null
            ? _scanService.CreatePlan(project, projectSettings)
            : _scanService.CreatePlan(project, projectSettings, previousSettings);

        OrphanCodeFileScanResult result;
        try
        {
            result = await Task.Run(() => _scanService.Execute(plan, scan.Token)).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception)
        {
            _dispatcher.Post(() => ReportFailure(scan, exception));
            return;
        }

        _dispatcher.Post(() => Apply(scan, result, onApplied));
    }

    private void ReportFailure(CancellationTokenSource scan, Exception exception)
    {
        ///////////////////Early Out///////////////////
        if (scan != _currentScan)
        {
            // Another project loaded or a newer refresh started; the old project's folder may be gone.
            return;
        }
        /////////////////End Early Out/////////////////

        _outputManager.AddError($"The orphaned code file scan failed: {exception.Message}");
    }

    private void Apply(CancellationTokenSource scan, OrphanCodeFileScanResult result,
        Action<OrphanCodeFileScanResult>? onApplied)
    {
        ///////////////////Early Out///////////////////
        if (scan != _currentScan)
        {
            // A newer refresh started while this one ran.
            return;
        }
        /////////////////End Early Out/////////////////

        _orphans.Clear();
        _orphans.AddRange(result.Orphans);
        _unreadableSettings.Clear();
        _unreadableSettings.AddRange(result.UnreadableSettings);

        if (result.TruncatedRoot != null)
        {
            _outputManager.AddError(OrphanCodeFileScanService.GetTruncatedMessage(result.TruncatedRoot));
        }

        OrphansChanged?.Invoke();
        onApplied?.Invoke(result);
    }

    /// <summary>
    /// Builds one Errors tab entry per orphan, each carrying an action that resolves it. An orphan
    /// whose file has since vanished (deleted outside the tool) is left out, since the scan result
    /// is only a snapshot (#6167). An element settings file the scan could not read gets an entry too,
    /// until it can be read.
    /// </summary>
    public IEnumerable<ErrorViewModel> CreateErrors()
    {
        List<OrphanCodeFile> existing = _orphans.ToList().Where(orphan => orphan.FilePath.Exists()).ToList();
        List<ErrorResult> results = OrphanCodeFileErrors.Create(existing);
        List<ErrorViewModel> errors = _unreadableSettings.Where(CodeOutputElementSettingsManager.IsStillUnreadable)
            .Select(unreadable => new ErrorViewModel
            {
                Code = UnreadableCodeSettings.ErrorCode,
                ElementName = unreadable.ElementName,
                Message = unreadable.Message
            })
            .ToList();
        for (int i = 0; i < existing.Count; i++)
        {
            OrphanCodeFile orphan = existing[i];
            Action? migrate = MigrateAction;
            bool isMigratable = migrate != null && ((OrphanCodeFileDetails)results[i].Details!).ElementExists;
            errors.Add(new ErrorViewModel
            {
                Code = results[i].Code,
                ElementName = results[i].ElementName,
                Message = results[i].Message,
                ActionName = isMigratable ? "Migrate Code Files" : "Delete File",
                ActionCommand = isMigratable ? new RelayCommand(migrate!) : new RelayCommand(() => Resolve(orphan))
            });
        }
        return errors;
    }

    /// <summary>
    /// Moves an orphaned file to the Recycle Bin and drops it from <see cref="Orphans"/>. A generated
    /// file goes immediately — it is a pure function of its element, so removing it is lossless.
    /// Anything else is user-authored or hand-configured, so it is confirmed first.
    /// </summary>
    public void Resolve(OrphanCodeFile orphan)
    {
        if (orphan.Kind != OrphanCodeFileKind.Generated)
        {
            bool confirmed = _dialogService.ShowYesNoMessage(
                $"{orphan.FilePath.FullPath}\n\nThis file is not regenerated by Gum, so removing it loses " +
                "anything it contains. Move it to the Recycle Bin?",
                "Delete Orphaned File?");

            if (!confirmed)
            {
                return;
            }
        }

        try
        {
            _fileCommands.MoveToRecycleBin(orphan.FilePath);
        }
        catch (IOException)
        {
            if (orphan.FilePath.Exists())
            {
                // Already reported to Output; the orphan stays listed so the user can retry.
                return;
            }
            // The file vanished since the scan, so there is nothing left to delete (#6167).
        }
        _orphans.Remove(orphan);
        OrphansChanged?.Invoke();
    }
}
