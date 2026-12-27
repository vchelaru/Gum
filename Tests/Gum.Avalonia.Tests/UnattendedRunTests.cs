using System.Threading.Channels;
using Gum.Avalonia.Diagnostics;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// The unattended (<c>--exit-after</c>) run's order (#5170): the screenshot waits for the project
/// load and a canvas frame, and a run that isn't ready by the deadline fails instead of capturing.
/// </summary>
public class UnattendedRunTests
{
    // Only stops a hang; no test depends on how long anything takes.
    private static readonly TimeSpan _hangTimeout = TimeSpan.FromSeconds(10);

    // The run continues on pool threads. A test awaits each step's handoff and never polls the
    // probe's state: List.Add raises Count before it stores the item.
    private sealed class Probe
    {
        public TaskCompletionSource<UnattendedStartupOutcome> Startup { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Deadline { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly Channel<TaskCompletionSource> _frameRequests = Channel.CreateUnbounded<TaskCompletionSource>();
        public List<string> Events { get; } = new();
        public StringWriter Output { get; } = new();
        public StringWriter Error { get; } = new();

        public Task<int?> Run(bool zoomToFit = false, bool screenshot = true, Func<string?>? describeCanvas = null, Func<Task>? settle = null,
            Func<bool>? hasShownNotice = null, Func<Task>? captureDelay = null) =>
            UnattendedRun.RunAsync(
                Startup.Task,
                Deadline.Task,
                exitAfterSeconds: 8,
                nextCanvasFrame: () =>
                {
                    Events.Add("frame requested");
                    TaskCompletionSource frame = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    _frameRequests.Writer.TryWrite(frame).ShouldBeTrue();
                    return frame.Task;
                },
                zoomToFit: zoomToFit ? () => { Events.Add("zoom"); return "zoomed"; } : null,
                capture: screenshot ? () => Events.Add("capture") : null,
                Output,
                Error,
                describeCanvas,
                settle,
                hasShownNotice,
                captureDelay);

        /// <summary>Waits for the run's next frame request; completing the result presents that frame.</summary>
        public Task<TaskCompletionSource> NextFrameRequest() =>
            _frameRequests.Reader.ReadAsync(TestContext.Current.CancellationToken).AsTask().WaitAsync(_hangTimeout);
    }

    [Fact]
    public async Task Capture_WaitsForStartup_ThenForACanvasFrame()
    {
        Probe probe = new Probe();

        Task<int?> run = probe.Run();
        await Task.Yield();
        probe.Events.ShouldBeEmpty("nothing happens before the project has loaded");

        probe.Startup.SetResult(UnattendedStartupOutcome.Ready);
        TaskCompletionSource frame = await probe.NextFrameRequest();
        probe.Events.ShouldNotContain("capture");

        frame.SetResult();

        (await run.WaitAsync(_hangTimeout)).ShouldBe(0);
        probe.Events.ShouldBe(new[] { "frame requested", "capture" });
    }

    [Fact]
    public async Task Capture_WaitsForTheUiToSettle_AfterTheLastFrame()
    {
        Probe probe = new Probe();
        TaskCompletionSource settling = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource settled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task<int?> run = probe.Run(settle: () => { probe.Events.Add("settle"); settling.SetResult(); return settled.Task; });
        probe.Startup.SetResult(UnattendedStartupOutcome.Ready);
        TaskCompletionSource frame = await probe.NextFrameRequest();
        frame.SetResult();
        await settling.Task.WaitAsync(_hangTimeout);
        probe.Events.ShouldNotContain("capture", "icons are still being filled in");
        settled.SetResult();

        (await run.WaitAsync(_hangTimeout)).ShouldBe(0);
        probe.Events.ShouldBe(new[] { "frame requested", "settle", "capture" });
    }

    // Time-driven canvas content (an .achx, an animation preview) needs the run to keep going before the capture.
    [Fact]
    public async Task CaptureDelay_WaitsAfterSettling_ThenDrawsAFreshFrame_BeforeCapturing()
    {
        Probe probe = new Probe();
        TaskCompletionSource delaying = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource delay = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task<int?> run = probe.Run(settle: () => { probe.Events.Add("settle"); return Task.CompletedTask; },
            captureDelay: () => { probe.Events.Add("delay"); delaying.SetResult(); return delay.Task; });
        probe.Startup.SetResult(UnattendedStartupOutcome.Ready);
        TaskCompletionSource frame = await probe.NextFrameRequest();
        frame.SetResult();
        await delaying.Task.WaitAsync(_hangTimeout);
        probe.Events.ShouldNotContain("capture", "the delay has not run out");
        delay.SetResult();
        frame = await probe.NextFrameRequest();
        probe.Events.ShouldNotContain("capture", "the frame after the delay has not been drawn");
        frame.SetResult();

        (await run.WaitAsync(_hangTimeout, TestContext.Current.CancellationToken)).ShouldBe(0);
        probe.Events.ShouldBe(new[] { "frame requested", "settle", "delay", "frame requested", "capture" });
    }

    [Fact]
    public async Task DeadlineDuringTheCaptureDelay_FailsWithoutCapturing()
    {
        Probe probe = new Probe();
        TaskCompletionSource delaying = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        Task<int?> run = probe.Run(captureDelay: () => { probe.Events.Add("delay"); delaying.SetResult(); return new TaskCompletionSource().Task; });
        probe.Startup.SetResult(UnattendedStartupOutcome.Ready);
        TaskCompletionSource frame = await probe.NextFrameRequest();
        frame.SetResult();
        await delaying.Task.WaitAsync(_hangTimeout);
        probe.Deadline.SetResult();

        (await run.WaitAsync(_hangTimeout, TestContext.Current.CancellationToken)).ShouldBe(1);
        probe.Error.ToString().ShouldContain("--capture-delay");
        probe.Events.ShouldNotContain("capture");
    }

    // A dismissed OK-only message may be an error report, so the run must not look like a success (#8451).
    [Fact]
    public async Task NoticeShownDuringTheRun_CapturesThenFails()
    {
        Probe probe = new Probe();

        Task<int?> run = probe.Run(hasShownNotice: () => true);
        probe.Startup.SetResult(UnattendedStartupOutcome.Ready);
        TaskCompletionSource frame = await probe.NextFrameRequest();
        frame.SetResult();

        (await run.WaitAsync(_hangTimeout, TestContext.Current.CancellationToken)).ShouldBe(1);
        probe.Events.ShouldBe(new[] { "frame requested", "capture" });
        probe.Error.ToString().ShouldContain("showed a message");
    }

    [Fact]
    public async Task ZoomToFit_RunsBetweenTwoFrames_AndReportsTheFit()
    {
        Probe probe = new Probe();

        Task<int?> run = probe.Run(zoomToFit: true);
        probe.Startup.SetResult(UnattendedStartupOutcome.Ready);
        TaskCompletionSource frame = await probe.NextFrameRequest();
        frame.SetResult();
        frame = await probe.NextFrameRequest();
        probe.Events.ShouldNotContain("capture", "the fitted camera has not been drawn yet");
        frame.SetResult();

        (await run.WaitAsync(_hangTimeout)).ShouldBe(0);
        // The first frame makes the camera's view size current before the fit reads it.
        probe.Events.ShouldBe(new[] { "frame requested", "zoom", "frame requested", "capture" });
        probe.Output.ToString().ShouldContain("zoomed");
    }

    [Fact]
    public async Task DeadlineBeforeTheProjectLoads_FailsWithoutCapturing()
    {
        Probe probe = new Probe();

        Task<int?> run = probe.Run();
        probe.Deadline.SetResult();

        (await run.WaitAsync(_hangTimeout)).ShouldBe(1);
        probe.Error.ToString().ShouldContain("--exit-after");
        probe.Startup.SetResult(UnattendedStartupOutcome.Ready);
        await Task.Delay(50);
        probe.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task DeadlineBeforeTheCanvasDraws_FailsWithoutCapturing()
    {
        Probe probe = new Probe();

        Task<int?> run = probe.Run();
        probe.Startup.SetResult(UnattendedStartupOutcome.Ready);
        await probe.NextFrameRequest();
        probe.Deadline.SetResult();

        (await run.WaitAsync(_hangTimeout)).ShouldBe(1);
        probe.Error.ToString().ShouldContain("frame");
        probe.Events.ShouldNotContain("capture");
    }

    [Fact]
    public async Task DeadlineBeforeTheCanvasDraws_ReportsTheCanvasState()
    {
        Probe probe = new Probe();

        Task<int?> run = probe.Run(describeCanvas: () => "ticks=7");
        probe.Startup.SetResult(UnattendedStartupOutcome.Ready);
        await probe.NextFrameRequest();
        probe.Deadline.SetResult();

        (await run.WaitAsync(_hangTimeout)).ShouldBe(1);
        probe.Error.ToString().ShouldContain("Canvas state: ticks=7");
    }

    [Fact]
    public async Task FailedStartup_FailsWithoutWaitingForAFrame()
    {
        Probe probe = new Probe();

        Task<int?> run = probe.Run();
        probe.Startup.SetResult(UnattendedStartupOutcome.Failed);

        (await run.WaitAsync(_hangTimeout)).ShouldBe(1);
        probe.Events.ShouldBeEmpty();
    }

    [Fact]
    public async Task StartupThatAlreadyAskedToExit_IsLeftAlone()
    {
        Probe probe = new Probe();

        Task<int?> run = probe.Run();
        probe.Startup.SetResult(UnattendedStartupOutcome.ExitRequested);

        (await run.WaitAsync(_hangTimeout)).ShouldBeNull();
        probe.Events.ShouldBeEmpty();
    }
}
