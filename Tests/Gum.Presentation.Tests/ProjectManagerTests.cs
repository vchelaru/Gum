using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Gum;
using Gum.CommandLine;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.Startup;
using Gum.ToolCommands;
using Gum.ToolStates;
using Moq;
using Shouldly;
using ToolsUtilities;
using Xunit;

namespace Gum.Presentation.Tests;

public class ProjectManagerTests : BaseTestClass
{
    private readonly Mock<ISelectedState> _selectedState;
    private readonly Mock<IElementCommands> _elementCommands;
    private readonly Mock<IDialogService> _dialogService;
    private readonly Mock<IGuiCommands> _guiCommands;
    private readonly Mock<IFileCommands> _fileCommands;
    private readonly Mock<IMessenger> _messenger;
    private readonly Mock<IFileWatchManager> _fileWatchManager;
    private readonly Mock<IStandardElementsManagerGumTool> _standardElementsManagerGumTool;
    private readonly Mock<IRetryService> _retryService;
    private readonly Mock<ICommandLineManager> _commandLineManager;
    private readonly Mock<IPluginManager> _pluginManager;
    private readonly Mock<IHotkeyManager> _hotkeyManager;
    private readonly Mock<IGumProjectRepairLogic> _gumProjectRepairLogic;
    private readonly Mock<IFilePickingFolderProvider> _filePickingFolderProvider;
    private readonly Mock<INewProjectLogic> _newProjectLogic;
    private readonly Mock<IFileSystemRevealService> _fileSystemRevealService;
    private readonly Mock<IProjectOpenRequestRouter> _projectOpenRequests;
    private readonly Mock<ILastProjectLoadMarker> _lastProjectLoadMarker;
    private readonly UnsavedChangesTracker _unsavedChangesTracker;
    private readonly ProjectManager _projectManager;

    public ProjectManagerTests()
    {
        _selectedState = new Mock<ISelectedState>();
        _elementCommands = new Mock<IElementCommands>();
        _dialogService = new Mock<IDialogService>();
        _guiCommands = new Mock<IGuiCommands>();
        _fileCommands = new Mock<IFileCommands>();
        _messenger = new Mock<IMessenger>();
        _fileWatchManager = new Mock<IFileWatchManager>();
        _standardElementsManagerGumTool = new Mock<IStandardElementsManagerGumTool>();
        _retryService = new Mock<IRetryService>();
        _commandLineManager = new Mock<ICommandLineManager>();
        _pluginManager = new Mock<IPluginManager>();
        _hotkeyManager = new Mock<IHotkeyManager>();
        _gumProjectRepairLogic = new Mock<IGumProjectRepairLogic>();
        _filePickingFolderProvider = new Mock<IFilePickingFolderProvider>();
        _newProjectLogic = new Mock<INewProjectLogic>();
        _fileSystemRevealService = new Mock<IFileSystemRevealService>();
        _projectOpenRequests = new Mock<IProjectOpenRequestRouter>();
        _lastProjectLoadMarker = new Mock<ILastProjectLoadMarker>();
        _unsavedChangesTracker = new UnsavedChangesTracker();

        _projectManager = new ProjectManager(
            _selectedState.Object,
            new Lazy<IElementCommands>(() => _elementCommands.Object),
            _dialogService.Object,
            _guiCommands.Object,
            new Lazy<IFileCommands>(() => _fileCommands.Object),
            _messenger.Object,
            new Lazy<IFileWatchManager>(() => _fileWatchManager.Object),
            _standardElementsManagerGumTool.Object,
            _retryService.Object,
            new Lazy<ICommandLineManager>(() => _commandLineManager.Object),
            _pluginManager.Object,
            new Lazy<IHotkeyManager>(() => _hotkeyManager.Object),
            _gumProjectRepairLogic.Object,
            _filePickingFolderProvider.Object,
            new Lazy<INewProjectLogic>(() => _newProjectLogic.Object),
            _fileSystemRevealService.Object,
            _projectOpenRequests.Object,
            _lastProjectLoadMarker.Object,
            _unsavedChangesTracker,
            new ProjectLoadFills());
    }

    [Fact]
    public void ForceAutoSave_ReadsTrueOnlyInsideItsScopes_AndLeavesTheSettingAlone()
    {
        _projectManager.AutoSave = false;

        IDisposable outer = _projectManager.ForceAutoSave();
        IDisposable inner = _projectManager.ForceAutoSave();
        _projectManager.AutoSave.ShouldBeTrue();
        _projectManager.GeneralSettingsFile.AutoSave.ShouldBeFalse("the user's setting is not changed");
        inner.Dispose();
        inner.Dispose();
        _projectManager.AutoSave.ShouldBeTrue("the outer scope is still open");
        outer.Dispose();

        _projectManager.AutoSave.ShouldBeFalse();
    }

    [Fact]
    public void CreateNewProject_FillsCanvasSizesBeforePlugins_AndTheirAutoSavesAreIgnoredDuringTheLoad()
    {
        StandardElementsManager.Self.Initialize();
        StandardElementsManager.Self.RegisterExtendedDefaultStates();
        int sizesSeenByPlugins = -1;
        bool loadingSeenByPlugins = false;
        _pluginManager.Setup(p => p.ProjectLoad(It.IsAny<GumProjectSave>()))
            .Callback<GumProjectSave>(project =>
            {
                sizesSeenByPlugins = project.CustomCanvasSizes?.Count ?? 0;
                loadingSeenByPlugins = _projectManager.IsNotifyingProjectLoad;
            });

        _projectManager.CreateNewProject();

        sizesSeenByPlugins.ShouldBe(ProjectLoadFills.DefaultCanvasSizes.Count);
        loadingSeenByPlugins.ShouldBeTrue();
        _projectManager.IsNotifyingProjectLoad.ShouldBeFalse();
        _unsavedChangesTracker.HasAnyUnsavedChanges(_projectManager.GumProjectSave!).ShouldBeFalse();
    }

