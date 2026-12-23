using System.Linq;
using System.Text.Json.Nodes;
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
            string.Join("\n", File.ReadAllText(togglePath).Split('\n')
                .Where(line => !line.Contains("<ToolOnlyVariableReference>"))));

        CliTestHelper result = CliTestHelper.Run("add-forms", filePath, "--behaviors-only", "--overwrite-behaviors");

        result.ExitCode.ShouldBe(0);
        result.StandardOutput.ShouldContain("Replaced 1 behavior(s)");
        File.ReadAllText(togglePath).ShouldContain("<ToolOnlyVariableReference>");
    }

    [Fact]
    public void AddForms_WithOverwriteBehaviorsOnJsonProject_ShouldAddNewBehaviorStatesToImplementingComponent()
    {
        string filePath = Path.Combine(TempDirectory, "MyProject.gumj");
        CliTestHelper.Run("new", filePath, "--template", "forms");
        string togglePath = Path.Combine(TempDirectory, "Behaviors", "ToggleBehavior.behj");
        Gum.DataTypes.Behaviors.BehaviorSave oldToggle = new ProjectLoader().Load(filePath).Project!
            .Behaviors.First(b => b.Name == "ToggleBehavior");
        oldToggle.Categories.Single().States.RemoveAll(s => s.Name.Contains("Focused"));
        oldToggle.Save(togglePath, true);
        string opsPath = Path.Combine(TempDirectory, "verify-9441-ops.json");
        File.WriteAllText(opsPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "MyToggle" },
              { "op": "addBehavior", "element": "MyToggle", "behavior": "ToggleBehavior" } ] }
            """);
        CliTestHelper.Run("edit", filePath, opsPath).ExitCode.ShouldBe(0);

        CliTestHelper result = CliTestHelper.Run("add-forms", filePath, "--behaviors-only", "--overwrite-behaviors");

        result.ExitCode.ShouldBe(0);
        result.StandardOutput.ShouldContain("MyToggle");
        ComponentSave myToggle = new ProjectLoader().Load(filePath).Project!.Components.First(c => c.Name == "MyToggle");
        myToggle.Categories.Single(c => c.Name == "ToggleCategory").States.Select(s => s.Name)
            .ShouldContain("HighlightedFocusedOff");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AddForms_WithOverwriteBehaviorsOnJsonProject_ShouldReplaceAnOlderBehaviorAndKeepTheRest(bool raisedFromVersion6)
    {
        string filePath = Path.Combine(TempDirectory, "MyProject.gumj");
        CliTestHelper.Run("new", filePath, "--template", "forms").ExitCode.ShouldBe(0);
        if (raisedFromVersion6)
        {
            ProjectFiles.LowerToVersion6(filePath);
            string opsPath = Path.Combine(TempDirectory, "ops.json");
            File.WriteAllText(opsPath, "{ \"version\": 1, \"operations\": [ { \"op\": \"setProjectProperty\", \"name\": \"Version\", \"value\": "
                + GumProjectSave.NativeVersion + " } ] }");
            CliTestHelper.Run("edit", filePath, opsPath).ExitCode.ShouldBe(0);
        }
        string sliderPath = Path.Combine(TempDirectory, "Behaviors", "SliderBehavior.behj");
        string togglePath = Path.Combine(TempDirectory, "Behaviors", "ToggleBehavior.behj");
        byte[] releasedSlider = File.ReadAllBytes(sliderPath);
        ProjectFiles.ChangeJson(sliderPath, behavior => behavior["ToolOnlyVariableReferences"] = new JsonArray());
        ProjectFiles.ChangeJson(togglePath, behavior => behavior["DefaultImplementation"] = "Controls/TreeViewToggle");
        Dictionary<string, byte[]> before = ProjectFiles.Read(TempDirectory);

        CliTestHelper result = CliTestHelper.Run("add-forms", filePath, "--behaviors-only", "--overwrite-behaviors");

        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardOutput.ShouldContain("Replaced 1 behavior(s)");
        result.StandardOutput.ShouldContain("  SliderBehavior");
        File.ReadAllText(sliderPath).ShouldContain("ThumbInstance.X = ");
        File.ReadAllBytes(sliderPath).ShouldBe(releasedSlider);
        // Nothing else changed or was added: not the edited ToggleBehavior, the project file or a .behx.
        ProjectFiles.ChangedSince(TempDirectory, before).ShouldBe(new[] { "Behaviors/SliderBehavior.behj" });
        new ProjectLoader().Load(filePath).LoadErrors.ShouldBeEmpty();
    }

    [Fact]
    public void AddForms_WithOverwriteBehaviorsOnFreshThemeProject_ShouldReplaceNothing()
    {
        string filePath = Path.Combine(TempDirectory, "MyProject.gumx");
        CliTestHelper.Run("new", filePath, "--theme", "Meadow");
        string[] behaviorFiles = Directory.GetFiles(Path.Combine(TempDirectory, "Behaviors"));
        behaviorFiles.ShouldNotBeEmpty();
        string[] behaviorsBefore = behaviorFiles.Select(File.ReadAllText).ToArray();

        CliTestHelper result = CliTestHelper.Run("add-forms", filePath, "--behaviors-only", "--overwrite-behaviors");

        result.ExitCode.ShouldBe(0);
        result.StandardOutput.ShouldContain("Replaced 0 behavior(s)");
        behaviorFiles.Select(File.ReadAllText).ToArray().ShouldBe(behaviorsBefore);
    }

    [Fact]
    public void AddForms_WithOverwriteBehaviorsOnThemeProject_ShouldReplaceAnEditedBehaviorAndKeepItsDefaultImplementation()
    {
        string filePath = Path.Combine(TempDirectory, "MyProject.gumx");
        CliTestHelper.Run("new", filePath, "--theme", "Meadow");
        string togglePath = Path.Combine(TempDirectory, "Behaviors", "ToggleBehavior.behx");
        int version = new ProjectLoader().Load(filePath).Project!.Version;
        string defaultImplementation = Gum.DataTypes.Behaviors.BehaviorReference
            .DeserializeBehavior(togglePath, version).DefaultImplementation;
        defaultImplementation.ShouldStartWith("Meadow/");
        string content = File.ReadAllText(togglePath);
        content.ShouldContain("<ToolOnlyVariableReference>");
        File.WriteAllText(togglePath, string.Join("\n",
            content.Split('\n').Where(line => !line.Contains("<ToolOnlyVariableReference>"))));

        CliTestHelper result = CliTestHelper.Run("add-forms", filePath, "--behaviors-only", "--overwrite-behaviors");

        result.ExitCode.ShouldBe(0);
        result.StandardOutput.ShouldContain("Replaced 1 behavior(s)");
        File.ReadAllText(togglePath).ShouldContain("<ToolOnlyVariableReference>");
        Gum.DataTypes.Behaviors.BehaviorReference.DeserializeBehavior(togglePath, version).DefaultImplementation
            .ShouldBe(defaultImplementation);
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
