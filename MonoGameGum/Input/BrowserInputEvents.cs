using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using Microsoft.Xna.Framework.Input;

namespace Gum.Input;

/// <summary>
/// Feeds the browser's mouse button and key events to a <see cref="Cursor"/> and a <see cref="Keyboard"/>
/// in web builds (KNI and MonoGame, #9129, #9134). Their browser input keeps only the latest state, so a
/// press and release that both land between two frames (such as Playwright's click or key press) never
/// show up in <c>Mouse.GetState</c> or <c>Keyboard.GetState</c>. Code outside Gum receives the button events
/// through <see cref="MouseButtonChanged"/>.
/// </summary>
public sealed partial class BrowserInputEvents
{
    const int KnownButtons = (int)(Cursor.MouseButtonFlags.Left | Cursor.MouseButtonFlags.Right | Cursor.MouseButtonFlags.Middle);

    // KeyboardEvent.location values.
    const int RightLocation = 2;

    const int TabKeyCode = 9;

    /// <summary>The instance the browser window feeds; GumService attaches its cursor and keyboard here.</summary>
    public static BrowserInputEvents Default { get; } = new BrowserInputEvents();

    // One cursor and one keyboard at a time, so those from an earlier Initialize stop receiving events.
    Cursor? _cursor;
    Keyboard? _keyboard;
    bool _isListeningToBrowser;

    /// <summary>Makes the cursor the one that receives the browser's button events, replacing any earlier one.</summary>
    internal void Attach(Cursor cursor)
    {
        _cursor = cursor;
        ListenToBrowserOnce();
    }

    /// <summary>Makes the keyboard the one that receives the browser's key events, replacing any earlier one.</summary>
    internal void Attach(Keyboard keyboard)
    {
        _keyboard = keyboard;
        ListenToBrowserOnce();
#if !KNI
        // MonoGame web (and FNA) take keys and typed text from SDL, which listens on the whole page, so
        // the keyboard ignores them while another page element has focus (#9147). KNI reads only the game's.
        if (OperatingSystem.IsBrowser())
        {
            keyboard.KeyboardStateProcessor.ReadIsGameFocused = IsGameFocused;
        }
#endif
    }

    /// <summary>Stops delivering events to any cursor or keyboard.</summary>
    internal void Detach()
    {
        _cursor = null;
        _keyboard = null;
    }

    void ListenToBrowserOnce()
    {
        if (!_isListeningToBrowser && OperatingSystem.IsBrowser())
        {
            ListenToBrowser();
            _isListeningToBrowser = true;
        }
    }

    /// <summary>
    /// Raised for each mouse button press and release the browser reports, as it happens rather than at
    /// the next frame, so code with its own polled cursor can also see presses and releases that land
    /// between two frames. Raised only in web builds, while a Gum cursor is attached (after
    /// <c>GumService.Initialize</c>), including for the mouse events a browser synthesizes after a touch
    /// (see <see cref="BrowserMouseButtonChange.PointerType"/>).
    /// </summary>
    public event Action<BrowserMouseButtonChange>? MouseButtonChanged;

    // The pointerType of the latest pointerdown. A browser fires mousedown and mouseup after a touch
    // too, always after that touch's pointerdown, so this tells those apart from a real mouse.
    string? _lastPointerType;

    // The DOM reports the buttons held after the event, not the one that changed. The cursor
    // keeps only the buttons whose state this changes. x and y are where the pointer was, in the
    // same units as the cursor's polled mouse, or null if unknown. pointerType is the DOM
    // PointerEvent.pointerType of the pointer that caused it, or null if unknown.

