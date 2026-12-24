using Gum.Commands;
using Gum.DataTypes;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.StateAnimation.SaveClasses;
using Gum.ToolStates;
using Moq;
using Shouldly;
using StateAnimationPlugin.Managers;
using System;
using System.IO;
using ToolsUtilities;
using Xunit;

namespace Gum.Presentation.Tests.Plugins.StateAnimationPlugin;

/// <summary>
/// Characterization tests pinning <see cref="AnimationCollectionViewModelManager"/>'s animation-file
/// load behavior after it was drained from a Singleton to constructor injection. The file-path
/// resolution is mocked via <see cref="IAnimationFilePathService"/> so these run without a loaded
/// project or the service locator.
/// </summary>
public class AnimationCollectionViewModelManagerTests : BaseTestClass
{
    private readonly string _tempDirectory;
    private readonly Mock<IAnimationFilePathService> _animationFilePathService;
    private readonly Mock<ISelectedState> _selectedState;
    private readonly Mock<IOutputManager> _outputManager;
    private readonly Mock<IFileWatchManager> _fileWatchManager;
    private readonly Mock<IProjectManager> _projectManager;
    private readonly Mock<IFileCommands> _fileCommands;
    private readonly AnimationCollectionViewModelManager _manager;

    public AnimationCollectionViewModelManagerTests()
    {
        _tempDirectory = Path.Combine(
            Path.GetTempPath(), "GumAcvmmTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);

        _animationFilePathService = new Mock<IAnimationFilePathService>();
        _selectedState = new Mock<ISelectedState>();
        _outputManager = new Mock<IOutputManager>();
        _fileWatchManager = new Mock<IFileWatchManager>();
        _projectManager = new Mock<IProjectManager>();
        _fileCommands = new Mock<IFileCommands>();

        _manager = new AnimationCollectionViewModelManager(
            _selectedState.Object,
            _outputManager.Object,
            _fileWatchManager.Object,
            _animationFilePathService.Object,
            () => throw new InvalidOperationException(
                "The animation view model factory should not be invoked by these tests."),
            _projectManager.Object,
            _fileCommands.Object);
    }

    [Fact]
    public void GetAnimationCollectionViewModel_returns_null_for_null_element()
    {
        _manager.GetAnimationCollectionViewModel(null).ShouldBeNull();
    }

    [Fact]
    public void GetElementAnimationsSave_deserializes_existing_file()
    {
        ComponentSave element = new ComponentSave { Name = "Foo" };
        FilePath ganxPath = new FilePath(Path.Combine(_tempDirectory, "FooAnimations.ganx"));

        ElementAnimationsSave toWrite = new ElementAnimationsSave { ElementName = "Foo" };
        toWrite.Animations.Add(new AnimationSave { Name = "Walk", Loops = true });
        FileManager.XmlSerialize(toWrite, ganxPath.FullPath);

        _animationFilePathService
            .Setup(x => x.GetAbsoluteAnimationFileNameFor(It.IsAny<ElementSave>()))
            .Returns(ganxPath);

        ElementAnimationsSave? loaded = _manager.GetElementAnimationsSave(element);

        loaded.ShouldNotBeNull();
        loaded.Animations.Count.ShouldBe(1);
        loaded.Animations[0].Name.ShouldBe("Walk");
        loaded.Animations[0].Loops.ShouldBeTrue();
    }

    [Fact]
    public void GetElementAnimationsSave_deserializes_ganj_as_json()
    {
        // Issue #4595: the path was resolved as .ganj for a JSON project but the file was still
        // read with the XML deserializer, so a converted project's animations came back empty and
        // the next save overwrote them.
        ComponentSave element = new ComponentSave { Name = "Foo" };
        FilePath ganjPath = new FilePath(Path.Combine(_tempDirectory, "FooAnimations.ganj"));

        ElementAnimationsSave toWrite = new ElementAnimationsSave { ElementName = "Foo" };
        toWrite.Animations.Add(new AnimationSave { Name = "Walk", Loops = true });
        toWrite.Save(ganjPath.FullPath);

        _animationFilePathService
            .Setup(x => x.GetAbsoluteAnimationFileNameFor(It.IsAny<ElementSave>()))
            .Returns(ganjPath);

        ElementAnimationsSave? loaded = _manager.GetElementAnimationsSave(element);

        loaded.ShouldNotBeNull();
        loaded.Animations.Count.ShouldBe(1);
        loaded.Animations[0].Name.ShouldBe("Walk");
        loaded.Animations[0].Loops.ShouldBeTrue();
    }

    [Fact]
    public void SaveElementAnimations_writes_json_when_path_is_ganj()
    {
        // The write side of the same bug: XML written to a .ganj path parses in the tool but breaks
        // the runtime's animation loader, which JSON-deserializes every *Animations.ganj it finds.
        ComponentSave element = new ComponentSave { Name = "Foo" };
        FilePath ganjPath = new FilePath(Path.Combine(_tempDirectory, "FooAnimations.ganj"));
        _animationFilePathService
            .Setup(x => x.GetAbsoluteAnimationFileNameFor(It.IsAny<ElementSave>()))
            .Returns(ganjPath);

        ElementAnimationsSave toWrite = new ElementAnimationsSave { ElementName = "Foo" };
        toWrite.Animations.Add(new AnimationSave { Name = "Walk" });

        _manager.SaveElementAnimations(element, toWrite);

        File.ReadAllText(ganjPath.FullPath).TrimStart('\uFEFF', ' ', '\r', '\n').ShouldStartWith("{");
        ElementAnimationsSave.Load(ganjPath.FullPath).Animations[0].Name.ShouldBe("Walk");
    }

    [Fact]
    public void SaveElementAnimations_writes_xml_when_path_is_ganx()
    {
        ComponentSave element = new ComponentSave { Name = "Foo" };
        FilePath ganxPath = new FilePath(Path.Combine(_tempDirectory, "FooAnimations.ganx"));
        _animationFilePathService
            .Setup(x => x.GetAbsoluteAnimationFileNameFor(It.IsAny<ElementSave>()))
            .Returns(ganxPath);

        ElementAnimationsSave toWrite = new ElementAnimationsSave { ElementName = "Foo" };
        toWrite.Animations.Add(new AnimationSave { Name = "Walk" });

        _manager.SaveElementAnimations(element, toWrite);

        File.ReadAllText(ganxPath.FullPath).TrimStart('\uFEFF', ' ', '\r', '\n').ShouldStartWith("<");
        ElementAnimationsSave.Load(ganxPath.FullPath).Animations[0].Name.ShouldBe("Walk");
    }

    [Fact]
    public void SaveElementAnimations_deletes_the_file_when_the_save_has_no_animations()
    {
        // Undo restores "no animations" as an empty save; the element had no sidecar then.
        ComponentSave element = new ComponentSave { Name = "Foo" };
        FilePath ganxPath = new FilePath(Path.Combine(_tempDirectory, "FooAnimations.ganx"));
        _animationFilePathService
            .Setup(x => x.GetAbsoluteAnimationFileNameFor(It.IsAny<ElementSave>()))
            .Returns(ganxPath);
        ElementAnimationsSave withWalk = new ElementAnimationsSave { ElementName = "Foo" };
        withWalk.Animations.Add(new AnimationSave { Name = "Walk" });
        _manager.SaveElementAnimations(element, withWalk);

        _manager.SaveElementAnimations(element, new ElementAnimationsSave());

        File.Exists(ganxPath.FullPath).ShouldBeFalse();
        _fileWatchManager.Verify(x => x.IgnoreNextChangeUntil(It.IsAny<FilePath>(), It.IsAny<DateTime?>()), Times.Exactly(2));
    }

    [Fact]
    public void GetElementAnimationsSave_returns_null_when_file_missing()
    {
        ComponentSave element = new ComponentSave { Name = "Foo" };
        FilePath missing = new FilePath(Path.Combine(_tempDirectory, "FooAnimations.ganx"));
        _animationFilePathService
            .Setup(x => x.GetAbsoluteAnimationFileNameFor(It.IsAny<ElementSave>()))
            .Returns(missing);

        _manager.GetElementAnimationsSave(element).ShouldBeNull();
    }

    [Fact]
    public void SaveElementAnimations_leaves_a_file_that_was_never_readable_alone_until_it_is_deleted()
    {
        ComponentSave element = new ComponentSave { Name = "Foo" };
        string path = Path.Combine(_tempDirectory, "FooAnimations.ganx");
        File.WriteAllText(path, "broken");
        _animationFilePathService
            .Setup(x => x.GetAbsoluteAnimationFileNameFor(It.IsAny<ElementSave>()))
            .Returns(new FilePath(path));
        ElementAnimationsSave save = new ElementAnimationsSave { Animations = { new AnimationSave { Name = "Run" } } };

        _manager.SaveElementAnimations(element, save).ShouldBe(AnimationSaveResult.CannotRead);
        _manager.SaveElementAnimations(element, new ElementAnimationsSave()).ShouldBe(AnimationSaveResult.CannotRead, "no animations would delete the file");
        File.ReadAllText(path).ShouldBe("broken");
        _manager.GetElementAnimationsSave(element).ShouldBeNull();

        File.Delete(path);
        _manager.SaveElementAnimations(element, save).ShouldBe(AnimationSaveResult.Saved);
        _manager.GetElementAnimationsSave(element).ShouldNotBeNull().Animations.Single().Name.ShouldBe("Run");
    }

    [Fact]
    public void SaveElementAnimations_says_so_when_the_file_cannot_be_written_and_lets_the_watcher_report_the_next_change()
    {
        ComponentSave element = new ComponentSave { Name = "Foo" };
        // A file in place of the folder fails the write on every system.
        string folder = Path.Combine(_tempDirectory, "Components");
        File.WriteAllText(folder, "");
        string path = Path.Combine(folder, "FooAnimations.ganx");
        _animationFilePathService
            .Setup(x => x.GetAbsoluteAnimationFileNameFor(It.IsAny<ElementSave>()))
            .Returns(new FilePath(path));
        ElementAnimationsSave save = new ElementAnimationsSave { Animations = { new AnimationSave { Name = "Run" } } };

        _manager.SaveElementAnimations(element, save).ShouldBe(AnimationSaveResult.CannotOpen);

        _fileWatchManager.Verify(x => x.RecordWrittenContent(new FilePath(path)), Times.Once);
    }

    [Fact]
    public void GetElementAnimationsSave_returns_null_when_path_is_null()
    {
        ComponentSave element = new ComponentSave { Name = "Foo" };
        _animationFilePathService
            .Setup(x => x.GetAbsoluteAnimationFileNameFor(It.IsAny<ElementSave>()))
            .Returns((FilePath?)null);

        _manager.GetElementAnimationsSave(element).ShouldBeNull();
    }

    public override void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }

