using System;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.Managers;

namespace Gum.ProjectServices.Upgrading;

/// <inheritdoc/>
public class ProjectVersionUpgrader : IProjectVersionUpgrader
{
    private readonly IProjectLoader _loader;
    private readonly IProjectSaver _saver;

    /// <summary>Creates an upgrader that reads and writes through the given services.</summary>
    public ProjectVersionUpgrader(IProjectLoader loader, IProjectSaver saver)
    {
        _loader = loader;
        _saver = saver;
    }

    /// <inheritdoc/>
    public string? Upgrade(string projectPath, int version)
    {
        ProjectLoadResult loaded = _loader.Load(projectPath);
        if (!loaded.Success)
        {
            return loaded.ErrorMessage;
        }
        if (loaded.LoadErrors.FirstOrDefault(error => error.Severity == ErrorSeverity.Error) is { } error)
        {
            return string.IsNullOrEmpty(error.ElementName) ? error.Message : $"\"{error.ElementName}\": {error.Message}";
        }

        GumProjectSave project = loaded.Project!;
        if (version <= project.Version)
        {
            return $"The project is already at version {project.Version}.";
        }

        try
        {
            using (ObjectFinder.UseOnThisThread(new ObjectFinder { GumProjectSave = project }))
            {
                ProjectVersionRaiser.Raise(project, version);
                _saver.Save(project, projectPath);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return ex.Message;
        }
        return null;
    }
}
