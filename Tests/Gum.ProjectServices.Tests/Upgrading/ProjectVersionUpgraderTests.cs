using System.Text.Json;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices.Editing;
using Gum.ProjectServices.Upgrading;
using Gum.StateAnimation.SaveClasses;
using Moq;
using Shouldly;

namespace Gum.ProjectServices.Tests.Upgrading;

/// <summary>The files an upgrade writes, and what it does when it can't (#9460).</summary>
public class ProjectVersionUpgraderTests : BaseTestClass
{
    private readonly UpgradeTestProject _test = new UpgradeTestProject();

    public static IEnumerable<object[]> OlderVersions =>
        Enumerable.Range(1, GumProjectSave.NativeVersion - 1).Select(version => new object[] { version });

    public override void Dispose()
    {
        _test.Dispose();
        base.Dispose();
    }

    private static Dictionary<string, object?> ReadValues(GumProjectSave project) => project.AllElements
        .SelectMany(element => element.AllStates.SelectMany(state => state.Variables.Where(variable => variable.SetsValue)
            .Select(variable => (Key: $"{element.Name}/{state.Name}/{variable.Name}", variable.Value))))
        .ToDictionary(pair => pair.Key, pair => pair.Value);

    private static VariableSave? GetCircleVariable(GumProjectSave project, string name) =>
        project.StandardElements.Single(element => element.Name == "Circle").DefaultState!.Variables.FirstOrDefault(variable => variable.Name == name);

    [Theory]
    [MemberData(nameof(OlderVersions))]
    public void Upgrade_FromEachOlderVersion_KeepsEveryValueTheProjectHad(int version)
    {
        _test.AddInstance("Title", "Text", "Text", "Hello");
        _test.SaveAtVersion(version);
        Dictionary<string, object?> before = ReadValues(GumProjectSave.Load(_test.FilePath, out _)!);

        UpgradeTestProject.CreateUpgrader().Upgrade(_test.FilePath, GumProjectSave.NativeVersion).ShouldBeNull();

        GumProjectSave upgraded = GumProjectSave.Load(_test.FilePath, out _)!;
        upgraded.Version.ShouldBe(GumProjectSave.NativeVersion);
        Dictionary<string, object?> after = ReadValues(upgraded);
        foreach ((string name, object? value) in before)
        {
            after.ContainsKey(name).ShouldBeTrue(name);
            after[name].ShouldBe(value, name);
        }
    }

