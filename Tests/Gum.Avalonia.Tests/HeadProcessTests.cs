using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Gum.Avalonia.Tests.Harness;
using Gum.Managers;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// The full-startup layer: the real head executable, run unattended on a copy of a fixture project,
/// goes through the whole startup sequence (settings, plugins, canvas, project load, selection) and
/// exits cleanly. Composition tests prove the container resolves; only a real run proves the order.
/// </summary>
/// <remarks>
/// Needs a display and a GL driver for the canvas, so it is skipped on headless machines and on CI
/// runners unless <c>GUM_RUN_HEAD_PROCESS_TEST=1</c> opts in (the Linux CI job does, under Xvfb with
/// Mesa's software GL).
/// </remarks>
[NeedsDisplay]
public class HeadProcessTests
{
    private const string SkipReason = "needs a display and a GL driver; set GUM_RUN_HEAD_PROCESS_TEST=1 to run it on CI";

    private static bool CanRunTheHead => TestEnvironment.CanUseDisplay("GUM_RUN_HEAD_PROCESS_TEST");

    private sealed record HeadRun(int ExitCode, string Output, string Errors, TimeSpan Elapsed, string LogTail, int DeviceReadyCount)
    {
        /// <summary>
        /// What an assertion on this run prints. A native crash (exit 139 is SIGSEGV, 128 + signal on Linux)
        /// leaves stderr empty, so this adds the exit code and the tail of the head's own log (GL adapter, stages).
        /// </summary>
        public string Diagnosis => FormatDiagnosis(ExitCode, Elapsed, Errors, LogTail, !OperatingSystem.IsWindows());
    }

    private static string FormatDiagnosis(int exitCode, TimeSpan elapsed, string errors, string logTail, bool exitCodeIsShellStyle) =>
        $"exit code {exitCode} after {elapsed.TotalMilliseconds:F0} ms"
        + (exitCodeIsShellStyle && exitCode > 128 ? $" (signal {exitCode - 128})" : "")
        + $"\nstderr: {errors}\nhead log tail:\n{logTail}";

    [Fact]
    public void FormatDiagnosis_ExitCode139_NamesSignal11AndKeepsTheLogTail()
    {
        string text = FormatDiagnosis(139, TimeSpan.FromMilliseconds(7000), "", "device.ready renderer 'llvmpipe'", exitCodeIsShellStyle: true);

        text.ShouldContain("signal 11");
        text.ShouldContain("device.ready renderer 'llvmpipe'");
        text.ShouldContain("7000 ms");
    }

    [Fact]
    public async Task UnattendedRun_LoadsAProject_AndCaptures()
    {
        Assert.SkipUnless(CanRunTheHead, SkipReason);
        using ScratchProject scratch = ScratchProject.Create();

        // --exit-after is only the upper bound (#5170). That the run ends once ready rather than at the bound is
        // UnattendedRunTests.Capture_WaitsForStartup_ThenForACanvasFrame, whose deadline never completes.
        HeadRun run = await RunHead(scratch.Project, "--exit-after", "90", "--screenshot", scratch.Screenshot, "--user-data", scratch.UserData);

        run.ExitCode.ShouldBe(0, run.Errors);
        run.Errors.ShouldNotContain("Startup failed");
        File.Exists(scratch.Screenshot).ShouldBeTrue();
        File.Exists(Path.Combine(scratch.UserData, "GeneralSettings.xml")).ShouldBeTrue("the run's settings must be written under its own folder");
#if DEBUG
        // Creating the device pumps the dispatcher; a canvas frame tick in the middle used to build a second one.
        run.DeviceReadyCount.ShouldBe(1, "the tool log's device.ready lines, one per created device");
#endif
    }

    // With nothing to reopen, startup asks for a new project in a modal dialog that nobody answers (#8451).
    [Fact]
    public async Task UnattendedRun_WithNoProject_CancelsTheNewProjectDialogAndCaptures()
    {
        Assert.SkipUnless(CanRunTheHead, SkipReason);
        using ScratchProject scratch = ScratchProject.Create();

        HeadRun run = await RunHead("--exit-after", "60", "--screenshot", scratch.Screenshot, "--user-data", scratch.UserData);

        run.ExitCode.ShouldBe(0, run.Diagnosis);
        run.Errors.ShouldContain("NewProjectDialogViewModel");
        File.Exists(scratch.Screenshot).ShouldBeTrue();
    }

