using System;
using Gum.ViewModels;
using Gum.Commands;
using Gum.Managers;
using Gum.DataTypes;
using Gum.Plugins.BaseClasses;
using Gum.ToolStates;
using System.ComponentModel.Composition;
using System.Threading.Tasks;
using Gum.Services.Dialogs;
using Gum.Services;
using Gum.Services.Fonts;

namespace Gum.Plugins.Fonts;

/// <summary>
/// The Content menu's font cache entries (clear, re-create missing, force re-create, view) and the
/// missing-font creation scheduled after a project loads. Shared by both heads; the logic is
/// <see cref="FontCacheLogic"/>.
/// </summary>
[Export(typeof(PluginBase))]
public class MainFontPlugin : CorePriorityPlugin
{
    private readonly IFontManager _fontManager;
    private readonly FontCacheLogic _fontCacheLogic;
    private readonly IFileSystemRevealService _fileSystemRevealService;

    [ImportingConstructor]
    public MainFontPlugin(
        IGuiCommands guiCommands,
        IFontManager fontManager,
        IDialogService dialogService,
        IProjectState projectState,
        IDispatcher dispatcher,
        IFileSystemRevealService fileSystemRevealService,
        IWireframeCommands wireframeCommands,
        IProjectFontWarmUp fontWarmUp)
    {
        _fontManager = fontManager;
        _fileSystemRevealService = fileSystemRevealService;
        _fontCacheLogic = new FontCacheLogic(fontManager, dialogService, projectState, dispatcher, wireframeCommands, fontWarmUp);
    }

    public override void StartUp()
    {
        AddMenuEntry(new[] { "Content", "Clear Font Cache" }, async () => await HandleClearFontCache(), ContextMenuIconKeys.ClearCache);
        AddMenuEntry(new[] { "Content", "Re-create missing font files" }, async () => await HandleRefreshFontCache(forceRecreate: false), ContextMenuIconKeys.Regenerate);
        AddMenuEntry(new[] { "Content", "Force re-create all font files" }, async () => await HandleRefreshFontCache(forceRecreate: true), ContextMenuIconKeys.ForceRegenerate);
        AddMenuEntry(new[] { "Content", "View Font Cache" }, HandleViewFontCache, ContextMenuIconKeys.Fonts);



        this.ProjectLoad += HandleProjectLoaded;

    }

    private void HandleProjectLoaded(GumProjectSave save)
    {
        // Runs before the canvas shows the project: this is a priority plugin.
        _fontManager.ForgetFailedFonts();
        _fontCacheLogic.ScheduleMissingFontCreationForLoadedProject();
    }

    private async Task HandleClearFontCache()
    {
        try
        {
            await _fontManager.DeleteFontCacheFolderAfterRebuilds();
        }
        catch (Exception exception)
        {
            _dialogService.ShowMessage("Error deleting font cache:\n" + exception);
        }
    }

    private void HandleViewFontCache()
    {
        string folder = _fontCacheLogic.GetOrCreateFontCacheFolder();
        _fileSystemRevealService.OpenFolder(folder);
    }

    private async Task HandleRefreshFontCache(bool forceRecreate) =>
        await _fontCacheLogic.RefreshFontCache(forceRecreate);
}
