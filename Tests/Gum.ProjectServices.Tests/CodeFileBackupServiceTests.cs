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
        service.AddCreatedFile(backup, moved, oldPath);
        FilePath edited = WriteFile("Game/Icon.cs", "written by the migration");
        service.AddCreatedFile(backup, edited, edited);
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

    [Fact]
    public void Restore_ReportsEachFileRewrittenInPlace_OnceAsRestored()
    {
        FilePath title = WriteFile("Game/Title.cs", "namespace UI;");
        FilePath menu = WriteFile("Game/Menu.cs", "namespace UI;");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { title, menu }, CodeFileBackupOrigin.MigrateCommand);
        RewriteInPlace(service, backup, title, "namespace Game;");
        RewriteInPlace(service, backup, menu, "namespace Game;");

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.ReadAllText(title.FullPath).ShouldBe("namespace UI;");
        File.ReadAllText(menu.FullPath).ShouldBe("namespace UI;");
        result.Restored.ShouldBe(new[] { title, menu });
        result.SkippedBecauseChanged.ShouldBeEmpty();
    }

    [Fact]
    public void Restore_ReportsAFileChangedBackToItsBackedUpContent_AsRestoredOnly()
    {
        FilePath file = WriteFile("Game/Title.cs", "namespace UI;");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
        RewriteInPlace(service, backup, file, "namespace Game;");
        File.WriteAllText(file.FullPath, "namespace UI;");

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.ReadAllText(file.FullPath).ShouldBe("namespace UI;");
        result.Restored.ShouldBe(new[] { file });
        result.SkippedBecauseChanged.ShouldBeEmpty();
    }

    [Fact]
    public void Restore_DoesNotPutBackAMovedFile_WhenItsNewCopyChangedSince()
    {
        FilePath source = WriteFile("Game/Old/Button.cs", "partial class Button { }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { source }, CodeFileBackupOrigin.MigrateCommand);
        FilePath destination = WriteFile("Game/New/Button.cs", "partial class Button { }");
        service.AddCreatedFile(backup, destination);
        File.Delete(source.FullPath);
        File.WriteAllText(destination.FullPath, "partial class Button { int edited; }");

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.Exists(source.FullPath).ShouldBeFalse("putting it back would declare the class twice");
        File.ReadAllText(destination.FullPath).ShouldBe("partial class Button { int edited; }");
        result.Restored.ShouldBeEmpty();
        result.SkippedBecauseChanged.ShouldContain(destination);
    }

    [Fact]
    public void Restore_DoesNotRecreateAFileRewrittenInPlace_ThatWasMovedSince()
    {
        FilePath file = WriteFile("Game/Screens/Title.cs", "namespace UI;");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { file }, CodeFileBackupOrigin.MigrateCommand);
        RewriteInPlace(service, backup, file, "namespace Game;");
        FilePath movedSince = new FilePath(Path.Combine(_tempDirectory, "Game", "Gum", "Screens", "Title.cs"));
        Directory.CreateDirectory(Path.GetDirectoryName(movedSince.FullPath)!);
        File.Move(file.FullPath, movedSince.FullPath);

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.Exists(file.FullPath).ShouldBeFalse("recreating it would declare the class twice");
        File.ReadAllText(movedSince.FullPath).ShouldBe("namespace Game;");
        result.Restored.ShouldBeEmpty();
        result.SkippedBecauseChanged.ShouldBe(new[] { file });
    }

    [Fact]
    public void Restore_DoesNotPutBackAMovedFile_WhenItsNewCopyWasMovedSince()
    {
        FilePath source = WriteFile("Game/Old/Button.cs", "partial class Button { }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { source }, CodeFileBackupOrigin.MigrateCommand);
        FilePath destination = WriteFile("Game/New/Button.cs", "partial class Button { }");
        service.AddCreatedFile(backup, destination);
        File.Delete(source.FullPath);
        FilePath movedSince = new FilePath(Path.Combine(_tempDirectory, "Game", "Newer", "Button.cs"));
        Directory.CreateDirectory(Path.GetDirectoryName(movedSince.FullPath)!);
        File.Move(destination.FullPath, movedSince.FullPath);

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.Exists(source.FullPath).ShouldBeFalse("putting it back would declare the class twice");
        result.Restored.ShouldBeEmpty();
    }

    // The recorded source pairs a move whose file name changed; the other move still comes back.
    [Fact]
    public void Restore_LeavesOnlyTheRecordedSource_OfARenamedMoveWhoseNewCopyChangedSince()
    {
        FilePath renamedSource = WriteFile("Game/Old/ButtonRuntime.cs", "partial class ButtonRuntime { }");
        FilePath otherSource = WriteFile("Game/Old/Icon.cs", "partial class Icon { }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { renamedSource, otherSource }, CodeFileBackupOrigin.MigrateCommand);
        FilePath renamed = Move(service, backup, renamedSource, "Game/New/Button.cs", "partial class Button { }");
        FilePath other = Move(service, backup, otherSource, "Game/New/Icon.cs", "partial class Icon { }");
        File.WriteAllText(renamed.FullPath, "partial class Button { int edited; }");

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.Exists(renamedSource.FullPath).ShouldBeFalse("putting it back would declare the class twice");
        File.ReadAllText(renamed.FullPath).ShouldBe("partial class Button { int edited; }");
        File.ReadAllText(otherSource.FullPath).ShouldBe("partial class Icon { }");
        File.Exists(other.FullPath).ShouldBeFalse();
        result.Restored.ShouldBe(new[] { other, otherSource });
        result.SkippedBecauseChanged.ShouldBe(new[] { renamed });
    }

    // Written by 2026.12.13: an origin but no source, so two moves with the same file name can't be told apart.
    [Fact]
    public void Restore_OfAManifestWithNoRecordedSource_ChangesNothing_WhenOneOfTwoSameNamedMovesWasEdited()
    {
        FilePath screenSource = WriteFile("Game/Screens/Foo.cs", "partial class FooScreen { }");
        FilePath componentSource = WriteFile("Game/Components/Foo.cs", "partial class FooComponent { }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { screenSource, componentSource }, CodeFileBackupOrigin.MigrateCommand);
        FilePath screen = Move(service, backup, screenSource, "Game/New/Screens/Foo.cs", "partial class FooScreen { }");
        FilePath component = Move(service, backup, componentSource, "Game/New/Components/Foo.cs", "partial class FooComponent { }");
        File.WriteAllText(screen.FullPath, "partial class FooScreen { int edited; }");
        RemoveRecordedSources(backup);

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.ReadAllText(component.FullPath).ShouldBe("partial class FooComponent { }", "its original is not put back");
        File.Exists(componentSource.FullPath).ShouldBeFalse();
        File.Exists(screenSource.FullPath).ShouldBeFalse();
        result.NeedsManualRestore.ShouldBeTrue();
        result.Restored.ShouldBeEmpty();
        result.SkippedBecauseChanged.ShouldBe(new[] { screen });
    }

    // The planner renames on a move (ButtonRuntime.cs to Button.cs), so no file name pairs it either.
    [Fact]
    public void Restore_OfAManifestWithNoRecordedSource_ChangesNothing_WhenARenamedMoveWasEdited()
    {
        FilePath source = WriteFile("Game/Old/ButtonRuntime.cs", "partial class ButtonRuntime { }");
        FilePath generated = WriteFile("Game/Old/ButtonRuntime.Generated.cs", "//Code for Button");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { source, generated }, CodeFileBackupOrigin.MigrateCommand);
        File.Delete(generated.FullPath);
        FilePath destination = Move(service, backup, source, "Game/New/Button.cs", "partial class Button { }");
        File.WriteAllText(destination.FullPath, "partial class Button { int edited; }");
        RemoveRecordedSources(backup);

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.Exists(source.FullPath).ShouldBeFalse("putting it back would declare the class twice");
        File.Exists(generated.FullPath).ShouldBeFalse();
        result.NeedsManualRestore.ShouldBeTrue();
        result.Restored.ShouldBeEmpty();
    }

    [Fact]
    public void Restore_OfAManifestWithNoRecordedSource_RestoresEverything_WhenNothingChangedSince()
    {
        FilePath source = WriteFile("Game/Old/ButtonRuntime.cs", "partial class ButtonRuntime { }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { source }, CodeFileBackupOrigin.MigrateCommand);
        FilePath destination = Move(service, backup, source, "Game/New/Button.cs", "partial class Button { }");
        RemoveRecordedSources(backup);

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.Exists(destination.FullPath).ShouldBeFalse();
        File.ReadAllText(source.FullPath).ShouldBe("partial class ButtonRuntime { }");
        result.NeedsManualRestore.ShouldBeFalse();
        result.Restored.ShouldBe(new[] { destination, source });
    }

    // Without a source nothing says the moved file's code came from Old/ButtonRuntime.cs, so removing
    // it would leave that code only in the backup.
    [Fact]
    public void Restore_OfAManifestWithNoRecordedSource_ChangesNothing_WhenSomethingNewIsAtAMovesSourcePath()
    {
        FilePath source = WriteFile("Game/Old/ButtonRuntime.cs", "partial class ButtonRuntime { }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { source }, CodeFileBackupOrigin.MigrateCommand);
        FilePath destination = Move(service, backup, source, "Game/New/Button.cs", "partial class Button { }");
        File.WriteAllText(source.FullPath, "partial class ButtonRuntime { int newCode; }");
        RemoveRecordedSources(backup);

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.ReadAllText(destination.FullPath).ShouldBe("partial class Button { }", "it holds the only copy of the moved code");
        File.ReadAllText(source.FullPath).ShouldBe("partial class ButtonRuntime { int newCode; }");
        result.NeedsManualRestore.ShouldBeTrue();
        service.List(_projectFile).Single().IsRestored.ShouldBeFalse("nothing was undone, so Restore Last offers it again");
    }

    public enum RestoreStepFailure { DeleteReadOnly, DeleteOpenElsewhere, CopyFolderBlocked }

    // A file operation failing partway through must never leave the class in both places, or only in the backup.
    [Theory]
    [InlineData(true, RestoreStepFailure.DeleteReadOnly)]
    [InlineData(true, RestoreStepFailure.DeleteOpenElsewhere)]
    [InlineData(true, RestoreStepFailure.CopyFolderBlocked)]
    [InlineData(false, RestoreStepFailure.DeleteReadOnly)]
    [InlineData(false, RestoreStepFailure.DeleteOpenElsewhere)]
    [InlineData(false, RestoreStepFailure.CopyFolderBlocked)]
    public void Restore_LeavesExactlyOneCopyOfAMove_WhenAStepFails(bool recordSource, RestoreStepFailure failure)
    {
        if (failure == RestoreStepFailure.DeleteOpenElsewhere && !OperatingSystem.IsWindows())
        {
            // Only Windows refuses to delete a file another handle has open.
            return;
        }
        FilePath source = WriteFile("Game/Old/ButtonRuntime.cs", "partial class ButtonRuntime { }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { source }, CodeFileBackupOrigin.MigrateCommand);
        FilePath destination = WriteFile("Game/New/Button.cs", "partial class Button { }");
        service.AddCreatedFile(backup, destination, recordSource ? source : null);
        File.Delete(source.FullPath);
        string oldFolder = Path.GetDirectoryName(source.FullPath)!;
        string newFolder = Path.GetDirectoryName(destination.FullPath)!;

        CodeFileRestoreResult result;
        FileStream? openElsewhere = null;
        try
        {
            switch (failure)
            {
                case RestoreStepFailure.DeleteReadOnly:
                    if (OperatingSystem.IsWindows())
                    {
                        File.SetAttributes(destination.FullPath, FileAttributes.ReadOnly);
                    }
                    else
                    {
                        // Unix deletes a read-only file; a read-only folder is what stops it.
                        File.SetUnixFileMode(newFolder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
                    }
                    break;
                case RestoreStepFailure.DeleteOpenElsewhere:
                    openElsewhere = new FileStream(destination.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    break;
                case RestoreStepFailure.CopyFolderBlocked:
                    Directory.Delete(oldFolder);
                    File.WriteAllText(oldFolder, "in the way");
                    break;
            }

            result = service.Restore(service.List(_projectFile).Single());
        }
        finally
        {
            openElsewhere?.Dispose();
            if (OperatingSystem.IsWindows())
            {
                File.SetAttributes(destination.FullPath, FileAttributes.Normal);
            }
            else
            {
                File.SetUnixFileMode(newFolder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }

        File.ReadAllText(destination.FullPath).ShouldBe("partial class Button { }", "the move's code stays where the migration put it");
        File.Exists(source.FullPath).ShouldBeFalse("a second copy would declare the class twice");
        result.CouldNotRestore.ShouldNotBeEmpty();
        service.List(_projectFile).Single().IsRestored.ShouldBeFalse();
    }

    // The delete fails, then undoing the copy-back fails too (the copy kept the backup's read-only
    // attribute). Undoing stops there and both files are reported, never as restored.
    [Fact]
    public void Restore_ReportsEveryFileOfAMove_WhenUndoingAFailedStepAlsoFails()
    {
        if (!OperatingSystem.IsWindows())
        {
            // Read-only attributes and open handles only block deletes on Windows.
            return;
        }
        FilePath source = WriteFile("Game/Old/ButtonRuntime.cs", "partial class ButtonRuntime { }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { source }, CodeFileBackupOrigin.MigrateCommand);
        FilePath destination = Move(service, backup, source, "Game/New/Button.cs", "partial class Button { }");
        File.SetAttributes(Path.Combine(backup.Folder, backup.Entries.Single().BackupFileName), FileAttributes.ReadOnly);

        CodeFileRestoreResult result;
        try
        {
            using (new FileStream(destination.FullPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                result = service.Restore(service.List(_projectFile).Single());
            }
        }
        finally
        {
            ClearReadOnly();
        }

        File.Exists(source.FullPath).ShouldBeTrue("undoing stopped, so the copy stays");
        File.Exists(destination.FullPath).ShouldBeTrue();
        result.CouldNotRestore.ShouldBe(new[] { source, destination }, ignoreOrder: true);
        result.Restored.ShouldBeEmpty();
        service.List(_projectFile).Single().IsRestored.ShouldBeFalse();
    }

    // No source, two moves, one onto a stub: the stub overwrites D1, D2's delete fails, then
    // rewriting D1 fails. S1's copy must stay, since D1 no longer holds its code.
    [Fact]
    public void Restore_KeepsEveryFileAUnitTouched_WhenUndoingStopsPartway()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        FilePath source1 = WriteFile("Game/Old/ButtonRuntime.cs", "partial class ButtonRuntime { int a; }");
        FilePath source2 = WriteFile("Game/Old/IconRuntime.cs", "partial class IconRuntime { int b; }");
        FilePath stub = WriteFile("Game/New/Button.cs", "partial class Button { }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { source1, source2, stub }, CodeFileBackupOrigin.MigrateCommand);
        File.WriteAllText(stub.FullPath, "partial class Button { int a; }");
        service.AddCreatedFile(backup, stub);
        File.Delete(source1.FullPath);
        FilePath destination2 = WriteFile("Game/New/Icon.cs", "partial class Icon { int b; }");
        service.AddCreatedFile(backup, destination2);
        File.Delete(source2.FullPath);
        // The stub's copy is read-only, so D1 is too once it's overwritten, and rewriting it fails.
        File.SetAttributes(Path.Combine(backup.Folder, backup.Entries[2].BackupFileName), FileAttributes.ReadOnly);
        File.SetAttributes(destination2.FullPath, FileAttributes.ReadOnly);

        CodeFileRestoreResult result;
        try
        {
            result = service.Restore(service.List(_projectFile).Single());
        }
        finally
        {
            ClearReadOnly();
        }

        File.ReadAllText(source1.FullPath).ShouldBe("partial class ButtonRuntime { int a; }", "D1 no longer holds this code");
        File.Exists(destination2.FullPath).ShouldBeTrue();
        result.CouldNotRestore.ShouldBe(new[] { source1, source2, stub, destination2 }, ignoreOrder: true);
        result.Restored.ShouldBeEmpty();
        service.List(_projectFile).Single().IsRestored.ShouldBeFalse();
    }

    // Copying S2 back fails, then undoing S1's copy fails: D1 and D2 are untouched but still part of
    // what the user has to sort out, so the whole unit is reported.
    [Fact]
    public void Restore_ReportsEveryFileOfTheUnit_WhenUndoingStopsWhileCopyingOriginalsBack()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        FilePath source1 = WriteFile("Game/Old/ButtonRuntime.cs", "partial class ButtonRuntime { }");
        FilePath source2 = WriteFile("Game/Old/IconRuntime.cs", "partial class IconRuntime { }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { source1, source2 }, CodeFileBackupOrigin.MigrateCommand);
        FilePath destination1 = WriteFile("Game/New/Button.cs", "partial class Button { }");
        service.AddCreatedFile(backup, destination1);
        FilePath destination2 = WriteFile("Game/New/Icon.cs", "partial class Icon { }");
        service.AddCreatedFile(backup, destination2);
        File.Delete(source1.FullPath);
        File.Delete(source2.FullPath);
        // S1's copy comes back read-only, so undoing it fails; S2's copy is locked, so copying it fails.
        File.SetAttributes(Path.Combine(backup.Folder, backup.Entries[0].BackupFileName), FileAttributes.ReadOnly);

        CodeFileRestoreResult result;
        try
        {
            using (new FileStream(Path.Combine(backup.Folder, backup.Entries[1].BackupFileName), FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                result = service.Restore(service.List(_projectFile).Single());
            }
        }
        finally
        {
            ClearReadOnly();
        }

        File.Exists(source1.FullPath).ShouldBeTrue();
        File.Exists(destination1.FullPath).ShouldBeTrue();
        result.CouldNotRestore.ShouldBe(new[] { source1, source2, destination1, destination2 }, ignoreOrder: true);
        result.Restored.ShouldBeEmpty();
    }

    private void ClearReadOnly()
    {
        foreach (string file in Directory.EnumerateFiles(_tempDirectory, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
    }

    public enum LegacyMoveState { Unchanged, SourceStillThere, Edited, Deleted, NewContentAtSource, Locked }

    // Every state of a move in a manifest with no recorded source: only when nothing could be lost or
    // duplicated does Restore undo it; anything else is left for a restore by hand.
    [Theory]
    [InlineData(LegacyMoveState.Unchanged, false)]
    [InlineData(LegacyMoveState.SourceStillThere, false)]
    [InlineData(LegacyMoveState.Edited, true)]
    [InlineData(LegacyMoveState.Deleted, true)]
    [InlineData(LegacyMoveState.NewContentAtSource, true)]
    [InlineData(LegacyMoveState.Locked, true)]
    public void Restore_OfAManifestWithNoRecordedSource_UndoesTheMoveOnlyWhenNothingChanged(LegacyMoveState state, bool needsManualRestore)
    {
        FilePath source = WriteFile("Game/Old/ButtonRuntime.cs", "partial class ButtonRuntime { }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { source }, CodeFileBackupOrigin.MigrateCommand);
        FilePath destination = WriteFile("Game/New/Button.cs", "partial class Button { }");
        service.AddCreatedFile(backup, destination);
        if (state != LegacyMoveState.SourceStillThere)
        {
            // A migration that stopped before deleting the source leaves it in place.
            File.Delete(source.FullPath);
        }
        switch (state)
        {
            case LegacyMoveState.Edited: File.WriteAllText(destination.FullPath, "partial class Button { int edited; }"); break;
            case LegacyMoveState.Deleted: File.Delete(destination.FullPath); break;
            case LegacyMoveState.NewContentAtSource: File.WriteAllText(source.FullPath, "something new"); break;
        }
        string? destinationBefore = File.Exists(destination.FullPath) ? File.ReadAllText(destination.FullPath) : null;
        string? sourceBefore = File.Exists(source.FullPath) ? File.ReadAllText(source.FullPath) : null;

        CodeFileRestoreResult result;
        using (state == LegacyMoveState.Locked ? new FileStream(destination.FullPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : null)
        {
            result = service.Restore(service.List(_projectFile).Single());
        }

        result.NeedsManualRestore.ShouldBe(needsManualRestore);
        service.List(_projectFile).Single().IsRestored.ShouldBe(!needsManualRestore);
        if (needsManualRestore)
        {
            (File.Exists(destination.FullPath) ? File.ReadAllText(destination.FullPath) : null).ShouldBe(destinationBefore);
            (File.Exists(source.FullPath) ? File.ReadAllText(source.FullPath) : null).ShouldBe(sourceBefore);
        }
        else
        {
            File.Exists(destination.FullPath).ShouldBeFalse();
            File.ReadAllText(source.FullPath).ShouldBe("partial class ButtonRuntime { }");
        }
    }

    // What the header updater recorded before 2026.12.16: each file rewritten in place, with no source.
    [Fact]
    public void Restore_OfARewriteInPlaceWithNoRecordedSource_ChangesNothing_WhenOneFileWasEdited()
    {
        FilePath title = WriteFile("Game/Title.cs", "namespace UI;");
        FilePath menu = WriteFile("Game/Menu.cs", "namespace UI;");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { title, menu }, CodeFileBackupOrigin.MigrateCommand);
        File.WriteAllText(title.FullPath, "namespace Game;");
        service.AddCreatedFile(backup, title);
        File.WriteAllText(menu.FullPath, "namespace Game;");
        service.AddCreatedFile(backup, menu);
        File.WriteAllText(title.FullPath, "namespace Game; int edited;");

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.ReadAllText(menu.FullPath).ShouldBe("namespace Game;");
        result.NeedsManualRestore.ShouldBeTrue();
        result.SkippedBecauseChanged.ShouldBe(new[] { title, menu });
    }

    [Fact]
    public void Restore_ReportsAMovedFileDeletedSince_AsMissing()
    {
        FilePath source = WriteFile("Game/Old/Button.cs", "partial class Button { }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { source }, CodeFileBackupOrigin.MigrateCommand);
        FilePath destination = Move(service, backup, source, "Game/New/Button.cs", "partial class Button { }");
        File.Delete(destination.FullPath);

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.Exists(source.FullPath).ShouldBeFalse();
        result.Missing.ShouldBe(new[] { destination });
        result.NeedsManualRestore.ShouldBeFalse();
    }

    [Fact]
    public void Restore_ReportsAMovedFileItCannotRemove_AndStillRestoresTheRest()
    {
        FilePath lockedSource = WriteFile("Game/Old/Button.cs", "partial class Button { }");
        FilePath otherSource = WriteFile("Game/Old/Icon.cs", "partial class Icon { }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { lockedSource, otherSource }, CodeFileBackupOrigin.MigrateCommand);
        FilePath locked = Move(service, backup, lockedSource, "Game/New/Button.cs", "partial class Button { }");
        Move(service, backup, otherSource, "Game/New/Icon.cs", "partial class Icon { }");

        CodeFileRestoreResult result;
        using (new FileStream(locked.FullPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            result = service.Restore(service.List(_projectFile).Single());
        }

        File.Exists(locked.FullPath).ShouldBeTrue();
        File.Exists(lockedSource.FullPath).ShouldBeFalse("putting it back would declare the class twice");
        File.ReadAllText(otherSource.FullPath).ShouldBe("partial class Icon { }");
        result.CouldNotRestore.ShouldBe(new[] { locked });
        service.List(_projectFile).Single().IsRestored.ShouldBeFalse("once the file is unlocked, Restore Last can finish the job");
    }

    [Fact]
    public void Restore_KeepsAMovedFile_WhenSomethingNewIsAtItsSourcePath()
    {
        FilePath source = WriteFile("Game/Old/Button.cs", "partial class Button { }");
        CodeFileBackupService service = CreateService();
        CodeFileBackup backup = service.Create(_projectFile, new[] { source }, CodeFileBackupOrigin.MigrateCommand);
        FilePath destination = Move(service, backup, source, "Game/New/Button.cs", "partial class Button { }");
        File.WriteAllText(source.FullPath, "partial class Button { int newCode; }");

        CodeFileRestoreResult result = service.Restore(service.List(_projectFile).Single());

        File.ReadAllText(destination.FullPath).ShouldBe("partial class Button { }", "removing it would lose the moved code");
        File.ReadAllText(source.FullPath).ShouldBe("partial class Button { int newCode; }");
        result.Restored.ShouldBeEmpty();
        result.SkippedBecauseChanged.ShouldBe(new[] { destination, source });
    }

    [Fact]
    public void DescribeRollback_NamesEachFileThatCouldNotBePutBack()
    {
        FilePath locked = new FilePath(Path.Combine(_tempDirectory, "Game", "Title.cs"));

        new CodeFileRestoreResult(Array.Empty<FilePath>(), Array.Empty<FilePath>(), new[] { locked }, Array.Empty<FilePath>(), false)
            .DescribeRollback().ShouldBe(" These files could not be put back: " + locked.FullPath + ".");
        new CodeFileRestoreResult(new[] { locked }, Array.Empty<FilePath>(), Array.Empty<FilePath>(), Array.Empty<FilePath>(), false)
            .DescribeRollback().ShouldBe(" Every file was put back as it was.");
    }

    // A move whose staged write never reached the destination left nothing to undo there: the stub it
    // was replacing comes back and nothing counts as skipped (#9289).
    [Fact]
    public void Restore_PutsBackAReplacedStub_WhenAMovesWriteNeverReachedTheDestination()
    {
        FilePath source = WriteFile("Game/Components/Old/Button.cs", "partial class Button { int x; }");
        FilePath stub = WriteFile("Game/Components/New/Button.cs", "partial class Button { }");
        CodeFileBackupService service = new CodeFileBackupService(_backupRoot, () => _now,
            (path, bytes) =>
            {
                // The staged file is gone before it is moved in, so the move fails.
                File.WriteAllBytes(path, bytes);
                File.Delete(path);
            });
        CodeFileBackup backup = service.Create(_projectFile, new[] { source, stub }, CodeFileBackupOrigin.MigrateCommand);
        File.Delete(stub.FullPath);

        Should.Throw<IOException>(() => service.WriteCreatedFile(backup, stub, System.Text.Encoding.UTF8.GetBytes("moved"), source));
        CodeFileRestoreResult result = service.Restore(backup);

        File.ReadAllText(source.FullPath).ShouldBe("partial class Button { int x; }");
        File.ReadAllText(stub.FullPath).ShouldBe("partial class Button { }");
        result.Restored.ShouldBe(new[] { source, stub }, ignoreOrder: true);
        result.SkippedBecauseChanged.ShouldBeEmpty();
        result.Missing.ShouldBeEmpty();
        result.DescribeRollback().ShouldBe(" Every file was put back as it was.");
        service.List(_projectFile).Single().IsRestored.ShouldBeTrue();
    }

    // Makes a backup look like one written by 2026.12.13, before created files recorded their source.
    private static void RemoveRecordedSources(CodeFileBackup backup)
    {
        string manifestPath = Path.Combine(backup.Folder, "manifest.json");
        File.WriteAllText(manifestPath, System.Text.RegularExpressions.Regex.Replace(
            File.ReadAllText(manifestPath), ",\\s*\"Source\": \"[^\"]*\"", ""));
        File.ReadAllText(manifestPath).ShouldNotContain("\"Source\"");
    }

    // A move as Migrate Code Files does it: writes the new copy, records it with its source, deletes the source.
    private FilePath Move(CodeFileBackupService service, CodeFileBackup backup, FilePath source, string destination, string contents)
    {
        FilePath written = WriteFile(destination, contents);
        service.AddCreatedFile(backup, written, source);
        File.Delete(source.FullPath);
        return written;
    }

    private static void RewriteInPlace(CodeFileBackupService service, CodeFileBackup backup, FilePath file, string contents)
    {
        File.WriteAllText(file.FullPath, contents);
        service.AddCreatedFile(backup, file, file);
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
