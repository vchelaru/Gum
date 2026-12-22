using Gum.DataTypes;

namespace Gum.ProjectServices.Upgrading;

/// <summary>Finds what an upgrade would change in a project before it runs.</summary>
public interface IProjectUpgradeChecker
{
    /// <summary>
    /// Reports what raising <paramref name="project"/> from its current version to <paramref name="version"/> changes
    /// in a game. Leaves the project as it was.
    /// </summary>
    ProjectUpgradeReport Check(GumProjectSave project, int version);
}
