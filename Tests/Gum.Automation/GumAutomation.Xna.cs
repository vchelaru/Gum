// Gum automation's MonoGame / KNI / FNA adapter: everything the shared files need from an XNA-like
// runtime. KNI Skia uses GumAutomation.SkiaHost.cs with GumAutomation.KniSkia.cs; raylib uses GumAutomation.Raylib.cs.
using Gum.Input;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using Keyboard = Gum.Input.Keyboard;
using Keys = Microsoft.Xna.Framework.Input.Keys;
using KeyboardState = Microsoft.Xna.Framework.Input.KeyboardState;
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
using System.Diagnostics;
using System.Reflection;

namespace Gum.Automation;

public sealed partial class GumAutomationHost
{
    /// <summary>
    /// A host for <paramref name="game"/> when <paramref name="args"/> contain <see cref="ScriptFlag"/>,
    /// otherwise null. Uses <see cref="GumService.Default"/>'s roots and a screenshot writer that renders
    /// Gum into a render target.
    /// </summary>
    /// <param name="args">The process arguments.</param>
    /// <param name="game">The game the script drives.</param>
    /// <param name="extraRoots">
    /// Elements searched by name after GumService's roots, for visuals added with
    /// <c>AddToManagers</c> instead of <c>AddToRoot</c>. Enumerated on each search, so a list filled later works.
    /// </param>
    public static GumAutomationHost? FromArgs(string[] args, Game game, IEnumerable<GraphicalUiElement>? extraRoots = null) =>
        FromArgs(args, game, extraRoots,
            hideBeforeShow: () => HideBeforeFirstShow(game),
            saveFrame: path => SaveGumFrame(game.GraphicsDevice, path),
            exit: game.Exit);

    /// <summary>
    /// Keeps the window off-screen and unfocused from its first frame. MonoGame DesktopGL creates the
    /// SDL window hidden, sizes and centers it when the device is created, and shows it when the loop
    /// starts. SDL's <c>SDL_WINDOW_NO_ACTIVATION_WHEN_SHOWN</c> hint (read from the environment when
    /// the window is shown) stops that show from taking focus, and moving the window once the device
    /// exists puts it off-screen before it is shown.
    /// </summary>
    private static void HideBeforeFirstShow(Game game)
    {
        Environment.SetEnvironmentVariable("SDL_WINDOW_NO_ACTIVATION_WHEN_SHOWN", "1");
        Action moveOffScreen = () => game.Window.Position = new Point(-32000, -32000);
        moveOffScreen();
        if (game.Services.GetService(typeof(IGraphicsDeviceService)) is IGraphicsDeviceService graphics)
        {
            graphics.DeviceCreated += (_, _) => moveOffScreen();
            graphics.DeviceReset += (_, _) => moveOffScreen();
        }
    }


    /// <summary>
    /// With <see cref="ScriptFlag"/> or <see cref="ServeFlag"/>, <see cref="Run"/> runs frames back to back, each one Update at
    /// a fixed 1/60 s, instead of waiting for real time. The window is never shown (MonoGame only shows
    /// it inside <c>Game.Run</c>), so <see cref="HideFlag"/> is not needed. MonoGame only.
    /// </summary>
    public const string StepFlag = "--gum-automation-step";

    /// <summary>
    /// Call instead of <c>game.Run()</c>. Steps frames until the game exits when <paramref name="args"/>
    /// contain <see cref="StepFlag"/> and <see cref="ScriptFlag"/> or <see cref="ServeFlag"/>, otherwise calls <c>game.Run()</c>.
    /// </summary>
    /// <exception cref="GumAutomationException">Stepping was asked for and this MonoGame lacks a field the stepper writes.</exception>
    public static void Run(Game game, string[] args)
    {
        if (!IsAutomationRun(args) || !args.Contains(StepFlag))
        {
            game.Run();
            return;
        }
        MonoGameFrameStepper stepper = new MonoGameFrameStepper(game);
        if (game.Services.GetService(typeof(IGraphicsDeviceManager)) is GraphicsDeviceManager graphics)
        {
            // Read when the device is created on the first step; with it on, each Present waits for the display.
            graphics.SynchronizeWithVerticalRetrace = false;
        }
        bool exiting = false;
        game.Exiting += (_, _) => exiting = true;
        while (!exiting)
        {
            stepper.Step();
        }
    }

    private static void SaveGumFrame(GraphicsDevice device, string path)
    {
        PresentationParameters parameters = device.PresentationParameters;
        using RenderTarget2D target = new RenderTarget2D(device, parameters.BackBufferWidth, parameters.BackBufferHeight);
        device.SetRenderTarget(target);
        device.Clear(Color.Black);
        GumService.Default.Draw();
        device.SetRenderTarget(null);
        using FileStream stream = File.Create(path);
        target.SaveAsPng(stream, target.Width, target.Height);
    }
}

public sealed partial class GumDriver
{
    private static partial void UpdateService(GumService service, TimeSpan total, TimeSpan step) =>
        service.Update(new GameTime(total, step));

    private static partial (int Left, int Top) ViewportOffset(Renderer renderer)
    {
        Rectangle? viewport = renderer.GraphicsDevice?.Viewport.Bounds;
        return (viewport?.Left ?? 0, viewport?.Top ?? 0);
    }
}

public sealed partial class ScriptedCursor : Cursor
{
    /// <summary>Creates a cursor with no window and every button up at (0, 0).</summary>
    public ScriptedCursor() : base((GameWindow?)null) { }

