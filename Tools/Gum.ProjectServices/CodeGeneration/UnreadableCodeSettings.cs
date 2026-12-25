using System;
using ToolsUtilities;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>An element's .codsj file that exists but cannot be read.</summary>
/// <param name="ElementName">The element the file belongs to.</param>
/// <param name="FilePath">The .codsj file.</param>
/// <param name="Reason">Why it could not be read.</param>
public record UnreadableCodeSettings(string ElementName, FilePath FilePath, string Reason)
{
    /// <summary>Error code for an unreadable element code settings file, registered in <see cref="ErrorDocsRegistry"/>.</summary>
    public const string ErrorCode = "GUM0058";

    /// <summary>Names the file and the reason.</summary>
    public string Message => $"The code settings file {FilePath.FullPath} could not be read: {Reason}";

    /// <summary>The GUM0058 row for this file.</summary>
    public ErrorResult ToError() => new ErrorResult
    {
        Code = ErrorCode,
        Severity = ErrorSeverity.Error,
        ElementName = ElementName,
        FilePath = FilePath.FullPath,
        Message = Message,
        Details = new UnreadableCodeSettingsDetails { FilePath = FilePath.FullPath, Reason = Reason }
    };
}

/// <summary>
/// Thrown when code generation needs the settings of an element whose .codsj cannot be read. Defaults would give
/// the element another namespace or file name, so no caller may use them in its place.
/// </summary>
public class UnreadableCodeSettingsException : Exception
{
    /// <summary>The file that could not be read.</summary>
    public UnreadableCodeSettings Settings { get; }

    /// <summary>Creates the exception for <paramref name="settings"/>.</summary>
    public UnreadableCodeSettingsException(UnreadableCodeSettings settings)
        : base(settings.Message)
    {
        Settings = settings;
    }
}
