// Gum automation's half for the Skia-drawn hosts (Silk.NET, Stride, BRUTAL): the scripted cursor and
// keyboard, the Gum update and the screenshot, which are the same on each. The host's own file
// (GumAutomation.Silk.cs, GumAutomation.Stride.cs or GumAutomation.Brutal.cs) adds FromArgs and the
// keyboard's device read.
using Gum.Input;
using RenderingLibrary.Graphics;
using SkiaSharp;
using GumKeys = Gum.Forms.Input.Keys;
using Keyboard = Gum.Input.Keyboard;

namespace Gum.Automation;

public sealed partial class GumAutomationHost
{
    // Gum draws into any SKCanvas, so the frame is rendered into an offscreen Skia surface. The host's
    // own canvas (or none, before its first Draw) is put back afterwards.
    private static void SaveSkiaFrame(int width, int height, string path)
    {
        global::RenderingLibrary.SystemManagers managers = global::RenderingLibrary.SystemManagers.Default;
        SKCanvas? previousCanvas = null;
        try
        {
            previousCanvas = managers.Canvas;
        }
        catch (InvalidOperationException)
        {
            // The getter throws until a canvas is assigned; the host has not drawn yet.
        }
        using SKSurface surface = SKSurface.Create(new SKImageInfo(width, height));
        surface.Canvas.Clear(SKColors.Black);
        try
        {
            managers.Canvas = surface.Canvas;
            managers.Draw();
        }
        finally
        {
            managers.Canvas = previousCanvas!;
        }
        using SKImage image = surface.Snapshot();
        using SKData png = image.Encode(SKEncodedImageFormat.Png, 100);
        using FileStream stream = File.Create(path);
        png.SaveTo(stream);
    }
}

public sealed partial class GumDriver
{
    private static partial void UpdateService(GumService service, TimeSpan total, TimeSpan step) =>
        service.Update(total.TotalSeconds);

    // Skia hosts draw into a canvas that fills the window, so there is no viewport inset.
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

// The host keyboards are PolledKeyboards: Gum polls the device each frame and derives presses,
// releases and repeat itself. The host's file answers that poll from IsHeld; text is handed over as it is queued.
public sealed partial class ScriptedKeyboard : Keyboard
{
    /// <inheritdoc/>
    public override bool KeyDown(GumKeys key) => IsHeld(key);

    /// <inheritdoc/>
    public override bool KeyPushed(GumKeys key) => IsHeld(key) && !WasHeld(key);

    /// <inheritdoc/>
    public override bool KeyReleased(GumKeys key) => !IsHeld(key) && WasHeld(key);

    partial void OnTextQueued() => AppendTypedText(TakePendingText());
}
