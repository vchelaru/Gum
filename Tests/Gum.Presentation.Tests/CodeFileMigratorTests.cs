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
using System.IO;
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
            Array.Empty<CodeFileBackupEntry>(), Array.Empty<CodeFileCreatedEntry>());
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

    [Fact]
    public void Migrate_AfterASettingsChange_NamesIt_AndStaysQuietWhenNothingMoved()
    {
        string change = "Output Library from MonoGame (deprecated) to Gum Forms (recommended)";
        OrphanCodeFileScanResult scan = GivenScanPlannedAs(new CodeFileMigrationStep(
            "Controls/Button", CodeFileMigrationAction.RemoveGenerated, new FilePath(_codeRoot + "ButtonRuntime.Generated.cs")));
        OrphanCodeFileScanResult nothing = new OrphanCodeFileScanResult(Array.Empty<OrphanCodeFile>(), isTruncated: false, _codeRoot);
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
        _backupService.Create(_projectFile, new[] { new FilePath(removed), new FilePath(edited) });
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
        _backupService.Create(_projectFile, new[] { new FilePath(handStarted) });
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
            new[] { new OrphanCodeFile(step.Source, OrphanCodeFileKind.Generated, step.ElementName) }, isTruncated, _codeRoot);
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
