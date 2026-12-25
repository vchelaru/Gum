using Gum.DataTypes;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services.Dialogs;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ToolsUtilities;

namespace OrphanCodeFilePlugin;

/// <summary>
/// The Content menu's <b>Migrate Code Files</b> and <b>Restore Last Code File Migration</b>
/// commands: shows the plan for a finished orphan scan, applies it on confirmation, regenerates
/// the affected elements, and undoes the newest migration on request (#5846).
/// </summary>
public class CodeFileMigrator
{
    private const string MigrateTitle = "Migrate Code Files";
    private const string RestoreTitle = "Restore Last Code File Migration";
    private const string RestoreMenuPath = "Content > Restore Last Code File Migration";

    private readonly ICodeFileMigrationPlanner _planner;
    private readonly CodeFileMigrationPlanFormatter _formatter;
    private readonly ICodeFileMigrationApplier _applier;
    private readonly CodeFileBackupService _backupService;
    private readonly IElementCodeRegenerator _regenerator;
    private readonly IDialogService _dialogService;

    public CodeFileMigrator(ICodeFileMigrationPlanner planner, CodeFileMigrationPlanFormatter formatter,
        ICodeFileMigrationApplier applier, CodeFileBackupService backupService, IElementCodeRegenerator regenerator,
        IDialogService dialogService)
    {
        _planner = planner;
        _formatter = formatter;
        _applier = applier;
        _backupService = backupService;
        _regenerator = regenerator;
        _dialogService = dialogService;
    }

    /// <summary>
    /// Plans <paramref name="scan"/>'s orphans, shows the plan, and applies it if the user confirms.
    /// <paramref name="changeDescription"/> is set when a Code tab settings edit raised this; the
    /// prompt then names the edit, and shows nothing at all when no file needs to move.
    /// </summary>
    public void Migrate(GumProjectSave project, FilePath projectFile, CodeOutputProjectSettings projectSettings,
        OrphanCodeFileScanResult scan, string? changeDescription = null)
    {
        CodeFileMigrationPlan plan = _planner.CreatePlan(project, projectSettings, scan.Orphans);
        List<CodeFileMigrationStep> changing = plan.Steps.Where(step => !IsSkip(step.Action)).ToList();

        // The code root is null when Code Project Root names a folder not created yet; the plan still
        // holds the files under the previous root, listed with full paths.
        string message = _formatter.Format(plan, scan.CodeRoot, changeDescription);
        if (scan.TruncatedRoot != null)
        {
            message += "\n" + OrphanCodeFileScanService.GetTruncatedMessage(scan.TruncatedRoot);
        }
        if (scan.UnreadableSettings.Count > 0)
        {
            message += "\n" + OrphanCodeFileScanService.GetUnreadableSettingsMessage(scan.UnreadableSettings);
        }

        ///////////////////Early Out///////////////////
        if (changing.Count == 0)
        {
            // A settings edit raises this on every change, so one that moved nothing says nothing, unless files
            // that may have to move were not looked for.
            if (changeDescription == null || scan.UnreadableSettings.Count > 0)
            {
                _dialogService.ShowMessage(message, MigrateTitle);
            }
            return;
        }

        MessageDialogStyle confirm = new MessageDialogStyle { AffirmativeText = "Migrate", NegativeText = "Cancel" };
        if (_dialogService.ShowMessage(message, MigrateTitle, confirm) != MessageDialogResult.Affirmative)
        {
            return;
        }
        /////////////////End Early Out/////////////////

        CodeFileBackupOrigin origin = changeDescription == null ? CodeFileBackupOrigin.MigrateCommand : CodeFileBackupOrigin.SettingsChange;
        CodeFileMigrationResult result = _applier.Apply(projectFile, projectSettings, plan, origin);
        if (result.Error != null)
        {
            _dialogService.ShowMessage("The migration stopped: " + result.Error, MigrateTitle);
            return;
        }

        // Old generated files are gone, so each affected element needs its file at the current path.
        foreach (string elementName in changing.Select(step => step.ElementName).Distinct())
        {
            _regenerator.Regenerate(elementName, projectSettings);
        }

        _dialogService.ShowMessage(
            $"Migrated {changing.Count} file(s) and regenerated the affected elements' code.\n\n" +
            $"A copy of every file it changed is in:\n{result.Backup?.Folder}\n\n" +
            (changeDescription == null
                ? $"To undo it, use {RestoreMenuPath}."
                : GetSettingsChangeUndoInstructions(changeDescription, "migrate")) +
            (result.ByHand.Count == 0 ? "" : "\n\n" + DescribeByHand(result.ByHand)),
            MigrateTitle);
    }

