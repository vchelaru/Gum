using CodeOutputPlugin.Manager;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services.Dialogs;
using Moq;
using OrphanCodeFilePlugin;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ToolsUtilities;

namespace Gum.Presentation.Tests;

/// <summary>
/// Tests for <see cref="CodeFileMigrator"/>, the Content menu's Migrate Code Files and Restore Last
/// Code File Migration commands (issue #5846).
/// </summary>
public class CodeFileMigratorTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly string _codeRoot;
    private readonly FilePath _projectFile;
    private readonly GumProjectSave _project = new GumProjectSave();
    private readonly CodeOutputProjectSettings _settings = new CodeOutputProjectSettings();
    private readonly Mock<ICodeFileMigrationPlanner> _planner = new();
    private readonly Mock<ICodeFileMigrationApplier> _applier = new();
    private readonly Mock<IElementCodeRegenerator> _regenerator = new();
    private readonly Mock<IDialogService> _dialogService = new();
    private readonly CodeFileBackupService _backupService;

    public CodeFileMigratorTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumMigratorTests_" + Guid.NewGuid().ToString("N"));
        _codeRoot = Path.Combine(_tempDirectory, "Game") + Path.DirectorySeparatorChar;
        _projectFile = new FilePath(Path.Combine(_tempDirectory, "Game", "Game.gumx"));
        _backupService = new CodeFileBackupService(Path.Combine(_tempDirectory, "Backups"), () => DateTime.UtcNow);
    }

    [Fact]
    public void Migrate_ShowsThePlan_ThenAppliesItAndRegenerates_WhenConfirmed()
    {
        OrphanCodeFileScanResult scan = GivenScanPlannedAs(new CodeFileMigrationStep(
            "Controls/Button", CodeFileMigrationAction.RemoveGenerated, new FilePath(_codeRoot + "ButtonRuntime.Generated.cs")),
            isTruncated: true);
        CodeFileBackup backup = new CodeFileBackup(Path.Combine(_tempDirectory, "Backups", "1"), _projectFile,
            Array.Empty<CodeFileBackupEntry>(), Array.Empty<CodeFileCreatedEntry>(), CodeFileBackupOrigin.MigrateCommand);
        _applier.Setup(a => a.Apply(_projectFile, _settings, It.IsAny<CodeFileMigrationPlan>(), CodeFileBackupOrigin.MigrateCommand))
            .Returns(new CodeFileMigrationResult(backup, null));
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), "Migrate Code Files", It.Is<MessageDialogStyle>(s => s != null && s.AffirmativeText == "Migrate")))
            .Returns(MessageDialogResult.Affirmative);

        CreateMigrator().Migrate(_project, _projectFile, _settings, scan);

        // Paths relative to the code root, and a scan that stopped early says so before anything changes.
        _dialogService.Verify(d => d.ShowMessage(It.Is<string>(text => text.Contains("  ButtonRuntime.Generated.cs")
                && text.Contains(OrphanCodeFileScanService.GetTruncatedMessage(_codeRoot))),
            "Migrate Code Files", It.IsAny<MessageDialogStyle>()));
        _regenerator.Verify(r => r.Regenerate("Controls/Button", _settings));
        _dialogService.Verify(d => d.ShowMessage(
            It.Is<string>(text => text.Contains(backup.Folder) && text.Contains("Content > Restore Last Code File Migration")),
            "Migrate Code Files", null));
    }

    // A settings edit that moved nothing is normally silent, but here files that may have to move were not looked for.
    [Fact]
    public void Migrate_AfterASettingsEdit_SaysThatUnreadableCodeSettingsKeptItFromLooking()
    {
        FilePath settingsFile = new FilePath(Path.Combine(_tempDirectory, "Game", "Components", "Button.codsj"));
        OrphanCodeFileScanResult scan = new OrphanCodeFileScanResult(Array.Empty<OrphanCodeFile>(), truncatedRoot: null, _codeRoot)
        {
            UnreadableSettings = new[] { new UnreadableCodeSettings("Button", settingsFile, "The file holds no settings.") }
        };
        _planner.Setup(p => p.CreatePlan(_project, _settings, scan.Orphans)).Returns(new CodeFileMigrationPlan(Array.Empty<CodeFileMigrationStep>()));

        CreateMigrator().Migrate(_project, _projectFile, _settings, scan, "Code Project Root");

        _dialogService.Verify(d => d.ShowMessage(It.Is<string>(text => text.Contains(settingsFile.FullPath)),
            "Migrate Code Files", It.IsAny<MessageDialogStyle?>()), Times.Once);
    }

    // A Code Project Root not created yet has no code root; the previous root is the one that stopped (#9283).
    [Fact]
    public void Migrate_NamesTheRootTheScanStoppedIn()
    {
        string previousRoot = Path.Combine(_tempDirectory, "OldCode") + Path.DirectorySeparatorChar;
        OrphanCodeFileScanResult scan = new OrphanCodeFileScanResult(Array.Empty<OrphanCodeFile>(), truncatedRoot: previousRoot, codeRoot: null);
        _planner.Setup(p => p.CreatePlan(_project, _settings, scan.Orphans)).Returns(new CodeFileMigrationPlan(Array.Empty<CodeFileMigrationStep>()));

        CreateMigrator().Migrate(_project, _projectFile, _settings, scan);

        _dialogService.Verify(d => d.ShowMessage(It.Is<string>(text => text.Contains(OrphanCodeFileScanService.GetTruncatedMessage(previousRoot))),
            "Migrate Code Files", It.IsAny<MessageDialogStyle>()));
    }

    [Fact]
    public void Migrate_AfterASettingsChange_NamesIt_AndStaysQuietWhenNothingMoved()
    {
        string change = "Output Library from MonoGame (deprecated) to Gum Forms (recommended)";
        OrphanCodeFileScanResult scan = GivenScanPlannedAs(new CodeFileMigrationStep(
            "Controls/Button", CodeFileMigrationAction.RemoveGenerated, new FilePath(_codeRoot + "ButtonRuntime.Generated.cs")));
        OrphanCodeFileScanResult nothing = new OrphanCodeFileScanResult(Array.Empty<OrphanCodeFile>(), truncatedRoot: null, _codeRoot);
        _planner.Setup(p => p.CreatePlan(_project, _settings, nothing.Orphans)).Returns(new CodeFileMigrationPlan(Array.Empty<CodeFileMigrationStep>()));
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Negative);

        CodeFileMigrator migrator = CreateMigrator();
        migrator.Migrate(_project, _projectFile, _settings, scan, change);
        migrator.Migrate(_project, _projectFile, _settings, nothing, change);

        // Every Code tab edit can raise this, so an edit that moved nothing shows nothing.
        _dialogService.Verify(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle>()), Times.Once);
        _dialogService.Verify(d => d.ShowMessage(It.Is<string>(text => text.StartsWith("You changed " + change + ".")),
            "Migrate Code Files", It.IsAny<MessageDialogStyle>()));
    }

    [Fact]
    public void Migrate_ChangesNothing_WhenCancelled()
    {
        OrphanCodeFileScanResult scan = GivenScanPlannedAs(new CodeFileMigrationStep(
            "Controls/Button", CodeFileMigrationAction.RemoveGenerated, new FilePath(_codeRoot + "ButtonRuntime.Generated.cs")));
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Negative);

        CreateMigrator().Migrate(_project, _projectFile, _settings, scan);

        _applier.Verify(a => a.Apply(It.IsAny<FilePath>(), It.IsAny<CodeOutputProjectSettings>(), It.IsAny<CodeFileMigrationPlan>(), It.IsAny<CodeFileBackupOrigin>()), Times.Never);
        _regenerator.Verify(r => r.Regenerate(It.IsAny<string>(), It.IsAny<CodeOutputProjectSettings>()), Times.Never);
    }

    [Fact]
    public void Migrate_ReportsTheError_AndRegeneratesNothing_WhenApplyStops()
    {
        OrphanCodeFileScanResult scan = GivenScanPlannedAs(new CodeFileMigrationStep(
            "Controls/Button", CodeFileMigrationAction.RemoveGenerated, new FilePath(_codeRoot + "ButtonRuntime.Generated.cs")));
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), "Migrate Code Files", It.Is<MessageDialogStyle>(s => s != null)))
            .Returns(MessageDialogResult.Affirmative);
        _applier.Setup(a => a.Apply(_projectFile, _settings, It.IsAny<CodeFileMigrationPlan>(), CodeFileBackupOrigin.MigrateCommand))
            .Returns(new CodeFileMigrationResult(null, "The file is locked."));

        CreateMigrator().Migrate(_project, _projectFile, _settings, scan);

        _dialogService.Verify(d => d.ShowMessage("The migration stopped: The file is locked.", "Migrate Code Files", null));
        _regenerator.Verify(r => r.Regenerate(It.IsAny<string>(), It.IsAny<CodeOutputProjectSettings>()), Times.Never);
    }

    [Fact]
    public void RestoreLast_RestoresTheNewestBackup_AndListsFilesChangedSince()
    {
        Directory.CreateDirectory(_codeRoot);
        string removed = _codeRoot + "ButtonRuntime.Generated.cs";
        string edited = _codeRoot + "IconRuntime.cs";
        File.WriteAllText(removed, "generated");
        File.WriteAllText(edited, "original");
        _backupService.Create(_projectFile, new[] { new FilePath(removed), new FilePath(edited) }, CodeFileBackupOrigin.MigrateCommand);
        File.Delete(removed);
        File.WriteAllText(edited, "edited since");
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), "Restore Last Code File Migration", It.Is<MessageDialogStyle>(s => s != null)))
            .Returns(MessageDialogResult.Affirmative);

        CreateMigrator().RestoreLast(_projectFile);

        File.ReadAllText(removed).ShouldBe("generated");
        File.ReadAllText(edited).ShouldBe("edited since");
        _dialogService.Verify(d => d.ShowMessage(
            It.Is<string>(text => text.Contains("Restored 1 file(s).") && text.Contains(new FilePath(edited).FullPath)),
            "Restore Last Code File Migration", null));
    }

    [Fact]
    public void RestoreLast_SaysSo_WhenTheProjectHasNoBackups()
    {
        CreateMigrator().RestoreLast(_projectFile);

        _dialogService.Verify(d => d.ShowMessage("This project has no code file migration to restore.",
            "Restore Last Code File Migration", null));
    }

    // Restore puts back files, never settings, so a migration a settings edit raised is undone by changing the setting back (#9186).
    [Fact]
    public void Migrate_AfterASettingsChange_PointsAtTheSetting_AndRestoreSkipsItForTheNewestHandStartedMigration()
    {
        Directory.CreateDirectory(_codeRoot);
        string handStarted = _codeRoot + "IconRuntime.Generated.cs";
        File.WriteAllText(handStarted, "icon");
        _backupService.Create(_projectFile, new[] { new FilePath(handStarted) }, CodeFileBackupOrigin.MigrateCommand);
        File.Delete(handStarted);
        string settingsDriven = _codeRoot + "ButtonRuntime.Generated.cs";
        File.WriteAllText(settingsDriven, "button");
        string change = "Code Project Root from ../Old/ to ../New/";
        OrphanCodeFileScanResult scan = GivenScanPlannedAs(new CodeFileMigrationStep(
            "Controls/Button", CodeFileMigrationAction.RemoveGenerated, new FilePath(settingsDriven)));
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.Is<MessageDialogStyle>(s => s != null)))
            .Returns(MessageDialogResult.Affirmative);
        CodeFileMigrator migrator = CreateMigrator(CreateRealApplier());

        migrator.Migrate(_project, _projectFile, _settings, scan, change);
        migrator.RestoreLast(_projectFile);

        _dialogService.Verify(d => d.ShowMessage(
            It.Is<string>(text => text.StartsWith("Migrated 1 file(s)")
                && text.Contains("To undo it, change the setting back (" + change + ")")
                && !text.Contains("Restore Last Code File Migration")),
            "Migrate Code Files", null));
        File.Exists(settingsDriven).ShouldBeFalse();
        File.ReadAllText(handStarted).ShouldBe("icon");
    }

    [Fact]
    public void RestoreLast_SaysThereIsNothingToRestore_WhenEveryBackupCameFromASettingsChange()
    {
        Directory.CreateDirectory(_codeRoot);
        string generated = _codeRoot + "ButtonRuntime.Generated.cs";
        File.WriteAllText(generated, "button");
        OrphanCodeFileScanResult scan = GivenScanPlannedAs(new CodeFileMigrationStep(
            "Controls/Button", CodeFileMigrationAction.RemoveGenerated, new FilePath(generated)));
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.Is<MessageDialogStyle>(s => s != null)))
            .Returns(MessageDialogResult.Affirmative);
        CodeFileMigrator migrator = CreateMigrator(CreateRealApplier());

        migrator.Migrate(_project, _projectFile, _settings, scan, "Code Project Root from ../Old/ to ../New/");
        migrator.RestoreLast(_projectFile);

        File.Exists(generated).ShouldBeFalse();
        // The backup is still written as a safety copy.
        _backupService.List(_projectFile).ShouldHaveSingleItem();
        _dialogService.Verify(d => d.ShowMessage("This project has no code file migration to restore.",
            "Restore Last Code File Migration", null));
    }

    // Before #9187 a manifest recorded no origin, so a settings edit's header rewrite read as a
    // hand-started migration and Restore Last reverted its namespaces (#9186).
    [Fact]
    public void RestoreLast_ChangesNoFile_AndSaysWhereTheCopiesAre_WhenTheOtherBackupsHaveNoRecordedOrigin()
    {
        Directory.CreateDirectory(_codeRoot);
        List<string> files = Enumerable.Range(0, 3).Select(i => _codeRoot + $"Screen{i}.cs").ToList();
        foreach (string file in files)
        {
            File.WriteAllText(file, "namespace UI; partial class X {}");
        }
        string older = RemoveRecordedOrigin(RewriteInPlace(files, "partial class X", "partial class X"), "19990101-000000-000");
        string newest = RemoveRecordedOrigin(RewriteInPlace(files, "namespace UI;", "namespace Game;"), "20000101-000000-000");
        RewriteInPlace(new[] { files[0] }, "namespace Game;", "namespace Game.Screens;");
        List<string> shown = CaptureDialogs();

        CreateMigrator().RestoreLast(_projectFile);

        files.Select(File.ReadAllText).ShouldBe(new[]
        {
            "namespace Game.Screens; partial class X {}",
            "namespace Game; partial class X {}",
            "namespace Game; partial class X {}",
        });
        string message = shown.ShouldHaveSingleItem();
        message.ShouldStartWith("This project has no code file migration to restore.");
        message.ShouldContain("The newest one is in:\n" + newest + "\n");
        message.ShouldNotContain(older);
        message.ShouldContain("manifest.json");
        _backupService.List(_projectFile).Count.ShouldBe(3);
    }

    [Fact]
    public void RestoreLast_RestoresTheNewestHandStartedMigration_PassingOverANewerBackupWithNoRecordedOrigin()
    {
        Directory.CreateDirectory(_codeRoot);
        string handStarted = _codeRoot + "IconRuntime.Generated.cs";
        File.WriteAllText(handStarted, "icon");
        _backupService.Create(_projectFile, new[] { new FilePath(handStarted) }, CodeFileBackupOrigin.MigrateCommand);
        File.Delete(handStarted);
        string rewritten = _codeRoot + "Screen.cs";
        File.WriteAllText(rewritten, "namespace UI;");
        CodeFileBackup unrecorded = RewriteInPlace(new[] { rewritten }, "namespace UI;", "namespace Game;");
        RemoveRecordedOrigin(unrecorded, "29991231-000000-000");
        List<string> shown = CaptureDialogs();

        CreateMigrator().RestoreLast(_projectFile);

        File.ReadAllText(handStarted).ShouldBe("icon");
        File.ReadAllText(rewritten).ShouldBe("namespace Game;");
        shown[0].ShouldBe("Put back the 1 code file(s) the last migration changed, and remove the 0 file(s) it wrote?\n\n" +
            "Any file edited since the migration is left as it is.");
        shown[1].ShouldBe("Restored 1 file(s).");
    }

    [Fact]
    public void RestoreLast_ChangesNothing_WhenDeclined()
    {
        Directory.CreateDirectory(_codeRoot);
        string removed = _codeRoot + "ButtonRuntime.Generated.cs";
        File.WriteAllText(removed, "generated");
        _backupService.Create(_projectFile, new[] { new FilePath(removed) }, CodeFileBackupOrigin.MigrateCommand);
        File.Delete(removed);
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()))
            .Returns(MessageDialogResult.Negative);

        CreateMigrator().RestoreLast(_projectFile);

        File.Exists(removed).ShouldBeFalse();
        _dialogService.Verify(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()), Times.Once);
    }

    // A hand-started move, through the real applier: the question counts the moved-from file and the file written.
    [Fact]
    public void RestoreLast_AfterAHandStartedMove_AsksAboutTheMovedFile_AndPutsItBack()
    {
        Directory.CreateDirectory(_codeRoot);
        string source = _codeRoot + "Old" + Path.DirectorySeparatorChar + "Button.cs";
        string destination = _codeRoot + "New" + Path.DirectorySeparatorChar + "Button.cs";
        Directory.CreateDirectory(Path.GetDirectoryName(source)!);
        File.WriteAllText(source, "partial class Button { int userField; }");
        OrphanCodeFileScanResult scan = GivenScanPlannedAs(new CodeFileMigrationStep(
            "Button", CodeFileMigrationAction.MoveCustomCode, new FilePath(source), new FilePath(destination)));
        List<string> shown = CaptureDialogs();
        CodeFileMigrator migrator = CreateMigrator(CreateRealApplier());

        migrator.Migrate(_project, _projectFile, _settings, scan);
        migrator.RestoreLast(_projectFile);

        File.ReadAllText(source).ShouldBe("partial class Button { int userField; }");
        File.Exists(destination).ShouldBeFalse();
        shown.ShouldContain("Put back the 1 code file(s) the last migration changed, and remove the 1 file(s) it wrote?\n\n" +
            "Any file edited since the migration is left as it is.");
    }

    [Fact]
    public void RestoreLast_SaysThereIsNothingToRestore_TheSecondTime()
    {
        Directory.CreateDirectory(_codeRoot);
        string removed = _codeRoot + "ButtonRuntime.Generated.cs";
        File.WriteAllText(removed, "generated");
        _backupService.Create(_projectFile, new[] { new FilePath(removed) }, CodeFileBackupOrigin.MigrateCommand);
        File.Delete(removed);
        List<string> shown = CaptureDialogs();
        CodeFileMigrator migrator = CreateMigrator();

        migrator.RestoreLast(_projectFile);
        migrator.RestoreLast(_projectFile);

        shown.Last().ShouldBe("This project has no code file migration to restore.");
    }

    [Fact]
    public void RestoreLast_RestoresTheNextOlderMigration_TheSecondTime()
    {
        Directory.CreateDirectory(_codeRoot);
        string olderRemoved = _codeRoot + "ButtonRuntime.Generated.cs";
        string newerRemoved = _codeRoot + "IconRuntime.Generated.cs";
        File.WriteAllText(olderRemoved, "older");
        File.WriteAllText(newerRemoved, "newer");
        _backupService.Create(_projectFile, new[] { new FilePath(olderRemoved) }, CodeFileBackupOrigin.MigrateCommand);
        File.Delete(olderRemoved);
        _backupService.Create(_projectFile, new[] { new FilePath(newerRemoved) }, CodeFileBackupOrigin.MigrateCommand);
        File.Delete(newerRemoved);
        CaptureDialogs();
        CodeFileMigrator migrator = CreateMigrator();

        migrator.RestoreLast(_projectFile);
        File.Exists(olderRemoved).ShouldBeFalse();
        migrator.RestoreLast(_projectFile);

        File.ReadAllText(newerRemoved).ShouldBe("newer");
        File.ReadAllText(olderRemoved).ShouldBe("older");
    }

    // A migration that stopped has already put every file back.
    [Fact]
    public void RestoreLast_SaysThereIsNothingToRestore_AfterAMigrationThatStoppedAndPutEverythingBack()
    {
        Directory.CreateDirectory(_codeRoot);
        string generated = _codeRoot + "ButtonRuntime.Generated.cs";
        File.WriteAllText(generated, "generated");
        string source = _codeRoot + "Icon.cs";
        File.WriteAllText(source, "partial class Icon { int userField; }");
        // The destination's folder is a file, so the move fails after the generated file was removed.
        File.WriteAllText(_codeRoot + "Blocked", "not a folder");
        string destination = _codeRoot + "Blocked" + Path.DirectorySeparatorChar + "Icon.cs";
        OrphanCodeFileScanResult scan = new OrphanCodeFileScanResult(new[]
        {
            new OrphanCodeFile(new FilePath(generated), OrphanCodeFileKind.Generated, "Button"),
            new OrphanCodeFile(new FilePath(source), OrphanCodeFileKind.CustomCode, "Icon"),
        }, truncatedRoot: null, _codeRoot);
        _planner.Setup(p => p.CreatePlan(_project, _settings, scan.Orphans)).Returns(new CodeFileMigrationPlan(new[]
        {
            new CodeFileMigrationStep("Button", CodeFileMigrationAction.RemoveGenerated, new FilePath(generated)),
            new CodeFileMigrationStep("Icon", CodeFileMigrationAction.MoveCustomCode, new FilePath(source), new FilePath(destination)),
        }));
        List<string> shown = CaptureDialogs();
        CodeFileMigrator migrator = CreateMigrator(CreateRealApplier());

        migrator.Migrate(_project, _projectFile, _settings, scan);
        shown.Last().ShouldStartWith("The migration stopped:");
        File.ReadAllText(generated).ShouldBe("generated");
        migrator.RestoreLast(_projectFile);

        shown.Last().ShouldBe("This project has no code file migration to restore.");
    }

    // A move onto the stub codegen already wrote backs up that stub and records the same path as written.
    [Fact]
    public void RestoreLast_CountsEachFileOnce_AfterAMoveThatReplacedAStub()
    {
        Directory.CreateDirectory(_codeRoot + "Old");
        Directory.CreateDirectory(_codeRoot + "New");
        string source = _codeRoot + "Old" + Path.DirectorySeparatorChar + "Button.cs";
        string destination = _codeRoot + "New" + Path.DirectorySeparatorChar + "Button.cs";
        File.WriteAllText(source, "partial class Button { int userField; }");
        File.WriteAllText(destination, "partial class Button { }");
        OrphanCodeFileScanResult scan = GivenScanPlannedAs(new CodeFileMigrationStep(
            "Button", CodeFileMigrationAction.MoveCustomCode, new FilePath(source), new FilePath(destination)));
        List<string> shown = CaptureDialogs();
        CodeFileMigrator migrator = CreateMigrator(CreateRealApplier());

        migrator.Migrate(_project, _projectFile, _settings, scan);
        migrator.RestoreLast(_projectFile);

        File.ReadAllText(source).ShouldBe("partial class Button { int userField; }");
        File.ReadAllText(destination).ShouldBe("partial class Button { }");
        shown.Last().ShouldBe("Restored 2 file(s).");
    }

    [Fact]
    public void RestoreLast_LeavesOneCopyOfAMovedFile_WhenALaterSettingsEditRewroteIt()
    {
        Directory.CreateDirectory(_codeRoot + "Old");
        string source = _codeRoot + "Old" + Path.DirectorySeparatorChar + "Button.cs";
        string destination = _codeRoot + "New" + Path.DirectorySeparatorChar + "Button.cs";
        File.WriteAllText(source, "namespace UI; partial class Button { int userField; }");
        OrphanCodeFileScanResult scan = GivenScanPlannedAs(new CodeFileMigrationStep(
            "Button", CodeFileMigrationAction.MoveCustomCode, new FilePath(source), new FilePath(destination)));
        List<string> shown = CaptureDialogs();
        CodeFileMigrator migrator = CreateMigrator(CreateRealApplier());
        migrator.Migrate(_project, _projectFile, _settings, scan);
        RewriteInPlace(new[] { destination }, "namespace UI;", "namespace Game;");

        migrator.RestoreLast(_projectFile);

        File.Exists(source).ShouldBeFalse("putting it back would declare the class twice");
        File.ReadAllText(destination).ShouldBe("namespace Game; partial class Button { int userField; }");
    }

    // The new name shares nothing with the old, so only the move's recorded source pairs them.
    [Fact]
    public void RestoreLast_LeavesOneCopyOfAMovedAndRenamedFile_WhenItsNewCopyChangedSince()
    {
        Directory.CreateDirectory(_codeRoot + "Old");
        string source = _codeRoot + "Old" + Path.DirectorySeparatorChar + "ButtonRuntime.cs";
        string destination = _codeRoot + "New" + Path.DirectorySeparatorChar + "Button.cs";
        File.WriteAllText(source, "partial class Button { int userField; }");
        OrphanCodeFileScanResult scan = GivenScanPlannedAs(new CodeFileMigrationStep(
            "Button", CodeFileMigrationAction.MoveCustomCode, new FilePath(source), new FilePath(destination)));
        List<string> shown = CaptureDialogs();
        CodeFileMigrator migrator = CreateMigrator(CreateRealApplier());
        migrator.Migrate(_project, _projectFile, _settings, scan);
        File.AppendAllText(destination, "// edited");

        migrator.RestoreLast(_projectFile);

        File.Exists(source).ShouldBeFalse("putting it back would declare the class twice");
        shown.Last().ShouldContain(new FilePath(destination).FullPath);
    }

    [Fact]
    public void RestoreLast_ReportsAFileItCouldNotPutBack_InsteadOfThrowing()
    {
        string folder = _codeRoot + "Components";
        Directory.CreateDirectory(folder);
        string removed = folder + Path.DirectorySeparatorChar + "ButtonRuntime.Generated.cs";
        File.WriteAllText(removed, "generated");
        _backupService.Create(_projectFile, new[] { new FilePath(removed) }, CodeFileBackupOrigin.MigrateCommand);
        Directory.Delete(folder, recursive: true);
        // A file where the folder was, so the folder can't be recreated.
        File.WriteAllText(folder, "in the way");
        List<string> shown = CaptureDialogs();

        Should.NotThrow(() => CreateMigrator().RestoreLast(_projectFile));

        shown.Last().ShouldContain(new FilePath(removed).FullPath);
    }

    [Fact]
    public void RestoreLast_SaysAMovedFileWasDeleted_AndWhereTheCopiesAre()
    {
        Directory.CreateDirectory(_codeRoot + "Old");
        string source = _codeRoot + "Old" + Path.DirectorySeparatorChar + "Button.cs";
        string destination = _codeRoot + "New" + Path.DirectorySeparatorChar + "Button.cs";
        File.WriteAllText(source, "partial class Button { int userField; }");
        OrphanCodeFileScanResult scan = GivenScanPlannedAs(new CodeFileMigrationStep(
            "Button", CodeFileMigrationAction.MoveCustomCode, new FilePath(source), new FilePath(destination)));
        List<string> shown = CaptureDialogs();
        CodeFileMigrator migrator = CreateMigrator(CreateRealApplier());
        migrator.Migrate(_project, _projectFile, _settings, scan);
        File.Delete(destination);
        string folder = _backupService.List(_projectFile).Single().Folder;

        migrator.RestoreLast(_projectFile);

        shown.Last().ShouldBe("Restored 0 file(s).\n\n" +
            "These files were moved or deleted after the migration, so the files they replaced were not put back:\n" +
            "  " + new FilePath(destination).FullPath + "\n\n\n" +
            "To restore any of them by hand, the copies are in:\n" + folder + "\n\n" +
            "Its manifest.json lists where each numbered copy came from.");
    }

    [Fact]
    public void RestoreLast_AsksForARestoreByHand_WhenAnOlderBackupCantPairAnEditedFile()
    {
        string source = _codeRoot + "Old" + Path.DirectorySeparatorChar + "ButtonRuntime.cs";
        string destination = _codeRoot + "New" + Path.DirectorySeparatorChar + "Button.cs";
        Directory.CreateDirectory(_codeRoot + "Old");
        Directory.CreateDirectory(_codeRoot + "New");
        File.WriteAllText(source, "partial class ButtonRuntime { }");
        // Recorded without a source, as Gum 2026.12.13 did.
        CodeFileBackup backup = _backupService.Create(_projectFile, new[] { new FilePath(source) }, CodeFileBackupOrigin.MigrateCommand);
        File.WriteAllText(destination, "partial class Button { }");
        _backupService.AddCreatedFile(backup, new FilePath(destination));
        File.Delete(source);
        File.WriteAllText(destination, "partial class Button { int edited; }");
        List<string> shown = CaptureDialogs();

        CreateMigrator().RestoreLast(_projectFile);

        File.Exists(source).ShouldBeFalse();
        shown.Last().ShouldContain("nothing was removed or put back");
        shown.Last().ShouldContain(backup.Folder);
    }

    // Nothing was undone, so the backup isn't marked restored and an older one isn't restored on top.
    [Fact]
    public void RestoreLast_OffersTheSameBackupAgain_AfterARestoreByHandWasNeeded()
    {
        string source = _codeRoot + "Old" + Path.DirectorySeparatorChar + "ButtonRuntime.cs";
        string destination = _codeRoot + "New" + Path.DirectorySeparatorChar + "Button.cs";
        Directory.CreateDirectory(_codeRoot + "Old");
        Directory.CreateDirectory(_codeRoot + "New");
        File.WriteAllText(source, "partial class ButtonRuntime { }");
        _backupService.Create(_projectFile, new[] { new FilePath(source) }, CodeFileBackupOrigin.MigrateCommand);
        File.WriteAllText(source, "partial class ButtonRuntime { int userField; }");
        // Recorded without a source, as Gum 2026.12.13 did.
        CodeFileBackup backup = _backupService.Create(_projectFile, new[] { new FilePath(source) }, CodeFileBackupOrigin.MigrateCommand);
        File.WriteAllText(destination, "partial class Button { int userField; }");
        _backupService.AddCreatedFile(backup, new FilePath(destination));
        File.Delete(source);
        File.WriteAllText(destination, "partial class Button { int userField; int edited; }");
        List<string> shown = CaptureDialogs();
        CodeFileMigrator migrator = CreateMigrator();

        migrator.RestoreLast(_projectFile);
        migrator.RestoreLast(_projectFile);

        shown.Last().ShouldContain("nothing was removed or put back");
        shown.Last().ShouldContain(backup.Folder);
        File.Exists(source).ShouldBeFalse("the older backup's copy must not be put back");
    }

    // A settings edit's header rewrite: backs up, rewrites each file in place, records it as written.
    private CodeFileBackup RewriteInPlace(IReadOnlyList<string> files, string oldText, string newText,
        CodeFileBackupOrigin origin = CodeFileBackupOrigin.SettingsChange)
    {
        CodeFileBackup backup = _backupService.Create(_projectFile, files.Select(file => new FilePath(file)).ToList(), origin);
        foreach (string file in files)
        {
            File.WriteAllText(file, File.ReadAllText(file).Replace(oldText, newText));
            _backupService.AddCreatedFile(backup, new FilePath(file), new FilePath(file));
        }
        return backup;
    }

    // Makes a backup look like one written before the origin was recorded, renamed so it sorts by folderName; returns its new folder.
    private static string RemoveRecordedOrigin(CodeFileBackup backup, string folderName)
    {
        string manifestPath = Path.Combine(backup.Folder, "manifest.json");
        File.WriteAllText(manifestPath, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(manifestPath), "\"Origin\": \"\\w+\",", ""));
        File.ReadAllText(manifestPath).ShouldNotContain("\"Origin\"");
        string folder = Path.Combine(Path.GetDirectoryName(backup.Folder)!, folderName);
        Directory.Move(backup.Folder, folder);
        return folder;
    }

    private List<string> CaptureDialogs()
    {
        List<string> shown = new List<string>();
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()))
            .Callback((string text, string _, MessageDialogStyle? _) => shown.Add(text))
            .Returns(MessageDialogResult.Affirmative);
        return shown;
    }

    private CodeFileMigrationApplier CreateRealApplier()
    {
        Mock<INameVerifier> nameVerifier = new();
        string? whyNotValid;
        CommonValidationError error;
        nameVerifier.Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error)).Returns(true);
        CodeGenerationNameVerifier codeGenNameVerifier = new(nameVerifier.Object);
        FixedProjectDirectoryProvider directoryProvider = new(_codeRoot);
        CodeOutputElementSettingsManager elementSettingsManager = new(directoryProvider);
        CodeGenerator codeGenerator = new(codeGenNameVerifier, new LocalizationService(), elementSettingsManager, directoryProvider);
        CustomCodeHeaderRewriter rewriter = new(codeGenerator, new CustomCodeGenerator(codeGenerator, codeGenNameVerifier));
        return new CodeFileMigrationApplier(_backupService, new Mock<IFileCommands>().Object, rewriter, elementSettingsManager);
    }

    private OrphanCodeFileScanResult GivenScanPlannedAs(CodeFileMigrationStep step, bool isTruncated = false)
    {
        OrphanCodeFileScanResult scan = new OrphanCodeFileScanResult(
            new[] { new OrphanCodeFile(step.Source, OrphanCodeFileKind.Generated, step.ElementName) }, isTruncated ? _codeRoot : null, _codeRoot);
        _planner.Setup(p => p.CreatePlan(_project, _settings, scan.Orphans)).Returns(new CodeFileMigrationPlan(new[] { step }));
        return scan;
    }

    private CodeFileMigrator CreateMigrator(ICodeFileMigrationApplier? applier = null) => new CodeFileMigrator(
        _planner.Object, new CodeFileMigrationPlanFormatter(), applier ?? _applier.Object, _backupService, _regenerator.Object, _dialogService.Object);

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
