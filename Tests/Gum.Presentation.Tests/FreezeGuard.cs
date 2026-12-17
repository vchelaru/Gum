using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;

namespace Gum.Presentation.Tests;

/// <summary>
/// Runs an action on its own thread and fails the test if it freezes. A freeze is judged by the CPU time
/// the action's thread used, not by wall time: on a loaded runner a thread can wait seconds for a core, and
/// that wait must not read as a freeze. An action that spins fails once it has used the freeze limit of CPU
/// time; one that blocks without using CPU fails at the wall limit. Where the thread's CPU time can't be
/// read (macOS), the freeze limit applies to wall time instead.
/// </summary>
internal static class FreezeGuard
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    public static void Run(string label, Action action, TimeSpan freezeLimit, TimeSpan wallLimit, TimeSpan startLimit) =>
        Run(label, action, freezeLimit, wallLimit, startLimit, GetThreadCpuTime);

    internal static void Run(string label, Action action, TimeSpan freezeLimit, TimeSpan wallLimit, TimeSpan startLimit,
        Func<int, TimeSpan?> readThreadCpuTime)
    {
        Exception? failure = null;
        long startedTicks = 0;
        int? osThreadId = null;
        ManualResetEventSlim started = new ManualResetEventSlim();
        Thread thread = new Thread(() =>
        {
            osThreadId = GetCurrentOsThreadId();
            Interlocked.Exchange(ref startedTicks, Stopwatch.GetTimestamp());
            started.Set();
            try
            {
                action();
            }
            catch (Exception exception)
            {
                failure = exception;
            }
        })
        { IsBackground = true, Name = "FreezeGuard" };

        Stopwatch total = Stopwatch.StartNew();
        thread.Start();
        if (!started.Wait(startLimit))
        {
            Assert.Fail($"{label}: thread did not start in {startLimit.TotalMilliseconds:F0} ms (machine stalled, not a freeze); " +
                Describe(total, thread, running: TimeSpan.Zero, cpu: null));
        }

        while (!thread.Join(PollInterval))
        {
            TimeSpan running = Stopwatch.GetElapsedTime(Interlocked.Read(ref startedTicks));
            TimeSpan? cpu = osThreadId is int id ? readThreadCpuTime(id) : null;
            if (cpu is TimeSpan used ? used >= freezeLimit : running >= freezeLimit)
            {
                // A thread that exits after the poll's Join times out is gone from the process thread list,
                // so its CPU time reads as unknown. Give it one more poll to finish before calling it a freeze.
                if (cpu == null && thread.Join(PollInterval))
                {
                    break;
                }
                Assert.Fail(cpu == null
                    ? $"{label}: did not finish after {freezeLimit.TotalMilliseconds:F0} ms of wall time (freeze, wall time; CPU time unreadable); " + Describe(total, thread, running, cpu)
                    : $"{label}: did not finish after {freezeLimit.TotalMilliseconds:F0} ms of CPU time (freeze, CPU time); " + Describe(total, thread, running, cpu));
            }
            if (running >= wallLimit)
            {
                Assert.Fail($"{label}: did not finish in {wallLimit.TotalMilliseconds:F0} ms while using little CPU " +
                    "(blocked or starved); " + Describe(total, thread, running, cpu));
            }
        }

        if (failure != null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    public static bool CanReadThreadCpuTime =>
        GetCurrentOsThreadId() is int id && GetThreadCpuTime(id) != null;

    private static string Describe(Stopwatch total, Thread thread, TimeSpan running, TimeSpan? cpu)
    {
        ThreadPool.GetAvailableThreads(out int availableWorkers, out _);
        ThreadPool.GetMaxThreads(out int maxWorkers, out _);
        return $"total {total.ElapsedMilliseconds} ms, running {running.TotalMilliseconds:F0} ms, " +
            $"cpu {(cpu == null ? "unknown" : $"{cpu.Value.TotalMilliseconds:F0} ms")}, " +
            $"thread state {thread.ThreadState}, cpus {Environment.ProcessorCount}, " +
            $"pool busy workers {maxWorkers - availableWorkers}, pool threads {ThreadPool.ThreadCount}, " +
            $"pool queued {ThreadPool.PendingWorkItemCount}";
    }

    private static int? GetCurrentOsThreadId()
    {
        if (OperatingSystem.IsWindows())
        {
            return (int)GetCurrentThreadId();
        }
        if (OperatingSystem.IsLinux())
        {
            // "/proc/thread-self" links to "/proc/<pid>/task/<tid>".
            string? target = new DirectoryInfo("/proc/thread-self").LinkTarget;
            return target != null && int.TryParse(Path.GetFileName(target), out int tid) ? tid : null;
        }
        return null;
    }

    private static TimeSpan? GetThreadCpuTime(int osThreadId)
    {
        try
        {
            using Process process = Process.GetCurrentProcess();
            foreach (ProcessThread processThread in process.Threads)
            {
                if (processThread.Id == osThreadId)
                {
                    return processThread.TotalProcessorTime;
                }
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or PlatformNotSupportedException or Win32Exception)
        {
        }
        return null;
    }

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();
}
