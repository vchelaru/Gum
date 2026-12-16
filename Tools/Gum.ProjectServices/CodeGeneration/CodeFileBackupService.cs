using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using ToolsUtilities;

namespace Gum.ProjectServices.CodeGeneration;

/// <summary>What started the change a <see cref="CodeFileBackup"/> was made for.</summary>
public enum CodeFileBackupOrigin
{
    /// <summary>The Content menu's Migrate Code Files. Restore Last Code File Migration undoes it.</summary>
    MigrateCommand,

    /// <summary>
    /// A Code tab settings edit. Restoring only the files would leave them out of step with the
    /// setting, so the undo is changing the setting back, and Restore skips these.
    /// </summary>
    SettingsChange,

    /// <summary>
    /// Written by a Gum version that did not record the origin. Settings edits made backups then too,
    /// so Restore skips these rather than risk undoing one.
    /// </summary>
    Unknown,
}

/// <summary>A backup made before a code file migration: its folder and what it holds.</summary>
public class CodeFileBackup
{
    private readonly List<CodeFileCreatedEntry> _createdFiles;

    /// <summary>The backup's own folder under the backup root.</summary>
    public string Folder { get; }

    /// <summary>What started the change. A backup written before this was recorded reads as <see cref="CodeFileBackupOrigin.Unknown"/>.</summary>
    public CodeFileBackupOrigin Origin { get; }

    /// <summary>The project the backup was made for.</summary>
    public FilePath ProjectFile { get; }

    /// <summary>The files backed up, by original path.</summary>
    public IReadOnlyList<CodeFileBackupEntry> Entries { get; }

    /// <summary>Files the migration wrote after the backup, which Restore removes.</summary>
    public IReadOnlyList<CodeFileCreatedEntry> CreatedFiles => _createdFiles;

    /// <summary>
    /// Whether <see cref="CodeFileBackupService.Restore"/> already undid this backup, including a
    /// migration's own rollback after it stopped. A restore left for the user's hand, or cut short by
    /// an IO error, doesn't count. The copies stay; Restore Last skips it.
    /// </summary>
    public bool IsRestored { get; internal set; }

    public CodeFileBackup(string folder, FilePath projectFile, IReadOnlyList<CodeFileBackupEntry> entries,
        IEnumerable<CodeFileCreatedEntry> createdFiles, CodeFileBackupOrigin origin, bool isRestored = false)
    {
        Folder = folder;
        Origin = origin;
        ProjectFile = projectFile;
        Entries = entries;
        _createdFiles = createdFiles.ToList();
        IsRestored = isRestored;
    }

    internal void AddCreatedFile(CodeFileCreatedEntry entry) => _createdFiles.Add(entry);
}

/// <summary>One backed-up file.</summary>
public class CodeFileBackupEntry
{
    /// <summary>Where the file was, and where Restore puts it back.</summary>
    public FilePath OriginalPath { get; }

    /// <summary>The copy's file name inside the backup folder.</summary>
    public string BackupFileName { get; }

    /// <summary>SHA-256 of the file's content when it was backed up.</summary>
    public string Sha256 { get; }

    public CodeFileBackupEntry(FilePath originalPath, string backupFileName, string sha256)
    {
        OriginalPath = originalPath;
        BackupFileName = backupFileName;
        Sha256 = sha256;
    }
}

/// <summary>A file the migration wrote, with the content it wrote.</summary>
public class CodeFileCreatedEntry
{
    /// <summary>Where the migration wrote it.</summary>
    public FilePath Path { get; }

    /// <summary>SHA-256 of the content the migration wrote; anything else means the user edited it since.</summary>
    public string Sha256 { get; }

    /// <summary>
    /// The backed-up file this was written from: a move's source, or <see cref="Path"/> itself for a
    /// rewrite in place. Null in manifests written before it was recorded.
    /// </summary>
    public FilePath? Source { get; }

    public CodeFileCreatedEntry(FilePath path, string sha256, FilePath? source = null)
    {
        Path = path;
        Sha256 = sha256;
        Source = source;
    }
}

