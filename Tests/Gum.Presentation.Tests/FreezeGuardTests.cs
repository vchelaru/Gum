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
        exception.Message.ShouldContain("(freeze)");
        stopwatch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(20));
    }

    [Fact]
    public void Run_ShouldPass_WhenTheActionOutlastsTheFreezeLimitWithoutUsingCpu()
    {
        // Stands in for a thread starved of a core on a loaded runner: wall time passes, CPU time does not.
        if (!FreezeGuard.CanReadThreadCpuTime)
        {
            return;
        }

        FreezeGuard.Run("starved", () => Thread.Sleep(1500), FreezeLimit, WallLimit, StartLimit);
    }

    [Fact]
    public void Run_ShouldRethrow_WhenTheActionThrows()
    {
        Should.Throw<InvalidOperationException>(() =>
            FreezeGuard.Run("throws", () => throw new InvalidOperationException(), FreezeLimit, WallLimit, StartLimit));
    }
}
