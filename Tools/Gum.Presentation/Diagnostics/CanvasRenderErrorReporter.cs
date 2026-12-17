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
    private static string GetKey(Exception exception)
    {
        string? stackTrace = exception.StackTrace;
        int lineEnd = stackTrace?.IndexOf('\n') ?? -1;
        string topFrame = lineEnd >= 0 ? stackTrace!.Substring(0, lineEnd) : stackTrace ?? string.Empty;
        return exception.GetType().FullName + "|" + topFrame.Trim();
    }
}
