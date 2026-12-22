using Gum.Commands;
using Gum.DataTypes;
using Gum.Logic;
using Gum.Logic.FileWatch;
using Gum.Plugins.ImportPlugin.Services;
using Gum.ProjectServices;
using Gum.Services.Dialogs;
using Gum.Services.Fonts;
using Gum.ToolStates;
using ImportFromGumxPlugin;
using ImportFromGumxPlugin.Services;
using ImportFromGumxPlugin.ViewModels;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using ToolsUtilities;

namespace GumFormsPlugin.Services;

/// <inheritdoc/>
/// <remarks>
/// The theme is imported through <see cref="IGumxImportService"/>, the same pipeline as Import from
/// .gumx. What stays here is specific to Forms themes: the theme's prerequisites, which Standards a
/// theme may touch, the optional demo screen, and the font license files.
/// </remarks>
public class FormsThemeImporter : IFormsThemeImporter
{

    private readonly IFormsFileService _formsFileService;
    private readonly IDialogService _dialogService;
    private readonly IProjectState _projectState;
    private readonly IFileWatchIgnoreList _fileWatch;
    private readonly ISkiaShapeStandardsLogic _skiaShapeStandards;
    private readonly IFontManager _fontManager;
    private readonly IImportVersionGate _versionGate;
    private readonly IImportFromGumxDialog _importDialog;
    private readonly IGumxSourceService _sourceService;
    private readonly IGumxDependencyResolver _dependencyResolver;
    private readonly IGumxImportService _importService;
    private readonly IFileCommands _fileCommands;
    private readonly IModifiedStandardsFinder _modifiedStandards;

    public FormsThemeImporter(
        IFormsFileService formsFileService,
        IDialogService dialogService,
        IProjectState projectState,
        IFileWatchIgnoreList fileWatch,
        ISkiaShapeStandardsLogic skiaShapeStandards,
        IFontManager fontManager,
        IImportVersionGate versionGate,
        IImportFromGumxDialog importDialog,
        IGumxSourceService sourceService,
        IGumxDependencyResolver dependencyResolver,
        IGumxImportService importService,
        IFileCommands fileCommands,
        IModifiedStandardsFinder modifiedStandards)
    {
        _formsFileService = formsFileService;
        _dialogService = dialogService;
        _projectState = projectState;
        _fileWatch = fileWatch;
        _skiaShapeStandards = skiaShapeStandards;
        _fontManager = fontManager;
        _versionGate = versionGate;
        _importDialog = importDialog;
        _sourceService = sourceService;
        _dependencyResolver = dependencyResolver;
        _importService = importService;
        _fileCommands = fileCommands;
        _modifiedStandards = modifiedStandards;
    }

    /// <inheritdoc/>
    public async Task<bool> ImportThemeAsync(string themeName, bool isIncludeDemoScreenGum)
    {
        try
        {
            return await ImportThemeCoreAsync(themeName, isIncludeDemoScreenGum);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The dialog's handler is async void, so nothing past here would see it.
            _dialogService.ShowMessage("Add Forms failed: " + exception.Message);
            return false;
        }
    }

