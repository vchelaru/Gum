using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AmberIndex;
using Gum.DataTypes;

namespace Gum.ProjectServices;

/// <summary>
/// GUM0053: a token file the project lists that is missing, cannot be parsed, or has a token in error, such as an alias
/// to a token the file does not have after an outside edit (#9018). Rows reading the file report GUM0051 on their own.
/// </summary>
public static class DesignTokenFileErrors
{
    public const string Code = "GUM0053";

    /// <summary>A listed token file, read from the project on the UI thread so <see cref="Check"/> needs only the disk.</summary>
    public sealed record ListedFile(string Alias, string Path, string FullPath);

    /// <summary>A problem in a token file.</summary>
    /// <param name="TokenPath">The token in error; null when the problem is the whole file.</param>
    /// <param name="Line">The line of the problem; null when the file is missing or unreadable.</param>
    /// <param name="Problem">What is wrong, without the file name, as the token's row shows it.</param>
    /// <param name="Message">The problem with the file name and the token or line, as the Errors tab shows it.</param>
    public sealed record FileProblem(string? TokenPath, int? Line, string Problem, string Message);

    /// <summary>The project's listed token files, with full paths; none below the token file version or before a save.</summary>
    public static List<ListedFile> Prepare(GumProjectSave project)
    {
        if (!project.UsesDesignTokens || string.IsNullOrEmpty(project.FullFileName))
        {
            return new List<ListedFile>();
        }
        string directory = System.IO.Path.GetDirectoryName(project.FullFileName)!;
        return project.DesignTokenFiles
            .Where(file => !string.IsNullOrEmpty(file.Path))
            .Select(file => new ListedFile(file.Alias, file.Path, System.IO.Path.GetFullPath(System.IO.Path.Combine(directory, file.Path))))
            .ToList();
    }

    /// <summary>One row per missing or unreadable file, or per token in error in a file that loads.</summary>
    public static List<ErrorResult> Check(IEnumerable<ListedFile> files) =>
        files.SelectMany(file => Find(file.Path, file.FullPath).Select(problem => new ErrorResult
        {
            ElementName = file.Path,
            Message = problem.Message,
            Code = Code,
            Severity = ErrorSeverity.Warning,
            Details = new DesignTokenFileDetails { Alias = file.Alias, Path = file.Path, TokenPath = problem.TokenPath, Line = problem.Line },
        })).ToList();

    /// <summary>
    /// The problems of the token file at <paramref name="fullPath"/>: that it is missing or does not parse, else each token
    /// in error. <paramref name="path"/> is the path the messages name.
    /// </summary>
    public static List<FileProblem> Find(string path, string fullPath)
    {
        string name = System.IO.Path.GetFileName(path);
        if (!File.Exists(fullPath))
        {
            return new List<FileProblem> { new FileProblem(null, null, "The file was not found.", $"{name} was not found.") };
        }
        TokenDocument document;
        try
        {
            document = TokenDocument.LoadFile(fullPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new List<FileProblem> { new FileProblem(null, null, exception.Message, $"{name} could not be read: {exception.Message}") };
        }
        TokenError? loadError = document.Errors.FirstOrDefault(IsError);
        if (loadError != null)
        {
            // The file did not parse, so its tokens are not known: one problem for the file.
            return new List<FileProblem> { new FileProblem(null, loadError.Line, loadError.Message, $"{name}, line {loadError.Line}: {loadError.Message}") };
        }
        TokenSet set = new TokenSet();
        set.AddLayer(document);
        Dictionary<string, string> aliasTargets = set.GetTokens().Where(info => info.ReferencedPath != null)
            .GroupBy(info => info.Path).ToDictionary(group => group.Key, group => group.First().ReferencedPath!);
        return set.Errors.Where(IsError).Select(error =>
        {
            string? tokenPath = string.IsNullOrEmpty(error.Path) ? null : error.Path;
            string problem = error.Kind == TokenErrorKind.MissingAliasTarget && tokenPath != null && aliasTargets.TryGetValue(tokenPath, out string? target)
                ? $"{tokenPath.Substring(tokenPath.LastIndexOf('.') + 1)} points at {target}, which doesn't exist."
                : GumRuntime.DesignTokenFileSet.PlainMessage(error.Message);
            return new FileProblem(tokenPath, error.Line, problem, $"{name}, {tokenPath ?? "line " + error.Line}: {problem}");
        }).ToList();
    }

    private static bool IsError(TokenError error) => error.Severity == TokenErrorSeverity.Error;
}