    /// <summary>A mousedown, with the DOM <c>MouseEvent.buttons</c> mask held after it.</summary>
    internal void RaiseMouseDown(int buttons, int? x = null, int? y = null, string? pointerType = null)
    {
        Cursor.MouseButtonFlags held = (Cursor.MouseButtonFlags)(buttons & KnownButtons);
        MouseButtonChanged?.Invoke(new BrowserMouseButtonChange(held, isDown: true, x, y, pointerType));
        // Gum's cursor reads touches from the touch panel, so a touch's mouse events would push it twice.
        if (pointerType != TouchPointerType)
        {
            _cursor?.RecordMouseButtonsDown(held, x, y);
        }
    }

    /// <summary>A mouseup, with the DOM <c>MouseEvent.buttons</c> mask held after it.</summary>
    internal void RaiseMouseUp(int buttons, int? x = null, int? y = null, string? pointerType = null)
    {
        Cursor.MouseButtonFlags released = (Cursor.MouseButtonFlags)(~buttons & KnownButtons);
        MouseButtonChanged?.Invoke(new BrowserMouseButtonChange(released, isDown: false, x, y, pointerType));
        if (pointerType != TouchPointerType)
        {
            _cursor?.RecordMouseButtonsUp(released, x, y);
        }
    }

    const string TouchPointerType = "touch";

    /// <summary>
    /// A keydown, with the DOM <c>KeyboardEvent.keyCode</c>, <c>location</c> and the <c>tagName</c> of the
    /// event's target. Recorded only while the game has keyboard focus (see <see cref="IsGameKeyboardTarget"/>).
    /// A repeat is never a new press: a key held in another page element keeps repeating after the canvas
    /// takes focus, and must not push in the game (#9147).
    /// </summary>
    internal void RaiseKeyDown(int keyCode, int location, string? targetTagName, bool isRepeat = false)
    {
        if (!isRepeat && IsGameKeyboardTarget(targetTagName))
        {
            _keyboard?.KeyboardStateProcessor.RecordKeyDown(ToXnaKey(keyCode, location));
        }
    }

    /// <summary>
    /// A keyup, with the DOM <c>KeyboardEvent.keyCode</c>, <c>location</c> and the <c>tagName</c> of the
    /// event's target. Recorded whatever the target, so a key pressed in the game and released after focus
    /// moved elsewhere doesn't stay down; a release of a key that is already up is ignored.
    /// </summary>
    internal void RaiseKeyUp(int keyCode, int location, string? targetTagName) =>
        _keyboard?.KeyboardStateProcessor.RecordKeyUp(ToXnaKey(keyCode, location));

    /// <summary>
    /// Whether a key event with this target <c>tagName</c> belongs to the game: the target is the canvas,
    /// or the page itself because nothing else has focus. Keys typed in any other page element, such as
    /// an HTML input, belong to that element.
    /// </summary>
    internal static bool IsGameKeyboardTarget(string? targetTagName) =>
        targetTagName is "CANVAS" or "BODY" or "HTML";

    // Whether the page's focused element belongs to the game, by the same rule as a key event's target.
    [SupportedOSPlatform("browser")]
    static bool IsGameFocused()
    {
        // Not disposed: see SharedProxyNote.
        JSObject? document = JSHost.GlobalThis.GetPropertyAsJSObject("document");
        JSObject? activeElement = document?.GetPropertyAsJSObject("activeElement");
        // No focused element at all means the page itself, which counts as the game.
        return activeElement == null || IsGameKeyboardTarget(activeElement.GetPropertyAsString("tagName"));
    }

    /// <summary>
    /// Whether a keydown's browser default must be blocked, given the DOM <c>keyCode</c> and the
    /// <c>tagName</c> of the event's target. Tab is blocked while the game has focus
    /// (<see cref="IsGameKeyboardTarget"/>) and <see cref="Keyboard.KeepTabInGame"/> is on (#9139).
    /// Tab in any other page element, such as an HTML input, keeps its browser default, and so do
    /// Ctrl, Alt and Meta with Tab, which the browser and OS use to switch tabs and windows. Shift+Tab is blocked.
    /// </summary>
    internal bool ShouldBlockBrowserDefault(int keyCode, string? targetTagName, bool isCtrlAltOrMetaDown) =>
        keyCode == TabKeyCode &&
        !isCtrlAltOrMetaDown &&
        _keyboard?.KeepTabInGame == true &&
        IsGameKeyboardTarget(targetTagName);

