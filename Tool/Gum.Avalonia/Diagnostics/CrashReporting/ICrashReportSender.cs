using System;
using System.Collections.Generic;

namespace Gum.Avalonia.Diagnostics.CrashReporting;

/// <summary>Sends one crash report to the Gum developers. <see cref="SentryCrashReportSender"/> sends it to Sentry.</summary>
public interface ICrashReportSender
{
    /// <summary>
    /// Sends the exception. A fatal one is written to the offline cache before this returns, so it
    /// is sent at the next launch if the process ends first. May throw.
    /// </summary>
    void Send(Exception exception, string source, bool isFatal);

    /// <summary>
    /// Sends the text of a crash log from an earlier session that the user agreed to send at this
    /// launch; the exception itself ended with that process. May throw.
    /// </summary>
    void SendCrashLog(string log);

    /// <summary>
    /// Sends a report of a freeze from an earlier session with the freeze watchdog's
    /// <paramref name="files"/> (dump and recent steps) attached. Reads the files before returning. May throw.
    /// </summary>
    void SendFreeze(IReadOnlyList<string> files);
}
