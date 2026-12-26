using Gum.Cli.Commands;
using Gum.DataTypes;
using Gum.Managers;
using Shouldly;
using System.CommandLine;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Runs <c>gumcli edit</c> beside the tool, for the tests that compare the files the two write.
/// </summary>
internal static class GumCliEdit
{
    /// <summary>
    /// The files of <paramref name="tree"/>'s project after <c>gumcli edit</c> applies <paramref name="operation"/>.
    /// Runs on a copy of the saved project, so the tool starts from the same files.
    /// </summary>
    public static ProjectFileSnapshot Run(ProjectTreeHarness tree, string operation)
    {
        string folder = Path.Combine(Path.GetTempPath(), "GumCliParity" + Guid.NewGuid().ToString("N"));
        GumProjectSave? toolProject = ObjectFinder.Self.GumProjectSave;
        try
        {
            string projectFolder = Path.Combine(folder, "Project");
            foreach (string file in Directory.EnumerateFiles(tree.Project.ProjectFolder, "*", SearchOption.AllDirectories))
            {
                string copy = Path.Combine(projectFolder, Path.GetRelativePath(tree.Project.ProjectFolder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
                File.Copy(file, copy);
            }
            string operations = Path.Combine(folder, "operations.json");
            File.WriteAllText(operations, $$"""{ "version": 1, "operations": [ {{operation}} ] }""");
            StringWriter output = new StringWriter();
            TextWriter standardError = Console.Error;
            TextWriter standardOut = Console.Out;
            Console.SetError(output);
            Console.SetOut(output);
            try
            {
                string projectFile = Path.Combine(projectFolder, Path.GetFileName(tree.Project.ProjectFilePath));
                EditCommand.Create((_, _) => []).Invoke(new[] { projectFile, operations }).ShouldBe(0, output.ToString());
            }
            finally
            {
                Console.SetError(standardError);
                Console.SetOut(standardOut);
            }
            return ProjectFileSnapshot.Take(projectFolder);
        }
        finally
        {
            ObjectFinder.Self.GumProjectSave = toolProject;
            Directory.Delete(folder, recursive: true);
        }
    }
}
