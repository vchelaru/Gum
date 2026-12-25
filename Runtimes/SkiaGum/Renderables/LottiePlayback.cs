namespace Gum.Renderables;

/// <summary>
/// Where a LottieAnimation is in its file. SkiaGum and the Gum.Shapes packages draw Lottie files differently and share
/// this, so an animation plays the same on each. The durations are the file's length in seconds, null with no file.
/// </summary>
internal struct LottiePlayback
{
    /// <summary>Whether the animation starts over when it ends. Otherwise it stops on its last picture.</summary>
    public bool Loops { get; set; }

    /// <summary>Seconds played since the animation started.</summary>
    public double Time { get; set; }

    /// <summary>Seconds into the file to show.</summary>
    public readonly double GetPosition(double? duration) => duration is not { } length
        ? 0
        : Loops ? Time % length : System.Math.Min(Time, length);

    /// <summary>Whether the picture still changes as time passes.</summary>
    public readonly bool IsAnimating(double? duration) => duration is { } length && (Loops || Time < length);

    /// <summary>Plays on by a number of seconds. Returns whether that shows another moment of the file.</summary>
    public bool Advance(double seconds, double? duration)
    {
        double before = GetPosition(duration);
        Time += seconds;
        return before != GetPosition(duration);
    }
}
