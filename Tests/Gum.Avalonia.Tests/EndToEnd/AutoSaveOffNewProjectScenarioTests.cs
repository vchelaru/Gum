using System.Runtime.ExceptionServices;
using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.Dialogs;
using Gum.Logic;
using Gum.Managers;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// File > New Project while Auto Save is off: creating a project is an explicit request for it to exist on disk, so
/// the project file, its starting screen and its theme are written whatever the Auto Save setting.
/// </summary>
[Trait("Category", "EndToEnd")]
public class AutoSaveOffNewProjectScenarioTests
{
    private static readonly TimeSpan AsyncWork = TimeSpan.FromSeconds(90);

    private static IServiceProvider Services => TestAppBuilder.Services;

    private static IProjectManager ProjectManager => Services.GetRequiredService<IProjectManager>();

    private static void RunDialog(ProjectTreeHarness tree, Action<NewProjectDialogDriver> script)
    {
        Exception? failure = null;
        tree.Dialogs.AnswerNextInWindow<NewProjectDialogViewModel>(window =>
        {
            try
            {
                script(new NewProjectDialogDriver(window));
            }
            catch (Exception exception)
            {
                failure = exception;
                throw;
            }
        });
        tree.PickMainMenu("File", "New Project");
        if (failure != null)
        {
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Feature", "FILE-001")]
    public void NewProject_WithAutoSaveOff_WritesTheProjectFileTheStartingScreenAndTheTheme(bool includeForms)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.SaveAll();
        string location = Path.Combine(tree.Project.ProjectFolder, "Out");
        Directory.CreateDirectory(location);
        bool autoSave = ProjectManager.AutoSave;
        try
        {
            ProjectManager.AutoSave = false;

            RunDialog(tree, dialog =>
            {
                dialog.TypeName("Fresh");
                dialog.TypeLocation(location);
                dialog.SetChecked(NewProjectDialogText.IncludeForms, includeForms);
                dialog.ClickOk();
            });
            string gumFolder = Path.Combine(location, "Fresh");
            string projectFile = Path.Combine(gumFolder, "Fresh.gumj");
            // The project file is written in the same step that gives the project its location, so check it
            // there: without it the starting screen never comes, and waiting for the screen only times out.
            tree.WaitUntil(() => ProjectManager.GumProjectSave?.FullFileName is { } name && new FilePath(name) == new FilePath(projectFile),
                AsyncWork, "the new project's location");
            File.Exists(projectFile).ShouldBeTrue("the project file is on disk as soon as the project has its location");
            tree.WaitUntil(() => tree.SelectedState.SelectedScreen?.Name == NewProjectLogic.StartingScreenName,
                AsyncWork, "the new project's starting screen");

            File.Exists(Path.Combine(gumFolder, "Screens", NewProjectLogic.StartingScreenName + ".gusj")).ShouldBeTrue("the starting screen is on disk");
            GumProjectSave project = ProjectManager.GumProjectSave.ShouldNotBeNull();
            if (includeForms)
            {
                project.Components.ShouldNotBeEmpty();
                foreach (ComponentSave component in project.Components)
                {
                    File.Exists(Path.Combine(gumFolder, "Components", component.Name + ".gucj")).ShouldBeTrue($"{component.Name} is on disk");
                }
            }
            Services.GetRequiredService<IUnsavedChangesTracker>().HasAnyUnsavedChanges(project).ShouldBeFalse("a new project starts saved");
            GumProjectSave reloaded = GumProjectSave.Load(Path.Combine(gumFolder, "Fresh.gumj"), out _).ShouldNotBeNull();
            reloaded.ScreenReferences.Select(reference => reference.Name).ShouldContain(NewProjectLogic.StartingScreenName);

            tree.Project.FollowProjectFile(project.FullFileName!);
        }
        finally
        {
            ProjectManager.AutoSave = autoSave;
        }
        tree.AssertOracles();
    }
}
