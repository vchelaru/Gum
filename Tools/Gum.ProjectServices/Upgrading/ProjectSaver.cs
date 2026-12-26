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
        SortVariables(project);
        List<FilePath> files = GetElementFiles(project, projectPath).Append(new FilePath(projectPath)).ToList();
        Dictionary<FilePath, byte[]?> before = WriteOrRestore(files, () => project.Save(projectPath, saveElements: true));
        return GetChangedElements(project, projectPath, before);
    }

    /// <inheritdoc/>
    public IReadOnlyList<ElementSave> SaveChanges(GumProjectSave project, string projectPath, ProjectContents before)
    {
        // Raising the version can change what a file that lacks a value means, so every file is written.
        if (project.Version != before.Version)
        {
            return Save(project, projectPath);
        }

        List<KeyValuePair<FilePath, byte[]>> changed = GetContents(project, projectPath).Files
            .Where(file => !before.Files.TryGetValue(file.Key, out byte[]? old) || !old.AsSpan().SequenceEqual(file.Value))
            .ToList();
        Dictionary<FilePath, byte[]?> onDisk = WriteOrRestore(changed.Select(file => file.Key).ToList(), () =>
        {
            foreach ((FilePath file, byte[] content) in changed)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file.FullPath)!);
                FileManager.WriteBytesIfChanged(file.FullPath, content);
            }
        });
        return GetChangedElements(project, projectPath, onDisk);
    }

    /// <inheritdoc/>
    public ProjectContents GetContents(GumProjectSave project, string projectPath)
    {
        SortVariables(project);
        project.SortElementsAndReferencesByName();

        bool isJsonFormat = GumProjectSave.IsJsonFormat(projectPath);
        bool useCompact = project.Version >= (int)GumProjectSave.GumxVersions.AttributeVersion;
        Dictionary<FilePath, byte[]> files = new Dictionary<FilePath, byte[]>
        {
            [new FilePath(projectPath)] = project.GetFileBytes(isJsonFormat)
        };
        // As GumProjectSave.Save, which does not recreate a missing file.
        foreach (ElementSave element in project.AllElements.Where(element => !element.IsSourceFileMissing))
        {
            files[GetElementFile(element, projectPath)] = element.GetFileBytes(isJsonFormat, useCompact);
        }
        return new ProjectContents(project.Version, files);
    }

    private void SortVariables(GumProjectSave project)
    {
        foreach (ElementSave element in project.Screens.Concat<ElementSave>(project.Components))
        {
            _sorter.SortStateVariables(element);
        }
    }

    // Runs write, which writes the given files. When it fails, each of them goes back to what it was.
    private Dictionary<FilePath, byte[]?> WriteOrRestore(List<FilePath> files, Action write)
    {
        Dictionary<FilePath, byte[]?> before = files.ToDictionary(
            file => file, file => File.Exists(file.FullPath) ? File.ReadAllBytes(file.FullPath) : null);
        foreach (FilePath file in files)
        {
            _fileWatchIgnoreList?.IgnoreNextChangeUntil(file);
        }

        try
        {
            write();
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
        return before;
    }

    /// <inheritdoc/>
    public HashSet<FilePath> GetElementFiles(GumProjectSave project, string projectPath) =>
        project.AllElements.Select(element => GetElementFile(element, projectPath)).ToHashSet();

    private static FilePath GetElementFile(ElementSave element, string projectPath) =>
        new FilePath(FileManager.GetDirectory(projectPath) + element.Subfolder + "/" + element.Name + "."
            + element.GetFileExtension(GumProjectSave.IsJsonFormat(projectPath)));

    private static List<ElementSave> GetChangedElements(
        GumProjectSave project, string projectPath, Dictionary<FilePath, byte[]?> before) =>
        project.AllElements.Where(element => HasChanged(GetElementFile(element, projectPath), before)).ToList();

    // An element whose file is missing from the project is not written.
    private static bool HasChanged(FilePath file, Dictionary<FilePath, byte[]?> before) =>
        before.TryGetValue(file, out byte[]? content) && File.Exists(file.FullPath)
        && (content == null || !File.ReadAllBytes(file.FullPath).AsSpan().SequenceEqual(content));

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
