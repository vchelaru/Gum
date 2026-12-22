namespace Gum.ProjectServices.Upgrading;

/// <summary>Upgrades a project on disk to a newer file version.</summary>
public interface IProjectVersionUpgrader
{
    /// <summary>
    /// Upgrades the project saved at <paramref name="projectPath"/> to <paramref name="version"/> and writes its files.
    /// Returns null, or why nothing was changed.
    /// </summary>
    string? Upgrade(string projectPath, int version);
}
