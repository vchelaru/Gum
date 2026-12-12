using System.Collections.Concurrent;
using System.Globalization;
using Gum.Wireframe;

namespace Gum.Automation;

/// <summary>
/// Plays an NDJSON script against a running app from inside its own loop: the script runs on a
/// worker thread and the game thread hands it one frame at a time, so the app renders and pumps
/// window messages normally while every Gum input comes from the script.
/// </summary>
/// <remarks>
/// Wiring (debug/automation builds only):
/// <code>
/// // at startup:         _automation = GumAutomationHost.FromArgs(Environment.GetCommandLineArgs(), this); // MonoGame/KNI
/// //                     _automation = GumAutomationHost.FromArgs(Environment.GetCommandLineArgs());       // raylib, before InitWindow
/// // top of Update:      _automation?.BeforeUpdate();
/// </code>
/// Launch with <c>--gum-automation script.ndjson</c>, or <c>--gum-automation-serve 5123</c> to take
/// script lines one per HTTP POST on 127.0.0.1 instead (see <see cref="ServeFlag"/>); add <c>--gum-automation-hide</c> to keep the
/// window off-screen without focus. The report is written to stdout and, with
/// <c>--gum-automation-report path</c>, to a file; the process exit code is 0 when every line passed.
/// An exception the game throws during a script frame fails the current line and the report is
/// written before the process ends.
/// The game thread is blocked while a script line runs, so lines may read Gum state safely.
/// <c>FromArgs</c> and the screenshot and hide code are in the runtime's adapter file
/// (GumAutomation.Xna.cs or GumAutomation.Raylib.cs); everything here is the same on every runtime.
/// </remarks>
public sealed partial class GumAutomationHost
{
    /// <summary>Followed by the path of the NDJSON script to play.</summary>
    public const string ScriptFlag = "--gum-automation";

    /// <summary>Parks the window off-screen and returns focus to the user (Windows).</summary>
    public const string HideFlag = "--gum-automation-hide";

    /// <summary>Followed by a path the report is also written to.</summary>
    public const string ReportFlag = "--gum-automation-report";

    /// <summary>
    /// Used instead of <see cref="ScriptFlag"/>, followed by a port (0 picks a free one): serves on
    /// http://127.0.0.1:port/, where each POST body is one script line and the response is its result
    /// as JSON. A failing line does not end the session; <c>{"cmd":"quit"}</c> does, with exit code 0.
    /// </summary>
    public const string ServeFlag = "--gum-automation-serve";

    private readonly string? _script;
    private readonly AutomationLineServer? _server;
    private readonly object? _game;
    private readonly AutomationWindowParker? _parker;
    private readonly Action<GumScriptResult> _onFinished;
    private readonly BlockingCollection<Func<bool>> _work = new();
    private readonly SemaphoreSlim _frameDone = new(0);
    private bool _frameInFlight;
    private Thread? _worker;
    private GumScriptResult? _scriptResult;
    private string? _crash;

    /// <summary>Creates a host. Prefer <c>FromArgs</c> for a real game.</summary>
    /// <param name="script">The NDJSON script text.</param>
    /// <param name="roots">The Gum roots searched by name, topmost first.</param>
    /// <param name="game">The game kept active while unfocused (MonoGame/KNI), or null.</param>
    /// <param name="parker">Parks the window each frame, or null to leave it alone.</param>
    /// <param name="onFinished">Runs on the game thread once the script ends.</param>
    public GumAutomationHost(string script, Func<IEnumerable<GraphicalUiElement?>> roots, object? game,
        AutomationWindowParker? parker, Action<GumScriptResult> onFinished)
    {
        _script = script;
        _game = game;
        _parker = parker;
        _onFinished = onFinished;
        Driver = new GumDriver(RequestFrame, roots);
    }

    private GumAutomationHost(AutomationLineServer server, Func<IEnumerable<GraphicalUiElement?>> roots, object? game,
        AutomationWindowParker? parker, Action<GumScriptResult> onFinished)
        : this(script: "", roots, game, parker, onFinished)
    {
        _script = null;
        _server = server;
    }

