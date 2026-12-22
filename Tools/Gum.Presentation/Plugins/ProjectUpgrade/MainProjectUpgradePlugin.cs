using System;
using System.ComponentModel.Composition;
using Gum.Commands;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Menus;
using Gum.Plugins.BaseClasses;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.ProjectServices.Upgrading;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.ViewModels;

namespace Gum.Plugins.ProjectUpgrade;

/// <summary>Adds the Content menu's "Upgrade Project to Version N…" item. The logic is <see cref="ProjectUpgradeLogic"/>.</summary>
[Export(typeof(PluginBase))]
public class MainProjectUpgradePlugin : CorePriorityPlugin
{
    private readonly ProjectUpgradeLogic _logic;
    private MenuItemModel? _menuItem;

    /// <summary>Creates the plugin.</summary>
    [ImportingConstructor]
    public MainProjectUpgradePlugin(
        IProjectState projectState,
        IProjectManager projectManager,
        IFileCommands fileCommands,
        IDialogService dialogService,
        IGuiCommands guiCommands,
        IFileSystemRevealService fileSystemRevealService,
        IFileWatchIgnoreList fileWatchIgnoreList)
    {
        _dialogService = dialogService;
        ProjectVersionUpgrader upgrader = new ProjectVersionUpgrader(
            new ProjectLoader(), new ProjectSaver(new StateVariableSorter(), fileWatchIgnoreList));
        _logic = new ProjectUpgradeLogic(projectState, projectManager, new ProjectUpgradeChecker(), upgrader, fileCommands,
            dialogService, guiCommands, fileSystemRevealService);
    }

    /// <summary>The menu item's text.</summary>
    public static string MenuHeader => ProjectUpgradeLogic.CommandName + "…";

    /// <inheritdoc/>
    public override void StartUp()
    {
        _menuItem = AddMenuEntry(new[] { "Content", MenuHeader }, HandleUpgrade, ContextMenuIconKeys.UpgradeProject);
        UpdateIsEnabled();
        ProjectLoad += _ => UpdateIsEnabled();
        // A new project gets its file, and so its place on disk, on its first save.
        AfterProjectSave += _ => UpdateIsEnabled();
    }

    private void UpdateIsEnabled()
    {
        if (_menuItem != null)
        {
            _menuItem.IsEnabled = _logic.CanUpgrade;
        }
    }

    private async void HandleUpgrade()
    {
        try
        {
            await _logic.UpgradeCurrentProjectAsync();
        }
        catch (Exception ex)
        {
            _dialogService.ShowMessage($"Error upgrading the project:\n{ex.Message}", ProjectUpgradeLogic.CommandName);
        }
    }
}
