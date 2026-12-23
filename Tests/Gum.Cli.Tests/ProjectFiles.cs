using System.Text.Json.Nodes;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// File-level setup and comparison shared by the tests that check what a command writes to a project on disk.
/// </summary>
internal static class ProjectFiles
{
    private static readonly string[] XmlExtensions = { ".gumx", ".gusx", ".gucx", ".gutx", ".behx", ".ganx" };

    /// <summary>
    /// Converts the project to JSON and deletes the XML files, which <c>convert-to-json</c> leaves beside the
    /// JSON ones and which would hide a lookup that uses an XML extension. Returns the .gumj path.
    /// </summary>
    public static string ConvertToJsonOnly(string gumxPath)
    {
        CliTestHelper.Run("convert-to-json", gumxPath).ExitCode.ShouldBe(0);
        foreach (string file in Directory.GetFiles(Path.GetDirectoryName(gumxPath)!, "*", SearchOption.AllDirectories)
            .Where(file => XmlExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase)))
        {
            File.Delete(file);
        }
        return Path.ChangeExtension(gumxPath, ".gumj");
    }

    /// <summary>
    /// Makes the project look like one a version 6 Gum saved: that version, and no standard variable a later version added.
    /// </summary>
    public static void LowerToVersion6(string projectPath)
    {
        GumProjectSave project = GumProjectSave.Load(projectPath, out _)!;
        project.Version = (int)GumProjectSave.GumxVersions.FontCachePathHash;
        int removed = 0;
        foreach (StandardElementSave standard in project.StandardElements)
        {
            HashSet<string> newer = BuiltInVariables(standard)
                .Where(item => item.MinimumGumxVersion > project.Version).Select(item => item.Name).ToHashSet();
            removed += standard.DefaultState.Variables.RemoveAll(item => newer.Contains(item.Name));
        }
        removed.ShouldBeGreaterThan(0);
        project.Save(projectPath, saveElements: true);
    }

    /// <summary>The variables this release gives a standard's default state; none for a standard it does not define.</summary>
    public static IReadOnlyList<VariableSave> BuiltInVariables(StandardElementSave standard) =>
        StandardElementsManager.Self.GetDefaultStateFor(standard.Name, throwExceptionOnMissing: false)?.Variables
            ?? new List<VariableSave>();

    /// <summary>Parses a JSON file, applies <paramref name="change"/> and writes it back.</summary>
    public static void ChangeJson(string path, Action<JsonNode> change)
    {
        JsonNode root = JsonNode.Parse(File.ReadAllText(path))!;
        change(root);
        File.WriteAllText(path, root.ToJsonString());
    }

    /// <summary>The bytes of every file under <paramref name="directory"/>, by full path.</summary>
    public static Dictionary<string, byte[]> Read(string directory) =>
        Directory.GetFiles(directory, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);

    /// <summary>The files, relative to <paramref name="directory"/> with <c>/</c>, that were added, removed or changed since <paramref name="before"/>.</summary>
    public static string[] ChangedSince(string directory, Dictionary<string, byte[]> before)
    {
        Dictionary<string, byte[]> after = Read(directory);
        return before.Keys.Union(after.Keys)
            .Where(path => !before.TryGetValue(path, out byte[]? old) || !after.TryGetValue(path, out byte[]? now) || !old.AsSpan().SequenceEqual(now))
            .Select(path => Path.GetRelativePath(directory, path).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray();
    }
}
