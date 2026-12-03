using System.Linq;
using Gum.DataTypes;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.ProjectServices.Tests;

public class AddFormsToProjectServiceTests : IDisposable
{
    private readonly AddFormsToProjectService _sut;
    private readonly string _tempDirectory;

    public AddFormsToProjectServiceTests()
    {
        _sut = new AddFormsToProjectService();
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumAddFormsToProjectServiceTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    [Fact]
    public void AddFormsTo_OnEmptyProject_ShouldSucceedAndAddComponentsStandardsAndBehaviors()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");
        new ProjectCreator().Create(filePath);

        AddFormsResult result = _sut.AddFormsTo(filePath);

        result.Success.ShouldBeTrue();
        result.AddedComponents.ShouldContain("Controls/ButtonStandard");
        result.AddedBehaviors.ShouldContain("ButtonBehavior");

        ProjectLoadResult loadResult = new ProjectLoader().Load(filePath);
        loadResult.Success.ShouldBeTrue();
        loadResult.LoadErrors.ShouldBeEmpty();
        loadResult.Project!.Behaviors.First(b => b.Name == "ButtonBehavior").IsSourceFileMissing.ShouldBeFalse();
    }

    [Fact]
    public void AddFormsTo_OnEmptyProject_ShouldLeaveEveryFontItsContentUsesInFontCache()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");
        new ProjectCreator().Create(filePath);

        AddFormsResult result = _sut.AddFormsTo(filePath);

