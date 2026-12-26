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

    // Scroll in XNA units (120 per notch) that does not add up to a whole notch yet.
    private double _partialScrollUnits;

    // The host's touches for this frame, set by ReadHostTouches or the host's SetTouches. Empty for
    // hosts that don't wire touch.
    private TouchCollection _hostTouches = new TouchCollection();

    private const int ScrollUnitsPerNotch = 120;

    // Running scroll total, which the shared ScrollWheelChange math in Cursor.cs expects. It moves by whole
    // notches because that math drops what a frame has below one.
    private int ScrollWheelValue { get; set; }

    // Trackpads and high-resolution wheels report parts of a notch, which add up here over several frames.
    private void AddScrollUnits(double units)
    {
        _partialScrollUnits += units;
        int notches = (int)(_partialScrollUnits / ScrollUnitsPerNotch);
        ScrollWheelValue += notches * ScrollUnitsPerNotch;
        _partialScrollUnits -= notches * ScrollUnitsPerNotch;
    }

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
