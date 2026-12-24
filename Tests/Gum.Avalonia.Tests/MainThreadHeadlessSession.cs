using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Headless;
using MonoGameGum.IntegrationTests;

[assembly: AssemblyFixture(typeof(Gum.Avalonia.Tests.MainThreadHeadlessSession))]

namespace Gum.Avalonia.Tests;

/// <summary>
/// On macOS, makes the process main thread the headless Avalonia UI thread: the canvas device needs a
/// window, and AppKit aborts the process when one is created on another thread. Avalonia runs its UI
/// work on a pool thread and has no option for another one, so this parks that thread and runs its
/// queue on the main thread, which <see cref="MainThreadSynchronizationContext"/> pumps.
/// </summary>
public sealed class MainThreadHeadlessSession : IDisposable
{
    private readonly CancellationTokenSource _finished = new CancellationTokenSource();

    public MainThreadHeadlessSession()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        // Without this SDL makes the test host a Dock app and takes the focus from whoever is typing.
        // SDL reads the native environment, which Environment.SetEnvironmentVariable does not change.
        SetNativeVariable("SDL_MAC_BACKGROUND_APP", "1", overwrite: 1);

        HeadlessUnitTestSession session = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MainThreadHeadlessSession).Assembly);
        FieldInfo queueField = typeof(HeadlessUnitTestSession).GetField("_queue", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("This Avalonia version has no HeadlessUnitTestSession._queue; see its source for the new name.");
        BlockingCollection<(Action, ExecutionContext?)> queue = (BlockingCollection<(Action, ExecutionContext?)>)queueField.GetValue(session)!;

        using ManualResetEventSlim isParked = new ManualResetEventSlim();
        queue.Add((() =>
        {
            isParked.Set();
            _finished.Token.WaitHandle.WaitOne();
        }, null));
        isParked.Wait();

        MainThreadSynchronizationContext.Instance.Post(_ => RunQueue(queue), null);
    }

    public void Dispose() => _finished.Cancel();

    private void RunQueue(BlockingCollection<(Action, ExecutionContext?)> queue)
    {
        // Avalonia installs its own context, as it does on a pool thread, which has none.
        SynchronizationContext.SetSynchronizationContext(null);
        try
        {
            foreach ((Action action, ExecutionContext? executionContext) in queue.GetConsumingEnumerable(_finished.Token))
            {
                if (executionContext == null)
                {
                    action();
                }
                else
                {
                    ExecutionContext.Run(executionContext, _ => action(), null);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    [DllImport("libc", EntryPoint = "setenv")]
    private static extern int SetNativeVariable(string name, string value, int overwrite);
}
