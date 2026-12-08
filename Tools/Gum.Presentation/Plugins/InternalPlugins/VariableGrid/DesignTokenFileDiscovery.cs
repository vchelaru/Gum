using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Undo;
using GumRuntime;

namespace Gum.Plugins.InternalPlugins.VariableGrid;

/// <summary>
/// The <c>*.tokens.json</c> files in the project folder that the <c>.gumx</c> does not list yet (#8975), each under its
/// default alias (the file name without <c>.tokens.json</c>), and adding one to the list. Picking a token from one and
/// typing a row that reads its alias both add it.
/// </summary>
public static class DesignTokenFileDiscovery
{
    private const string TokenFileSuffix = ".tokens.json";

    /// <summary>Unlisted token files under the project folder, skipping any whose default alias is already listed.</summary>
    public static List<DesignTokenFileReference> FindUnlistedFiles(GumProjectSave project)
    {
        List<DesignTokenFileReference> found = new List<DesignTokenFileReference>();
        if (string.IsNullOrEmpty(project.FullFileName))
        {
            return found;
        }
        string directory = Path.GetDirectoryName(project.FullFileName)!;
        HashSet<string> listedPaths = new HashSet<string>(
            project.DesignTokenFiles.Select(file => Path.GetFullPath(Path.Combine(directory, file.Path))), StringComparer.OrdinalIgnoreCase);
        HashSet<string> aliases = new HashSet<string>(project.DesignTokenFiles.Select(file => file.Alias), StringComparer.Ordinal);
        foreach (string path in Directory.EnumerateFiles(directory, "*" + TokenFileSuffix, SearchOption.AllDirectories))
        {
            string fileName = Path.GetFileName(path);
            string alias = fileName.Substring(0, fileName.Length - TokenFileSuffix.Length);
            if (listedPaths.Contains(Path.GetFullPath(path)) || !aliases.Add(alias))
            {
                continue;
            }
            found.Add(new DesignTokenFileReference { Alias = alias, Path = RelativeToProject(project, path) });
        }
        return found;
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

    /// <summary>
    /// Adds the unlisted token file whose default alias each of <paramref name="rows"/> reads, as picking a token from it
    /// would. A row reading a listed alias, or one no unlisted file has, adds nothing.
    /// </summary>
    public static void AddFilesReadBy(GumProjectSave project, IEnumerable<string> rows, IFileCommands fileCommands, IUndoManager undoManager)
    {
        if (!project.UsesDesignTokens)
        {
            return;
        }
        HashSet<string> readAliases = new HashSet<string>(StringComparer.Ordinal);
        foreach (string row in rows)
        {
            int equals = row.IndexOf('=');
            if (row.StartsWith("//") || equals < 0)
            {
                continue;
            }
            DesignTokenReferences.ReplaceTokens(row.Substring(equals + 1), (token, _) =>
            {
                readAliases.Add(token.Substring(1, token.IndexOf(':') - 1));
                return token;
            });
        }
        readAliases.ExceptWith(project.DesignTokenFiles.Select(file => file.Alias));
        if (readAliases.Count == 0)
        {
            return;
        }
        foreach (DesignTokenFileReference file in FindUnlistedFiles(project).Where(file => readAliases.Contains(file.Alias)))
        {
            Add(project, file, fileCommands, undoManager);
        }
    }

    private static string RelativeToProject(GumProjectSave project, string fullPath) =>
        Path.GetRelativePath(Path.GetDirectoryName(project.FullFileName)!, fullPath).Replace('\\', '/');
}
