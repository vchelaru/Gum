using Gum.DataTypes;
using GumRuntime;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ToolsUtilities;

namespace ImportFromGumxPlugin.Services;

/// <summary>
/// Lists in the destination project the source project's design token files that imported <c>VariableReferences</c>
/// rows read (<c>{Brand:color.primary}</c>), pointing at the same file rather than a copy, so imported bindings keep
/// following the shared file (#8975).
/// </summary>
internal static class DesignTokenFileImport
{
    public static void AddUsedTokenFiles(
        IEnumerable<ElementSave> importedElements,
        GumProjectSave source,
        string sourceBase,
        GumProjectSave destination,
        string projectDir,
        ImportResult result)
    {
        List<string> aliases = CollectAliases(importedElements);
        if (aliases.Count == 0)
        {
            return;
        }

        if (!destination.UsesDesignTokens)
        {
            result.AddSkipped("Design tokens " + string.Join(", ", aliases),
                $"this project is below version {(int)GumProjectSave.GumxVersions.DesignTokens}, so it does not read design tokens and their files were not added");
            return;
        }

        bool isWebSource = sourceBase.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || sourceBase.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

        foreach (string alias in aliases)
        {
            string name = "Design token file " + alias;
            DesignTokenFileReference? sourceFile = source.DesignTokenFiles.FirstOrDefault(f => f.Alias == alias);
            if (sourceFile == null)
            {
                result.AddSkipped(name, "the source project does not list a token file with this alias");
                continue;
            }
            if (isWebSource)
            {
                result.AddSkipped(name, "token files of a web source are not brought along");
                continue;
            }

            string fullPath = ToFullPath(sourceBase, sourceFile.Path);
            DesignTokenFileReference? existing = destination.DesignTokenFiles.FirstOrDefault(f => f.Alias == alias);
            if (existing != null)
            {
                if (new FilePath(ToFullPath(projectDir, existing.Path)) != new FilePath(fullPath))
                {
                    result.AddSkipped(name, $"this project already uses the alias for {existing.Path}, so it was left as it is");
                }
                continue;
            }

            destination.DesignTokenFiles.Add(new DesignTokenFileReference
            {
                Alias = alias,
                Path = Path.GetRelativePath(projectDir, fullPath).Replace('\\', '/'),
            });
        }
    }

    private static string ToFullPath(string baseDirectory, string path)
    {
        string local = path.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar);
        return Path.GetFullPath(Path.IsPathRooted(local) ? local : Path.Combine(baseDirectory, local));
    }

    private static List<string> CollectAliases(IEnumerable<ElementSave> elements)
    {
        List<string> aliases = new List<string>();
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (ElementSave element in elements)
        {
            foreach (var state in element.AllStates)
            {
                foreach (var list in state.VariableLists)
                {
                    if (list.GetRootName() != "VariableReferences" || list.ValueAsIList == null)
                    {
                        continue;
                    }
                    foreach (object? row in list.ValueAsIList)
                    {
                        int equals = row is string text ? text.IndexOf('=') : -1;
                        if (equals < 0)
                        {
                            continue;
                        }
                        string line = (string)row!;
                        DesignTokenReferences.ReplaceTokens(line.Substring(equals + 1), (token, _) =>
                        {
                            string alias = token.Substring(1, token.IndexOf(':') - 1);
                            if (seen.Add(alias))
                            {
                                aliases.Add(alias);
                            }
                            return token;
                        });
                    }
                }
            }
        }
        return aliases;
    }
}
