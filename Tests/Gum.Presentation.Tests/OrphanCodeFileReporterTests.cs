using Gum.Commands;
using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services;
using Gum.Services.Dialogs;
using Moq;
using OrphanCodeFilePlugin;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.Presentation.Tests;

/// <summary>
/// Tests for <see cref="OrphanCodeFileReporter"/> — the headless half of the tool's orphaned code
/// file reporting: running the scan off the UI thread, turning results into Errors tab entries and
/// resolving them (issues #4422, #5140).
/// </summary>
public class OrphanCodeFileReporterTests : BaseTestClass
{
    private readonly Mock<IOrphanCodeFileScanService> _scanService;
    private readonly Mock<IFileCommands> _fileCommands;
    private readonly Mock<IDialogService> _dialogService;
    private readonly Mock<IOutputManager> _outputManager;
    private readonly QueuedDispatcher _dispatcher;
    private readonly OrphanCodeFileReporter _sut;

    public OrphanCodeFileReporterTests()
    {
        _scanService = new Mock<IOrphanCodeFileScanService>();
        _fileCommands = new Mock<IFileCommands>();
        _dialogService = new Mock<IDialogService>();
        _outputManager = new Mock<IOutputManager>();
        _dispatcher = new QueuedDispatcher();
        _scanService
            .Setup(x => x.CreatePlan(It.IsAny<GumProjectSave>(), It.IsAny<CodeOutputProjectSettings>()))
            .Returns(CreateEmptyPlan);
        _sut = new OrphanCodeFileReporter(_scanService.Object, _fileCommands.Object, _dialogService.Object,
            _dispatcher, _outputManager.Object);
    }

    [Fact]
    public async Task CreateErrors_ShouldIncludeFilePathAndActionPerOrphan()
    {
        OrphanCodeFile orphan = new OrphanCodeFile(
            CreateExistingFile("DeletedScreen.Generated.cs"), OrphanCodeFileKind.Generated, "DeletedScreen");
        ArrangeScan(orphan);
        await RefreshAndApplyAsync();

        List<ErrorViewModel> errors = _sut.CreateErrors().ToList();

        errors.Count.ShouldBe(1);
        errors[0].Message.ShouldContain("DeletedScreen.Generated.cs");
        errors[0].Code.ShouldBe("GUM0005");
        errors[0].HasAction.ShouldBeTrue();
        errors[0].ElementName.ShouldBe("DeletedScreen");
    }

    [Fact]
    public async Task CreateErrors_ListsAnUnreadableCodeSettingsFile_UntilItCanBeRead()
    {
        FilePath settingsFile = CreateExistingFile("Button.codsj");
        File.WriteAllText(settingsFile.FullPath, "{");
        _scanService
            .Setup(x => x.Execute(It.IsAny<OrphanCodeFileScanPlan>(), It.IsAny<CancellationToken>()))
            .Returns(new OrphanCodeFileScanResult(Array.Empty<OrphanCodeFile>(), truncatedRoot: null, codeRoot: "/game/")
            {
                UnreadableSettings = new[] { new UnreadableCodeSettings("Button", settingsFile, "cut off") }
            });
        await RefreshAndApplyAsync();

        ErrorViewModel error = _sut.CreateErrors().Single();
        error.Code.ShouldBe("GUM0058");
        error.ElementName.ShouldBe("Button");
        error.Message.ShouldContain("Button.codsj");

        File.WriteAllText(settingsFile.FullPath, "{}");
        _sut.CreateErrors().ShouldBeEmpty();
    }

    [Fact]
    public async Task OrphansChanged_ShouldRaise_OnRefreshAndOnResolve()
    {
        FilePath filePath = new FilePath("/game/Screens/DeletedScreen.Generated.cs");
        OrphanCodeFile orphan = new OrphanCodeFile(filePath, OrphanCodeFileKind.Generated, "DeletedScreen");
        ArrangeScan(orphan);
        int raiseCount = 0;
        _sut.OrphansChanged += () => raiseCount++;

        await RefreshAndApplyAsync();
        _sut.Resolve(orphan);

        raiseCount.ShouldBe(2);
    }

