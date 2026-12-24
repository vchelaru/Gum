using System.Runtime.InteropServices;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// macOS creates the canvas's window only on the process main thread. CI runs no canvas test there,
/// so this is what fails on it when an Avalonia or xunit update moves the UI thread.
/// </summary>
public class MainThreadHeadlessSessionTests
{
    [Fact]
    public void DeviceCode_OnMacOS_RunsOnTheProcessMainThread()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "only macOS ties windows to the main thread");

        DeviceTestThread.Run(() => IsProcessMainThread().ShouldBe(1));
    }

    [DllImport("libc", EntryPoint = "pthread_main_np")]
    private static extern int IsProcessMainThread();
}
