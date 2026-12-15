using System;

namespace Gum.Plugins.InternalPlugins.EditorTab.Services;

/// <summary>
/// Eases a canvas zoom toward a target, holding a screen-space pivot still on every frame. Ported
/// from the FlatRedBall2 Animation Editor's <c>ZoomAnimator</c>/<c>ZoomChase</c>. The host owns the
/// camera: the animator reads the shown zoom and hands each in-between value back to the host's
/// pivot-preserving apply. Framework-neutral: the host calls <see cref="Tick"/> once per drawn frame.
/// </summary>
public sealed class ZoomAnimator : IZoomAnimator
{
    /// <summary>
    /// Smoothing time constant in seconds. About 95% of the motion is done after three of these,
    /// so the zoom reads as taking about 135 ms. Lower is snappier.
    /// </summary>
    public const float TimeConstantSeconds = 0.045f;

    /// <summary>
    /// How close, as a fraction of the target, the shown zoom must get before it snaps onto the
    /// target and the animation ends, cutting off the otherwise endless exponential tail.
    /// </summary>
    public const float SnapRelativeThreshold = 0.0015f;

    private readonly Func<float> _getShownZoom;
    private readonly Action<float, float, float> _applyZoomAt;
    private readonly TimeProvider _timeProvider;
    private long _lastTimestamp;

    /// <param name="getShownZoom">The zoom the camera shows now (1 = 100%).</param>
    /// <param name="applyZoomAt">Shows a zoom while holding a screen point still: (pivot X, pivot Y, zoom).</param>
    /// <param name="timeProvider">The clock <see cref="Tick"/> measures frame time with.</param>
    public ZoomAnimator(Func<float> getShownZoom, Action<float, float, float> applyZoomAt, TimeProvider timeProvider)
    {
        _getShownZoom = getShownZoom;
        _applyZoomAt = applyZoomAt;
        _timeProvider = timeProvider;
    }

    /// <inheritdoc/>
    public bool IsAnimating { get; private set; }

    /// <inheritdoc/>
    public float Target { get; private set; }

    /// <inheritdoc/>
    public float PivotX { get; private set; }

    /// <inheritdoc/>
    public float PivotY { get; private set; }

    /// <inheritdoc/>
    public void Retarget(float target, float pivotX, float pivotY)
    {
        if (!IsAnimating)
        {
            _lastTimestamp = _timeProvider.GetTimestamp();
        }
        Target = target;
        PivotX = pivotX;
        PivotY = pivotY;
        IsAnimating = true;
    }

    /// <inheritdoc/>
    public void MovePivot(float pivotX, float pivotY)
    {
        if (IsAnimating)
        {
            PivotX = pivotX;
            PivotY = pivotY;
        }
    }

    /// <inheritdoc/>
    public bool Tick()
    {
        if (!IsAnimating)
        {
            return false;
        }
        long now = _timeProvider.GetTimestamp();
        float dtSeconds = (float)_timeProvider.GetElapsedTime(_lastTimestamp, now).TotalSeconds;
        _lastTimestamp = now;
        return Step(dtSeconds);
    }

    /// <inheritdoc/>
    public bool Step(float dtSeconds)
    {
        if (!IsAnimating)
        {
            return false;
        }

        float shown = _getShownZoom();
        // Exponential approach: each step closes 1 - e^(-dt/τ) of the gap, so one long frame and
        // several short ones covering the same time land on the same zoom.
        float alpha = 1f - MathF.Exp(-dtSeconds / TimeConstantSeconds);
        float next = shown + (Target - shown) * alpha;
        bool settling = IsSettled(next, Target);
        if (settling)
        {
            next = Target;
            // Cleared before the apply, so a host reacting to the apply already sees the animation over.
            IsAnimating = false;
        }

        _applyZoomAt(PivotX, PivotY, next);
        return !settling;
    }

    /// <inheritdoc/>
    public void Finish()
    {
        if (IsAnimating)
        {
            IsAnimating = false;
            _applyZoomAt(PivotX, PivotY, Target);
        }
    }

    /// <inheritdoc/>
    public void Cancel() => IsAnimating = false;

    private static bool IsSettled(float current, float target) =>
        MathF.Abs(target - current) <= SnapRelativeThreshold * MathF.Max(1e-4f, MathF.Abs(target));
}
