using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// Creates each project a test class starts from once, and gives every test its own copy. A Forms project has
/// about 140 files, and every <c>edit</c> opens and checks all of them, so <see cref="KeepOnly"/> cuts it down to the
/// controls the tests use.
/// </summary>
public sealed class PreparedProjectFixture : IDisposable
{
    private readonly string _directory;
    private readonly HashSet<string> _prepared;

    public PreparedProjectFixture()
    {
        _directory = Path.Combine(Path.GetTempPath(), "GumCliTests", nameof(PreparedProjectFixture) + "_" + Guid.NewGuid().ToString("N"));
        _prepared = new HashSet<string>();
    }

    /// <summary>
    /// Copies the project named <paramref name="key"/> into <paramref name="tempDirectory"/> and returns the copy's
    /// path. The first call for a key runs <paramref name="prepare"/> with the path to create the project at.
    /// </summary>
    public string Copy(string key, string tempDirectory, string projectFileName, Action<string> prepare)
    {
        string source = Path.Combine(_directory, key);
        if (!_prepared.Contains(key))
        {
            prepare(Path.Combine(source, projectFileName));
            _prepared.Add(key);
        }

        string destination = Path.Combine(tempDirectory, Path.GetFileNameWithoutExtension(projectFileName));
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        return Path.Combine(destination, projectFileName);
    }

    /// <summary>
    /// Removes every component and behavior from the Forms project at <paramref name="projectPath"/> except
    /// <paramref name="componentNames"/> and what those name, directly or through each other.
    /// </summary>
    public static void KeepOnly(string projectPath, params string[] componentNames)
    {
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        string directory = Path.GetDirectoryName(projectPath)!;
        Dictionary<ElementReference, string> components = project.ComponentReferences.ToDictionary(
            item => item, item => Directory.GetFiles(Path.Combine(directory, "Components"), item.Name + ".guc?").Single());
        Dictionary<BehaviorReference, string> behaviors = project.BehaviorReferences.ToDictionary(
            item => item, item => Directory.GetFiles(Path.Combine(directory, "Behaviors"), item.Name + ".beh?").Single());

        HashSet<string> kept = new HashSet<string>(componentNames);
        Queue<string> toRead = new Queue<string>(components.Where(item => kept.Contains(item.Key.Name)).Select(item => item.Value));
        toRead.Count.ShouldBe(componentNames.Length);
        while (toRead.TryDequeue(out string? file))
        {
            string text = File.ReadAllText(file);
            foreach ((string name, string path) in components.Select(item => (item.Key.Name, item.Value))
                .Concat(behaviors.Select(item => (item.Key.Name, item.Value))))
            {
                if (text.Contains(name) && kept.Add(name))
                {
                    toRead.Enqueue(path);
                }
            }
        }

        foreach (string file in components.Where(item => !kept.Contains(item.Key.Name)).Select(item => item.Value)
            .Concat(behaviors.Where(item => !kept.Contains(item.Key.Name)).Select(item => item.Value)))
        {
            File.Delete(file);
        }
        project.ComponentReferences.RemoveAll(item => !kept.Contains(item.Name));
        project.BehaviorReferences.RemoveAll(item => !kept.Contains(item.Name));
        project.Save(projectPath, saveElements: false);
        CliTestHelper check = CliTestHelper.Run("check", projectPath);
        check.ExitCode.ShouldBe(0, check.StandardOutput + check.StandardError);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