    [Fact]
    public async Task RefreshAsync_ShouldWalkDiskOffTheCallingThread_AndApplyResultThroughDispatcher()
    {
        // Project load runs on the UI thread; a code root resolving to a huge folder froze the tool (#5140).
        int callingThread = Environment.CurrentManagedThreadId;
        int executeThread = callingThread;
        OrphanCodeFile orphan = new OrphanCodeFile(
            new FilePath("/game/Screens/DeletedScreen.Generated.cs"), OrphanCodeFileKind.Generated, "DeletedScreen");
        _scanService
            .Setup(x => x.Execute(It.IsAny<OrphanCodeFileScanPlan>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                executeThread = Environment.CurrentManagedThreadId;
                return new OrphanCodeFileScanResult(new[] { orphan }, truncatedRoot: null, codeRoot: "/game/");
            });

        await _sut.RefreshAsync(new GumProjectSave(), new CodeOutputProjectSettings());

        executeThread.ShouldNotBe(callingThread);
        _sut.Orphans.ShouldBeEmpty("the result must wait for the UI thread");
        _dispatcher.RunPending();
        _sut.Orphans.ShouldBe(new[] { orphan });
    }

    [Fact]
    public async Task RefreshAsync_ShouldDiscardAnOlderScan_WhenANewerOneStarted()
    {
        OrphanCodeFile staleOrphan = new OrphanCodeFile(
            new FilePath("/old/Stale.Generated.cs"), OrphanCodeFileKind.Generated, "Stale");
        OrphanCodeFile currentOrphan = new OrphanCodeFile(
            new FilePath("/new/Current.Generated.cs"), OrphanCodeFileKind.Generated, "Current");
        ArrangeScan(staleOrphan);
        int olderAppliedCount = 0;
        await _sut.RefreshAsync(new GumProjectSave(), new CodeOutputProjectSettings(), _ => olderAppliedCount++);
        ArrangeScan(currentOrphan);

        await _sut.RefreshAsync(new GumProjectSave(), new CodeOutputProjectSettings());
        _dispatcher.RunPending();

        _sut.Orphans.ShouldBe(new[] { currentOrphan });
        olderAppliedCount.ShouldBe(0);
    }

    [Fact]
    public async Task RefreshAsync_ShouldWriteError_WhenScanThrows()
    {
        _scanService
            .Setup(x => x.Execute(It.IsAny<OrphanCodeFileScanPlan>(), It.IsAny<CancellationToken>()))
            .Throws(new InvalidOperationException("disk exploded"));

        await RefreshAndApplyAsync();

        _outputManager.Verify(x => x.AddError(It.Is<string>(message => message.Contains("disk exploded"))), Times.Once);
    }

