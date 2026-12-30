using System.Diagnostics;

namespace Gum.Cli.Tests.EndToEnd;

/// <summary>
/// Runs the built gumcli as its own process, the way a script or CI job does, with no console
/// window. On Windows it runs the apphost (gumcli.exe), whose folder is the test output folder, so
/// the software OpenGL copied there for the rendering commands is the one it loads; elsewhere it
/// runs gumcli.dll through the dotnet host.
/// </summary>
internal sealed class GumCliProcess
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(3);

    private GumCliProcess(int exitCode, string standardOutput, string standardError)
    {
        ExitCode = exitCode;
        StandardOutput = standardOutput;
        StandardError = standardError;
    }

    public int ExitCode { get; }

    public string StandardOutput { get; }

    public string StandardError { get; }

    /// <summary>Both streams, for a failure message.</summary>
    public string Transcript => $"exit {ExitCode}\nstdout:\n{StandardOutput}\nstderr:\n{StandardError}";

    public static GumCliProcess Run(string workingDirectory, params string[] args)
    {
        string folder = AppContext.BaseDirectory;
        ProcessStartInfo startInfo;
        if (OperatingSystem.IsWindows())
        {
            startInfo = new ProcessStartInfo(Path.Combine(folder, "gumcli.exe"));
        }
        else
        {
            startInfo = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") is { Length: > 0 } host ? host : "dotnet");
            startInfo.ArgumentList.Add(Path.Combine(folder, "gumcli.dll"));
        }
        foreach (string arg in args)
        {
            startInfo.ArgumentList.Add(arg);
        }
        startInfo.WorkingDirectory = workingDirectory;
        // The monogame backend creates a window; without this SDL gives it the focus on macOS.
        startInfo.Environment["SDL_MAC_BACKGROUND_APP"] = "1";
        return Run(startInfo, $"gumcli {string.Join(" ", args)}", Timeout);
    }

    /// <summary>
    /// Runs a process to its end. One still running at <paramref name="limit"/> is killed, and the exception carries
    /// what it had printed and, on macOS, its native stacks, so a slow or stuck run on CI explains itself.
    /// </summary>
    internal static GumCliProcess Run(ProcessStartInfo startInfo, string description, TimeSpan limit,
        Func<int, string>? captureStacks = null)
    {
        startInfo.CreateNoWindow = true;
        startInfo.UseShellExecute = false;
        startInfo.RedirectStandardOutput = true;
        startInfo.RedirectStandardError = true;

        using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException($"{description} did not start.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(limit))
        {
            string stacks;
            try
            {
                stacks = (captureStacks ?? CaptureStacks)(process.Id);
            }
            catch (Exception exception)
            {
                stacks = $"not captured: {exception}";
            }
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{description} did not exit within {limit}.\nstdout:\n{ReadAfterKill(output)}\n"
                + $"stderr:\n{ReadAfterKill(error)}\nstacks:\n{stacks}");
        }
        return new GumCliProcess(process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }

    // A process that outlives the kill can hold the pipe open, so the read has its own limit.
    private static string ReadAfterKill(Task<string> stream) =>
        stream.Wait(TimeSpan.FromSeconds(5)) ? stream.Result : "(not available: another process still holds the pipe)";

    private static string CaptureStacks(int processId)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return "only captured on macOS";
        }

        string reportPath = Path.GetTempFileName();
        try
        {
            ProcessStartInfo startInfo = new ProcessStartInfo("/usr/bin/sample",
                new[] { processId.ToString(), "2", "-mayDie", "-file", reportPath })
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using Process sample = Process.Start(startInfo) ?? throw new InvalidOperationException("sample did not start.");
            Task<string> output = sample.StandardOutput.ReadToEndAsync();
            Task<string> error = sample.StandardError.ReadToEndAsync();
            bool exited = sample.WaitForExit(TimeSpan.FromSeconds(60));
            if (!exited)
            {
                sample.Kill(entireProcessTree: true);
            }
            string report = File.ReadAllText(reportPath);
            return report.Length > 0
                ? report
                : $"sample wrote no report ({(exited ? $"exit {sample.ExitCode}" : "killed after 60 s")}).\n"
                    + $"stdout:\n{ReadAfterKill(output)}\nstderr:\n{ReadAfterKill(error)}";
        }
        finally
        {
            File.Delete(reportPath);
        }
    }
}
