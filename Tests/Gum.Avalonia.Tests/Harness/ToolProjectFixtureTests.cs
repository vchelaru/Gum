using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.Errors;
using Gum.ProjectServices;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.Harness;

public class ToolProjectFixtureTests
{
    [AvaloniaFact]
    public void DeleteChildrenChoice_IsRememberedInAFixture_AndForgottenByTheNext()
    {
        using (ToolProjectFixture first = new ToolProjectFixture("GumFixtureTests"))
        {
            DeleteAParent(first, pickDeleteChildren: true);
            DeleteAParent(first, pickDeleteChildren: null).ShouldBeTrue();
        }

        using ToolProjectFixture second = new ToolProjectFixture("GumFixtureTests");
        DeleteAParent(second, pickDeleteChildren: null).ShouldBeFalse();
    }

    // Returns whether the dialog opened with "Delete parent and children" picked; null accepts it as it opened.
    private static bool DeleteAParent(ToolProjectFixture fixture, bool? pickDeleteChildren)
    {
        ComponentSave page = fixture.AddComponent("Page" + fixture.Project.Components.Count);
        InstanceSave box = fixture.AddInstance(page, "Box", "Container");
        fixture.AddInstance(page, "Label", "Text");
        page.GetDefaultStateOrThrow().SetValue("Label.Parent", "Box", "string");
        fixture.SelectedState.SelectedInstance = box;
        bool? openedWithDeleteChildren = null;
        fixture.Dialogs.AnswerNext<DeleteOptionsDialogViewModel>(dialog =>
        {
            DeleteOptionChoiceViewModel choice = dialog.Choices.ShouldHaveSingleItem();
            openedWithDeleteChildren = choice.Options[1].IsChecked;
            if (pickDeleteChildren != null)
            {
                choice.Options[0].IsChecked = !pickDeleteChildren.Value;
                choice.Options[1].IsChecked = pickDeleteChildren.Value;
            }
            return true;
        });

        TestAppBuilder.Services.GetRequiredService<IEditCommands>().DeleteSelection();

        return openedWithDeleteChildren.ShouldNotBeNull();
    }

    [AvaloniaFact]
    public void Dispose_WhileAProjectLoadIsRunning_LeavesNoProjectFromThatLoadBehind()
    {
        IProjectManager projectManager = TestAppBuilder.Services.GetRequiredService<IProjectManager>();
        string otherFolder = Path.Combine(Path.GetTempPath(), "GumFixtureTests", Guid.NewGuid().ToString("N"));
        FilePath otherProject;
        try
        {
            using (ToolProjectFixture fixture = new ToolProjectFixture("GumFixtureTests"))
            {
                fixture.SaveAndReload();
                foreach (string file in Directory.GetFiles(fixture.ProjectFolder, "*.g*x", SearchOption.AllDirectories))
                {
                    string target = Path.Combine(otherFolder, Path.GetRelativePath(fixture.ProjectFolder, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target);
                }
                otherProject = new FilePath(Path.Combine(otherFolder, Path.GetFileName(fixture.ProjectFilePath)));

                // A test that fails while waiting for a load leaves it running when its fixture is disposed.
                projectManager.LoadProjectAsync(otherProject);
            }

            // The next test pumps the UI thread, which is where the load would finish.
            for (int i = 0; i < 200; i++)
            {
                Thread.Sleep(10);
                Dispatcher.UIThread.RunJobs();
            }

            string? openProject = projectManager.GumProjectSave?.FullFileName;
            (openProject != null && new FilePath(openProject) == otherProject).ShouldBeFalse(
                $"the load the disposed fixture left running replaced the project afterwards ({openProject})");
        }
        finally
        {
            projectManager.CreateNewProject();
            try
            {
                Directory.Delete(otherFolder, recursive: true);
            }
            catch (IOException)
            {
                // A file watcher may still hold it; the temp folder is cleaned up later.
            }
        }
    }

    [AvaloniaFact]
    public void Dispose_WhileAnErrorCheckReadsTheFolder_LeavesNoLineInTheNextTestsOutput()
    {
        IServiceProvider services = TestAppBuilder.Services;
        PluginManager pluginManager = services.GetRequiredService<PluginManager>();
        HeadlessErrorChecker headless = (HeadlessErrorChecker)services.GetRequiredService<IHeadlessErrorChecker>();
        IFontReferenceCacheSource fonts = services.GetRequiredService<IFontReferenceCacheSource>();
        HeldFolderReader reader = new HeldFolderReader();
        ToolProjectFixture fixture = new ToolProjectFixture("GumFixtureTests");
        GumProjectSave project = fixture.Project;
        Mock<IErrorChecker> errorChecker = new Mock<IErrorChecker>();
        errorChecker.Setup(checker => checker.BeginProjectErrors(It.IsAny<GumProjectSave>()))
            .Returns<GumProjectSave>(checkedProject => checkedProject == project
                ? new ProjectErrorCheck(headless, project, fonts.For(project), reader)
                : headless.BeginProjectErrors(checkedProject));
        MainErrorsPlugin plugin = ActivatorUtilities.CreateInstance<MainErrorsPlugin>(services, errorChecker.Object);
        pluginManager.PluginContainers[plugin] = new PluginContainer(plugin);
        try
        {
            Task[] workers;
            try
            {
                BackgroundProjectErrorCheck check = plugin.BackgroundCheck.ShouldNotBeNull();
                check.Start(_ => { });
                Dispatcher.UIThread.RunJobs();
                workers = check.RunningWorkers.ToArray();
                workers.ShouldHaveSingleItem();
                fixture.WaitingForErrorChecks = reader.Release;
            }
            finally
            {
                fixture.Dispose();
            }

            // The next test starts here.
            using ToolExceptionWatch nextTest = new ToolExceptionWatch();
            reader.Release();
            Task.WaitAll(workers, TimeSpan.FromSeconds(30)).ShouldBeTrue("the check finished");
            Dispatcher.UIThread.RunJobs();

            reader.FoldersRead.ShouldBeGreaterThan(0);
            nextTest.AssertClean();
        }
        finally
        {
            reader.Release();
            pluginManager.PluginContainers.Remove(plugin);
        }
    }

    // Holds the check's worker until the test lets it go, then lists the project's folder as the real one does.
    private sealed class HeldFolderReader : IFileNameCaseChecker
    {
        private readonly ManualResetEventSlim _released;

        public HeldFolderReader()
        {
            _released = new ManualResetEventSlim();
        }

        public int FoldersRead { get; private set; }

        public void Release() => _released.Set();

        public string? FindCaseMismatch(string rootDirectory, string relativePath)
        {
            // The limit only stops a hang.
            _released.Wait(TimeSpan.FromSeconds(30));
            Directory.GetFiles(rootDirectory);
            FoldersRead++;
            return null;
        }
    }
}