    [Fact]
    public async Task RefreshAsync_ShouldWriteNoError_WhenTheScanFailsAfterAnotherProjectLoaded()
    {
        using ManualResetEventSlim scanStarted = new ManualResetEventSlim();
        using ManualResetEventSlim projectReplaced = new ManualResetEventSlim();
        TimeSpan hangLimit = TimeSpan.FromSeconds(30);
        _scanService
            .Setup(x => x.Execute(It.IsAny<OrphanCodeFileScanPlan>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                scanStarted.Set();
                projectReplaced.Wait(hangLimit);
                throw new DirectoryNotFoundException("the old project's folder is gone");
            });
        Task scan = _sut.RefreshAsync(new GumProjectSave(), new CodeOutputProjectSettings());
        scanStarted.Wait(hangLimit).ShouldBeTrue();

        _sut.ForgetOtherProject(new GumProjectSave());
        projectReplaced.Set();
        await scan;
        _dispatcher.RunPending();

        _outputManager.Verify(x => x.AddError(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RefreshAsync_ShouldWriteNoError_WhenAnotherProjectLoadsBeforeTheFailureIsReported()
    {
        _scanService
            .Setup(x => x.Execute(It.IsAny<OrphanCodeFileScanPlan>(), It.IsAny<CancellationToken>()))
            .Throws(new DirectoryNotFoundException("the old project's folder is gone"));
        await _sut.RefreshAsync(new GumProjectSave(), new CodeOutputProjectSettings());

        _sut.ForgetOtherProject(new GumProjectSave());
        _dispatcher.RunPending();

        _outputManager.Verify(x => x.AddError(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RefreshAsync_ShouldWarnInOutput_WhenScanWasTruncated()
    {
        _scanService
            .Setup(x => x.Execute(It.IsAny<OrphanCodeFileScanPlan>(), It.IsAny<CancellationToken>()))
            .Returns(new OrphanCodeFileScanResult(Array.Empty<OrphanCodeFile>(), truncatedRoot: "C:/Users/me/AppData/Local/",
                codeRoot: "C:/Users/me/AppData/Local/"));

        await RefreshAndApplyAsync();

        _outputManager.Verify(x => x.AddError(It.Is<string>(message =>
            message.Contains("C:/Users/me/AppData/Local/"))), Times.Once);
    }

    [Fact]
    public async Task Refresh_ShouldClearOrphans_WhenProjectIsNull()
    {
        ArrangeScan(new OrphanCodeFile(
            new FilePath("/game/Screens/DeletedScreen.Generated.cs"), OrphanCodeFileKind.Generated, "DeletedScreen"));
        await RefreshAndApplyAsync();

        await _sut.RefreshAsync(project: null, new CodeOutputProjectSettings());
        _dispatcher.RunPending();

        _sut.Orphans.ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_ShouldDropThePreviousProjectsOrphans_BeforeScanningANewProject()
    {
        // A row left over from the old project would offer to delete that project's file (#5290).
        ArrangeScan(new OrphanCodeFile(
            new FilePath("/old/Stale.Generated.cs"), OrphanCodeFileKind.Generated, "Stale"));
        await _sut.RefreshAsync(new GumProjectSave(), new CodeOutputProjectSettings());
        _dispatcher.RunPending();
        int raiseCount = 0;
        _sut.OrphansChanged += () => raiseCount++;

        await _sut.RefreshAsync(new GumProjectSave(), new CodeOutputProjectSettings());

        _sut.Orphans.ShouldBeEmpty("the new project's scan result is still waiting for the UI thread");
        raiseCount.ShouldBe(1);
    }

    [Fact]
    public async Task RefreshAsync_ShouldKeepOrphans_WhileRescanningTheSameProject()
    {
        OrphanCodeFile orphan = new OrphanCodeFile(
            new FilePath("/game/Screens/DeletedScreen.Generated.cs"), OrphanCodeFileKind.Generated, "DeletedScreen");
        ArrangeScan(orphan);
        GumProjectSave project = new GumProjectSave();
        await _sut.RefreshAsync(project, new CodeOutputProjectSettings());
        _dispatcher.RunPending();

        await _sut.RefreshAsync(project, new CodeOutputProjectSettings());

        _sut.Orphans.ShouldBe(new[] { orphan });
    }

    [Fact]
    public async Task Resolve_ShouldMoveGeneratedFileToRecycleBin_WithoutPrompting()
    {
        FilePath filePath = new FilePath("/game/Screens/DeletedScreen.Generated.cs");
        OrphanCodeFile orphan = new OrphanCodeFile(filePath, OrphanCodeFileKind.Generated, "DeletedScreen");
        ArrangeScan(orphan);
        await RefreshAndApplyAsync();

        _sut.Resolve(orphan);

        _fileCommands.Verify(x => x.MoveToRecycleBin(filePath), Times.Once);
        _dialogService.Verify(
            x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()), Times.Never);
        _sut.Orphans.ShouldBeEmpty();
    }

    [Fact]
    public async Task Resolve_WhenTheFileCannotBeTrashed_KeepsTheOrphanInsteadOfThrowing()
    {
        FilePath filePath = CreateExistingFile("DeletedScreen.Generated.cs");
        OrphanCodeFile orphan = new OrphanCodeFile(filePath, OrphanCodeFileKind.Generated, "DeletedScreen");
        ArrangeScan(orphan);
        await RefreshAndApplyAsync();
        _fileCommands.Setup(x => x.MoveToRecycleBin(filePath)).Throws(new System.IO.IOException("locked"));

        _sut.Resolve(orphan);

        _sut.Orphans.ShouldBe(new[] { orphan });
    }

    [Fact]
    public async Task Resolve_WhenTheFileIsAlreadyGone_DropsTheOrphan()
    {
        // #6167: the file was deleted outside the tool, the recycle bin throws for a missing file, and
        // the row stayed forever because Delete File could never succeed.
        FilePath filePath = new FilePath(Path.Combine(Path.GetTempPath(), "Gum6167", "Gone.Generated.cs"));
        OrphanCodeFile orphan = new OrphanCodeFile(filePath, OrphanCodeFileKind.Generated, "Gone");
        ArrangeScan(orphan);
        await RefreshAndApplyAsync();
        _fileCommands.Setup(x => x.MoveToRecycleBin(filePath)).Throws(new FileNotFoundException("gone"));

        _sut.Resolve(orphan);

        _sut.Orphans.ShouldBeEmpty();
    }

    [Fact]
    public async Task CreateErrors_OmitsAnOrphan_WhoseFileWasDeletedAfterTheScan()
    {
        // #6167: any Errors tab refresh should re-check the disk instead of replaying the old scan.
        FilePath filePath = CreateExistingFile("Hud.Generated.cs");
        OrphanCodeFile orphan = new OrphanCodeFile(filePath, OrphanCodeFileKind.Generated, "Hud");
        ArrangeScan(orphan);
        await RefreshAndApplyAsync();
        File.Delete(filePath.FullPath);

        List<ErrorViewModel> errors = _sut.CreateErrors().ToList();

        errors.ShouldBeEmpty();
    }

    [Fact]
    public async Task Resolve_ShouldNotRemoveCustomCodeFile_WhenUserDeclines()
    {
        FilePath filePath = new FilePath("/game/Screens/DeletedScreen.cs");
        OrphanCodeFile orphan = new OrphanCodeFile(filePath, OrphanCodeFileKind.CustomCode, "DeletedScreen");
        ArrangeScan(orphan);
        await RefreshAndApplyAsync();
        _dialogService
            .Setup(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()))
            .Returns(MessageDialogResult.Negative);

        _sut.Resolve(orphan);

        _fileCommands.Verify(x => x.MoveToRecycleBin(It.IsAny<FilePath>()), Times.Never);
        _sut.Orphans.Count.ShouldBe(1);
    }

    [Fact]
    public async Task Resolve_ShouldPromptBeforeRemovingCustomCodeFile()
    {
        FilePath filePath = new FilePath("/game/Screens/DeletedScreen.cs");
        OrphanCodeFile orphan = new OrphanCodeFile(filePath, OrphanCodeFileKind.CustomCode, "DeletedScreen");
        ArrangeScan(orphan);
        await RefreshAndApplyAsync();
        _dialogService
            .Setup(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()))
            .Returns(MessageDialogResult.Affirmative);

        _sut.Resolve(orphan);

        _fileCommands.Verify(x => x.MoveToRecycleBin(filePath), Times.Once);
        _sut.Orphans.ShouldBeEmpty();
    }

    [Fact]
    public async Task RefreshAsync_WithPreviousSettings_PlansAScanOfTheOldCodeRootToo()
    {
        GumProjectSave project = new GumProjectSave();
        CodeOutputProjectSettings current = new CodeOutputProjectSettings { CodeProjectRoot = "New/" };
        CodeOutputProjectSettings previous = new CodeOutputProjectSettings { CodeProjectRoot = "Old/" };
        _scanService.Setup(x => x.CreatePlan(project, current, previous)).Returns(CreateEmptyPlan);
        ArrangeScan();

        await _sut.RefreshAsync(project, current, previousSettings: previous);

        _scanService.Verify(x => x.CreatePlan(project, current, previous), Times.Once);
    }

    [Fact]
    public async Task CreateErrors_OffersMigrate_ForAFileWhoseElementStillExists_AndDeleteForTheRest()
    {
        // A file left at an old path by a settings change belongs to a live element; deleting it one
        // row at a time is how custom code gets lost, so its row migrates the whole project instead.
        GumProjectSave project = new GumProjectSave();
        project.Components.Add(new ComponentSave { Name = "Controls/Button" });
        Gum.Managers.ObjectFinder.Self.GumProjectSave = project;
        ArrangeScan(
            new OrphanCodeFile(CreateExistingFile("ButtonRuntime.cs"), OrphanCodeFileKind.CustomCode, "Controls/Button"),
            new OrphanCodeFile(CreateExistingFile("Gone.cs"), OrphanCodeFileKind.CustomCode, "Gone"));
        await RefreshAndApplyAsync();
        int migrations = 0;
        _sut.MigrateAction = () => migrations++;

        List<ErrorViewModel> errors = _sut.CreateErrors().ToList();
        errors[0].ActionCommand!.Execute(null);

        errors.Select(error => error.ActionName).ShouldBe(new[] { "Migrate Code Files", "Delete File" });
        errors[0].Message.ShouldStartWith("Custom code file left at an old path by a code settings change:");
        migrations.ShouldBe(1);
        _fileCommands.Verify(x => x.MoveToRecycleBin(It.IsAny<FilePath>()), Times.Never);
    }

    // The reporter drops orphans whose file is gone, so a row that should show needs a real file.
    private static FilePath CreateExistingFile(string name)
    {
        string directory = Path.Combine(Path.GetTempPath(), "Gum6167", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, name);
        File.WriteAllText(path, "// code");
        return new FilePath(path);
    }

    [Fact]
    public async Task ForgetOtherProject_ClearsTheRowsAtOnce_WhenAnotherProjectLoads()
    {
        // A project load defers its scan; the previous project's rows must not offer to delete its files meanwhile.
        OrphanCodeFile orphan = new OrphanCodeFile(
            new FilePath("/a/Screens/DeletedScreen.Generated.cs"), OrphanCodeFileKind.Generated, "DeletedScreen");
        ArrangeScan(orphan);
        await RefreshAndApplyAsync();
        int raiseCount = 0;
        _sut.OrphansChanged += () => raiseCount++;

        _sut.ForgetOtherProject(new GumProjectSave());

        _sut.Orphans.ShouldBeEmpty();
        raiseCount.ShouldBe(1);
    }

    [Fact]
    public async Task ForgetOtherProject_DropsAScanStillRunningForThePreviousProject()
    {
        OrphanCodeFile orphan = new OrphanCodeFile(
            new FilePath("/a/Screens/DeletedScreen.Generated.cs"), OrphanCodeFileKind.Generated, "DeletedScreen");
        ArrangeScan(orphan);
        await _sut.RefreshAsync(new GumProjectSave(), new CodeOutputProjectSettings());

        _sut.ForgetOtherProject(new GumProjectSave());
        _dispatcher.RunPending();

        _sut.Orphans.ShouldBeEmpty();
    }

    [Fact]
    public async Task ForgetOtherProject_KeepsTheRows_ForTheSameProject()
    {
        GumProjectSave project = new GumProjectSave();
        OrphanCodeFile orphan = new OrphanCodeFile(
            new FilePath("/a/Screens/DeletedScreen.Generated.cs"), OrphanCodeFileKind.Generated, "DeletedScreen");
        ArrangeScan(orphan);
        await _sut.RefreshAsync(project, new CodeOutputProjectSettings());
        _dispatcher.RunPending();

        _sut.ForgetOtherProject(project);

        _sut.Orphans.ShouldBe(new[] { orphan });
    }

    private async Task RefreshAndApplyAsync()
    {
        await _sut.RefreshAsync(new GumProjectSave(), new CodeOutputProjectSettings());
        _dispatcher.RunPending();
    }

    private void ArrangeScan(params OrphanCodeFile[] orphans) =>
        _scanService
            .Setup(x => x.Execute(It.IsAny<OrphanCodeFileScanPlan>(), It.IsAny<CancellationToken>()))
            .Returns(new OrphanCodeFileScanResult(orphans, truncatedRoot: null, codeRoot: "/game/"));

    private static OrphanCodeFileScanPlan CreateEmptyPlan() => new OrphanCodeFileScanPlan(
        "/game/", new HashSet<FilePath>(), new HashSet<FilePath>(), new List<string>(), new HashSet<FilePath>());

    /// <summary>Holds posted work until <see cref="RunPending"/>, standing in for the UI thread.</summary>
    private sealed class QueuedDispatcher : IDispatcher
    {
        private readonly Queue<Action> _pending = new Queue<Action>();

        public void Invoke(Action action) => action();

        public void Post(Action action)
        {
            lock (_pending)
            {
                _pending.Enqueue(action);
            }
        }

        public void RunPending()
        {
            while (true)
            {
                Action action;
                lock (_pending)
                {
                    if (_pending.Count == 0)
                    {
                        return;
                    }
                    action = _pending.Dequeue();
                }
                action();
            }
        }
    }
}
