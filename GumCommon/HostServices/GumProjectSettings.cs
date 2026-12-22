using System;
using Gum.Bundle;
using Gum.DataTypes;
using Gum.Wireframe;
using GumRuntime;
using RenderingLibrary;

// Companion to Gum.GumService / GumServiceSkiaBase: the project-load steps and project settings every
// backend applies the same way.
namespace Gum;

internal static class GumProjectSettings
{
    /// <summary>
    /// Prepares a loaded <paramref name="gumProject"/> for building elements, then applies its settings.
    /// Call it once the project is in <c>ObjectFinder</c>.
    /// </summary>
    internal static void InitializeProject(IGumService gumService, GumProjectSave gumProject,
        ProjectResolution projectResolution, GumLoadResult loadResult, Action<GumProjectSave> applyBackendSettings)
    {
        // Optional packages hook in once the project is known, before its rows apply: Gum.DesignTokens installs its
        // resolver here, and a project that lists token files without it fails now, naming the package (#9372).
        GumServiceEvents.RaiseProjectLoading(gumService, gumProject, projectResolution.ResolvedGumxPath);
        gumProject.Initialize();
        gumProject.ApplyAllVariableReferencesBeforeFirstBuild();
        GumAnimationLoader.LoadProjectReferencedAnimations(gumProject, projectResolution.FileProvider, loadResult.Warnings);
        Apply(gumService, gumProject, applyBackendSettings);
    }

    /// <summary>
    /// Applies the settings the tool previews to the running game, on load and on every hot reload. The texture
    /// filter and font oversampling live in each backend, so the caller supplies those.
    /// </summary>
    internal static void Apply(IGumService gumService, GumProjectSave gumProject, Action<GumProjectSave> applyBackendSettings)
    {
        applyBackendSettings(gumProject);
        bool snapLayout = gumProject.SnapLayoutToWholePixels;
        gumService.Root.SnapLayoutToWholePixelsFromProject = snapLayout;
        gumService.PopupRoot.SnapLayoutToWholePixelsFromProject = snapLayout;
        gumService.ModalRoot.SnapLayoutToWholePixelsFromProject = snapLayout;
    }
}
