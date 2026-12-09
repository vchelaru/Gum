using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ToolStates;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

public class ReferencedFileChoicesTests : BaseTestClass
{
    private readonly string _projectDirectory;
    private readonly GumProjectSave _project = new GumProjectSave();
    private readonly ComponentSave _component = new ComponentSave { Name = "Button" };
    private readonly ReferencedFileChoices _choices;

    public ReferencedFileChoicesTests()
    {
        _projectDirectory = Path.Combine(Path.GetTempPath(), "GumReferencedFileChoices_" + Guid.NewGuid().ToString("N")) + "/";
        Directory.CreateDirectory(_projectDirectory);
        _project.FullFileName = _projectDirectory + "Project.gumx";
        _component.States.Add(new StateSave { Name = "Default", ParentContainer = _component });
        _project.Components.Add(_component);
        ObjectFinder.Self.GumProjectSave = _project;

        Mock<IProjectState> projectState = new Mock<IProjectState>();
        projectState.SetupGet(state => state.GumProjectSave).Returns(_project);
        projectState.SetupGet(state => state.ProjectDirectory).Returns(_projectDirectory);
        _choices = new ReferencedFileChoices(projectState.Object, _changeVersion, new Lazy<IFileWatchManager>(() => _fileWatch.Object));
    }

    private readonly ProjectChangeVersion _changeVersion = new ProjectChangeVersion();
    private readonly Mock<IFileWatchManager> _fileWatch = new Mock<IFileWatchManager>();

    public override void Dispose()
    {
        base.Dispose();
        Directory.Delete(_projectDirectory, recursive: true);
    }

    [Fact]
    public void GetChoices_ListsEveryReferencedFileTheFilterAccepts_AlphabeticallyAndOnce()
    {
        AddSprite("Zebra", "zebra.png");
        AddSprite("Apple", "Art/apple.png");
        AddSprite("AppleAgain", "Art/apple.png");
        AddSprite("Sheet", "sheet.achx");
        AddText("Label", "fonts/label.fnt");

        IReadOnlyList<string> choices = _choices.GetChoices(ReferencedFileChoices.AcceptingExtensions("Images|*.png;*.achx"), currentValue: null);

        choices.ShouldBe(new[] { "Art/apple.png", "sheet.achx", "zebra.png" });
    }

    [Fact]
    public void GetChoices_ListsOneFileOnceWhateverWayTheProjectSpellsIt()
    {
        AddSprite("Plain", "Art/a.png");
        AddSprite("DotSlash", "./Art/a.png", createFile: false);
        AddSprite("DotDot", "Art/../Art/a.png", createFile: false);
        AddSprite("Absolute", _projectDirectory + "Art/a.png", createFile: false);
        AddSprite("OtherCase", "art/a.png", createFile: false);
        AddSprite("Backslash", "Art\\a.png", createFile: false);

        IReadOnlyList<string> choices = _choices.GetChoices(_ => true, currentValue: null);

        // A different case is the same file only on a case-insensitive file system, and a missing
        // spelling is not listed on a case-sensitive one, so either way there is one entry.
        choices.ShouldBe(new[] { "Art/a.png" });
    }

    [Fact]
    public void GetChoices_ShowsTheCurrentValueInItsOwnSpelling_WhenTheProjectSpellsItAnotherWay()
    {
        AddSprite("Plain", "Art/a.png");

        IReadOnlyList<string> choices = _choices.GetChoices(_ => true, currentValue: "./Art/a.png");

        choices.ShouldBe(new[] { "./Art/a.png" });
    }

    [Fact]
    public void GetChoices_CurrentValueSavedWithBackslashes_IsListedOnce()
    {
        AddSprite("Plain", "Art/a.png");
        AddSprite("Backslash", "Art\\a.png", createFile: false);

        IReadOnlyList<string> choices = _choices.GetChoices(_ => true, currentValue: "Art\\a.png");

        choices.Count.ShouldBe(1, "an older project can store a backslash path; it is the same file as the forward-slash one");
    }

