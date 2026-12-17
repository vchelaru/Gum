using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Gum.Diagnostics;

/// <inheritdoc cref="ICrashReporter"/>
/// <remarks>
/// A survived error is written as <c>error-*.txt</c>; a fatal one as <c>crash-*.txt</c>, which stays
/// in the folder root until <see cref="PromptForPreviousCrash"/> has shown it. The user is told about
/// survived errors only once per session, so an error that repeats (every frame, say) can't bury
/// the tool in dialogs.
/// </remarks>
public sealed class CrashReporter : ICrashReporter
{
    /// <summary>The most log files one session writes, so an error repeating every frame can't fill the disk.</summary>
    public const int MaxLogFilesPerSession = 20;

    private const string RecoverablePrefix = "error-";
    private const string FatalPrefix = "crash-";
    private const string ReportedFolderName = "Reported";
    private const string IssuesUrl = "github.com/vchelaru/Gum/issues";
    private const string AutomaticReportLinePrefix = "Automatic report: ";

    private readonly string _toolVersion;
    private readonly Action<string> _notifyUser;
    private readonly Action<string, Action>? _askUser;
    private readonly object _lock;
    private int _logFilesWritten;
    private bool _hasNotifiedThisSession;

    /// <param name="directory">The folder the logs go to, normally <c>CrashLogs</c> under the user's Gum data folder.</param>
    /// <param name="toolVersion">The version written at the top of every log.</param>
    /// <param name="notifyUser">Shows a message to the user. May be called from any thread.</param>
    /// <param name="askUser">
    /// Shows a message asking whether to send a report, and calls its action on yes. May be called
    /// from any thread. Null when there is no way to ask, which counts as no.
    /// </param>
    public CrashReporter(string directory, string toolVersion, Action<string> notifyUser,
        Action<string, Action>? askUser = null)
    {
        DirectoryPath = directory;
        _toolVersion = toolVersion;
        _notifyUser = notifyUser;
        _askUser = askUser;
        _lock = new object();
    }

    /// <inheritdoc/>
    public string DirectoryPath { get; }

    /// <inheritdoc/>
    public string? ReportRecoverable(Exception exception, string source) =>
        ReportRecoverable(exception, source, AutomaticReport.NotSent);

    /// <inheritdoc/>
    public string? ReportRecoverable(Exception exception, string source, AutomaticReport automaticReport) =>
        ReportRecoverable(exception, source, automaticReport, send: null);

    /// <inheritdoc/>
    public string? ReportRecoverableAskingToSend(Exception exception, string source, Action send) =>
        ReportRecoverable(exception, source, AutomaticReport.NotSent, send);

    private string? ReportRecoverable(Exception exception, string source, AutomaticReport automaticReport, Action? send)
    {
        string? logPath;
        bool shouldNotify;
        lock (_lock)
        {
            logPath = TryWriteLog(RecoverablePrefix, exception, source, ignoreCap: false);
            shouldNotify = !_hasNotifiedThisSession;
            _hasNotifiedThisSession = true;
        }

        if (shouldNotify)
        {
            string where = logPath != null
                ? "Details were saved to:\n" + logPath
                : "The details could not be saved: " + exception.Message;
            string intro = "Gum hit an unexpected error and kept running. If something looks wrong, restart Gum.\n\n" + where + "\n\n";
            const string furtherErrors = "Further errors this session are saved to the same folder without this message.";
            if (send != null && _askUser != null)
            {
                TryAsk(_askUser, intro + furtherErrors + "\n\n" + AskToSendQuestion("error"), send);
            }
            else
            {
                TryNotify(intro + DescribeAutomaticReport(automaticReport) + " " + furtherErrors);
            }
        }

        return logPath;
    }

    /// <inheritdoc/>
    public string? LogRecoverable(Exception exception, string source)
    {
        lock (_lock)
        {
            return TryWriteLog(RecoverablePrefix, exception, source, ignoreCap: false);
        }
    }