    /// <summary>Tells the user which custom code files Gum could not update, and the edits to make.</summary>
    internal static string DescribeByHand(IReadOnlyList<string> files) =>
        "Could not update the namespace and class name in these custom code files. Edit them by hand so they match " +
        "the generated code.\n\n" + string.Join("\n\n", files);

    /// <summary>
    /// How to undo a code file change a settings edit raised: change the setting back, since restoring
    /// only the files would leave them out of step with it.
    /// </summary>
    internal static string GetSettingsChangeUndoInstructions(string changeDescription, string verb) =>
        $"To undo it, change the setting back ({changeDescription}). Gum then offers to {verb} the files again.";

    /// <summary>
    /// After a confirmation, undoes the project's newest migration started from the Content menu and reports
    /// files left as they were. Backups already restored, made for a settings edit, or with no recorded
    /// origin are skipped; see <see cref="CodeFileBackupOrigin"/>.
    /// </summary>
    public void RestoreLast(FilePath projectFile)
    {
        IReadOnlyList<CodeFileBackup> backups = _backupService.List(projectFile);
        CodeFileBackup? backup = backups.FirstOrDefault(candidate =>
            candidate.Origin == CodeFileBackupOrigin.MigrateCommand && !candidate.IsRestored);

        ///////////////////Early Out///////////////////
        if (backup == null)
        {
            string message = "This project has no code file migration to restore.";
            CodeFileBackup? unknown = backups.FirstOrDefault(candidate => candidate.Origin == CodeFileBackupOrigin.Unknown);
            if (unknown != null)
            {
                message += "\n\nBackups made by older versions of Gum don't record whether a settings change made them, " +
                    $"so they are not restored here. The newest one is in:\n{unknown.Folder}\n\n" +
                    "Its manifest.json lists where each numbered copy came from.";
            }
            _dialogService.ShowMessage(message, RestoreTitle);
            return;
        }

        string question = $"Put back the {backup.Entries.Count} code file(s) the last migration changed, and remove the " +
            $"{backup.CreatedFiles.Count} file(s) it wrote?\n\nAny file edited since the migration is left as it is.";
        if (_dialogService.ShowMessage(question, RestoreTitle, MessageDialogStyle.YesNo) != MessageDialogResult.Affirmative)
        {
            return;
        }
        /////////////////End Early Out/////////////////

        CodeFileRestoreResult result = _backupService.Restore(backup);

        StringBuilder report = new StringBuilder($"Restored {result.Restored.Count} file(s).");
        if (result.NeedsManualRestore)
        {
            report.Append("\n\nThis backup was made by a Gum version that didn't record which file each written file came from, " +
                "and some of them changed after the migration, so nothing was removed or put back.");
        }
        AppendFiles(report, "These files changed after the migration, so they were left as they are:",
            result.SkippedBecauseChanged.Except(result.Missing));
        AppendFiles(report, "These files were moved or deleted after the migration, so the files they replaced were not put back:",
            result.Missing);
        AppendFiles(report, "These files could not be put back or removed (locked, or their folder is blocked):",
            result.CouldNotRestore);
        if (result.NeedsManualRestore || result.Missing.Count > 0 || result.CouldNotRestore.Count > 0)
        {
            report.Append($"\n\nTo restore any of them by hand, the copies are in:\n{backup.Folder}\n\n" +
                "Its manifest.json lists where each numbered copy came from.");
        }
        _dialogService.ShowMessage(report.ToString(), RestoreTitle);
    }

    private static void AppendFiles(StringBuilder report, string heading, IEnumerable<FilePath> files)
    {
        List<FilePath> list = files.ToList();
        if (list.Count == 0)
        {
            return;
        }
        report.Append("\n\n").Append(heading).Append('\n');
        foreach (FilePath file in list)
        {
            report.Append("  ").Append(file.FullPath).Append('\n');
        }
    }

    private static bool IsSkip(CodeFileMigrationAction action) =>
        action == CodeFileMigrationAction.SkipConflict || action == CodeFileMigrationAction.SkipNoElement;
}
