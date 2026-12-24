using CodeOutputPlugin.Manager;
using Gum.ViewModels;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Localization;
using Gum.Managers;
using Gum.Messages;
using Gum.Plugins.BaseClasses;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using OrphanCodeFilePlugin;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.Plugins.InternalPlugins.OrphanCodeFiles;

/// <summary>
/// Surfaces code files left behind on disk when an element was deleted, renamed, or moved without
/// the code files being reconciled (issue #4422). Scans on project load and from the
/// <b>Content</b> ▸ <b>Scan for Orphaned Code Files</b> menu item, and reports through the Errors
/// tab with a per-file Delete action. <b>Content</b> ▸ <b>Migrate Code Files</b> moves files left at
/// old paths by a code settings change, and <b>Restore Last Code File Migration</b> undoes it (#5846).
/// A namespace or inheritance settings change offers to rewrite custom code headers in place (#5855).
/// All logic lives in <see cref="OrphanCodeFileReporter"/>, <see cref="OrphanCodeFileScanService"/>
/// and <see cref="CodeFileMigrator"/> — this plugin is menu/event plumbing only.
/// </summary>
[Export(typeof(PluginBase))]
internal class MainOrphanCodeFilePlugin : PluginBase
{
    public override string FriendlyName => "Orphan Code File Plugin";

    private readonly OrphanCodeFileReporter _reporter;
    private readonly CodeFileMigrator _migrator;
    private readonly ICustomCodeHeaderUpdater _headerUpdater;
    private readonly CodeOutputProjectSettingsManager _projectSettingsManager;
    private readonly IProjectState _projectState;
    private readonly IMessenger _messenger;
    private readonly DeferredProjectLoad _deferredProjectLoad;

    [ImportingConstructor]
    public MainOrphanCodeFilePlugin(
        INameVerifier nameVerifier,
        LocalizationService localizationService,
        IProjectState projectState,
        IOutputManager outputManager,
        IFileCommands fileCommands,
        IDialogService dialogService,
        IMessenger messenger,
        IDispatcher dispatcher,
        IGuiCommands guiCommands,
        IRetryService retryService,
        IProjectRestrictions projectRestrictions)
    {
        _projectState = projectState;
        _messenger = messenger;
        _deferredProjectLoad = new DeferredProjectLoad(dispatcher, projectState);

        // The code generation pipeline is built per-plugin rather than resolved from DI, matching
        // how MainCodeOutputPlugin and the CLI assemble it.
        IProjectDirectoryProvider projectDirectoryProvider = new ProjectStateDirectoryProvider(projectState);
        var codeGenerationNameVerifier = new CodeGenerationNameVerifier(nameVerifier);
        ICodeGenLogger logger = new ToolCodeGenLogger(outputManager);
        // The scan's services come from the factory gumcli check also uses.
        OrphanCodeFileScanPipeline pipeline = OrphanCodeFileScanPipeline.Create(
            projectDirectoryProvider, codeGenerationNameVerifier, localizationService, projectRestrictions);
        CodeOutputElementSettingsManager elementSettingsManager = pipeline.ElementSettingsManager;
        CodeGenerator codeGenerator = pipeline.CodeGenerator;
        CodeGenerationFileLocationsService fileLocationsService = pipeline.FileLocationsService;

        _projectSettingsManager = new CodeOutputProjectSettingsManager(logger, projectDirectoryProvider);

        IOrphanCodeFileScanService scanService = pipeline.ScanService;

        var customCodeGenerator = new CustomCodeGenerator(codeGenerator, codeGenerationNameVerifier);
        var codeGenerationService = new CodeGenerationService(guiCommands, codeGenerator, dialogService,
            customCodeGenerator, codeGenerationNameVerifier, projectDirectoryProvider, retryService);
        // Under the tool's user data folder, outside any repo, and honoring --user-data.
        var backupService = new CodeFileBackupService(
            Path.Combine(FileManager.UserApplicationDataForThisApplication, "CodeFileBackups"), () => DateTime.UtcNow);

        _migrator = new CodeFileMigrator(
            new CodeFileMigrationPlanner(codeGenerator, fileLocationsService, elementSettingsManager, new CustomCodeStubDetector()),
            new CodeFileMigrationPlanFormatter(),
            new CodeFileMigrationApplier(backupService, fileCommands,
                new CustomCodeHeaderRewriter(codeGenerator, customCodeGenerator), elementSettingsManager),
            backupService,
            new ElementCodeRegenerator(codeGenerationService),
            dialogService);

        _headerUpdater = new CustomCodeHeaderUpdater(codeGenerator, fileLocationsService, elementSettingsManager,
            new CustomCodeHeaderRewriter(codeGenerator, customCodeGenerator), backupService,
            new ElementCodeRegenerator(codeGenerationService), dialogService);

        _reporter = new OrphanCodeFileReporter(scanService, fileCommands, dialogService, dispatcher, outputManager);
        _reporter.OrphansChanged += () =>
            _messenger.Send(new RequestErrorRefreshMessage { RequestingPlugin = this });
        // A row whose element still exists migrates the whole project instead of deleting one file.
        _reporter.MigrateAction = HandleMigrateRequested;

        _messenger.Register<CodeFileLocationsChangedMessage>(this,
            (_, message) => HandleCodeFileLocationsChanged(message));
        _messenger.Register<CustomCodeHeadersChangedMessage>(this,
            (_, message) => HandleCustomCodeHeadersChanged(message));
    }

