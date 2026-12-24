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
        return Run(startInfo, $"gumcli {string.Join(" ", args)}", Timeout);
    }

    /// <summary>
    /// Runs a process to its end. One still running at <paramref name="limit"/> is killed, and the exception carries
    /// what it had printed and, on macOS, its native stacks, so a slow or stuck run on CI explains itself.
    /// </summary>
    internal static GumCliProcess Run(ProcessStartInfo startInfo, string description, TimeSpan limit)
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
            string stacks = OperatingSystem.IsMacOS() ? SampleStacks(process.Id) : "only captured on macOS";
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{description} did not exit within {limit}.\nstdout:\n{output.GetAwaiter().GetResult()}\n"
                + $"stderr:\n{error.GetAwaiter().GetResult()}\nstacks:\n{stacks}");
        }
        return new GumCliProcess(process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }

    private static string SampleStacks(int processId)
    {
        string reportPath = Path.GetTempFileName();
        try
        {
            using Process sample = Process.Start("/usr/bin/sample",
                new[] { processId.ToString(), "2", "-mayDie", "-file", reportPath });
            sample.WaitForExit(TimeSpan.FromSeconds(60));
            return File.ReadAllText(reportPath);
        }
        finally
        {
            File.Delete(reportPath);
        }
    }
}
