using System;
using System.Collections.Generic;
using Gum.Diagnostics;

namespace Gum.Avalonia.Diagnostics.CrashReporting;

/// <summary>
/// Wraps the local <see cref="ICrashReporter"/>: every call still writes the local log, and a
/// recoverable or fatal error is also sent when the user has opted in, or offered to them when they
/// chose Ask each time (a fatal one at the next launch). Errors logged without telling
/// the user (<see cref="LogRecoverable"/>) stay local. Never throws, since it runs in last-chance handlers.
/// </summary>
public class SentryCrashReporter : ICrashReporter
{
    /// <summary>
    /// The Sentry project's DSN (Settings > Client Keys), built into the binary; a DSN is public by
    /// design. Emptying it turns crash reporting off: Sentry is never started, the local reporter is
    /// not wrapped and the consent prompt never shows.
    /// </summary>
    public const string Dsn = "https://766918fc390377f81ba9f84db571b61c@o4512500395933696.ingest.us.sentry.io/4512500480999424";

    private readonly ICrashReporter _inner;
    private readonly ICrashReportSender _sender;
    private readonly Func<CrashReportingChoice?> _choice;

    /// <param name="inner">Writes the local logs.</param>
    /// <param name="sender">Sends a report.</param>
    /// <param name="choice">The user's crash-reporting answer, read at each report.</param>
    public SentryCrashReporter(ICrashReporter inner, ICrashReportSender sender, Func<CrashReportingChoice?> choice)
    {
        _inner = inner;
        _sender = sender;
        _choice = choice;
    }

    /// <summary>The local reporter wrapped in a <see cref="SentryCrashReporter"/>, or the local reporter itself when <paramref name="dsn"/> is empty.</summary>
    /// <param name="createSender">Starts Sentry; not called when <paramref name="dsn"/> is empty. If it throws, the local reporter is returned.</param>
    public static ICrashReporter Wrap(ICrashReporter inner, string dsn, Func<ICrashReportSender> createSender, Func<CrashReportingChoice?> choice)
    {
        if (string.IsNullOrWhiteSpace(dsn))
        {
            return inner;
        }

        try
        {
            return new SentryCrashReporter(inner, createSender(), choice);
        }
        catch (Exception exception)
        {
            // Gum starts without crash reports rather than not at all.
            inner.LogRecoverable(exception, "crash reporting startup");
            return inner;
        }
    }

    /// <inheritdoc/>
    public string DirectoryPath => _inner.DirectoryPath;

    /// <inheritdoc/>
    public string? ReportRecoverable(Exception exception, string source)
    {
        if (IsAskingEachTime())
        {
            return ReportRecoverableAskingToSend(exception, source, () => SendNow(exception, source, isFatal: false));
        }

        // Sent first: the inner reporter may show a modal, and a report should not wait on the user.
        AutomaticReport automaticReport = TrySend(exception, source, isFatal: false);
        return TryInner(() => _inner.ReportRecoverable(exception, source, automaticReport));
    }

    /// <summary>Forwards to the local reporter without sending: the caller already tried.</summary>
    public string? ReportRecoverable(Exception exception, string source, AutomaticReport automaticReport) =>
        TryInner(() => _inner.ReportRecoverable(exception, source, automaticReport));

    /// <summary>Forwards to the local reporter: the caller already decided to ask.</summary>
    public string? ReportRecoverableAskingToSend(Exception exception, string source, Action send) =>
        TryInner(() => _inner.ReportRecoverableAskingToSend(exception, source, send));

    /// <inheritdoc/>
    public string? LogRecoverable(Exception exception, string source) =>
        TryInner(() => _inner.LogRecoverable(exception, source));

    /// <inheritdoc/>
    public string? ReportRecoverableSilently(Exception exception, string source)
    {
        // Ask each time is not asked here: without a message there is no moment to ask, so it stays local.
        TrySend(exception, source, isFatal: false);
        return TryInner(() => _inner.ReportRecoverableSilently(exception, source));
    }

    /// <inheritdoc/>
    public AutomaticReport ReportFreeze(IReadOnlyList<string> diagnosticFiles)
    {
        try
        {
            if (_choice() != CrashReportingChoice.Send)
            {
                return AutomaticReport.NotSent;
            }

            _sender.SendFreeze(diagnosticFiles);
            return AutomaticReport.Sent;
        }
        catch
        {
            return AutomaticReport.Failed;
        }
    }

    /// <inheritdoc/>
    public string? ReportFatal(Exception exception, string source)
    {
        // Logged first, so the crash is on disk even if the send hangs or the process dies during it.
        string? path = TryInner(() => _inner.ReportFatal(exception, source));
        // A user who asked to be asked is asked at the next launch; a dying process can't show a prompt.
        AutomaticReport automaticReport = IsAskingEachTime() ? AutomaticReport.AskUser : TrySend(exception, source, isFatal: true);
        if (path != null)
        {
            RecordFatalAutomaticReport(path, automaticReport);
        }
        return path;
    }

    /// <inheritdoc/>
    public void RecordFatalAutomaticReport(string logPath, AutomaticReport automaticReport) => TryInner<object?>(() =>
    {
        _inner.RecordFatalAutomaticReport(logPath, automaticReport);
        return null;
    });

    /// <summary>A crash saved to ask about is offered only while the choice is still Ask each time.</summary>
    public void PromptForPreviousCrash() => TryInner<object?>(() =>
    {
        if (IsAskingEachTime())
        {
            _inner.PromptForPreviousCrashAskingToSend(_sender.SendCrashLog);
        }
        else
        {
            _inner.PromptForPreviousCrash();
        }
        return null;
    });

    /// <summary>Forwards to the local reporter: the caller already decided to ask.</summary>
    public void PromptForPreviousCrashAskingToSend(Action<string> sendCrashLog) => TryInner<object?>(() =>
    {
        _inner.PromptForPreviousCrashAskingToSend(sendCrashLog);
        return null;
    });

    private AutomaticReport TrySend(Exception exception, string source, bool isFatal)
    {
        try
        {
            if (_choice() != CrashReportingChoice.Send)
            {
                return AutomaticReport.NotSent;
            }
        }
        catch
        {
            return AutomaticReport.Failed;
        }

        return SendNow(exception, source, isFatal);
    }

    private AutomaticReport SendNow(Exception exception, string source, bool isFatal)
    {
        try
        {
            _sender.Send(exception, source, isFatal);
            return AutomaticReport.Sent;
        }
        catch
        {
            // A failed report must not take down the handler reporting the original error.
            return AutomaticReport.Failed;
        }
    }

    private bool IsAskingEachTime()
    {
        try
        {
            return _choice() == CrashReportingChoice.AskEachTime;
        }
        catch
        {
            return false;
        }
    }

    private static T? TryInner<T>(Func<T> call)
    {
        try
        {
            return call();
        }
        catch
        {
            return default;
        }
    }
}
