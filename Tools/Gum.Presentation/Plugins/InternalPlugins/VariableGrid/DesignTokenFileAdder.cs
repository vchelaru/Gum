using System.Collections.Generic;
using System.IO;
using Gum.Commands;
using Gum.Logic.FileWatch;
using ToolsUtilities;
using Gum.DataTypes;
using Gum.ProjectServices;
using Gum.Undo;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// Adds a token file to the <c>.gumx</c> list as one undoable change, for the picker and for typed rows (#8975). Which
/// files to add comes from <see cref="DesignTokenFileDiscovery"/>.
/// </summary>
public static class DesignTokenFileAdder
{
    /// <summary>
    /// The file Save as Token and the Tokens tab's New token file create when the project has none:
    /// <c>Design.tokens.json</c> beside the <c>.gumx</c>, alias <c>Design</c>.
    /// </summary>
    public static DesignTokenFileReference CreateDefaultFile() =>
        new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" };

    /// <summary>
    /// Writes <paramref name="bytes"/> to the token file at <paramref name="fullPath"/> (null deletes it), telling the file
    /// watcher to ignore the change, so it is not re-read as an outside edit.
    /// </summary>
    public static void WriteFile(IFileWatchIgnoreList fileWatchIgnoreList, string fullPath, byte[]? bytes)
    {
        FilePath filePath = new FilePath(fullPath);
        fileWatchIgnoreList.IgnoreNextChangeUntil(filePath);
        if (bytes == null)
        {
            File.Delete(fullPath);
            return;
        }
        File.WriteAllBytes(fullPath, bytes);
        fileWatchIgnoreList.RecordWrittenContent(filePath, bytes);
    }

    /// <summary>
    /// Adds <paramref name="file"/> to the project's list, saves the project, and records the change on the undo step being
    /// built (the caller holds an undo lock, so it joins the row edit that needed it).
    /// </summary>
    public static void Add(GumProjectSave project, DesignTokenFileReference file, IFileCommands fileCommands, IUndoManager undoManager)
    {
        void AddFile()
        {
            project.DesignTokenFiles.Add(file);
            fileCommands.TryAutoSaveProject();
        }
        AddFile();
        undoManager.RecordProjectChange(() =>
        {
            project.DesignTokenFiles.Remove(file);
            fileCommands.TryAutoSaveProject();
        }, AddFile);
    }

    /// <summary>Adds each unlisted token file whose default alias a row of <paramref name="rows"/> reads.</summary>
    public static void AddFilesReadBy(GumProjectSave project, IEnumerable<string> rows, IFileCommands fileCommands, IUndoManager undoManager)
    {
        foreach (DesignTokenFileReference file in DesignTokenFileDiscovery.FindUnlistedFilesReadBy(project, rows))
        {
            Add(project, file, fileCommands, undoManager);
        }
    }
}
