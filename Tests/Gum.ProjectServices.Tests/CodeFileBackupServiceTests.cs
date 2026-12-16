using Gum.ProjectServices.CodeGeneration;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ToolsUtilities;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// Tests for <see cref="CodeFileBackupService"/>, the undo for a code file migration: copies of the
/// files a migration touches, kept outside the repo, and a restore that never overwrites a file
/// changed since (issue #5846).
/// </summary>
public class CodeFileBackupServiceTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly string _backupRoot;
    private readonly FilePath _projectFile;
    private DateTime _now = new DateTime(2026, 10, 7, 12, 0, 0, DateTimeKind.Utc);

    public CodeFileBackupServiceTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumBackupTests_" + Guid.NewGuid().ToString("N"));
        _backupRoot = Path.Combine(_tempDirectory, "AppData", "CodeFileBackups");
        _projectFile = new FilePath(Path.Combine(_tempDirectory, "Game", "Content", "GumProject", "Game.gumx"));
    }

    [Fact]
    public void Restore_PutsRemovedFilesBack_WithTheirContentAndFolders()
    {
        FilePath generated = WriteFile("Game/Components/Controls/ButtonRuntime.Generated.cs", "//Code for Controls/Button");
        FilePath custom = WriteFile("Game/Components/Controls/ButtonRuntime.cs", "partial class ButtonRuntime { int x; }");
        CodeFileBackupService service = CreateService();

        CodeFileBackup backup = service.Create(_projectFile, new[] { generated, custom }, CodeFileBackupOrigin.MigrateCommand);
        Directory.Delete(Path.Combine(_tempDirectory, "Game", "Components"), recursive: true);
        CodeFileRestoreResult result = service.Restore(backup);

        File.ReadAllText(generated.FullPath).ShouldBe("//Code for Controls/Button");
        File.ReadAllText(custom.FullPath).ShouldBe("partial class ButtonRuntime { int x; }");
        result.Restored.ShouldBe(new[] { generated, custom });
        result.SkippedBecauseChanged.ShouldBeEmpty();
    }

    [Fact]
    public void Restore_PutsBackAFileInAFolderOutsideTheProject_ThatNoLongerExists()
    {
        // A Custom Code Folder can sit anywhere; undoing a move out of it must recreate the folder.
        FilePath file = WriteFile("Outside/Components/Button.cs", "user code");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
        Directory.Delete(Path.Combine(_tempDirectory, "Outside"), recursive: true);

        service.Restore(backup).Restored.ShouldBe(new[] { file });

        File.ReadAllText(Path.Combine(_tempDirectory, "Outside", "Components", "Button.cs")).ShouldBe("user code");
    }

    [Fact]
    public void Restore_LeavesAFileChangedSinceTheBackup_AndReportsIt()
    {
        FilePath custom = WriteFile("Game/Components/ButtonRuntime.cs", "original");
        FilePath unchanged = WriteFile("Game/Components/IconRuntime.cs", "same");
        CodeFileBackupService service = CreateService();

        CodeFileBackup backup = service.Create(_projectFile, new[] { custom, unchanged }, CodeFileBackupOrigin.MigrateCommand);
        File.WriteAllText(custom.FullPath, "edited after the migration");
        CodeFileRestoreResult result = service.Restore(backup);

        File.ReadAllText(custom.FullPath).ShouldBe("edited after the migration");
        result.SkippedBecauseChanged.ShouldBe(new[] { custom });
        // A file still holding its backed-up content needs nothing done and is not a conflict.
        result.Restored.ShouldBe(new[] { unchanged });
    }

    [Fact]
    public void Restore_RemovesFilesTheMigrationCreated_UnlessEditedSince()
    {
        // A move: the old file is backed up, the new copy is recorded as created.
        FilePath oldPath = WriteFile("Game/ButtonRuntime.cs", "partial class ButtonRuntime { int x; }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { oldPath }, CodeFileBackupOrigin.MigrateCommand);
        FilePath moved = WriteFile("Game/Button.cs", "partial class Button { int x; }");
        File.Delete(oldPath.FullPath);
        service.AddCreatedFile(backup, moved);
        FilePath edited = WriteFile("Game/Icon.cs", "written by the migration");
        service.AddCreatedFile(backup, edited);
        File.WriteAllText(edited.FullPath, "edited after the migration");

        // Read back from disk, as Restore Last does after Gum restarts.
        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.Exists(moved.FullPath).ShouldBeFalse();
        File.ReadAllText(oldPath.FullPath).ShouldBe("partial class ButtonRuntime { int x; }");
        File.ReadAllText(edited.FullPath).ShouldBe("edited after the migration");
        result.SkippedBecauseChanged.ShouldBe(new[] { edited });
    }

    [Fact]
    public void Create_KeepsOnlyTheTenNewestBackups_PerProject()
    {
        FilePath file = WriteFile("Game/A.cs", "a");
        FilePath otherProject = new FilePath(Path.Combine(_tempDirectory, "Other", "Other.gumx"));
        CodeFileBackupService service = CreateService();
        CodeFileBackup otherBackup = service.Create(otherProject, new[] { file }, CodeFileBackupOrigin.MigrateCommand);

        List<CodeFileBackup> created = new List<CodeFileBackup>();
        for (int i = 0; i < 11; i++)
        {
            _now = _now.AddMinutes(1);
            created.Add(service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand));
        }

        IReadOnlyList<CodeFileBackup> kept = service.List(_projectFile);
        kept.Select(backup => backup.Folder).ShouldBe(created.Skip(1).Reverse().Select(backup => backup.Folder));
        Directory.Exists(created[0].Folder).ShouldBeFalse();
        service.List(otherProject).Single().Folder.ShouldBe(otherBackup.Folder);
    }

    [Fact]
    public void Create_GivesTwoBackupsMadeAtTheSameMoment_SeparateFolders()
    {
        FilePath file = WriteFile("Game/A.cs", "a");
        CodeFileBackupService service = CreateService();

        CodeFileBackup first = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
        CodeFileBackup second = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);

        second.Folder.ShouldNotBe(first.Folder);
        service.List(_projectFile).Count.ShouldBe(2);
    }

    // Before the origin was recorded, settings edits wrote backups too, so a manifest without one can't be
    // told apart from a hand-started migration (#9186).
    [Fact]
    public void List_ReadsEachBackupsOrigin_TreatingAManifestWithoutARecognizedOneAsUnknown()
    {
        FilePath file = WriteFile("Game/A.cs", "a");
        CodeFileBackupService service = CreateService();
        CodeFileBackup missing = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.SettingsChange);
        ReplaceInManifest(missing, "\"Origin\": \"SettingsChange\",", "");
        _now = _now.AddMinutes(1);
        CodeFileBackup unrecognized = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
        ReplaceInManifest(unrecognized, "\"Origin\": \"MigrateCommand\"", "\"Origin\": \"Renamed\"");
        _now = _now.AddMinutes(1);
        CodeFileBackup outOfRange = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
        ReplaceInManifest(outOfRange, "\"Origin\": \"MigrateCommand\"", "\"Origin\": \"7\"");
        _now = _now.AddMinutes(1);
        CodeFileBackup settingsChange = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.SettingsChange);
        _now = _now.AddMinutes(1);
        CodeFileBackup migrate = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);

        IReadOnlyList<CodeFileBackup> backups = service.List(_projectFile);

        backups.Select(backup => (backup.Folder, backup.Origin)).ShouldBe(new[]
        {
            (migrate.Folder, CodeFileBackupOrigin.MigrateCommand),
            (settingsChange.Folder, CodeFileBackupOrigin.SettingsChange),
            (outOfRange.Folder, CodeFileBackupOrigin.Unknown),
            (unrecognized.Folder, CodeFileBackupOrigin.Unknown),
            (missing.Folder, CodeFileBackupOrigin.Unknown),
        });
    }

    [Fact]
    public void List_ReadsBackTheEntriesAndCreatedFiles_ACreateAndAddCreatedFileWrote()
    {
        FilePath source = WriteFile("Game/Old/Button.cs", "user code");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { source }, CodeFileBackupOrigin.SettingsChange);
        FilePath destination = WriteFile("Game/New/Button.cs", "moved code");
        service.AddCreatedFile(backup, destination);

        CodeFileBackup read = service.List(_projectFile).Single();

        read.Folder.ShouldBe(backup.Folder);
        read.ProjectFile.ShouldBe(_projectFile);
        read.Origin.ShouldBe(CodeFileBackupOrigin.SettingsChange);
        read.Entries.Select(entry => (entry.OriginalPath, entry.Sha256)).ShouldBe(backup.Entries.Select(entry => (entry.OriginalPath, entry.Sha256)));
        read.CreatedFiles.Select(created => (created.Path, created.Sha256)).ShouldBe(new[] { (destination, backup.CreatedFiles[0].Sha256) });
    }

    // A manifest that can't be read never stops the rest from listing.
    [Theory]
    [InlineData("not json")]
    [InlineData("{ \"ProjectFile\": \"x\", \"Entries\": null }")]
    [InlineData(null)]
    public void List_LeavesOutABackupWhoseManifestCantBeRead(string? manifestText)
    {
        FilePath file = WriteFile("Game/A.cs", "a");
        CodeFileBackupService service = CreateService();
        CodeFileBackup broken = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
        string manifestPath = Path.Combine(broken.Folder, "manifest.json");
        if (manifestText == null)
        {
            File.Delete(manifestPath);
        }
        else
        {
            File.WriteAllText(manifestPath, manifestText);
        }
        _now = _now.AddMinutes(1);
        CodeFileBackup readable = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);

        service.List(_projectFile).Select(backup => backup.Folder).ShouldBe(new[] { readable.Folder });
    }

    [Fact]
    public void List_IsEmpty_ForAProjectWithNoBackups()
    {
        CreateService().List(_projectFile).ShouldBeEmpty();
    }

    // The restore of a migration that stopped partway: files not reached yet are unchanged and simply count as restored.
    [Fact]
    public void Restore_PutsBackAMigrationThatStoppedPartway()
    {
        FilePath moved = WriteFile("Game/Old/Button.cs", "button");
        FilePath notReached = WriteFile("Game/Old/Icon.cs", "icon");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { moved, notReached }, CodeFileBackupOrigin.MigrateCommand);
        FilePath destination = WriteFile("Game/New/Button.cs", "button");
        service.AddCreatedFile(backup, destination);
        File.Delete(moved.FullPath);

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.ReadAllText(moved.FullPath).ShouldBe("button");
        File.ReadAllText(notReached.FullPath).ShouldBe("icon");
        File.Exists(destination.FullPath).ShouldBeFalse();
        result.SkippedBecauseChanged.ShouldBeEmpty();
    }

    // Backup copies are numbered, so two files with the same name from different folders both come back.
    [Fact]
    public void Restore_PutsBackTwoFilesWithTheSameName_FromDifferentFolders()
    {
        FilePath screen = WriteFile("Game/Screens/Main.cs", "screen");
        FilePath component = WriteFile("Game/Components/Main.cs", "component");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { screen, component }, CodeFileBackupOrigin.MigrateCommand);
        File.Delete(screen.FullPath);
        File.Delete(component.FullPath);

        service.Restore(service.List(_projectFile).Single());

        File.ReadAllText(screen.FullPath).ShouldBe("screen");
        File.ReadAllText(component.FullPath).ShouldBe("component");
    }

    // A settings edit's header rewrite backs a file up and records the same path as written.
    [Fact]
    public void Restore_LeavesAFileRewrittenInPlaceAndEditedSince_AndReportsItOnce()
    {
        FilePath file = WriteFile("Game/Title.cs", "namespace UI;");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
        RewriteInPlace(service, backup, file, "namespace Game;");
        File.WriteAllText(file.FullPath, "namespace Game; int edited;");

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.ReadAllText(file.FullPath).ShouldBe("namespace Game; int edited;");
        result.Restored.ShouldBeEmpty();
        result.SkippedBecauseChanged.ShouldBe(new[] { file });
    }

    [Fact]
    public void Create_KeepsTheNewestHandStartedMigration_WhenTenSettingsChangesFollowIt()
    {
        FilePath file = WriteFile("Game/A.cs", "a");
        CodeFileBackupService service = CreateService();
        CodeFileBackup migration = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
        for (int i = 0; i < CodeFileBackupService.MaxBackupsPerProject; i++)
        {
            _now = _now.AddMinutes(1);
            service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.SettingsChange);
        }

        service.List(_projectFile).ShouldContain(backup => backup.Folder == migration.Folder);
    }

    // Manifests written before the flag existed have no "Restored" and read as not restored.
    [Fact]
    public void Restore_MarksTheBackupRestored_KeepingItsCopies()
    {
        FilePath file = WriteFile("Game/A.cs", "a");
        CodeFileBackupService service = CreateService();
        CodeFileBackup older = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
        ReplaceInManifest(older, "\"Restored\": false,", "");
        _now = _now.AddMinutes(1);
        CodeFileBackup newer = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
        File.Delete(file.FullPath);

        service.Restore(newer);

        service.List(_projectFile).Select(backup => (backup.Folder, backup.IsRestored)).ShouldBe(new[]
        {
            (newer.Folder, true),
            (older.Folder, false),
        });
        File.Exists(Path.Combine(newer.Folder, newer.Entries[0].BackupFileName)).ShouldBeTrue();
    }

    // Both rollbacks call Restore from inside their catch, so a failed flag write must not hide the restore.
    [Fact]
    public void Restore_PutsTheFilesBack_WhenTheRestoredFlagCantBeWritten()
    {
        FilePath file = WriteFile("Game/A.cs", "a");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
        File.Delete(file.FullPath);
        // A folder where the manifest is written blocks the write on every OS.
        string manifestPath = Path.Combine(backup.Folder, "manifest.json");
        File.Delete(manifestPath);
        Directory.CreateDirectory(manifestPath);

        CodeFileRestoreResult result = service.Restore(backup);

        File.ReadAllText(file.FullPath).ShouldBe("a");
        result.Restored.ShouldBe(new[] { file });
        backup.IsRestored.ShouldBeFalse();
    }

    // The manifest is written beside itself and then swapped in, so a write that stops partway leaves the old one.
    [Fact]
    public void Restore_LeavesTheManifestReadable_WhenTheRestoredFlagWriteStopsPartway()
    {
        FilePath file = WriteFile("Game/A.cs", "a");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
        File.Delete(file.FullPath);
        string[] before = Directory.GetFiles(backup.Folder);
        // A folder where the new manifest is staged makes the write fail before the old one is touched.
        Directory.CreateDirectory(Path.Combine(backup.Folder, "manifest.json.tmp"));

        service.Restore(backup);

        CodeFileBackup read = service.List(_projectFile).Single();
        read.Folder.ShouldBe(backup.Folder);
        read.IsRestored.ShouldBeFalse();
        Directory.GetFiles(backup.Folder).ShouldBe(before, ignoreOrder: true);
    }

    [Fact]
    public void Create_KeepsTenBackupsWithNoRecordedOrigin_ApartFromTheOtherOrigins()
    {
        FilePath file = WriteFile("Game/A.cs", "a");
        CodeFileBackupService service = CreateService();
        List<string> legacy = new List<string>();
        for (int i = 0; i < CodeFileBackupService.MaxBackupsPerProject; i++)
        {
            _now = _now.AddMinutes(1);
            CodeFileBackup backup = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
            ReplaceInManifest(backup, "\"Origin\": \"MigrateCommand\",", "");
            legacy.Add(backup.Folder);
        }
        for (int i = 0; i < CodeFileBackupService.MaxBackupsPerProject; i++)
        {
            _now = _now.AddMinutes(1);
            service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.SettingsChange);
            service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
        }

        service.List(_projectFile).Where(backup => backup.Origin == CodeFileBackupOrigin.Unknown)
            .Select(backup => backup.Folder).ShouldBe(legacy, ignoreOrder: true);
    }

    private static void RewriteInPlace(CodeFileBackupService service, CodeFileBackup backup, FilePath file, string contents)
    {
        File.WriteAllText(file.FullPath, contents);
        service.AddCreatedFile(backup, file);
    }

    private static void ReplaceInManifest(CodeFileBackup backup, string oldText, string newText)
    {
        string manifestPath = Path.Combine(backup.Folder, "manifest.json");
        string manifest = File.ReadAllText(manifestPath);
        manifest.ShouldContain(oldText);
        File.WriteAllText(manifestPath, manifest.Replace(oldText, newText));
    }

    private CodeFileBackupService CreateService() => new CodeFileBackupService(_backupRoot, () => _now);

    private FilePath WriteFile(string relativePath, string contents)
    {
        string fullPath = Path.Combine(_tempDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, contents);
        return new FilePath(fullPath);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
