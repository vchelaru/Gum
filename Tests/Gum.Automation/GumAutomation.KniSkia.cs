// Gum automation's KNI Skia adapter (Runtimes/KniSkiaGum), used with GumAutomation.SkiaHost.cs.
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using GumKeys = Gum.Forms.Input.Keys;

namespace Gum.Automation;

public sealed partial class GumAutomationHost
{
    /// <summary>
    /// A host for <paramref name="game"/> when <paramref name="args"/> contain <see cref="ScriptFlag"/>,
    /// otherwise null.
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
            saveFrame: path => SaveSkiaFrame(
                game.GraphicsDevice.PresentationParameters.BackBufferWidth,
                game.GraphicsDevice.PresentationParameters.BackBufferHeight, path),
            exit: game.Exit);

    /// <summary>
    /// Keeps the window off-screen and unfocused from its first frame. KNI's GameWindow has no Position,
    /// but its desktop backend is SDL: it creates the SDL window hidden with the device, pulls an
    /// off-screen position back onto a display when the device change ends (after DeviceCreated), and
    /// shows the window when the loop starts. SDL's <c>SDL_WINDOW_NO_ACTIVATION_WHEN_SHOWN</c> hint stops
    /// that show from taking focus. Window.Handle is the SDL window, so it is moved through SDL from a
    /// component's Initialize, which runs after the device change and before the show.
    /// </summary>
    private static void HideBeforeFirstShow(Game game)
    {
        Environment.SetEnvironmentVariable("SDL_WINDOW_NO_ACTIVATION_WHEN_SHOWN", "1");
        Action moveOffScreen = () => SdlMoveOffScreen(game.Window.Handle);
        game.Components.Add(new RunOnInitialize(game, moveOffScreen));
        moveOffScreen();
        if (game.Services.GetService(typeof(IGraphicsDeviceService)) is IGraphicsDeviceService graphics)
        {
            graphics.DeviceCreated += (_, _) => moveOffScreen();
            graphics.DeviceReset += (_, _) => moveOffScreen();
        }
    }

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
}

public sealed partial class ScriptedKeyboard
{
    /// <summary>Reads no device: KNI's keyboard read needs a running game, and the script holds the keys.</summary>
    protected override void BeginPoll() { }

    /// <inheritdoc/>
    protected override bool IsDeviceKeyDown(GumKeys key) => IsHeld(key);
}
