using System.Diagnostics;
using Shouldly;

namespace Gum.Cli.Tests.EndToEnd;

public class GumCliProcessTests
{
    [Fact]
    public void Run_PastTheLimit_ReportsWhatTheProcessPrinted_AndItsStacksOnMacOS()
    {
        ProcessStartInfo startInfo = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("cmd.exe", "/c \"echo printed-before-the-limit& ping -n 60 127.0.0.1 >nul\"")
            : new ProcessStartInfo("/bin/sh") { ArgumentList = { "-c", "echo printed-before-the-limit; sleep 60" } };

        TimeoutException exception = Should.Throw<TimeoutException>(
            () => GumCliProcess.Run(startInfo, "slow child", TimeSpan.FromSeconds(3)));

        exception.Message.ShouldContain("slow child did not exit within 00:00:03");
        exception.Message.ShouldContain("printed-before-the-limit");
        if (OperatingSystem.IsMacOS())
        {
            exception.Message.ShouldContain("Call graph:");
        }
    }
}