        result.Success.ShouldBeTrue();
        MissingCachedFonts.Find(filePath).ShouldBeEmpty();
    }

    [Fact]
    public void AddFormsTo_OnEmptyProject_ShouldAddProgressBarComponentAndBehavior()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");
        new ProjectCreator().Create(filePath);

        AddFormsResult result = _sut.AddFormsTo(filePath);

        result.Success.ShouldBeTrue();
        result.AddedComponents.ShouldContain("Controls/ProgressBar");
        result.AddedBehaviors.ShouldContain("ProgressBarBehavior");
    }

    [Fact]
    public void AddFormsTo_OnEmptyProject_ShouldAddNoScreens()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");
        new ProjectCreator().Create(filePath);

        AddFormsResult result = _sut.AddFormsTo(filePath);

        result.Success.ShouldBeTrue();
        ProjectLoadResult loadResult = new ProjectLoader().Load(filePath);
        loadResult.Project!.Screens.ShouldBeEmpty();
        loadResult.Project.ScreenReferences.ShouldBeEmpty();
        Directory.GetFiles(Path.Combine(_tempDirectory, "Screens"), "*", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Fact]
    public void AddFormsTo_WhenComponentAlreadyPresent_ShouldSkipItWithoutDuplicating()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");
        new FormsTemplateCreator().Create(filePath);

        AddFormsResult result = _sut.AddFormsTo(filePath);

        result.Success.ShouldBeTrue();
        result.AddedComponents.ShouldNotContain("Controls/ButtonStandard");

        ProjectLoadResult loadResult = new ProjectLoader().Load(filePath);
        loadResult.Project!.ComponentReferences.Count(r => r.Name == "Controls/ButtonStandard").ShouldBe(1);
    }

    [Fact]
    public void AddFormsTo_WhenProjectFileMissing_ShouldFailWithoutThrowing()
    {
        string filePath = Path.Combine(_tempDirectory, "DoesNotExist.gumx");

        AddFormsResult result = _sut.AddFormsTo(filePath);

        result.Success.ShouldBeFalse();
        result.ErrorMessage.ShouldNotBeNull();
        result.ErrorMessage!.ShouldContain("not found");
    }

    [Fact]
    public void AddFormsTo_WhenProjectIsOlderThanTemplate_ShouldRejectAndLeaveProjectUntouched()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");
        new ProjectCreator().Create(filePath);
        ProjectLoadResult created = new ProjectLoader().Load(filePath);
        created.Project!.Version = (int)GumProjectSave.GumxVersions.AttributeVersion;
        created.Project.Save(filePath, saveElements: false);
        string before = File.ReadAllText(filePath);

        AddFormsResult result = _sut.AddFormsTo(filePath);

        result.Success.ShouldBeFalse();
        result.ErrorMessage.ShouldNotBeNull();
        result.ErrorMessage!.ShouldContain("docs.flatredball.com/gum/gum-tool/upgrading/upgrading-file-gumx-version");
        result.AddedComponents.ShouldBeEmpty();
        File.ReadAllText(filePath).ShouldBe(before);
        Directory.GetFiles(_tempDirectory, "*", SearchOption.AllDirectories)
            .Where(f => f.Contains("Components") || f.Contains("Behaviors") || f.EndsWith("UISpriteSheet.png"))
            .ShouldBeEmpty();
    }

    [Fact]
    public void AddFormsTo_WithBehaviorsOnly_ShouldAddBehaviorsButNoComponentsStandardsOrFiles()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");
        new ProjectCreator().Create(filePath);

        AddFormsResult result = _sut.AddFormsTo(filePath, new AddFormsOptions { BehaviorsOnly = true });

        result.Success.ShouldBeTrue();
        result.AddedBehaviors.ShouldContain("ButtonBehavior");
        result.AddedComponents.ShouldBeEmpty();
        result.AddedStandards.ShouldBeEmpty();
        File.Exists(Path.Combine(_tempDirectory, "UISpriteSheet.png")).ShouldBeFalse();

        ProjectLoadResult loadResult = new ProjectLoader().Load(filePath);
        loadResult.Project!.ComponentReferences.ShouldNotContain(r => r.Name == "Controls/ButtonStandard");
        loadResult.Project.Behaviors.First(b => b.Name == "ButtonBehavior").IsSourceFileMissing.ShouldBeFalse();
    }

    [Fact]
    public void AddFormsTo_WhenBehaviorAlreadyPresent_ShouldKeepItsContent()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");
        new FormsTemplateCreator().Create(filePath);
        string togglePath = Path.Combine(_tempDirectory, "Behaviors", "ToggleBehavior.behx");
        MakeToggleBehaviorOld(togglePath);

        AddFormsResult result = _sut.AddFormsTo(filePath, new AddFormsOptions { BehaviorsOnly = true });

        result.Success.ShouldBeTrue();
        result.AddedBehaviors.ShouldBeEmpty();
        result.ReplacedBehaviors.ShouldBeEmpty();
        File.ReadAllText(togglePath).ShouldNotContain("<ToolOnlyVariableReference>");
    }

    [Fact]
    public void AddFormsTo_WithOverwriteBehaviors_ShouldReplaceTemplateBehaviorsAndKeepProjectOnlyOnes()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");
        new FormsTemplateCreator().Create(filePath);
        string togglePath = Path.Combine(_tempDirectory, "Behaviors", "ToggleBehavior.behx");
        MakeToggleBehaviorOld(togglePath);

        ProjectLoadResult before = new ProjectLoader().Load(filePath);
        before.Project!.BehaviorReferences.Add(new Gum.DataTypes.Behaviors.BehaviorReference { Name = "MyBehavior" });
        before.Project.Save(filePath, saveElements: false);
        string customPath = Path.Combine(_tempDirectory, "Behaviors", "MyBehavior.behx");
        new Gum.DataTypes.Behaviors.BehaviorSave { Name = "MyBehavior", DefaultImplementation = "Mine" }
            .Save(customPath, true);
        string customBefore = File.ReadAllText(customPath);

        AddFormsResult result = _sut.AddFormsTo(filePath,
            new AddFormsOptions { BehaviorsOnly = true, OverwriteBehaviors = true });

        result.Success.ShouldBeTrue();
        result.ReplacedBehaviors.ShouldContain("ToggleBehavior");
        result.ReplacedBehaviors.ShouldNotContain("MyBehavior");
        result.ReplacedBehaviors.ShouldNotContain("ButtonBehavior");
        File.ReadAllText(customPath).ShouldBe(customBefore);

        ProjectLoadResult after = new ProjectLoader().Load(filePath);
        after.Success.ShouldBeTrue();
        after.Project!.Behaviors.First(b => b.Name == "ToggleBehavior").DefaultImplementation
            .ShouldBe("Controls/ToggleButton");
        File.ReadAllText(togglePath).ShouldContain("<ToolOnlyVariableReference>");
        after.Project.BehaviorReferences.Count(r => r.Name == "ToggleBehavior").ShouldBe(1);
        after.Project.BehaviorReferences.ShouldContain(r => r.Name == "MyBehavior");
    }

    private static void MakeToggleBehaviorOld(string togglePath)
    {
        string content = File.ReadAllText(togglePath);
        content.ShouldContain("<ToolOnlyVariableReference>");
        File.WriteAllText(togglePath, string.Join("\n",
            content.Split('\n').Where(line => !line.Contains("<ToolOnlyVariableReference>"))));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
