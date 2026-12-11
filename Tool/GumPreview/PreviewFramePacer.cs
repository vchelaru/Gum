namespace GumPreview;

/// <summary>
/// Paces Preview's loop to one update per tick (#9125). Preview runs with a variable time step so a frame that
/// skips drawing does not wait on vsync; this sleep is what keeps the skipped frames from spinning.
/// </summary>
public sealed class PreviewFramePacer
{
    private readonly double _frameMilliseconds;
    private double _nextFrameMilliseconds;

    public PreviewFramePacer(double frameMilliseconds)
    {
        _frameMilliseconds = frameMilliseconds;
    }

    /// <summary>How long to sleep until the next tick. After a stall longer than a frame the schedule restarts from now.</summary>
    public int MillisecondsToSleep(double nowMilliseconds)
    {
        if (_nextFrameMilliseconds < nowMilliseconds - _frameMilliseconds)
        {
            _nextFrameMilliseconds = nowMilliseconds;
        }
        int remaining = (int)(_nextFrameMilliseconds - nowMilliseconds);
        _nextFrameMilliseconds += _frameMilliseconds;
        return remaining > 0 ? remaining : 0;
    }
}
