using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices.FontGeneration;
using Gum.ToolStates;
using RenderingLibrary.Graphics.Fonts;
using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.Services.Fonts;

/// <summary>
/// Tool-facing font management service. Delegates all font generation to
/// <see cref="IHeadlessFontGenerationService"/> and wires tool-specific UI feedback
/// through <see cref="ToolFontGenerationCallbacks"/>.
/// </summary>
public class FontManager : IFontManager
{
    private readonly IFileCommands _fileCommands;
    private readonly IHeadlessFontGenerationService _fontGenerationService;
    private readonly IProjectState _projectState;

    // Work that clears or fills the font cache folder runs one at a time: a clear during a generation
    // deletes files the generation already counts as made.
    private readonly SemaphoreSlim _fontCacheGate;
    // The newest remake requested per font cache folder.
    private readonly ConcurrentDictionary<string, object> _newestRemakes;

    /// <inheritdoc/>
    public string AbsoluteFontCacheFolder => _fileCommands.ProjectDirectory + "FontCache/";

    public FontManager(IFileCommands fileCommands,
        IProjectState projectState,
        IHeadlessFontGenerationService fontGenerationService)
    {
        _fileCommands = fileCommands;
        _projectState = projectState;
        _fontGenerationService = fontGenerationService;
        _fontCacheGate = new SemaphoreSlim(1, 1);
        _newestRemakes = new ConcurrentDictionary<string, object>();
    }

    /// <summary>
    /// Clears the font cache for the current project. The folder itself is left in place (rather
    /// than deleted and later re-created) so it can always be watched from project load onward (#4259).
    /// </summary>
    public void DeleteFontCacheFolder() => ClearFolder(AbsoluteFontCacheFolder);

    /// <inheritdoc/>
    public Task DeleteFontCacheFolderAfterRebuilds()
    {
        string folder = AbsoluteFontCacheFolder;
        return RunAlone(() =>
        {
            ClearFolder(folder);
            return Task.FromResult(true);
        });
    }

    /// <inheritdoc/>
    public Task<FontRemakeResult> RemakeAllFonts(GumProjectSave? project)
    {
        // Read now: another project may be open by the time this runs.
        string folder = AbsoluteFontCacheFolder;
        string projectDirectory = project == null ? "" : _fileCommands.ProjectDirectory.FullPath;
        object request = new object();
        _newestRemakes[folder] = request;

        return RunAlone(async () =>
        {
            if (!ReferenceEquals(_newestRemakes[folder], request))
            {
                return new FontRemakeResult(WasSkipped: true, ClearError: null);
            }

            try
            {
                ClearFolder(folder);
            }
            catch (IOException exception)
            {
                return new FontRemakeResult(WasSkipped: false, ClearError: exception);
            }

            // Fonts are collected through the open project's elements, so a closed project's cannot be made.
            if (project != null && !ReferenceEquals(project, _projectState.GumProjectSave))
            {
                return new FontRemakeResult(WasSkipped: true, ClearError: null);
            }

            if (project != null)
            {
                await _fontGenerationService.CreateAllMissingFontFiles(project, projectDirectory);
            }
            return new FontRemakeResult(WasSkipped: false, ClearError: null);
        });
    }

    private async Task<T> RunAlone<T>(Func<Task<T>> work)
    {
        await _fontCacheGate.WaitAsync();
        try
        {
            return await work();
        }
        finally
        {
            _fontCacheGate.Release();
        }
    }

    private void ClearFolder(string folder)
    {
        try
        {
            _fileCommands.ClearDirectoryContents(folder);
        }
        finally
        {
            ForgetFailedFonts();
        }
    }

    /// <inheritdoc/>
    public event Action? FailedFontsForgotten;

    /// <inheritdoc/>
    public void ForgetFailedFonts()
    {
        _fontGenerationService.ForgetFailedFonts();
        FailedFontsForgotten?.Invoke();
    }

    /// <inheritdoc/>
    public Task<int> CreateAllMissingFontFiles(GumProjectSave project, bool forceRecreate = false)
    {
        string projectDirectory = _fileCommands.ProjectDirectory.FullPath;
        return RunAlone(() => _fontGenerationService.CreateAllMissingFontFiles(project, projectDirectory, forceRecreate));
    }

    /// <inheritdoc/>
    public void GenerateMissingFontsForReferencingElements(GumProjectSave gumProject,
        StateSave stateSave)
    {
        string projectDirectory = _fileCommands.ProjectDirectory.FullPath;
        _ = RunAlone(async () =>
        {
            await _fontGenerationService.GenerateMissingFontsForReferencingElements(gumProject, stateSave, projectDirectory);
            return true;
        });
    }

    /// <inheritdoc/>
    public FontFileStatus CreateFontIfNecessary(BmfcSave bmfcSave)
    {
        return _fontGenerationService.CreateFontIfNecessary(bmfcSave,
            _fileCommands.ProjectDirectory.FullPath,
            _projectState.GumProjectSave?.AutoSizeFontOutputs ?? false);
    }

    /// <summary>
    /// Determines the smallest texture size that keeps the font on a single page.
    /// </summary>
    public async Task<GeneralResponse<Point>> GetOptimizedSizeFor(BmfcSave bmfcSave,
        bool forceMonoSpacedNumber, Action<string>? callback)
    {
        return await _fontGenerationService.GetOptimizedSizeFor(bmfcSave, forceMonoSpacedNumber, callback);
    }

    /// <summary>
    /// Generates the font to a temp directory and returns the number of texture pages it requires.
    /// </summary>
    public async Task<GeneralResponse<int>> GetPageCountFor(BmfcSave bmfcSave,
        bool forceMonoSpacedNumber, bool showSpinner, bool createTask)
    {
        return await _fontGenerationService.GetPageCountFor(bmfcSave, forceMonoSpacedNumber);
    }
}
