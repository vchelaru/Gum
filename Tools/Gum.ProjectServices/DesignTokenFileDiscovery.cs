using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Gum.DataTypes;
using GumRuntime;

namespace Gum.ProjectServices;

/// <summary>
/// The <c>*.tokens.json</c> files in the project folder that the <c>.gumx</c> does not list yet (#8975), each under its
/// default alias (the file name without <c>.tokens.json</c>). Picking a token from one, typing a row that reads its
/// alias, and <c>gumcli edit setVariableReferences</c> all add it.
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
            found.Add(new DesignTokenFileReference
            {
                Alias = alias,
                Path = Path.GetRelativePath(directory, path).Replace('\\', '/'),
            });
        }
        return found;
    }

    /// <summary>
    /// The unlisted token files whose default alias a row of <paramref name="rows"/> reads, which the caller adds to the
    /// project. A row reading a listed alias, or one no unlisted file has, needs nothing.
    /// </summary>
    public static List<DesignTokenFileReference> FindUnlistedFilesReadBy(GumProjectSave project, IEnumerable<string> rows)
    {
        if (!project.UsesDesignTokens)
        {
            return new List<DesignTokenFileReference>();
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
        return readAliases.Count == 0
            ? new List<DesignTokenFileReference>()
            : FindUnlistedFiles(project).Where(file => readAliases.Contains(file.Alias)).ToList();
    }
}
