using System;

namespace Gum.Diagnostics;

/// <summary>
/// Pure stall detection: given heartbeat timestamps and a threshold, decides whether the UI thread
/// has gone quiet longer than expected. Holds no thread, timer, or IO of its own - a watchdog wires
/// this to a periodic poll and whatever it does when a stall is detected (e.g. capture a dump).
/// </summary>
public sealed class UiHeartbeatStallDetector
{
    private readonly TimeSpan _stallThreshold;
    private readonly object _lock;
    private DateTimeOffset _lastHeartbeat;
    private bool _hasFiredForCurrentStall;
    private bool _suspended;
    private DateTimeOffset? _lastPoll;

    public UiHeartbeatStallDetector(TimeSpan stallThreshold, DateTimeOffset now)
    {
        _stallThreshold = stallThreshold;
        _lastHeartbeat = now;
        _lock = new object();
    }

    /// <summary>Records that the watched thread is responsive as of <paramref name="now"/>.</summary>
    public void Heartbeat(DateTimeOffset now)
    {
        lock (_lock)
        {
            _lastHeartbeat = now;
            _hasFiredForCurrentStall = false;
        }
    }

    /// <summary>
    /// True the first time <paramref name="now"/> exceeds the stall threshold since the last
    /// heartbeat; false on every subsequent call until a new heartbeat resets it. This makes a
    /// stall report exactly once per stall, not once per poll.
    /// <para>
    /// A poll that comes the stall threshold or more after the previous poll means the poller was
    /// paused too (system sleep, a debugger break), so the missed heartbeat says nothing about the
    /// watched thread: the call re-baselines as if a heartbeat had just been recorded.
    /// </para>
    /// </summary>
    public bool HasNewlyStalled(DateTimeOffset now)
    {
        lock (_lock)
        {
            DateTimeOffset? previousPoll = _lastPoll;
            _lastPoll = now;
            if (previousPoll != null && now - previousPoll.Value >= _stallThreshold)
            {
                _lastHeartbeat = now;
                _hasFiredForCurrentStall = false;
                return false;
            }

            if (_suspended || _hasFiredForCurrentStall || now - _lastHeartbeat < _stallThreshold)
            {
                return false;
            }

            _hasFiredForCurrentStall = true;
            return true;
        }
    }

    /// <summary>
    /// Suppresses stall detection for a known-long, synchronous operation on the watched thread
    /// (e.g. project load) that would otherwise starve the heartbeat and read as a false-positive
    /// freeze. Call <see cref="Resume"/> when the operation finishes.
    /// </summary>
    public void Suspend(DateTimeOffset now)
    {
        lock (_lock)
        {
            _suspended = true;
        }
    }

    /// <summary>
    /// Ends a suspension started by <see cref="Suspend"/> and re-baselines as if a heartbeat had
    /// just been recorded at <paramref name="now"/>. Re-baselining matters: without it, the real
    /// wall-clock time that elapsed while suspended would immediately count against the threshold
    /// the instant detection resumes, causing a false stall right after a long operation finishes.
    /// </summary>
    public void Resume(DateTimeOffset now)
    {
        lock (_lock)
        {
            _suspended = false;
            _lastHeartbeat = now;
            _hasFiredForCurrentStall = false;
        }
    }
}