    [Fact]
    public void Upgrade_WritesTheSameFilesAsSettingTheVersionProperty()
    {
        _test.AddInstance("Title", "Text", "Text", "Hello");
        _test.SaveAtVersion(2);
        // A file that only a save of the whole project changes.
        string screen = Path.Combine(_test.Folder, "Screens", "MainScreen.gusx");
        File.AppendAllText(screen, "\n");
        Dictionary<string, string> original = _test.ReadFiles();
        UpgradeTestProject.CreateUpgrader().Upgrade(_test.FilePath, GumProjectSave.NativeVersion).ShouldBeNull();
        Dictionary<string, string> upgraded = _test.ReadFiles();
        foreach ((string file, string content) in original)
        {
            File.WriteAllText(Path.Combine(_test.Folder, file), content);
        }

        GumProjectSave project = new ProjectLoader().Load(_test.FilePath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        ProjectSaver saver = new ProjectSaver(new StateVariableSorter());
        ProjectContents loaded = saver.GetContents(project, _test.FilePath);
        using JsonDocument value = JsonDocument.Parse(GumProjectSave.NativeVersion.ToString());
        ProjectPropertySetter.Set(project, "Version", value.RootElement);
        saver.SaveChanges(project, _test.FilePath, loaded);

        _test.ReadFiles().ShouldBe(upgraded);
    }

    [Fact]
    public void Upgrade_TheSaveFails_ReturnsTheReason_AndPutsEveryFileBack()
    {
        _test.SaveAtVersion(2);
        Dictionary<string, string> before = _test.ReadFiles();
        // A folder where the save writes a file fails on every OS.
        Mock<IStateVariableSorter> sorter = new Mock<IStateVariableSorter>();
        string blocked = Path.Combine(_test.Folder, "Standards", "Text.gutx");
        sorter.Setup(item => item.SortStateVariables(It.IsAny<ElementSave>())).Callback(() =>
        {
            File.Delete(blocked);
            Directory.CreateDirectory(blocked);
        });

        string? error = UpgradeTestProject.CreateUpgrader(new ProjectSaver(sorter.Object)).Upgrade(_test.FilePath, GumProjectSave.NativeVersion);

        error.ShouldNotBeNullOrEmpty();
        Directory.Delete(blocked);
        before.Remove(Path.Combine("Standards", "Text.gutx"));
        _test.ReadFiles().ShouldBe(before);
    }

    [Fact]
    public void Upgrade_AProjectThatLoadsWithErrors_IsRefused()
    {
        _test.SaveAtVersion(2);
        _test.WriteFile("Screens/MainScreen.gusx", "not xml");
        Mock<IProjectSaver> saver = new Mock<IProjectSaver>();

        string? error = UpgradeTestProject.CreateUpgrader(saver.Object).Upgrade(_test.FilePath, GumProjectSave.NativeVersion);

        error.ShouldNotBeNullOrEmpty();
        saver.Verify(item => item.Save(It.IsAny<GumProjectSave>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void Upgrade_AProjectAlreadyAtTheVersion_IsRefused()
    {
        _test.SaveAtVersion(GumProjectSave.NativeVersion);

        UpgradeTestProject.CreateUpgrader().Upgrade(_test.FilePath, GumProjectSave.NativeVersion)
            .ShouldBe($"The project is already at version {GumProjectSave.NativeVersion}.");
    }

    [Theory]
    [InlineData("Game.gumx", ".ganx")]
    [InlineData("Game.gumj", ".ganj")]
    [InlineData("Game.gumj", ".ganx")]
    public void Upgrade_ListsTheAnimationFileBesideAnElement_InEitherFormat(string projectFile, string extension)
    {
        using UpgradeTestProject test = new UpgradeTestProject(projectFile);
        test.SaveAtVersion(10);
        new ElementAnimationsSave().Save(test.WriteFile("Screens/MainScreenAnimations" + extension, ""));

        UpgradeTestProject.CreateUpgrader().Upgrade(test.FilePath, GumProjectSave.NativeVersion).ShouldBeNull();

        GumProjectSave.Load(test.FilePath, out _)!.Screens.Single().AnimationFiles
            .ShouldHaveSingleItem().Replace('\\', '/').ShouldBe("Screens/MainScreenAnimations" + extension);
    }

    [Fact]
    public void UpdateReference_AFileInTheProjectsFormat_ReplacesTheOneListedInTheOtherFormat()
    {
        using UpgradeTestProject test = new UpgradeTestProject("Game.gumj");
        test.Project.Version = GumProjectSave.NativeVersion;
        test.Screen.AnimationFiles.Add("Screens/MainScreenAnimations.ganx");

        ElementAnimationFiles.UpdateReference(test.Screen, test.Project, hasAnimations: true).ShouldBeTrue();

        test.Screen.AnimationFiles.ShouldBe(new[] { "Screens/MainScreenAnimations.ganj" });
    }

    [Fact]
    public void Load_AProjectBelowVersion3_AddsNoStrokeVariables()
    {
        _test.SaveAtVersion(2);

        GetCircleVariable(new ProjectLoader().Load(_test.FilePath).Project!, "StrokeWidth").ShouldBeNull();
    }

    [Fact]
    public void Load_AProjectRaisedByHand_KeepsTheTwoPixelOutlineItAlreadyShows()
    {
        _test.SaveAtVersion(2);
        string text = File.ReadAllText(_test.FilePath);
        text.ShouldContain("<Version>2</Version>");
        File.WriteAllText(_test.FilePath, text.Replace("<Version>2</Version>", "<Version>3</Version>"));

        GetCircleVariable(new ProjectLoader().Load(_test.FilePath).Project!, "StrokeWidth")!.Value.ShouldBe(2f);
    }

    [Fact]
    public void Upgrade_AnOutlineTheAuthorSetAtVersion3_IsKept()
    {
        _test.SaveAtVersion(3);
        GetCircleVariable(_test.Project, "StrokeWidth")!.Value = 7f;
        _test.Project.Save(_test.FilePath, saveElements: true);

        UpgradeTestProject.CreateUpgrader().Upgrade(_test.FilePath, GumProjectSave.NativeVersion).ShouldBeNull();

        GetCircleVariable(GumProjectSave.Load(_test.FilePath, out _)!, "StrokeWidth")!.Value.ShouldBe(7f);
    }

    [Fact]
    public void Upgrade_FromVersion2_WritesTheOnePixelOutlineInTheStandardsColor()
    {
        _test.SaveAtVersion(2);
        _test.Project.StandardElements.Single(element => element.Name == "Circle").DefaultState!.Variables
            .Add(new VariableSave { Name = "Green", Type = "int", Value = 40, SetsValue = true });
        _test.Project.Save(_test.FilePath, saveElements: true);

        UpgradeTestProject.CreateUpgrader().Upgrade(_test.FilePath, GumProjectSave.NativeVersion).ShouldBeNull();

        GumProjectSave upgraded = GumProjectSave.Load(_test.FilePath, out _)!;
        GetCircleVariable(upgraded, "StrokeWidth")!.Value.ShouldBe(1f);
        GetCircleVariable(upgraded, "StrokeGreen")!.Value.ShouldBe(40);
    }
}