    [Fact]
    public async Task Initialize_CallsCreateNewProject_WhenShiftHeldAtStartup()
    {
        // Pins the relocation of the startup shift-check off WinForms' Control.ModifierKeys
        // (#3863) onto IHotkeyManager.IsPressedInControl, the same live-modifier-state seam
        // already used elsewhere (e.g. SelectionManager.IsShiftDown). Holding Shift at startup
        // must still skip loading the command-line/last project and start a new one instead.
        _commandLineManager.Setup(c => c.ReadCommandLine()).Returns(Task.CompletedTask);
        _commandLineManager.SetupGet(c => c.ShouldExitImmediately).Returns(false);
        _commandLineManager.SetupGet(c => c.GlueProjectToLoad).Returns("c:/projects/MyGame.gumx");
        _hotkeyManager
            .Setup(h => h.IsPressedInControl(It.Is<KeyCombination>(c => c.IsShiftDown && c.Key == null)))
            .Returns(true);

        await _projectManager.Initialize();

        _fileCommands.Verify(f => f.LoadProjectAsync(It.IsAny<string>()), Times.Never);
        _newProjectLogic.Verify(n => n.CreateNewProjectAsync(), Times.Once);
    }

    [Fact]
    public async Task Initialize_DoesNotLoadProject_WhenGenerateCodeHasNoProjectArgument()
    {
        _commandLineManager.Setup(c => c.ReadCommandLine()).Returns(Task.CompletedTask);
        _commandLineManager.SetupGet(c => c.ShouldExitImmediately).Returns(true);
        _commandLineManager.SetupGet(c => c.ShouldCodeGenAll).Returns(true);
        _commandLineManager.SetupGet(c => c.GlueProjectToLoad).Returns((string?)null);

        // Not awaited first: the code-generation request only completes when a handler answers it,
        // and the mocked messenger has none.
        Task initialize = _projectManager.Initialize();

        // The command-line manager reports the missing project (CommandLineManagerTests).
        _fileCommands.Verify(f => f.LoadProjectAsync(It.IsAny<string>()), Times.Never);
        await initialize;
    }

    [Fact]
    public async Task Initialize_LoadsOpenRequestProject_InsteadOfCommandLineProject_EvenWithShiftHeld()
    {
        // #5130: a project the OS asked to open (a macOS Finder double-click) is what the user
        // chose, so it wins over the command-line project, the last project and the Shift skip.
        string requestedProject = "/Users/me/Game/Game.gumx";
        _projectOpenRequests.Setup(r => r.TakePendingStartupProject()).Returns(requestedProject);
        _commandLineManager.Setup(c => c.ReadCommandLine()).Returns(Task.CompletedTask);
        _commandLineManager.SetupGet(c => c.ShouldExitImmediately).Returns(false);
        _commandLineManager.SetupGet(c => c.GlueProjectToLoad).Returns("c:/projects/MyGame.gumx");
        _hotkeyManager
            .Setup(h => h.IsPressedInControl(It.Is<KeyCombination>(c => c.IsShiftDown && c.Key == null)))
            .Returns(true);

        await _projectManager.Initialize();

        _fileCommands.Verify(f => f.LoadProjectAsync(requestedProject), Times.Once);
        _fileCommands.Verify(f => f.LoadProjectAsync(It.IsAny<string>()), Times.Once);
        _newProjectLogic.Verify(n => n.CreateNewProjectAsync(), Times.Never);
    }

    [Fact]
    public async Task Initialize_CompletesOpenRequestStartup_AfterStartupProjectLoads()
    {
        // #5130: an open request arriving during the startup load is held until the load is done.
        List<string> calls = new List<string>();
        _commandLineManager.Setup(c => c.ReadCommandLine()).Returns(Task.CompletedTask);
        _commandLineManager.SetupGet(c => c.ShouldExitImmediately).Returns(false);
        _newProjectLogic.Setup(n => n.CreateNewProjectAsync()).Callback(() => calls.Add("startup project")).Returns(Task.CompletedTask);
        _projectOpenRequests.Setup(r => r.CompleteStartupAsync()).Callback(() => calls.Add("complete")).Returns(Task.CompletedTask);

        await _projectManager.Initialize();

        calls.ShouldBe(new[] { "startup project", "complete" });
    }

    [Fact]
    public async Task Initialize_LoadsCommandLineProject_WhenShiftNotHeldAtStartup()
    {
        string glueProject = "c:/projects/MyGame.gumx";
        _commandLineManager.Setup(c => c.ReadCommandLine()).Returns(Task.CompletedTask);
        _commandLineManager.SetupGet(c => c.ShouldExitImmediately).Returns(false);
        _commandLineManager.SetupGet(c => c.GlueProjectToLoad).Returns(glueProject);
        _hotkeyManager
            .Setup(h => h.IsPressedInControl(It.Is<KeyCombination>(c => c.IsShiftDown && c.Key == null)))
            .Returns(false);

        await _projectManager.Initialize();

        _fileCommands.Verify(f => f.LoadProjectAsync(glueProject), Times.Once);
        _newProjectLogic.Verify(n => n.CreateNewProjectAsync(), Times.Never);
    }

    [Fact]
    public async Task Initialize_MarksLastProjectLoad_AndClearsItAfterLoading()
    {
        string lastProject = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.gumx");
        File.WriteAllText(lastProject, "");
        try
        {
            _commandLineManager.Setup(c => c.ReadCommandLine()).Returns(Task.CompletedTask);
            _commandLineManager.SetupGet(c => c.ShouldExitImmediately).Returns(false);
            _projectManager.GeneralSettingsFile.LastProject = lastProject;
            var calls = new List<string>();
            _lastProjectLoadMarker.Setup(m => m.MarkStarted(It.IsAny<string>()))
                .Callback<string>(path => calls.Add("started " + path));
            _fileCommands.Setup(f => f.LoadProjectAsync(It.IsAny<string>()))
                .Callback(() => calls.Add("load"))
                .Returns(Task.CompletedTask);
            _lastProjectLoadMarker.Setup(m => m.Clear()).Callback(() => calls.Add("clear"));

            await _projectManager.Initialize();

            calls.ShouldBe(new[] { "started " + lastProject, "load", "clear" });
        }
        finally
        {
            File.Delete(lastProject);
        }
    }

