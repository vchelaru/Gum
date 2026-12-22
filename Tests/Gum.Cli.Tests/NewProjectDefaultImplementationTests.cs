using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>GUM0054 through gumcli: reported for a deleted default component, never for a project a template just made (#9469).</summary>
public class NewProjectDefaultImplementationTests : BaseTestClass
{
    public static IEnumerable<object[]> ThemeNames() => ThemeCodegenTests.ThemeNames();

    [Theory]
    [MemberData(nameof(ThemeNames))]
    public void New_WithATheme_NamesOnlyComponentsTheProjectHas(string theme)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--theme", theme).ExitCode.ShouldBe(0);

        ShouldHaveEveryDefaultComponent(projectPath);
    }

    [Fact]
    public void AddForms_NamesOnlyComponentsTheProjectHas()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        CliTestHelper.Run("add-forms", projectPath).ExitCode.ShouldBe(0);

        ShouldHaveEveryDefaultComponent(projectPath);
    }

    [Fact]
    public void Check_AfterTheDefaultComponentIsRemoved_ReportsGum0054()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject.gumx");
        CliTestHelper.Run("new", projectPath).ExitCode.ShouldBe(0);
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        BehaviorSave toggle = project.Behaviors.Single(item => item.Name == "ToggleBehavior");
        toggle.DefaultImplementation = "Controls/Gone";
        toggle.Save(Path.Combine(TempDirectory, "Behaviors", "ToggleBehavior.behx"));

        CliTestHelper check = CliTestHelper.Run("check", projectPath, "--json");

        check.StandardOutput.ShouldContain("GUM0054");
        check.StandardOutput.ShouldContain("Controls/Gone");
    }

    private static void ShouldHaveEveryDefaultComponent(string projectPath)
    {
        CliTestHelper check = CliTestHelper.Run("check", projectPath, "--json");
        check.ExitCode.ShouldBe(0, check.StandardOutput);
        check.StandardOutput.ShouldNotContain("GUM0054");

        // Behaviors no component has are quiet in the check, so they are read directly.
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        project.Behaviors.ShouldNotBeEmpty();
        project.Behaviors
            .Where(behavior => !string.IsNullOrEmpty(behavior.DefaultImplementation)
                && project.Components.All(component => component.Name != behavior.DefaultImplementation))
            .Select(behavior => $"{behavior.Name}: {behavior.DefaultImplementation}")
            .ShouldBeEmpty();
    }
}