    // The same mapping KNI's browser window uses: XNA's Keys are Windows virtual-key codes, which the
    // DOM keyCode matches, except that Shift, Control and Alt are split into left and right by location.
    static Keys ToXnaKey(int keyCode, int location) => keyCode switch
    {
        16 => location == RightLocation ? Keys.RightShift : Keys.LeftShift,
        17 => location == RightLocation ? Keys.RightControl : Keys.LeftControl,
        18 => location == RightLocation ? Keys.RightAlt : Keys.LeftAlt,
        _ => (Keys)keyCode,
    };

    /// <summary>
    /// Converts an offset in CSS pixels from a canvas's edge into canvas (back buffer) pixels, the way
    /// SDL's web backend does: scaled by the canvas's pixel size over its CSS size, then truncated.
    /// </summary>
    internal static int ToCanvasPixels(double offset, double cssSize, int canvasPixels) =>
        cssSize > 0 ? (int)(offset * canvasPixels / cssSize) : (int)offset;

    // Bubble-phase listeners on the window, added after the engine's own listeners.
    [SupportedOSPlatform("browser")]
    [MethodImpl(MethodImplOptions.NoInlining)]
    void ListenToBrowser()
    {
        // Capture phase, so the pointer type is known before any mousedown listener runs.
        AddWindowEventListener("pointerdown", pointerEvent => OnPointerDown(pointerEvent), useCapture: true);
        AddWindowEventListener("mousedown", mouseEvent => OnMouseEvent(mouseEvent, isDown: true), useCapture: false);
        AddWindowEventListener("mouseup", mouseEvent => OnMouseEvent(mouseEvent, isDown: false), useCapture: false);
        AddWindowEventListener("keydown", keyEvent => OnKeyEvent(keyEvent, isDown: true), useCapture: false);
        AddWindowEventListener("keyup", keyEvent => OnKeyEvent(keyEvent, isDown: false), useCapture: false);
    }

    [SupportedOSPlatform("browser")]
    void OnPointerDown(JSObject pointerEvent)
    {
        using (pointerEvent)
        {
            _lastPointerType = pointerEvent.GetPropertyAsString("pointerType");
        }
    }