    /// <inheritdoc/>
    /// <remarks>This reporter sends nothing, so it only logs.</remarks>
    public string? ReportRecoverableSilently(Exception exception, string source) => LogRecoverable(exception, source);

    /// <inheritdoc/>
    /// <remarks>This reporter sends nothing.</remarks>
    public AutomaticReport ReportFreeze(IReadOnlyList<string> diagnosticFiles) => AutomaticReport.NotSent;

    /// <inheritdoc/>
    public string? ReportFatal(Exception exception, string source)
    {
        lock (_lock)
        {
            // The crash itself matters more than the errors before it, so it ignores the session cap.
            return TryWriteLog(FatalPrefix, exception, source, ignoreCap: true);
        }
    }

    /// <inheritdoc/>
    public void RecordFatalAutomaticReport(string logPath, AutomaticReport automaticReport)
    {
        try
        {
            File.AppendAllText(logPath, Environment.NewLine + AutomaticReportLinePrefix + automaticReport + Environment.NewLine);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine("Could not record the automatic report: " + exception);
        }
    }

    /// <inheritdoc/>
    public void PromptForPreviousCrash() => PromptForPreviousCrash(sendCrashLog: null);

    /// <inheritdoc/>
    public void PromptForPreviousCrashAskingToSend(Action<string> sendCrashLog) => PromptForPreviousCrash(sendCrashLog);

