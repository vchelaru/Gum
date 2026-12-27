using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// One <c>gumcli edit</c> with many operations saves exactly the files in <c>EditLargeFile/Expected</c>. The operations
/// cover chained and cross-element references, exposed names, inheritance, category states, Forms properties, renames and
/// base type changes. After an intended change of what edit writes, run the test with GUM_UPDATE_EDIT_BASELINES=1.
/// </summary>
public class EditLargeFileTests : BaseTestClass
{
    [Fact]
    public void Edit_WithManyOperations_SavesTheExpectedFiles()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "EditLargeFile");
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumj");
        CliTestHelper.Run("new", projectPath).ExitCode.ShouldBe(0);
        Dictionary<string, string> before = ReadElements(Path.GetDirectoryName(projectPath)!);

        CliTestHelper result = CliTestHelper.Run("edit", projectPath, Path.Combine(folder, "operations.json"));

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        Dictionary<string, string> saved = ReadElements(Path.GetDirectoryName(projectPath)!)
            .Where(file => before.GetValueOrDefault(file.Key) != file.Value).ToDictionary(file => file.Key, file => file.Value);
        if (Environment.GetEnvironmentVariable("GUM_UPDATE_EDIT_BASELINES") == "1")
        {
            WriteExpected(saved);
            return;
        }
        Dictionary<string, string> expected = ReadElements(Path.Combine(folder, "Expected"));
        saved.Keys.ShouldBe(expected.Keys, ignoreOrder: true);
        foreach ((string file, string text) in expected)
        {
            saved[file].ShouldBe(text, file);
        }
    }

    // The files are checked out with the line endings of the system.
    private static Dictionary<string, string> ReadElements(string folder) =>
        new[] { "Components", "Screens", "Standards" }.Select(name => Path.Combine(folder, name)).Where(Directory.Exists)
            .SelectMany(path => Directory.GetFiles(path, "*", SearchOption.AllDirectories))
            .ToDictionary(file => Path.GetRelativePath(folder, file).Replace('\\', '/'), file => File.ReadAllText(file).ReplaceLineEndings("\n"));

    private static void WriteExpected(Dictionary<string, string> files)
    {
        DirectoryInfo directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(directory.FullName, "Gum.Cli.Tests.csproj")))
        {
            directory = directory.Parent ?? throw new InvalidOperationException("The test is not running inside the Gum repository.");
        }
        string expected = Path.Combine(directory.FullName, "EditLargeFile", "Expected");
        if (Directory.Exists(expected))
        {
            Directory.Delete(expected, recursive: true);
        }
        foreach ((string file, string text) in files)
        {
            string path = Path.Combine(expected, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
    }
}