        base.Dispose();
    }

    [Fact]
    public void SaveElementAnimations_lists_the_sidecar_on_the_element_and_saves_it()
    {
        GumProjectSave project = new GumProjectSave
        {
            FullFileName = Path.Combine(_tempDirectory, "Project.gumx").Replace('\\', '/'),
            Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences,
        };
        _projectManager.Setup(x => x.GumProjectSave).Returns(project);
        ComponentSave element = new ComponentSave { Name = "Foo" };
        _animationFilePathService
            .Setup(x => x.GetAbsoluteAnimationFileNameFor(It.IsAny<ElementSave>()))
            .Returns(new FilePath(Path.Combine(_tempDirectory, "FooAnimations.ganx")));
        ElementAnimationsSave save = new ElementAnimationsSave();
        save.Animations.Add(new AnimationSave { Name = "Walk" });

        _manager.SaveElementAnimations(element, save);

        element.AnimationFiles.ShouldBe(new[] { "Components/FooAnimations.ganx" });
        _fileCommands.Verify(x => x.TryAutoSaveElement(element), Times.Once);

        save.Animations.Clear();
        _manager.SaveElementAnimations(element, save);

        element.AnimationFiles.ShouldBeEmpty();
        _fileCommands.Verify(x => x.TryAutoSaveElement(element), Times.Exactly(2));
    }
}
