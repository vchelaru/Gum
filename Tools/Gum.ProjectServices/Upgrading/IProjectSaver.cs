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

    /// <summary>The element files a save of <paramref name="project"/> to <paramref name="projectPath"/> writes.</summary>
    HashSet<FilePath> GetElementFiles(GumProjectSave project, string projectPath);
}
