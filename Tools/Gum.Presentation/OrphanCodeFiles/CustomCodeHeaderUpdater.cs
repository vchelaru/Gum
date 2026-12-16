using CodeOutputPlugin.Manager;
using Gum.DataTypes;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services.Dialogs;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ToolsUtilities;

namespace OrphanCodeFilePlugin;

/// <summary>Rewrites custom code headers after a namespace or inheritance settings change; see <see cref="CustomCodeHeaderUpdater"/>.</summary>
public interface ICustomCodeHeaderUpdater
{
    /// <summary>
    /// Lists every custom code file whose namespace or class header no longer matches
    /// <paramref name="projectSettings"/>, and rewrites them if the user confirms.
    /// <paramref name="previousSettings"/> are the settings before the edit, null when the caller has none.
    /// Returns the names of the elements it regenerated, empty when it changed nothing.
    /// </summary>
    IReadOnlyList<string> Update(GumProjectSave project, FilePath projectFile, CodeOutputProjectSettings projectSettings, string changeDescription,
        CodeOutputProjectSettings? previousSettings = null);
}

/// <summary>
/// After a Code tab edit changes the root namespace, folder namespaces or inheritance location,
/// rewrites each element's custom code file in place so it stays the same partial class as its
/// regenerated <c>.Generated.cs</c> (#5855). Files are backed up first as a safety copy; the undo is
/// changing the setting back, since restoring only the files would leave them out of step with it (#9186).
/// Shows nothing when every file already matches.
/// </summary>
public class CustomCodeHeaderUpdater : ICustomCodeHeaderUpdater
{
    private const string Title = "Update Custom Code";

    private readonly CodeGenerator _codeGenerator;
    private readonly CodeGenerationFileLocationsService _fileLocationsService;
    private readonly CodeOutputElementSettingsManager _elementSettingsManager;
    private readonly CustomCodeHeaderRewriter _headerRewriter;
    private readonly CodeFileBackupService _backupService;
    private readonly IElementCodeRegenerator _regenerator;
    private readonly IDialogService _dialogService;

    public CustomCodeHeaderUpdater(CodeGenerator codeGenerator, CodeGenerationFileLocationsService fileLocationsService,
        CodeOutputElementSettingsManager elementSettingsManager, CustomCodeHeaderRewriter headerRewriter,
        CodeFileBackupService backupService, IElementCodeRegenerator regenerator, IDialogService dialogService)
    {
        _codeGenerator = codeGenerator;
        _fileLocationsService = fileLocationsService;
        _elementSettingsManager = elementSettingsManager;
        _headerRewriter = headerRewriter;
        _backupService = backupService;
        _regenerator = regenerator;
        _dialogService = dialogService;
    }

    /// <inheritdoc/>
    public IReadOnlyList<string> Update(GumProjectSave project, FilePath projectFile, CodeOutputProjectSettings projectSettings, string changeDescription,
        CodeOutputProjectSettings? previousSettings = null)
    {
        List<Rewrite> rewrites = PlanRewrites(project, projectSettings, previousSettings?.InheritanceLocation);

        ///////////////////Early Out///////////////////
        if (rewrites.Count == 0)
        {
            return Array.Empty<string>();
        }

        string? codeRoot = _fileLocationsService.GetCodeOutputFolder(projectSettings);
        StringBuilder question = new StringBuilder(
            $"You changed {changeDescription}. These custom code files still declare the old namespace or class header, " +
            "so they would no longer be part of their element's class:\n\n");
        foreach (Rewrite rewrite in rewrites)
        {
            question.Append("  ").Append(CodeFileMigrationPlanFormatter.DisplayPath(rewrite.File, codeRoot)).Append('\n');
        }
        question.Append("\nUpdate them and regenerate their elements' code? A copy of each file is kept first.");

        MessageDialogStyle confirm = new MessageDialogStyle { AffirmativeText = "Update", NegativeText = "Cancel" };
        if (_dialogService.ShowMessage(question.ToString(), Title, confirm) != MessageDialogResult.Affirmative)
        {
            return Array.Empty<string>();
        }
        /////////////////End Early Out/////////////////

        string? error = Apply(projectFile, rewrites, out CodeFileBackup? backup);
        if (error != null)
        {
            _dialogService.ShowMessage(error, Title);
            return Array.Empty<string>();
        }

        foreach (Rewrite rewrite in rewrites)
        {
            _regenerator.Regenerate(rewrite.ElementName, projectSettings);
        }

        _dialogService.ShowMessage(
            $"Updated {rewrites.Count} file(s) and regenerated their elements' code.\n\n" +
            $"A copy of every file it changed is in:\n{backup?.Folder}\n\n" +
            CodeFileMigrator.GetSettingsChangeUndoInstructions(changeDescription, "update"),
            Title);
        return rewrites.Select(rewrite => rewrite.ElementName).ToList();
    }