    [Fact]
    public async Task Initialize_SkipsLastProject_WhenItsPreviousLoadWasInterrupted()
    {
        // A crash while opening the last project would otherwise crash every launch. The marker
        // left behind by the unfinished load makes this launch start a new project instead.
        string lastProject = "c:/projects/Crashes.gumx";
        _commandLineManager.Setup(c => c.ReadCommandLine()).Returns(Task.CompletedTask);
        _commandLineManager.SetupGet(c => c.ShouldExitImmediately).Returns(false);
        _projectManager.GeneralSettingsFile.LastProject = lastProject;
        _lastProjectLoadMarker.SetupGet(m => m.InterruptedProject).Returns(lastProject);

        await _projectManager.Initialize();

        _fileCommands.Verify(f => f.LoadProjectAsync(It.IsAny<string>()), Times.Never);
        _newProjectLogic.Verify(n => n.CreateNewProjectAsync(), Times.Once);
        _lastProjectLoadMarker.Verify(m => m.Clear(), Times.Once);
        _dialogService.Verify(d => d.ShowMessage(
            It.Is<string>(message => message.Contains(lastProject)),
            It.IsAny<string?>(),
            It.IsAny<MessageDialogStyle?>()), Times.Once);
    }

    [Theory]
    [InlineData("MyProject", "MyProject.gumj")]
    [InlineData("My.Project", "My.Project.gumj")]
    [InlineData("MyProject.gumx", "MyProject.gumx")]
    public void AskUserForProjectNameIfNecessary_AppendsGumjOnlyWhenNoProjectExtension(
        string chosenName, string expectedName)
    {
        GumProjectSave project = new GumProjectSave();
        SetCurrentProject(project);

        string tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "GumProjectManagerTests_" + Guid.NewGuid().ToString("N"));

        _dialogService
            .Setup(d => d.SaveFile(It.IsAny<SaveFileDialogOptions?>()))
            .Returns(Path.Combine(tempDirectory, chosenName));

        bool shouldSave = _projectManager.AskUserForProjectNameIfNecessary(out _);

