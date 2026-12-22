using Gum.DataTypes;
using Gum.ProjectServices.Editing;

namespace Gum.ProjectServices.Upgrading;

/// <summary>
/// Raises a loaded project's version in memory and makes the changes the new version needs. The Gum tool's
/// upgrade command and <c>setProjectProperty Version</c> both go through it.
/// </summary>
internal static class ProjectVersionRaiser
{
    /// <summary>Raises <paramref name="project"/> to <paramref name="version"/>, which is not below its current one.</summary>
    public static void Raise(GumProjectSave project, int version)
    {
        int oldVersion = project.Version;
        project.Version = version;

        if (IsCrossing(GumProjectSave.GumxVersions.ShapeVariableExpansion))
        {
            ShapeLookKeeper.Keep(project);
        }
        project.Initialize(tolerateMissingDefaultStates: true);
        if (IsCrossing(GumProjectSave.GumxVersions.ExplicitAnimationFileReferences))
        {
            ElementAnimationFiles.ListSidecarsInEitherFormat(project);
        }
        ElementAnimationFiles.ListExistingSidecars(project);
        DesignTokenReapplier.ReapplyIfResolvable(project);

        bool IsCrossing(GumProjectSave.GumxVersions crossed) => oldVersion < (int)crossed && version >= (int)crossed;
    }
}
