using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.ProjectServices.Upgrading;

namespace Gum.ProjectServices.Tests.Upgrading;

/// <summary>A saved project in its own temp folder, with a screen "MainScreen", for the upgrade tests.</summary>
internal sealed class UpgradeTestProject : IDisposable
{
    public UpgradeTestProject(string fileName = "Game.gumx")
    {
        Folder = Path.Combine(Path.GetTempPath(), "GumUpgrade_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Folder);
        StandardElementsManager.Self.Initialize();
        FilePath = Path.Combine(Folder, fileName);
        new ProjectCreator().Create(FilePath);
        Project = new ProjectLoader().Load(FilePath).Project!;
        ObjectFinder.Self.GumProjectSave = Project;
        // The default font of older projects.
        Project.StandardElements.Single(element => element.Name == "Text").DefaultState!.SetValue("Font", "Arial", "string");
        Screen = new ScreenSave { Name = "MainScreen" };
        Screen.States.Add(new StateSave { Name = "Default", ParentContainer = Screen });
        Project.Screens.Add(Screen);
        Project.ScreenReferences.Add(new ElementReference { Name = Screen.Name, ElementType = ElementType.Screen });
    }

    public string Folder { get; }

    public string FilePath { get; }

    public GumProjectSave Project { get; }

    public ScreenSave Screen { get; }

    public static ProjectVersionUpgrader CreateUpgrader(IProjectSaver? saver = null) =>
        new ProjectVersionUpgrader(new ProjectLoader(), saver ?? new ProjectSaver(new StateVariableSorter()));

    /// <summary>Adds an instance to the screen and sets one string variable on it.</summary>
    public void AddInstance(string name, string type, string variable, string value, StateSave? state = null)
    {
        Screen.Instances.Add(new InstanceSave { Name = name, BaseType = type, ParentContainer = Screen });
        (state ?? Screen.DefaultState!).Variables.Add(
            new VariableSave { Name = $"{name}.{variable}", Type = "string", Value = value, SetsValue = true });
    }

    /// <summary>Writes the project at <paramref name="version"/>, its standards without the variables later versions add.</summary>
    public void SaveAtVersion(int version)
    {
        foreach (StandardElementSave standard in Project.StandardElements)
        {
            StateSave builtIn = StandardElementsManager.Self.GetDefaultStateFor(standard.Name)!;
            string[] newer = builtIn.Variables.Where(variable => variable.MinimumGumxVersion > version).Select(variable => variable.Name).ToArray();
            standard.DefaultState!.Variables.RemoveAll(variable => newer.Contains(variable.Name));
        }
        Project.Version = version;
        Project.Save(FilePath, saveElements: true);
    }

    public Dictionary<string, string> ReadFiles() => Directory.GetFiles(Folder, "*", SearchOption.AllDirectories)
        .ToDictionary(file => Path.GetRelativePath(Folder, file), File.ReadAllText);

    public string WriteFile(string relativePath, string content)
    {
        string path = Path.Combine(Folder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    public void Dispose()
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }
}