    private async Task<bool> ImportThemeCoreAsync(string themeName, bool isIncludeDemoScreenGum)
    {
        // Prerequisites have already been surfaced to the user (inline in the Add Forms dialog,
        // or implicitly by opting in to Forms at project creation) — no separate confirmation popup.
        if (_projectState.GumProjectSave is not { } project)
        {
            return false;
        }

        string themeDirectory = _formsFileService.GetThemeDirectory(themeName);
        ThemeRequirements requirements = ThemeRequirements.LoadFromThemeDirectory(themeDirectory);
        if (requirements.ProjectVersion is { } themeVersion)
        {
            string? rejection = _versionGate.GetRejection(themeVersion, project.Version, "The Forms theme");
            if (rejection != null)
            {
                _dialogService.ShowMessage(rejection);
                return false;
            }
        }

        ThemeRequirementsDiff diff = requirements.Diff(project);

        string themeProjectPath = _formsFileService.GetFormsGumxPath(themeName);
        GumProjectSave? theme = await _sourceService.LoadProjectAsync(themeProjectPath);
        if (theme == null)
        {
            _dialogService.ShowMessage($"The \"{themeName}\" theme could not be loaded from \"{themeProjectPath}\".");
            return false;
        }

        bool isDefaultTheme = string.Equals(themeName, _formsFileService.DefaultThemeName, StringComparison.OrdinalIgnoreCase);
        ImportSelections selections = BuildSelections(theme, isDefaultTheme, isIncludeDemoScreenGum);

        // A theme is one unit: importing around a file it lists for this request but cannot supply
        // leaves components pointing at behaviors the project never gets, so nothing is written.
        // Files outside this request (a Standard of a non-default theme, a demo screen not asked for)
        // do not matter.
        List<string> unloadable = GumxSourceProblems.Find(theme)
            .Where(selections.ReportSourceProblem!)
            .Select(problem => $"{problem.Name}: {problem.Reason}")
            .ToList();
        if (unloadable.Count > 0)
        {
            _dialogService.ShowMessage(
                $"The \"{themeName}\" theme is incomplete, so nothing was added:\n\n" + ImportResult.CapLines(unloadable));
            return false;
        }

        // What the project already has is read from its files, so what is only in memory is saved first.
        if (!_fileCommands.SaveUnsavedChangesBefore("Add Forms"))
        {
            return false;
        }

        ImportDecision decision = GetImportDecision(theme, selections, isDefaultTheme);
        if (decision == ImportDecision.PickWhatToImport)
        {
            return await PickWhatToImportAsync(themeProjectPath, themeName, isDefaultTheme, isIncludeDemoScreenGum, diff, project);
        }
        if (decision == ImportDecision.Cancel)
        {
            return false;
        }

        // The prerequisites apply before the elements are imported, since they can need what the
        // prerequisites add (a Skia shape Standard, for example). A theme's Standards are replaced
        // whole but never their animations: Add Forms has never touched those. The theme's font files
        // are copied here too, before the import's reload, because the reload starts generating
        // missing fonts in the background and would race the copy for the same FontCache files.
        ImportResult result = await _importService.ImportAsync(
            selections,
            theme,
            _sourceService.GetSourceBase(themeProjectPath),
            destinationSubfolder: string.Empty,
            beforeImport: () =>
            {
                ApplyRequirements(diff, project);
                CopyUnreferencedFontFiles(themeDirectory);
            },
            replaceStandardAnimations: false);

        if (result.ConflictingElements.Count > 0)
        {
            _dialogService.ShowMessage(
                "Add Forms stopped because these changed in your project while it was working:\n\n" +
                string.Join("\n", result.ConflictingElements));
            return false;
        }

        if (result.SkippedElements.Count > 0)
        {
            _dialogService.ShowMessage(
                "These were not added:\n\n" + ImportResult.CapLines(result.DescribeSkipped()));
        }

        return true;
    }

    /// <summary>
    /// Everything the theme adds: all its components (in an order that is safe to import), behaviors,
    /// the demo screen when asked for, and its Standards for the default theme only. A non-default
    /// theme never touches the project's Standards: its look must live in its own Components, or
    /// importing one theme would stomp another.
    /// </summary>
    private ImportSelections BuildSelections(GumProjectSave theme, bool isDefaultTheme, bool isIncludeDemoScreenGum)
    {
        return new ImportSelections
        {
            // Direct rather than transitive components, so behaviors are registered first.
            DirectComponents = _dependencyResolver.SortLeavesFirst(theme.Components, theme).ToList(),
            DirectScreens = isIncludeDemoScreenGum ? theme.Screens.Where(IsDemoScreen).ToList() : new List<ScreenSave>(),
            Behaviors = theme.Behaviors.ToList(),
            Standards = isDefaultTheme ? theme.StandardElements.ToList() : new List<StandardElementSave>(),
            ReportSourceProblem = problem => problem.Kind switch
            {
                ElementItemType.Standard => isDefaultTheme,
                ElementItemType.Screen => isIncludeDemoScreenGum && IsDemoScreen(problem.Name),
                _ => true,
            },
        };
    }

    private static bool IsDemoScreen(ScreenSave screen) => IsDemoScreen(screen.Name);

    private static bool IsDemoScreen(string name) => Gum.ProjectServices.DemoScreenRule.IsDemoScreenName(name);

    /// <summary>
    /// Opens the Import from .gumx dialog on the theme's own project so the user picks items one by
    /// one (and sees its Skip/Overwrite prompt and Standards differences). The theme's prerequisites
    /// apply only if that import goes through.
    /// </summary>
    private Task<bool> PickWhatToImportAsync(
        string themeProjectPath,
        string themeName,
        bool isDefaultTheme,
        bool isIncludeDemoScreenGum,
        ThemeRequirementsDiff diff,
        GumProjectSave project)
    {
        FixedImportSource source = new FixedImportSource(
            themeProjectPath,
            $"Add Forms: {themeName}",
            IncludeStandards: isDefaultTheme,
            BeforeImport: () => ApplyRequirements(diff, project),
            PreselectScreens: isIncludeDemoScreenGum);
        return _importDialog.ShowAsync(source);
    }

