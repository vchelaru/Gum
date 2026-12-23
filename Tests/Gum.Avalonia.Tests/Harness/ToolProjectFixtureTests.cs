using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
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
}
