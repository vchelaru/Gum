using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Diagnostics;
using Gum.Services.Dialogs;
using Gum.Services.Fonts;
using Gum.ToolStates;
using RenderingLibrary.Graphics.Fonts;
using ToolsUtilities;

namespace Gum.Plugins.FontsPlugin;

/// <summary>
/// What <see cref="FontsChangeLogic.HandlePropertyChanged"/> reports back for the plugin, which owns
/// the cached font character file path.
/// </summary>
public class FontsChangeResult
{
    /// <summary>True when the changed property was <see cref="FontsViewModel.UseFontCharacterFile"/>.</summary>
    public bool FontCharacterFileChanged { get; init; }

    /// <summary>The new font character file path; only meaningful when <see cref="FontCharacterFileChanged"/> is true.</summary>
    public FilePath? FontCharacterFileAbsolute { get; init; }
}

/// <summary>
/// What happens when something on the Fonts tab changes: the view model is written to the project, the
/// baked fonts are made again when a range or the generator changed, and the project is saved and the
/// canvas refreshed. Kept out of the plugin so it can be tested without plugin composition.
/// </summary>
public class FontsChangeLogic
{
    private readonly IFontManager _fontManager;
    private readonly IDialogService _dialogService;
    private readonly IProjectState _projectState;
    private readonly IFileCommands _fileCommands;
    private readonly IWireframeCommands _wireframeCommands;
    private readonly IGuiCommands _guiCommands;
    private readonly IPluginManager _pluginManager;

    /// <summary>Creates the logic over the tool services it acts through.</summary>
    public FontsChangeLogic(
        IFontManager fontManager,
        IDialogService dialogService,
        IProjectState projectState,
        IFileCommands fileCommands,
        IWireframeCommands wireframeCommands,
        IGuiCommands guiCommands,
        IPluginManager pluginManager)
    {
        _fontManager = fontManager;
        _dialogService = dialogService;
        _projectState = projectState;
        _fileCommands = fileCommands;
        _wireframeCommands = wireframeCommands;
        _guiCommands = guiCommands;
        _pluginManager = pluginManager;
    }

