using System;
using System.ComponentModel;
using System.ComponentModel.Composition;
using System.Linq;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Plugins;
using Gum.Plugins.BaseClasses;
using Gum.Plugins.FontsPlugin;
using Gum.ProjectServices;
using Gum.Services;
using Gum.Services.Fonts;
using Gum.SettingsWindow;
using Gum.ToolStates;
using RenderingLibrary.Graphics.Fonts;
using ToolsUtilities;

namespace Gum.Avalonia.Plugins.Fonts;

/// <summary>
/// The Fonts page of the Settings window: the character ranges per font and the font generation settings.
/// Keeps <see cref="FontsViewModel"/> in step with the loaded project and hands each change to
/// <see cref="FontsChangeLogic"/>, and keeps the project-wide ranges in step with the project's
/// .gumfcs font character file while one is in use.
/// </summary>
[Export(typeof(PluginBase))]
public class MainFontsPlugin : PluginBase, IPriorityPlugin
{
    private readonly IFontManager _fontManager;
    private readonly IWireframeCommands _wireframeCommands;
    private readonly IDispatcher _dispatcher;
    private readonly IProjectState _projectState;
    private readonly IPluginManager _pluginManager;

    private FontsViewModel _viewModel = null!;
    private FontsChangeLogic _changeLogic = null!;
    private FilePath? _fontCharacterFileAbsolute;

    /// <summary>Creates the plugin over the tool services it acts through.</summary>
    [ImportingConstructor]
    public MainFontsPlugin(
        IFontManager fontManager,
        IWireframeCommands wireframeCommands,
        IDispatcher dispatcher,
        IProjectState projectState,
        IPluginManager pluginManager)
    {
        _fontManager = fontManager;
        _wireframeCommands = wireframeCommands;
        _dispatcher = dispatcher;
        _projectState = projectState;
        _pluginManager = pluginManager;
    }

    /// <inheritdoc/>
    public override string FriendlyName => "Font Settings";

    /// <inheritdoc/>
    public override Version Version => new Version();

    /// <inheritdoc/>
    public override void StartUp()
    {
        _changeLogic = new FontsChangeLogic(
            _fontManager,
            _dialogService,
            _projectState,
            _fileCommands,
            _wireframeCommands,
            _guiCommands,
            _pluginManager);

        _viewModel = new FontsViewModel();
        _viewModel.PropertyChanged += HandlePropertyChanged;

        this.ProjectLoad += HandleProjectLoad;
        this.ReactToFileChanged += HandleFileChanged;

        // The head resolves the view model to its view (SettingsPageViewRegistry).
        AddSettingsPage(new SettingsPage(SettingsPageIds.Fonts, "Fonts", SettingsSection.Project, _viewModel, order: 2)
        {
            Activated = Reload,
            SearchTerms = () => new FontsRows(_viewModel).SearchTerms(),
            // Words a user may search for that are not a row label or hint.
            Keywords = new[]
            {
                "Character Ranges", "Use Font Character File", "gumfcs", "Add Font Range", "Font Generator", "kernsmith",
                "Font Spacing Horizontal", "Font Spacing Vertical", "glyph spacing", "Auto-Size Font Outputs", "atlas",
            },
        });
    }

    /// <inheritdoc/>
    public override bool ShutDown(PluginShutDownReason shutDownReason) => true;

    private void HandleProjectLoad(GumProjectSave project)
    {
        _viewModel.SetFrom(project);
        UseCharacterFileRangesWhenInUse();
    }

    // Shown each time the page is opened, so it reflects the project as it is now.
    private void Reload()
    {
        try
        {
            if (_projectState.GumProjectSave is not { } project)
            {
                return;
            }

            _viewModel.SetFrom(project);
            UseCharacterFileRangesWhenInUse();
            RefreshFontUsage(project);
            _viewModel.NotifyReloaded();
        }
        catch (Exception ex)
        {
            _guiCommands.PrintOutput($"Error showing the font settings:\n{ex}");
        }
    }

    /// <summary>While the project uses a .gumfcs file, its characters are the project-wide ranges.</summary>
    private void UseCharacterFileRangesWhenInUse()
    {
        if (!_viewModel.UseFontCharacterFile)
        {
            _fontCharacterFileAbsolute = null;
            return;
        }

        FilePath absolute = new FilePath(_projectState.ProjectDirectory + ".gumfcs");
        _fontCharacterFileAbsolute = absolute;

        if (System.IO.File.Exists(absolute.FullPath))
        {
            _viewModel.DefaultEntry.Ranges = BmfcSave.GenerateRangesFromFile(absolute.FullPath);
        }
    }

    /// <summary>Offers the fonts the project uses, and warns on rows for a font no Text uses.</summary>
    private void RefreshFontUsage(GumProjectSave project)
    {
        System.Collections.Generic.IReadOnlyList<BmfcSave> fonts = FontRangeEntryChecker.CollectFonts(project);
        _viewModel.UpdateFontUsage(
            FontRangeEntryChecker.GetUsedFontNames(fonts),
            FontRangeEntryChecker.FindUnmatchedEntries(project, fonts).Select(entry => entry.FontFamily!.Trim()));
    }

    private async void HandlePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        FontsChangeResult result = await _changeLogic.HandlePropertyChanged(_viewModel, e.PropertyName);

        if (result.FontCharacterFileChanged)
        {
            _fontCharacterFileAbsolute = result.FontCharacterFileAbsolute;
        }

        if (e.PropertyName == nameof(FontsViewModel.Entries) && !_viewModel.IsUpdatingFromModel
            && _projectState.GumProjectSave is { } project)
        {
            RefreshFontUsage(project);
        }
    }

    private async void HandleFileChanged(FilePath file)
    {
        if (_fontCharacterFileAbsolute == null || file != _fontCharacterFileAbsolute)
        {
            return;
        }

        if (System.IO.File.Exists(_fontCharacterFileAbsolute.FullPath))
        {
            string ranges = BmfcSave.GenerateRangesFromFile(_fontCharacterFileAbsolute.FullPath);

            // The changed ranges save and rebuild the fonts, as when they are typed.
            _dispatcher.Invoke(() => _viewModel.DefaultEntry.Ranges = ranges);

            // That rebuild waits until every row is valid, which must not hold back the file's characters.
            if (_viewModel.Entries.Any(entry => !BmfcSave.GetIfIsValidRange(entry.Ranges))
                && _projectState.GumProjectSave is { } project)
            {
                await _fontManager.RemakeAllFonts(project);
            }
        }
    }
}
