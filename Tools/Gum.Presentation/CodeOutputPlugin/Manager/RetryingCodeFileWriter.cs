using Gum.ProjectServices.CodeGeneration;
using Gum.Services;
using System;
using System.Runtime.ExceptionServices;

namespace CodeOutputPlugin.Manager;

/// <summary>
/// Writes generated files through <see cref="IRetryService"/>, so a file an editor or antivirus
/// scanner briefly holds open is retried instead of failing the generation.
/// </summary>
public class RetryingCodeFileWriter : DirectCodeFileWriter
{
    private readonly IRetryService _retryService;

    public RetryingCodeFileWriter(IRetryService retryService, ICodeGenLogger logger) : base(logger)
    {
        _retryService = retryService;
    }

    /// <inheritdoc/>
    protected override void Attempt(string filePath, Action write)
    {
        // A read-only file or a folder Gum may not write to stays that way, and each retry blocks the UI thread.
        // A file another program has open throws IOException, which is retried.
        ExceptionDispatchInfo? refused = null;
        _retryService.TryMultipleTimes(() =>
        {
            try
            {
                write();
            }
            catch (UnauthorizedAccessException e)
            {
                refused = ExceptionDispatchInfo.Capture(e);
            }
        });
        refused?.Throw();
    }
}
