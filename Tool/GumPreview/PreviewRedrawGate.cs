using System;

namespace GumPreview;

/// <summary>
/// Decides whether Preview draws this frame (#9125): when Gum reports that what it would draw changed
/// (<c>GumService.IsRedrawNeeded</c>), when Preview changed something outside Gum's draw list (the window
/// or back buffer), or when a <c>--log</c> frame capture is waiting for a drawn frame. The first frame always draws.
/// </summary>
public sealed class PreviewRedrawGate
{
    private readonly Func<bool> _isGumRedrawNeeded;
    private bool _isRequested = true;

    public PreviewRedrawGate(Func<bool> isGumRedrawNeeded)
    {
        _isGumRedrawNeeded = isGumRedrawNeeded;
    }

    /// <summary>Draws the next frame for a change Gum's fingerprint does not see.</summary>
    public void Request() => _isRequested = true;

    /// <summary>Gum's flag is read last, so a frame that draws anyway skips computing its fingerprint.</summary>
    public bool ShouldDraw(bool isCapturePending) => _isRequested || isCapturePending || _isGumRedrawNeeded();

    /// <summary>
    /// For a project that failed to load: the window shows a static error, and Gum has nothing loaded to ask, so
    /// only a request (the first frame, a window change) draws.
    /// </summary>
    public bool ShouldDrawLoadError() => _isRequested;

    public void OnDrawn() => _isRequested = false;
}