    /// <summary>Reacts to <paramref name="propertyName"/> changing on <paramref name="viewModel"/>.</summary>
    public async Task<FontsChangeResult> HandlePropertyChanged(FontsViewModel viewModel, string? propertyName)
    {
        if (viewModel.IsUpdatingFromModel)
        {
            // While the page fills, it shows what the project has, so this writes nothing.
            ProjectSettingLog.WriteIfNotApplied(viewModel, propertyName, _projectState.GumProjectSave, "the page is still loading");
            return new FontsChangeResult();
        }

        // View-only state (the font list, the derived read-only flag) is not project data.
        if (propertyName is nameof(FontsViewModel.AvailableFonts) or nameof(FontsViewModel.IsFontRangesReadOnly))
        {
            return new FontsChangeResult();
        }

        GumProjectSave? project = _projectState.GumProjectSave;
        List<(string?, string)> entriesBefore = GetEntryKeys(project);

        Dictionary<string, string>? settingsBefore = ProjectSettingLog.Read(project);
        viewModel.ApplyToModelObjects();
        if (!ProjectSettingLog.WriteChanges(settingsBefore, project))
        {
            ProjectSettingLog.WriteIfNotApplied(viewModel, propertyName, project, "the page holds another project");
        }

        bool shouldSaveAndRefresh = true;
        bool shouldReloadContent = false;
        bool fontCharacterFileChanged = false;
        FilePath? fontCharacterFileAbsolute = null;

        switch (propertyName)
        {
            case nameof(FontsViewModel.Entries):
                if (TryFixRanges(viewModel))
                {
                    // Setting the fixed range raises Entries again, which comes back through here.
                    return new FontsChangeResult();
                }

                if (GetEntryKeys(project).SequenceEqual(entriesBefore))
                {
                    // A row with no font yet, or an edit that left every saved value as it was.
                    return new FontsChangeResult();
                }

                // An invalid range is saved as typed (the Errors tab reports it) but never baked.
                if (viewModel.Entries.All(entry => BmfcSave.GetIfIsValidRange(entry.Ranges)))
                {
                    FontRemakeResult result = await RemakeFonts(project, "re-create it with the new font range values");
                    // Also when the cache could not be cleared: the canvas then makes the fonts it shows again.
                    shouldReloadContent = !result.WasSkipped;
                }
                break;
            case nameof(FontsViewModel.UseFontCharacterFile):
                fontCharacterFileChanged = true;
                if (viewModel.UseFontCharacterFile)
                {
                    FilePath absolute = new FilePath(_projectState.ProjectDirectory + ".gumfcs");
                    fontCharacterFileAbsolute = absolute;

                    if (System.IO.File.Exists(absolute.FullPath))
                    {
                        viewModel.DefaultEntry.Ranges = BmfcSave.GenerateRangesFromFile(absolute.FullPath);
                    }
                }
                else
                {
                    fontCharacterFileAbsolute = null;
                    viewModel.DefaultEntry.Ranges = BmfcSave.DefaultRanges;
                }
                break;
            case nameof(FontsViewModel.PackFontsIntoSharedAtlas):
                // Every font moves into (or out of) the shared atlas. Clearing the cache also removes the
                // PNGs the old layout used; keeping it regenerates every font over the files in place.
                bool clearCache = _dialogService.ShowYesNoMessage(
                    "Every font will be generated again. Clear the FontCache folder first?\n\n" +
                    "Yes deletes the folder, so PNGs the old layout used are removed. No keeps the existing files and regenerates over them.",
                    "Regenerate fonts");
                if (clearCache)
                {
                    shouldReloadContent = (await RemakeFonts(project, "regenerate every font for the shared atlas setting")).WasMade;
                }
                else if (project != null)
                {
                    await _fontManager.CreateAllMissingFontFiles(project, forceRecreate: true);
                    shouldReloadContent = true;
                }
                break;
            case nameof(FontsViewModel.FontGenerator):
                // Some rows are available only with KernSmith. They are read again before the slow remake.
                viewModel.NotifyReloaded();
                FontRemakeResult generatorResult = await RemakeFonts(project, "re-create it with the new font generator");
                shouldReloadContent = generatorResult.WasMade;
                // Even when a newer change does the remaking: the warnings depend on the generator.
                if (generatorResult.ClearError == null)
                {
                    _guiCommands.RefreshVariables(force: true);
                }
                break;
        }

        if (propertyName != null)
        {
            _pluginManager.ProjectPropertySet(propertyName);
        }

        if (shouldSaveAndRefresh)
        {
            _wireframeCommands.Refresh(forceLayout: true, forceReloadContent: shouldReloadContent);
            _fileCommands.TryAutoSaveProject();
        }

        return new FontsChangeResult
        {
            FontCharacterFileChanged = fontCharacterFileChanged,
            FontCharacterFileAbsolute = fontCharacterFileAbsolute
        };
    }

    /// <summary>Fixes ranges that only have spaces in them; true when any row changed.</summary>
    private static bool TryFixRanges(FontsViewModel viewModel)
    {
        bool changed = false;
        foreach (FontRangeEntryViewModel entry in viewModel.Entries.ToList())
        {
            if (!BmfcSave.GetIfIsValidRange(entry.Ranges))
            {
                string fixedRange = BmfcSave.TryFixRange(entry.Ranges);
                if (fixedRange != entry.Ranges)
                {
                    entry.Ranges = fixedRange;
                    changed = true;
                }
            }
        }
        return changed;
    }

    private static List<(string?, string)> GetEntryKeys(GumProjectSave? project) =>
        project?.FontRangeEntries.Select(entry => (entry.FontFamily, entry.Ranges)).ToList() ?? new List<(string?, string)>();

    /// <summary>Clears the baked fonts and makes the missing ones again, with a message when the cache could not be cleared.</summary>
    private async Task<FontRemakeResult> RemakeFonts(GumProjectSave? project, string whyClearing)
    {
        FontRemakeResult result = await _fontManager.RemakeAllFonts(project);
        if (result.ClearError != null)
        {
            _dialogService.ShowMessage(
                $"Attempted to clear the font cache to {whyClearing} but was unable to do so:\n\n{result.ClearError}");
        }
        return result;
    }
}
