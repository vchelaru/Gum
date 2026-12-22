using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Diagnostics;
using Gum.Localization;
using Gum.Managers;
using Gum.Plugins;
using Gum.ProjectServices;
using Gum.ToolStates;
using Gum.Wireframe;
using ToolsUtilities;

namespace Gum.Plugins.PropertiesWindowPlugin;

/// <summary>
/// Decision logic for what happens when a property on <see cref="ProjectPropertiesViewModel"/>
/// changes - path normalization, and deciding whether the project should be saved and the
/// wireframe refreshed. Extracted from
/// <c>MainPropertiesWindowPlugin</c> (which stays a thin MEF wrapper owning the properties
/// window/control) so this logic can be constructed and tested without plugin composition.
/// </summary>
public class ProjectPropertiesChangeLogic
{
    private readonly IProjectManager _projectManager;
    private readonly IProjectState _projectState;
    private readonly IWireframeObjectManager _wireframeObjectManager;
    private readonly IFileCommands _fileCommands;
    private readonly IWireframeCommands _wireframeCommands;
    private readonly IPluginManager _pluginManager;
    private readonly ILocalizationService _localizationService;
    private readonly IProjectRestrictions _projectRestrictions;
    private readonly IGuiCommands _guiCommands;

    public ProjectPropertiesChangeLogic(
        IProjectManager projectManager,
        IProjectState projectState,
        IWireframeObjectManager wireframeObjectManager,
        IFileCommands fileCommands,
        IWireframeCommands wireframeCommands,
        IPluginManager pluginManager,
        ILocalizationService localizationService,
        IProjectRestrictions projectRestrictions,
        IGuiCommands guiCommands)
    {
        _projectManager = projectManager;
        _projectState = projectState;
        _wireframeObjectManager = wireframeObjectManager;
        _fileCommands = fileCommands;
        _wireframeCommands = wireframeCommands;
        _pluginManager = pluginManager;
        _localizationService = localizationService;
        _projectRestrictions = projectRestrictions;
        _guiCommands = guiCommands;
    }

    /// <summary>
    /// Reacts to a single property changing on <paramref name="viewModel"/>: applies the view
    /// model back onto the loaded project, runs any property-specific side effect (path
    /// normalization, etc.), and saves/refreshes the wireframe when needed.
    /// </summary>
    public void HandlePropertyChanged(ProjectPropertiesViewModel viewModel, string? propertyName)
    {
        if (viewModel.IsUpdatingFromModel)
        {
            // While the page fills, it shows what the project has, so this writes nothing.
            ProjectSettingLog.WriteIfNotApplied(viewModel, propertyName, _projectState.GumProjectSave, "the page is still loading");
            return;
        }

        // View-only state (the language list) is not project data.
        if (propertyName is nameof(ProjectPropertiesViewModel.AvailableLanguages))
        {
            return;
        }

        if (TryMakePathRelative(viewModel, propertyName))
        {
            // The relative path came through here on its own and did the rest.
            return;
        }

        GumProjectSave? project = _projectState.GumProjectSave;
        Dictionary<string, string>? settingsBefore = ProjectSettingLog.Read(project);
        viewModel.ApplyToModelObjects();
        if (!ProjectSettingLog.WriteChanges(settingsBefore, project))
        {
            ProjectSettingLog.WriteIfNotApplied(viewModel, propertyName, project, "the page holds another project");
        }

        bool shouldSaveAndRefresh = true;
        switch (propertyName)
        {
            case nameof(viewModel.LocalizationFiles):
                _fileCommands.LoadLocalizationFile();
                _wireframeObjectManager.RefreshAll(forceLayout: true, forceReloadTextures: false);
                break;
            case nameof(viewModel.LanguageName):
                int languageIdx = _localizationService.Languages.ToList().IndexOf(viewModel.LanguageName) + 1;
                if (languageIdx > 0 && languageIdx != viewModel.LanguageIndex)
                {
                    viewModel.LanguageIndex = languageIdx;
                    _localizationService.CurrentLanguage = languageIdx;
                }
                else
                {
                    shouldSaveAndRefresh = false;
                }
                break;
            case nameof(viewModel.LanguageIndex):
                _localizationService.CurrentLanguage = viewModel.LanguageIndex;
                break;
            case nameof(viewModel.EngineProfile):

                // Applies the profile the way a change to the profile file does: the tree, Standards palette,
                // canvas and Variables tab all read the restrictions.
                _projectRestrictions.Reload();
                _wireframeObjectManager.RefreshAll(true, true);
                _guiCommands.RefreshVariables(force: true);
                _fileCommands.TryAutoSaveProject();
                shouldSaveAndRefresh = false;
                break;
            case nameof(viewModel.ShowCheckerBackground):
                // Checkerboard visibility is handled via WireframePropertyChanged,
                // so skip the wireframe refresh to avoid resetting the texture
                // coordinates tab camera position.
                _fileCommands.TryAutoSaveProject();
                shouldSaveAndRefresh = false;
                break;
        }

        if (propertyName != null)
        {
            _pluginManager.ProjectPropertySet(propertyName);
        }

        if (shouldSaveAndRefresh)
        {
            _wireframeCommands.Refresh(forceLayout: true, forceReloadContent: false);

            _fileCommands.TryAutoSaveProject();
        }
    }

    /// <summary>
    /// Makes an absolute path behind <paramref name="propertyName"/> relative to the project, so the project file stays
    /// portable; true when it did, which raised a change of its own that saves the whole page. An unsaved project has no
    /// directory to be relative to, so its paths stay absolute.
    /// </summary>
    private bool TryMakePathRelative(ProjectPropertiesViewModel viewModel, string? propertyName)
    {
        string? projectDirectory = _projectState.ProjectDirectory;
        switch (propertyName)
        {
            case nameof(viewModel.LocalizationFiles):
                List<string> relativeFiles = viewModel.LocalizationFiles
                    .Select(file => ProjectRelativePaths.ToProjectRelative(file, projectDirectory)).ToList();
                if (relativeFiles.SequenceEqual(viewModel.LocalizationFiles))
                {
                    return false;
                }
                viewModel.LocalizationFiles = relativeFiles;
                return true;
            // Any of these, because the file can be absolute from before the project was saved.
            case nameof(viewModel.SinglePixelTextureFile):
            case nameof(viewModel.SinglePixelTextureTop):
            case nameof(viewModel.SinglePixelTextureLeft):
            case nameof(viewModel.SinglePixelTextureRight):
            case nameof(viewModel.SinglePixelTextureBottom):
                string relativeTexture = ProjectRelativePaths.ToProjectRelative(viewModel.SinglePixelTextureFile, projectDirectory);
                if (relativeTexture == viewModel.SinglePixelTextureFile)
                {
                    return false;
                }
                viewModel.SinglePixelTextureFile = relativeTexture;
                return true;
            case nameof(viewModel.EngineProfile):
                string? relativeProfile = ProjectRelativePaths.ToProjectRelativeReference(viewModel.EngineProfile, projectDirectory);
                if (relativeProfile == viewModel.EngineProfile)
                {
                    return false;
                }
                viewModel.EngineProfile = relativeProfile;
                return true;
            default:
                return false;
        }
    }
}
