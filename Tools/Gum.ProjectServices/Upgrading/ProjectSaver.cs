using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using Gum.Logic.FileWatch;
using Gum.ProjectServices.Editing;
using ToolsUtilities;

namespace Gum.ProjectServices.Upgrading;

/// <inheritdoc/>
public class ProjectSaver : IProjectSaver
{
    private readonly IStateVariableSorter _sorter;
    private readonly IFileWatchIgnoreList? _fileWatchIgnoreList;

    /// <summary>
    /// Creates a saver. <paramref name="fileWatchIgnoreList"/> is the tool's, so it does not react to its own writes;
    /// null where nothing watches the files.
    /// </summary>
    public ProjectSaver(IStateVariableSorter sorter, IFileWatchIgnoreList? fileWatchIgnoreList = null)
    {
        _sorter = sorter;
        _fileWatchIgnoreList = fileWatchIgnoreList;
    }

    /// <inheritdoc/>
    public IReadOnlyList<ElementSave> Save(GumProjectSave project, string projectPath)
    {
        foreach (ElementSave element in project.Screens.Concat<ElementSave>(project.Components))
        {
            _sorter.SortStateVariables(element);
        }

        List<FilePath> files = GetElementFiles(project, projectPath).Append(new FilePath(projectPath)).ToList();
        Dictionary<FilePath, byte[]?> before = files.ToDictionary(
            file => file, file => File.Exists(file.FullPath) ? File.ReadAllBytes(file.FullPath) : null);
        foreach (FilePath file in files)
        {
            _fileWatchIgnoreList?.IgnoreNextChangeUntil(file);
        }

        try
        {
            project.Save(projectPath, saveElements: true);
        }
        catch (Exception saveError)
        {
            List<string> notRestored = Restore(before);
            if (notRestored.Count > 0)
            {
                throw new IOException(
                    $"{saveError.Message}\nThese files could not be put back either: {string.Join(", ", notRestored)}", saveError);
            }
            throw;
        }

        foreach (FilePath file in files.Where(file => _fileWatchIgnoreList != null && file.Exists()))
        {
            _fileWatchIgnoreList!.RecordWrittenContent(file);
        }
        return project.AllElements
            .Where(element => HasChanged(GetElementFile(element, projectPath), before))
            .ToList();
    }

    /// <inheritdoc/>
    public HashSet<FilePath> GetElementFiles(GumProjectSave project, string projectPath) =>
        project.AllElements.Select(element => GetElementFile(element, projectPath)).ToHashSet();

    private static FilePath GetElementFile(ElementSave element, string projectPath) =>
        new FilePath(FileManager.GetDirectory(projectPath) + element.Subfolder + "/" + element.Name + "."
            + element.GetFileExtension(GumProjectSave.IsJsonFormat(projectPath)));

    // An element whose file is missing from the project is not written.
    private static bool HasChanged(FilePath file, Dictionary<FilePath, byte[]?> before) =>
        File.Exists(file.FullPath)
        && (before[file] is not { } content || !File.ReadAllBytes(file.FullPath).AsSpan().SequenceEqual(content));

    // Only a file whose content changed is written again, so one that could not be written is not a second failure.
    private static List<string> Restore(Dictionary<FilePath, byte[]?> before)
    {
        List<string> notRestored = new List<string>();
        foreach ((FilePath file, byte[]? content) in before)
        {
            try
            {
                bool exists = File.Exists(file.FullPath);
                if (content == null)
                {
                    if (exists)
                    {
                        File.Delete(file.FullPath);
                    }
                }
                else if (!exists || !File.ReadAllBytes(file.FullPath).AsSpan().SequenceEqual(content))
                {
                    File.WriteAllBytes(file.FullPath, content);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                notRestored.Add(file.FullPath);
            }
        }
        return notRestored;
    }
}