    /// <inheritdoc/>
    protected override MouseState GetMouseState() => new MouseState(_x, _y, _wheel,
        PrimaryHeld ? ButtonState.Pressed : ButtonState.Released,
        MiddleHeld ? ButtonState.Pressed : ButtonState.Released,
        SecondaryHeld ? ButtonState.Pressed : ButtonState.Released,
        ButtonState.Released, ButtonState.Released);

    /// <inheritdoc/>
    protected override TouchCollection GetTouchCollection() => new TouchCollection();
}

// Held keys reach Gum as an XNA KeyboardState (GumKeys and XNA Keys share values); typed text through
// GetTypedText.
public sealed partial class ScriptedKeyboard : Keyboard
{
    /// <summary>Creates a keyboard with no keys held and no window.</summary>
    public ScriptedKeyboard() : base(null)
    {
        KeyboardStateProcessor = new ScriptedKeyboardState(this);
    }

    /// <inheritdoc/>
    protected override string GetTypedText() => TakePendingText();

    private sealed class ScriptedKeyboardState : KeyboardStateProcessor
    {
        private readonly ScriptedKeyboard _owner;

        public ScriptedKeyboardState(ScriptedKeyboard owner) => _owner = owner;

        protected override KeyboardState GetKeyboardState() =>
            new KeyboardState(_owner._held.Select(key => (Keys)(int)key).ToArray());
    }
}

/// <summary>
/// Runs a MonoGame <see cref="Game"/> one frame per <see cref="Step"/>, each one Update at exactly
/// <see cref="Game.TargetElapsedTime"/>, with no waiting for real time. Writes MonoGame's private
/// timing fields before each <see cref="Game.RunOneFrame"/> so its fixed-step loop sees exactly one
/// step's worth of elapsed time. MonoGame only; another XNA-like runtime fails in the constructor.
/// </summary>
internal sealed class MonoGameFrameStepper
{
    private static readonly (string Name, Type Type)[] RequiredFields =
    {
        ("_accumulatedElapsedTime", typeof(TimeSpan)),
        ("_previousTicks", typeof(long)),
        ("_gameTimer", typeof(Stopwatch)),
    };

    /// <summary>The private <see cref="Game"/> fields the stepper writes.</summary>
    internal static IEnumerable<string> RequiredFieldNames => RequiredFields.Select(field => field.Name);

    private readonly Game _game;
    private readonly FieldInfo _accumulatedElapsedTime;
    private readonly FieldInfo _previousTicks;
    private readonly FieldInfo _gameTimer;
    private readonly Stopwatch _frozenTimer = new Stopwatch();

    /// <summary>Creates a stepper and switches <paramref name="game"/> to a fixed time step.</summary>
    /// <exception cref="GumAutomationException">This MonoGame lacks a field the stepper writes.</exception>
    public MonoGameFrameStepper(Game game)
    {
        FieldInfo[] fields = ValidateFields();
        _accumulatedElapsedTime = fields[0];
        _previousTicks = fields[1];
        _gameTimer = fields[2];
        _game = game;
        _game.IsFixedTimeStep = true;
    }

    /// <summary>The required fields, in <see cref="RequiredFieldNames"/> order; throws a <see cref="GumAutomationException"/> when one is missing.</summary>
    internal static FieldInfo[] ValidateFields() =>
        RequiredFields.Select(field => FieldOf(field.Name, field.Type)).ToArray();

    /// <summary>The private instance field <paramref name="name"/> of <see cref="Game"/>, or an exception naming it and the MonoGame version.</summary>
    internal static FieldInfo FieldOf(string name, Type type)
    {
        FieldInfo? field = typeof(Game).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null || field.FieldType != type)
        {
            throw new GumAutomationException(
                $"Stepped automation needs the private field Game.{name} ({type.Name}), which MonoGame " +
                $"{typeof(Game).Assembly.GetName().Version} does not have. Run without {GumAutomationHost.StepFlag}.");
        }
        return field;
    }

    /// <summary>Runs one frame: one Update at <see cref="Game.TargetElapsedTime"/>, then Draw.</summary>
    public void Step()
    {
        // RunOneFrame spends real time before Tick reads the timer (InactiveSleepTime when the window is
        // unfocused, plus whatever a busy machine adds), and each 1/60 s of it is a catch-up Update. So Tick
        // reads a stopped timer at zero instead, and the game gets its own timer back afterwards. Before the
        // first frame the timer is null and RunOneFrame starts one after initializing; skipping the inactive
        // sleep keeps that frame to one Update too.
        Stopwatch? timer = (Stopwatch?)_gameTimer.GetValue(_game);
        TimeSpan inactiveSleepTime = _game.InactiveSleepTime;
        if (timer != null)
        {
            _frozenTimer.Reset();
            _gameTimer.SetValue(_game, _frozenTimer);
        }
        _previousTicks.SetValue(_game, 0L);
        _accumulatedElapsedTime.SetValue(_game, _game.TargetElapsedTime);
        _game.InactiveSleepTime = TimeSpan.Zero;
        try
        {
            _game.RunOneFrame();
        }
        finally
        {
            _game.InactiveSleepTime = inactiveSleepTime;
            if (timer != null)
            {
                _gameTimer.SetValue(_game, timer);
            }
            // A frame run without the stepper then starts from now, not from the frozen timer's zero.
            Stopwatch? running = (Stopwatch?)_gameTimer.GetValue(_game);
            _previousTicks.SetValue(_game, running?.Elapsed.Ticks ?? 0L);
            _accumulatedElapsedTime.SetValue(_game, TimeSpan.Zero);
        }
    }
}