    // macOS brings a launched app that shows a window to the front unless its activation policy forbids it (#9798).
    // It was only seen doing so while the app that launched it was in front, so anything else in front skips the test.
    [Fact]
    public async Task UnattendedRun_NeverBecomesTheFrontApp()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "the front app is read with macOS's lsappinfo");
        Assert.SkipUnless(CanRunTheHead, SkipReason);
        int? frontBefore = await ReadFrontAppPid();
        Assert.SkipUnless(await IsThisProcessOrAnAncestor(frontBefore), $"the app in front (pid {frontBefore}) is not the one running the tests");
        using ScratchProject scratch = ScratchProject.Create();

        using Process process = Process.Start(HeadStartInfo(scratch.Project, "--exit-after", "90", "--capture-delay", "1",
            "--screenshot", scratch.Screenshot, "--user-data", scratch.UserData))!;
        Task<string> output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        Task<string> errors = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        HashSet<int?> inFront = new HashSet<int?>();
        while (!process.HasExited)
        {
            inFront.Add(await ReadFrontAppPid());
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        process.ExitCode.ShouldBe(0, await errors);
        await output;
        File.Exists(scratch.Screenshot).ShouldBeTrue();
        inFront.ShouldNotContain(process.Id);
        inFront.Remove(frontBefore);
        Assert.SkipWhen(inFront.Count > 0, $"another app (pid {string.Join(", ", inFront)}) came to the front during the run");
    }

    // Null when no app is in front.
    private static async Task<int?> ReadFrontAppPid()
    {
        string front = await ReadCommandOutput("lsappinfo", "front");
        Match pid = Regex.Match(await ReadCommandOutput("lsappinfo", "info", "-only", "pid", front), @"\bpid\s*=\s*(\d+)");
        return pid.Success ? int.Parse(pid.Groups[1].Value, CultureInfo.InvariantCulture) : null;
    }

    private static async Task<bool> IsThisProcessOrAnAncestor(int? pid)
    {
        int current = Environment.ProcessId;
        while (current > 1 && current != pid)
        {
            string parent = await ReadCommandOutput("ps", "-o", "ppid=", "-p", current.ToString(CultureInfo.InvariantCulture));
            current = int.Parse(parent, CultureInfo.InvariantCulture);
        }
        return current == pid;
    }

    private static async Task<string> ReadCommandOutput(string command, params string[] arguments)
    {
        using Process process = Process.Start(new ProcessStartInfo(command, arguments) { RedirectStandardOutput = true })!;
        return (await process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken)).Trim();
    }

    [Fact]
    public async Task UnattendedRun_NotReadyByExitAfter_FailsWithoutAScreenshot()
    {
        Assert.SkipUnless(CanRunTheHead, SkipReason);
        using ScratchProject scratch = ScratchProject.Create();

        // No startup loads plugins, the canvas and a project in 0.2 s.
        HeadRun run = await RunHead(scratch.Project, "--exit-after", "0.2", "--screenshot", scratch.Screenshot, "--user-data", scratch.UserData);

        run.ExitCode.ShouldNotBe(0, "a run that captured nothing must not look like a success");
        run.Errors.ShouldContain("was not ready within --exit-after");
        File.Exists(scratch.Screenshot).ShouldBeFalse("a screenshot taken before the project loaded is the bug (#5170)");
    }

    [Fact]
    public async Task UnattendedRun_ZoomToFit_FramesContentFarFromTheOrigin()
    {
        Assert.SkipUnless(CanRunTheHead, SkipReason);
        using ScratchProject scratch = ScratchProject.Create();
        // A 200x100 rectangle at (2400, 1600): far outside the default top-left view (#5142).
        scratch.AddScreen("FarScreen", "RectangleInstance", "Rectangle", x: 2400, y: 1600, width: 200, height: 100);

        HeadRun run = await RunHead(scratch.Project, "--exit-after", "90", "--select", "FarScreen", "--zoom-to-fit",
            "--screenshot", scratch.Screenshot, "--user-data", scratch.UserData);

        run.ExitCode.ShouldBe(0, run.Errors);
        Match fit = Regex.Match(run.Output,
            @"Zoom to fit: FarScreen .* zoom (?<zoom>\d+)%, camera \((?<x>-?[\d.]+), (?<y>-?[\d.]+)\), view (?<w>\d+)x(?<h>\d+) px");
        fit.Success.ShouldBeTrue("the head reports the camera it applied: " + run.Output);
        float zoom = int.Parse(fit.Groups["zoom"].Value, CultureInfo.InvariantCulture) / 100f;
        float cameraX = float.Parse(fit.Groups["x"].Value, CultureInfo.InvariantCulture);
        float cameraY = float.Parse(fit.Groups["y"].Value, CultureInfo.InvariantCulture);
        float viewRight = cameraX + int.Parse(fit.Groups["w"].Value, CultureInfo.InvariantCulture) / zoom;
        float viewBottom = cameraY + int.Parse(fit.Groups["h"].Value, CultureInfo.InvariantCulture) / zoom;
        cameraX.ShouldBeLessThan(2400);
        cameraY.ShouldBeLessThan(1600);
        viewRight.ShouldBeGreaterThan(2600);
        viewBottom.ShouldBeGreaterThan(1700);
        File.Exists(scratch.Screenshot).ShouldBeTrue();
    }

    // The canvas is created after the startup project loads, so an element selected during the
    // load (here by opening the screen's file) is selected before the canvas exists. The canvas
    // must build it once it is ready: zoom to fit reports only an element the canvas has built.
    [Fact]
    public async Task UnattendedRun_ElementSelectedBeforeTheCanvasExists_IsBuiltOnTheCanvas()
    {
        Assert.SkipUnless(CanRunTheHead, SkipReason);
        using ScratchProject scratch = ScratchProject.Create();
        scratch.AddScreen("EarlyScreen", "RectangleInstance", "Rectangle", x: 40, y: 30, width: 200, height: 100);
        string screenFile = Path.Combine(Path.GetDirectoryName(scratch.Project)!, "Screens", "EarlyScreen.gusx");

        HeadRun run = await RunHead(screenFile, "--exit-after", "90", "--zoom-to-fit",
            "--screenshot", scratch.Screenshot, "--user-data", scratch.UserData);

        run.ExitCode.ShouldBe(0, run.Errors);
        run.Output.ShouldContain("Zoom to fit: EarlyScreen ", customMessage: "the canvas never built the element selected during the load: " + run.Output);
        // The canvas loads its own content (the default font) after the project has set the
        // relative directory to the project's folder.
        run.Errors.ShouldNotContain("[Gum output] ERROR:");
    }

    [Fact]
    public async Task RebuildFontsWithoutAProject_ReportsUsageAndFails()
    {
        Assert.SkipUnless(CanRunTheHead, SkipReason);
        using ScratchProject scratch = ScratchProject.Create();

        HeadRun run = await RunHead("--user-data", scratch.UserData, "--rebuildfonts");

        run.ExitCode.ShouldBe(1, run.Errors);
        run.Errors.ShouldContain("--rebuildfonts requires a project file");
        run.Errors.ShouldNotContain("Startup failed");
    }

    // The tool's device caps texture size; a sprite whose image is within the 8192 px cap must load (#6838).
    [Theory]
    [InlineData(5000)]
    [InlineData(8192)]
    public async Task UnattendedRun_SpriteWithATextureUpTo8192Pixels_LoadsWithoutAnError(int textureWidth)
    {
        Assert.SkipUnless(CanRunTheHead, SkipReason);
        using ScratchProject scratch = ScratchProject.Create();
        scratch.AddSpriteScreen("BigTextureScreen", "SpriteInstance", "BigTexture.png", textureWidth, 8);

        HeadRun run = await RunHead(scratch.Project, "--exit-after", "90", "--select", "BigTextureScreen#SpriteInstance",
            "--screenshot", scratch.Screenshot, "--user-data", scratch.UserData);

        run.ExitCode.ShouldBe(0, run.Diagnosis);
        run.Errors.ShouldNotContain("Error setting SourceFile");
    }

    // Above the cap the sprite cannot load, and the error names the file and the limit instead of failing silently (#6838).
    [Fact]
    public async Task UnattendedRun_SpriteWithATextureOver8192Pixels_ReportsTheLimit()
    {
        Assert.SkipUnless(CanRunTheHead, SkipReason);
        using ScratchProject scratch = ScratchProject.Create();
        scratch.AddSpriteScreen("BigTextureScreen", "SpriteInstance", "BigTexture.png", 8193, 8);

        HeadRun run = await RunHead(scratch.Project, "--exit-after", "90", "--select", "BigTextureScreen#SpriteInstance",
            "--screenshot", scratch.Screenshot, "--user-data", scratch.UserData);

        run.ExitCode.ShouldBe(0, run.Diagnosis);
        run.Errors.ShouldContain("BigTexture.png");
        run.Errors.ShouldContain("maximum Texture2D size of 8192");
    }

    // Taskbar tools that close windows (7+ Taskbar Tweaker's middle-click Close) post SC_CLOSE only
    // when Close is enabled in the window's system menu. Avalonia releases before
    // AvaloniaUI/Avalonia#21630 greyed it for a window that draws into its title bar, again on every
    // maximize and restore (#7499).
    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public async Task MainWindow_SystemMenuClose_StaysEnabledAndClosesTheWindow()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "the system menu is Windows-only");
        Assert.SkipUnless(CanRunTheHead, SkipReason);
        using ScratchProject scratch = ScratchProject.Create();

        // No --exit-after: an unattended run exits as soon as the project has loaded.
        using Process process = Process.Start(HeadStartInfo(scratch.Project, "--user-data", scratch.UserData))!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        try
        {
            IntPtr window = await WaitForEnabledMainWindow(process);
            SystemMenu.IsCloseEnabled(window).ShouldBeTrue("Close should be enabled once the window opens");

            SystemMenu.ShowWindow(window, SystemMenu.SW_MAXIMIZE);
            SystemMenu.IsCloseEnabled(window).ShouldBeTrue("Close should stay enabled after a maximize");

            SystemMenu.ShowWindow(window, SystemMenu.SW_RESTORE);
            SystemMenu.IsCloseEnabled(window).ShouldBeTrue("Close should stay enabled after a restore");

            SystemMenu.PostMessage(window, SystemMenu.WM_SYSCOMMAND, SystemMenu.SC_CLOSE, IntPtr.Zero);
            using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await process.WaitForExitAsync(timeout.Token);
            process.ExitCode.ShouldBe(0, await errors);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
            await output;
        }
    }

    // The generic host catches the signal and cancels its default exit, so the head has to close itself.
    // --capture-delay keeps the background run alive until the signal arrives.
    [Fact]
    public async Task Run_Terminated_Exits()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has no SIGTERM");
        Assert.SkipUnless(CanRunTheHead, SkipReason);
        using ScratchProject scratch = ScratchProject.Create();
        string logPath = Path.Combine(Path.GetTempPath(), "GumHeadLog_" + Guid.NewGuid().ToString("N") + ".log");
        ProcessStartInfo startInfo = HeadStartInfo(scratch.Project, "--exit-after", "120", "--capture-delay", "100", "--user-data", scratch.UserData);
        startInfo.Environment["GUM_TOOL_LOG"] = logPath;
        using Process process = Process.Start(startInfo)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync(TestContext.Current.CancellationToken);
        Task<string> errors = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        try
        {
            Stopwatch startup = Stopwatch.StartNew();
            while (CountLogLines(logPath, "device.ready") == 0)
            {
                process.HasExited.ShouldBeFalse("the head exited before its canvas was ready");
                startup.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(90), ReadLogTail(logPath));
                await Task.Delay(250, TestContext.Current.CancellationToken);
            }

            using Process kill = Process.Start("kill", new[] { "-TERM", process.Id.ToString(CultureInfo.InvariantCulture) });

            using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await process.WaitForExitAsync(timeout.Token);
            process.ExitCode.ShouldBe(1, await errors);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
            await output;
            File.Delete(logPath);
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static async Task<IntPtr> WaitForEnabledMainWindow(Process process)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        while (stopwatch.Elapsed < TimeSpan.FromSeconds(90))
        {
            process.Refresh();
            if (process.HasExited)
            {
                throw new InvalidOperationException($"The head exited with code {process.ExitCode} before its window opened.");
            }
            if (process.MainWindowHandle != IntPtr.Zero && SystemMenu.IsWindowEnabled(process.MainWindowHandle))
            {
                return process.MainWindowHandle;
            }
            await Task.Delay(250);
        }
        throw new TimeoutException("The head's main window did not open within 90 seconds.");
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static class SystemMenu
    {
        public const int SW_MAXIMIZE = 3;
        public const int SW_RESTORE = 9;
        public const uint WM_SYSCOMMAND = 0x0112;
        public static readonly IntPtr SC_CLOSE = 0xF060;
        private const uint MF_BYCOMMAND = 0x0;
        private const uint MF_GRAYED = 0x1;
        private const uint MF_DISABLED = 0x2;

        public static bool IsCloseEnabled(IntPtr window) =>
            (GetMenuState(GetSystemMenu(window, false), (uint)SC_CLOSE, MF_BYCOMMAND) & (MF_GRAYED | MF_DISABLED)) == 0;

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr window, int command);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        public static extern bool IsWindowEnabled(IntPtr window);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetSystemMenu(IntPtr window, bool revert);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern uint GetMenuState(IntPtr menu, uint id, uint flags);
    }

    private static ProcessStartInfo HeadStartInfo(params string[] arguments)
    {
        string configuration = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)).Parent!.Name;
        // The apphost, not "dotnet Gum.dll": no console window per run, and it is what agents launch.
        string head = Path.Combine(RepositoryRoot.Find(), "Tool", "Gum.Avalonia", "bin", configuration, "net10.0",
            OperatingSystem.IsWindows() ? "Gum.exe" : "Gum");
        File.Exists(head).ShouldBeTrue(head);

        ProcessStartInfo startInfo = new ProcessStartInfo(head)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }
        return startInfo;
    }

    private static string ReadLogTail(string logPath)
    {
        try
        {
            return string.Join('\n', File.ReadLines(logPath).TakeLast(25));
        }
        catch (IOException)
        {
            return "(no head log)";
        }
    }

    private static int CountLogLines(string logPath, string text)
    {
        try
        {
            return File.ReadLines(logPath).Count(line => line.Contains(text, StringComparison.Ordinal));
        }
        catch (IOException)
        {
            return 0;
        }
    }

    private static async Task<HeadRun> RunHead(params string[] arguments)
    {
        Stopwatch stopwatch = Stopwatch.StartNew();
        string logPath = Path.Combine(Path.GetTempPath(), "GumHeadLog_" + Guid.NewGuid().ToString("N") + ".log");
        ProcessStartInfo startInfo = HeadStartInfo(arguments);
        startInfo.Environment["GUM_TOOL_LOG"] = logPath;
        // Output-tab lines go to stderr too, so a run can assert on the errors the tool reported.
        startInfo.Environment[MainOutputViewModel.EchoEnvironmentVariable] = "1";
        using Process process = Process.Start(startInfo)!;
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> errors = process.StandardError.ReadToEndAsync();
        using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("The head did not exit within three minutes, although --exit-after should force an exit well before then.");
        }
        stopwatch.Stop();
        HeadRun result = new HeadRun(process.ExitCode, await output, await errors, stopwatch.Elapsed, ReadLogTail(logPath), CountLogLines(logPath, "device.ready"));
        try { File.Delete(logPath); } catch (IOException) { }
        return result;
    }

    /// <summary>A copy of the fixture project in its own temp folder, deleted on dispose.</summary>
    private sealed class ScratchProject : IDisposable
    {
        private readonly string _workingDirectory;
        private readonly string _projectDirectory;

        private ScratchProject(string workingDirectory, string projectDirectory, string project)
        {
            _workingDirectory = workingDirectory;
            _projectDirectory = projectDirectory;
            Project = project;
        }

        public string Project { get; }

        public string Screenshot => Path.Combine(_workingDirectory, "run.png");

        // The run's own settings folder: loading the project records it as the last project, which
        // must not land in the user's settings once this folder is deleted.
        public string UserData => Path.Combine(_workingDirectory, "UserData");

        public static ScratchProject Create()
        {
            string workingDirectory = Path.Combine(Path.GetTempPath(), "GumHeadRun_" + Guid.NewGuid().ToString("N"));
            // Two folders deep, as in the repository: the project's code root is "..\..\", which
            // for a shallow copy is the machine's temp folder's parent, and the orphan code scan on
            // load walks all of it (#5140).
            string projectDirectory = Path.Combine(workingDirectory, "Content", "GumProject");
            string source = Path.Combine(RepositoryRoot.Find(), "Tests", "CodeGen_Skia_ByReference", "Content", "GumProject");
            foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string target = Path.Combine(projectDirectory, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
            // Crash reporting answered "don't send": a run without --exit-after would otherwise open
            // the consent prompt, and no test run should send a report.
            string userData = Path.Combine(workingDirectory, "UserData");
            Directory.CreateDirectory(userData);
            File.WriteAllText(Path.Combine(userData, "appsettings.json"), "{ \"CrashReportingSettings\": { \"SendCrashReports\": false } }");
            return new ScratchProject(workingDirectory, projectDirectory, Directory.GetFiles(projectDirectory, "*.gumx").Single());
        }

        /// <summary>Adds a screen holding one instance at the given position and size.</summary>
        public void AddScreen(string screenName, string instanceName, string baseType, float x, float y, float width, float height)
        {
            string Variable(string name, float value) =>
                $"""
                    <Variable>
                      <Type>float</Type>
                      <Name>{instanceName}.{name}</Name>
                      <Value xsi:type="xsd:float">{value.ToString(CultureInfo.InvariantCulture)}</Value>
                      <SetsValue>true</SetsValue>
                    </Variable>
                """;

            File.WriteAllText(Path.Combine(_projectDirectory, "Screens", screenName + ".gusx"),
                $"""
                <?xml version="1.0" encoding="utf-8"?>
                <ScreenSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
                  <Name>{screenName}</Name>
                  <State>
                    <Name>Default</Name>
                {Variable("X", x)}
                {Variable("Y", y)}
                {Variable("Width", width)}
                {Variable("Height", height)}
                  </State>
                  <Instance>
                    <Name>{instanceName}</Name>
                    <BaseType>{baseType}</BaseType>
                    <DefinedByBase>false</DefinedByBase>
                  </Instance>
                </ScreenSave>
                """);

            AddScreenReference(screenName);
        }

        /// <summary>Adds a screen holding one Sprite that shows a flat-color PNG of the given size, written beside the project.</summary>
        public void AddSpriteScreen(string screenName, string instanceName, string textureFileName, int textureWidth, int textureHeight)
        {
            WriteFlatPng(Path.Combine(_projectDirectory, textureFileName), textureWidth, textureHeight);

            File.WriteAllText(Path.Combine(_projectDirectory, "Screens", screenName + ".gusx"),
                $"""
                <?xml version="1.0" encoding="utf-8"?>
                <ScreenSave xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
                  <Name>{screenName}</Name>
                  <State>
                    <Name>Default</Name>
                    <Variable>
                      <IsFile>true</IsFile>
                      <Type>string</Type>
                      <Name>{instanceName}.SourceFile</Name>
                      <Value xsi:type="xsd:string">{textureFileName}</Value>
                      <SetsValue>true</SetsValue>
                    </Variable>
                  </State>
                  <Instance>
                    <Name>{instanceName}</Name>
                    <BaseType>Sprite</BaseType>
                    <DefinedByBase>false</DefinedByBase>
                  </Instance>
                </ScreenSave>
                """);

            AddScreenReference(screenName);
        }

        private void AddScreenReference(string screenName)
        {
            string gumx = File.ReadAllText(Project);
            File.WriteAllText(Project, gumx.Replace("<ScreenReference Name=\"TestScreen\" />",
                $"<ScreenReference Name=\"TestScreen\" />\n  <ScreenReference Name=\"{screenName}\" />"));
        }

        // An 8-bit RGB PNG of one color; it compresses to almost nothing, so any size is cheap to write.
        private static void WriteFlatPng(string path, int width, int height)
        {
            static void WriteChunk(Stream stream, string type, byte[] data)
            {
                byte[] typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
                byte[] length = new byte[4];
                System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
                stream.Write(length);
                stream.Write(typeBytes);
                stream.Write(data);
                uint crc = 0xFFFFFFFF;
                foreach (byte value in typeBytes.Concat(data))
                {
                    crc ^= value;
                    for (int bit = 0; bit < 8; bit++)
                    {
                        crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
                    }
                }
                byte[] crcBytes = new byte[4];
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crcBytes, ~crc);
                stream.Write(crcBytes);
            }

            byte[] header = new byte[13];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(0, 4), width);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4, 4), height);
            header[8] = 8;
            header[9] = 2;

            using MemoryStream compressed = new MemoryStream();
            using (System.IO.Compression.ZLibStream zlib = new System.IO.Compression.ZLibStream(compressed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            {
                byte[] row = new byte[1 + width * 3];
                for (int x = 0; x < width; x++)
                {
                    row[1 + x * 3] = 200;
                }
                for (int y = 0; y < height; y++)
                {
                    zlib.Write(row);
                }
            }

            using FileStream file = File.Create(path);
            file.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
            WriteChunk(file, "IHDR", header);
            WriteChunk(file, "IDAT", compressed.ToArray());
            WriteChunk(file, "IEND", Array.Empty<byte>());
        }

        public void Dispose()
        {
            try { Directory.Delete(_workingDirectory, recursive: true); } catch { }
        }
    }
}
