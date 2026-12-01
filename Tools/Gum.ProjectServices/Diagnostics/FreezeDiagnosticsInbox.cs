using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Gum.Diagnostics;

/// <inheritdoc cref="IFreezeDiagnosticsInbox"/>
/// <remarks>
/// Each running instance holds its own sentinel file open exclusively (Windows still allows deletion) for its whole lifetime.
/// The OS releases that handle when the process dies, so a sentinel that can be opened exclusively
/// belongs to an instance that ended without <see cref="EndSessionCleanly"/>; one that cannot be
/// opened belongs to an instance that is still running. The plain <c>session-running</c> file older
/// versions wrote matches the same prefix and is judged the same way.
/// </remarks>
public sealed class FreezeDiagnosticsInbox : IFreezeDiagnosticsInbox
{
    private const string SentinelPrefix = "session-running";
    private const string SuppressFileName = "do-not-prompt";
    private const string ReportedFolderName = "Reported";

    private readonly string _suppressPath;
    // On Unix .NET takes an exclusive flock only for FileShare.None, and an open file can be deleted
    // without FileShare.Delete. Windows needs FileShare.Delete to delete a file this handle holds.
    private static readonly FileShare ExclusiveShare = OperatingSystem.IsWindows() ? FileShare.Delete : FileShare.None;

    private FileStream? _sentinel;

    public FreezeDiagnosticsInbox(string directory)
    {
        DirectoryPath = directory;
        _suppressPath = Path.Combine(directory, SuppressFileName);
    }

    /// <inheritdoc/>
    public string DirectoryPath { get; }

    /// <inheritdoc/>
    public string ReportedDirectoryPath => Path.Combine(DirectoryPath, ReportedFolderName);

    /// <inheritdoc/>
    public bool ArePromptsSuppressed => File.Exists(_suppressPath);

    /// <inheritdoc/>
    public bool BeginSession()
    {
        bool wasDirty = false;
        if (Directory.Exists(DirectoryPath))
        {
            foreach (string sentinel in Directory.GetFiles(DirectoryPath, SentinelPrefix + "*"))
            {
                if (TryDeleteAbandonedSentinel(sentinel))
                {
                    wasDirty = true;
                }
            }
        }

        ReleaseSessionLock();
        string ownSentinel = Path.Combine(DirectoryPath, SentinelPrefix + "-" + Guid.NewGuid().ToString("N"));
        BestEffortFile.TryRun(() =>
        {
            Directory.CreateDirectory(DirectoryPath);
            _sentinel = new FileStream(ownSentinel, FileMode.CreateNew, FileAccess.ReadWrite, ExclusiveShare);
        });
        return wasDirty;
    }

    /// <inheritdoc/>
    public void EndSessionCleanly()
    {
        if (_sentinel == null)
        {
            return;
        }

        // Deleted while still held, so no other instance can find it unlocked and read it as abandoned.
        string path = _sentinel.Name;
        BestEffortFile.TryRun(() => File.Delete(path));
        ReleaseSessionLock();
    }

    /// <summary>
    /// Closes this instance's sentinel without deleting it, which is what the OS does when the
    /// process dies. Tests use it to stand in for a crashed instance.
    /// </summary>
    internal void ReleaseSessionLock()
    {
        _sentinel?.Dispose();
        _sentinel = null;
    }

    /// <summary>
    /// Deletes <paramref name="sentinel"/> and returns true when no running instance holds it.
    /// </summary>
    private static bool TryDeleteAbandonedSentinel(string sentinel)
    {
        try
        {
            // Deleted while held so a second instance probing at the same moment cannot also claim it.
            using (new FileStream(sentinel, FileMode.Open, FileAccess.ReadWrite, ExclusiveShare))
            {
                File.Delete(sentinel);
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> GetUnreportedFiles()
    {
        if (!Directory.Exists(DirectoryPath))
        {
            return new List<string>();
        }

        return Directory.GetFiles(DirectoryPath)
            .Where(file => file != _suppressPath && !Path.GetFileName(file).StartsWith(SentinelPrefix, StringComparison.Ordinal))
            .ToList();
    }

    /// <inheritdoc/>
    public void MarkReported(IEnumerable<string> files)
    {
        string reportedFolder = ReportedDirectoryPath;
        Directory.CreateDirectory(reportedFolder);
        foreach (string file in files)
        {
            File.Move(file, Path.Combine(reportedFolder, Path.GetFileName(file)), overwrite: true);
        }
    }

    /// <inheritdoc/>
    public void SuppressPrompts()
    {
        Directory.CreateDirectory(DirectoryPath);
        File.WriteAllText(_suppressPath, "Delete this file to be prompted about new freeze diagnostics again.");
    }
}