    /// <summary>
    /// Creates a host that takes script lines over HTTP (see <see cref="ServeFlag"/>) instead of from a
    /// script. It listens from this call on; lines run once the game loop calls <see cref="BeforeUpdate"/>.
    /// Prefer <c>FromArgs</c> for a real game.
    /// </summary>
    /// <param name="port">The port on 127.0.0.1; 0 picks a free one (read it from <see cref="ServeEndpoint"/>).</param>
    /// <param name="roots">The Gum roots searched by name, topmost first.</param>
    /// <param name="game">The game kept active while unfocused (MonoGame/KNI), or null.</param>
    /// <param name="parker">Parks the window each frame, or null to leave it alone.</param>
    /// <param name="onFinished">Runs on the game thread once a quit line (or a game crash) ends the session.</param>
    public static GumAutomationHost Serve(int port, Func<IEnumerable<GraphicalUiElement?>> roots, object? game,
        AutomationWindowParker? parker, Action<GumScriptResult> onFinished) =>
        new GumAutomationHost(new AutomationLineServer(port), roots, game, parker, onFinished);

    /// <summary>Where a serving host listens (always 127.0.0.1), or null for a script host.</summary>
    public System.Net.IPEndPoint? ServeEndpoint => _server?.Endpoint;

    /// <summary>Whether <paramref name="args"/> ask for a script run or a served session.</summary>
    internal static bool IsAutomationRun(string[] args) => args.Contains(ScriptFlag) || args.Contains(ServeFlag);

    /// <summary>
    /// The host a runtime's <c>FromArgs</c> returns: reads the flags, parks the window when asked,
    /// searches <see cref="GumService.Default"/>'s roots then <paramref name="extraRoots"/>, writes the
    /// report, sets the exit code and calls <paramref name="exit"/> once the script ends.
    /// </summary>
    /// <param name="args">The process arguments.</param>
    /// <param name="game">The game kept active while unfocused, or null.</param>
    /// <param name="extraRoots">Elements searched after GumService's roots, enumerated on each search.</param>
    /// <param name="hideBeforeShow">Keeps the window off-screen from its first frame; runs only when the window is parked (<see cref="HideFlag"/> on Windows).</param>
    /// <param name="saveFrame">Writes the current Gum frame to a PNG path; runs on the game thread.</param>
    /// <param name="exit">Ends the app; the exit code is already set.</param>
    private static GumAutomationHost? FromArgs(string[] args, object? game, IEnumerable<GraphicalUiElement>? extraRoots,
        Action hideBeforeShow, Action<string> saveFrame, Action exit)
    {
        string? scriptPath = ValueAfter(args, ScriptFlag);
        string? servePort = ValueAfter(args, ServeFlag);
        if (scriptPath == null && servePort == null)
        {
            return null;
        }
        string? reportPath = ValueAfter(args, ReportFlag);
        AutomationWindowParker? parker = args.Contains(HideFlag) ? AutomationWindowParker.CreateForCurrentPlatform() : null;
        IntPtr foregroundAtStart = AutomationWindowParker.ForegroundWindow();
        if (parker != null)
        {
            hideBeforeShow();
        }

        Func<IEnumerable<GraphicalUiElement?>> roots = () => GumDriver.RootsOf(GumService.Default).Concat(extraRoots ?? Enumerable.Empty<GraphicalUiElement>());
        Action<GumScriptResult> onFinished = result =>
            {
                string report = result.ToString() + (result.Passed ? "AUTOMATION PASSED" : "AUTOMATION FAILED");
                if (parker != null)
                {
                    // Read in-process: the hidden run must leave the user's foreground window alone.
                    bool unchanged = AutomationWindowParker.ForegroundWindow() == foregroundAtStart;
                    report += Environment.NewLine + (unchanged ? "FOREGROUND UNCHANGED" : "FOREGROUND CHANGED");
                }
                Console.WriteLine(report);
                if (reportPath != null)
                {
                    File.WriteAllText(reportPath, report);
                }
                Environment.ExitCode = result.Passed ? 0 : 1;
                exit();
            };
        GumAutomationHost host;
        if (scriptPath != null)
        {
            host = new GumAutomationHost(File.ReadAllText(scriptPath), roots, game, parker, onFinished);
        }
        else
        {
            int port = int.TryParse(servePort, NumberStyles.None, CultureInfo.InvariantCulture, out int parsed) && parsed <= 65535
                ? parsed
                : throw new GumAutomationException($"{ServeFlag} needs a port from 0 to 65535, not '{servePort}'.");
            host = Serve(port, roots, game, parker, onFinished);
            Console.WriteLine($"GUM AUTOMATION SERVING http://127.0.0.1:{host.ServeEndpoint!.Port}/");
        }
        // The game's Update and Draw run outside the host, so an exception there reaches it only here,
        // just before the process ends.
        AppDomain.CurrentDomain.UnhandledException += host.OnUnhandledException;
        host.Driver.ScreenshotWriter = path => host.RunOnGameThread(() =>
        {
            CreateFolderOf(path);
            saveFrame(path);
        });
        return host;
    }

