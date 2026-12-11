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

    // Bubble-phase listeners on the window, added after the engine's own mouse listeners, so the
    // engine's mouse state already holds the event's position when these run.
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
        int buttons;
        using (mouseEvent)
        {
            buttons = mouseEvent.GetPropertyAsInt32("buttons");
        }
        Cursor? target = _target;
        if (target == null)
        {
            return;
        }
        Microsoft.Xna.Framework.Input.MouseState position = target.ReadMouseStateForEvent();
        if (isDown)
        {
            RaiseMouseDown(buttons, position.X, position.Y);
        }
        else
        {
            RaiseMouseUp(buttons, position.X, position.Y);
        }
    }

    [SupportedOSPlatform("browser")]
    [JSImport("globalThis.addEventListener")]
    private static partial void AddWindowEventListener(string type,
        [JSMarshalAs<JSType.Function<JSType.Object>>] Action<JSObject> listener, bool useCapture);
}
