using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.ToolStates;
using Moq;
using Shouldly;
using Xunit;

namespace Gum.Presentation.Tests;

/// <summary>
/// Clicking Preview starts the process off the UI thread (#9396), so a slow process start cannot
/// freeze the tool. These pin what happens while the start is still running and once it lands.
/// </summary>
public class PreviewLauncherBackgroundStartTests : IDisposable
{
    private readonly Mock<ISelectedState> _selectedState = new();
    private readonly Mock<IProjectManager> _projectManager = new();
    private readonly Mock<IOutputManager> _outputManager = new();
    private readonly Mock<IPreviewGumxProjectionService> _projection = new();
    private readonly RecordingStarter _starter = new RecordingStarter();
    private readonly QueuedPreviewDispatcher _dispatcher = new QueuedPreviewDispatcher();
    private readonly DeferredStart _deferred = new DeferredStart();

    public void Dispose()
    {
        _starter.Gate.Set();
        foreach (string file in _starter.SelectionFiles)
        {
            File.Delete(file);
        }
    }

    private PreviewLauncher CreateLauncher(Func<Func<IPreviewProcess?>, Task<IPreviewProcess?>>? runOffThread)
    {
        GumProjectSave project = new GumProjectSave { FullFileName = "/MyGame/GumProject.gumx" };
        project.Screens.Add(new ScreenSave { Name = "MainMenu" });
        _projectManager.SetupGet(p => p.GumProjectSave).Returns(project);
        _selectedState.SetupGet(s => s.SelectedElement).Returns(project.Screens[0]);
        return new PreviewLauncher(_selectedState.Object, _projectManager.Object, _outputManager.Object, _projection.Object,
            _starter, _dispatcher, () => false, runOffThread);
    }

    [Fact]
    public async Task Launch_StartsTheProcessOffTheCallingThread_AndReportsItOnTheUiThread()
    {
        _starter.Gate.Reset();
        PreviewLauncher launcher = CreateLauncher(runOffThread: null);
        int runningChanged = 0;
        launcher.RunningChanged += () => runningChanged++;
        int callingThread = Environment.CurrentManagedThreadId;

        launcher.Launch();

        _starter.HasReturned.ShouldBeFalse("Launch waited for the process start");
        launcher.IsRunning.ShouldBeFalse();
        _starter.Gate.Set();
        await _dispatcher.WhenPosted().WaitAsync(TimeSpan.FromSeconds(10));
        _dispatcher.RunPosted();

        _starter.StartThreadId.ShouldNotBe(callingThread);
        launcher.IsRunning.ShouldBeTrue();
        runningChanged.ShouldBe(1);
        _outputManager.Verify(o => o.AddOutput("Launched preview for \"MainMenu\"."), Times.Once);
    }

    [Fact]
    public void Close_WhileStarting_ClosesThePreviewOnceItStarts()
    {
        PreviewLauncher launcher = CreateLauncher(_deferred.Run);
        launcher.Launch();
        _deferred.IsPending.ShouldBeTrue();

        launcher.Close();
        _deferred.Finish();
        _dispatcher.RunPosted();

        _starter.Process.CloseCount.ShouldBe(1);
        launcher.IsRunning.ShouldBeFalse();
        _outputManager.Verify(o => o.AddOutput(It.Is<string>(m => m.Contains("Launched"))), Times.Never);
        File.Exists(_starter.SelectionFiles.Single()).ShouldBeFalse();
    }

    [Fact]
    public void ProjectChange_WhileStarting_ClosesThePreviewOnceItStarts()
    {
        PreviewLauncher launcher = CreateLauncher(_deferred.Run);
        launcher.Launch();
        _deferred.IsPending.ShouldBeTrue();

        GumProjectSave other = new GumProjectSave { FullFileName = "/OtherGame/GumProject.gumx" };
        _projectManager.SetupGet(p => p.GumProjectSave).Returns(other);
        launcher.ReactToProjectLoaded(other);
        _deferred.Finish();
        _dispatcher.RunPosted();

        _starter.Process.CloseCount.ShouldBe(1);
        launcher.IsRunning.ShouldBeFalse();
    }

    [Fact]
    public void Launch_WhileStarting_RequestsNoSecondStartAndRaisesNothing()
    {
        PreviewLauncher launcher = CreateLauncher(_deferred.Run);
        launcher.Launch();
        _deferred.IsPending.ShouldBeTrue();

        launcher.Launch();
        _deferred.Finish();
        _dispatcher.RunPosted();

        _deferred.RunCount.ShouldBe(1);
        _starter.Process.ActivateCount.ShouldBe(0);
        launcher.IsRunning.ShouldBeTrue();
    }

