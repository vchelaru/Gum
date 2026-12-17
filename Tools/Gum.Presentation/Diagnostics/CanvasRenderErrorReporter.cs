using System;
using System.Collections.Generic;

namespace Gum.Diagnostics;

/// <summary>
/// Reports exceptions an editor canvas caught while drawing a frame. The canvas shows the error
/// itself and keeps redrawing, so the same error arrives every frame: each distinct error (its
/// type plus its throwing frame) is reported once per session, silently, through
/// <see cref="ICrashReporter.ReportRecoverableSilently"/>.
/// </summary>
public sealed class CanvasRenderErrorReporter
{
    /// <summary>The source every canvas render error is reported under, so it can be filtered in Sentry.</summary>
    public const string Source = "canvas render";

    private readonly ICrashReporter? _crashReporter;
    private readonly HashSet<string> _reportedKeys = new HashSet<string>();

    /// <param name="crashReporter">Null when the host has no crash reporter, which makes <see cref="Report"/> do nothing.</param>
    public CanvasRenderErrorReporter(ICrashReporter? crashReporter)
    {
        _crashReporter = crashReporter;
    }

    /// <summary>Reports <paramref name="exception"/> unless an error with the same type and throwing frame was reported already.</summary>
    public void Report(Exception exception)
    {
        if (_crashReporter == null || !_reportedKeys.Add(GetKey(exception)))
        {
            return;
        }

        _crashReporter.ReportRecoverableSilently(exception, Source);
    }

    // The message is left out: it can carry values (a size, a name) that differ between frames of one bug.
    // Framework frames are skipped: a throw helper (ThrowHelper, ThrowIfNull) is the top frame of many
    // unrelated Gum bugs, so the first frame outside System/Microsoft tells them apart.
    private static string GetKey(Exception exception)
    {
        string[] frames = (exception.StackTrace ?? string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? frame = Array.Find(frames, line => !IsFrameworkFrame(line)) ?? (frames.Length > 0 ? frames[0] : null);
        return exception.GetType().FullName + "|" + frame;
    }

    private static bool IsFrameworkFrame(string frame)
    {
        string method = frame.StartsWith("at ", StringComparison.Ordinal) ? frame.Substring(3) : frame;
        return method.StartsWith("System.", StringComparison.Ordinal) || method.StartsWith("Microsoft.", StringComparison.Ordinal);
    }
}
