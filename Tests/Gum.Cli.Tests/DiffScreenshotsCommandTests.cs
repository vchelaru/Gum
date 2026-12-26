using System.Runtime.InteropServices;
using System.Text.Json;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

// Windows-only, and the only Gum.Cli.Tests suite that renders through BOTH MonoGame and raylib in
// the same process (screenshot --backend raylib exercises only one). See ScreenshotCommandTests for
// why raylib itself is Windows-only in CI; MonoGame DesktopGL needs the same Mesa llvmpipe override
// there (already wired for this project, #4174).
public class DiffScreenshotsCommandTests : BaseTestClass
{
    [Fact]
    public void DiffScreenshots_IdenticallyRenderingProject_ReturnsExitCode0()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return;
        }

        string projectPath = CreateProjectWithScreen();
        string outputDirectory = Path.Combine(TempDirectory, "renders");

        CliTestHelper result = CliTestHelper.Run(
            "diff-screenshots", projectPath, "--output", outputDirectory);

        result.ExitCode.ShouldBe(0, $"stdout: {result.StandardOutput}\nstderr: {result.StandardError}");
        result.StandardOutput.ShouldContain("MATCH  Screen");
        result.StandardOutput.ShouldContain("All 1 element(s) matched.");
        string reportPath = Path.Combine(outputDirectory, "report.html");
        result.StandardOutput.ShouldContain(reportPath);
        File.Exists(reportPath).ShouldBeTrue();
    }

    // Without elements nothing is rendered, so this runs on every system.
    [Theory]
    [InlineData(2, 1)]
    [InlineData(0, 0, "--tolerance", "0", "--proximity", "0")]
    public void DiffScreenshots_StatesHowItCompared(int tolerance, int proximity, params string[] options)
    {
        string projectPath = Path.Combine(TempDirectory, "Project.gumx");
        new ProjectCreator().Create(projectPath).Save(projectPath, saveElements: true);
        string outputDirectory = Path.Combine(TempDirectory, "renders");
        Directory.CreateDirectory(outputDirectory);
        string[] arguments = ["diff-screenshots", projectPath, "--output", outputDirectory, .. options];

        CliTestHelper text = CliTestHelper.Run(arguments);
        CliTestHelper json = CliTestHelper.Run([.. arguments, "--json"]);

        string expected = $"Tolerance: {tolerance} per color channel, proximity: {proximity} px";
        text.ExitCode.ShouldBe(0, text.StandardError);
        text.StandardOutput.ShouldContain(expected);
        File.ReadAllText(Path.Combine(outputDirectory, "report.html")).ShouldContain(expected);
        using JsonDocument document = JsonDocument.Parse(json.StandardOutput);
        document.RootElement.GetProperty("tolerance").GetInt32().ShouldBe(tolerance);
        document.RootElement.GetProperty("proximity").GetInt32().ShouldBe(proximity);
    }

    [Fact]
    public void DiffScreenshots_ProjectFileDoesNotExist_ReturnsExitCode2()
    {
        CliTestHelper result = CliTestHelper.Run(
            "diff-screenshots", Path.Combine(TempDirectory, "DoesNotExist.gumx"));

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("not found");
    }

    private string CreateProjectWithScreen()
    {
        string projectPath = Path.Combine(TempDirectory, "Project.gumx");

        ProjectCreator creator = new ProjectCreator();
        GumProjectSave project = creator.Create(projectPath);

        ScreenSave screen = new ScreenSave { Name = "Screen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);

        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference
        {
            Name = "Screen",
            ElementType = ElementType.Screen,
        });

        project.Save(projectPath, saveElements: true);

        return projectPath;
    }
}
