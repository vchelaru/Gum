using Gum.Commands;
using Gum.Logic.FileWatch;
using Moq;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.DataTypes.Variables;
using Gum.Plugins.ImportPlugin.Manager;
using Gum.Plugins.ImportPlugin.Services;
using Gum.ProjectServices;
using Gum.ToolStates;
using ImportFromGumxPlugin.Services;
using ImportFromGumxPlugin.ViewModels;
using Shouldly;
using System;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using ToolsUtilities;
using Gum.StateAnimation.SaveClasses;
using System.Linq;

namespace Gum.Presentation.Tests.Plugins.ImportFromGumxPlugin;

/// <summary>
/// Tests for GumxImportService conflict detection and asset gating.
/// Uses a real GumxSourceService backed by a temp directory, with
/// hand-rolled test doubles for IImportLogic, IProjectState, and IFileCommands.
/// </summary>
public class GumxImportServiceTests : IDisposable
{
    // ── temp directories ──────────────────────────────────────────────────
    private readonly string _projectDir;
    private readonly string _sourceDir;

    // ── fakes ─────────────────────────────────────────────────────────────
    private readonly FakeImportLogic _importLogic;
    private readonly FakeFileCommands _fileCommands = new();
    private readonly Mock<IFileWatchIgnoreList> _fileWatch = new();
    private readonly Mock<IFileWatchManager> _fileWatchManager = new();
    private readonly FakeProjectState _projectState;
    private readonly GumProjectSave _gumProject;

    // ── system under test ─────────────────────────────────────────────────
    private readonly GumxSourceService _sourceService = new();
    private readonly GumxImportService _sut;

    public GumxImportServiceTests()
    {
        _projectDir = Path.Combine(Path.GetTempPath(), $"GumImportTests_{Guid.NewGuid():N}");
        _sourceDir  = Path.Combine(Path.GetTempPath(), $"GumSourceTests_{Guid.NewGuid():N}");

        Directory.CreateDirectory(_projectDir);
        Directory.CreateDirectory(_sourceDir);

        _gumProject = new GumProjectSave { FullFileName = Path.Combine(_projectDir, "Test.gumx") };
        _projectState  = new FakeProjectState(_projectDir, _gumProject);
        _importLogic   = new FakeImportLogic(_projectDir);

        _sut = new GumxImportService(_importLogic, _projectState, _fileCommands, _sourceService, new ImportVersionGate(), Mock.Of<Gum.Managers.IProjectManager>(), _fileWatch.Object, _fileWatchManager.Object);
    }

    public void Dispose()
    {
        if (Directory.Exists(_projectDir)) Directory.Delete(_projectDir, recursive: true);
        if (Directory.Exists(_sourceDir))  Directory.Delete(_sourceDir,  recursive: true);
    }

    // ── helpers ───────────────────────────────────────────────────────────