/// <summary>What a <see cref="CodeFileBackupService.Restore"/> did. Each file appears in one list at most.</summary>
public class CodeFileRestoreResult
{
    /// <summary>Files now back to their pre-migration state: restored, already restored, or a created file removed.</summary>
    public IReadOnlyList<FilePath> Restored { get; }

    /// <summary>
    /// Files that hold something else now, or are gone (those are also in <see cref="Missing"/>).
    /// Left as they are, along with the original they replaced.
    /// </summary>
    public IReadOnlyList<FilePath> SkippedBecauseChanged { get; }

    /// <summary>Files the migration wrote that were moved or deleted since. The originals they replaced stay out.</summary>
    public IReadOnlyList<FilePath> Missing { get; }

    /// <summary>Files an IO error (a locked file, a blocked folder) kept from being put back or removed.</summary>
    public IReadOnlyList<FilePath> CouldNotRestore { get; }

    /// <summary>
    /// The backup's manifest doesn't record which original each written file came from, and some of
    /// them changed, so nothing was removed or put back. The user restores from the backup folder by hand.
    /// </summary>
    public bool NeedsManualRestore { get; }

    public CodeFileRestoreResult(IReadOnlyList<FilePath> restored, IReadOnlyList<FilePath> skippedBecauseChanged,
        IReadOnlyList<FilePath> couldNotRestore, IReadOnlyList<FilePath> missing, bool needsManualRestore)
    {
        Restored = restored;
        SkippedBecauseChanged = skippedBecauseChanged;
        CouldNotRestore = couldNotRestore;
        Missing = missing;
        NeedsManualRestore = needsManualRestore;
    }

    /// <summary>How a change that stopped partway ends, after this restore undid it.</summary>
    public string DescribeRollback() => CouldNotRestore.Count == 0
        ? " Every file was put back as it was."
        : " These files could not be put back: " + string.Join(", ", CouldNotRestore.Select(file => file.FullPath)) + ".";
}

/// <summary>
/// Backs up the code files a migration is about to touch, outside the repo, and restores them.
/// Each backup is a folder under <c>&lt;backup root&gt;/&lt;project key&gt;/</c> holding the copies
/// and a <c>manifest.json</c>; only the newest <see cref="MaxBackupsPerProject"/> per project and origin are kept.
/// The manifest is rewritten before every <see cref="WriteCreatedFile"/> changes a file, so a migration that stops
/// partway (an error, a crash) still leaves a backup that Restore can fully undo.
/// </summary>
public class CodeFileBackupService
{
    /// <summary>How many backups of each origin a project keeps; creating one more deletes the oldest of that origin.</summary>
    public const int MaxBackupsPerProject = 10;

    private const string ManifestFileName = "manifest.json";

    private readonly string _backupRoot;
    private readonly Func<DateTime> _utcNow;
    private readonly Action<string, byte[]> _writeAllBytes;

    /// <param name="backupRoot">The folder all projects' backups live under, outside any repo (the tool passes one under its app data).</param>
    /// <param name="utcNow">The clock; a backup folder is named for its creation time.</param>
    /// <param name="writeAllBytes">Writes a file's bytes; tests pass one that stops partway. Defaults to <see cref="File.WriteAllBytes(string, byte[])"/>.</param>
    public CodeFileBackupService(string backupRoot, Func<DateTime> utcNow, Action<string, byte[]>? writeAllBytes = null)
    {
        _backupRoot = backupRoot;
        _utcNow = utcNow;
        _writeAllBytes = writeAllBytes ?? File.WriteAllBytes;
    }

    /// <summary>
    /// Copies <paramref name="files"/> into a new backup for <paramref name="projectFile"/>, then
    /// deletes that project's backups beyond the newest <see cref="MaxBackupsPerProject"/> of each origin.
    /// </summary>
    public CodeFileBackup Create(FilePath projectFile, IReadOnlyList<FilePath> files,
        CodeFileBackupOrigin origin)
    {
        string projectFolder = GetProjectFolder(projectFile);
        string folder = CreateUniqueFolder(projectFolder, _utcNow().ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture));

