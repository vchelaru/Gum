using System.Diagnostics;
using Shouldly;

namespace Gum.Cli.Tests.EndToEnd;

public class GumCliProcessTests
{
    [Fact]
    public void Run_PastTheLimit_ReportsWhatTheProcessPrinted_AndItsStacksOnMacOS()
    {
        TimeoutException exception = Should.Throw<TimeoutException>(
            () => GumCliProcess.Run(PrintThenWait("printed-before-the-limit"), "slow child", TimeSpan.FromSeconds(3)));

        exception.Message.ShouldContain("slow child did not exit within 00:00:03");
        exception.Message.ShouldContain("printed-before-the-limit");
        if (OperatingSystem.IsMacOS())
        {
            exception.Message.ShouldContain("Call graph:");
        }
    }

    [Fact]
    public void Run_PastTheLimit_WhenCapturingStacksThrows_StillKillsTheProcess_AndReportsBoth()
    {
        TimeoutException exception = Should.Throw<TimeoutException>(
            () => GumCliProcess.Run(PrintThenWait("printed-before-the-limit"), "slow child", TimeSpan.FromSeconds(3),
                _ => throw new InvalidOperationException("the sampler failed")));

        // The printed text can only be read to its end once the child is dead.
        exception.Message.ShouldContain("printed-before-the-limit");
        exception.Message.ShouldContain("the sampler failed");
    }

    private static ProcessStartInfo PrintThenWait(string text) => OperatingSystem.IsWindows()
        ? new ProcessStartInfo("cmd.exe", $"/c \"echo {text}& ping -n 60 127.0.0.1 >nul\"")
        : new ProcessStartInfo("/bin/sh") { ArgumentList = { "-c", $"echo {text}; sleep 60" } };
}