    /// <summary>Writes minimal component XML to the source directory so the service can fetch it.</summary>
    private void WriteSourceComponent(string name)
    {
        string file = Path.Combine(_sourceDir, "Components", $"{name}.{GumProjectSave.ComponentExtension}");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, $"<ComponentSave><Name>{name}</Name></ComponentSave>");
    }

    private void WriteSourceScreen(string name)
    {
        string file = Path.Combine(_sourceDir, "Screens", $"{name}.{GumProjectSave.ScreenExtension}");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, $"<ScreenSave><Name>{name}</Name></ScreenSave>");
    }

    /// <summary>Creates a component with a single asset variable reference in its default state.</summary>
    private static ComponentSave ComponentWithAsset(string name, string assetRelativePath)
    {
        var variable = new VariableSave { Name = "Texture", Value = assetRelativePath };
        var defaultState = new StateSave { Name = "Default", Variables = new() { variable } };
        return new ComponentSave { Name = name, States = new() { defaultState } };
    }

    private static ComponentSave ComponentNoAssets(string name) =>
        new ComponentSave { Name = name, States = new() { new StateSave { Name = "Default", Variables = new() } } };

    private static ScreenSave ScreenNoAssets(string name) =>
        new ScreenSave { Name = name, States = new() { new StateSave { Name = "Default", Variables = new() } } };

    /// <summary>
    /// Builds a ComponentSave with a single VariableReferences line in its default state.
    /// Mirrors how the live project model holds these — a VariableListSave whose root name is
    /// "VariableReferences" with a List&lt;string&gt; of "LeftSide = RightSide" entries.
    /// </summary>
    private static ComponentSave ComponentWithVariableReference(string name, string variableReferenceLine)
    {
        VariableListSave<string> varList = new VariableListSave<string>
        {
            Type = "string",
            Name = "VariableReferences"
        };
        varList.Value.Add(variableReferenceLine);
        StateSave defaultState = new StateSave
        {
            Name = "Default",
            Variables = new(),
            VariableLists = new() { varList }
        };
        return new ComponentSave { Name = name, States = new() { defaultState } };
    }

    private static ScreenSave ScreenWithVariableReference(string name, string variableReferenceLine)
    {
        VariableListSave<string> varList = new VariableListSave<string>
        {
            Type = "string",
            Name = "VariableReferences"
        };
        varList.Value.Add(variableReferenceLine);
        StateSave defaultState = new StateSave
        {
            Name = "Default",
            Variables = new(),
            VariableLists = new() { varList }
        };
        return new ScreenSave { Name = name, States = new() { defaultState } };
    }

    private static ComponentSave ComponentWithBaseType(string name, string baseType) =>
        new ComponentSave
        {
            Name = name,
            BaseType = baseType,
            States = new() { new StateSave { Name = "Default", Variables = new() } }
        };

    private static GumProjectSave SourceProject() => new GumProjectSave();

    // ── helpers for writing source behaviors ──────────────────────────────

    private void WriteSourceBehavior(string name)
    {
        string file = Path.Combine(_sourceDir, "Behaviors", $"{name}.{BehaviorReference.Extension}");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, $"<BehaviorSave><Name>{name}</Name></BehaviorSave>");
    }

    // ── conflict detection ────────────────────────────────────────────────

    [Fact]
    public async Task ImportAsync_ComponentConflict_ReturnsConflictingNameAndWritesNothing()
    {
        // Arrange
        string componentName = "MyButton";
        string conflictingName = componentName; // no subfolder remapping

        // Pre-create the destination file to simulate a conflict
        string destComponentDir = Path.Combine(_projectDir, "Components");
        Directory.CreateDirectory(destComponentDir);
        File.WriteAllText(
            Path.Combine(destComponentDir, $"{conflictingName}.{GumProjectSave.ComponentExtension}"),
            "existing");

        WriteSourceComponent(componentName);

        ComponentSave component = ComponentNoAssets(componentName);
        GumProjectSave source   = SourceProject();
        source.Components.Add(component);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents    = new() { component },
            TransitiveComponents = new(),
            DirectScreens       = new(),
            Behaviors           = new(),
            Standards           = new(),
        };

        // Act
        ImportResult result = await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "");

        // Assert
        result.ConflictingElements.ShouldContain(conflictingName);
        result.SkippedElements.ShouldBeEmpty();
        _importLogic.ImportedComponentPaths.ShouldBeEmpty();
    }

    // ── destination status (which items already exist) ────────────────────

    [Fact]
    public void GetDestinationStatus_SeparatesDifferingFromIdenticalFromNew()
    {
        string componentsDir = Path.Combine(_projectDir, "Components");
        Directory.CreateDirectory(componentsDir);
        ComponentWithWidth("Same", 100).Save(Path.Combine(componentsDir, "Same.gucx"), useCompactFormat: true);
        ComponentWithWidth("Changed", 50).Save(Path.Combine(componentsDir, "Changed.gucx"), useCompactFormat: true);
        string behaviorsDir = Path.Combine(_projectDir, "Behaviors");
        Directory.CreateDirectory(behaviorsDir);
        new BehaviorSave { Name = "ButtonBehavior" }.Save(Path.Combine(behaviorsDir, "ButtonBehavior.behx"), useCompactFormat: true);
        string screensDir = Path.Combine(_projectDir, "Screens");
        Directory.CreateDirectory(screensDir);
        File.WriteAllText(Path.Combine(screensDir, "Menu.gusx"), "not a screen");

        GumProjectSave source = SourceProject();
        source.Components.Add(ComponentWithWidth("Same", 100));
        source.Components.Add(ComponentWithWidth("Changed", 100));
        source.Components.Add(ComponentWithWidth("Fresh", 100));
        source.Screens.Add(ScreenNoAssets("Menu"));
        source.Behaviors.Add(new BehaviorSave { Name = "ButtonBehavior" });
        _gumProject.Components.Add(new ComponentSave { Name = "Same" });
        _gumProject.Behaviors.Add(new BehaviorSave { Name = "ButtonBehavior" });

        ImportDestinationStatus status = _sut.GetDestinationStatus(source, destinationSubfolder: "");

        status.Identical.ShouldBe(new[]
        {
            new ImportItemKey(ElementItemType.Component, "Same"),
            new ImportItemKey(ElementItemType.Behavior, "ButtonBehavior"),
        }, ignoreOrder: true);
        status.Differing.ShouldBe(new[]
        {
            new ImportItemKey(ElementItemType.Component, "Changed"),
            new ImportItemKey(ElementItemType.Screen, "Menu"),
        }, ignoreOrder: true);
    }

    [Fact]
    public void GetDestinationStatus_KeysItemsByTheirSourceName_WhenASubfolderIsApplied()
    {
        string destPath = Path.Combine(_projectDir, "Components", "Theme", "MyButton.gucx");
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        ComponentWithWidth("Theme/MyButton", 100).Save(destPath, useCompactFormat: true);
        GumProjectSave source = SourceProject();
        source.Components.Add(ComponentWithWidth("MyButton", 100));
        _gumProject.Components.Add(new ComponentSave { Name = "Theme/MyButton" });

        ImportDestinationStatus status = _sut.GetDestinationStatus(source, destinationSubfolder: "Theme");

        status.Identical.ShouldBe(new[] { new ImportItemKey(ElementItemType.Component, "MyButton") });
        status.Differing.ShouldBeEmpty();
    }

    // Such a file is a leftover; "already in your project" would leave the element out for good.
    [Fact]
    public void GetDestinationStatus_FileTheProjectDoesNotList_IsNewWhenIdentical_AndDiffersOtherwise()
    {
        string componentsDir = Path.Combine(_projectDir, "Components");
        Directory.CreateDirectory(componentsDir);
        ComponentWithWidth("Same", 100).Save(Path.Combine(componentsDir, "Same.gucx"), useCompactFormat: true);
        ComponentWithWidth("Changed", 50).Save(Path.Combine(componentsDir, "Changed.gucx"), useCompactFormat: true);
        GumProjectSave source = SourceProject();
        source.Components.Add(ComponentWithWidth("Same", 100));
        source.Components.Add(ComponentWithWidth("Changed", 100));

        ImportDestinationStatus status = _sut.GetDestinationStatus(source, destinationSubfolder: "");

        status.Identical.ShouldBeEmpty();
        status.Differing.ShouldBe(new[] { new ImportItemKey(ElementItemType.Component, "Changed") });
    }

    [Fact]
    public async Task ImportAsync_FileListedUnderAnotherCasing_IsNotRegisteredAgain()
    {
        string destPath = Path.Combine(_projectDir, "Components", "MyButton.gucx");
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        ComponentWithWidth("MyButton", 50).Save(destPath, useCompactFormat: true);
        _gumProject.Components.Add(new ComponentSave { Name = "mybutton" });
        ComponentSave component = ComponentWithWidth("MyButton", 100);
        GumProjectSave source = SourceProject();
        source.Components.Add(component);

        await _sut.ImportAsync(SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "",
            conflictResolution: ConflictResolution.Overwrite);

        _importLogic.RegisteredComponents.ShouldBeEmpty();
        File.ReadAllText(destPath).ShouldContain("100");
    }

    // ── file watcher ──────────────────────────────────────────────────────

    [Fact]
    public async Task ImportAsync_ForgetsWhichFilesTheProjectReferences()
    {
        ComponentSave component = ComponentWithWidth("MyButton", 100);
        GumProjectSave source = SourceProject();
        source.Components.Add(component);

        await _sut.ImportAsync(SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "");

        _fileWatchManager.Verify(manager => manager.InvalidateReferencedFiles(), Times.AtLeastOnce);
    }

    [Fact]
    public async Task ImportAsync_ThatFailsPartway_StillForgetsWhichFilesTheProjectReferences()
    {
        // Elements registered and files written before the failure are already part of the project.
        _fileCommands.SaveSucceeds = true;
        _fileCommands.ThrowOnLoadProject = true;
        ComponentSave component = ComponentWithWidth("MyButton", 100);
        GumProjectSave source = SourceProject();
        source.Components.Add(component);

        await Should.ThrowAsync<ImportFailedException>(() =>
            _sut.ImportAsync(SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: ""));

        _fileWatchManager.Verify(manager => manager.InvalidateReferencedFiles(), Times.AtLeastOnce);
    }

    [Fact]
    public async Task ImportAsync_MutesTheFileWatcherForEachFileItWritesDirectly()
    {
        // A file the import writes itself would otherwise come back as an outside change.
        StandardElementSave standard = WriteSourceStandard("Text");
        WriteSourceBehavior("ButtonBehavior");
        GumProjectSave source = SourceProject();
        source.StandardElements.Add(standard);
        ImportSelections selections = new ImportSelections
        {
            Standards = new() { standard },
            Behaviors = new() { new BehaviorSave { Name = "ButtonBehavior" } },
        };

        await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "");

        VerifyMuted("Standards/Text.gutx");
        VerifyMuted("Behaviors/ButtonBehavior.behx");
        VerifyMuted("Standards");
        VerifyMuted("Behaviors");
    }

    private void VerifyMuted(string pathEnd) =>
        _fileWatch.Verify(
            watch => watch.IgnoreNextChangeUntil(It.Is<FilePath>(path => path.FullPath.Replace('\\', '/').EndsWith(pathEnd)), It.IsAny<DateTime?>()),
            Times.AtLeastOnce);

    // ── beforeImport hook ────────────────────────────────────────────

    [Fact]
    public async Task ImportAsync_RunsBeforeImportHookOnce_BeforeAnythingIsRegisteredOrSaved()
    {
        // A theme's prerequisites (such as the Skia shape Standards its components use) must exist
        // before the elements that need them are imported.
        ComponentSave component = ComponentWithWidth("MyButton", 100);
        GumProjectSave source = SourceProject();
        source.Components.Add(component);
        int hookCalls = 0;
        int registeredWhenHookRan = -1;
        int savesWhenHookRan = -1;

        await _sut.ImportAsync(SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "",
            beforeImport: () =>
            {
                hookCalls++;
                registeredWhenHookRan = _importLogic.RegisteredComponents.Count;
                savesWhenHookRan = _fileCommands.SaveProjectCallCount;
            });

        hookCalls.ShouldBe(1);
        registeredWhenHookRan.ShouldBe(0);
        savesWhenHookRan.ShouldBe(0);
        _importLogic.RegisteredComponents.Count.ShouldBe(1);
        _fileCommands.SaveProjectCallCount.ShouldBe(1);
    }

    [Fact]
    public async Task ImportAsync_DoesNotRunBeforeImportHook_WhenTheImportStopsAtAConflict()
    {
        string destPath = Path.Combine(_projectDir, "Components", "MyButton.gucx");
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        ComponentWithWidth("MyButton", 50).Save(destPath, useCompactFormat: true);
        ComponentSave component = ComponentWithWidth("MyButton", 100);
        GumProjectSave source = SourceProject();
        source.Components.Add(component);
        int hookCalls = 0;

        ImportResult result = await _sut.ImportAsync(
            SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "",
            beforeImport: () => hookCalls++);

        result.ConflictingElements.ShouldNotBeEmpty();
        hookCalls.ShouldBe(0);
    }

    // ── identical destination content is not a conflict ───────────────────

    private static ComponentSave ComponentWithWidth(string name, float width) =>
        new ComponentSave
        {
            Name = name,
            States = new()
            {
                new StateSave
                {
                    Name = "Default",
                    Variables = new() { new VariableSave { Name = "Width", Type = "float", Value = width, SetsValue = true } }
                }
            }
        };

    [Fact]
    public async Task ImportAsync_ComponentIdenticalToDestination_IsNotAConflictAndIsNotReregistered()
    {
        string destPath = Path.Combine(_projectDir, "Components", "Theme", "MyButton.gucx");
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        ComponentWithWidth("Theme/MyButton", 100).Save(destPath, useCompactFormat: true);
        _gumProject.Components.Add(new ComponentSave { Name = "Theme/MyButton" });

        ComponentSave component = ComponentWithWidth("MyButton", 100);
        GumProjectSave source = SourceProject();
        source.Components.Add(component);

        ImportResult result = await _sut.ImportAsync(
            SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "Theme");

        result.ConflictingElements.ShouldBeEmpty();
        _importLogic.RegisteredComponents.ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_ComponentDifferingFromDestination_IsStillAConflict()
    {
        string destPath = Path.Combine(_projectDir, "Components", "MyButton.gucx");
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        ComponentWithWidth("MyButton", 50).Save(destPath, useCompactFormat: true);

        ComponentSave component = ComponentWithWidth("MyButton", 100);
        GumProjectSave source = SourceProject();
        source.Components.Add(component);

        ImportResult result = await _sut.ImportAsync(
            SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "");

        result.ConflictingElements.ShouldBe(new[] { "MyButton" });
    }

    [Fact]
    public async Task ImportAsync_ScreenIdenticalToDestination_IsNotAConflict()
    {
        string destPath = Path.Combine(_projectDir, "Screens", "GameScreen.gusx");
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        ScreenNoAssets("GameScreen").Save(destPath, useCompactFormat: true);
        _gumProject.Screens.Add(new ScreenSave { Name = "GameScreen" });

        ScreenSave screen = ScreenNoAssets("GameScreen");
        GumProjectSave source = SourceProject();
        source.Screens.Add(screen);
        ImportSelections selections = new ImportSelections
        {
            DirectScreens = new() { screen },
        };

        ImportResult result = await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "");

        result.ConflictingElements.ShouldBeEmpty();
        _importLogic.ImportedScreenPaths.ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_BehaviorIdenticalToDestination_IsNotAConflict()
    {
        string destPath = Path.Combine(_projectDir, "Behaviors", "ButtonBehavior.behx");
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        new BehaviorSave { Name = "ButtonBehavior" }.Save(destPath, useCompactFormat: true);
        _gumProject.Behaviors.Add(new BehaviorSave { Name = "ButtonBehavior" });

        WriteSourceBehavior("ButtonBehavior");
        BehaviorSave behavior = new BehaviorSave { Name = "ButtonBehavior" };
        GumProjectSave source = SourceProject();
        ImportSelections selections = new ImportSelections
        {
            Behaviors = new() { behavior },
        };

        ImportResult result = await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "");

        result.ConflictingElements.ShouldBeEmpty();
        _importLogic.ImportedBehaviorPaths.ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_ReadsTheAnimationFileTheSourceElementLists_WhenSourceUsesExplicitReferences()
    {
        string componentName = "AnimatedButton";
        WriteSourceComponent(componentName);
        ElementAnimationsSave animations = new();
        animations.Animations.Add(new AnimationSave { Name = "Blink" });
        Directory.CreateDirectory(Path.Combine(_sourceDir, "Anim"));
        animations.Save(Path.Combine(_sourceDir, "Anim", "Custom.ganx"));

        ComponentSave component = ComponentNoAssets(componentName);
        component.AnimationFiles.Add("Anim/Custom.ganx");
        GumProjectSave source = SourceProject();
        source.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
        _gumProject.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
        source.Components.Add(component);

        await _sut.ImportAsync(SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "");

        string destGanxPath = Path.Combine(_projectDir, "Components", $"{componentName}Animations.ganx");
        ElementAnimationsSave.Load(destGanxPath).Animations.Single().Name.ShouldBe("Blink");
    }

    [Fact]
    public async Task ImportAsync_BringsTheAnimationsOfEveryFileTheSourceElementLists()
    {
        string componentName = "AnimatedButton";
        WriteSourceComponent(componentName);
        Directory.CreateDirectory(Path.Combine(_sourceDir, "Anim"));
        ElementAnimationsSave first = new();
        first.Animations.Add(new AnimationSave { Name = "Blink" });
        first.Save(Path.Combine(_sourceDir, "Anim", "First.ganx"));
        ElementAnimationsSave second = new();
        second.Animations.Add(new AnimationSave { Name = "Spin" });
        second.Save(Path.Combine(_sourceDir, "Anim", "Second.ganx"));

        ComponentSave component = ComponentNoAssets(componentName);
        component.AnimationFiles.Add("Anim/First.ganx");
        component.AnimationFiles.Add("Anim/Second.ganx");
        GumProjectSave source = SourceProject();
        source.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
        _gumProject.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
        source.Components.Add(component);

        await _sut.ImportAsync(SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "");

        string destGanxPath = Path.Combine(_projectDir, "Components", $"{componentName}Animations.ganx");
        ElementAnimationsSave.Load(destGanxPath).Animations.Select(item => item.Name).ShouldBe(new[] { "Blink", "Spin" });
    }

    [Fact]
    public async Task ImportAsync_SaysWhyTheAnimationsWereSkipped_WhenALaterListedFileHoldsNil()
    {
        string componentName = "AnimatedButton";
        WriteSourceComponent(componentName);
        Directory.CreateDirectory(Path.Combine(_sourceDir, "Anim"));
        ElementAnimationsSave first = new();
        first.Animations.Add(new AnimationSave { Name = "Blink" });
        first.Save(Path.Combine(_sourceDir, "Anim", "First.ganx"));
        File.WriteAllText(Path.Combine(_sourceDir, "Anim", "Second.ganx"),
            "<ElementAnimationsSave xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xsi:nil=\"true\" />");
        ComponentSave component = ComponentNoAssets(componentName);
        component.AnimationFiles.Add("Anim/First.ganx");
        component.AnimationFiles.Add("Anim/Second.ganx");
        GumProjectSave source = SourceProject();
        source.Version = _gumProject.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
        source.Components.Add(component);

        ImportResult result = await _sut.ImportAsync(SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "");

        result.SkippedReasons[$"Components/{componentName} animations"].ShouldContain("holds null instead of animations");
        File.Exists(Path.Combine(_projectDir, "Components", $"{componentName}Animations.ganx")).ShouldBeFalse();
    }

    [Fact]
    public async Task ImportAsync_PointsTheImportedElementsAnimationFilesAtTheDestinationSidecar()
    {
        string componentName = "AnimatedButton";
        WriteSourceComponent(componentName);
        ElementAnimationsSave animations = new();
        animations.Animations.Add(new AnimationSave { Name = "Blink" });
        Directory.CreateDirectory(Path.Combine(_sourceDir, "Anim"));
        animations.Save(Path.Combine(_sourceDir, "Anim", "Custom.ganx"));

        ComponentSave component = ComponentNoAssets(componentName);
        component.AnimationFiles.Add("Anim/Custom.ganx");
        GumProjectSave source = SourceProject();
        source.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
        _gumProject.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
        source.Components.Add(component);

        await _sut.ImportAsync(SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "");

        ComponentSave written = FileManager.XmlDeserialize<ComponentSave>(
            Path.Combine(_projectDir, "Components", $"{componentName}.gucx"));
        written.AnimationFiles.ShouldBe(new[] { $"Components/{componentName}Animations.ganx" });
        component.AnimationFiles.ShouldBe(new[] { "Anim/Custom.ganx" });
    }

    [Fact]
    public async Task ImportAsync_ConvertsJsonAnimationSidecarToXml_WhenDestinationProjectIsXmlFormat()
    {
        // Issue #4182 made the .ganj sidecar importable at all; issue #4595 made it land in the
        // DESTINATION project's format. A .ganj byte-copied into a .gumx project is invisible to
        // the Animations tab, which resolves the sidecar off the open project's format - so the
        // source's JSON is re-serialized as XML here, animations intact.
        string componentName = "AnimatedButton";
        WriteSourceComponent(componentName);
        WriteSourceAnimationSidecar(componentName, isJsonFormat: true, animationName: "Blink");

        ComponentSave component = ComponentNoAssets(componentName);
        GumProjectSave source = SourceProject();
        source.Components.Add(component);

        await _sut.ImportAsync(SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "");

        string destGanjPath = Path.Combine(_projectDir, "Components", $"{componentName}Animations.ganj");
        string destGanxPath = Path.Combine(_projectDir, "Components", $"{componentName}Animations.ganx");
        File.Exists(destGanjPath).ShouldBeFalse();
        File.Exists(destGanxPath).ShouldBeTrue();
        ElementAnimationsSave.Load(destGanxPath).Animations.Single().Name.ShouldBe("Blink");
    }

    [Fact]
    public async Task ImportAsync_ConvertsXmlAnimationSidecarToJson_WhenDestinationProjectIsJsonFormat()
    {
        // The mirror of the test above: a .gumj destination receives .ganj, whatever the source was.
        // A byte-copied .ganx here would be silently ignored by the tool, and a byte-copied XML
        // payload written to a .ganj path would break the runtime's JSON animation loader.
        _gumProject.FullFileName = Path.Combine(_projectDir, "Test.gumj");

        string componentName = "AnimatedButton";
        WriteSourceComponent(componentName);
        WriteSourceAnimationSidecar(componentName, isJsonFormat: false, animationName: "Blink");

        ComponentSave component = ComponentNoAssets(componentName);
        GumProjectSave source = SourceProject();
        source.Components.Add(component);

        await _sut.ImportAsync(SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "");

        string destGanjPath = Path.Combine(_projectDir, "Components", $"{componentName}Animations.ganj");
        string destGanxPath = Path.Combine(_projectDir, "Components", $"{componentName}Animations.ganx");
        File.Exists(destGanxPath).ShouldBeFalse();
        File.Exists(destGanjPath).ShouldBeTrue();
        ElementAnimationsSave.Load(destGanjPath).Animations.Single().Name.ShouldBe("Blink");
    }

    [Fact]
    public async Task ImportAsync_OverwriteResolution_WritesConflictingComponentInDestinationFormat_WhenProjectIsJsonFormat()
    {
        // The Overwrite path is the one GumxImportService writes itself (it bypasses IImportLogic),
        // so the destination extension is its own decision. A .gumj project only ever loads .gucj,
        // so writing .gucx here would silently discard the import (issue #4595).
        _gumProject.FullFileName = Path.Combine(_projectDir, "Test.gumj");
        _importLogic.IsJsonFormat = true;

        string componentName = "JsonDestButton";
        WriteSourceComponent(componentName);

        Directory.CreateDirectory(Path.Combine(_projectDir, "Components"));
        string destJsonPath = Path.Combine(_projectDir, "Components", $"{componentName}.gucj");
        new ComponentSave { Name = componentName }.Save(destJsonPath);

        ComponentSave component = ComponentNoAssets(componentName);
        GumProjectSave source = SourceProject();
        source.Components.Add(component);

        ImportResult result = await _sut.ImportAsync(
            SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "",
            conflictResolution: ConflictResolution.Overwrite);

        // The pre-existing .gucj must have been seen as the conflict, and the overwrite must have
        // landed on it rather than creating a stray .gucx alongside.
        result.ConflictingElements.ShouldBeEmpty();
        File.Exists(Path.Combine(_projectDir, "Components", $"{componentName}.gucx")).ShouldBeFalse();
        File.Exists(destJsonPath).ShouldBeTrue();
    }

    private static ImportSelections SelectionsForComponent(ComponentSave component) => new()
    {
        DirectComponents = new() { component },
        TransitiveComponents = new(),
        DirectScreens = new(),
        Behaviors = new(),
        Standards = new(),
    };

    private void WriteSourceAnimationSidecar(string componentName, bool isJsonFormat, string animationName)
    {
        ElementAnimationsSave animations = new();
        animations.Animations.Add(new AnimationSave { Name = animationName });
        animations.Save(Path.Combine(_sourceDir, "Components",
            componentName + ElementAnimationsSave.GetFileNameSuffix(isJsonFormat)));
    }

    [Fact]
    public async Task ImportAsync_NoConflicts_ConflictingElementsIsEmpty()
    {
        // Arrange — no pre-existing destination files
        string componentName = "CleanButton";
        WriteSourceComponent(componentName);

        ComponentSave component = ComponentNoAssets(componentName);
        GumProjectSave source   = SourceProject();
        source.Components.Add(component);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents     = new() { component },
            TransitiveComponents = new(),
            DirectScreens        = new(),
            Behaviors            = new(),
            Standards            = new(),
        };

        // Act
        ImportResult result = await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "");

        // Assert
        result.ConflictingElements.ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_ScreenConflict_ReturnsConflictingScreenName()
    {
        // Arrange
        string screenName = "GameScreen";

        string destScreenDir = Path.Combine(_projectDir, "Screens");
        Directory.CreateDirectory(destScreenDir);
        File.WriteAllText(
            Path.Combine(destScreenDir, $"{screenName}.{GumProjectSave.ScreenExtension}"),
            "existing");

        WriteSourceScreen(screenName);

        ScreenSave screen      = ScreenNoAssets(screenName);
        GumProjectSave source  = SourceProject();
        source.Screens.Add(screen);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents     = new(),
            TransitiveComponents = new(),
            DirectScreens        = new() { screen },
            Behaviors            = new(),
            Standards            = new(),
        };

        // Act
        ImportResult result = await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "");

        // Assert
        result.ConflictingElements.ShouldContain(screenName);
        _importLogic.ImportedScreenPaths.ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_StandardConflict_StandardIsNotFlaggedAsConflict()
    {
        // Arrange — standards are intentionally overwritten, never flagged as conflicts
        string standardName = "Text";

        // Pre-create the destination standard file
        string destStandardsDir = Path.Combine(_projectDir, "Standards");
        Directory.CreateDirectory(destStandardsDir);
        File.WriteAllText(
            Path.Combine(destStandardsDir, $"{standardName}.{GumProjectSave.StandardExtension}"),
            "existing");

        // Also write the source standard file
        string srcStandardsDir = Path.Combine(_sourceDir, "Standards");
        Directory.CreateDirectory(srcStandardsDir);
        File.WriteAllText(
            Path.Combine(srcStandardsDir, $"{standardName}.{GumProjectSave.StandardExtension}"),
            $"<StandardElementSave><Name>{standardName}</Name></StandardElementSave>");

        StandardElementSave standard = new StandardElementSave
        {
            Name   = standardName,
            States = new() { new StateSave { Name = "Default", Variables = new() } }
        };
        GumProjectSave source = SourceProject();
        source.StandardElements.Add(standard);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents     = new(),
            TransitiveComponents = new(),
            DirectScreens        = new(),
            Behaviors            = new(),
            Standards            = new() { standard },
        };

        // Act
        ImportResult result = await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "");

        // Assert
        result.ConflictingElements.ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_ExistingStandard_IsReplacedWholeBySourceFile_EvenWithSkipResolution()
    {
        // #5340: a selected Standard replaces the destination's file outright. The destination's
        // own values, variables, and categories are gone, and Skip (which protects components,
        // screens, and behaviors) does not apply to Standards.
        string destPath = Path.Combine(_projectDir, "Standards", $"Text.{GumProjectSave.StandardExtension}");
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        StandardElementSave destText = StandardWithFontSize("Text", fontSize: 40);
        destText.States[0].Variables.Add(new VariableSave { Name = "Rotation", Type = "float", Value = 5f, SetsValue = true });
        destText.Categories.Add(new StateSaveCategory { Name = "UserCategory" });
        destText.Save(destPath);

        string sourcePath = Path.Combine(_sourceDir, "Standards", $"Text.{GumProjectSave.StandardExtension}");
        Directory.CreateDirectory(Path.GetDirectoryName(sourcePath)!);
        StandardElementSave sourceText = StandardWithFontSize("Text", fontSize: 18);
        sourceText.Save(sourcePath);

        GumProjectSave source = SourceProject();
        source.StandardElements.Add(sourceText);

        await _sut.ImportAsync(SelectionsForStandard(sourceText), source, _sourceDir, destinationSubfolder: "",
            conflictResolution: ConflictResolution.Skip);

        StandardElementSave written = GumFileSerializer.DeserializeElementSave<StandardElementSave>(File.ReadAllText(destPath), GumProjectSave.NativeVersion)!;
        written.States[0].Variables.Single(v => v.Name == "FontSize").Value.ShouldBe(18);
        written.States[0].Variables.ShouldNotContain(v => v.Name == "Rotation");
        written.Categories.ShouldNotContain(c => c.Name == "UserCategory");
    }

    [Fact]
    public async Task ImportAsync_WritesAStandardInTheDestinationsJsonFormat_WhenTheSourceIsXml()
    {
        // A .gumj project only ever loads .gutj; a .gutx written for it would be silently ignored (#4710).
        _gumProject.FullFileName = Path.Combine(_projectDir, "Test.gumj");
        StandardElementSave standard = WriteSourceStandard("Text");
        GumProjectSave source = SourceProject();
        source.StandardElements.Add(standard);

        await _sut.ImportAsync(SelectionsForStandard(standard), source, _sourceDir, destinationSubfolder: "");

        string destGutj = Path.Combine(_projectDir, "Standards", $"Text.{GumProjectSave.StandardJsonExtension}");
        File.Exists(destGutj).ShouldBeTrue();
        File.Exists(Path.Combine(_projectDir, "Standards", $"Text.{GumProjectSave.StandardExtension}")).ShouldBeFalse();
        ElementReference.DeserializeElement<StandardElementSave>(destGutj, GumProjectSave.NativeVersion).Name.ShouldBe("Text");
    }

    private static StandardElementSave StandardWithFontSize(string name, int fontSize) =>
        new StandardElementSave
        {
            Name = name,
            States = new()
            {
                new StateSave
                {
                    Name = "Default",
                    Variables = new() { new VariableSave { Name = "FontSize", Type = "int", Value = fontSize, SetsValue = true } }
                }
            }
        };

    // ── Standard animations (#5238, #5340) ────────────────────────────────

    [Fact]
    public async Task ImportAsync_StandardAnimations_PointTheStandardsAnimationFilesAtTheDestinationSidecar()
    {
        string standardName = "Text";
        string standardFile = Path.Combine(_sourceDir, "Standards", $"{standardName}.{GumProjectSave.StandardExtension}");
        Directory.CreateDirectory(Path.GetDirectoryName(standardFile)!);
        File.WriteAllText(standardFile, $"<StandardElementSave><Name>{standardName}</Name>" +
            "<AnimationFiles><AnimationFile>Anim/Text.ganx</AnimationFile></AnimationFiles></StandardElementSave>");
        StandardElementSave standard = new StandardElementSave
        {
            Name = standardName,
            States = new() { new StateSave { Name = "Default", Variables = new() } },
            AnimationFiles = new() { "Anim/Text.ganx" },
        };
        ElementAnimationsSave animations = new();
        animations.Animations.Add(new AnimationSave { Name = "Fade" });
        Directory.CreateDirectory(Path.Combine(_sourceDir, "Anim"));
        animations.Save(Path.Combine(_sourceDir, "Anim", "Text.ganx"));

        GumProjectSave source = SourceProject();
        source.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
        _gumProject.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
        source.StandardElements.Add(standard);

        await _sut.ImportAsync(SelectionsForStandard(standard), source, _sourceDir, destinationSubfolder: "");

        StandardElementSave written = FileManager.XmlDeserialize<StandardElementSave>(
            Path.Combine(_projectDir, "Standards", $"{standardName}.{GumProjectSave.StandardExtension}"));
        written.AnimationFiles.ShouldBe(new[] { $"Standards/{standardName}Animations.ganx" });
    }

    [Fact]
    public async Task ImportAsync_StandardAnimations_ReplaceDestinationAnimationsWhole()
    {
        // Importing a standard replaces the destination's standard file whole (#5340), so its
        // animations are replaced whole along with it: no merge, nothing of the destination's kept.
        string standardName = "Text";
        StandardElementSave standard = WriteSourceStandard(standardName);
        WriteAnimationSidecar(_sourceDir, "Standards", standardName, isJsonFormat: false,
            new AnimationSave { Name = "Fade", Loops = false },
            new AnimationSave { Name = "Pulse" });
        WriteAnimationSidecar(_projectDir, "Standards", standardName, isJsonFormat: false,
            new AnimationSave { Name = "Fade", Loops = true },
            new AnimationSave { Name = "DestinationOnly" });

        GumProjectSave source = SourceProject();
        source.StandardElements.Add(standard);

        await _sut.ImportAsync(SelectionsForStandard(standard), source, _sourceDir, destinationSubfolder: "");

        ElementAnimationsSave replaced = ElementAnimationsSave.Load(
            Path.Combine(_projectDir, "Standards", $"{standardName}Animations.ganx"));
        replaced.Animations.Select(a => a.Name).ShouldBe(new[] { "Fade", "Pulse" });
        replaced.Animations[0].Loops.ShouldBeFalse();
    }

    [Fact]
    public async Task ImportAsync_StandardWithoutSourceAnimations_RemovesTheDestinationsAnimations()
    {
        // Replacing whole includes having none: the destination's animations could name states
        // the imported standard no longer has.
        string standardName = "Text";
        StandardElementSave standard = WriteSourceStandard(standardName);
        WriteAnimationSidecar(_projectDir, "Standards", standardName, isJsonFormat: false,
            new AnimationSave { Name = "DestinationOnly" });

        GumProjectSave source = SourceProject();
        source.StandardElements.Add(standard);

        await _sut.ImportAsync(SelectionsForStandard(standard), source, _sourceDir, destinationSubfolder: "");

        File.Exists(Path.Combine(_projectDir, "Standards", $"{standardName}Animations.ganx")).ShouldBeFalse();
    }

    [Fact]
    public async Task ImportAsync_ReadOnlyAnimationFile_IsNeitherReplacedNorRemoved_AndIsReported()
    {
        StandardElementSave text = WriteSourceStandard("Text");
        StandardElementSave sprite = WriteSourceStandard("Sprite");
        WriteAnimationSidecar(_sourceDir, "Standards", "Text", isJsonFormat: false, new AnimationSave { Name = "FromSource" });
        GumProjectSave source = SourceProject();
        source.StandardElements.Add(text);
        source.StandardElements.Add(sprite);
        string[] files = new[] { "Text", "Sprite" }
            .Select(name => Path.Combine(_projectDir, "Standards", name + "Animations.ganx")).ToArray();
        foreach (string name in new[] { "Text", "Sprite" })
        {
            WriteAnimationSidecar(_projectDir, "Standards", name, isJsonFormat: false, new AnimationSave { Name = "Mine" });
        }
        foreach (string file in files)
        {
            File.SetAttributes(file, FileAttributes.ReadOnly);
        }

        ImportResult result;
        try
        {
            result = await _sut.ImportAsync(new ImportSelections { Standards = { text, sprite } }, source, _sourceDir, destinationSubfolder: "");
        }
        finally
        {
            foreach (string file in files)
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }

        result.DescribeSkipped().ShouldBe(new[]
        {
            "Standards/Text animations: \"TextAnimations.ganx\" is read-only, so it was left as it is",
            "Standards/Sprite animations: \"SpriteAnimations.ganx\" is read-only, so it was left as it is",
        });
        foreach (string file in files)
        {
            ElementAnimationsSave.Load(file).Animations.Single().Name.ShouldBe("Mine");
        }
    }

    // An earlier import wrote the element but not its animations (#9529). A file listed under another name is not the
    // element's own sidecar, so nothing is written beside it.
    [Theory]
    [InlineData(null, true)]
    [InlineData("Components/MyButtonAnimations.ganx", true)]
    [InlineData("Anim/Custom.ganx", false)]
    public async Task ImportAsync_UnchangedComponentWithoutItsAnimationFile_GetsIt(string? listedFile, bool isWritten)
    {
        ComponentSave component = ComponentWithWidth("MyButton", 100);
        GumProjectSave source = SourceProject();
        source.Components.Add(component);
        WriteSourceAnimationSidecar("MyButton", isJsonFormat: false, animationName: "Blink");
        if (listedFile != null)
        {
            source.Version = _gumProject.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
            component.AnimationFiles.Add(listedFile);
            Directory.CreateDirectory(Path.Combine(_sourceDir, "Anim"));
            File.Copy(Path.Combine(_sourceDir, "Components", "MyButtonAnimations.ganx"), Path.Combine(_sourceDir, "Anim", "Custom.ganx"));
        }
        Directory.CreateDirectory(Path.Combine(_projectDir, "Components"));
        component.Save(Path.Combine(_projectDir, "Components", "MyButton.gucx"), useCompactFormat: true);
        _gumProject.Components.Add(new ComponentSave { Name = "MyButton" });

        ImportResult result = await _sut.ImportAsync(SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "");

        result.ConflictingElements.ShouldBeEmpty();
        _importLogic.RegisteredComponents.ShouldBeEmpty();
        File.Exists(Path.Combine(_projectDir, "Components", "MyButtonAnimations.ganx")).ShouldBe(isWritten);
    }

    [Fact]
    public async Task ImportAsync_UnchangedComponentWhoseFileNeitherProjectHas_SaysSo()
    {
        ComponentSave component = ComponentWithAsset("MyButton", "gone.png");
        GumProjectSave source = SourceProject();
        source.Components.Add(component);
        Directory.CreateDirectory(Path.Combine(_projectDir, "Components"));
        component.Save(Path.Combine(_projectDir, "Components", "MyButton.gucx"), useCompactFormat: true);
        _gumProject.Components.Add(new ComponentSave { Name = "MyButton" });

        ImportResult result = await _sut.ImportAsync(SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "");

        result.DescribeSkipped().ShouldBe(new[] { "gone.png: file not found" });
    }

    [Fact]
    public async Task ImportAsync_LeavesTheDestinationsStandardAnimationsAlone_WhenToldNotToReplaceThem()
    {
        // Add Forms replaces the project's Standards but has never touched their animations.
        string standardName = "Text";
        StandardElementSave standard = WriteSourceStandard(standardName);
        WriteAnimationSidecar(_sourceDir, "Standards", standardName, isJsonFormat: false,
            new AnimationSave { Name = "FromSource" });
        WriteAnimationSidecar(_projectDir, "Standards", standardName, isJsonFormat: false,
            new AnimationSave { Name = "Mine" });
        GumProjectSave source = SourceProject();
        source.StandardElements.Add(standard);

        await _sut.ImportAsync(SelectionsForStandard(standard), source, _sourceDir, destinationSubfolder: "",
            replaceStandardAnimations: false);

        ElementAnimationsSave.Load(Path.Combine(_projectDir, "Standards", $"{standardName}Animations.ganx"))
            .Animations.Select(a => a.Name).ShouldBe(new[] { "Mine" });
        File.Exists(Path.Combine(_projectDir, "Standards", $"{standardName}.{GumProjectSave.StandardExtension}")).ShouldBeTrue();
    }

    [Fact]
    public async Task ImportAsync_StandardAnimations_WritesSidecarInDestinationFormat_WhenDestinationHasNone()
    {
        string standardName = "Sprite";
        StandardElementSave standard = WriteSourceStandard(standardName);
        WriteAnimationSidecar(_sourceDir, "Standards", standardName, isJsonFormat: true,
            new AnimationSave { Name = "Spin" });

        GumProjectSave source = SourceProject();
        source.StandardElements.Add(standard);

        await _sut.ImportAsync(SelectionsForStandard(standard), source, _sourceDir, destinationSubfolder: "");

        string destPath = Path.Combine(_projectDir, "Standards", $"{standardName}Animations.ganx");
        ElementAnimationsSave.Load(destPath).Animations.Single().Name.ShouldBe("Spin");
    }

    [Fact]
    public async Task ImportAsync_SkipResolution_ConflictingComponentAnimationsLeftUntouched()
    {
        // Skip leaves the conflicting component alone, so its animation sidecar must stay too.
        string componentName = "ExistingButton";
        string destComponentDir = Path.Combine(_projectDir, "Components");
        Directory.CreateDirectory(destComponentDir);
        File.WriteAllText(
            Path.Combine(destComponentDir, $"{componentName}.{GumProjectSave.ComponentExtension}"),
            "<ComponentSave><Name>ExistingButton</Name></ComponentSave>");
        WriteAnimationSidecar(_projectDir, "Components", componentName, isJsonFormat: false,
            new AnimationSave { Name = "Original" });

        WriteSourceComponent(componentName);
        WriteSourceAnimationSidecar(componentName, isJsonFormat: false, animationName: "Incoming");
        ComponentSave component = ComponentNoAssets(componentName);
        GumProjectSave source = SourceProject();
        source.Components.Add(component);

        await _sut.ImportAsync(SelectionsForComponent(component), source, _sourceDir, destinationSubfolder: "",
            conflictResolution: ConflictResolution.Skip);

        ElementAnimationsSave.Load(Path.Combine(destComponentDir, $"{componentName}Animations.ganx"))
            .Animations.Single().Name.ShouldBe("Original");
    }

    // ── version gate (#5977) ──────────────────────────────────────────────

    [Fact]
    public async Task ImportAsync_SourceNewerThanDestination_RejectsAndWritesNothing()
    {
        _gumProject.Version = (int)GumProjectSave.GumxVersions.ShapeVariableExpansion;
        StandardElementSave sprite = WriteSourceStandard("Sprite");
        sprite.States[0].Variables.Add(new VariableSave { Name = "ColorOperation", Type = "ColorOperation", Value = "Modulate", SetsValue = true });
        GumProjectSave source = SourceProject();
        source.Version = (int)GumProjectSave.GumxVersions.ColorOperationExpansion;
        source.StandardElements.Add(sprite);

        ImportResult result = await _sut.ImportAsync(SelectionsForStandard(sprite), source, _sourceDir, destinationSubfolder: "");

        result.VersionRejection.ShouldNotBeNull();
        File.Exists(Path.Combine(_projectDir, "Standards", $"Sprite.{GumProjectSave.StandardExtension}")).ShouldBeFalse();
        _gumProject.Version.ShouldBe((int)GumProjectSave.GumxVersions.ShapeVariableExpansion);
    }

    [Fact]
    public async Task ImportAsync_SourceOlderThanDestination_Imports()
    {
        _gumProject.Version = (int)GumProjectSave.GumxVersions.ColorOperationExpansion;
        StandardElementSave sprite = WriteSourceStandard("Sprite");
        GumProjectSave source = SourceProject();
        source.Version = (int)GumProjectSave.GumxVersions.ShapeVariableExpansion;
        source.StandardElements.Add(sprite);

        ImportResult result = await _sut.ImportAsync(SelectionsForStandard(sprite), source, _sourceDir, destinationSubfolder: "");

        result.VersionRejection.ShouldBeNull();
        File.Exists(Path.Combine(_projectDir, "Standards", $"Sprite.{GumProjectSave.StandardExtension}")).ShouldBeTrue();
    }

    private StandardElementSave WriteSourceStandard(string name)
    {
        string file = Path.Combine(_sourceDir, "Standards", $"{name}.{GumProjectSave.StandardExtension}");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, $"<StandardElementSave><Name>{name}</Name></StandardElementSave>");
        return new StandardElementSave
        {
            Name = name,
            States = new() { new StateSave { Name = "Default", Variables = new() } }
        };
    }

    private static void WriteAnimationSidecar(string rootDir, string subfolder, string elementName,
        bool isJsonFormat, params AnimationSave[] animations)
    {
        ElementAnimationsSave save = new();
        save.Animations.AddRange(animations);
        string path = Path.Combine(rootDir, subfolder, elementName + ElementAnimationsSave.GetFileNameSuffix(isJsonFormat));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        save.Save(path);
    }

    private static ImportSelections SelectionsForStandard(StandardElementSave standard) => new()
    {
        DirectComponents = new(),
        TransitiveComponents = new(),
        DirectScreens = new(),
        Behaviors = new(),
        Standards = new() { standard },
    };

    // ── asset gating ──────────────────────────────────────────────────────

    [Fact]
    public async Task ImportAsync_AssetMissing_ElementIsSkippedAndNotWritten()
    {
        // Arrange
        string componentName  = "SpriteButton";
        string missingAsset   = "images/button.png";

        WriteSourceComponent(componentName);
        // Deliberately do NOT create the asset file in _sourceDir

        ComponentSave component = ComponentWithAsset(componentName, missingAsset);
        GumProjectSave source   = SourceProject();
        source.Components.Add(component);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents     = new() { component },
            TransitiveComponents = new(),
            DirectScreens        = new(),
            Behaviors            = new(),
            Standards            = new(),
        };

        // Act
        ImportResult result = await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "");

        // Assert
        result.SkippedElements.ShouldContain(componentName);
        result.ConflictingElements.ShouldBeEmpty();
        _importLogic.ImportedComponentPaths.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("fonts/Hero.ttf")]
    [InlineData("fonts/Hero.otf")]
    [InlineData("fonts/Hero.ttc")]
    [InlineData("fonts/Hero.woff")]
    public async Task ImportAsync_FontAssetMissing_ElementIsSkippedForEveryFontFormat(string missingFont)
    {
        // A font file is an asset like a texture: when the source project lacks it, the element is
        // skipped instead of being imported pointing at a file that is not there.
        string componentName = "FontLabel";
        WriteSourceComponent(componentName);
        ComponentSave component = ComponentWithAsset(componentName, missingFont);
        GumProjectSave source = SourceProject();
        source.Components.Add(component);
        ImportSelections selections = new ImportSelections
        {
            DirectComponents     = new() { component },
            TransitiveComponents = new(),
            DirectScreens        = new(),
            Behaviors            = new(),
            Standards            = new(),
        };

        ImportResult result = await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "");

        result.SkippedElements.ShouldContain(componentName);
        _importLogic.ImportedComponentPaths.ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_AssetPresent_ElementIsImportedAndNotSkipped()
    {
        // Arrange
        string componentName  = "SpriteButton";
        string assetRelPath   = "images/button.png";

        WriteSourceComponent(componentName);

        // Create the asset file in the source directory
        string assetDir  = Path.Combine(_sourceDir, "images");
        Directory.CreateDirectory(assetDir);
        File.WriteAllBytes(Path.Combine(assetDir, "button.png"), new byte[] { 1, 2, 3 });

        ComponentSave component = ComponentWithAsset(componentName, assetRelPath);
        GumProjectSave source   = SourceProject();
        source.Components.Add(component);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents     = new() { component },
            TransitiveComponents = new(),
            DirectScreens        = new(),
            Behaviors            = new(),
            Standards            = new(),
        };

        // Act
        ImportResult result = await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "");

        // Assert
        result.SkippedElements.ShouldBeEmpty();
        result.ConflictingElements.ShouldBeEmpty();
        _importLogic.ImportedComponentPaths.ShouldNotBeEmpty();
    }

    // ── conflict resolution: Skip ─────────────────────────────────────────

    [Fact]
    public async Task ImportAsync_SkipResolution_ConflictingComponentLeftUntouched_NonConflictingImported()
    {
        // Arrange — one conflicting component (already on disk), one new
        string conflictingName = "ExistingButton";
        string newName = "NewButton";

        string destComponentDir = Path.Combine(_projectDir, "Components");
        Directory.CreateDirectory(destComponentDir);
        string conflictingDestPath = Path.Combine(destComponentDir, $"{conflictingName}.{GumProjectSave.ComponentExtension}");
        const string originalContent = "<ComponentSave><Name>ExistingButton</Name><Marker>original</Marker></ComponentSave>";
        File.WriteAllText(conflictingDestPath, originalContent);

        WriteSourceComponent(conflictingName);
        WriteSourceComponent(newName);

        ComponentSave conflictingComponent = ComponentNoAssets(conflictingName);
        ComponentSave newComponent = ComponentNoAssets(newName);
        GumProjectSave source = SourceProject();
        source.Components.Add(conflictingComponent);
        source.Components.Add(newComponent);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new() { conflictingComponent, newComponent },
            TransitiveComponents = new(),
            DirectScreens = new(),
            Behaviors = new(),
            Standards = new(),
        };

        // Act
        ImportResult result = await _sut.ImportAsync(
            selections, source, _sourceDir, destinationSubfolder: "",
            conflictResolution: ConflictResolution.Skip);

        // Assert — conflicting file unchanged on disk, new file written, no cancellation
        result.ConflictingElements.ShouldBeEmpty();
        File.ReadAllText(conflictingDestPath).ShouldBe(originalContent);

        string newDestPath = Path.Combine(destComponentDir, $"{newName}.{GumProjectSave.ComponentExtension}");
        File.Exists(newDestPath).ShouldBeTrue();

        // ImportLogic was called only for the new component
        _importLogic.ImportedComponentPaths.Count.ShouldBe(1);
        _importLogic.ImportedComponentPaths[0].ShouldEndWith($"{newName}.{GumProjectSave.ComponentExtension}");
    }

    [Fact]
    public async Task ImportAsync_SkipResolution_ConflictingBehavior_NotWritten()
    {
        // Arrange
        string conflictingName = "ExistingBehavior";

        string destBehaviorDir = Path.Combine(_projectDir, "Behaviors");
        Directory.CreateDirectory(destBehaviorDir);
        string destPath = Path.Combine(destBehaviorDir, $"{conflictingName}.{BehaviorReference.Extension}");
        const string originalContent = "<BehaviorSave><Name>ExistingBehavior</Name><Marker>original</Marker></BehaviorSave>";
        File.WriteAllText(destPath, originalContent);
        _gumProject.Behaviors.Add(new BehaviorSave { Name = conflictingName });

        WriteSourceBehavior(conflictingName);

        BehaviorSave behavior = new BehaviorSave { Name = conflictingName };
        GumProjectSave source = SourceProject();
        source.Behaviors.Add(behavior);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new(),
            TransitiveComponents = new(),
            DirectScreens = new(),
            Behaviors = new() { behavior },
            Standards = new(),
        };

        // Act
        ImportResult result = await _sut.ImportAsync(
            selections, source, _sourceDir, destinationSubfolder: "",
            conflictResolution: ConflictResolution.Skip);

        // Assert
        result.ConflictingElements.ShouldBeEmpty();
        File.ReadAllText(destPath).ShouldBe(originalContent);
        _importLogic.ImportedBehaviorPaths.ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_OverwriteResolution_ConflictingBehavior_AddsItsNewStatesToImplementingComponents()
    {
        string destPath = Path.Combine(_projectDir, "Behaviors", "ToggleBehavior.behx");
        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
        BehaviorSave oldBehavior = BehaviorWithStates("ToggleBehavior", "ToggleCategory", "On");
        oldBehavior.Save(destPath, useCompactFormat: true);
        _gumProject.Behaviors.Add(oldBehavior);
        _gumProject.BehaviorReferences.Add(new BehaviorReference { Name = "ToggleBehavior" });
        ComponentSave implementer = ComponentNoAssets("MyToggle");
        implementer.Behaviors.Add(new ElementBehaviorReference { BehaviorName = "ToggleBehavior" });
        StateSaveCategory implementerCategory = new StateSaveCategory { Name = "ToggleCategory" };
        implementerCategory.States.Add(new StateSave { Name = "On", ParentContainer = implementer });
        implementer.Categories.Add(implementerCategory);
        implementer.DefaultState!.SetValue("Width", 10f, "float");
        implementerCategory.States[0].SetValue("Width", 200f, "float");
        _gumProject.Components.Add(implementer);

        BehaviorSave newBehavior = BehaviorWithStates("ToggleBehavior", "ToggleCategory", "On", "Off");
        newBehavior.Save(Path.Combine(_sourceDir, "Behaviors", "ToggleBehavior.behx"), useCompactFormat: true);
        GumProjectSave source = SourceProject();
        source.Behaviors.Add(newBehavior);
        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new(),
            TransitiveComponents = new(),
            DirectScreens = new(),
            Behaviors = new() { newBehavior },
            Standards = new(),
        };

        await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "",
            conflictResolution: ConflictResolution.Overwrite);

        implementerCategory.States.Select(s => s.Name).ShouldBe(new[] { "On", "Off" });
        implementerCategory.States[1].GetValue("Width").ShouldBe(10f);
        _fileCommands.SavedElements.ShouldContain(implementer);
    }

    private static BehaviorSave BehaviorWithStates(string name, string categoryName, params string[] stateNames)
    {
        StateSaveCategory category = new StateSaveCategory { Name = categoryName };
        foreach (string stateName in stateNames)
        {
            category.States.Add(new StateSave { Name = stateName });
        }
        BehaviorSave behavior = new BehaviorSave { Name = name };
        behavior.Categories.Add(category);
        return behavior;
    }

    [Fact]
    public async Task ImportAsync_Behavior_ShouldFetchFromSourcePath_WhenSourceReferenceLinksOutsideBehaviorsFolder()
    {
        // Arrange: the source project's own Behaviors folder does NOT contain this file - it
        // lives in a sibling directory instead, linked via the source reference's SourcePath
        // (mirrors how FormsTemplate/Bubblegum link out to a shared Behaviors location).
        string sharedDir = Path.Combine(Path.GetDirectoryName(_sourceDir)!, "GumSharedBehaviors_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(sharedDir);
        // A real BehaviorSave field carries the marker: the import re-serializes into the
        // destination project's own format rather than byte-copying (issue #4595), so only
        // round-trippable content survives.
        new BehaviorSave { Name = "LinkedBehavior", DefaultImplementation = "Shared/Linked" }
            .Save(Path.Combine(sharedDir, "LinkedBehavior.behx"));

        try
        {
            BehaviorSave behavior = new BehaviorSave { Name = "LinkedBehavior" };
            GumProjectSave source = SourceProject();
            source.Behaviors.Add(behavior);
            source.BehaviorReferences.Add(new BehaviorReference
            {
                Name = "LinkedBehavior",
                SourcePath = "../" + Path.GetFileName(sharedDir) + "/LinkedBehavior.behx"
            });

            ImportSelections selections = new ImportSelections
            {
                DirectComponents = new(),
                TransitiveComponents = new(),
                DirectScreens = new(),
                Behaviors = new() { behavior },
                Standards = new(),
            };

            // Act
            ImportResult result = await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "");

            // Assert
            string destPath = Path.Combine(_projectDir, "Behaviors", "LinkedBehavior.behx");
            File.Exists(destPath).ShouldBeTrue();
            BehaviorSave imported = BehaviorReference.DeserializeBehavior(destPath, GumProjectSave.NativeVersion);
            imported.Name.ShouldBe("LinkedBehavior");
            imported.DefaultImplementation.ShouldBe("Shared/Linked");
            _importLogic.ImportedBehaviorPaths.ShouldContain(destPath);
        }
        finally
        {
            Directory.Delete(sharedDir, recursive: true);
        }
    }

    // ── conflict resolution: Overwrite ────────────────────────────────────

    [Fact]
    public async Task ImportAsync_OverwriteResolution_ConflictingComponent_FileReplaced()
    {
        // On Overwrite the existing destination file is replaced with a serialization of the
        // in-memory source ComponentSave. ImportLogic is NOT called because the element is
        // already in the project — the post-import save+reload picks up the new content.
        // We use BaseType as a sentinel: the source has BaseType "Sentinel", the pre-existing
        // file does not, so we can confirm the source replaced the destination.
        string componentName = "Button";

        string destComponentDir = Path.Combine(_projectDir, "Components");
        Directory.CreateDirectory(destComponentDir);
        string destPath = Path.Combine(destComponentDir, $"{componentName}.{GumProjectSave.ComponentExtension}");
        File.WriteAllText(destPath, "<ComponentSave><Name>Button</Name><BaseType>Original</BaseType></ComponentSave>");
        _gumProject.Components.Add(new ComponentSave { Name = componentName });

        ComponentSave component = ComponentWithBaseType(componentName, baseType: "Sentinel");
        GumProjectSave source = SourceProject();
        source.Components.Add(component);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new() { component },
            TransitiveComponents = new(),
            DirectScreens = new(),
            Behaviors = new(),
            Standards = new(),
        };

        ImportResult result = await _sut.ImportAsync(
            selections, source, _sourceDir, destinationSubfolder: "",
            conflictResolution: ConflictResolution.Overwrite);

        result.ConflictingElements.ShouldBeEmpty();
        string writtenContent = File.ReadAllText(destPath);
        writtenContent.ShouldContain("Sentinel");
        writtenContent.ShouldNotContain("Original");
        _importLogic.ImportedComponentPaths.ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_OverwriteResolution_ConflictingBehavior_FileReplaced()
    {
        // Arrange
        string behaviorName = "Clickable";

        string destBehaviorDir = Path.Combine(_projectDir, "Behaviors");
        Directory.CreateDirectory(destBehaviorDir);
        string destPath = Path.Combine(destBehaviorDir, $"{behaviorName}.{BehaviorReference.Extension}");
        new BehaviorSave { Name = behaviorName, DefaultImplementation = "Original" }.Save(destPath);
        _gumProject.Behaviors.Add(new BehaviorSave { Name = behaviorName });

        string srcDir = Path.Combine(_sourceDir, "Behaviors");
        Directory.CreateDirectory(srcDir);
        new BehaviorSave { Name = behaviorName, DefaultImplementation = "Updated" }
            .Save(Path.Combine(srcDir, $"{behaviorName}.{BehaviorReference.Extension}"));

        BehaviorSave behavior = new BehaviorSave { Name = behaviorName };
        GumProjectSave source = SourceProject();
        source.Behaviors.Add(behavior);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new(),
            TransitiveComponents = new(),
            DirectScreens = new(),
            Behaviors = new() { behavior },
            Standards = new(),
        };

        // Act
        ImportResult result = await _sut.ImportAsync(
            selections, source, _sourceDir, destinationSubfolder: "",
            conflictResolution: ConflictResolution.Overwrite);

        // Assert
        result.ConflictingElements.ShouldBeEmpty();
        BehaviorReference.DeserializeBehavior(destPath, GumProjectSave.NativeVersion)
            .DefaultImplementation.ShouldBe("Updated");
        _importLogic.ImportedBehaviorPaths.ShouldBeEmpty();
    }

    [Fact]
    public async Task ImportAsync_OverwriteResolution_NonConflictingComponent_StillRegisteredViaImportLogic()
    {
        // A NEW (non-conflicting) component must still be registered via IImportLogic, even when
        // the resolution is Overwrite — Overwrite only changes the path for already-existing files.
        string newName = "NewButton";
        WriteSourceComponent(newName);

        ComponentSave newComponent = ComponentNoAssets(newName);
        GumProjectSave source = SourceProject();
        source.Components.Add(newComponent);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new() { newComponent },
            TransitiveComponents = new(),
            DirectScreens = new(),
            Behaviors = new(),
            Standards = new(),
        };

        // Act
        ImportResult result = await _sut.ImportAsync(
            selections, source, _sourceDir, destinationSubfolder: "",
            conflictResolution: ConflictResolution.Overwrite);

        // Assert
        result.ConflictingElements.ShouldBeEmpty();
        _importLogic.ImportedComponentPaths.Count.ShouldBe(1);
    }

    [Fact]
    public async Task ImportAsync_DefaultResolutionStillCancelsOnConflict()
    {
        // Regression: omitting the conflictResolution parameter must preserve the legacy
        // "cancel and report" behavior expected by existing callers.
        string componentName = "MyButton";

        string destComponentDir = Path.Combine(_projectDir, "Components");
        Directory.CreateDirectory(destComponentDir);
        File.WriteAllText(
            Path.Combine(destComponentDir, $"{componentName}.{GumProjectSave.ComponentExtension}"),
            "existing");

        WriteSourceComponent(componentName);
        ComponentSave component = ComponentNoAssets(componentName);
        GumProjectSave source = SourceProject();
        source.Components.Add(component);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new() { component },
            TransitiveComponents = new(),
            DirectScreens = new(),
            Behaviors = new(),
            Standards = new(),
        };

        // Act — no conflictResolution argument
        ImportResult result = await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "");

        // Assert
        result.ConflictingElements.ShouldContain(componentName);
        _importLogic.ImportedComponentPaths.ShouldBeEmpty();
    }

    // ── variable reference remapping (issue #2839) ────────────────────────
    //
    // Tests assert against the final on-disk file the real ImportLogic pipeline produces — the
    // FakeImportLogic in this file serializes the in-memory ComponentSave through
    // ElementSave.Save (same code path the production TryAutoSaveElement uses), so we exercise
    // the deserialize-resave race that caused the original bug.

    [Fact]
    public async Task ImportAsync_WithSubfolder_RewritesVariableReferenceRightHandSideToRemappedName()
    {
        // Issue #2839: when importing components into a subfolder, the right-hand side of
        // VariableReferences entries that point at other simultaneously-imported components
        // must be updated to reflect the new subfolder location.
        string subfolder = "Theme";

        ComponentSave a = ComponentWithVariableReference("A", "Red = Components/Styles.Primary.Red");
        ComponentSave styles = ComponentNoAssets("Styles");
        GumProjectSave source = SourceProject();
        source.Components.Add(a);
        source.Components.Add(styles);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new() { a, styles },
            TransitiveComponents = new(),
            DirectScreens = new(),
            Behaviors = new(),
            Standards = new(),
        };

        ImportResult result = await _sut.ImportAsync(
            selections, source, _sourceDir, destinationSubfolder: subfolder);

        result.ConflictingElements.ShouldBeEmpty();
        string aDestPath = Path.Combine(
            _projectDir, "Components", subfolder, $"A.{GumProjectSave.ComponentExtension}");
        string writtenContent = File.ReadAllText(aDestPath);
        writtenContent.ShouldContain("Red = Components/Theme/Styles.Primary.Red");
        writtenContent.ShouldNotContain("Red = Components/Styles.Primary.Red");
    }

    /// <summary>The source's effective default (its project may override the file) follows its component into the subfolder (#9469).</summary>
    [Fact]
    public async Task ImportAsync_WithSubfolder_PointsABehaviorsDefaultAtTheRemappedComponent_AndReimportIsNoConflict()
    {
        WriteSourceBehavior("ToggleBehavior");
        ComponentSave toggle = ComponentNoAssets("Toggle");
        BehaviorSave behavior = new BehaviorSave { Name = "ToggleBehavior", DefaultImplementation = "Toggle" };
        GumProjectSave source = SourceProject();
        source.Components.Add(toggle);
        source.BehaviorReferences.Add(new BehaviorReference { Name = "ToggleBehavior", DefaultImplementationOverride = "Toggle" });
        source.Behaviors.Add(behavior);
        ImportSelections selections = new ImportSelections { DirectComponents = new() { toggle }, Behaviors = new() { behavior } };

        await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "Theme");

        BehaviorReference.DeserializeBehavior(Path.Combine(_projectDir, "Behaviors", "ToggleBehavior.behx"), GumProjectSave.NativeVersion)
            .DefaultImplementation.ShouldBe("Theme/Toggle");
        ImportResult again = await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: "Theme");
        again.ConflictingElements.ShouldNotContain("ToggleBehavior");
    }

    [Fact]
    public async Task ImportAsync_WithSubfolder_RewritesScreenVariableReferenceToRemappedScreenName()
    {
        // Screen analogue: a Screen with a VariableReferences entry pointing at another
        // simultaneously-imported Screen must have its qualified prefix (Screens/Other →
        // Screens/Subfolder/Other) rewritten on import.
        string subfolder = "Levels";

        ScreenSave main = ScreenWithVariableReference("MainScreen", "Title = Screens/OtherScreen.HeaderText.Value");
        ScreenSave other = ScreenNoAssets("OtherScreen");
        GumProjectSave source = SourceProject();
        source.Screens.Add(main);
        source.Screens.Add(other);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new(),
            TransitiveComponents = new(),
            DirectScreens = new() { main, other },
            Behaviors = new(),
            Standards = new(),
        };

        ImportResult result = await _sut.ImportAsync(
            selections, source, _sourceDir, destinationSubfolder: subfolder);

        result.ConflictingElements.ShouldBeEmpty();
        string mainDestPath = Path.Combine(
            _projectDir, "Screens", subfolder, $"MainScreen.{GumProjectSave.ScreenExtension}");
        string writtenContent = File.ReadAllText(mainDestPath);
        writtenContent.ShouldContain("Title = Screens/Levels/OtherScreen.HeaderText.Value");
        writtenContent.ShouldNotContain("Title = Screens/OtherScreen.HeaderText.Value");
    }

    [Fact]
    public async Task ImportAsync_WithSubfolder_RewritesBaseTypeReferenceToRemappedComponent()
    {
        // The element's BaseType points at another imported component; under subfolder import,
        // the BaseType must be rewritten to the new qualified location.
        string subfolder = "Theme";

        ComponentSave derived = ComponentWithBaseType("RedButton", baseType: "Button");
        ComponentSave baseComponent = ComponentNoAssets("Button");
        GumProjectSave source = SourceProject();
        source.Components.Add(derived);
        source.Components.Add(baseComponent);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new() { derived, baseComponent },
            TransitiveComponents = new(),
            DirectScreens = new(),
            Behaviors = new(),
            Standards = new(),
        };

        ImportResult result = await _sut.ImportAsync(
            selections, source, _sourceDir, destinationSubfolder: subfolder);

        result.ConflictingElements.ShouldBeEmpty();
        ComponentSave registered = _importLogic.RegisteredComponents
            .Where(c => c.Name == $"{subfolder}/RedButton").ShouldHaveSingleItem();
        registered.BaseType.ShouldBe($"{subfolder}/Button");
    }

    [Fact]
    public async Task ImportAsync_NoSubfolder_LeavesVariableReferencesUnchanged()
    {
        // Regression guard: when destinationSubfolder is empty, qualifiedNameMap is empty
        // and the right-hand side of VariableReferences must pass through untouched.
        const string originalReference = "Red = Components/Styles.Primary.Red";

        ComponentSave a = ComponentWithVariableReference("A", originalReference);
        ComponentSave styles = ComponentNoAssets("Styles");
        GumProjectSave source = SourceProject();
        source.Components.Add(a);
        source.Components.Add(styles);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new() { a, styles },
            TransitiveComponents = new(),
            DirectScreens = new(),
            Behaviors = new(),
            Standards = new(),
        };

        ImportResult result = await _sut.ImportAsync(
            selections, source, _sourceDir, destinationSubfolder: "");

        result.ConflictingElements.ShouldBeEmpty();
        string aDestPath = Path.Combine(_projectDir, "Components", $"A.{GumProjectSave.ComponentExtension}");
        string writtenContent = File.ReadAllText(aDestPath);
        writtenContent.ShouldContain(originalReference);
    }

    [Fact]
    public async Task ImportAsync_WithSubfolder_LeavesReferenceToNonImportedElementUnchanged()
    {
        // If the right-hand side points at an element NOT being imported, the qualified prefix
        // must be preserved so it resolves against the destination project's existing element.
        const string externalReference = "Red = Components/ExternalStyles.Primary.Red";
        string subfolder = "Theme";

        ComponentSave a = ComponentWithVariableReference("A", externalReference);
        GumProjectSave source = SourceProject();
        source.Components.Add(a);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new() { a },
            TransitiveComponents = new(),
            DirectScreens = new(),
            Behaviors = new(),
            Standards = new(),
        };

        ImportResult result = await _sut.ImportAsync(
            selections, source, _sourceDir, destinationSubfolder: subfolder);

        result.ConflictingElements.ShouldBeEmpty();
        string aDestPath = Path.Combine(
            _projectDir, "Components", subfolder, $"A.{GumProjectSave.ComponentExtension}");
        string writtenContent = File.ReadAllText(aDestPath);
        writtenContent.ShouldContain(externalReference);
    }

    [Fact]
    public async Task ImportAsync_WithSubfolder_DoesNotMutateSourceComponent()
    {
        // The source ComponentSave in selections (which is the live model held by the source
        // GumProjectSave) must NOT be mutated by the import — the import preview dialog may
        // still reference it after the import completes. We achieve this by cloning the source
        // before mutating; this test pins that invariant.
        string subfolder = "Theme";
        const string originalReference = "Red = Components/Styles.Primary.Red";

        ComponentSave a = ComponentWithVariableReference("A", originalReference);
        ComponentSave styles = ComponentNoAssets("Styles");
        GumProjectSave source = SourceProject();
        source.Components.Add(a);
        source.Components.Add(styles);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new() { a, styles },
            TransitiveComponents = new(),
            DirectScreens = new(),
            Behaviors = new(),
            Standards = new(),
        };

        await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: subfolder);

        // Source side: name, reference, and reference target are all original.
        a.Name.ShouldBe("A");
        VariableListSave aRefs = a.DefaultState.VariableLists
            .Where(l => l.GetRootName() == "VariableReferences").ShouldHaveSingleItem();
        aRefs.ValueAsIList[0].ShouldBe(originalReference);
    }

    [Fact]
    public async Task ImportAsync_WithSubfolder_WrittenFileRoundTripsToCorrectInMemoryReference()
    {
        // End-to-end protection: load the on-disk file back through the same serializer
        // production uses (ElementReference.DeserializeElement) and assert the in-memory
        // VariableReferences list carries the rewritten right-hand side. Defends against
        // serializer quirks that could store the string differently than expected.
        string subfolder = "Theme";

        ComponentSave a = ComponentWithVariableReference("A", "Red = Components/Styles.Primary.Red");
        ComponentSave styles = ComponentNoAssets("Styles");
        GumProjectSave source = SourceProject();
        source.Components.Add(a);
        source.Components.Add(styles);

        ImportSelections selections = new ImportSelections
        {
            DirectComponents = new() { a, styles },
            TransitiveComponents = new(),
            DirectScreens = new(),
            Behaviors = new(),
            Standards = new(),
        };

        await _sut.ImportAsync(selections, source, _sourceDir, destinationSubfolder: subfolder);

        string aDestPath = Path.Combine(
            _projectDir, "Components", subfolder, $"A.{GumProjectSave.ComponentExtension}");
        ComponentSave reloaded = ElementReference.DeserializeElement<ComponentSave>(
            aDestPath, GumProjectSave.NativeVersion);

        reloaded.Name.ShouldBe($"{subfolder}/A");
        VariableListSave reloadedRefs = reloaded.DefaultState.VariableLists
            .Where(l => l.GetRootName() == "VariableReferences").ShouldHaveSingleItem();
        reloadedRefs.ValueAsIList[0].ShouldBe("Red = Components/Theme/Styles.Primary.Red");
    }

    // ── test doubles ──────────────────────────────────────────────────────

    /// <summary>
    /// Test double that mimics the real ImportLogic's serialize-to-disk behavior. The earlier
    /// version of this fake just recorded the FilePath and returned an empty ComponentSave,
    /// which hid the bug that motivated the GumxImportService refactor: real ImportLogic
    /// deserializes the just-written file and TryAutoSaveElement immediately re-serializes
    /// the in-memory model back to disk, so any XML-string rewrites done by GumxImportService
    /// were silently overwritten. Tests must assert on the final on-disk file.
    /// </summary>
    private class FakeImportLogic : IImportLogic
    {
        private readonly string _projectDir;
        private readonly List<ComponentSave> _registeredComponents = new();
        private readonly List<ScreenSave> _registeredScreens = new();

        public FakeImportLogic(string projectDir) { _projectDir = projectDir; }

        /// <summary>
        /// The real ImportLogic saves through IFileCommands, which resolves the extension off the
        /// open project's format. Mirror that here so a .gumj-destination test sees .gucj/.gusj,
        /// as it would in the tool (issue #4595).
        /// </summary>
        public bool IsJsonFormat { get; set; }

        private string ExtensionFor(string xmlExtension) =>
            IsJsonFormat ? xmlExtension.Substring(0, xmlExtension.Length - 1) + "j" : xmlExtension;

        public List<string> ImportedComponentPaths { get; } = new();
        public List<string> ImportedScreenPaths    { get; } = new();
        public List<string> ImportedBehaviorPaths  { get; } = new();

        /// <summary>Components registered via the in-memory overload, in import order.</summary>
        public IReadOnlyList<ComponentSave> RegisteredComponents => _registeredComponents;
        public IReadOnlyList<ScreenSave>    RegisteredScreens    => _registeredScreens;

        public ComponentSave? ImportComponent(FilePath filePath, string? desiredDirectory = null, bool saveProject = true)
        {
            ImportedComponentPaths.Add(filePath.FullPath);
            return new ComponentSave();
        }

        public ComponentSave? ImportComponent(ComponentSave component, bool saveProject = true)
        {
            _registeredComponents.Add(component);
            string destPath = Path.Combine(
                _projectDir, "Components", $"{component.Name}.{ExtensionFor(GumProjectSave.ComponentExtension)}");
            Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
            component.Save(destPath, useCompactFormat: true);
            ImportedComponentPaths.Add(destPath);
            return component;
        }

        public ScreenSave? ImportScreen(FilePath filePath, string? desiredDirectory = null, bool saveProject = true)
        {
            ImportedScreenPaths.Add(filePath.FullPath);
            return new ScreenSave();
        }

        public ScreenSave? ImportScreen(ScreenSave screen, bool saveProject = true)
        {
            _registeredScreens.Add(screen);
            string destPath = Path.Combine(
                _projectDir, "Screens", $"{screen.Name}.{ExtensionFor(GumProjectSave.ScreenExtension)}");
            Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);
            screen.Save(destPath, useCompactFormat: true);
            ImportedScreenPaths.Add(destPath);
            return screen;
        }

        public BehaviorSave ImportBehavior(FilePath filePath, string? desiredDirectory = null, bool saveProject = false)
        {
            ImportedBehaviorPaths.Add(filePath.FullPath);
            return new BehaviorSave();
        }
    }

    private class FakeProjectState : IProjectState
    {
        public FakeProjectState(string projectDirectory, GumProjectSave gumProjectSave)
        {
            ProjectDirectory = projectDirectory.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            GumProjectSave   = gumProjectSave;
        }

        public GumProjectSave  GumProjectSave  { get; }
        public bool EffectiveUseStandardsPalette => true;
        public byte OutlineColorR => 255;
        public byte OutlineColorG => 255;
        public byte OutlineColorB => 255;
        public string? ProjectDirectory { get; }
        public FilePath ComponentFilePath => new FilePath(Path.Combine(ProjectDirectory!, "Components"));
        public FilePath ScreenFilePath    => new FilePath(Path.Combine(ProjectDirectory!, "Screens"));
        public FilePath BehaviorFilePath  => new FilePath(Path.Combine(ProjectDirectory!, "Behaviors"));
        public bool NeedsToSaveProject    => false;
    }

    private class FakeFileCommands : IFileCommands
    {
        // CS0067: event is never raised — this fake only satisfies the IFileCommands contract;
        // tests in this file don't exercise localization loading.
#pragma warning disable CS0067
        public event Action? LocalizationLoaded;
#pragma warning restore CS0067
        public FilePath? ProjectDirectory => null;

        public int SaveProjectCallCount { get; private set; }

        public bool SaveSucceeds { get; set; }

        public bool TryAutoSaveProject(bool forceSaveContainedElements = false)
        {
            SaveProjectCallCount++;
            return SaveSucceeds;
        }
        public bool ThrowOnLoadProject { get; set; }
        public Task ReloadSavedProjectAsync() => Task.CompletedTask;
        public Task LoadProjectAsync(string fileName) =>
            ThrowOnLoadProject ? Task.FromException(new IOException("disk error")) : Task.CompletedTask;
        public void DeleteDirectory(FilePath filePath) { }
        public void ClearDirectoryContents(FilePath filePath) { }
        public void MoveToRecycleBin(FilePath filePath) { }
        public void MoveToRecycleBin(IReadOnlyList<FilePath> filePaths) { }
        public System.IDisposable RecordRecyclesForUndo() => new Gum.Undo.UndoLock(() => { });
        public System.IDisposable CollectRecycles(System.Collections.Generic.ICollection<Gum.Undo.ProjectUndoChange> recycled, System.Func<ToolsUtilities.FilePath, bool> leaveInPlace) => new Gum.Undo.UndoLock(() => { });
        public string[] GetFiles(string path) => Array.Empty<string>();
        public string[] GetFiles(string path, string searchPattern, SearchOption searchOption) => Array.Empty<string>();
        public string ReadAllText(string path) => File.ReadAllText(path);
        public void MoveDirectory(string source, string destination) { }
        public void SaveEmbeddedResource(Assembly assembly, string resourceName, string targetFileName) { }
        public void TryAutoSaveCurrentObject() { }
        public void TryAutoSaveCurrentElement() { }
        public List<ElementSave> SavedElements { get; } = new();
        public void TryAutoSaveElement(ElementSave? elementSave) { if (elementSave != null) SavedElements.Add(elementSave); }
        public IDisposable BeginAutoSaveBatch() => throw new NotImplementedException();
        public void TryAutoSaveBehavior(BehaviorSave behavior) { }
        public void TryAutoSaveObject(object objectToSave) { }
        public Task NewProjectAsync() => Task.CompletedTask;
        public Task CloseProjectAsync() => Task.CompletedTask;
        public void ForceSaveProject(bool forceSaveContainedElements = false) { }
        public void SaveAll() { }
        public bool ConfirmDiscardUnsavedChanges() => true;
        public bool SaveUnsavedChangesBefore(string actionName) => true;
        public void ForceSaveElement(ElementSave element) { }
        public FilePath GetFullFileName(ElementSave element) => new FilePath(string.Empty);
        public void LoadLocalizationFile() { }
        public FilePath GetFullPathXmlFile(BehaviorSave behaviorSave) => new FilePath(string.Empty);
        public FilePath? GetFullPathXmlFile(ElementSave element, string elementName) => new FilePath(string.Empty);
        public void SaveGeneralSettings() { }
        public void SaveIfDiffers(FilePath filePath, string contents) { }
    }
}