    // Apply the prerequisite edits to the in-memory project before saving, so the gumx written
    // afterwards already contains the new font generator and standard references.
    private void ApplyRequirements(ThemeRequirementsDiff diff, GumProjectSave project)
    {
        diff.Apply(project, _skiaShapeStandards);

        // Fonts already cached were generated without the theme's characters. Clearing the cache
        // lets the reload that follows regenerate them with the widened ranges - the same thing the
        // Font Settings tab does when a font range changes.
        if (diff.FontRangesChange != null)
        {
            TryClearFontCache();
        }
    }

    private void TryClearFontCache()
    {
        try
        {
            _fontManager.DeleteFontCacheFolder();
        }
        catch (IOException exception)
        {
            _dialogService.ShowMessage(
                "The project's font ranges were widened for this theme, but the font cache could not be cleared " +
                $"to regenerate its fonts. Delete the FontCache folder and reopen the project:\n\n{exception.Message}");
        }
    }

    /// <summary>
    /// Copies the font files nothing references, so the import does not carry them: the license text
    /// beside each bundled font (for example <c>Fonts/OFL.txt</c>) and the theme's baked fonts in
    /// <c>FontCache</c>, which a game with no runtime font creator needs. A file the project already has
    /// is left alone.
    /// </summary>
    private void CopyUnreferencedFontFiles(string themeDirectory)
    {
        CopyMissingFiles(themeDirectory, "Fonts", "*.txt");
        CopyMissingFiles(themeDirectory, "FontCache", "*");
    }

    private void CopyMissingFiles(string themeDirectory, string folder, string searchPattern)
    {
        string? projectDirectory = _projectState.ProjectDirectory;
        string themeFolder = Path.Combine(themeDirectory, folder);
        if (projectDirectory == null || !Directory.Exists(themeFolder))
        {
            return;
        }

        foreach (string file in Directory.GetFiles(themeFolder, searchPattern))
        {
            string destination = Path.Combine(projectDirectory, folder, Path.GetFileName(file));
            if (File.Exists(destination))
            {
                continue;
            }

            _fileWatch.IgnoreNextChangeUntil(new FilePath(Path.GetDirectoryName(destination)!));
            _fileWatch.IgnoreNextChangeUntil(new FilePath(destination));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }

    private enum ImportDecision
    {
        Proceed,
        Cancel,
        PickWhatToImport,
    }

    private ImportDecision GetImportDecision(GumProjectSave theme, ImportSelections selections, bool isDefaultTheme)
    {
        List<string> changedInProject = GetItemsChangedInProject(theme, selections, isDefaultTheme);
        if (changedInProject.Count == 0)
        {
            return ImportDecision.Proceed;
        }

        string message = "These already exist in your project with different content:"
            + "\n\n" + string.Join("\n", changedInProject);
        MessageDialogResult answer = _dialogService.ShowMessage(message, "Add Forms",
            new MessageDialogStyle { AffirmativeText = "Pick what to import", NegativeText = "Cancel" });
        return answer == MessageDialogResult.Affirmative ? ImportDecision.PickWhatToImport : ImportDecision.Cancel;
    }

    // What the import would replace that the project has changed: components, screens and behaviors
    // with other content, and, for the default theme, Standards the user modified and uses.
    private List<string> GetItemsChangedInProject(GumProjectSave theme, ImportSelections selections, bool isDefaultTheme)
    {
        ImportDestinationStatus status = _importService.GetDestinationStatus(theme, string.Empty);
        List<string> changed = new List<string>();
        changed.AddRange(selections.DirectComponents
            .Where(component => status.Differing.Contains(new ImportItemKey(ElementItemType.Component, component.Name)))
            .Select(component => "Components/" + component.Name));
        changed.AddRange(selections.DirectScreens
            .Where(screen => status.Differing.Contains(new ImportItemKey(ElementItemType.Screen, screen.Name)))
            .Select(screen => "Screens/" + screen.Name));
        changed.AddRange(selections.Behaviors
            .Where(behavior => status.Differing.Contains(new ImportItemKey(ElementItemType.Behavior, behavior.Name)))
            .Select(behavior => "Behaviors/" + behavior.Name));
        if (isDefaultTheme)
        {
            changed.AddRange(_modifiedStandards.FindModifiedInUse(theme).Select(name => "Standards/" + name));
        }
        return changed;
    }
}