    private void PromptForPreviousCrash(Action<string>? sendCrashLog)
    {
        List<string> reportedPaths = new List<string>();
        try
        {
            if (!Directory.Exists(DirectoryPath))
            {
                return;
            }

            string[] crashLogs = Directory.GetFiles(DirectoryPath, FatalPrefix + "*.txt");
            if (crashLogs.Length == 0)
            {
                return;
            }

            string reportedFolder = Path.Combine(DirectoryPath, ReportedFolderName);
            Directory.CreateDirectory(reportedFolder);
            foreach (string crashLog in crashLogs)
            {
                string reportedPath = Path.Combine(reportedFolder, Path.GetFileName(crashLog));
                File.Move(crashLog, reportedPath, overwrite: true);
                reportedPaths.Add(reportedPath);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Could not read crash logs: " + exception);
            return;
        }

        string intro = "Gum closed unexpectedly last time. Details were saved to:\n" + string.Join("\n", reportedPaths) + "\n\n";
        List<AutomaticReport> reports = reportedPaths.ConvertAll(ReadAutomaticReport);
        List<string> pathsToAskAbout = new List<string>();
        for (int i = 0; i < reportedPaths.Count; i++)
        {
            if (reports[i] == AutomaticReport.AskUser)
            {
                pathsToAskAbout.Add(reportedPaths[i]);
            }
        }

        if (pathsToAskAbout.Count > 0 && _askUser != null && sendCrashLog != null)
        {
            TryAsk(_askUser, intro + AskToSendQuestion("crash"), () => pathsToAskAbout.ForEach(path => TrySendCrashLog(sendCrashLog, path)));
        }
        else
        {
            TryNotify(intro + DescribePreviousCrashReport(reports));
        }
    }

    private static string AskToSendQuestion(string what) =>
        "Send a report of this " + what + " to the Gum developers? Your project files are never sent.";

    // Runs after the user agreed, outside any handler, but a failed send must still not take Gum down.
    private static void TrySendCrashLog(Action<string> sendCrashLog, string logPath)
    {
        try
        {
            sendCrashLog(File.ReadAllText(logPath));
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine("Could not send the crash log: " + exception);
        }
    }

    // A prompt that can't show counts as no: nothing is sent.
    private static void TryAsk(Action<string, Action> askUser, string message, Action send)
    {
        try
        {
            askUser(message, send);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine("Could not ask about the error report: " + exception);
        }
    }

    // Every crash must have been sent for the user to be let off; one failure is worth saying.
    private static string DescribePreviousCrashReport(List<AutomaticReport> reports)
    {
        AutomaticReport combined =
            reports.TrueForAll(report => report == AutomaticReport.Sent) ? AutomaticReport.Sent
            : reports.Contains(AutomaticReport.Failed) ? AutomaticReport.Failed
            : AutomaticReport.NotSent;
        return combined == AutomaticReport.NotSent
            ? "Please attach them to a GitHub issue at " + IssuesUrl + "."
            : DescribeAutomaticReport(combined);
    }

    // The record is the log's last non-empty line, appended after the send. Only that line counts, so
    // an exception message that happens to contain the prefix is not read as a record. A log from
    // before records existed, or from a process that died during the send, has none.
    private static AutomaticReport ReadAutomaticReport(string logPath)
    {
        AutomaticReport report = AutomaticReport.NotSent;
        try
        {
            string? lastLine = null;
            foreach (string line in File.ReadLines(logPath))
            {
                if (line.Length > 0)
                {
                    lastLine = line;
                }
            }

            if (lastLine != null &&
                lastLine.StartsWith(AutomaticReportLinePrefix, StringComparison.Ordinal) &&
                Enum.TryParse(lastLine.Substring(AutomaticReportLinePrefix.Length), out AutomaticReport recorded))
            {
                report = recorded;
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Could not read the crash log: " + exception);
        }

        return report;
    }

    // A sent report needs nothing from the user; otherwise the log is the only way the error reaches the developers.
    private static string DescribeAutomaticReport(AutomaticReport automaticReport) => automaticReport switch
    {
        AutomaticReport.Sent => "A report was sent to the Gum developers automatically.",
        AutomaticReport.Failed => "The automatic report to the Gum developers could not be sent. " +
            "Please attach the details to a GitHub issue at " + IssuesUrl + ".",
        _ => "No report was sent to the Gum developers automatically. " +
            "Please attach the details to a GitHub issue at " + IssuesUrl + ".",
    };

    private string? TryWriteLog(string prefix, Exception exception, string source, bool ignoreCap)
    {
        Console.Error.WriteLine($"Unhandled exception ({source}): {exception}");
        ToolLog.WriteException(source, exception);
        if (!ignoreCap && _logFilesWritten >= MaxLogFilesPerSession)
        {
            return null;
        }

        try
        {
            Directory.CreateDirectory(DirectoryPath);
            DateTime now = DateTime.Now;
            string path = GetUnusedPath(prefix + now.ToString("yyyyMMdd-HHmmss-fff"));
            StringBuilder log = new StringBuilder();
            log.AppendLine("Gum version: " + _toolVersion);
            log.AppendLine("Time: " + now.ToString("o"));
            log.AppendLine("Source: " + source);
            log.AppendLine("OS: " + RuntimeInformation.OSDescription + " (" + RuntimeInformation.OSArchitecture + ")");
            log.AppendLine(".NET: " + RuntimeInformation.FrameworkDescription);
            log.AppendLine();
            log.AppendLine(exception.ToString());
            File.WriteAllText(path, log.ToString());
            _logFilesWritten++;
            return path;
        }
        catch (Exception writeException) when (writeException is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Could not write the crash log: " + writeException);
            return null;
        }
    }

    private string GetUnusedPath(string baseName)
    {
        string path = Path.Combine(DirectoryPath, baseName + ".txt");
        for (int suffix = 2; File.Exists(path); suffix++)
        {
            path = Path.Combine(DirectoryPath, baseName + "-" + suffix + ".txt");
        }
        return path;
    }

    // Reporting runs inside the process's last-chance handlers, so a failure to show the message
    // must not become a second unhandled exception.
    private void TryNotify(string message)
    {
        try
        {
            _notifyUser(message);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine("Could not show the error message: " + exception);
        }
    }
}
