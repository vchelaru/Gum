// Gum automation's MonoGame / KNI / FNA adapter: everything the shared files need from an XNA-like
// runtime. KNI Skia hosts compile it with KNISKIA defined. A raylib game uses GumAutomation.Raylib.cs instead.
using Gum.Input;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RenderingLibrary.Graphics;
using GumKeys = Gum.Forms.Input.Keys;
using Keyboard = Gum.Input.Keyboard;
using Keys = Microsoft.Xna.Framework.Input.Keys;
using KeyboardState = Microsoft.Xna.Framework.Input.KeyboardState;
#if KNISKIA
// KniSkiaGum's cursor reads Gum's engine-neutral mouse state; its keyboard takes typed text through
// PolledKeyboard.AppendTypedText.
using ButtonState = Gum.Input.ButtonState;
using MouseState = Gum.Input.MouseState;
#else
using Microsoft.Xna.Framework.Input;
using Microsoft.Xna.Framework.Input.Touch;
#endif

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
#if KNISKIA
        // KNI's GameWindow has no Position, but its desktop backend is SDL too: it creates the SDL
        // window hidden with the device, pulls an off-screen position back onto a display when the
        // device change ends (after DeviceCreated), and shows the window when the loop starts.
        // Window.Handle is the SDL window, so it is moved through SDL from a component's Initialize,
        // which runs after the device change and before the show.
        Action moveOffScreen = () => SdlMoveOffScreen(game.Window.Handle);
        game.Components.Add(new RunOnInitialize(game, moveOffScreen));
#else
        Point offScreen = new Point(-32000, -32000);
        Action moveOffScreen = () => game.Window.Position = offScreen;
#endif
        moveOffScreen();
        if (game.Services.GetService(typeof(IGraphicsDeviceService)) is IGraphicsDeviceService graphics)
        {
            graphics.DeviceCreated += (_, _) => moveOffScreen();
            graphics.DeviceReset += (_, _) => moveOffScreen();
        }
    }

#if KNISKIA
    private static void SdlMoveOffScreen(IntPtr sdlWindow)
    {
        if (sdlWindow == IntPtr.Zero)
        {
            return;
        }
        SdlSetWindowPosition? setPosition = LoadSdlSetWindowPosition();
        if (setPosition == null)
        {
            // The parker still moves the window on the first Update; only the pre-show move is lost.
            Console.Error.WriteLine("Gum automation: SDL_SetWindowPosition was not found, so the window " +
                "is parked from the first Update instead of before it is shown.");
            return;
        }
        setPosition(sdlWindow, -32000, -32000);
    }

    [System.Runtime.InteropServices.UnmanagedFunctionPointer(System.Runtime.InteropServices.CallingConvention.Cdecl)]
    private delegate void SdlSetWindowPosition(IntPtr window, int x, int y);

    private static SdlSetWindowPosition? _sdlSetWindowPosition;

    // KNI's SDL binding is internal, so the SDL2 library KNI loaded is resolved by its platform name.
    private static SdlSetWindowPosition? LoadSdlSetWindowPosition()
    {
        if (_sdlSetWindowPosition != null)
        {
            return _sdlSetWindowPosition;
        }
        string[] names = OperatingSystem.IsWindows() ? new[] { "SDL2.dll", "SDL2" }
            : OperatingSystem.IsMacOS() ? new[] { "libSDL2-2.0.0.dylib", "libSDL2.dylib", "SDL2" }
            : new[] { "libSDL2-2.0.so.0", "libSDL2.so", "SDL2" };
        foreach (string name in names)
        {
            if (System.Runtime.InteropServices.NativeLibrary.TryLoad(name, typeof(GumAutomationHost).Assembly, null, out IntPtr library)
                && System.Runtime.InteropServices.NativeLibrary.TryGetExport(library, "SDL_SetWindowPosition", out IntPtr export))
            {
                _sdlSetWindowPosition = System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer<SdlSetWindowPosition>(export);
                return _sdlSetWindowPosition;
            }
        }
        return null;
    }

    private sealed class RunOnInitialize : GameComponent
    {
        private readonly Action _action;

        public RunOnInitialize(Game game, Action action) : base(game) => _action = action;

        public override void Initialize()
        {
            _action();
            base.Initialize();
        }
    }
