namespace Gum.Diagnostics;

/// <summary>What happened to the automatic crash report for an error, told to the user with the error.</summary>
public enum AutomaticReport
{
    /// <summary>No report was sent: crash reporting is off, or the user has not opted in.</summary>
    NotSent,

    /// <summary>A report was handed to the crash-report service.</summary>
    Sent,

    /// <summary>Sending the report threw.</summary>
    Failed,
}