    [SupportedOSPlatform("browser")]
    void OnMouseEvent(JSObject mouseEvent, bool isDown)
    {
        Cursor? target = _cursor;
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
            RaiseMouseDown(buttons, x, y, _lastPointerType);
        }
        else
        {
            RaiseMouseUp(buttons, x, y, _lastPointerType);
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
        // Not disposed: see SharedProxyNote.
        JSObject? element = mouseEvent.GetPropertyAsJSObject("target");
        JSObject? module = JSHost.GlobalThis.GetPropertyAsJSObject("Module");
        JSObject? gameCanvas = module?.GetPropertyAsJSObject("canvas");
        if (element != null && gameCanvas != null && IsSameObject(element, gameCanvas))
        {
            // offsetX is from the padding edge; clientLeft is the left border's width.
            x = ToCanvasPixels(mouseEvent.GetPropertyAsDouble("offsetX") + element.GetPropertyAsDouble("clientLeft"),
                element.GetPropertyAsDouble("offsetWidth"), element.GetPropertyAsInt32("width"));
            y = ToCanvasPixels(mouseEvent.GetPropertyAsDouble("offsetY") + element.GetPropertyAsDouble("clientTop"),
                element.GetPropertyAsDouble("offsetHeight"), element.GetPropertyAsInt32("height"));
            return true;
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
    void OnKeyEvent(JSObject keyEvent, bool isDown)
    {
        int keyCode;
        int location;
        bool isRepeat;
        string? targetTagName;
        using (keyEvent)
        {
            keyCode = keyEvent.GetPropertyAsInt32("keyCode");
            location = keyEvent.GetPropertyAsInt32("location");
            isRepeat = keyEvent.GetPropertyAsBoolean("repeat");
            targetTagName = ReadTargetTagName(keyEvent);
            // The browser runs this listener synchronously (single-threaded wasm), so preventDefault
            // still applies to this event.
            if (isDown && ShouldBlockBrowserDefault(keyCode, targetTagName,
                    keyEvent.GetPropertyAsBoolean("ctrlKey") || keyEvent.GetPropertyAsBoolean("altKey") || keyEvent.GetPropertyAsBoolean("metaKey")))
            {
                // Not disposed: Event.prototype.preventDefault is one function shared by all events.
                JSObject preventDefault = keyEvent.GetPropertyAsJSObject("preventDefault")!;
                ReflectApply(preventDefault, keyEvent, Array.Empty<object>());
            }
        }
        if (isDown)
        {
            RaiseKeyDown(keyCode, location, targetTagName, isRepeat);
        }
        else
        {
            RaiseKeyUp(keyCode, location, targetTagName);
        }
    }

    [SupportedOSPlatform("browser")]
    [JSImport("globalThis.Object.is")]
    private static partial bool IsSameObject(JSObject first, JSObject second);

    [SupportedOSPlatform("browser")]
    static string? ReadTargetTagName(JSObject keyEvent)
    {
        // Not disposed: the target is usually the game canvas. See SharedProxyNote.
        JSObject? target = keyEvent.GetPropertyAsJSObject("target");
        return target?.GetPropertyAsString("tagName");
    }

    // SharedProxyNote: every reference to one JS object is the same JSObject proxy, so disposing
    // the canvas, document or Module here disposes it for the engine and game code that hold it too
    // (#9217). Only the event objects, which are new for each event, are disposed.

    // JSObject has no way to call a method, so the event's preventDefault is called through Reflect.apply.
    [SupportedOSPlatform("browser")]
    [JSImport("globalThis.Reflect.apply")]
    private static partial void ReflectApply(JSObject function, JSObject thisArgument,
        [JSMarshalAs<JSType.Array<JSType.Any>>] object[] arguments);

    [SupportedOSPlatform("browser")]
    [JSImport("globalThis.addEventListener")]
    private static partial void AddWindowEventListener(string type,
        [JSMarshalAs<JSType.Function<JSType.Object>>] Action<JSObject> listener, bool useCapture);
}

/// <summary>A mouse button press or release reported by the browser (<see cref="BrowserInputEvents.MouseButtonChanged"/>).</summary>
public readonly struct BrowserMouseButtonChange
{
    internal BrowserMouseButtonChange(Cursor.MouseButtonFlags buttons, bool isDown, int? x, int? y, string? pointerType)
    {
        Buttons = buttons;
        IsDown = isDown;
        X = x;
        Y = y;
        PointerType = pointerType;
    }

    /// <summary>
    /// The buttons this may have changed. The DOM reports which buttons are held after the event, not the
    /// one that changed, so for a press this is every button held after it, and for a release every button
    /// up after it; a button already in that state did not change.
    /// </summary>
    public Cursor.MouseButtonFlags Buttons { get; }

    /// <summary>True for a press, false for a release.</summary>
    public bool IsDown { get; }

    /// <summary>
    /// Where the pointer was when it happened, in the same units as <c>Mouse.GetState</c> (CSS pixels on
    /// KNI), or null if unknown.
    /// </summary>
    public int? X { get; }

    /// <inheritdoc cref="X"/>
    public int? Y { get; }

    /// <summary>
    /// The DOM <c>PointerEvent.pointerType</c> of the pointer that caused it: "mouse", "pen" or "touch",
    /// or null if unknown. A browser also fires mouse events after a touch; skip "touch" when touches
    /// already reach you through the touch panel, or the tap counts twice.
    /// </summary>
    public string? PointerType { get; }
}
