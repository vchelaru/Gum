using Shouldly;
using System;
using System.Diagnostics;
using System.Threading;

namespace Gum.Presentation.Tests;

public class FreezeGuardTests
{
    private static readonly TimeSpan FreezeLimit = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan WallLimit = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(30);

    [Fact]
    public void Run_ShouldFailAtTheWallLimit_WhenTheActionBlocksForever()
    {
        using ManualResetEventSlim release = new ManualResetEventSlim();
        Stopwatch stopwatch = Stopwatch.StartNew();

        Exception? exception = Record.Exception(() =>
            FreezeGuard.Run("blocks", () => release.Wait(), FreezeLimit, WallLimit, StartLimit));
        release.Set();

        exception.ShouldNotBeNull();
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public void Run_ShouldFailOnCpuTime_WhenTheActionSpinsForever()
    {
        bool stop = false;
        Stopwatch stopwatch = Stopwatch.StartNew();

        Exception? exception = Record.Exception(() =>
            FreezeGuard.Run("spins", () => { while (!Volatile.Read(ref stop)) { } }, FreezeLimit, TimeSpan.FromMinutes(1), StartLimit));
        Volatile.Write(ref stop, true);

        exception.ShouldNotBeNull();
        exception.Message.ShouldContain(FreezeGuard.CanReadThreadCpuTime ? "(freeze, CPU time)" : "(freeze, wall time");
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public void CanReadThreadCpuTime_ShouldBeTrue_OnWindowsAndLinux()
    {
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
        {
            FreezeGuard.CanReadThreadCpuTime.ShouldBeTrue();
        }
    }

    [SkippableFact]
    public void Run_ShouldPass_WhenTheActionOutlastsTheFreezeLimitWithoutUsingCpu()
    {
        Skip.IfNot(FreezeGuard.CanReadThreadCpuTime, "This OS doesn't expose a thread's CPU time, so the guard falls back to wall time.");
        // Stands in for a thread starved of a core on a loaded runner: wall time passes, CPU time does not.

        FreezeGuard.Run("starved", () => Thread.Sleep(1500), FreezeLimit, WallLimit, StartLimit);
    }

    [SkippableFact]
    public void Run_ShouldPass_WhenTheThreadExitsBetweenThePollAndTheCpuRead()
    {
        Skip.IfNot(FreezeGuard.CanReadThreadCpuTime, "This OS doesn't expose a thread's CPU time, so the guard never reads it.");
        // An exited thread is gone from the process thread list, so its CPU time reads as unknown.
        using ManualResetEventSlim release = new ManualResetEventSlim();
        Stopwatch stopwatch = Stopwatch.StartNew();
        TimeSpan? ReadCpuTime(int osThreadId)
        {
            if (stopwatch.Elapsed < FreezeLimit)
            {
                return TimeSpan.Zero;
            }
            release.Set();
            return null;
        }

        FreezeGuard.Run("exits", () => release.Wait(), FreezeLimit, WallLimit, StartLimit, ReadCpuTime);
    }

    [Fact]
    public void Run_ShouldRethrow_WhenTheActionThrows()
    {
        Should.Throw<InvalidOperationException>(() =>
            FreezeGuard.Run("throws", () => throw new InvalidOperationException(), FreezeLimit, WallLimit, StartLimit));
    }
}
