namespace Gum.RepoHygiene.Tests;

/// <summary>
/// A test project whose tests load a project into the process-wide ObjectFinder must run its classes one at a time.
/// Otherwise one class clears the project while another is reading it, which fails only now and then.
/// </summary>
public class TestParallelizationTests
{
    [Fact]
    public void TestProjectsThatSetTheGlobalProject_DisableParallelization()
    {
        List<string> checkedProjects = new List<string>();
        List<string> violations = new List<string>();
        string[] roots = { Path.Combine(RepoPaths.RepoRoot, "Tests"), Path.Combine(RepoPaths.RepoRoot, "MonoGameGum.Tests") };

        foreach (string project in roots.SelectMany(root => Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)))
        {
            if (IsBuildOutput(project) || !File.ReadAllText(project).Contains("\"xunit\""))
            {
                continue;
            }

            List<string> sources = Directory.EnumerateFiles(Path.GetDirectoryName(project)!, "*.cs", SearchOption.AllDirectories)
                .Where(file => !IsBuildOutput(file))
                .Select(File.ReadAllText)
                .ToList();
            if (!sources.Any(source => source.Contains("ObjectFinder.Self.GumProjectSave = ")))
            {
                continue;
            }

            string name = Path.GetFileNameWithoutExtension(project);
            checkedProjects.Add(name);
            if (!sources.Any(source => source.Contains("DisableTestParallelization = true")))
            {
                violations.Add(name);
            }
        }

        Assert.Contains("MonoGameGum.Tests", checkedProjects);
        Assert.True(violations.Count == 0,
            "Add [assembly: CollectionBehavior(DisableTestParallelization = true)] to: " + string.Join(", ", violations));
    }

    private static bool IsBuildOutput(string path)
    {
        string normalized = path.Replace('\\', '/');
        return normalized.Contains("/obj/") || normalized.Contains("/bin/");
    }
}
