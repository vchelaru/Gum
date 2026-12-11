using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Gum.Input;

/// <summary>
/// Feeds the browser's mousedown and mouseup events to a <see cref="Cursor"/> in web builds (KNI and
/// MonoGame, #9129). Their browser mouse keeps only the latest button state, so a press and release
/// that both land between two frames (such as Playwright's click) never show up in <c>Mouse.GetState</c>.
/// </summary>
internal sealed partial class BrowserMouseButtonEvents
{
    const int KnownButtons = (int)(Cursor.MouseButtonFlags.Left | Cursor.MouseButtonFlags.Right | Cursor.MouseButtonFlags.Middle);

    /// <summary>The instance the browser window feeds; GumService attaches its cursor here.</summary>
    public static BrowserMouseButtonEvents Default { get; } = new BrowserMouseButtonEvents();

    // One cursor at a time, so a cursor from an earlier Initialize stops receiving events.
    Cursor? _target;
    bool _isListeningToBrowser;

    /// <summary>Makes the cursor the one that receives the browser's button events, replacing any earlier one.</summary>
    public void Attach(Cursor cursor)
    {
        _target = cursor;
        if (!_isListeningToBrowser && OperatingSystem.IsBrowser())
        {
            ListenToBrowser();
            _isListeningToBrowser = true;
        }
    }

    /// <summary>Stops delivering button events to any cursor.</summary>
    public void Detach() => _target = null;

    // The DOM reports the buttons held after the event, not the one that changed. The cursor
    // keeps only the buttons whose state this changes. x and y are where the pointer was, in the
    // same units as the cursor's polled mouse, or null if unknown.

    /// <summary>A mousedown, with the DOM <c>MouseEvent.buttons</c> mask held after it.</summary>
    internal void RaiseMouseDown(int buttons, int? x = null, int? y = null) =>
        _target?.RecordMouseButtonsDown((Cursor.MouseButtonFlags)(buttons & KnownButtons), x, y);

    /// <summary>A mouseup, with the DOM <c>MouseEvent.buttons</c> mask held after it.</summary>
    internal void RaiseMouseUp(int buttons, int? x = null, int? y = null) =>
        _target?.RecordMouseButtonsUp((Cursor.MouseButtonFlags)(~buttons & KnownButtons), x, y);

    /// <summary>
    /// Converts an offset in CSS pixels from a canvas's edge into canvas (back buffer) pixels, the way
    /// SDL's web backend does: scaled by the canvas's pixel size over its CSS size, then truncated.
    /// </summary>
    internal static int ToCanvasPixels(double offset, double cssSize, int canvasPixels) =>
        cssSize > 0 ? (int)(offset * canvasPixels / cssSize) : (int)offset;

    // Bubble-phase listeners on the window, added after the engine's own mouse listeners.
    [SupportedOSPlatform("browser")]
    [MethodImpl(MethodImplOptions.NoInlining)]
    void ListenToBrowser()
    {
        AddWindowEventListener("mousedown", mouseEvent => OnMouseEvent(mouseEvent, isDown: true), useCapture: false);
        AddWindowEventListener("mouseup", mouseEvent => OnMouseEvent(mouseEvent, isDown: false), useCapture: false);
    }

    [SupportedOSPlatform("browser")]
    void OnMouseEvent(JSObject mouseEvent, bool isDown)
    {
        Cursor? target = _target;
        int buttons;
        int? x = null;
        int? y = null;
        bool reachesGame = false;
        using (mouseEvent)
        {
            buttons = mouseEvent.GetPropertyAsInt32("buttons");
            if (target != null)
            {
                reachesGame = ReadPosition(mouseEvent, target, isDown, out x, out y);
            }
        }
        if (target == null || !reachesGame)
        {
            return;
        }
        if (isDown)
        {
            RaiseMouseDown(buttons, x, y);
        }
        else
        {
            RaiseMouseUp(buttons, x, y);
        }
    }

    // Where the event happened, in the units of the engine's polled mouse. False when the engine
    // never sees the event, so the cursor should not either.
    [SupportedOSPlatform("browser")]
    static bool ReadPosition(JSObject mouseEvent, Cursor target, bool isDown, out int? x, out int? y)
    {
#if !KNI
        // MonoGame web (and FNA) take the mouse from SDL, which moves the engine's mouse only when the
        // next frame pumps its events, so the engine still reports where the pointer was before this
        // event. Over the game's canvas (Module.canvas, the one SDL reads), convert the event's own
        // position the same way SDL does: from the canvas's border edge, over its border-box size.
        using (JSObject? element = mouseEvent.GetPropertyAsJSObject("target"))
        using (JSObject? module = JSHost.GlobalThis.GetPropertyAsJSObject("Module"))
        using (JSObject? gameCanvas = module?.GetPropertyAsJSObject("canvas"))
        {
            if (element != null && gameCanvas != null && IsSameObject(element, gameCanvas))
            {
                // offsetX is from the padding edge; clientLeft is the left border's width.
                x = ToCanvasPixels(mouseEvent.GetPropertyAsDouble("offsetX") + element.GetPropertyAsDouble("clientLeft"),
                    element.GetPropertyAsDouble("offsetWidth"), element.GetPropertyAsInt32("width"));
                y = ToCanvasPixels(mouseEvent.GetPropertyAsDouble("offsetY") + element.GetPropertyAsDouble("clientTop"),
                    element.GetPropertyAsDouble("offsetHeight"), element.GetPropertyAsInt32("height"));
                return true;
            }
        }
        // SDL takes presses only from its canvas, but releases from the whole page.
        if (isDown)
        {
            x = null;
            y = null;
            return false;
        }
#endif
        // KNI moves its mouse in its own window listener, added before this one, so the engine already
        // holds the event's position.
        Microsoft.Xna.Framework.Input.MouseState position = target.ReadMouseStateForEvent();
        x = position.X;
        y = position.Y;
        return true;
    }

    [SupportedOSPlatform("browser")]
    [JSImport("globalThis.Object.is")]
    private static partial bool IsSameObject(JSObject first, JSObject second);

    [SupportedOSPlatform("browser")]
    [JSImport("globalThis.addEventListener")]
    private static partial void AddWindowEventListener(string type,
        [JSMarshalAs<JSType.Function<JSType.Object>>] Action<JSObject> listener, bool useCapture);
}