    [Fact]
    public void PushSelection_WhileStarting_UpdatesTheSelectionThePreviewReads()
    {
        PreviewLauncher launcher = CreateLauncher(_deferred.Run);
        launcher.Launch();
        _deferred.IsPending.ShouldBeTrue();

        launcher.PushSelection(new ScreenSave { Name = "Options" });
        _deferred.Finish();

        PreviewSelectionMessage? message = PreviewSelectionMessage.TryParse(File.ReadAllLines(_starter.SelectionFiles.Single()));
        message.ShouldNotBeNull().ElementName.ShouldBe("Options");
    }

    [Fact]
    public void Close_WhileAStartThatThrowsIsPending_LeavesNoUnobservedTaskException()
    {
        const string marker = "preview start refused";
        bool sawMarker = false;
        EventHandler<UnobservedTaskExceptionEventArgs> handler = (_, e) =>
        {
            if (e.Exception.Flatten().InnerExceptions.Any(inner => inner.Message == marker))
            {
                sawMarker = true;
                e.SetObserved();
            }
        };
        TaskScheduler.UnobservedTaskException += handler;
        try
        {
            LaunchCloseAndFailTheStart(marker);
            for (int i = 0; i < 3; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= handler;
        }

        // The tool's crash reporter sends every unobserved task exception to Sentry.
        sawMarker.ShouldBeFalse("a start cancelled by Close faulted and nothing observed it");
    }

    // Not inlined, so the launcher and its faulted start are unreachable once it returns.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void LaunchCloseAndFailTheStart(string message)
    {
        _starter.StartThrows = new System.ComponentModel.Win32Exception(5, message);
        DeferredStart deferred = new DeferredStart();
        PreviewLauncher launcher = CreateLauncher(deferred.Run);
        launcher.Launch();
        launcher.Close();
        deferred.Finish();
    }

    /// <summary>Holds the process start until the test finishes it, on the test's own thread.</summary>
    private sealed class DeferredStart
    {
        private Func<IPreviewProcess?>? _work;
        private TaskCompletionSource<IPreviewProcess?>? _completion;

        public bool IsPending => _work != null;

        /// <summary>How many starts the launcher asked for.</summary>
        public int RunCount { get; private set; }

        public Task<IPreviewProcess?> Run(Func<IPreviewProcess?> work)
        {
            RunCount++;
            _work = work;
            _completion = new TaskCompletionSource<IPreviewProcess?>();
            return _completion.Task;
        }

        public void Finish()
        {
            Func<IPreviewProcess?> work = _work ?? throw new InvalidOperationException("No start is pending.");
            _work = null;
            try
            {
                _completion!.SetResult(work());
            }
            catch (Exception exception)
            {
                _completion!.SetException(exception);
            }
            _completion = null;
        }
    }

    private sealed class FakeProcess : IPreviewProcess
    {
        public bool HasExited { get; private set; }

        public int CloseCount { get; private set; }

        public int ActivateCount { get; private set; }

        public void Close()
        {
            CloseCount++;
            HasExited = true;
        }

        public void Activate() => ActivateCount++;
    }

    private sealed class RecordingStarter : IPreviewProcessStarter
    {
        public RecordingStarter()
        {
            Gate = new ManualResetEventSlim(initialState: true);
            Process = new FakeProcess();
        }

        /// <summary>Start waits on this (at most a few seconds, so a regression fails instead of hanging).</summary>
        public ManualResetEventSlim Gate { get; }

        public FakeProcess Process { get; }

        public List<string> SelectionFiles { get; } = new List<string>();

        public int StartCount { get; private set; }

        public int StartThreadId { get; private set; }

        public Exception? StartThrows { get; set; }

        private volatile bool _hasReturned;

        public bool HasReturned => _hasReturned;

        public ResolvedPreviewExecutable? Resolve() => new ResolvedPreviewExecutable("GumPreview.exe", IsNativeAot: false);

        public IPreviewProcess? Start(ProcessStartInfo startInfo)
        {
            StartCount++;
            StartThreadId = Environment.CurrentManagedThreadId;
            SelectionFiles.Add(startInfo.ArgumentList.SkipWhile(a => a != "--selection-file").Skip(1).First());
            if (StartThrows != null)
            {
                throw StartThrows;
            }
            Gate.Wait(TimeSpan.FromSeconds(3));
            _hasReturned = true;
            return Process;
        }
    }
}
