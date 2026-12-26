using System.Collections.Generic;
using Gum.DataTypes;
using ToolsUtilities;

namespace Gum.ProjectServices.Upgrading;

/// <summary>Writes a whole project to disk, or leaves the files as they were.</summary>
public interface IProjectSaver
{
    /// <summary>
    /// Sorts the variables of <paramref name="project"/>'s Screens and Components, then writes the project file and
    /// every element to <paramref name="projectPath"/>. When a write fails, every file goes back to what it was and
    /// the exception is rethrown.
    /// </summary>
    /// <returns>The elements whose file is new or has other content than before.</returns>
    IReadOnlyList<ElementSave> Save(GumProjectSave project, string projectPath);

    /// <summary>
    /// Saves as <see cref="Save"/> does, but writes only the files whose content differs from
    /// <paramref name="before"/>, so an edit leaves every file it did not change as it is on disk. A project whose
    /// version changed is written whole, as an upgrade is.
    /// </summary>
    /// <param name="project">The edited project.</param>
    /// <param name="projectPath">The project file, which the project was loaded from.</param>
    /// <param name="before">What <see cref="GetContents"/> returned before the edit.</param>
    /// <returns>The elements whose file is new or has other content than before.</returns>
    IReadOnlyList<ElementSave> SaveChanges(GumProjectSave project, string projectPath, ProjectContents before);

    /// <summary>
    /// What <see cref="Save"/> would write now, without writing it. Taken from a project that was just loaded, it
    /// already has what loading adds and sorts, so those do not count as changes in <see cref="SaveChanges"/>.
    /// </summary>
    ProjectContents GetContents(GumProjectSave project, string projectPath);

    /// <summary>The element files a save of <paramref name="project"/> to <paramref name="projectPath"/> writes.</summary>
    HashSet<FilePath> GetElementFiles(GumProjectSave project, string projectPath);
}
