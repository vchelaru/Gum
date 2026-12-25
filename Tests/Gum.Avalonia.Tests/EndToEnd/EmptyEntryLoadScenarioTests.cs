using Avalonia.Headless.XUnit;
using Gum.Avalonia.Tests.Harness;
using Gum.Commands;
using Gum.DataTypes;
using Gum.Managers;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using ToolsUtilities;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// Opening a project with an empty entry Gum cannot use says which file it is in, and nothing the tool does afterwards
/// writes the files without that entry (#9876).
/// </summary>
[Trait("Category", "EndToEnd")]
public class EmptyEntryLoadScenarioTests
{
    private static IProjectManager ProjectManager => TestAppBuilder.Services.GetRequiredService<IProjectManager>();

    [AvaloniaTheory]
    [InlineData("<State><Name>Default</Name><Variable xsi:nil=\"true\" /></State>", "has a Variable without a name")]
    [InlineData("<Behaviors><ElementBehaviorReference xsi:nil=\"true\" /></Behaviors>", "\"Behaviors\" has an empty entry")]
    public void AComponentWithAnEmptyEntry_IsNamedInAMessage_TheRestOpens_AndNoFileChanges(string body, string expected)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Holder");
        tree.Project.AddComponent("Other");
        tree.SaveAll();
        File.WriteAllText(Path.Combine(tree.Project.ProjectFolder, "Components", "Holder.gucx"),
            $"<ComponentSave xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\"><Name>Holder</Name><BaseType>Container</BaseType>{body}</ComponentSave>");
        Dictionary<string, string> before = ReadProjectFiles(tree);

        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        tree.Project.OpenProject(tree.Project.ProjectFilePath);

        string message = tree.Dialogs.Messages.ShouldHaveSingleItem();
        message.ShouldContain("Components/Holder.gucx: ");
        message.ShouldContain(expected);
        tree.Project.Project.Components.Select(component => component.Name).ShouldBe(new[] { "Other" });
        AssertSavingIsRefused(tree, before);
    }

    [AvaloniaTheory]
    [InlineData("ScreenReference")]
    [InlineData("ComponentReference")]
    [InlineData("StandardElementReference")]
    public void AProjectFileWithAnEmptyReference_IsNamedInAMessage_AndNoFileChanges(string tag)
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddComponent("Other");
        tree.SaveAll();
        string projectFile = tree.Project.ProjectFilePath;
        File.WriteAllText(projectFile, File.ReadAllText(projectFile).Replace("</GumProjectSave>", $"<{tag} xsi:nil=\"true\" /></GumProjectSave>"));
        Dictionary<string, string> before = ReadProjectFiles(tree);
        tree.SelectedState.SelectedElement = null;

        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        TaskPump.Run(ProjectManager.LoadProjectAsync(new FilePath(projectFile)));

        tree.Dialogs.Messages.ShouldHaveSingleItem().ShouldContain($"Harness.gumx: a {tag} has no name.");
        ProjectManager.GumProjectSave.ShouldBeNull();
        AssertSavingIsRefused(tree, before);
    }

    private static void AssertSavingIsRefused(ProjectTreeHarness tree, Dictionary<string, string> before)
    {
        ProjectManager.HaveErrorsOccurredLoadingProject.ShouldBeTrue();
        tree.Dialogs.AnswerNextMessage(MessageDialogResult.Affirmative);
        TestAppBuilder.Services.GetRequiredService<IFileCommands>().ForceSaveProject(forceSaveContainedElements: true);
        ReadProjectFiles(tree).ShouldBe(before, ignoreOrder: true);
        tree.ThrowIfCrashed();

        ProjectManager.CreateNewProject();
        ProjectManager.HaveErrorsOccurredLoadingProject.ShouldBeFalse("a new project can be saved after one that did not load");
    }

    private static Dictionary<string, string> ReadProjectFiles(ProjectTreeHarness tree) =>
        Directory.EnumerateFiles(tree.Project.ProjectFolder, "*.gu?x", SearchOption.AllDirectories)
            .ToDictionary(file => file, File.ReadAllText);
}
