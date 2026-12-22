using System.IO;
using System.Threading.Tasks;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices.Upgrading;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;

namespace Gum.Plugins.ProjectUpgrade;

/// <summary>Upgrades the open project to the newest file version, behind the Content menu's item.</summary>
public class ProjectUpgradeLogic
{
    private readonly IProjectState _projectState;
    private readonly IProjectManager _projectManager;
    private readonly IProjectUpgradeChecker _checker;
    private readonly IProjectVersionUpgrader _upgrader;
    private readonly IFileCommands _fileCommands;
    private readonly IDialogService _dialogService;
    private readonly IGuiCommands _guiCommands;
    private readonly IFileSystemRevealService _fileSystemRevealService;

    /// <summary>Creates the logic over the tool's services.</summary>
    public ProjectUpgradeLogic(IProjectState projectState, IProjectManager projectManager, IProjectUpgradeChecker checker,
        IProjectVersionUpgrader upgrader, IFileCommands fileCommands, IDialogService dialogService, IGuiCommands guiCommands,
        IFileSystemRevealService fileSystemRevealService)
    {
        _projectState = projectState;
        _projectManager = projectManager;
        _checker = checker;
        _upgrader = upgrader;
        _fileCommands = fileCommands;
        _dialogService = dialogService;
        _guiCommands = guiCommands;
        _fileSystemRevealService = fileSystemRevealService;
    }

    /// <summary>The command's name in its menu item, dialog and messages.</summary>
    public static string CommandName => $"Upgrade Project to Version {GumProjectSave.NativeVersion}";

    /// <summary>Whether a saved project below the newest version is open.</summary>
    public bool CanUpgrade => _projectState.GumProjectSave is { FullFileName.Length: > 0 } project
        && project.Version < GumProjectSave.NativeVersion;

    /// <summary>
    /// Saves unsaved edits, shows what the upgrade changes, and when the user confirms upgrades the files on disk and
    /// opens the project again.
    /// </summary>
    public async Task UpgradeCurrentProjectAsync()
    {
        if (!CanUpgrade || _projectState.GumProjectSave is not { FullFileName: { } projectFileName } project)
        {
            return;
        }
        if (_projectManager.HaveErrorsOccurredLoadingProject)
        {
            _dialogService.ShowMessage(
                "This project had errors when it was opened, so upgrading it could lose data. Fix the errors and open the project again first.",
                CommandName);
            return;
        }
        // The upgrade works on the files on disk, and the check below must see what is in them.
        if (!_fileCommands.SaveUnsavedChangesBefore(CommandName))
        {
            return;
        }

        ProjectUpgradeReport report = _checker.Check(project, GumProjectSave.NativeVersion);
        // The dialog shortens long lists and closes before the user follows up on them.
        foreach (ProjectUpgradeWarning warning in report.Warnings)
        {
            _guiCommands.PrintOutput($"{CommandName}: {warning.FullText}");
        }
        ProjectUpgradeDialogViewModel dialog = new ProjectUpgradeDialogViewModel(
            Path.GetFileName(projectFileName), project.Version, GumProjectSave.NativeVersion, report, _fileSystemRevealService);
        if (!_dialogService.Show(dialog))
        {
            return;
        }

        string? error = _upgrader.Upgrade(projectFileName, GumProjectSave.NativeVersion);
        if (error != null)
        {
            _dialogService.ShowMessage($"The project was not upgraded.\n\n{error}", CommandName);
            return;
        }

        await _fileCommands.LoadProjectAsync(projectFileName);
        _guiCommands.PrintOutput($"Upgraded \"{Path.GetFileName(projectFileName)}\" to version {GumProjectSave.NativeVersion}.");
    }
}
