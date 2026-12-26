#nullable enable

using System;

namespace Gum.Input;

// The host-independent half of an interactive Skia host's Cursor, compiled into each host assembly
// (SilkNetGum, StrideGum, UnityGum) through SkiaInputHost.props. A host adds its own Cursor.<Host>.cs
// with GetMouseState, which reads ScrollWheelValue from here.
public partial class Cursor : IDisposable
{
    // Undoes the host event subscriptions registered with OnDispose.
    private Action? _unsubscribe;

    // Running scroll total in XNA units (120 per notch), which the shared ScrollWheelChange math
    // in Cursor.cs expects. Hosts report notches, not totals.
    private double _scrollWheelUnits;

    // The host's touches for this frame, set by ReadHostTouches or the host's SetTouches. Empty for
    // hosts that don't wire touch.
    private TouchCollection _hostTouches = new TouchCollection();

    private const int ScrollUnitsPerNotch = 120;

    // Rounded down, not toward zero, so a whole notch is 120 units from any total.
    private int ScrollWheelValue => (int)Math.Floor(_scrollWheelUnits);

    private void AddScrollUnits(double units) => _scrollWheelUnits += units;

    // Registers the unsubscribe for a host event subscription made when the cursor is attached.
    private void OnDispose(Action unsubscribe) => _unsubscribe += unsubscribe;

    /// <summary>
    /// Undoes the host event subscriptions. <c>GumService.Uninitialize</c> and a second
    /// <c>Initialize</c> call this on the cursor the service created.
    /// </summary>
    public void Dispose()
    {
        _unsubscribe?.Invoke();
        _unsubscribe = null;
    }

    // A host that polls its touch device implements this to refresh _hostTouches each frame.
    partial void ReadHostTouches();

    /// <summary>
    /// Reads the touch points for this frame. <see cref="Activity(double)"/> calls it; a subclass overrides it
    /// to replace the input source, for automation and tests.
    /// </summary>
    protected virtual TouchCollection GetTouchCollection()
    {
        ReadHostTouches();
        return _hostTouches;
    }

    // Most Skia hosts draw into a canvas that fills the window, so there is no viewport inset. A host
    // whose engine has a viewport (KNI) implements this to report its top-left.
    partial void ReadHostViewportOrigin(ref int left, ref int top);

    private int? GetViewportLeft()
    {
        int left = 0;
        int top = 0;
        ReadHostViewportOrigin(ref left, ref top);
        return left;
    }

    private int? GetViewportTop()
    {
        int left = 0;
        int top = 0;
        ReadHostViewportOrigin(ref left, ref top);
        return top;
    }
}
