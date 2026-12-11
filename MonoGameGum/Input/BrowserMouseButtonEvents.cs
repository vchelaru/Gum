using System;
using System.Runtime.CompilerServices;

namespace Gum.Input;

/// <summary>
/// Feeds the browser's mousedown and mouseup events to a <see cref="Cursor"/> on KNI web builds (#9129).
/// KNI's browser mouse keeps only the latest button state, so a press and release that both land
/// between two frames (such as Playwright's click) never show up in <c>Mouse.GetState</c>.
/// The events come from the same <c>nkast.Wasm.Dom.Window</c> that KNI's own mouse listens to.
/// </summary>
internal sealed class BrowserMouseButtonEvents
{
    const int KnownButtons = (int)(Cursor.MouseButtonFlags.Left | Cursor.MouseButtonFlags.Right | Cursor.MouseButtonFlags.Middle);

    /// <summary>The instance the browser window feeds; GumService attaches its cursor here.</summary>
    public static BrowserMouseButtonEvents Default { get; } = new BrowserMouseButtonEvents();

    // One cursor at a time, so a cursor from an earlier Initialize stops receiving events.
    Cursor? _target;
#if KNI
    bool _isSubscribedToBrowser;
#endif

    /// <summary>Makes the cursor the one that receives the browser's button events, replacing any earlier one.</summary>
    public void Attach(Cursor cursor)
    {
        _target = cursor;
#if KNI
        if (!_isSubscribedToBrowser && OperatingSystem.IsBrowser())
        {
            SubscribeToBrowser();
            _isSubscribedToBrowser = true;
        }
#endif
    }

    /// <summary>Stops delivering button events to any cursor.</summary>
    public void Detach() => _target = null;

    // The DOM reports the buttons held after the event, not the one that changed. The cursor
    // keeps only the buttons whose state this changes.

    /// <summary>A mousedown, with the DOM <c>MouseEvent.buttons</c> mask held after it.</summary>
    internal void RaiseMouseDown(int buttons) =>
        _target?.RecordMouseButtonsDown((Cursor.MouseButtonFlags)(buttons & KnownButtons));

    /// <summary>A mouseup, with the DOM <c>MouseEvent.buttons</c> mask held after it.</summary>
    internal void RaiseMouseUp(int buttons) =>
        _target?.RecordMouseButtonsUp((Cursor.MouseButtonFlags)(~buttons & KnownButtons));

#if KNI
    // Kept out of Attach so desktop and Android never JIT a method that references
    // nkast.Wasm.Dom, which only browser builds ship.
    [MethodImpl(MethodImplOptions.NoInlining)]
    void SubscribeToBrowser()
    {
        nkast.Wasm.Dom.Window window = nkast.Wasm.Dom.Window.Current;
        window.OnMouseDown += (_, _, _, buttons) => RaiseMouseDown(buttons);
        window.OnMouseUp += (_, _, _, buttons) => RaiseMouseUp(buttons);
    }
#endif
}
