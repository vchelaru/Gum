namespace Gum.Avalonia.Diagnostics.CrashReporting;

/// <summary>The crash-report consent, kept in the per-user appsettings.json.</summary>
public class CrashReportingSettings
{
    /// <summary>True to send crash reports, false not to, null while the user has not been asked.</summary>
    public bool? SendCrashReports { get; set; }

    /// <summary>
    /// True to ask at each error whether to send its report. Saved beside <see cref="SendCrashReports"/>,
    /// which is false then, so a Gum from before this setting reads the answer as don't send.
    /// </summary>
    public bool AskEachTime { get; set; }
}

/// <summary>The user's answer to the crash-report consent.</summary>
public enum CrashReportingChoice
{
    /// <summary>Send every report.</summary>
    Send,
    /// <summary>Ask at each error.</summary>
    AskEachTime,
    /// <summary>Never send.</summary>
    DontSend,
}
