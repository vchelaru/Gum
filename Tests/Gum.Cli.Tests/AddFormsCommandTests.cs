using System.Linq;
using Gum.DataTypes;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

public class AddFormsCommandTests : BaseTestClass
{
    [Fact]
    public void AddForms_OnEmptyProject_ShouldAddFormsControlsAndFontFiles()
    {
        string filePath = Path.Combine(TempDirectory, "MyProject.gumx");
        CliTestHelper.Run("new", filePath, "--template", "empty");

        CliTestHelper result = CliTestHelper.Run("add-forms", filePath);

        result.ExitCode.ShouldBe(0);
        File.Exists(Path.Combine(TempDirectory, "Components", "Controls", "ButtonStandard.gucx")).ShouldBeTrue();
        File.Exists(Path.Combine(TempDirectory, "Behaviors", "ButtonBehavior.behx")).ShouldBeTrue();
        File.Exists(Path.Combine(TempDirectory, "Fonts", "LiberationSans-Regular.ttf")).ShouldBeTrue();
        File.Exists(Path.Combine(TempDirectory, "UISpriteSheet.png")).ShouldBeTrue();
    }

    [Fact]
    public void AddForms_OnEmptyProject_ShouldReferenceTheAddedComponentsStandardsAndBehaviors()
    {
        string filePath = Path.Combine(TempDirectory, "MyProject.gumx");
        CliTestHelper.Run("new", filePath, "--template", "empty");

        CliTestHelper result = CliTestHelper.Run("add-forms", filePath);

        result.ExitCode.ShouldBe(0);
        ProjectLoadResult loadResult = new ProjectLoader().Load(filePath);
        loadResult.Success.ShouldBeTrue();
        loadResult.LoadErrors.ShouldBeEmpty();

        GumProjectSave project = loadResult.Project!;
        project.ComponentReferences.ShouldContain(r => r.Name == "Controls/ButtonStandard");
        project.BehaviorReferences.ShouldContain(r => r.Name == "ButtonBehavior");
        project.Behaviors.First(b => b.Name == "ButtonBehavior").IsSourceFileMissing.ShouldBeFalse();
    }

    [Fact]
    public void AddForms_WhenAComponentAlreadyExists_ShouldSkipItWithoutOverwriting()
    {
        string filePath = Path.Combine(TempDirectory, "MyProject.gumx");
        CliTestHelper.Run("new", filePath, "--template", "forms");

        string buttonPath = Path.Combine(TempDirectory, "Components", "Controls", "ButtonStandard.gucx");
        File.SetLastWriteTimeUtc(buttonPath, DateTime.UtcNow.AddDays(-1));
        DateTime originalWriteTime = File.GetLastWriteTimeUtc(buttonPath);

        CliTestHelper result = CliTestHelper.Run("add-forms", filePath);

        result.ExitCode.ShouldBe(0);
        File.GetLastWriteTimeUtc(buttonPath).ShouldBe(originalWriteTime);
    }

    [Fact]
    public void AddForms_OnJsonProject_ShouldAddJsonElementFiles()
    {
        string filePath = Path.Combine(TempDirectory, "MyProject.gumj");
        CliTestHelper.Run("new", filePath, "--template", "empty");

        CliTestHelper result = CliTestHelper.Run("add-forms", filePath);

        result.ExitCode.ShouldBe(0);
        File.Exists(Path.Combine(TempDirectory, "Components", "Controls", "ButtonStandard.gucj")).ShouldBeTrue();
        File.Exists(Path.Combine(TempDirectory, "Components", "Controls", "ButtonStandard.gucx")).ShouldBeFalse();
        File.Exists(Path.Combine(TempDirectory, "Behaviors", "ButtonBehavior.behj")).ShouldBeTrue();

        ProjectLoadResult loadResult = new ProjectLoader().Load(filePath);
        loadResult.Success.ShouldBeTrue();
        loadResult.LoadErrors.ShouldBeEmpty();
    }

