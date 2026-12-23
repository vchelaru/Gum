using Gum.DataTypes;
using Gum.DataTypes.Variables;
using RenderingLibrary.Graphics.Fonts;
using System;
using System.Drawing;
using System.Threading.Tasks;
using ToolsUtilities;

namespace Gum.Services.Fonts;

/// <summary>
/// Tool-facing font management interface. Extends <see cref="IRuntimeFontService"/> with
/// tool-specific operations (bulk generation, cache cleanup, texture size optimization).
///
/// On-demand font creation for individual property changes is handled by the shared code in
/// CustomSetPropertyOnRenderable.UpdateToFontValues via IRuntimeFontService.CreateFontIfNecessary.
/// This interface adds bulk operations like <see cref="CreateAllMissingFontFiles"/> that scan
/// the entire project.
/// </summary>
public interface IFontManager : IRuntimeFontService
{
    /// <summary>
    /// Clears the font cache for the current project. The folder itself is left in place so it
    /// can always be watched (#4259) - only its contents are deleted.
    /// </summary>
    /// <remarks>Clears at once, even during a rebuild. Prefer <see cref="DeleteFontCacheFolderAfterRebuilds"/>.</remarks>
    void DeleteFontCacheFolder();

    /// <summary>As <see cref="DeleteFontCacheFolder"/>, once any font rebuild already running or waiting has finished.</summary>
    Task DeleteFontCacheFolderAfterRebuilds();

    /// <summary>
    /// Clears the font cache and makes every font of <paramref name="project"/> again (only clears when it is null).
    /// Waits for font work already running. By then a newer call may have replaced this one, and it does nothing, or
    /// another project may be open, and it only clears: opening the project again makes its missing fonts.
    /// </summary>
    Task<FontRemakeResult> RemakeAllFonts(GumProjectSave? project);

    /// <summary>
    /// Lets every font that failed be tried again, in font generation and on the canvas. Call it when what made one
    /// fail may have changed: another generator or project, or a font file added or changed.
    /// </summary>
    void ForgetFailedFonts();

    /// <summary>Raised by <see cref="ForgetFailedFonts"/>, for the canvas, which keeps its own list.</summary>
    event Action? FailedFontsForgotten;

    /// <summary>
    /// Creates all missing font files referenced by the project and returns how many were generated.
    /// </summary>
    Task<int> CreateAllMissingFontFiles(GumProjectSave project, bool forceRecreate = false);

    /// <summary>
    /// Generates missing font files for all elements that recursively reference the element
    /// containing the given state. Called when a font property changes in the property grid.
    /// </summary>
    void GenerateMissingFontsForReferencingElements(GumProjectSave gumProject,
        StateSave stateSave);

    /// <summary>
    /// Determines the smallest texture size that keeps the font on a single page.
    /// </summary>
    Task<GeneralResponse<Point>> GetOptimizedSizeFor(BmfcSave bmfcSave,
        bool forceMonoSpacedNumber, Action<string>? callback);

    /// <summary>
    /// Generates the font to a temp directory and returns the number of texture pages it requires.
    /// </summary>
    Task<GeneralResponse<int>> GetPageCountFor(BmfcSave bmfcSave,
        bool forceMonoSpacedNumber, bool showSpinner, bool createTask);
}
