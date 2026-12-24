using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Gum.ProjectServices;

// GUM0056: a check that throws is one row, and every other check still runs.
public partial class HeadlessErrorChecker
{
    // Also run by ProjectErrorCheck, whose result only decides which files the project rows skip.
    internal const string ReferencedFilesCheck = "Referenced files";

    /// <summary>
    /// The <see cref="ErrorResult.ElementName"/> of a row that belongs to no element. A failed project check has it even
    /// when the check's own rows each name an element.
    /// </summary>
    public const string ProjectRowName = "(project)";

    /// <summary>
    /// Receives a description and the exception of a check that threw. A check that keeps failing the same way
    /// on the same element is passed once, until it works again. May be called from any thread.
    /// </summary>
    public Action<string, Exception>? LogFailedCheck { get; init; }

    // The failures already logged. The tool runs project checks on a worker thread while element checks run on the UI thread.
    private readonly ConcurrentDictionary<(string CheckName, string ElementName), string> _loggedFailures =
        new ConcurrentDictionary<(string CheckName, string ElementName), string>();

    /// <summary>
    /// Adds the rows of one check to <paramref name="errors"/>, or a single GUM0056 row when it throws. Every check runs through this.
    /// </summary>
    /// <param name="isPartial">True for one half of a check, whose success does not mean the check works again.</param>
    internal void RunCheck(List<ErrorResult> errors, string checkName, string elementName, Func<IEnumerable<ErrorResult>> check, bool isPartial = false)
    {
        int countBefore = errors.Count;
        try
        {
            errors.AddRange(check());
        }
        catch (Exception exception)
        {
            // A check that yields its rows can throw after some of them.
            errors.RemoveRange(countBefore, errors.Count - countBefore);
            string place = elementName == ProjectRowName ? "the project" : $"\"{elementName}\"";
            errors.Add(new ErrorResult
            {
                ElementName = elementName,
                Code = "GUM0056",
                Message = $"The \"{checkName}\" check failed on {place}, so its errors are not listed: {exception.GetType().Name}: {exception.Message}",
                Severity = ErrorSeverity.Error,
                CheckName = checkName,
                Details = new FailedCheckDetails { CheckName = checkName, ExceptionType = exception.GetType().Name }
            });
            LogOnce(checkName, elementName, $"Error check \"{checkName}\" failed on {place}", exception);
            return;
        }

        for (int i = countBefore; i < errors.Count; i++)
        {
            errors[i].CheckName = checkName;
        }
        if (!isPartial && !_loggedFailures.IsEmpty)
        {
            _loggedFailures.TryRemove((checkName, elementName), out _);
        }
    }

    private void LogOnce(string checkName, string elementName, string description, Exception exception)
    {
        string failure = exception.GetType().Name + exception.Message;
        (string, string) key = (checkName, elementName);
        if (_loggedFailures.TryGetValue(key, out string? logged) && logged == failure)
        {
            return;
        }
        _loggedFailures[key] = failure;
        LogFailedCheck?.Invoke(description, exception);
    }
}