    public override void StartUp()
    {
        AddMenuEntry(new[] { "Content", "Scan for Orphaned Code Files…" }, HandleScanRequested, ContextMenuIconKeys.FindOrphans);
        AddMenuEntry(new[] { "Content", "Migrate Code Files…" }, HandleMigrateRequested, ContextMenuIconKeys.MigrateFiles);
        AddMenuEntry(new[] { "Content", "Restore Last Code File Migration…" }, HandleRestoreRequested, ContextMenuIconKeys.RestoreMigration);

        this.ProjectLoad += HandleProjectLoad;
        this.GetAllErrors += HandleGetAllErrors;
    }

    public override bool ShutDown(PluginShutDownReason shutDownReason) => true;

    private IEnumerable<ErrorViewModel> HandleGetAllErrors()
    {
        List<ErrorViewModel> errors = _reporter.CreateErrors().ToList();
        foreach (ErrorViewModel error in errors)
        {
            error.OwnerPlugin = this;
        }
        return errors;
    }

    // The previous project's rows go at once, so nothing offers to delete its files meanwhile. The
    // scan waits until after the load notification, so the tree draws first: planning it takes hundreds
    // of ms. Not awaited: the scan walks the disk off the UI thread and posts its result back (#5140).
    private void HandleProjectLoad(GumProjectSave project)
    {
        _reporter.ForgetOtherProject(project);
        _deferredProjectLoad.Post(project, FriendlyName, loaded => _ = Refresh(loaded, onApplied: null));
    }

    private void HandleScanRequested()
    {
        _ = Refresh(_projectState.GumProjectSave, ShowScanSummary);
    }

    // Rescans first so the plan reflects the disk now, and again afterwards so the Errors tab
    // drops the migrated files (#5846).
    private void HandleMigrateRequested()
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project?.FullFileName == null)
        {
            return;
        }

        CodeOutputProjectSettings settings = _projectSettingsManager.CreateOrLoadSettingsForProject();
        _ = _reporter.RefreshAsync(project, settings, result =>
        {
            _migrator.Migrate(project, project.FullFileName, settings, result);
            _ = Refresh(project, onApplied: null);
        });
    }

    // A Code tab edit moved where code files belong: scan the old code root too, and offer the
    // migration, naming the edit. Says nothing when no file is left at an old path.
    private void HandleCodeFileLocationsChanged(CodeFileLocationsChangedMessage message)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project?.FullFileName == null)
        {
            return;
        }

        _ = _reporter.RefreshAsync(project, message.Current, result =>
        {
            _migrator.Migrate(project, project.FullFileName, message.Current, result, message.Description);
            _ = Refresh(project, onApplied: null);
        }, message.Previous);
    }

    // A Code tab edit changed what custom code files must declare: offer to rewrite the stale ones.
    private void HandleCustomCodeHeadersChanged(CustomCodeHeadersChangedMessage message)
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project?.FullFileName == null)
        {
            return;
        }

        message.RegeneratedElementNames.AddRange(
            _headerUpdater.Update(project, project.FullFileName, message.Current, message.Description, message.Previous));
    }

    private void HandleRestoreRequested()
    {
        GumProjectSave? project = _projectState.GumProjectSave;
        if (project?.FullFileName == null)
        {
            return;
        }

        _migrator.RestoreLast(project.FullFileName);
        _ = Refresh(project, onApplied: null);
    }

    private void ShowScanSummary(OrphanCodeFileScanResult result)
    {
        int count = result.Orphans.Count;
        string message = count == 0
            ? "No orphaned code files were found."
            : $"Found {count} orphaned code file(s). They are listed in the Errors tab, each with a " +
                "Delete File action.\n\nNote that Gum only recognizes files it generated, so extra " +
                "hand-written partial classes are never reported.";
        if (result.UnreadableSettings.Count > 0)
        {
            string skipped = OrphanCodeFileScanService.GetUnreadableSettingsMessage(result.UnreadableSettings);
            message = count == 0 ? skipped : message + "\n\n" + skipped;
        }
        if (result.TruncatedRoot != null)
        {
            message += "\n\n" + OrphanCodeFileScanService.GetTruncatedMessage(result.TruncatedRoot);
        }
        _dialogService.ShowMessage(message, "Scan for Orphaned Code Files");
    }

    private Task Refresh(GumProjectSave? project, Action<OrphanCodeFileScanResult>? onApplied) =>
        // The reporter raises OrphansChanged, which is what sends the Errors tab refresh message.
        _reporter.RefreshAsync(project, _projectSettingsManager.CreateOrLoadSettingsForProject(), onApplied);
}