    [Fact]
    public void GetChoices_ListsAFileOutsideTheProjectFolderOnce()
    {
        string outside = Path.Combine(Path.GetTempPath(), "GumReferencedOutside_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        try
        {
            File.WriteAllText(Path.Combine(outside, "far.png"), "");
            string folderName = Path.GetFileName(outside);
            AddSprite("Relative", "../" + folderName + "/far.png", createFile: false);
            AddSprite("Absolute", Path.Combine(outside, "far.png"), createFile: false);

            IReadOnlyList<string> choices = _choices.GetChoices(_ => true, currentValue: null);

            choices.Count.ShouldBe(1);
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void GetChoices_ListsTheFilesThoseFilesLoad_OnlyAmongTheUnreferencedFiles()
    {
        AddSprite("Sheet", "Anims/hero.achx", createFile: false);
        Directory.CreateDirectory(_projectDirectory + "Anims");
        File.WriteAllText(_projectDirectory + "Anims/hero.achx",
            "<AnimationChainArraySave><FileRelativeTextures>true</FileRelativeTextures>" +
            "<AnimationChain><Name>Run</Name><Frame><TextureName>run.png</TextureName></Frame></AnimationChain></AnimationChainArraySave>");
        File.WriteAllText(_projectDirectory + "Anims/run.png", "");
        AddInstance("Label", "Text", "CustomFontFile", "Fonts/pixel.fnt", createFile: false);
        _component.DefaultState!.Variables.Add(new VariableSave { Name = "Label.UseCustomFont", Type = "bool", Value = true, SetsValue = true });
        Directory.CreateDirectory(_projectDirectory + "Fonts");
        File.WriteAllText(_projectDirectory + "Fonts/pixel.fnt", "info face=\"Pixel\" size=12\npage id=0 file=\"pixel_0.png\"\n");
        File.WriteAllText(_projectDirectory + "Fonts/pixel_0.png", "");
        AddSprite("Direct", "Anims/direct.png");

        IReadOnlyList<string> choices = _choices.GetChoices(_ => true, currentValue: null);

        // The .achx frame and the .fnt page are on disk, so the folder scan lists them after the files
        // a variable names.
        choices.ShouldBe(new[] { "Anims/direct.png", "Anims/hero.achx", "Fonts/pixel.fnt", "Anims/run.png", "Fonts/pixel_0.png" });
    }

    [Fact]
    public void GetChoices_LeavesOutAFileThatIsNotOnDisk()
    {
        AddSprite("Present", "present.png");
        AddSprite("Gone", "gone.png", createFile: false);

        IReadOnlyList<string> choices = _choices.GetChoices(_ => true, currentValue: null);

        choices.ShouldBe(new[] { "present.png" });
    }

    [Fact]
    public void GetChoices_AddsTheCurrentValueWhenTheProjectDoesNotReferenceIt_AndDoesNotRepeatOneItDoes()
    {
        AddSprite("Present", "present.png");

        _choices.GetChoices(_ => true, currentValue: "missing/other.png")
            .ShouldBe(new[] { "missing/other.png", "present.png" });
        _choices.GetChoices(_ => true, currentValue: "present.png")
            .ShouldBe(new[] { "present.png" });
    }

    [Fact]
    public void GetChoices_WithNoProject_ListsOnlyTheCurrentValue()
    {
        Mock<IProjectState> noProject = new Mock<IProjectState>();
        ReferencedFileChoices choices = new ReferencedFileChoices(noProject.Object, new ProjectChangeVersion(), new Lazy<IFileWatchManager>(Mock.Of<IFileWatchManager>));

        choices.GetChoices(_ => true, currentValue: null).ShouldBeEmpty();
        choices.GetChoices(_ => true, currentValue: "a.png").ShouldBe(new[] { "a.png" });
    }

    [Fact]
    public void GetChoices_ReusesTheProjectWalk_UntilTheProjectChanges()
    {
        AddSprite("First", "first.png");
        _choices.GetChoices(_ => true, currentValue: null).ShouldBe(new[] { "first.png" });

        // An edit that reported no change is not seen: the walk is reused.
        AddSprite("Second", "second.png");
        _choices.GetChoices(_ => true, currentValue: null).ShouldBe(new[] { "first.png" });

        _changeVersion.MarkChanged();
        _choices.GetChoices(_ => true, currentValue: null).ShouldBe(new[] { "first.png", "second.png" });
    }

    [Fact]
    public void GetChoices_LeavesOutAFileDeletedSinceTheWalk_WithoutAProjectChange()
    {
        AddSprite("First", "first.png");
        AddSprite("Second", "second.png");
        _choices.GetChoices(_ => true, currentValue: null).Count.ShouldBe(2);

        File.Delete(_projectDirectory + "second.png");
        // The delete reaches the folder scan through the file watch, but not the project walk.
        _fileWatch.Raise(watch => watch.FilesAddedOrRemoved += null);

        _choices.GetChoices(_ => true, currentValue: null).ShouldBe(new[] { "first.png" });
    }

    [Fact]
    public void GetChoices_WalksAgain_WhenAnotherProjectIsLoaded()
    {
        AddSprite("First", "first.png");
        GumProjectSave other = new GumProjectSave { FullFileName = _project.FullFileName };
        ComponentSave otherComponent = new ComponentSave { Name = "Other" };
        otherComponent.States.Add(new StateSave { Name = "Default", ParentContainer = otherComponent });
        otherComponent.Instances.Add(new InstanceSave { Name = "S", BaseType = "Sprite", ParentContainer = otherComponent });
        otherComponent.DefaultState!.Variables.Add(new VariableSave { Name = "S.SourceFile", Type = "string", Value = "other.png", IsFile = true, SetsValue = true });
        other.Components.Add(otherComponent);
        GumProjectSave? current = _project;
        Mock<IProjectState> projectState = new Mock<IProjectState>();
        projectState.SetupGet(state => state.GumProjectSave).Returns(() => current);
        ReferencedFileChoices choices = new ReferencedFileChoices(projectState.Object, new ProjectChangeVersion(), new Lazy<IFileWatchManager>(Mock.Of<IFileWatchManager>));
        choices.GetChoices(_ => true, currentValue: null).ShouldBe(new[] { "first.png" });

        current = other;
        ObjectFinder.Self.GumProjectSave = other;
        File.WriteAllText(_projectDirectory + "other.png", "");

        // first.png is still on disk, so it stays as an unreferenced file.
        choices.GetChoices(_ => true, currentValue: null).ShouldBe(new[] { "other.png", "first.png" });
    }

    [Fact]
    public void GetChoices_ListsUnreferencedFilesUnderTheProjectFolder_AfterTheReferencedOnes()
    {
        AddSprite("Zebra", "zebra.png");
        WriteFile("Art/apple.png");
        WriteFile("Art/Deep/banana.png");
        WriteFile("notes.txt");

        IReadOnlyList<string> choices = _choices.GetChoices(ReferencedFileChoices.AcceptingExtensions("Images|*.png"), currentValue: null);

        choices.ShouldBe(new[] { "zebra.png", "Art/apple.png", "Art/Deep/banana.png" });
    }

    [Fact]
    public void GetChoices_FolderScan_SkipsHiddenBuildAndPackageFoldersAndTheToolsOwnFolders()
    {
        WriteFile("kept.png");
        WriteFile("EventExport/gum_events.json");
        WriteFile("Art/EventExport/kept.json");
        WriteFile(".git/objects/a.png");
        WriteFile("Art/.cache/b.png");
        WriteFile("bin/Debug/c.png");
        WriteFile("Game/obj/d.png");
        WriteFile("node_modules/pkg/e.png");
        WriteFile("FontCache/Font18Arial_0.png");

        IReadOnlyList<string> choices = _choices.GetChoices(_ => true, currentValue: null);

        choices.ShouldBe(new[] { "Art/EventExport/kept.json", "kept.png" });
    }

    [Fact]
    public void IsReferenced_IsTrueOnlyForAFileAVariableNames_InAnySpelling()
    {
        AddSprite("Hero", "Art/hero.png");
        WriteFile("Art/loose.png");

        _choices.IsReferenced("Art/hero.png").ShouldBeTrue();
        _choices.IsReferenced("./Art/../Art/hero.png").ShouldBeTrue();
        _choices.IsReferenced("Art/loose.png").ShouldBeFalse();
    }

    [Fact]
    public void GetChoices_FolderScan_StopsAtTheFileLimit()
    {
        for (int i = 0; i < 5; i++)
        {
            WriteFile($"file{i}.png");
        }
        _choices.FolderScanFileLimit = 3;

        IReadOnlyList<string> choices = _choices.GetChoices(_ => true, currentValue: null);

        choices.Count.ShouldBe(3);
    }

    [Fact]
    public void GetChoices_FolderScan_IsReusedUntilTheFileWatchReportsAnAddOrRemove()
    {
        WriteFile("first.png");
        _choices.GetChoices(_ => true, currentValue: null).ShouldBe(new[] { "first.png" });

        WriteFile("second.png");
        _choices.GetChoices(_ => true, currentValue: null).ShouldBe(new[] { "first.png" });

        _fileWatch.Raise(watch => watch.FilesAddedOrRemoved += null);
        _choices.GetChoices(_ => true, currentValue: null).ShouldBe(new[] { "first.png", "second.png" });
    }

    [Fact]
    public void GetChoices_FolderScan_IsReadAgain_WhenTheSameProjectIsReopened()
    {
        // The file watch is off between closing and reopening a project, so a file added then is
        // reported by nobody.
        WriteFile("first.png");
        GumProjectSave? current = _project;
        Mock<IProjectState> projectState = new Mock<IProjectState>();
        projectState.SetupGet(state => state.GumProjectSave).Returns(() => current);
        ReferencedFileChoices choices = new ReferencedFileChoices(projectState.Object, new ProjectChangeVersion(), new Lazy<IFileWatchManager>(Mock.Of<IFileWatchManager>));
        choices.GetChoices(_ => true, currentValue: null).ShouldBe(new[] { "first.png" });

        WriteFile("second.png");
        current = new GumProjectSave { FullFileName = _project.FullFileName };

        choices.GetChoices(_ => true, currentValue: null).ShouldBe(new[] { "first.png", "second.png" });
    }

    [Fact]
    public void GetChoices_CurrentValueFoundByTheFolderScan_IsListedOnceInItsOwnSpelling()
    {
        AddSprite("Zebra", "zebra.png");
        WriteFile("Art/apple.png");

        IReadOnlyList<string> choices = _choices.GetChoices(_ => true, currentValue: "./Art/apple.png");

        choices.ShouldBe(new[] { "zebra.png", "./Art/apple.png" });
    }

    [Theory]
    [InlineData("shaders/blur.fx", true)]
    [InlineData("shaders/blur.slang", true)]
    [InlineData("shaders/Tint.SKSL", true)]
    [InlineData("shaders/blur.png", false)]
    public void SourceShaderFilePicker_AcceptsFxSlangAndSksl(string path, bool expected)
    {
        string? filter = PropertyGridManager.GetFileFilterForRootVariableName("SourceShaderFile");

        ReferencedFileChoices.AcceptingExtensions(filter!)(path).ShouldBe(expected);
    }

    [Theory]
    [InlineData("Effect File (*.fx;*.slang)|*.fx;*.slang", "shaders/blur.fx", true)]
    [InlineData("Effect File (*.fx;*.slang)|*.fx;*.slang", "shaders/blur.SLANG", true)]
    [InlineData("Effect File (*.fx;*.slang)|*.fx;*.slang", "shaders/blur.png", false)]
    [InlineData("Bitmap Font Generator Font|*.fnt", "a.fnt", true)]
    [InlineData("All Files|*.*", "a.anything", true)]
    public void AcceptingExtensions_ReadsThePatternsOfAPickerFilter(string filter, string path, bool expected)
    {
        ReferencedFileChoices.AcceptingExtensions(filter)(path).ShouldBe(expected);
    }

    private void WriteFile(string relativePath)
    {
        string path = _projectDirectory + relativePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
    }

    private void AddSprite(string name, string sourceFile, bool createFile = true)
    {
        AddInstance(name, "Sprite", "SourceFile", sourceFile, createFile);
    }

    private void AddText(string name, string customFontFile)
    {
        AddInstance(name, "Text", "CustomFontFile", customFontFile, createFile: true);
        _component.DefaultState!.Variables.Add(new VariableSave { Name = name + ".UseCustomFont", Type = "bool", Value = true, SetsValue = true });
    }

    private void AddInstance(string name, string baseType, string variable, string file, bool createFile)
    {
        _component.Instances.Add(new InstanceSave { Name = name, BaseType = baseType, ParentContainer = _component });
        _component.DefaultState!.Variables.Add(new VariableSave
        {
            Name = name + "." + variable,
            Type = "string",
            Value = file,
            IsFile = true,
            SetsValue = true,
        });

        if (createFile)
        {
            string path = _projectDirectory + file;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "");
        }
    }
}