    [Fact]
    public void AddForms_WithBehaviorsOnly_ShouldAddNoComponents()
    {
        string filePath = Path.Combine(TempDirectory, "MyProject.gumx");
        CliTestHelper.Run("new", filePath, "--template", "empty");

        CliTestHelper result = CliTestHelper.Run("add-forms", filePath, "--behaviors-only");

        result.ExitCode.ShouldBe(0);
        File.Exists(Path.Combine(TempDirectory, "Behaviors", "ButtonBehavior.behx")).ShouldBeTrue();
        File.Exists(Path.Combine(TempDirectory, "Components", "Controls", "ButtonStandard.gucx")).ShouldBeFalse();
        File.Exists(Path.Combine(TempDirectory, "UISpriteSheet.png")).ShouldBeFalse();
    }

    [Fact]
    public void AddForms_WithOverwriteBehaviors_ShouldReplaceAnOlderBehaviorAndReportIt()
    {
        string filePath = Path.Combine(TempDirectory, "MyProject.gumx");
        CliTestHelper.Run("new", filePath, "--template", "forms");
        string togglePath = Path.Combine(TempDirectory, "Behaviors", "ToggleBehavior.behx");
        File.WriteAllText(togglePath,
            File.ReadAllText(togglePath).Replace("Controls/ToggleButton", "Controls/TreeViewToggle"));

        CliTestHelper result = CliTestHelper.Run("add-forms", filePath, "--behaviors-only", "--overwrite-behaviors");

        result.ExitCode.ShouldBe(0);
        result.StandardOutput.ShouldContain("Replaced 1 behavior(s)");
        File.ReadAllText(togglePath).ShouldContain("Controls/ToggleButton");
    }

    [Fact]
    public void AddForms_WithOverwriteBehaviorsOnThemeProject_ShouldReplaceNothingOnRepeatRun()
    {
        string filePath = Path.Combine(TempDirectory, "MyProject.gumx");
        CliTestHelper.Run("new", filePath, "--theme", "Meadow");
        CliTestHelper.Run("add-forms", filePath, "--behaviors-only", "--overwrite-behaviors").ExitCode.ShouldBe(0);
        string projectBefore = File.ReadAllText(filePath);

        CliTestHelper result = CliTestHelper.Run("add-forms", filePath, "--behaviors-only", "--overwrite-behaviors");

        result.ExitCode.ShouldBe(0);
        result.StandardOutput.ShouldContain("Replaced 0 behavior(s)");
        File.ReadAllText(filePath).ShouldBe(projectBefore);
    }

    [Fact]
    public void AddForms_WithOverwriteBehaviors_ShouldSkipLinkedBehaviorsAndListThem()
    {
        string projectDirectory = Path.Combine(TempDirectory, "Project");
        string filePath = Path.Combine(projectDirectory, "MyProject.gumx");
        CliTestHelper.Run("new", filePath, "--template", "forms");
        string sharedPath = Path.Combine(TempDirectory, "Shared", "ToggleBehavior.behx");
        Directory.CreateDirectory(Path.GetDirectoryName(sharedPath)!);
        File.WriteAllText(sharedPath,
            File.ReadAllText(Path.Combine(projectDirectory, "Behaviors", "ToggleBehavior.behx"))
                .Replace("Controls/ToggleButton", "Controls/TreeViewToggle"));
        string sharedBefore = File.ReadAllText(sharedPath);
        GumProjectSave project = new ProjectLoader().Load(filePath).Project!;
        project.BehaviorReferences.First(r => r.Name == "ToggleBehavior").SourcePath = "../Shared/ToggleBehavior.behx";
        project.BehaviorReferences.First(r => r.Name == "SliderBehavior").SourcePath = "../Nope/SliderBehavior.behx";
        project.Save(filePath, saveElements: false);

        CliTestHelper result = CliTestHelper.Run("add-forms", filePath, "--behaviors-only", "--overwrite-behaviors");

        result.ExitCode.ShouldBe(0);
        result.StandardOutput.ShouldContain("Skipped 2 linked behavior(s)");
        result.StandardOutput.ShouldContain("  SliderBehavior");
        result.StandardOutput.ShouldContain("  ToggleBehavior");
        File.ReadAllText(sharedPath).ShouldBe(sharedBefore);
        Directory.Exists(Path.Combine(TempDirectory, "Nope")).ShouldBeFalse();
    }

    [Fact]
    public void AddForms_WhenProjectDoesNotExist_ShouldReturnExitCode2()
    {
        string filePath = Path.Combine(TempDirectory, "DoesNotExist.gumx");

        CliTestHelper result = CliTestHelper.Run("add-forms", filePath);

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("not found");
    }
}
