using Gum.Avalonia.Tests.Harness;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Managers;
using Gum.Plugins.ImportPlugin.Services;
using ImportFromGumxPlugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

// A scenario's Auto Save setting; the previous one comes back afterwards.
internal sealed class AutoSaveScope : IDisposable
{
    private readonly IProjectManager _projectManager;
    private readonly bool _was;

    public AutoSaveScope(bool autoSave)
    {
        _projectManager = TestAppBuilder.Services.GetRequiredService<IProjectManager>();
        _was = _projectManager.AutoSave;
        _projectManager.AutoSave = autoSave;
    }

    public void Dispose() => _projectManager.AutoSave = _was;
}

// A copy of the open project's files whose elements a test changes and imports back.
internal sealed class SourceCopy : IDisposable
{
    private readonly string _folder;

    private SourceCopy(string folder, GumProjectSave project)
    {
        _folder = folder;
        Project = project;
    }

    public GumProjectSave Project { get; }

    public static async Task<SourceCopy> Create(ToolProjectFixture openProject)
    {
        TestAppBuilder.Services.GetRequiredService<IFileCommands>().ForceSaveProject(forceSaveContainedElements: true);
        string folder = Path.Combine(Path.GetTempPath(), "GumImportSource_" + Guid.NewGuid().ToString("N"));
        foreach (string file in Directory.GetFiles(openProject.ProjectFolder, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(folder, Path.GetRelativePath(openProject.ProjectFolder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
        GumProjectSave? project = await TestAppBuilder.Services.GetRequiredService<IGumxSourceService>()
            .LoadProjectAsync(Path.Combine(folder, Path.GetFileName(openProject.ProjectFilePath)));
        return new SourceCopy(folder, project.ShouldNotBeNull());
    }

    public Task<ImportResult> Import(ImportSelections selections, ConflictResolution resolution = ConflictResolution.Overwrite,
        string destinationSubfolder = "", Action? beforeImport = null)
    {
        SaveFiles(selections);
        return ImportSavedFiles(selections, resolution, destinationSubfolder, beforeImport);
    }

    // The import reads Standards and behaviors from their files.
    public void SaveFiles(ImportSelections selections)
    {
        foreach (StandardElementSave standard in selections.Standards)
        {
            standard.Save(PathOf("Standards/" + standard.Name + ".gutx"), useCompactFormat: true);
        }
        foreach (BehaviorSave behavior in selections.Behaviors)
        {
            Directory.CreateDirectory(PathOf("Behaviors"));
            behavior.Save(PathOf("Behaviors/" + behavior.Name + ".behx"), useCompactFormat: true);
        }
    }

    public Task<ImportResult> ImportSavedFiles(ImportSelections selections, ConflictResolution resolution,
        string destinationSubfolder = "", Action? beforeImport = null) =>
        TestAppBuilder.Services.GetRequiredService<IGumxImportService>().ImportAsync(selections, Project, _folder, destinationSubfolder, resolution, beforeImport);

    public string PathOf(string relativePath) => Path.Combine(_folder, relativePath);

    public void WriteFile(string relativePath, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(relativePath))!);
        File.WriteAllText(PathOf(relativePath), text);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