        List<CodeFileBackupEntry> entries = new List<CodeFileBackupEntry>();
        for (int i = 0; i < files.Count; i++)
        {
            // Numbered, so two files with the same name from different folders can't collide.
            string backupFileName = i + Path.GetExtension(files[i].FullPath);
            File.Copy(files[i].FullPath, Path.Combine(folder, backupFileName));
            entries.Add(new CodeFileBackupEntry(files[i], backupFileName, HashFile(files[i].FullPath)));
        }

        CodeFileBackup backup = new CodeFileBackup(folder, projectFile, entries, Array.Empty<CodeFileCreatedEntry>(), origin);
        WriteManifest(backup);

        // Per origin, so settings edits can't push out the Migrate Code Files backups Restore uses.
        IEnumerable<CodeFileBackup> beyondLimit = List(projectFile)
            .GroupBy(existing => existing.Origin)
            .SelectMany(group => group.Skip(MaxBackupsPerProject));
        foreach (CodeFileBackup old in beyondLimit)
        {
            Directory.Delete(old.Folder, recursive: true);
        }

        return backup;
    }

    /// <summary>
    /// Records that the migration wrote <paramref name="file"/>, with its current content, so
    /// Restore removes it unless it was edited afterwards. A write that stops partway goes unrecorded; use <see cref="WriteCreatedFile"/>.
    /// <paramref name="source"/> is the backed-up file it was written from: a move's source, or
    /// <paramref name="file"/> for a rewrite in place. While <paramref name="file"/> is edited or gone,
    /// Restore leaves the source out too, so the code never ends up in both places.
    /// </summary>
    public void AddCreatedFile(CodeFileBackup backup, FilePath file, FilePath? source = null)
    {
        backup.AddCreatedFile(new CodeFileCreatedEntry(file, HashFile(file.FullPath), source));
        WriteManifest(backup);
    }

    /// <summary>
    /// Writes <paramref name="content"/> to <paramref name="file"/> for the change <paramref name="backup"/>
    /// was made for, recorded as <see cref="AddCreatedFile"/> does but before <paramref name="file"/> changes,
    /// with the hash of <paramref name="content"/>. The content goes to a file beside it that is then moved
    /// over it, so a write that stops partway leaves <paramref name="file"/> as it was, never half-written.
    /// </summary>
    public void WriteCreatedFile(CodeFileBackup backup, FilePath file, byte[] content, FilePath source)
    {
        string staged = file.FullPath + ".gumtmp";
        if (File.Exists(file.FullPath))
        {
            // A read-only file refuses a write, but on Unix a move replaces it anyway, so open it the way a write would.
            File.Open(file.FullPath, FileMode.Open, FileAccess.Write, FileShare.Read).Dispose();
        }
        try
        {
            _writeAllBytes(staged, content);
            backup.AddCreatedFile(new CodeFileCreatedEntry(file, Convert.ToHexString(SHA256.HashData(content)), source));
            WriteManifest(backup);
            File.Move(staged, file.FullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(staged))
            {
                File.Delete(staged);
            }
        }
    }

    /// <summary><paramref name="projectFile"/>'s backups, newest first. A backup whose manifest can't be read is left out.</summary>
    public IReadOnlyList<CodeFileBackup> List(FilePath projectFile)
    {
        string projectFolder = GetProjectFolder(projectFile);
        if (!Directory.Exists(projectFolder))
        {
            return Array.Empty<CodeFileBackup>();
        }

        List<CodeFileBackup> backups = new List<CodeFileBackup>();
        foreach (string folder in Directory.GetDirectories(projectFolder).OrderByDescending(path => path, StringComparer.Ordinal))
        {
            CodeFileBackup? backup = TryReadBackup(folder);
            if (backup != null)
            {
                backups.Add(backup);
            }
        }
        return backups;
    }

    /// <summary>
    /// Undoes the migration: removes each file it created, then copies each backed-up file back to
    /// its original path. A created file that was edited, moved or deleted since is left as it is and
    /// reported, and so are the originals it was written from, so the code never ends up in two
    /// places. Something new at an original path is left too. An IO error on one file is reported
    /// and the rest still restore. A manifest that doesn't record each created file's source can't
    /// pair them, so unless every created file is unchanged and every original's path is empty or
    /// unchanged, nothing is removed or put back and the result asks for a restore by hand. Created
    /// files go first because a move can replace a backed-up stub at the same path.
    /// </summary>
    public CodeFileRestoreResult Restore(CodeFileBackup backup)
    {
        List<FilePath> restored = new List<FilePath>();
        List<FilePath> skipped = new List<FilePath>();
        List<FilePath> missing = new List<FilePath>();
        List<FilePath> couldNotRestore = new List<FilePath>();

        Dictionary<CodeFileCreatedEntry, CreatedFileState> states = new Dictionary<CodeFileCreatedEntry, CreatedFileState>();
        foreach (CodeFileCreatedEntry created in backup.CreatedFiles)
        {
            try
            {
                states[created] = GetState(created, GetOriginals(backup, created));
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                states[created] = CreatedFileState.Unreadable;
            }
        }

        // Without a recorded source, a kept file can't be paired with the original it came from, so
        // removing or putting back anything could lose code or declare a class twice.
        // So it undoes such a backup only when every created file is unchanged and every original's
        // path is empty or still holds its backed-up content.
        bool needsManualRestore = backup.CreatedFiles.Any(created => created.Source == null) &&
            (states.Values.Any(state => !IsUndoable(state)) ||
             backup.Entries.Any(entry => !backup.CreatedFiles.Any(created => created.Path == entry.OriginalPath) && HoldsSomethingElseSafely(entry)));

        // A unit is the created files and the originals they were written from, undone together. A
        // manifest without sources can't pair them, so its whole backup is one unit.
        List<RestoreUnit> units = backup.CreatedFiles.Any(created => created.Source == null)
            ? new List<RestoreUnit> { new RestoreUnit(backup.CreatedFiles.ToList(), backup.Entries.ToList()) }
            : backup.CreatedFiles.Select(created => new RestoreUnit(new List<CodeFileCreatedEntry> { created }, GetOriginals(backup, created))).ToList();
        HashSet<FilePath> inAUnit = units.SelectMany(unit => unit.Originals).Select(entry => entry.OriginalPath).ToHashSet();

        foreach (RestoreUnit unit in units)
        {
            List<CodeFileCreatedEntry> kept = unit.Created
                .Where(created => !IsUndoable(states[created]))
                .ToList();
            foreach (CodeFileCreatedEntry created in kept)
            {
                switch (states[created])
                {
                    case CreatedFileState.Missing:
                        AddOnce(skipped, created.Path);
                        AddOnce(missing, created.Path);
                        break;
                    case CreatedFileState.Unreadable:
                        AddOnce(couldNotRestore, created.Path);
                        break;
                    default:
                        AddOnce(skipped, created.Path);
                        break;
                }
            }

            // A kept file keeps its originals out, so the code never ends up in two places.
            if (kept.Count > 0 || needsManualRestore)
            {
                continue;
            }

            List<FilePath> failed = Undo(backup, unit, states);
            if (failed.Count > 0)
            {
                failed.ForEach(file => AddOnce(couldNotRestore, file));
                continue;
            }
            foreach (CodeFileCreatedEntry created in unit.Created.Where(created => states[created] == CreatedFileState.Removable))
            {
                // An original at the same path is counted as the original.
                if (!unit.Originals.Any(entry => entry.OriginalPath == created.Path))
                {
                    AddOnce(restored, created.Path);
                }
            }
            foreach (CodeFileBackupEntry entry in unit.Originals)
            {
                AddOnce(restored, entry.OriginalPath);
            }
        }

        foreach (CodeFileBackupEntry entry in backup.Entries)
        {
            if (restored.Contains(entry.OriginalPath) || couldNotRestore.Contains(entry.OriginalPath))
            {
                continue;
            }
            string original = entry.OriginalPath.FullPath;
            try
            {
                if (File.Exists(original))
                {
                    if (HashFile(original) == entry.Sha256)
                    {
                        AddOnce(restored, entry.OriginalPath);
                    }
                    else
                    {
                        AddOnce(skipped, entry.OriginalPath);
                    }
                }
                else if (!needsManualRestore && !inAUnit.Contains(entry.OriginalPath))
                {
                    // Nothing the migration wrote holds this file's code, so putting it back can't duplicate it.
                    CopyBack(backup, entry, overwrite: false);
                    AddOnce(restored, entry.OriginalPath);
                }
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                AddOnce(couldNotRestore, entry.OriginalPath);
            }
        }

        // A restore left for the user's hand, or one an IO error cut short, stays on offer so Restore
        // Last can retry it instead of restoring an older backup on top of a migration never undone.
        if (!needsManualRestore && couldNotRestore.Count == 0)
        {
            // The files are back either way; failing to record that only means Restore Last offers it again.
            backup.IsRestored = true;
            try
            {
                WriteManifest(backup);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                backup.IsRestored = false;
            }
        }

        return new CodeFileRestoreResult(restored, skipped, couldNotRestore, missing, needsManualRestore);
    }

    private sealed class RestoreUnit
    {
        public List<CodeFileCreatedEntry> Created { get; }
        public List<CodeFileBackupEntry> Originals { get; }

        public RestoreUnit(List<CodeFileCreatedEntry> created, List<CodeFileBackupEntry> originals)
        {
            Created = created;
            Originals = originals;
        }
    }

    // Copies the unit's missing originals back first, then removes (or, at an original's own path,
    // overwrites) its created files. If a step fails, the steps already taken are undone, so the
    // code is never in two places or only in the backup. If undoing a step fails too, undoing stops
    // and every file stays as it is. Returns the files to report: none on success, the failed one,
    // or every original and written file of the unit when undoing stopped.
    private static List<FilePath> Undo(CodeFileBackup backup, RestoreUnit unit, Dictionary<CodeFileCreatedEntry, CreatedFileState> states)
    {
        Stack<Action> rollback = new Stack<Action>();
        FilePath? current = null;
        try
        {
            foreach (CodeFileBackupEntry entry in unit.Originals.Where(entry => !unit.Created.Any(created => created.Path == entry.OriginalPath)))
            {
                current = entry.OriginalPath;
                string original = entry.OriginalPath.FullPath;
                if (!File.Exists(original))
                {
                    CopyBack(backup, entry, overwrite: false);
                    rollback.Push(() => File.Delete(original));
                }
            }

            foreach (CodeFileCreatedEntry created in unit.Created.Where(created => states[created] == CreatedFileState.Removable))
            {
                current = created.Path;
                string path = created.Path.FullPath;
                byte[] written = File.ReadAllBytes(path);
                CodeFileBackupEntry? atSamePath = unit.Originals.FirstOrDefault(entry => entry.OriginalPath == created.Path);
                if (atSamePath != null)
                {
                    CopyBack(backup, atSamePath, overwrite: true);
                }
                else
                {
                    File.Delete(path);
                }
                rollback.Push(() => File.WriteAllBytes(path, written));
            }

            // Nothing to remove, but the stub a move was replacing goes back.
            foreach (CodeFileCreatedEntry created in unit.Created.Where(created => states[created] == CreatedFileState.NeverWritten))
            {
                current = created.Path;
                string path = created.Path.FullPath;
                CodeFileBackupEntry? atSamePath = unit.Originals.FirstOrDefault(entry => entry.OriginalPath == created.Path);
                if (atSamePath != null)
                {
                    CopyBack(backup, atSamePath, overwrite: false);
                    rollback.Push(() => File.Delete(path));
                }
            }
            return new List<FilePath>();
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            while (rollback.Count > 0)
            {
                try
                {
                    rollback.Pop()();
                }
                catch (Exception undoException) when (undoException is IOException || undoException is UnauthorizedAccessException)
                {
                    // Undoing more could remove the only copy of code a failed step left in place, so
                    // every file stays as it is for the user to sort out from the backup.
                    return unit.Originals.Select(entry => entry.OriginalPath).Concat(unit.Created.Select(created => created.Path)).Distinct().ToList();
                }
            }
            return new List<FilePath> { current! };
        }
    }

    private static void CopyBack(CodeFileBackup backup, CodeFileBackupEntry entry, bool overwrite)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(entry.OriginalPath.FullPath)!);
        File.Copy(Path.Combine(backup.Folder, entry.BackupFileName), entry.OriginalPath.FullPath, overwrite);
    }

    private enum CreatedFileState
    {
        /// <summary>Exactly what the migration wrote, and nothing new took its original's place.</summary>
        Removable,
        /// <summary>Holds the backed-up content of the original at its own path.</summary>
        AlreadyRestored,
        Edited,
        /// <summary>Moved or deleted since: wherever it went, its code is still in the project.</summary>
        Missing,
        /// <summary>Its original's path holds something new, so the original can't come back.</summary>
        SourceTaken,
        /// <summary>An IO error (a locked file) kept it from being read or removed.</summary>
        Unreadable,
        /// <summary>Recorded, but the write never reached it: absent while its move's source is intact.</summary>
        NeverWritten,
    }

    private static bool IsUndoable(CreatedFileState state) =>
        state == CreatedFileState.Removable || state == CreatedFileState.AlreadyRestored || state == CreatedFileState.NeverWritten;

    private static CreatedFileState GetState(CodeFileCreatedEntry created, List<CodeFileBackupEntry> originals)
    {
        string path = created.Path.FullPath;
        if (!File.Exists(path))
        {
            // A move deletes its source only after the write lands, so an intact source means the write never did.
            bool sourceIntact = created.Source != null && created.Source != created.Path && originals.Any(entry =>
                entry.OriginalPath == created.Source && File.Exists(entry.OriginalPath.FullPath) && HashFile(entry.OriginalPath.FullPath) == entry.Sha256);
            return sourceIntact ? CreatedFileState.NeverWritten : CreatedFileState.Missing;
        }

        string hash = HashFile(path);
        if (originals.Any(entry => entry.OriginalPath == created.Path && entry.Sha256 == hash))
        {
            return CreatedFileState.AlreadyRestored;
        }
        if (hash != created.Sha256)
        {
            return CreatedFileState.Edited;
        }
        return originals.Any(entry => entry.OriginalPath != created.Path && HoldsSomethingElse(entry))
            ? CreatedFileState.SourceTaken
            : CreatedFileState.Removable;
    }

    // The backed-up files a created file was written from: its recorded source, plus any backed up
    // at its own path (a rewrite in place, or a move onto a stub).
    private static List<CodeFileBackupEntry> GetOriginals(CodeFileBackup backup, CodeFileCreatedEntry created) =>
        backup.Entries.Where(entry => entry.OriginalPath == created.Path || entry.OriginalPath == created.Source).ToList();

    private static bool HoldsSomethingElse(CodeFileBackupEntry entry) =>
        File.Exists(entry.OriginalPath.FullPath) && HashFile(entry.OriginalPath.FullPath) != entry.Sha256;

    // An original that can't be read counts as something else.
    private static bool HoldsSomethingElseSafely(CodeFileBackupEntry entry)
    {
        try
        {
            return HoldsSomethingElse(entry);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            return true;
        }
    }

    private static void AddOnce(List<FilePath> files, FilePath file)
    {
        if (!files.Contains(file))
        {
            files.Add(file);
        }
    }

    // The project's name keeps the folder readable; a hash of its full path keeps two projects
    // with the same name apart.
    private string GetProjectFolder(FilePath projectFile)
    {
        string fullPath = projectFile.FullPath.ToLowerInvariant();
        string pathHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fullPath))).Substring(0, 8);
        return Path.Combine(_backupRoot, projectFile.CaseSensitiveNoPathNoExtension + "-" + pathHash);
    }

    private static string CreateUniqueFolder(string parent, string name)
    {
        string folder = Path.Combine(parent, name);
        for (int suffix = 2; Directory.Exists(folder); suffix++)
        {
            folder = Path.Combine(parent, name + "-" + suffix);
        }
        Directory.CreateDirectory(folder);
        return folder;
    }

    private static void WriteManifest(CodeFileBackup backup)
    {
        Manifest manifest = new Manifest
        {
            ProjectFile = backup.ProjectFile.FullPath,
            Origin = backup.Origin.ToString(),
            Restored = backup.IsRestored,
            Entries = backup.Entries.Select(entry => new ManifestEntry
            {
                OriginalPath = entry.OriginalPath.FullPath,
                BackupFileName = entry.BackupFileName,
                Sha256 = entry.Sha256,
            }).ToList(),
            CreatedFiles = backup.CreatedFiles.Select(created => new ManifestCreatedFile
            {
                Path = created.Path.FullPath,
                Sha256 = created.Sha256,
                Source = created.Source?.FullPath,
            }).ToList(),
        };
        // Written beside it and swapped in, so a write that stops partway leaves the previous manifest readable.
        string path = Path.Combine(backup.Folder, ManifestFileName);
        string staged = path + ".tmp";
        File.WriteAllText(staged, JsonConvert.SerializeObject(manifest, Formatting.Indented));
        File.Move(staged, path, overwrite: true);
    }

    private static CodeFileBackup? TryReadBackup(string folder)
    {
        try
        {
            Manifest? manifest = JsonConvert.DeserializeObject<Manifest>(File.ReadAllText(Path.Combine(folder, ManifestFileName)));
            if (manifest?.Entries == null)
            {
                return null;
            }

            List<CodeFileBackupEntry> entries = manifest.Entries
                .Select(entry => new CodeFileBackupEntry(new FilePath(entry.OriginalPath), entry.BackupFileName, entry.Sha256))
                .ToList();
            IEnumerable<CodeFileCreatedEntry> createdFiles = (manifest.CreatedFiles ?? new List<ManifestCreatedFile>())
                .Select(created => new CodeFileCreatedEntry(new FilePath(created.Path), created.Sha256,
                    created.Source == null ? null : new FilePath(created.Source)));
            // Older manifests have no origin, and both Migrate Code Files and settings edits wrote them.
            CodeFileBackupOrigin origin = Enum.TryParse(manifest.Origin, out CodeFileBackupOrigin parsed) && Enum.IsDefined(parsed)
                ? parsed
                : CodeFileBackupOrigin.Unknown;
            return new CodeFileBackup(folder, new FilePath(manifest.ProjectFile), entries, createdFiles, origin, manifest.Restored);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is JsonException)
        {
            return null;
        }
    }

    private static string HashFile(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private sealed class Manifest
    {
        public string ProjectFile { get; set; } = string.Empty;
        public string? Origin { get; set; }
        // Absent from manifests written before it existed, which reads as not restored.
        public bool Restored { get; set; }
        public List<ManifestEntry> Entries { get; set; } = new List<ManifestEntry>();
        public List<ManifestCreatedFile>? CreatedFiles { get; set; } = new List<ManifestCreatedFile>();
    }

    private sealed class ManifestEntry
    {
        public string OriginalPath { get; set; } = string.Empty;
        public string BackupFileName { get; set; } = string.Empty;
        public string Sha256 { get; set; } = string.Empty;
    }

    private sealed class ManifestCreatedFile
    {
        public string Path { get; set; } = string.Empty;
        public string Sha256 { get; set; } = string.Empty;
        public string? Source { get; set; }
    }
}
