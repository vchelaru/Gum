namespace Gum.Plugins.InternalPlugins.EditorTab.Services;

/// <summary>Eases a canvas zoom toward a target about a screen-space pivot. See <see cref="ZoomAnimator"/>.</summary>
public interface IZoomAnimator
{
    /// <summary>Whether a zoom is still easing toward <see cref="Target"/>.</summary>
    bool IsAnimating { get; }

    /// <summary>The zoom (1 = 100%) the animation ends on.</summary>
    float Target { get; }

    /// <summary>The screen X the animation holds still.</summary>
    float PivotX { get; }

    /// <summary>The screen Y the animation holds still.</summary>
    float PivotY { get; }

    /// <summary>
    /// Starts easing toward <paramref name="target"/> about the given screen point, or redirects an
    /// animation in progress there without restarting its clock.
    /// </summary>
    void Retarget(float target, float pivotX, float pivotY);

    /// <summary>Moves the held screen point while animating, so the zoom follows the cursor; does nothing otherwise.</summary>
    void MovePivot(float pivotX, float pivotY);

    /// <summary>Advances by the time since the previous tick (or the start). Returns true while still animating.</summary>
    bool Tick();

    /// <summary>Advances by <paramref name="dtSeconds"/>. Returns true while still animating.</summary>
    bool Step(float dtSeconds);

    /// <summary>Jumps straight to <see cref="Target"/> about the pivot and ends the animation.</summary>
    void Finish();

    /// <summary>Ends the animation where it is, applying nothing.</summary>
    void Cancel();
}
