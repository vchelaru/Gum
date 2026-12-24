using Avalonia.Headless;

namespace Gum.Avalonia.Tests;

/// <summary>
/// Runs graphics device test code on the headless Avalonia UI thread, which is where the head
/// creates the shared KNI GL device and the only thread that device may be used from (on macOS it is
/// the process main thread, see <see cref="MainThreadHeadlessSession"/>). The wait
/// is bounded: a native SDL or GL call that never returns fails the test with a message instead
/// of hanging the whole run (#5259).
/// </summary>
internal static class DeviceTestThread
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);

    public static void Run(Action action)
    {
        if (!TryRun(() => { action(); return true; }, Timeout, out _))
        {
            throw new TimeoutException(
                $"Device test code did not finish on the UI thread within {Timeout.TotalMinutes} minutes. " +
                "A native SDL or GL call is likely stuck; the UI thread stays blocked, so later tests that use it fail or hang too.");
        }
    }

    /// <summary>
    /// Runs <paramref name="function"/> on the UI thread and returns false if it is still running after
    /// <paramref name="timeout"/>. An exception it throws is rethrown here. It blocks because a test must not await
    /// Dispatch: the code after the await can run on the UI thread itself, and the next test then waits for that
    /// thread forever.
    /// </summary>
    public static bool TryRun<T>(Func<T> function, TimeSpan timeout, out T? result)
    {
        Task<T> dispatched = HeadlessUnitTestSession.GetOrStartForAssembly(typeof(DeviceTestThread).Assembly)
            .Dispatch(function, CancellationToken.None);
        // WhenAny never faults, so the exception below is the original one and not an AggregateException.
        if (!Task.WhenAny(dispatched).Wait(timeout))
        {
            result = default;
            return false;
        }
        result = dispatched.GetAwaiter().GetResult();
        return true;
    }
}
