// Gum automation's raylib adapter: everything the shared files need from RaylibGum. A MonoGame, KNI or
// FNA game uses GumAutomation.Xna.cs instead.
using System.Text;
using Gum.Input;
using Gum.Wireframe;
using Raylib_cs;
using RenderingLibrary.Graphics;
using Keyboard = Gum.Input.Keyboard;

namespace Gum.Automation;

public sealed partial class GumAutomationHost
{
    /// <summary>
    /// A host for the raylib game when <paramref name="args"/> contain <see cref="ScriptFlag"/>,
    /// otherwise null. Call it before <c>InitWindow</c>, so <see cref="HideFlag"/> can open the window
    /// without focus. Uses <see cref="GumService.Default"/>'s roots and a screenshot writer that renders
    /// Gum into a render texture. When the script ends the window is closed and the process exits.
    /// </summary>
    /// <param name="args">The process arguments.</param>
    /// <param name="extraRoots">
    /// Elements searched by name after GumService's roots, for visuals added with
    /// <c>AddToManagers</c> instead of <c>AddToRoot</c>. Enumerated on each search, so a list filled later works.
    /// </param>
    public static GumAutomationHost? FromArgs(string[] args, IEnumerable<GraphicalUiElement>? extraRoots = null) =>
        FromArgs(args, game: null, extraRoots,
            // raylib reads its config flags in InitWindow; the parker moves the window off-screen
            // from the first frame.
            hideBeforeShow: () => Raylib.SetConfigFlags(ConfigFlags.UnfocusedWindow),
            saveFrame: SaveGumFrame,
            exit: () =>
            {
                // raylib has no Game.Exit to end the app's loop, so the process ends here.
                Raylib.CloseWindow();
                Environment.Exit(Environment.ExitCode);
            });

    private static void SaveGumFrame(string path)
    {
        RenderTexture2D target = Raylib.LoadRenderTexture(Raylib.GetScreenWidth(), Raylib.GetScreenHeight());
        try
        {
            Raylib.BeginTextureMode(target);
            Raylib.ClearBackground(Color.Black);
            GumService.Default.Draw();
            Raylib.EndTextureMode();
            Image image = Raylib.LoadImageFromTexture(target.Texture);
            // Render textures are stored bottom-up.
            Raylib.ImageFlipVertical(ref image);
            Raylib.ExportImage(image, path);
            Raylib.UnloadImage(image);
        }
        finally
        {
            Raylib.UnloadRenderTexture(target);
        }
    }
}

public sealed partial class GumDriver
{
    private static partial void UpdateService(GumService service, TimeSpan total, TimeSpan step) =>
        service.Update(total.TotalSeconds);

    // raylib draws to the whole window, so there is no viewport inset.
    private static partial (int Left, int Top) ViewportOffset(Renderer renderer) => (0, 0);
}

public sealed partial class ScriptedCursor : Cursor
{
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

    /// <inheritdoc/>
    protected override TouchCollection GetTouchCollection() => new TouchCollection();
}

// raylib asks per key whether it is down, pressed or released this frame, and for typed text one
// codepoint at a time.
public sealed partial class ScriptedKeyboard : Keyboard
{
    private readonly Queue<int> _codepoints = new();

    /// <inheritdoc/>
    protected override bool IsKeyDown(KeyboardKey key) => _heldThisFrame.Any(held => ToRaylibKey(held) == key);

    /// <inheritdoc/>
    protected override bool IsKeyPressed(KeyboardKey key) =>
        _heldThisFrame.Any(held => ToRaylibKey(held) == key && !WasHeld(held));

    /// <inheritdoc/>
    protected override bool IsKeyReleased(KeyboardKey key) =>
        _heldLastFrame.Any(held => ToRaylibKey(held) == key && !IsHeld(held));

    /// <inheritdoc/>
    protected override bool IsKeyPressedRepeat(KeyboardKey key) => false;

    /// <inheritdoc/>
    protected override int GetCharPressed()
    {
        foreach (Rune rune in TakePendingText().EnumerateRunes())
        {
            _codepoints.Enqueue(rune.Value);
        }
        return _codepoints.TryDequeue(out int codepoint) ? codepoint : 0;
    }
}
