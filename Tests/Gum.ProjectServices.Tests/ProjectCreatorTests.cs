using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.ProjectServices.Tests;

public class ProjectCreatorTests : IDisposable
{
    private readonly ProjectCreator _sut;
    private readonly string _tempDirectory;

    public ProjectCreatorTests()
    {
        _sut = new ProjectCreator();
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumProjectCreatorTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    [Fact]
    public void Create_ShouldCreateGumxFile()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        GumProjectSave project = _sut.Create(filePath);

        File.Exists(filePath).ShouldBeTrue();
        project.ShouldNotBeNull();
    }

    [Fact]
    public void Create_ShouldCreateStandardSubfolders()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        _sut.Create(filePath);

        Directory.Exists(Path.Combine(_tempDirectory, "Screens")).ShouldBeTrue();
        Directory.Exists(Path.Combine(_tempDirectory, "Components")).ShouldBeTrue();
        Directory.Exists(Path.Combine(_tempDirectory, "Standards")).ShouldBeTrue();
        Directory.Exists(Path.Combine(_tempDirectory, "Behaviors")).ShouldBeTrue();
    }

    [Fact]
    public void Create_ShouldCreateFontCacheFolder()
    {
        // FontCache/ should exist as soon as the project is created, even before any font has
        // been generated - otherwise the file watcher errors trying to watch a folder that
        // doesn't exist yet on a freshly-created project (#4259).
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        _sut.Create(filePath);

        Directory.Exists(Path.Combine(_tempDirectory, "FontCache")).ShouldBeTrue();
    }

    [Fact]
    public void Create_ShouldProduceLoadableProject()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        _sut.Create(filePath);

        ProjectLoader loader = new ProjectLoader();
        ProjectLoadResult result = loader.Load(filePath);

        result.Success.ShouldBeTrue();
        result.Project.ShouldNotBeNull();
    }

    [Fact]
    public void Create_ShouldWriteStandardElementFiles()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        _sut.Create(filePath);

        string standardsDir = Path.Combine(_tempDirectory, "Standards");
        string[] expectedElements = { "Circle", "Component", "Container",
            "NineSlice", "Polygon", "Rectangle", "Sprite", "Text" };

        foreach (string name in expectedElements)
        {
            File.Exists(Path.Combine(standardsDir, $"{name}.gutx")).ShouldBeTrue($"{name}.gutx should exist");
        }
    }

    [Fact]
    public void Create_ShouldNotSeedColoredRectangle()
    {
        // The v3 Rectangle carries the full fill/stroke/gradient/dropshadow surface, making
        // ColoredRectangle redundant for new projects (#2965 phase 2). It stays loadable for
        // legacy projects, but is no longer seeded.
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        GumProjectSave project = _sut.Create(filePath);

        File.Exists(Path.Combine(_tempDirectory, "Standards", "ColoredRectangle.gutx")).ShouldBeFalse();
        project.StandardElementReferences.ShouldNotContain(r => r.Name == "ColoredRectangle");
    }

    [Fact]
    public void Create_ShouldWriteExampleSpriteFramePng()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        _sut.Create(filePath);

        File.Exists(Path.Combine(_tempDirectory, "ExampleSpriteFrame.png")).ShouldBeTrue();
    }

    [Fact]
    public void Create_ShouldWriteDefaultFontFiles()
    {
        // The Text standard's Font default points at this bundled file instead of a system font
        // name (e.g. "Arial"), which BlazorGL/WASM has no OS font store to resolve (#4674).
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        _sut.Create(filePath);

        string fontsDir = Path.Combine(_tempDirectory, "Fonts");
        File.Exists(Path.Combine(fontsDir, "LiberationSans-Regular.ttf")).ShouldBeTrue();
        File.Exists(Path.Combine(fontsDir, "LiberationSans-LICENSE.txt")).ShouldBeTrue();
    }

    [Fact]
    public void Create_TextStandardFontDefault_ShouldNotBeASystemFontName()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        _sut.Create(filePath);

        ProjectLoadResult result = new ProjectLoader().Load(filePath);
        result.Success.ShouldBeTrue();

        StandardElementSave textStandard = result.Project!.StandardElements.First(s => s.Name == "Text");
        VariableSave? font = textStandard.DefaultState.Variables.FirstOrDefault(v => v.Name == "Font");

        font.ShouldNotBeNull();
        font!.Value.ShouldBe("Fonts/LiberationSans-Regular.ttf");
    }

    [Fact]
    public void Create_ShouldIncludeStandardElementReferences()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        GumProjectSave project = _sut.Create(filePath);

        project.StandardElementReferences.Count.ShouldBe(8);
        project.StandardElementReferences.ShouldContain(r => r.Name == "Container");
        project.StandardElementReferences.ShouldContain(r => r.Name == "NineSlice");
        project.StandardElementReferences.ShouldContain(r => r.Name == "Sprite");
        project.StandardElementReferences.ShouldContain(r => r.Name == "Text");
    }

    [Fact]
    public void Create_ShouldDefaultFontGeneratorToKernSmith()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        GumProjectSave project = _sut.Create(filePath);

        project.FontGenerator.ShouldBe(FontGeneratorType.KernSmith);
    }

    [Fact]
    public void Create_ShouldDefaultVersionToNativeVersion()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        GumProjectSave project = _sut.Create(filePath);

        // New projects seed the latest standard-element variable surface (Fill/Dropshadow/
        // Gradient, LocalizeText, etc.), so they must be stamped at the matching version.
        // Otherwise the variable-grid version gate hides those variables on a brand-new project.
        project.Version.ShouldBe(GumProjectSave.NativeVersion);
    }

    [Fact]
    public void Create_ShouldStampVersionEleven()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        GumProjectSave project = _sut.Create(filePath);

        project.Version.ShouldBe(11);
        File.ReadAllText(filePath).ShouldContain("<Version>11</Version>");
    }

    [Fact]
    public void Create_ShouldPersistNativeVersionToDisk()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        _sut.Create(filePath);

        string gumxContent = File.ReadAllText(filePath);
        gumxContent.ShouldContain($"<Version>{GumProjectSave.NativeVersion}</Version>");
    }

    [Fact]
    public void Create_ShouldPersistKernSmithFontGeneratorToDisk()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        _sut.Create(filePath);

        string gumxContent = File.ReadAllText(filePath);
        gumxContent.ShouldContain("<FontGenerator>KernSmith</FontGenerator>");
    }

    [Fact]
    public void Create_ShouldProduceProjectThatLoadsStandardElements()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumx");

        _sut.Create(filePath);

        ProjectLoader loader = new ProjectLoader();
        ProjectLoadResult result = loader.Load(filePath);

        result.Success.ShouldBeTrue();
        result.Project!.StandardElements.Count.ShouldBe(8);
        result.Project.StandardElements.ShouldContain(e => e.Name == "Container");
        result.Project.StandardElements.ShouldContain(e => e.Name == "NineSlice");
    }

    [Fact]
    public void Create_WithGumjExtension_ShouldWriteJsonStandardElementFiles()
    {
        string filePath = Path.Combine(_tempDirectory, "TestProject.gumj");

        _sut.Create(filePath);

        string standardsDir = Path.Combine(_tempDirectory, "Standards");
        File.Exists(Path.Combine(standardsDir, "Text.gutj")).ShouldBeTrue();
        File.Exists(Path.Combine(standardsDir, "Text.gutx")).ShouldBeFalse();

        ProjectLoadResult result = new ProjectLoader().Load(filePath);
        result.Success.ShouldBeTrue();
        result.Project!.StandardElements.ShouldContain(e => e.Name == "Text");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
