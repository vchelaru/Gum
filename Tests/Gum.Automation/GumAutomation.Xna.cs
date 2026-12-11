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
