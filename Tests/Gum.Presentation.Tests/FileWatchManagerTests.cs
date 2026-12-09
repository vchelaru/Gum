using Gum.Commands;
using Gum.DataTypes;
using Gum.Diagnostics;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Services;
using Gum.ToolStates;
using Gum.Wireframe;
using Moq;
using Shouldly;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using ToolsUtilities;
using Xunit;

namespace Gum.Presentation.Tests;

/// <summary>
/// Exercises FileWatchManager end-to-end against a real temp directory and real
/// FileSystemWatcher, since its whole job is wiring OS file-change events to the queue/flush
/// pipeline - mocking FileSystemWatcher itself would test nothing. Polls with a generous
/// timeout rather than a fixed sleep to absorb OS event-delivery jitter.
/// </summary>
public class FileWatchManagerTests : BaseTestClass
{
    private readonly string _tempDirectory;

    public FileWatchManagerTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "FileWatchManagerTests_" + Path.GetRandomFileName());
        Directory.CreateDirectory(_tempDirectory);
    }

    public override void Dispose()
    {
        try { Directory.Delete(_tempDirectory, recursive: true); } catch { /* best-effort */ }
        base.Dispose();
    }

    private static FileWatchManager BuildSut(
        out Mock<IGuiCommands> guiCommandsMock,
        out Mock<IPluginManager> pluginManagerMock,
        out Mock<IFileWatchIgnoreList> ignoreListMock,
        FilePath projectDirectory,
        IDispatcher? dispatcher = null,
        ICrashReporter? crashReporter = null,
        IFileSystemWatcherFactory? watcherFactory = null,
        IProjectRestrictions? projectRestrictions = null,
        IOutputManager? outputManager = null,
        IFileCommands? fileCommands = null,
        IProjectState? projectState = null)
    {
        guiCommandsMock = new Mock<IGuiCommands>();
        pluginManagerMock = new Mock<IPluginManager>();

        ignoreListMock = new Mock<IFileWatchIgnoreList>();
        ignoreListMock.Setup(i => i.TryGetIgnoreFileChange(It.IsAny<FilePath>())).Returns(false);

        var projectManagerMock = new Mock<IProjectManager>();
        var gumProject = new GumProjectSave { FullFileName = projectDirectory + "Project.gumx" };
        projectManagerMock.Setup(p => p.GumProjectSave).Returns(gumProject);

        var fileChangeReactionLogic = new FileChangeReactionLogic(
            new Mock<ISelectedState>().Object,
            new Mock<IWireframeCommands>().Object,
            guiCommandsMock.Object,
            fileCommands ?? new Mock<IFileCommands>().Object,
            outputManager ?? new Mock<IOutputManager>().Object,
            new Mock<IWireframeObjectManager>().Object,
            projectState ?? new Mock<IProjectState>().Object,
            new Mock<IStandardElementsManagerGumTool>().Object,
            pluginManagerMock.Object,
            new Mock<Gum.Services.Dialogs.IDialogService>().Object,
            new UnsavedChangesTracker(),
            new Mock<Gum.Plugins.InternalPlugins.VariableGrid.IVariableReferenceLogic>().Object,
            new Mock<Gum.Undo.IUndoManager>().Object,
            projectRestrictions: projectRestrictions);

        return new FileWatchManager(
            guiCommandsMock.Object,
            projectManagerMock.Object,
            fileChangeReactionLogic,
            ignoreListMock.Object,
            dispatcher ?? new SynchronousDispatcher(),
            watcherFactory ?? new FileSystemWatcherFactory(),
            crashReporter);
    }

    /// <summary>A watcher whose Error event a test can raise.</summary>
    private sealed class ErrorRaisingWatcher : FileSystemWatcher
    {
        public void RaiseError(Exception exception) => OnError(new ErrorEventArgs(exception));
    }

    private sealed class ErrorRaisingWatcherFactory : IFileSystemWatcherFactory
    {
        public List<ErrorRaisingWatcher> Created { get; } = new();

        public FileSystemWatcher Create()
        {
            ErrorRaisingWatcher watcher = new ErrorRaisingWatcher();
            Created.Add(watcher);
            return watcher;
        }
    }

    private sealed class SynchronousDispatcher : IDispatcher
    {
        public void Invoke(Action action) => action();
        public void Post(Action action) => action();
    }

    /// <summary>Stands in for the UI thread: posted work waits until the test drains it.</summary>
    private sealed class QueuedDispatcher : IDispatcher
    {
        private readonly ConcurrentQueue<Action> _queue = new();
        public void Invoke(Action action) => action();
        public void Post(Action action) => _queue.Enqueue(action);
        public void RunPending()
        {
            while (_queue.TryDequeue(out Action? action)) action();
        }
    }

    private sealed class ThrowingDispatcher : IDispatcher
    {
        public void Invoke(Action action) => throw new InvalidOperationException("dispatcher shut down");
        public void Post(Action action) => throw new InvalidOperationException("dispatcher shut down");
    }

    private static bool PollUntil(Func<bool> condition, int timeoutMilliseconds = 4000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMilliseconds);
        while (DateTime.UtcNow < deadline)
        {
            if (condition()) return true;
            Thread.Sleep(50);
        }
        return condition();
    }

    [Theory]
    [InlineData(WatcherChangeTypes.Created, true)]
    [InlineData(WatcherChangeTypes.Deleted, true)]
    [InlineData(WatcherChangeTypes.Renamed, true)]
    [InlineData(WatcherChangeTypes.Changed, false)]
    public void FilesAddedOrRemoved_IsRaisedForCreateDeleteAndRename_NotForAContentChange(WatcherChangeTypes change, bool expected)
    {
        FileWatchManager sut = BuildSut(out _, out _, out _, new FilePath(_tempDirectory + "/"));
        int raised = 0;
        sut.FilesAddedOrRemoved += () => raised++;

        switch (change)
        {
            case WatcherChangeTypes.Renamed:
                sut.HandleRename(null, new RenamedEventArgs(change, _tempDirectory, "new.png", "old.png"));
                break;
            case WatcherChangeTypes.Deleted:
                sut.HandleFileSystemDelete(null, new FileSystemEventArgs(change, _tempDirectory, "gone.png"));
                break;
            default:
                sut.HandleFileSystemChange(null, new FileSystemEventArgs(change, _tempDirectory, "a.png"));
                break;
        }

        (raised > 0).ShouldBe(expected);
    }

    [Theory]
    [InlineData(WatcherChangeTypes.Created)]
    [InlineData(WatcherChangeTypes.Deleted)]
    [InlineData(WatcherChangeTypes.Renamed)]
    public void FilesAddedOrRemoved_IsNotRaisedForGumsOwnSaves(WatcherChangeTypes change)
    {
        // Every variable edit auto-saves its element, often as a delete-and-create or a rename, which
        // must not make the file drop-downs read the project folder again.
        FileWatchManager sut = BuildSut(out _, out _, out Mock<IFileWatchIgnoreList> ignoreList, new FilePath(_tempDirectory + "/"));
        ignoreList.Setup(i => i.TryGetIgnoreFileChange(It.IsAny<FilePath>())).Returns(true);
        int raised = 0;
        sut.FilesAddedOrRemoved += () => raised++;

        switch (change)
        {
            case WatcherChangeTypes.Renamed:
                sut.HandleRename(null, new RenamedEventArgs(change, _tempDirectory, "Screen.gusj", "Screen.gusj.tmp.1.2"));
                break;
            case WatcherChangeTypes.Deleted:
                sut.HandleFileSystemDelete(null, new FileSystemEventArgs(change, _tempDirectory, "Screen.gusj"));
                break;
            default:
                sut.HandleFileSystemChange(null, new FileSystemEventArgs(change, _tempDirectory, "Screen.gusj"));
                break;
        }

        raised.ShouldBe(0);
    }

    [Fact]
    public void FilesAddedOrRemoved_IsNotRaisedForAnAtomicSaveTempFile()
    {
        FileWatchManager sut = BuildSut(out _, out _, out _, new FilePath(_tempDirectory + "/"));
        int raised = 0;
        sut.FilesAddedOrRemoved += () => raised++;

        sut.HandleFileSystemChange(null, new FileSystemEventArgs(WatcherChangeTypes.Created, _tempDirectory, "Screen.gusj.tmp.1.2"));
        sut.HandleFileSystemDelete(null, new FileSystemEventArgs(WatcherChangeTypes.Deleted, _tempDirectory, "Screen.gusj.tmp.1.2"));

        raised.ShouldBe(0);
    }

    [Fact]
    public void EnableWithDirectories_ShouldReportEachWatchersErrorToOutput()
    {
        string firstDirectory = Path.Combine(_tempDirectory, "First");
        string secondDirectory = Path.Combine(_tempDirectory, "Second");
        Directory.CreateDirectory(firstDirectory);
        Directory.CreateDirectory(secondDirectory);
        ErrorRaisingWatcherFactory watcherFactory = new ErrorRaisingWatcherFactory();
        FileWatchManager sut = BuildSut(out Mock<IGuiCommands> guiCommandsMock, out _, out _,
            new FilePath(_tempDirectory + "/"), watcherFactory: watcherFactory);
        sut.EnableWithDirectories(new HashSet<FilePath>
        {
            new FilePath(firstDirectory + "/"),
            new FilePath(secondDirectory + "/")
        });

        watcherFactory.Created.Count.ShouldBe(2);
        foreach (ErrorRaisingWatcher watcher in watcherFactory.Created)
        {
            watcher.RaiseError(new InternalBufferOverflowException("too many changes"));
        }

        foreach (ErrorRaisingWatcher watcher in watcherFactory.Created)
        {
            guiCommandsMock.Verify(g => g.PrintOutput(It.Is<string>(s =>
                s.Contains(watcher.Path) && s.Contains("too many changes"))), Times.Once);
            watcher.Dispose();
        }
    }

    [Fact]
    public void EnableWithDirectories_ThenFlush_ShouldReactToFileCreatedInWatchedDirectory()
    {
        FilePath watchedDirectory = new FilePath(_tempDirectory + "/");
        FileWatchManager sut = BuildSut(
            out Mock<IGuiCommands> guiCommandsMock,
            out Mock<IPluginManager> pluginManagerMock,
            out _,
            watchedDirectory);

        sut.EnableWithDirectories(new HashSet<FilePath> { watchedDirectory });
        sut.Enabled.ShouldBeTrue();

        FilePath createdFile = new FilePath(Path.Combine(_tempDirectory, "NewFile.txt"));
        File.WriteAllText(createdFile.FullPath, "contents");

        PollUntil(() => sut.ChangedFilesWaitingForFlush.Contains(createdFile)).ShouldBeTrue(
            "the watcher should queue the created file for flush");

        // Flush debounces for 500ms after the last change; wait it out so Flush() doesn't early-out.
        PollUntil(() => sut.TimeToNextFlush.TotalSeconds <= 0).ShouldBeTrue();

        sut.Flush();

        sut.ChangedFilesWaitingForFlush.ShouldNotContain(createdFile);
        pluginManagerMock.Verify(p => p.ReactToFileChanged(createdFile), Times.Once);
    }

    [Theory]
    [InlineData("gusx")]
    [InlineData("gusj")]
    [InlineData("gucx")]
    [InlineData("gucj")]
    [InlineData("gutx")]
    [InlineData("gutj")]
    public void IsElementFileExtension_ShouldReturnTrue_ForXmlAndJsonElementExtensions(string extension)
    {
        // Issue #4182: a JSON-converted project's element files must be recognized the same way
        // as their XML counterparts (used to flag missing/reappeared elements on external delete).
        FilePath file = new FilePath($@"C:\proj\Components\MyButton.{extension}");

        FileWatchManager.IsElementFileExtension(file).ShouldBeTrue();
    }

    [Fact]
    public void IsElementFileExtension_ShouldReturnFalse_ForNonElementExtension()
    {
        FilePath file = new FilePath(@"C:\proj\Components\MyButtonAnimations.ganx");

        FileWatchManager.IsElementFileExtension(file).ShouldBeFalse();
    }

    [Fact]
    public void EnableWithDirectories_ThenFlush_ShouldReactToJsonComponentRenamedIntoWatchedDirectory()
    {
        // A rename (the atomic-save pattern many editors/tools use) into a .gucj name must be
        // recognized the same way as a .gucx rename (issue #4182).
        FilePath watchedDirectory = new FilePath(_tempDirectory + "/");
        FileWatchManager sut = BuildSut(
            out Mock<IGuiCommands> guiCommandsMock,
            out Mock<IPluginManager> pluginManagerMock,
            out _,
            watchedDirectory);

        sut.EnableWithDirectories(new HashSet<FilePath> { watchedDirectory });

        string tempName = Path.Combine(_tempDirectory, "MyComponent.gucj.tmp");
        File.WriteAllText(tempName, "{}");
        FilePath renamedFile = new FilePath(Path.Combine(_tempDirectory, "MyComponent.gucj"));
        File.Move(tempName, renamedFile.FullPath);

        PollUntil(() => sut.ChangedFilesWaitingForFlush.Contains(renamedFile)).ShouldBeTrue(
            "a rename onto a .gucj file should be treated like any other recognized Gum file change");
    }

    [Theory]
    [InlineData("Photo.jpg")]
    [InlineData("Photo.jpeg")]
    public void EnableWithDirectories_ShouldReactToJpegRenamedIntoWatchedDirectory(string fileName)
    {
        FilePath watchedDirectory = new FilePath(_tempDirectory + "/");
        FileWatchManager sut = BuildSut(
            out _,
            out _,
            out _,
            watchedDirectory);

        sut.EnableWithDirectories(new HashSet<FilePath> { watchedDirectory });

        string tempName = Path.Combine(_tempDirectory, fileName + ".tmp");
        File.WriteAllText(tempName, "");
        FilePath renamedFile = new FilePath(Path.Combine(_tempDirectory, fileName));
        File.Move(tempName, renamedFile.FullPath);

        PollUntil(() => sut.ChangedFilesWaitingForFlush.Contains(renamedFile)).ShouldBeTrue();
    }

    [Fact]
    public void EnableWithDirectories_ThenFlush_ShouldReactToProjectCodeSettingsRenamedIntoWatchedDirectory()
    {
        // The Code tab says changes to ProjectCodeSettings.codsj reload automatically, so an
        // atomic save of it (temp file renamed over it) must be queued too (#6600).
        FilePath watchedDirectory = new FilePath(_tempDirectory + "/");
        FileWatchManager sut = BuildSut(out _, out _, out _, watchedDirectory);

        sut.EnableWithDirectories(new HashSet<FilePath> { watchedDirectory });

        string tempName = Path.Combine(_tempDirectory, "ProjectCodeSettings.codsj.tmp");
        File.WriteAllText(tempName, "{}");
        FilePath renamedFile = new FilePath(Path.Combine(_tempDirectory, "ProjectCodeSettings.codsj"));
        File.Move(tempName, renamedFile.FullPath);

        PollUntil(() => sut.ChangedFilesWaitingForFlush.Contains(renamedFile)).ShouldBeTrue(
            "a rename onto ProjectCodeSettings.codsj should be queued like an in-place save");
    }

    /// <summary>Records every raw OS event the real watcher raises, so a missing queue entry can be told
    /// apart from an event the OS never delivered.</summary>
    private sealed class RecordingWatcherFactory : IFileSystemWatcherFactory
    {
        public ConcurrentQueue<string> Events { get; } = new();
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

        public FileSystemWatcher Create()
        {
            FileSystemWatcher watcher = new FileSystemWatcher();
            watcher.Created += (_, e) => Record("Created", e.FullPath);
            watcher.Changed += (_, e) => Record("Changed", e.FullPath);
            watcher.Deleted += (_, e) => Record("Deleted", e.FullPath);
            watcher.Renamed += (_, e) => Record("Renamed", e.OldFullPath + " -> " + e.FullPath);
            watcher.Error += (_, e) => Record("Error", e.GetException().Message);
            return watcher;
        }

        private void Record(string kind, string detail) => Events.Enqueue($"{_clock.ElapsedMilliseconds}ms {kind} {detail}");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EnableWithDirectories_ShouldQueueTheEngineProfile_ForAnInPlaceEditOrAnAtomicSave(bool atomicSave)
    {
        FilePath watchedDirectory = new FilePath(_tempDirectory + "/");
        FilePath profile = new FilePath(Path.Combine(_tempDirectory, "Engine.gumengine"));
        File.WriteAllText(profile.FullPath, "{}");
        Mock<IProjectRestrictions> restrictions = new Mock<IProjectRestrictions>();
        restrictions.Setup(r => r.ProfileFilePath).Returns(profile);
        RecordingWatcherFactory watcherFactory = new RecordingWatcherFactory();
        FileWatchManager sut = BuildSut(
            out Mock<IGuiCommands> guiCommandsMock, out _, out _, watchedDirectory,
            watcherFactory: watcherFactory, projectRestrictions: restrictions.Object);
        sut.EnableWithDirectories(new HashSet<FilePath> { watchedDirectory });

        System.Diagnostics.Stopwatch elapsed = System.Diagnostics.Stopwatch.StartNew();
        if (atomicSave)
        {
            string tempName = profile.FullPath + ".tmp";
            File.WriteAllText(tempName, """{ "disableComponents": true }""");
            File.Move(tempName, profile.FullPath, overwrite: true);
        }
        else
        {
            File.WriteAllText(profile.FullPath, """{ "disableComponents": true }""");
        }

        bool queued = PollUntil(() => sut.ChangedFilesWaitingForFlush.Contains(profile));

        // Built only on failure: says whether the OS delivered the event (raw events) or the manager dropped
        // it (queue and Output lines), so the next flake explains itself.
        if (!queued) Assert.Fail(
            $"engine profile not queued after {elapsed.ElapsedMilliseconds}ms (atomicSave: {atomicSave}, watching: "
            + $"{string.Join(", ", sut.CurrentFilePathsWatching)}). Raw watcher events: "
            + $"[{string.Join(" | ", watcherFactory.Events)}]. Queue: "
            + $"[{string.Join(", ", sut.ChangedFilesWaitingForFlush)}]. Output: "
            + $"[{string.Join(" | ", guiCommandsMock.Invocations.Where(i => i.Method.Name == nameof(IGuiCommands.PrintOutput)).Select(i => i.Arguments[0]))}]");
    }

    [Fact]
    public void EnableWithDirectories_ShouldCreateDirectory_WhenWatchedDirectoryDoesNotExistYet()
    {
        // Issue #4259: watching a directory that hasn't been created yet (e.g. FontCache/ before
        // the first font is generated) used to throw and log a spurious error. The directory
        // should simply be created so the watch can proceed.
        string missingDirectory = Path.Combine(_tempDirectory, "FontCache");
        FilePath watchedDirectory = new FilePath(missingDirectory + "/");
        FileWatchManager sut = BuildSut(
            out Mock<IGuiCommands> guiCommandsMock,
            out _,
            out _,
            watchedDirectory);

        sut.EnableWithDirectories(new HashSet<FilePath> { watchedDirectory });

        Directory.Exists(missingDirectory).ShouldBeTrue();
        sut.Enabled.ShouldBeTrue();
        guiCommandsMock.Verify(g => g.PrintOutput(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void IgnoreNextChangeUntil_ShouldSuppressQueuedChange_ForIgnoredFile()
    {
        FilePath watchedDirectory = new FilePath(_tempDirectory + "/");
        FileWatchManager sut = BuildSut(
            out _,
            out Mock<IPluginManager> pluginManagerMock,
            out Mock<IFileWatchIgnoreList> ignoreListMock,
            watchedDirectory);

        FilePath ignoredFile = new FilePath(Path.Combine(_tempDirectory, "Ignored.txt"));
        ignoreListMock.Setup(i => i.TryGetIgnoreFileChange(ignoredFile)).Returns(true);

        sut.EnableWithDirectories(new HashSet<FilePath> { watchedDirectory });

        File.WriteAllText(ignoredFile.FullPath, "contents");

        // Negative assertion: poll for the un-ignored behavior (queued) and expect it NOT to
        // happen within the window, rather than a fixed sleep guessing at "long enough".
        PollUntil(() => sut.ChangedFilesWaitingForFlush.Contains(ignoredFile), timeoutMilliseconds: 1000)
            .ShouldBeFalse("an ignored file change should never be queued for flush");

        pluginManagerMock.Verify(p => p.ReactToFileChanged(ignoredFile), Times.Never);
    }

    [Fact]
    public void HandleFileSystemChange_RaisedOffUiThreadWhileWatchedDirectoriesChange_DoesNotThrow()
    {
        // FileSystemWatcher raises events on a thread-pool thread while the UI thread replaces the
        // watcher list on project load. Hammer both sides at once for a fixed number of events; the
        // unfixed code threw within a few hundred of them, so a regression fails reliably.
        FilePath watchedDirectory = new FilePath(_tempDirectory + "/");
        var uiThread = new QueuedDispatcher();
        var crashReporter = new Mock<ICrashReporter>();
        FileWatchManager sut = BuildSut(out _, out _, out _, watchedDirectory, uiThread, crashReporter.Object);
        var args = new FileSystemEventArgs(WatcherChangeTypes.Changed, _tempDirectory, "Texture.png");
        var watcherThreadExceptions = new List<Exception>();
        using var startTogether = new Barrier(2);
        const int eventCount = 20_000;

        var watcherThread = new Thread(() =>
        {
            startTogether.SignalAndWait();
            for (int i = 0; i < eventCount && watcherThreadExceptions.Count == 0; i++)
            {
                try
                {
                    sut.HandleFileSystemChange(null, args);
                }
                catch (Exception e)
                {
                    watcherThreadExceptions.Add(e);
                }
            }
        });
        watcherThread.Start();

        startTogether.SignalAndWait();
        while (watcherThread.IsAlive)
        {
            sut.EnableWithDirectories(new HashSet<FilePath> { watchedDirectory });
            uiThread.RunPending();
            sut.Disable();
        }
        watcherThread.Join();

        watcherThreadExceptions.ShouldBeEmpty();
        // The callbacks' catch-all must not be what kept the exceptions away.
        crashReporter.Verify(c => c.ReportRecoverable(It.IsAny<Exception>(), It.IsAny<string>()), Times.Never);

        // The marshaled events still reach the queue once the UI thread runs them.
        sut.EnableWithDirectories(new HashSet<FilePath> { watchedDirectory });
        sut.HandleFileSystemChange(null, args);
        uiThread.RunPending();
        sut.ChangedFilesWaitingForFlush.ShouldContain(new FilePath(args.FullPath));
    }

    [Fact]
    public void HandleFileSystemChange_IgnoredWhenRaisedButUiThreadRunsAfterWindow_StaysIgnored()
    {
        // Gum's own save must stay ignored even when the UI thread is busy past the ignore window.
        FilePath watchedDirectory = new FilePath(_tempDirectory + "/");
        var uiThread = new QueuedDispatcher();
        FileWatchManager sut = BuildSut(
            out _, out _, out Mock<IFileWatchIgnoreList> ignoreListMock, watchedDirectory, uiThread);
        sut.EnableWithDirectories(new HashSet<FilePath> { watchedDirectory });
        var args = new FileSystemEventArgs(WatcherChangeTypes.Changed, _tempDirectory, "Saved.png");
        ignoreListMock.Setup(i => i.TryGetIgnoreFileChange(It.IsAny<FilePath>())).Returns(true);

        sut.HandleFileSystemChange(null, args);
        ignoreListMock.Setup(i => i.TryGetIgnoreFileChange(It.IsAny<FilePath>())).Returns(false);
        uiThread.RunPending();

        sut.ChangedFilesWaitingForFlush.ShouldNotContain(new FilePath(args.FullPath));
    }

    [Fact]
    public void HandleFileSystemChange_ForGumsOwnSave_PrintsNothingAtTheFlush()
    {
        // A self-save would print a line per save; only reloads print (#8414).
        FilePath watchedDirectory = new FilePath(_tempDirectory + "/");
        Mock<IOutputManager> outputMock = new Mock<IOutputManager>();
        FileWatchManager sut = BuildSut(
            out Mock<IGuiCommands> guiCommandsMock, out _, out Mock<IFileWatchIgnoreList> ignoreListMock, watchedDirectory,
            outputManager: outputMock.Object);
        File.WriteAllText(Path.Combine(_tempDirectory, "MainScreen.gusx"), "<ScreenSave />");
        ignoreListMock.Setup(i => i.TryGetIgnoreFileChange(It.IsAny<FilePath>())).Returns(true);
        sut.EnableWithDirectories(new HashSet<FilePath> { watchedDirectory });
        var args = new FileSystemEventArgs(WatcherChangeTypes.Changed, _tempDirectory, "MainScreen.gusx");

        sut.HandleFileSystemChange(null, args);
        sut.Flush();

        outputMock.Verify(o => o.AddOutput(It.IsAny<string>()), Times.Never);
        guiCommandsMock.Verify(g => g.PrintOutput(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void HandleFileSystemChange_WhenReactionThrows_ReportsInsteadOfThrowing()
    {
        FilePath watchedDirectory = new FilePath(_tempDirectory + "/");
        var crashReporter = new Mock<ICrashReporter>();
        FileWatchManager sut = BuildSut(
            out Mock<IGuiCommands> guiCommandsMock, out _, out Mock<IFileWatchIgnoreList> ignoreListMock,
            watchedDirectory, crashReporter: crashReporter.Object);
        sut.PrintFileChangesToOutput = true;
        ignoreListMock.Setup(i => i.TryGetIgnoreFileChange(It.IsAny<FilePath>())).Returns(true);
        var failure = new InvalidOperationException("reaction failed");
        guiCommandsMock.Setup(g => g.PrintOutput(It.Is<string>(s => s.StartsWith("File change skipped")))).Throws(failure);
        var args = new FileSystemEventArgs(WatcherChangeTypes.Changed, _tempDirectory, "Comp.gucx");

        Should.NotThrow(() => sut.HandleFileSystemChange(null, args));

        crashReporter.Verify(c => c.ReportRecoverable(failure, It.IsAny<string>()), Times.Once);
        guiCommandsMock.Verify(g => g.PrintOutput(It.Is<string>(s => s.Contains("reaction failed"))), Times.Once);
    }

    [Fact]
    public void HandleFileSystemChange_WhenDispatcherRejectsWork_ReportsInsteadOfThrowing()
    {
        FilePath watchedDirectory = new FilePath(_tempDirectory + "/");
        var crashReporter = new Mock<ICrashReporter>();
        FileWatchManager sut = BuildSut(
            out _, out _, out _, watchedDirectory, new ThrowingDispatcher(), crashReporter.Object);
        var args = new FileSystemEventArgs(WatcherChangeTypes.Changed, _tempDirectory, "Texture.png");

        Should.NotThrow(() => sut.HandleFileSystemChange(null, args));

        crashReporter.Verify(c => c.ReportRecoverable(
            It.Is<Exception>(e => e.Message == "dispatcher shut down"), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public void Flush_ReloadsOnlyTheProject_WhenItsFileChangedWithTheElementFiles()
    {
        // #8445: the project file landed mid-queue, so elements before it reloaded one by one and then again.
        FilePath watchedDirectory = new FilePath(_tempDirectory + "/");
        string[] names = { "A", "B", "C", "D", "E", "F" };
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "Components"));
        GumProjectSave project = new GumProjectSave { FullFileName = Path.Combine(_tempDirectory, "Project.gumx") };
        File.WriteAllText(project.FullFileName, "<GumProjectSave />");
        foreach (string name in names)
        {
            project.Components.Add(new ComponentSave { Name = name });
            File.WriteAllText(Path.Combine(_tempDirectory, "Components", name + ".gucx"), "<ComponentSave />");
        }
        Mock<IFileCommands> fileCommandsMock = new Mock<IFileCommands>();
        fileCommandsMock.Setup(f => f.ProjectDirectory).Returns(watchedDirectory);
        fileCommandsMock.Setup(f => f.LoadProjectAsync(It.IsAny<string>())).Returns(System.Threading.Tasks.Task.CompletedTask);
        Mock<IProjectState> projectStateMock = new Mock<IProjectState>();
        projectStateMock.Setup(p => p.GumProjectSave).Returns(project);
        FileWatchManager sut = BuildSut(out _, out Mock<IPluginManager> pluginManagerMock, out _, watchedDirectory,
            fileCommands: fileCommandsMock.Object, projectState: projectStateMock.Object);
        ObjectFinder.Self.GumProjectSave = project;
        try
        {
            sut.EnableWithDirectories(new HashSet<FilePath> { watchedDirectory });
            foreach (string name in names)
            {
                sut.HandleFileSystemChange(null, new FileSystemEventArgs(
                    WatcherChangeTypes.Changed, Path.Combine(_tempDirectory, "Components"), name + ".gucx"));
            }
            sut.HandleFileSystemChange(null, new FileSystemEventArgs(WatcherChangeTypes.Changed, _tempDirectory, "Project.gumx"));
            PollUntil(() => sut.TimeToNextFlush.TotalSeconds <= 0).ShouldBeTrue();

            sut.Flush();

            fileCommandsMock.Verify(f => f.LoadProjectAsync(It.IsAny<string>()), Times.Once);
            pluginManagerMock.Verify(p => p.ElementReloaded(It.IsAny<ElementSave>()), Times.Never);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = null;
        }
    }
}
