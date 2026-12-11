#if KNI
using System;
using System.Runtime.CompilerServices;

namespace Gum.Input;

/// <summary>
/// Feeds the browser's mousedown and mouseup events to a <see cref="Cursor"/> on KNI web builds (#9129).
/// KNI's browser mouse keeps only the latest button state, so a press and release that both land
/// between two frames (such as Playwright's click) never show up in <c>Mouse.GetState</c>.
/// The events come from the same <c>nkast.Wasm.Dom.Window</c> that KNI's own mouse listens to.
/// </summary>
internal static class BrowserMouseButtonEvents
{
    /// <summary>Subscribes the cursor when running in a browser; does nothing elsewhere.</summary>
    public static void SubscribeIfBrowser(Cursor cursor)
    {
        if (OperatingSystem.IsBrowser())
        {
            Subscribe(cursor);
        }
    }

    // Kept out of SubscribeIfBrowser so desktop and Android never JIT a method that references
    // nkast.Wasm.Dom, which only browser builds ship.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Subscribe(Cursor cursor)
    {
        nkast.Wasm.Dom.Window window = nkast.Wasm.Dom.Window.Current;
        // The DOM reports the buttons held after the event, not the one that changed. Recording every
        // held button as down (and every other button as up) is safe: the cursor only uses an event
        // when it contradicts what it polled on both frames.
        const int knownButtons = (int)(Cursor.MouseButtonFlags.Left | Cursor.MouseButtonFlags.Right | Cursor.MouseButtonFlags.Middle);
        window.OnMouseDown += (_, _, _, buttons) =>
            cursor.RecordMouseButtonsDown((Cursor.MouseButtonFlags)(buttons & knownButtons));
        window.OnMouseUp += (_, _, _, buttons) =>
            cursor.RecordMouseButtonsUp((Cursor.MouseButtonFlags)(~buttons & knownButtons));
    }
}
#endif