#endif

    private static void SaveGumFrame(GraphicsDevice device, string path)
    {
        PresentationParameters parameters = device.PresentationParameters;
#if KNISKIA
        // Gum draws into any SKCanvas, so the frame is rendered into an offscreen Skia surface. The
        // game's own canvas (or none, before the game's first Draw) is put back afterwards.
        global::RenderingLibrary.SystemManagers managers = global::RenderingLibrary.SystemManagers.Default;
        SkiaSharp.SKCanvas? previousCanvas = null;
        try
        {
            previousCanvas = managers.Canvas;
        }
        catch (InvalidOperationException)
        {
            // The getter throws until a canvas is assigned; the game has not drawn yet.
        }
        using SkiaSharp.SKSurface surface = SkiaSharp.SKSurface.Create(
            new SkiaSharp.SKImageInfo(parameters.BackBufferWidth, parameters.BackBufferHeight));
        surface.Canvas.Clear(SkiaSharp.SKColors.Black);
        try
        {
            managers.Canvas = surface.Canvas;
            managers.Draw();
        }
        finally
        {
            managers.Canvas = previousCanvas!;
        }
        using SkiaSharp.SKImage image = surface.Snapshot();
        using SkiaSharp.SKData png = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        using FileStream stream = File.Create(path);
        png.SaveTo(stream);
#else
        using RenderTarget2D target = new RenderTarget2D(device, parameters.BackBufferWidth, parameters.BackBufferHeight);
        device.SetRenderTarget(target);
        device.Clear(Color.Black);
        GumService.Default.Draw();
        device.SetRenderTarget(null);
        using FileStream stream = File.Create(path);
        target.SaveAsPng(stream, target.Width, target.Height);
#endif
    }
}

public sealed partial class GumDriver
{
    private static partial void UpdateService(GumService service, TimeSpan total, TimeSpan step) =>
        service.Update(new GameTime(total, step));

    private static partial (int Left, int Top) ViewportOffset(Renderer renderer)
    {
#if KNISKIA
        // Skia hosts draw into a canvas that fills the window, so there is no viewport inset.
        return (0, 0);
#else
        Rectangle? viewport = renderer.GraphicsDevice?.Viewport.Bounds;
        return (viewport?.Left ?? 0, viewport?.Top ?? 0);
#endif
    }
}

public sealed partial class ScriptedCursor : Cursor
{
    /// <summary>Creates a cursor with no window and every button up at (0, 0).</summary>
    public ScriptedCursor() : base((GameWindow?)null) { }

#if KNISKIA
    /// <inheritdoc/>
    protected override MouseState GetMouseState() => new MouseState
    {
        X = _x,
        Y = _y,
        ScrollWheelValue = _wheel,
        LeftButton = PrimaryHeld ? ButtonState.Pressed : ButtonState.Released,
        MiddleButton = MiddleHeld ? ButtonState.Pressed : ButtonState.Released,
        RightButton = SecondaryHeld ? ButtonState.Pressed : ButtonState.Released,
    };
#else
    /// <inheritdoc/>
    protected override MouseState GetMouseState() => new MouseState(_x, _y, _wheel,
        PrimaryHeld ? ButtonState.Pressed : ButtonState.Released,
        MiddleHeld ? ButtonState.Pressed : ButtonState.Released,
        SecondaryHeld ? ButtonState.Pressed : ButtonState.Released,
        ButtonState.Released, ButtonState.Released);

    /// <inheritdoc/>
    protected override TouchCollection GetTouchCollection() => new TouchCollection();
#endif
}

// Held keys reach Gum as an XNA KeyboardState (GumKeys and XNA Keys share values); typed text through
// GetTypedText, or on KNI Skia through AppendTypedText.
public sealed partial class ScriptedKeyboard : Keyboard
{
    /// <summary>Creates a keyboard with no keys held and no window.</summary>
    public ScriptedKeyboard() : base(null)
    {
        KeyboardStateProcessor = new ScriptedKeyboardState(this);
    }

#if KNISKIA
    partial void OnTextQueued() => AppendTypedText(TakePendingText());
#else
    /// <inheritdoc/>
    protected override string GetTypedText() => TakePendingText();
#endif

    private sealed class ScriptedKeyboardState : KeyboardStateProcessor
    {
        private readonly ScriptedKeyboard _owner;

        public ScriptedKeyboardState(ScriptedKeyboard owner) => _owner = owner;

        protected override KeyboardState GetKeyboardState() =>
            new KeyboardState(_owner._held.Select(key => (Keys)(int)key).ToArray());
    }
}
