using System.Collections.Concurrent;
using GumTestSupport;
using Xunit.Runner.InProc.SystemConsole;

namespace MonoGameGum.IntegrationTests;

// macOS only allows a window on the process main thread, and xunit runs tests on pool threads. So
// Main runs the xunit runner on a background thread and spends the main thread pumping
// MainThreadSynchronizationContext. What goes onto it is up to the project: MainThreadTestFramework
// moves the tests there, Gum.Avalonia.Tests moves Avalonia's UI thread (MainThreadHeadlessSession).
//
// Main calls ConsoleRunner.EntryPoint rather than ConsoleRunner.Run. Run arms a watchdog when
// EntryPoint returns that prints "Waiting 10 seconds for foreground threads to exit..." to stdout
// if the process is still alive one second later. On a loaded machine this host can take that
// long to wake the main thread and exit, and the line then lands in the JSON the test adapter
// reads from the -assemblyInfo launch, failing the run before any test starts. Main keeps the
// watchdog's force-exit but reports on stderr, where it cannot corrupt that output.
public static class Program
{
    const int ForegroundThreadExitSeconds = 10;

    public static int Main(string[] args)
    {
        BackgroundTestProcess.KeepInBackground();

        MainThreadSynchronizationContext context = MainThreadSynchronizationContext.Instance;
        using ConsoleRunner runner = new ConsoleRunner(args);

        Task<int> runnerTask = Task.Run(() => runner.EntryPoint());
        runnerTask.ContinueWith(_ => context.Complete(), TaskScheduler.Default);

        context.RunOnCurrentThread();
        int result = runnerTask.GetAwaiter().GetResult();

        StartForegroundThreadWatchdog();
        return result;
    }

    // A background thread does not keep the process alive, so this only fires when a test left a
    // foreground thread running after Main returned.
    static void StartForegroundThreadWatchdog()
    {
        Thread watchdog = new Thread(() =>
        {
            Thread.Sleep(TimeSpan.FromSeconds(ForegroundThreadExitSeconds));
            Console.Error.WriteLine(
                $"[FATAL ERROR] Foreground threads were still running {ForegroundThreadExitSeconds} seconds after the tests finished, forcing process exit");
            Environment.Exit(1);
        });
        watchdog.IsBackground = true;
        watchdog.Start();
    }
}

public sealed class MainThreadSynchronizationContext : SynchronizationContext
{
    public static MainThreadSynchronizationContext Instance { get; } = new MainThreadSynchronizationContext();

    private readonly BlockingCollection<Action> _queue;

    private MainThreadSynchronizationContext()
    {
        _queue = new BlockingCollection<Action>();
    }

    // xunit keeps the current test in AsyncLocal state, so each work item must run in the
    // ExecutionContext of the code that posted it.
    public override void Post(SendOrPostCallback d, object? state)
    {
        ExecutionContext? executionContext = ExecutionContext.Capture();
        if (executionContext == null)
        {
            _queue.Add(() => d(state));
        }
        else
        {
            _queue.Add(() => ExecutionContext.Run(executionContext, s => d(s), state));
        }
    }

    public override void Send(SendOrPostCallback d, object? state) =>
        throw new NotSupportedException("Send would deadlock when called from the main thread.");

    public override SynchronizationContext CreateCopy() => this;

    public void Complete() => _queue.CompleteAdding();

    public void RunOnCurrentThread()
    {
        SetSynchronizationContext(this);
        foreach (Action workItem in _queue.GetConsumingEnumerable())
        {
            workItem();
        }
    }
}
