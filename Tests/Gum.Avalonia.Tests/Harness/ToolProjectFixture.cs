using System.Diagnostics;
using Avalonia.Threading;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Avalonia.Plugins.EditorTab;
using Gum.Avalonia.Plugins.TextureCoordinates;
using Gum.Gui.Plugins;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.BaseClasses;
using Gum.Plugins.Errors;
using Gum.ProjectServices.Editing;
using Gum.Services.Dialogs;
using Gum.StateAnimation.SaveClasses;
using Gum.ToolCommands;
using Gum.ToolStates;
using Gum.Undo;
using Microsoft.Extensions.DependencyInjection;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// A new project in a temp folder, loaded into the head's real service graph, built and selected
/// through the tool's own commands so every plugin sees the events it would see in the tool. Every
/// dialog the tool opens meanwhile is answered by <see cref="Dialogs"/>. Dispose puts the tool back
/// the way it was: no project in the temp folder, no selection, the real dialogs, the user's own
/// per-user folder, the head's tabs as the tool starts them.
/// </summary>
internal sealed class ToolProjectFixture : IDisposable
{
    private static IServiceProvider Services => TestAppBuilder.Services;

    private readonly string? _originalUserDataOverride;
    private readonly IDisposable _dialogScope;
    private readonly PluginManager _pluginManager;
    private readonly IEnumerable<PluginBase>? _originalPlugins;