        shouldSave.ShouldBeTrue();
        project.FullFileName.ShouldBe(Path.Combine(tempDirectory, expectedName));
    }

    [Fact]
    public void AskUserForProjectNameIfNecessary_ListsGumjFirstInFilter()
    {
        // macOS's save panel appends the filter's first extension to a name typed without one.
        SetCurrentProject(new GumProjectSave());
        _dialogService
            .Setup(d => d.SaveFile(It.IsAny<SaveFileDialogOptions?>()))
            .Returns((string?)null);

        _projectManager.AskUserForProjectNameIfNecessary(out _);

        _dialogService.Verify(d => d.SaveFile(It.Is<SaveFileDialogOptions>(o =>
            o.Filter.Split('|', StringSplitOptions.None)[1].StartsWith("*.gumj"))), Times.Once);
    }

    [Fact]
    public void AskUserForProjectNameIfNecessary_ReturnsFalse_WhenFolderNotEmptyAndUserDeclines()
    {
        SetCurrentProject(new GumProjectSave());

        string tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "GumProjectManagerTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        File.WriteAllText(Path.Combine(tempDirectory, "existing.txt"), "not empty");

        try
        {
            _dialogService
                .Setup(d => d.SaveFile(It.IsAny<SaveFileDialogOptions?>()))
                .Returns(Path.Combine(tempDirectory, "NewProject.gumx"));
            _dialogService
                .Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
                .Returns(MessageDialogResult.Negative);

            bool shouldSave = _projectManager.AskUserForProjectNameIfNecessary(out bool isProjectNew);

            shouldSave.ShouldBeFalse();
            isProjectNew.ShouldBeFalse();
            _dialogService.Verify(
                d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()),
                Times.Once);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public void AskUserForProjectNameIfNecessary_ReturnsFalse_WhenSaveCancelled()
    {
        SetCurrentProject(new GumProjectSave());

        _dialogService
            .Setup(d => d.SaveFile(It.IsAny<SaveFileDialogOptions?>()))
            .Returns((string?)null);

        bool shouldSave = _projectManager.AskUserForProjectNameIfNecessary(out bool isProjectNew);

        shouldSave.ShouldBeFalse();
        isProjectNew.ShouldBeFalse();
    }

    [Fact]
    public void AskUserForProjectNameIfNecessary_ReturnsTrueWithoutPrompting_WhenProjectAlreadyNamed()
    {
        SetCurrentProject(new GumProjectSave { FullFileName = "c:/existing/Project.gumx" });

        bool shouldSave = _projectManager.AskUserForProjectNameIfNecessary(out bool isProjectNew);

        shouldSave.ShouldBeTrue();
        isProjectNew.ShouldBeFalse();
        _dialogService.Verify(d => d.SaveFile(It.IsAny<SaveFileDialogOptions?>()), Times.Never);
    }

    [Fact]
    public void AskUserForProjectNameIfNecessary_SetsFilePickingFolderRelativeTo_WhenUserChoosesEmptyFolder()
    {
        SetCurrentProject(new GumProjectSave());

        string tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "GumProjectManagerTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);

        try
        {
            string chosenFile = Path.Combine(tempDirectory, "NewProject.gumx");
            _dialogService
                .Setup(d => d.SaveFile(It.IsAny<SaveFileDialogOptions?>()))
                .Returns(chosenFile);

            bool shouldSave = _projectManager.AskUserForProjectNameIfNecessary(out bool isProjectNew);

            shouldSave.ShouldBeTrue();
            isProjectNew.ShouldBeTrue();
            string normalizedTempDirectory = tempDirectory.Replace('\\', '/');
            _filePickingFolderProvider.VerifySet(
                p => p.FolderRelativeTo = It.Is<string>(s => s.Replace('\\', '/').Contains(normalizedTempDirectory)),
                Times.Once);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public void CopyLinkedComponents_CopiesFile_WhenLinkTypeIsCopyLocally()
    {
        string tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "GumProjectManagerTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        Directory.CreateDirectory(Path.Combine(tempDirectory, "Components"));

        try
        {
            File.WriteAllText(Path.Combine(tempDirectory, "Source.gucx"), "source contents");

            GumProjectSave project = new GumProjectSave
            {
                FullFileName = Path.Combine(tempDirectory, "Project.gumx")
            };
            project.ComponentReferences.Add(new ElementReference
            {
                ElementType = ElementType.Component,
                LinkType = LinkType.CopyLocally,
                Name = "Copied",
                Link = "Source.gucx"
            });

            _projectManager.CopyLinkedComponents(project);

            string destination = Path.Combine(tempDirectory, "Components", "Copied.gucx");
            File.Exists(destination).ShouldBeTrue();
            File.ReadAllText(destination).ShouldBe("source contents");
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public void CopyLinkedComponents_UsesJsonExtension_WhenProjectIsJsonFormat()
    {
        // Regression guard for #4345: CopyLocally destinations must resolve against the project's
        // actual format, not always the XML extension (ElementReference.Extension is XML-only).
        string tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "GumProjectManagerTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        Directory.CreateDirectory(Path.Combine(tempDirectory, "Components"));

        try
        {
            File.WriteAllText(Path.Combine(tempDirectory, "Source.gucj"), "json source contents");

            GumProjectSave project = new GumProjectSave
            {
                FullFileName = Path.Combine(tempDirectory, "Project.gumj")
            };
            project.ComponentReferences.Add(new ElementReference
            {
                ElementType = ElementType.Component,
                LinkType = LinkType.CopyLocally,
                Name = "Copied",
                Link = "Source.gucj"
            });

            _projectManager.CopyLinkedComponents(project);

            string destination = Path.Combine(tempDirectory, "Components", "Copied.gucj");
            File.Exists(destination).ShouldBeTrue();
            File.ReadAllText(destination).ShouldBe("json source contents");
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public void CopyLinkedComponents_PrintsError_WhenSourceFileIsMissing()
    {
        string tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "GumProjectManagerTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        Directory.CreateDirectory(Path.Combine(tempDirectory, "Components"));

        try
        {
            GumProjectSave project = new GumProjectSave
            {
                FullFileName = Path.Combine(tempDirectory, "Project.gumx")
            };
            project.ComponentReferences.Add(new ElementReference
            {
                ElementType = ElementType.Component,
                LinkType = LinkType.CopyLocally,
                Name = "Missing",
                Link = "DoesNotExist.gucx"
            });

            Should.NotThrow(() => _projectManager.CopyLinkedComponents(project));

            _guiCommands.Verify(g => g.PrintOutput(It.Is<string>(m => m.StartsWith("Error"))), Times.Once);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task LoadProjectAsync_LoadsAndReturnsTrue_WhenFileChosen()
    {
        string chosenFile = "c:/projects/MyGame.gumx";
        _dialogService
            .Setup(d => d.OpenFile(It.IsAny<OpenFileDialogOptions?>()))
            .Returns(new List<string> { chosenFile });

        bool result = await _projectManager.LoadProjectAsync();

        result.ShouldBeTrue();
        _fileCommands.Verify(f => f.LoadProjectAsync(chosenFile), Times.Once);
    }

    [Fact]
    public async Task LoadProjectAsync_ReturnsFalse_WhenCancelled()
    {
        _dialogService
            .Setup(d => d.OpenFile(It.IsAny<OpenFileDialogOptions?>()))
            .Returns((List<string>?)null);

        bool result = await _projectManager.LoadProjectAsync();

        result.ShouldBeFalse();
        _fileCommands.Verify(f => f.LoadProjectAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task LoadProjectAsync_ShowsOpenDialogAcceptingBothXmlAndJsonProjects()
    {
        // A converted .gumj project (issue #4182) must appear in the Open dialog's file picker.
        _dialogService
            .Setup(d => d.OpenFile(It.IsAny<OpenFileDialogOptions?>()))
            .Returns((List<string>?)null);

        await _projectManager.LoadProjectAsync();

        _dialogService.Verify(d => d.OpenFile(It.Is<OpenFileDialogOptions>(o =>
            o.Filter.Contains("*.gumx") && o.Filter.Contains("*.gumj"))), Times.Once);
    }

    [Fact]
    public void CreateBlankProject_StampsVersionTwelve()
    {
        _projectManager.CreateBlankProject().Version.ShouldBe(12);
    }

    // Saves a minimal-but-loadable project to a fresh temp file and returns its path. Used by the
    // two tests below, which exercise ProjectManager.LoadProjectAsync(FilePath) end to end (real
    // GumProjectSave.Load, since it's a static method with no seam) rather than through the
    // IFileCommands mock, which never reaches this method's body.
    private static string SaveMinimalProjectToTempFile(out string tempDirectory)
    {
        tempDirectory = Path.Combine(Path.GetTempPath(), "GumProjectManagerTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        string gumxPath = Path.Combine(tempDirectory, "Project.gumx");
        new GumProjectSave { Version = GumProjectSave.NativeVersion }.Save(gumxPath, saveElements: false);
        return gumxPath;
    }

    [Fact]
    public async Task LoadProjectAsync_ByFilePath_DeserializesOnABackgroundThread()
    {
        string gumxPath = SaveMinimalProjectToTempFile(out string tempDirectory);

        // Thread ids cannot tell: once the caller awaits, the pool may run the deserialize on the
        // very thread the caller gave back. Instead the deserialize waits for the caller to get its
        // task back, which it can only do when the deserialize is not running on the caller.
        using ManualResetEventSlim callerHasTask = new ManualResetEventSlim();
        bool? deserializedAfterCallerReturned = null;
        Func<string, Stream>? previousHook = FileManager.CustomGetStreamFromFile;
        FileManager.CustomGetStreamFromFile = path =>
        {
            deserializedAfterCallerReturned = callerHasTask.Wait(TimeSpan.FromSeconds(5));
            return File.OpenRead(path);
        };

        try
        {
            Task load = _projectManager.LoadProjectAsync(gumxPath);
            callerHasTask.Set();
            await load;
        }
        finally
        {
            FileManager.CustomGetStreamFromFile = previousHook;
            Directory.Delete(tempDirectory, recursive: true);
        }

        deserializedAfterCallerReturned.ShouldBe(true);
    }

    [Fact]
    public async Task LoadProjectAsync_ByFilePath_TellsTheRouterWhichProjectIsNowOpen()
    {
        string gumxPath = SaveMinimalProjectToTempFile(out string tempDirectory);

        try
        {
            await _projectManager.LoadProjectAsync(gumxPath);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }

        _projectOpenRequests.Verify(
            r => r.NotifyProjectPathChanged(It.Is<string?>(path => path != null && new FilePath(path) == new FilePath(gumxPath))),
            Times.AtLeastOnce);
    }

    [Fact]
    public void CreateNewProject_TellsTheRouterThereIsNoProjectFile()
    {
        StandardElementsManager.Self.Initialize();
        StandardElementsManager.Self.RegisterExtendedDefaultStates();

        _projectManager.CreateNewProject();

        _projectOpenRequests.Verify(r => r.NotifyProjectPathChanged(null), Times.Once);
    }

    [Fact]
    public async Task LoadProjectAsync_ByFilePath_SecondCallWhileFirstInFlight_IsIgnoredNotDoubleLoaded()
    {
        string gumxPath = SaveMinimalProjectToTempFile(out string tempDirectory);

        TaskCompletionSource<bool> hookEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> releaseHook = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int loadCallCount = 0;
        Func<string, Stream>? previousHook = FileManager.CustomGetStreamFromFile;
        FileManager.CustomGetStreamFromFile = path =>
        {
            Interlocked.Increment(ref loadCallCount);
            hookEntered.TrySetResult(true);
            // Blocks the background Task.Run thread until the test has issued the second,
            // overlapping LoadProjectAsync call - the deterministic window the guard must survive.
            releaseHook.Task.Wait();
            return File.OpenRead(path);
        };

        try
        {
            Task firstLoad = _projectManager.LoadProjectAsync(gumxPath);
            await hookEntered.Task;

            Task secondLoad = _projectManager.LoadProjectAsync(gumxPath);

            releaseHook.SetResult(true);
            await firstLoad;
            await secondLoad;
        }
        finally
        {
            FileManager.CustomGetStreamFromFile = previousHook;
            Directory.Delete(tempDirectory, recursive: true);
        }

        loadCallCount.ShouldBe(1);
        _guiCommands.Verify(
            g => g.PrintOutput(It.Is<string>(m => m.Contains("already in progress"))),
            Times.Once);
    }

    [Fact]
    public async Task LoadProjectAsync_ByFilePath_RunsFontPathRepairOnTheProjectFolder_AndNamesItInTheOutputWhenItChangesSomething()
    {
        // #5665: absolute font paths that resolve inside the project are made relative on load.
        string gumxPath = SaveMinimalProjectToTempFile(out string tempDirectory);
        _projectManager.RunOffCallingThread = work => Task.FromResult(work());
        _gumProjectRepairLogic
            .Setup(x => x.MakeFontFilePathsRelative(It.IsAny<GumProjectSave>(), It.IsAny<string>()))
            .Returns(true);

        try
        {
            await _projectManager.LoadProjectAsync(gumxPath);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }

        _gumProjectRepairLogic.Verify(
            x => x.MakeFontFilePathsRelative(
                It.IsAny<GumProjectSave>(),
                new FilePath(tempDirectory + "/").FullPath),
            Times.Once);
        _guiCommands.Verify(
            g => g.PrintOutput(It.Is<string>(m => m.Contains("MakeFontFilePathsRelative"))),
            Times.Once);
    }

    [Fact]
    public async Task LoadProjectAsync_ByFilePath_ListsAnAnimationFileTheElementDoesNotList_AndNamesItInTheOutput()
    {
        // #7981: a project whose Version was raised to 11 by hand still has elements that find their sidecar by name.
        string gumxPath = SaveMinimalProjectToTempFile(out string tempDirectory);
        GumProjectSave project = GumProjectSave.Load(gumxPath, out _)!;
        project.Components.Add(new ComponentSave { Name = "Popup", BaseType = "Container" });
        project.ComponentReferences.Add(new ElementReference { Name = "Popup", ElementType = ElementType.Component });
        project.Save(gumxPath, saveElements: true);
        File.WriteAllText(Path.Combine(tempDirectory, "Components", "PopupAnimations.ganx"), "<ElementAnimationsSave />");
        _projectManager.RunOffCallingThread = work => Task.FromResult(work());

        try
        {
            await _projectManager.LoadProjectAsync(gumxPath);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }

        _projectManager.GumProjectSave.ShouldNotBeNull().Components.Single().AnimationFiles
            .ShouldBe(new[] { "Components/PopupAnimations.ganx" });
        _guiCommands.Verify(
            g => g.PrintOutput(It.Is<string>(m => m.Contains("ListAnimationFiles"))),
            Times.Once);
    }

    [Fact]
    public async Task LoadProjectAsync_ByFilePath_BakesTheCurrentValueOfADesignToken_AndNamesItInTheOutput()
    {
        // #8975: a token file can change while the project is closed.
        string gumxPath = SaveMinimalProjectToTempFile(out string tempDirectory);
        File.WriteAllText(Path.Combine(tempDirectory, "Brand.tokens.json"),
            """{ "spacing": { "$type": "dimension", "$value": { "value": 24, "unit": "px" } } }""");
        GumProjectSave project = GumProjectSave.Load(gumxPath, out _)!;
        project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        ComponentSave box = new ComponentSave { Name = "Box", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = box };
        state.Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 5f, SetsValue = true });
        VariableListSave<string> references = new VariableListSave<string> { Name = "VariableReferences", Type = "string" };
        references.Value.Add("Width = {Brand:spacing}");
        state.VariableLists.Add(references);
        box.States.Add(state);
        project.Components.Add(box);
        project.ComponentReferences.Add(new ElementReference { Name = "Box", ElementType = ElementType.Component });
        project.Save(gumxPath, saveElements: true);
        _projectManager.RunOffCallingThread = work => Task.FromResult(work());
        Gum.Expressions.GumExpressionService.Initialize();
        Gum.ProjectServices.DesignTokenResolution.Install();

        try
        {
            await _projectManager.LoadProjectAsync(gumxPath);
        }
        finally
        {
            GumRuntime.ElementSaveExtensions.CustomResolveDesignTokens = null;
            Directory.Delete(tempDirectory, recursive: true);
        }

        _projectManager.GumProjectSave.ShouldNotBeNull().Components.Single().DefaultState.GetValue("Width").ShouldBe(24f);
        _guiCommands.Verify(
            g => g.PrintOutput(It.Is<string>(m => m.Contains("ReapplyDesignTokens"))),
            Times.Once);
    }

    [Fact]
    public async Task LoadProjectAsync_ByFilePath_AfterALoadWhoseDeserializeFinishedBeforeItWasAwaited_LoadsAgain()
    {
        // A busy machine can finish the background deserialize before the load awaits it; the load
        // then runs to the end synchronously. The next load must still happen, not be ignored as
        // "already in progress".
        string gumxPath = SaveMinimalProjectToTempFile(out string tempDirectory);
        _projectManager.RunOffCallingThread = work => Task.FromResult(work());

        try
        {
            await _projectManager.LoadProjectAsync(gumxPath);
            GumProjectSave firstLoaded = _projectManager.GumProjectSave.ShouldNotBeNull();

            await _projectManager.LoadProjectAsync(gumxPath);

            _projectManager.GumProjectSave.ShouldNotBeSameAs(firstLoaded);
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }

        _guiCommands.Verify(
            g => g.PrintOutput(It.Is<string>(m => m.Contains("already in progress"))),
            Times.Never);
    }

    [Fact]
    public void AskUserForProjectNameIfNecessary_ShowsSaveDialogAcceptingBothXmlAndJsonProjects()
    {
        SetCurrentProject(new GumProjectSave());
        _dialogService
            .Setup(d => d.SaveFile(It.IsAny<SaveFileDialogOptions?>()))
            .Returns((string?)null);

        _projectManager.AskUserForProjectNameIfNecessary(out _);

        _dialogService.Verify(d => d.SaveFile(It.Is<SaveFileDialogOptions>(o =>
            o.Filter.Contains("*.gumx") && o.Filter.Contains("*.gumj"))), Times.Once);
    }

    [Fact]
    public void AskUserForProjectNameIfNecessary_SuggestsGumjFileName()
    {
        // New projects should default to .gumj (JSON, AOT-safe) rather than .gumx (#4705).
        SetCurrentProject(new GumProjectSave());
        _dialogService
            .Setup(d => d.SaveFile(It.IsAny<SaveFileDialogOptions?>()))
            .Returns((string?)null);

        _projectManager.AskUserForProjectNameIfNecessary(out _);

        _dialogService.Verify(d => d.SaveFile(It.Is<SaveFileDialogOptions>(o =>
            o.FileName != null && o.FileName.EndsWith(".gumj", StringComparison.OrdinalIgnoreCase))), Times.Once);
    }

    [Fact]
    public void RecreateMissingStandardElements_DoesNotCrash_AndInforms_ForMissingPluginStandard()
    {
        // Repro of #3373: clicking "Yes" to recreate a missing Skia standard (Arc) crashed with
        // KeyNotFoundException because Arc is not in StandardElementsManager's built-in defaults. The
        // tool must not offer a Yes/No it cannot honor; it leaves the element flagged and shows a
        // single informational message instead.
        GumProjectSave project = new GumProjectSave();
        project.StandardElements.Add(new StandardElementSave { Name = "Arc", IsSourceFileMissing = true });

        // Simulate the user clicking "Yes" on any recreate prompt -- the pre-fix crash path.
        _dialogService
            .Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.Is<MessageDialogStyle?>(s => s != null)))
            .Returns(MessageDialogResult.Affirmative);

        Should.NotThrow(() => _projectManager.RecreateMissingStandardElements(project));

        // No Yes/No prompt (the only call with a non-null style) is offered for a plugin standard.
        _dialogService.Verify(
            d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.Is<MessageDialogStyle?>(s => s != null)),
            Times.Never);
        // A single informational message (null style) names the missing standard.
        _dialogService.Verify(
            d => d.ShowMessage(
                It.Is<string>(m => m.Contains("Arc")),
                It.IsAny<string?>(),
                It.Is<MessageDialogStyle?>(s => s == null)),
            Times.Once);
        // The element is left in place (still flagged missing) rather than removed.
        project.StandardElements.ShouldContain(e => e.Name == "Arc");
    }

    [Fact]
    public void SaveProject_TheFirstTimeAfterCreateNewProject_WritesAGutxFileForEverySeededStandard()
    {
        // AskUserForProjectNameIfNecessary only reports isProjectNew: true the first time it is
        // called with an empty FullFileName -- a second call after FullFileName is already set (as
        // SaveProject makes internally to compute saveContainedElements) reports isProjectNew: false,
        // even on what is still, from the user's perspective, the project's first-ever save.
        // NewProjectLogic.CreateNewProject calls AskUserForProjectNameIfNecessary once itself (which
        // sets FullFileName) before saving, so it can no longer rely on SaveProject's own isProjectNew
        // detection and instead passes forceSaveContainedElements: true explicitly -- mirrored here.
        StandardElementsManager.Self.Initialize();
        StandardElementsManager.Self.RegisterExtendedDefaultStates();

        _projectManager.CreateNewProject();

        string tempDir = Path.Combine(Path.GetTempPath(), "GumNewProjectSaveTest_" + Guid.NewGuid());
        Directory.CreateDirectory(tempDir);
        string gumxPath = Path.Combine(tempDir, "Project.gumx");

        try
        {
            _dialogService.Setup(d => d.SaveFile(It.IsAny<SaveFileDialogOptions>())).Returns(gumxPath);
            _retryService
                .Setup(r => r.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>()))
                .Callback<Action, int>((action, _) => action());

            // Mirrors NewProjectLogic.CreateNewProject's first call...
            bool firstCallShouldSave = _projectManager.AskUserForProjectNameIfNecessary(out bool isNewProject);
            firstCallShouldSave.ShouldBeTrue();
            isNewProject.ShouldBeTrue();

            List<string> expectedNames = _projectManager.GumProjectSave!.StandardElements
                .Select(s => s.Name).ToList();
            expectedNames.ShouldNotBeEmpty();

            // ...then the save, matching NewProjectLogic's TryAutoSaveProject(forceSaveContainedElements: true) -> SaveProject.
            bool succeeded = _projectManager.SaveProject(forceSaveContainedElements: true);
            succeeded.ShouldBeTrue();

            List<string> missing = expectedNames
                .Where(name => !File.Exists(Path.Combine(tempDir, "Standards", name + ".gutx")))
                .ToList();

            missing.ShouldBeEmpty(
                $"Standards missing a .gutx file after the project's first save: {string.Join(", ", missing)}");
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void SaveProject_WithContainedElements_ForgetsTheUnsavedChangesOfEveryElementItWrote()
    {
        StandardElementsManager.Self.Initialize();
        StandardElementsManager.Self.RegisterExtendedDefaultStates();
        _projectManager.CreateNewProject();
        string tempDir = Path.Combine(Path.GetTempPath(), "GumSaveAllUnsavedTest_" + Guid.NewGuid());
        Directory.CreateDirectory(Path.Combine(tempDir, "Components"));
        GumProjectSave project = _projectManager.GumProjectSave!;
        project.FullFileName = Path.Combine(tempDir, "Project.gumx");
        ComponentSave button = new ComponentSave { Name = "Button", BaseType = "Container" };
        button.States.Add(new StateSave { Name = "Default", ParentContainer = button });
        ComponentSave deletedOnDisk = new ComponentSave { Name = "Gone", BaseType = "Container", IsSourceFileMissing = true };
        deletedOnDisk.States.Add(new StateSave { Name = "Default", ParentContainer = deletedOnDisk });
        project.Components.Add(button);
        project.Components.Add(deletedOnDisk);
        _unsavedChangesTracker.MarkUnsaved(button);
        _unsavedChangesTracker.MarkUnsaved(deletedOnDisk);
        _retryService
            .Setup(r => r.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>()))
            .Callback<Action, int>((action, _) => action());
        try
        {
            _projectManager.SaveProject(forceSaveContainedElements: true).ShouldBeTrue();

            _unsavedChangesTracker.HasUnsavedChanges(button).ShouldBeFalse();
            // A missing-source element is not written, so its edits are still only in memory.
            _unsavedChangesTracker.HasUnsavedChanges(deletedOnDisk).ShouldBeTrue();
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void SaveProject_ForgetsTheProjectsUnsavedChanges()
    {
        StandardElementsManager.Self.Initialize();
        StandardElementsManager.Self.RegisterExtendedDefaultStates();
        _projectManager.CreateNewProject();
        string tempDir = Path.Combine(Path.GetTempPath(), "GumSaveProjectUnsavedTest_" + Guid.NewGuid());
        Directory.CreateDirectory(tempDir);
        GumProjectSave project = _projectManager.GumProjectSave!;
        project.FullFileName = Path.Combine(tempDir, "Project.gumx");
        _unsavedChangesTracker.MarkUnsaved(project);
        _retryService
            .Setup(r => r.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>()))
            .Callback<Action, int>((action, _) => action());
        try
        {
            _projectManager.SaveProject(forceSaveContainedElements: false).ShouldBeTrue();

            _unsavedChangesTracker.HasAnyUnsavedChanges(project).ShouldBeFalse();
        }
        finally
        {
            Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void RecreateMissingStandardElements_PromptsToRecreate_ForMissingBuiltInStandard()
    {
        // A built-in standard (Sprite) lives in StandardElementsManager's defaults, so the tool can
        // rebuild it and still offers the Yes/No prompt. Declining leaves the project untouched and
        // shows no plugin-standard informational message.
        GumProjectSave project = new GumProjectSave();
        project.StandardElements.Add(new StandardElementSave { Name = "Sprite", IsSourceFileMissing = true });

        _dialogService
            .Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.Is<MessageDialogStyle?>(s => s != null)))
            .Returns(MessageDialogResult.Negative);

        _projectManager.RecreateMissingStandardElements(project);

        // The Yes/No recreate prompt (non-null style) is offered for a built-in standard...
        _dialogService.Verify(
            d => d.ShowMessage(
                It.Is<string>(m => m.Contains("Sprite")),
                It.IsAny<string?>(),
                It.Is<MessageDialogStyle?>(s => s != null)),
            Times.Once);
        // ...and no informational (null style) message is shown for it.
        _dialogService.Verify(
            d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.Is<MessageDialogStyle?>(s => s == null)),
            Times.Never);
    }

    // IDialogService.Show has an out parameter, which Moq can only populate through a
    // callback delegate whose signature mirrors the method; this delegate provides that shape.
    private delegate void ShowChoiceDialogCallback(
        Action<ChoiceDialogViewModel>? initializer,
        out ChoiceDialogViewModel viewModel);

    [Fact]
    public void ShowReadOnlyDialog_ShowsChoiceDialog_ThroughInjectedDialogService()
    {
        string fileName = "c:/projects/ReadOnly.gumx";
        ChoiceDialogViewModel shownDialog = new ChoiceDialogViewModel();

        _dialogService
            .Setup(d => d.Show(It.IsAny<Action<ChoiceDialogViewModel>>(), out It.Ref<ChoiceDialogViewModel>.IsAny))
            .Callback(new ShowChoiceDialogCallback(
                (Action<ChoiceDialogViewModel>? initializer, out ChoiceDialogViewModel viewModel) =>
                {
                    viewModel = shownDialog;
                    initializer?.Invoke(shownDialog);
                }))
            .Returns(false);

        _projectManager.ShowReadOnlyDialog(fileName);

        // The dialog is shown through the injected IDialogService (not a static Locator),
        // and its message names the offending file and explains that it is read-only.
        _dialogService.Verify(
            d => d.Show(It.IsAny<Action<ChoiceDialogViewModel>>(), out It.Ref<ChoiceDialogViewModel>.IsAny),
            Times.Once);
        shownDialog.Message.ShouldContain(fileName);
        shownDialog.Message.ShouldContain("read-only");
    }

    [Fact]
    public void ShowReadOnlyDialog_RevealsFileThroughRevealService_WhenUserPicksOpenFolder()
    {
        // The "open folder" choice used to start explorer.exe directly, which throws on macOS
        // and Linux; it goes through IFileSystemRevealService so each OS gets its own command.
        string fileName = "/projects/ReadOnly.gumx";
        ChoiceDialogViewModel shownDialog = new ChoiceDialogViewModel();

        _dialogService
            .Setup(d => d.Show(It.IsAny<Action<ChoiceDialogViewModel>>(), out It.Ref<ChoiceDialogViewModel>.IsAny))
            .Callback(new ShowChoiceDialogCallback(
                (Action<ChoiceDialogViewModel>? initializer, out ChoiceDialogViewModel viewModel) =>
                {
                    viewModel = shownDialog;
                    initializer?.Invoke(shownDialog);
                    shownDialog.SelectedValue = shownDialog.OptionValues
                        .Single(option => option.Contains("folder", StringComparison.OrdinalIgnoreCase));
                }))
            .Returns(true);

        _projectManager.ShowReadOnlyDialog(fileName);

        _fileSystemRevealService.Verify(r => r.RevealFile(fileName), Times.Once);
    }

    [Fact]
    public void ShowReadOnlyDialog_DoesNotRevealFile_WhenUserPicksNothing()
    {
        string fileName = "/projects/ReadOnly.gumx";
        ChoiceDialogViewModel shownDialog = new ChoiceDialogViewModel();

        _dialogService
            .Setup(d => d.Show(It.IsAny<Action<ChoiceDialogViewModel>>(), out It.Ref<ChoiceDialogViewModel>.IsAny))
            .Callback(new ShowChoiceDialogCallback(
                (Action<ChoiceDialogViewModel>? initializer, out ChoiceDialogViewModel viewModel) =>
                {
                    viewModel = shownDialog;
                    initializer?.Invoke(shownDialog);
                }))
            .Returns(true);

        _projectManager.ShowReadOnlyDialog(fileName);

        _fileSystemRevealService.Verify(r => r.RevealFile(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task LoadProjectAsync_ShouldReleaseObjectFinderCache_WhenALoadTimeRepairPassThrows()
    {
        string tempDirectory = Path.Combine(
            Path.GetTempPath(),
            "GumProjectManagerTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        try
        {
            string projectPath = Path.Combine(tempDirectory, "Project.gumx");
            new GumProjectSave().Save(projectPath, saveElements: false);
            _standardElementsManagerGumTool
                .Setup(m => m.FixCustomTypeConverters(It.IsAny<GumProjectSave>()))
                .Throws(new InvalidOperationException("repair failed"));

            await Should.ThrowAsync<InvalidOperationException>(
                () => _projectManager.LoadProjectAsync(new FilePath(projectPath)));

            // ObjectFinder's cache is a snapshot taken on the first (ref-counted) enable, so a leaked
            // enable keeps answering from it and misses anything added to the project afterward.
            ComponentSave addedLater = new ComponentSave { Name = "AddedAfterTheFailedLoad" };
            ObjectFinder.Self.GumProjectSave!.Components.Add(addedLater);
            ObjectFinder.Self.GetComponent("AddedAfterTheFailedLoad").ShouldBeSameAs(addedLater);
        }
        finally
        {
            // Leave the ref-counted cache disabled even when the code under test leaked an enable.
            ObjectFinder.Self.ForceResetCache();
            ObjectFinder.Self.DisableCache();
            Directory.Delete(tempDirectory, recursive: true);
        }
    }

    // ProjectManager exposes no setter for its current project (it is assigned only by
    // CreateNewProject / LoadProject, which do heavy I/O and plugin work unsuitable for a
    // unit test), so the private field is set directly to drive the save-name flow.
    private void SetCurrentProject(GumProjectSave? project)
    {
        typeof(ProjectManager)
            .GetField("_gumProjectSave", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(_projectManager, project);
    }
}
