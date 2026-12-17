using System;
using System.Collections.Generic;

namespace Gum.Diagnostics;

/// <summary>
/// Writes unhandled exceptions to log files under the user's Gum data folder and tells the user
/// where they are. The head wires the process-wide hooks to it; see <see cref="CrashReporter"/>.
/// </summary>
public interface ICrashReporter
{
    /// <summary>The folder the logs are written to.</summary>
    string DirectoryPath { get; }

    /// <summary>
    /// Logs an exception Gum survived (the UI thread, an unobserved task) and, for the first one in
    /// a session, tells the user where the log is. Returns the log's path, or null when none was
    /// written. Never throws.
    /// </summary>
    string? ReportRecoverable(Exception exception, string source);

    /// <summary>
    /// <see cref="ReportRecoverable(Exception, string)"/> for a caller that already tried to send an
    /// automatic report; the message tells the user what happened to it.
    /// </summary>
    string? ReportRecoverable(Exception exception, string source, AutomaticReport automaticReport);

    /// <summary>
    /// <see cref="ReportRecoverable(Exception, string)"/> for a user who chose to be asked at each
    /// error: the message asks whether to send a report, and <paramref name="send"/> runs only on yes.
    /// Errors after the first in a session are logged without asking, so they are not sent.
    /// </summary>
    string? ReportRecoverableAskingToSend(Exception exception, string source, Action send);

    /// <summary>
    /// Logs an exception Gum survived without telling the user, for faults outside Gum's control
    /// that don't affect it. Returns the log's path, or null when none was written. Never throws.
    /// </summary>
    string? LogRecoverable(Exception exception, string source);

    /// <summary>
    /// Logs an exception Gum survived and sends it when the user opted in to automatic reports,
    /// without telling the user, for an error already shown another way (the canvas draws its own).
    /// A user who chose Ask each time is not asked, so nothing is sent. Returns the log's path, or
    /// null when none was written. Never throws.
    /// </summary>
    string? ReportRecoverableSilently(Exception exception, string source);

    /// <summary>
    /// Sends the freeze watchdog's <paramref name="diagnosticFiles"/> from an earlier session when the
    /// user opted in to automatic reports, and returns what happened to the report. Never throws.
    /// </summary>
    AutomaticReport ReportFreeze(IReadOnlyList<string> diagnosticFiles);

    /// <summary>
    /// Logs an exception that is about to end the process. The user is told at the next launch by
    /// <see cref="PromptForPreviousCrash"/>. Returns the log's path, or null when none was written.
    /// Never throws.
    /// </summary>
    string? ReportFatal(Exception exception, string source);

    /// <summary>
    /// Saves what happened to the automatic report of the crash logged at <paramref name="logPath"/>,
    /// so <see cref="PromptForPreviousCrash"/> can tell the user. A log with no record counts as
    /// <see cref="AutomaticReport.NotSent"/>. Never throws.
    /// </summary>
    void RecordFatalAutomaticReport(string logPath, AutomaticReport automaticReport);

    /// <summary>
    /// Tells the user about logs from a crash that ended an earlier session, once: the logs then
    /// move to the Reported subfolder. Nothing is offered for sending.
    /// </summary>
    void PromptForPreviousCrash();

    /// <summary>
    /// <see cref="PromptForPreviousCrash"/> for a user who still chooses to be asked: a crash recorded
    /// as <see cref="AutomaticReport.AskUser"/> is offered for sending, and on yes
    /// <paramref name="sendCrashLog"/> gets each such log's text. A prompt that can't show sends nothing.
    /// </summary>
    void PromptForPreviousCrashAskingToSend(Action<string> sendCrashLog);
}