    /// <param name="folderName">Folder under the temp folder the project goes into, named for the harness.</param>
    /// <param name="projectFileName">The project's file name; a .gumj name makes a JSON project.</param>
    /// <param name="userDataFolder">
    /// Where the tool's per-user files go for this run; a second fixture given the same folder starts
    /// the way a restarted tool would. Defaults to a folder under the temp project.
    /// </param>
    public ToolProjectFixture(string folderName, string projectFileName = "Harness.gumx", string? userDataFolder = null)
    {
        // Work another test left queued (a tree view syncing its selection, say) runs now, against
        // that test's state, not later against this fixture's project and selection.
        Dispatcher.UIThread.RunJobs();
        ToolStartup.ResetTabVisibility();
        ProjectFolder = Path.Combine(Path.GetTempPath(), folderName, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(ProjectFolder);

        _originalUserDataOverride = FileManager.UserApplicationDataFolderOverride;
        FileManager.UserApplicationDataFolderOverride = userDataFolder ?? Path.Combine(ProjectFolder, "UserData");
        Dialogs = new ScriptedDialogService();
        _dialogScope = ((SwitchableDialogService)Services.GetRequiredService<IDialogService>()).Use(Dialogs);
        // The editor tab draws on a canvas the headless run never builds, so every element it is
        // asked to show throws and the plugin manager disables it for the rest of the run, which
        // breaks later tests that need it (CanvasRedrawTests). It sits out while the fixture runs,
        // and so does the Texture Coordinates tab, which reads the visuals the editor tab builds.
        _pluginManager = Services.GetRequiredService<PluginManager>();
        _originalPlugins = _pluginManager.Plugins;
        // The delete dialog opens on the last "Delete children?" pick, which must not be another test's.
        _pluginManager.InitializedPlugins.OfType<DeleteObjectPlugin>().Single().LastShouldDeleteChildren = false;
        _pluginManager.Plugins = _pluginManager.InitializedPlugins.Where(plugin => !IsCanvasPlugin(plugin)).ToList();
        try
        {
            SelectedState = Services.GetRequiredService<ISelectedState>();
            UndoManager = Services.GetRequiredService<IUndoManager>();
            ElementCommands = Services.GetRequiredService<IElementCommands>();
            SelectedState.SelectedElement = null;
            IProjectManager projectManager = Services.GetRequiredService<IProjectManager>();
            projectManager.CreateNewProject();
            Project = projectManager.GumProjectSave!;
            ProjectFilePath = Path.Combine(ProjectFolder, projectFileName);
            Project.FullFileName = ProjectFilePath;
        }
        catch
        {
            // Nothing disposes a fixture whose constructor threw.
            Restore();
            throw;
        }
    }

    /// <summary>The temp project; a new object after <see cref="SaveAndReload"/>.</summary>
    public GumProjectSave Project { get; private set; }

    /// <summary>The project file's full path.</summary>
    public string ProjectFilePath { get; private set; }

    /// <summary>
    /// Follows the tool to the project file it now edits in the same folder (Convert to JSON opens
    /// the .gumj it wrote), so <see cref="SaveAndReload"/> and the oracles use that file.
    /// </summary>
    public void FollowProjectFile(string projectFilePath)
    {
        ProjectFilePath = projectFilePath;
        Project = Services.GetRequiredService<IProjectManager>().GumProjectSave
            ?? throw new InvalidOperationException("The tool has no project loaded.");
    }

    /// <summary>The folder <see cref="Project"/> lives in.</summary>
    public string ProjectFolder { get; }

    /// <summary>The scripted dialogs; queue an answer before the gesture that opens one.</summary>
    public ScriptedDialogService Dialogs { get; }

    public ISelectedState SelectedState { get; }

    public IUndoManager UndoManager { get; }

    public IElementCommands ElementCommands { get; }

    /// <summary>Called when <see cref="Dispose"/> starts to wait for error checks that still read the project folder.</summary>
    public Action? WaitingForErrorChecks { get; set; }

    /// <summary>
    /// Puts a project where the New Project dialog's default name and location point, so the dialog opens refusing them, as it
    /// does for a user who kept the default name once. OK stays off until the folder checks of the next edit finish.
    /// </summary>
    public void TakeDefaultNewProjectName()
    {
        string parent = Path.Combine(ProjectFolder, "Taken");
        Directory.CreateDirectory(Path.Combine(parent, "MyGame"));
        File.WriteAllText(Path.Combine(parent, "MyGame", "MyGame.gumj"), string.Empty);
        Services.GetRequiredService<INewProjectLocationSettings>().RememberNewProjectParent(parent);
    }

    #region Building the project

    /// <summary>
    /// Adds a component of <paramref name="baseType"/> through the tool's add command, which selects it. Part of the
    /// project the scenario starts from, so it leaves no undo step.
    /// </summary>
    public ComponentSave AddComponent(string name, string baseType = "Container")
    {
        ProjectCommands projectCommands = Services.GetRequiredService<ProjectCommands>();
        ComponentSave component = new ComponentSave();
        projectCommands.PrepareNewComponentSave(component, name, baseType);
        WithoutAddStep(() => projectCommands.AddComponent(component));
        return component;
    }

    /// <summary>Adds a screen through the tool's add command. Part of the project the scenario starts from, so it leaves no undo step.</summary>
    public ScreenSave AddScreen(string name)
    {
        ScreenSave? screen = null;
        WithoutAddStep(() => screen = Services.GetRequiredService<ProjectCommands>().AddScreen(name));
        return screen!;
    }

    // Drops the step the add recorded, as if the element had come with the loaded project.
    private void WithoutAddStep(Action add)
    {
        HistoryAction? newestBefore = UndoManager.History.Actions.LastOrDefault();
        add();
        HistoryAction? newest = UndoManager.History.Actions.LastOrDefault();
        if (newest != null && newest != newestBefore)
        {
            UndoManager.History.RemoveAll(step => step == newest);
            UndoManager.BroadcastUndosChanged();
        }
    }

    /// <summary>Adds an instance of <paramref name="type"/> to <paramref name="owner"/> through the tool's command, which selects it.</summary>
    public InstanceSave AddInstance(ElementSave owner, string name, string type) =>
        ElementCommands.AddInstance(owner, name, type) ?? throw new InvalidOperationException($"A plugin rejected the instance {name}.");

    /// <summary>
    /// Adds a state category to <paramref name="owner"/>, recording undo as the Add Category dialog
    /// does. Without the record, the next undone edit would restore a baseline from before the add.
    /// </summary>
    public StateSaveCategory AddCategory(ElementSave owner, string name)
    {
        using IDisposable undoLock = UndoManager.RequestLock(owner);
        return ElementCommands.AddCategory(owner, name);
    }

    /// <summary>Adds a state named <paramref name="name"/> to <paramref name="category"/>, recording undo as the Add State dialog does.</summary>
    public StateSave AddState(ElementSave owner, StateSaveCategory category, string name)
    {
        using IDisposable undoLock = UndoManager.RequestLock(owner);
        return ElementCommands.AddState(owner, category, name);
    }

    /// <summary>
    /// Writes <paramref name="animations"/> as <paramref name="owner"/>'s sidecar and lists it in the element's
    /// AnimationFiles (#7981), as a project the tool saved would have it. Records undo so a later undone edit keeps
    /// the reference, and saves the element.
    /// </summary>
    public void WriteAnimations(ElementSave owner, ElementAnimationsSave animations)
    {
        FilePath path = ElementAnimationFiles.GetPath(owner, Project)
            ?? throw new InvalidOperationException("The project has no file name, so the element has no sidecar path.");
        animations.Save(path.FullPath);
        using (UndoManager.RequestLock(owner))
        {
            ElementAnimationFiles.UpdateReference(owner, Project, hasAnimations: true);
        }
        Services.GetRequiredService<IFileCommands>().TryAutoSaveElement(owner);
    }

    /// <summary>
    /// Saves every file, then opens the project again through the tool's own load path, as a user
    /// reopening it does. Objects taken from the old <see cref="Project"/> are stale afterwards.
    /// </summary>
    public void SaveAndReload()
    {
        Services.GetRequiredService<IFileCommands>().ForceSaveProject(forceSaveContainedElements: true);
        OpenProject(ProjectFilePath);
    }

    /// <summary>Opens the project file already on disk at <paramref name="projectFilePath"/> through the tool's own load path, saving nothing first.</summary>
    public void OpenProject(string projectFilePath)
    {
        IProjectManager projectManager = Services.GetRequiredService<IProjectManager>();
        GumProjectSave before = Project;
        // As FileCommands does before every load. A selection still there during the load is dropped without
        // telling the plugins, and the editor tab would keep it for the rest of the run.
        SelectedState.SelectedInstance = null;
        SelectedState.SelectedElement = null;
        Task load = projectManager.LoadProjectAsync(new FilePath(projectFilePath));
        // [AvaloniaFact] tests stay synchronous; the load posts work to the UI thread it waits on.
        Stopwatch waited = Stopwatch.StartNew();
        while (!load.IsCompleted)
        {
            if (waited.Elapsed > TimeSpan.FromSeconds(30))
            {
                // A load that never finishes fails here, not at the test run's timeout.
                throw new TimeoutException("The load did not finish within 30 seconds.");
            }
            Thread.Sleep(10);
            Dispatcher.UIThread.RunJobs();
        }
        load.GetAwaiter().GetResult();
        Dispatcher.UIThread.RunJobs();
        ProjectFilePath = projectFilePath;
        Project = projectManager.GumProjectSave ?? throw new InvalidOperationException("The load left no project loaded.");
        if (ReferenceEquals(Project, before))
        {
            // The tool ignores a load while another is in progress; every later load would be ignored too.
            throw new InvalidOperationException(
                $"The load was ignored because another project load is still in progress ({(projectManager as ProjectManager)?.InFlightLoadProjectTask?.Status}).");
        }
    }

    /// <summary>
    /// Lets the editor tab and Texture Coordinates tab plugins, which sit out while the fixture
    /// runs, receive events again; for a harness that has given them canvases on a graphics device.
    /// Dispose restores the plugins the fixture started with.
    /// </summary>
    public void IncludeCanvasTabs()
    {
        IEnumerable<PluginBase> current = _pluginManager.Plugins ?? Enumerable.Empty<PluginBase>();
        // In the composed order, which event dispatch follows.
        _pluginManager.Plugins = (_originalPlugins ?? Enumerable.Empty<PluginBase>())
            .Where(plugin => IsCanvasPlugin(plugin) || current.Contains(plugin))
            .ToList();
    }

    private static bool IsCanvasPlugin(PluginBase plugin) =>
        plugin is AvaloniaEditorTabPlugin or AvaloniaTextureCoordinatePlugin;

    /// <summary>The standard element named <paramref name="name"/> (Text, Sprite, Container...).</summary>
    public StandardElementSave Standard(string name) => Project.StandardElements.Single(element => element.Name == name);

    #endregion

    /// <summary>Clears the selection and the project, and restores the dialogs and per-user folder.</summary>
    public void Dispose()
    {
        // A test that failed waiting on a load leaves it running; it must finish here, against
        // this fixture, not replace the next test's project when that test pumps the UI thread.
        IProjectManager projectManager = Services.GetRequiredService<IProjectManager>();
        bool loadFinished = WaitForLoad((projectManager as ProjectManager)?.InFlightLoadProjectTask, TimeSpan.FromSeconds(60));
        try
        {
            SelectedState.SelectedInstance = null;
            SelectedState.SelectedElement = null;
            // The temp folder goes away below, so the tool must not keep a project that points into it.
            projectManager.CreateNewProject();
            ObjectFinder.Self.GumProjectSave = null;
        }
        finally
        {
            // A failed test's harness must still hand the dialogs back, or every later one fails too.
            Restore();
        }
        WaitForErrorChecks(TimeSpan.FromSeconds(5));
        try
        {
            Directory.Delete(ProjectFolder, recursive: true);
        }
        catch
        {
            // A file watcher may still hold the folder; the temp folder is cleaned up later.
        }
        if (!loadFinished)
        {
            throw new TimeoutException("A project load started during the test never finished; it will replace a later test's project.");
        }
    }

    // A check whose files disappear under it writes its failure to Output during the next test. The workers don't need
    // the UI thread this blocks, and a check that has not started its worker yet starts over with the new project.
    private void WaitForErrorChecks(TimeSpan timeout)
    {
        Task[] workers = _pluginManager.PluginContainers.Keys.OfType<MainErrorsPlugin>()
            .SelectMany(plugin => plugin.BackgroundCheck?.RunningWorkers ?? [])
            .ToArray();
        if (workers.Length == 0)
        {
            return;
        }
        WaitingForErrorChecks?.Invoke();
        try
        {
            Task.WaitAll(workers, timeout);
        }
        catch (AggregateException)
        {
            // A worker that failed is done with the folder too; the check reports the failure itself.
        }
    }

    private static bool WaitForLoad(Task? load, TimeSpan timeout)
    {
        System.Diagnostics.Stopwatch stopwatch = System.Diagnostics.Stopwatch.StartNew();
        while (load is { IsCompleted: false })
        {
            if (stopwatch.Elapsed > timeout)
            {
                return false;
            }
            Thread.Sleep(10);
            Dispatcher.UIThread.RunJobs();
        }
        return true;
    }

    private void Restore()
    {
        _pluginManager.Plugins = _originalPlugins;
        ToolStartup.ResetTabVisibility();
        _dialogScope.Dispose();
        FileManager.UserApplicationDataFolderOverride = _originalUserDataOverride;
    }
}
