namespace Gum.ProjectServices;

/// <summary>
/// Represents a single error found during project error checking.
/// This is a plain data object with no UI framework dependencies.
/// </summary>
public class ErrorResult
{
    public string ElementName { get; set; }
    public string Message { get; set; }
    public ErrorSeverity Severity { get; set; }

    /// <summary>
    /// Stable error code for this result (e.g. <c>"GUM0001"</c>). When set, a tool
    /// can display the code alongside the message and resolve a help URL via
    /// <see cref="IErrorDocsRegistry"/>. Null for errors that have not yet been
    /// assigned a code.
    /// </summary>
    public string? Code { get; set; }

    /// <summary>
    /// Full path of the file on disk this error is about, when there is one (the on-disk spelling
    /// of a GUM0008 file). Lets a tool offer to show the file.
    /// </summary>
    public string? FilePath { get; set; }

    /// <summary>
    /// For GUM0002, the stale value and what the reference would set instead. Lets a tool offer to
    /// replace the value. Null for every other result.
    /// </summary>
    public VariableReferenceConflict? ReferenceConflict { get; set; }

    /// <summary>
    /// The values this result is about, as the <see cref="ErrorDetails"/> subclass for its <see cref="Code"/>.
    /// Read these instead of parsing <see cref="Message"/>, whose wording may change. Null for a code that
    /// carries no values.
    /// </summary>
    public ErrorDetails? Details { get; set; }

    /// <summary>
    /// The name of the check that gave this result, as in <see cref="FailedCheckDetails.CheckName"/>. Null for a
    /// result that did not come from <see cref="IHeadlessErrorChecker"/>, such as a load error.
    /// </summary>
    public string? CheckName { get; internal set; }

    public ErrorResult()
    {
        ElementName = string.Empty;
        Message = string.Empty;
        Severity = ErrorSeverity.Error;
    }
}

/// <summary>
/// Severity level for an error result.
/// </summary>
public enum ErrorSeverity
{
    Warning,
    Error
}