    // Elements that never generate keep their custom code as it is: their generated half would not follow.
    private List<Rewrite> PlanRewrites(GumProjectSave project, CodeOutputProjectSettings projectSettings,
        InheritanceLocation? previousInheritanceLocation)
    {
        List<Rewrite> rewrites = new List<Rewrite>();
        foreach (ElementSave element in project.Screens.Cast<ElementSave>().Concat(project.Components))
        {
            CodeOutputElementSettings elementSettings = _elementSettingsManager.LoadOrCreateSettingsFor(element);
            if (elementSettings.GenerationBehavior == GenerationBehavior.NeverGenerate)
            {
                continue;
            }

            FilePath? file = _fileLocationsService.GetCustomCodeFileName(
                element, elementSettings, projectSettings, _codeGenerator.GetVisualApiForElement(element));
            if (file == null || !File.Exists(file.FullPath))
            {
                continue;
            }

            string contents;
            bool hasByteOrderMark;
            try
            {
                contents = File.ReadAllText(file.FullPath);
                hasByteOrderMark = HasByteOrderMark(file.FullPath);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                continue;
            }

            string updated = _headerRewriter.Rewrite(contents, element, elementSettings, projectSettings, previousInheritanceLocation);
            if (updated != contents)
            {
                rewrites.Add(new Rewrite(element.Name, new FilePath(Path.GetFullPath(file.FullPath)), updated, hasByteOrderMark));
            }
        }
        return rewrites;
    }

    // Each rewritten file is recorded as created, so Restore removes it and copies the original back.
    private string? Apply(FilePath projectFile, List<Rewrite> rewrites, out CodeFileBackup? backup)
    {
        backup = null;
        try
        {
            backup = _backupService.Create(projectFile, rewrites.Select(rewrite => rewrite.File).ToList(), CodeFileBackupOrigin.SettingsChange);
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            return "Could not back up the files, so nothing was changed: " + exception.Message;
        }

        try
        {
            foreach (Rewrite rewrite in rewrites)
            {
                UTF8Encoding encoding = new UTF8Encoding(rewrite.HasByteOrderMark);
                byte[] content = encoding.GetPreamble().Concat(encoding.GetBytes(rewrite.Contents)).ToArray();
                _backupService.WriteCreatedFile(backup, rewrite.File, content, rewrite.File);
            }
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            CodeFileRestoreResult rollback = _backupService.Restore(backup);
            return "The update stopped: " + exception.Message + rollback.DescribeRollback();
        }
        return null;
    }

    // A rewrite keeps the file's byte order mark, so only the header lines change.
    private static bool HasByteOrderMark(string path)
    {
        byte[] start = new byte[3];
        using FileStream stream = File.OpenRead(path);
        return stream.Read(start, 0, 3) == 3 && start[0] == 0xEF && start[1] == 0xBB && start[2] == 0xBF;
    }

    private sealed record Rewrite(string ElementName, FilePath File, string Contents, bool HasByteOrderMark);
}
