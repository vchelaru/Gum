using Gum.ProjectServices.CodeGeneration;
using Gum.Services;
using System;
using System.IO;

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
        // Retrying blocks the UI thread, and a read-only file does not become writable by waiting.
        FileInfo file = new FileInfo(filePath);
        if (file.Exists && file.IsReadOnly)
        {
            write();
        }
        else
        {
            _retryService.TryMultipleTimes(write);
        }
    }
}
