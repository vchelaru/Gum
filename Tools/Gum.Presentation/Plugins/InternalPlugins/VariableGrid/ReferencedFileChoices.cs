using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.Bundle;
using Gum.DataTypes;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ToolStates;
using ToolsUtilities;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// The files a file variable's drop-down offers: the files the project already references that
/// the variable accepts, then the other accepted files under the project folder. Paths are
/// project-relative with forward slashes, as a variable stores them.
/// </summary>
public class ReferencedFileChoices
{
    // Folders under the project folder that hold build output, packages or generated fonts, not
    // files anyone picks. Hidden folders (a leading dot or the hidden attribute) are skipped too.
    private static readonly HashSet<string> SkippedFolderNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", "node_modules",
    };

    private readonly IProjectState _projectState;
    private readonly IProjectChangeVersion _changeVersion;
    private readonly Lazy<IFileWatchManager> _fileWatchManager;
    private bool _isWatchingFolder;

    public ReferencedFileChoices(IProjectState projectState, IProjectChangeVersion changeVersion, Lazy<IFileWatchManager> fileWatchManager)
    {
        _projectState = projectState;
        _changeVersion = changeVersion;
        _fileWatchManager = fileWatchManager;
    }

    /// <summary>
    /// How many files the folder scan reads before it stops, so a project inside a huge folder does
    /// not stall the drop-down.
    /// </summary>
    public int FolderScanFileLimit { get; set; } = 5000;

    /// <summary>
    /// Every file on disk that the project references and <paramref name="isAccepted"/> allows,
    /// alphabetically, then the other files under the project folder it allows, alphabetically.
    /// <paramref name="currentValue"/> is always included, so a row can show a value the project no
    /// longer references or whose file is gone. The project walk is reused until the project changes
    /// and the folder scan until the file watch reports a file added or removed; call it when the
    /// list is shown, not on every grid refresh.
    /// </summary>
    public IReadOnlyList<string> GetChoices(Func<string, bool> isAccepted, string? currentValue)
    {
        // One entry per file, whatever way the project spells its path ("./a.png", "x/../a.png",
        // the absolute path, another case on a case-insensitive file system).
        Dictionary<FilePath, string> referenced = new Dictionary<FilePath, string>();
        Dictionary<FilePath, string> unreferenced = new Dictionary<FilePath, string>();
        string? projectDirectory = null;

        if (_projectState.GumProjectSave is { FullFileName: { Length: > 0 } projectFile } project)
        {
            projectDirectory = Path.GetDirectoryName(projectFile)!;
            foreach (string file in GetReferencedFiles(project, projectFile, projectDirectory))
            {
                // The walk lists a reference whether or not its file exists, and a file can be deleted
                // after the walk, so existence is checked on every call.
                string fullPath = Path.GetFullPath(Path.Combine(projectDirectory, file));
                if (isAccepted(file) && File.Exists(fullPath))
                {
                    referenced.TryAdd(new FilePath(fullPath), Path.GetRelativePath(projectDirectory, fullPath).Replace('\\', '/'));
                }
            }

            foreach (ScannedFile file in GetFolderFiles(project, projectDirectory))
            {
                if (!referenced.ContainsKey(file.Path) && isAccepted(file.RelativePath))
                {
                    unreferenced.TryAdd(file.Path, file.RelativePath);
                }
            }
        }

        if (!string.IsNullOrEmpty(currentValue))
        {
            // The row shows the value as stored, so it keeps its own spelling in the list.
            string currentFullPath = projectDirectory == null || Path.IsPathRooted(currentValue)
                ? currentValue
                : Path.GetFullPath(Path.Combine(projectDirectory, currentValue));
            FilePath current = new FilePath(currentFullPath);
            (unreferenced.ContainsKey(current) ? unreferenced : referenced)[current] = currentValue;
        }

        return Sorted(referenced.Values).Concat(Sorted(unreferenced.Values)).ToList();
    }

    /// <summary>
    /// True when a variable in the project names <paramref name="path"/> (project-relative or absolute,
    /// in any spelling), as opposed to a file the drop-down lists only because it is in the project folder.
    /// </summary>
    public bool IsReferenced(string path)
    {
        if (_projectState.GumProjectSave is not { FullFileName: { Length: > 0 } projectFile } project)
        {
            return false;
        }

        string projectDirectory = Path.GetDirectoryName(projectFile)!;
        FilePath target = new FilePath(Path.GetFullPath(Path.Combine(projectDirectory, path)));
        return GetReferencedFiles(project, projectFile, projectDirectory)
            .Any(file => new FilePath(Path.GetFullPath(Path.Combine(projectDirectory, file))) == target);
    }

    private static IEnumerable<string> Sorted(IEnumerable<string> files) =>
        files.OrderBy(file => file, StringComparer.OrdinalIgnoreCase).ThenBy(file => file, StringComparer.Ordinal);

    private readonly record struct ScannedFile(FilePath Path, string RelativePath);

    private List<ScannedFile>? _folderFiles;
    private string? _scannedDirectory;
    private GumProjectSave? _scannedProject;

    // The scan is kept until the file watch reports a file or folder added, removed or renamed (the
    // project folder is always watched) or a project is loaded, the same one included: the watch is
    // off while no project is open and until a load has set it up again.
    private List<ScannedFile> GetFolderFiles(GumProjectSave project, string projectDirectory)
    {
        if (!_isWatchingFolder)
        {
            _fileWatchManager.Value.FilesAddedOrRemoved += () => _folderFiles = null;
            _isWatchingFolder = true;
        }

        if (_folderFiles != null && ReferenceEquals(_scannedProject, project) && _scannedDirectory == projectDirectory)
        {
            return _folderFiles;
        }

        List<ScannedFile> files = new List<ScannedFile>();
        Stack<string> folders = new Stack<string>();
        folders.Push(projectDirectory);
        while (folders.Count > 0 && files.Count < FolderScanFileLimit)
        {
            string folder = folders.Pop();
            try
            {
                foreach (string file in Directory.EnumerateFiles(folder))
                {
                    if (files.Count >= FolderScanFileLimit)
                    {
                        break;
                    }
                    // Every enumerated path starts with the folder it was enumerated from. Path.GetRelativePath
                    // costs milliseconds per call on a path with a short (8.3) segment.
                    files.Add(new ScannedFile(new FilePath(file), file.Substring(projectDirectory.Length).TrimStart('\\', '/').Replace('\\', '/')));
                }

                foreach (string subfolder in Directory.EnumerateDirectories(folder))
                {
                    if (!IsSkippedFolder(subfolder, isTopLevel: folder == projectDirectory))
                    {
                        folders.Push(subfolder);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // A folder that cannot be read (no access, deleted mid-scan) adds nothing.
            }
        }

        _folderFiles = files;
        _scannedDirectory = projectDirectory;
        _scannedProject = project;
        return files;
    }

    private static bool IsSkippedFolder(string folder, bool isTopLevel)
    {
        string name = Path.GetFileName(folder);
        return name.StartsWith('.')
            || SkippedFolderNames.Contains(name)
            // Folders the tool writes itself (generated bitmap fonts, exported events), not files anyone picks.
            || (isTopLevel && NewProjectLayout.OptionalGumFolders.Contains(name, StringComparer.OrdinalIgnoreCase))
            || IsHidden(folder);
    }

    // A folder whose attributes cannot be read (no access, deleted mid-scan) is skipped on its own,
    // so its siblings are still scanned.
    private static bool IsHidden(string folder)
    {
        try
        {
            return (File.GetAttributes(folder) & FileAttributes.Hidden) != 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return true;
        }
    }

    // The walk reads every element, which takes hundreds of milliseconds on a mid-sized project, so its
    // result is kept until IProjectChangeVersion moves (every edit, undo, reload and project load) or
    // another project file is loaded.
    private IReadOnlyList<string> GetReferencedFiles(GumProjectSave project, string projectFile, string projectDirectory)
    {
        long version = _changeVersion.Version;
        if (_referencedFiles == null || !ReferenceEquals(_walkedProject, project) || _walkedProjectFile != projectFile || _walkedVersion != version)
        {
            // A walk of each element on its own lists what that element's variables name. The
            // project-wide walk also adds the files those files load (an .achx's textures, a
            // .fnt's pages), which nobody picks directly.
            GumProjectDependencyWalker walker = new GumProjectDependencyWalker();
            _referencedFiles = project.AllElements
                .SelectMany(element => walker.Walk(project, projectDirectory, GumBundleInclusion.ExternalFiles, element).ExternalFiles)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            _walkedProject = project;
            _walkedProjectFile = projectFile;
            _walkedVersion = version;
        }
        return _referencedFiles;
    }

    private IReadOnlyList<string>? _referencedFiles;
    private GumProjectSave? _walkedProject;
    private string? _walkedProjectFile;
    private long _walkedVersion;

    /// <summary>
    /// A predicate for the extensions in a file picker filter such as <c>Effect File|*.fx;*.slang</c>,
    /// so the drop-down accepts what the picker shows. A <c>*.*</c> pattern accepts everything.
    /// </summary>
    public static Func<string, bool> AcceptingExtensions(string filter)
    {
        string patterns = filter.Contains('|') ? filter.Substring(filter.LastIndexOf('|') + 1) : filter;
        string[] extensions = patterns.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(pattern => pattern.TrimStart('*'))
            .ToArray();

        return path => extensions.Any(extension =>
            extension == ".*" || path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
    }
}