    /// <summary>The driver the script runs through.</summary>
    public GumDriver Driver { get; }

    /// <summary>The script's result once it has finished, otherwise null.</summary>
    public GumScriptResult? Result { get; private set; }

    /// <summary>Whether the script has finished.</summary>
    public bool IsFinished => Result != null;

    /// <summary>
    /// Call at the top of the game's Update, on the game thread. Returns once the script wants this
    /// frame to run (or has finished); until then the game thread runs the script's game-thread work.
    /// </summary>
    public void BeforeUpdate()
    {
        _parker?.Tick();
        if (_parker != null)
        {
            AutomationWindowParker.ForceActive(_game);
        }
        if (IsFinished)
        {
            return;
        }

        if (_worker == null)
        {
            Driver.Install();
            _worker = new Thread(RunScript) { IsBackground = true, Name = "Gum automation script" };
            _worker.Start();
        }
        else if (_frameInFlight)
        {
            _frameInFlight = false;
            _frameDone.Release();
        }

        // Each item returns true when the game thread should go on and run a frame.
        while (!_work.Take()())
        {
        }
    }

    private void RunScript()
    {
        GumScriptResult result = _server != null ? ServeLines(_server) : GumScriptRunner.Run(Driver, _script!);
        _scriptResult = result;
        _work.Add(() =>
        {
            Result = result;
            _onFinished(result);
            return true;
        });
    }

    /// <summary>Runs each POSTed line until a quit or a game crash; the result holds only that last line.</summary>
    private GumScriptResult ServeLines(AutomationLineServer server)
    {
        int lineNumber = 0;
        LineResult? last = null;
        server.Serve(body =>
        {
            lineNumber++;
            last = GumScriptRunner.RunLine(Driver, body, lineNumber)
                ?? new LineResult(lineNumber, body.Trim(), "The request body is blank or a comment, not a script line.");
            return (AutomationLineServer.ToJson(last), last.IsQuit || _crash != null);
        });
        return new GumScriptResult(new[] { last! });
    }

    private void RequestFrame()
    {
        _work.Add(() =>
        {
            _frameInFlight = true;
            return true;
        });
        _frameDone.Wait();
        if (_crash != null)
        {
            throw new GumAutomationException(_crash);
        }
    }

    /// <summary>
    /// <see cref="AppDomain.UnhandledException"/> handler: an exception thrown on the game thread during
    /// a frame the script asked for becomes the current line's failure, and the script finishes on this
    /// thread. Does nothing when no script frame is running.
    /// </summary>
    internal void OnUnhandledException(object? sender, UnhandledExceptionEventArgs e)
    {
        if (IsFinished || !_frameInFlight || _worker == null || e.ExceptionObject is not Exception exception)
        {
            return;
        }
        _frameInFlight = false;
        _crash = $"The game threw during frame {Driver.FrameCount + 1}: {exception.GetType().Name}: {exception.Message}"
            + Environment.NewLine + exception.StackTrace;
        _frameDone.Release();
        if (!_worker.Join(TimeSpan.FromSeconds(10)))
        {
            throw new GumAutomationException("The script thread did not finish within 10 seconds of the game's exception.");
        }
        Result = _scriptResult;
        _onFinished(Result!);
    }

    /// <summary>Runs <paramref name="action"/> on the game thread between frames and waits for it.</summary>
    public void RunOnGameThread(Action action)
    {
        Exception? error = null;
        using SemaphoreSlim done = new(0);
        _work.Add(() =>
        {
            try { action(); }
            catch (Exception exception) { error = exception; }
            done.Release();
            return false;
        });
        done.Wait();
        if (error != null)
        {
            throw new GumAutomationException($"{error.GetType().Name}: {error.Message}");
        }
    }

    private static void CreateFolderOf(string path)
    {
        string? folder = Path.GetDirectoryName(Path.GetFullPath(path));
        if (folder != null)
        {
            Directory.CreateDirectory(folder);
        }
    }

    private static string? ValueAfter(string[] args, string flag)
    {
        int index = Array.IndexOf(args, flag);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
