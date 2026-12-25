using CodeOutputPlugin;
using CodeOutputPlugin.Manager;
using CodeOutputPlugin.ViewModels;
using CommunityToolkit.Mvvm.Messaging;
using OrphanCodeFilePlugin;
using Gum.Messages;
using ToolsUtilities;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.Plugins;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Moq;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

namespace Gum.Presentation.Tests.Plugins.CodeOutputPlugins;

/// <summary>
/// Covers <see cref="CodeOutputTabController"/> (issue #3917), the ambient-input-reading handler logic
/// extracted from <c>MainCodeOutputPlugin</c>. Unlike a drop-in <c>AnimationTabController</c>-style
/// extraction, this controller reads the view (<see cref="ICodeOutputTabView"/>) and the tab's
/// visibility/selection state (<see cref="ITabVisibility"/>/<see cref="ITabSelectionState"/>) as live
/// mid-method inputs, not just a push at the end - these tests pin that decision logic: what
/// <see cref="CodeOutputTabController.RefreshCodeDisplay"/> renders under each
/// <see cref="GenerationBehavior"/>/visibility combination, and when
/// <see cref="CodeOutputTabController.HandleRefreshAndExport"/> actually triggers code generation.
/// </summary>
public class CodeOutputTabControllerTests : BaseTestClass
{
    private readonly Mock<ICodeOutputTabView> _view = new();
    private readonly Mock<ITabVisibility> _tabVisibility = new();
    private readonly Mock<ITabSelectionState> _tabSelectionState = new();
    private readonly Mock<ISelectedState> _selectedState = new();
    private readonly Mock<IProjectState> _projectState = new();
    private readonly CodeGenerator _codeGenerator;
    private readonly CodeGenerationService _codeGenerationService;
    private readonly CodeOutputElementSettingsManager _elementSettingsManager;
    private readonly CodeOutputProjectSettingsManager _codeOutputProjectSettingsManager;
    private readonly CodeWindowViewModel _viewModel;
    private readonly string _tempDirectory;
    private readonly List<Action> _posted = new();
    private readonly Mock<IDispatcher> _dispatcher = new();
    private readonly StrongReferenceMessenger _messenger = new();
    private readonly Mock<IDialogService> _headerDialog = new();
    private readonly CodeGenerationNameVerifier _codeGenNameVerifier;
    private readonly FixedProjectDirectoryProvider _directoryProvider;
    // Each generated file that was written prints one line.
    private int _generatedFileWrites;

    public CodeOutputTabControllerTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumCodeOutputTabControllerTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _dispatcher.Setup(d => d.Post(It.IsAny<Action>())).Callback<Action>(_posted.Add);

        Mock<INameVerifier> mockNameVerifier = new();
        string whyNotValid;
        CommonValidationError error;
        mockNameVerifier
            .Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error))
            .Returns(true);
        CodeGenerationNameVerifier codeGenNameVerifier = new(mockNameVerifier.Object);
        _codeGenNameVerifier = codeGenNameVerifier;
        // Trailing separator matters: the code-generation path helpers do plain string
        // concatenation ("folder" + "Screens\\Foo.cs"), not Path.Combine.
        FixedProjectDirectoryProvider directoryProvider = new(_tempDirectory + Path.DirectorySeparatorChar);
        _directoryProvider = directoryProvider;
        _elementSettingsManager = new CodeOutputElementSettingsManager(directoryProvider);
        LocalizationService localizationService = new();
        _codeGenerator = new CodeGenerator(codeGenNameVerifier, localizationService, _elementSettingsManager, directoryProvider);
        CustomCodeGenerator customCodeGenerator = new(_codeGenerator, codeGenNameVerifier);

        Mock<IRetryService> retryService = new();
        retryService
            .Setup(r => r.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>()))
            .Callback<Action, int>((action, _) => action());
        Mock<IGuiCommands> guiCommands = new();
        guiCommands
            .Setup(g => g.PrintOutput(It.Is<string>(message => message.StartsWith("Generated code to"))))
            .Callback(() => _generatedFileWrites++);

        _codeGenerationService = new CodeGenerationService(
            guiCommands.Object,
            _codeGenerator,
            Mock.Of<IDialogService>(),
            customCodeGenerator,
            codeGenNameVerifier,
            directoryProvider,
            retryService.Object);

        _codeOutputProjectSettingsManager = new CodeOutputProjectSettingsManager(Mock.Of<ICodeGenLogger>(), directoryProvider);

        _viewModel = new CodeWindowViewModel(
            _projectState.Object,
            Mock.Of<IFileCommands>(),
            Mock.Of<IDialogService>(),
            Mock.Of<IGuiCommands>(),
            Mock.Of<ICodeGenerationAutoSetupService>());
    }

    public override void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
        base.Dispose();
    }

    private CodeOutputTabController CreateController() => new(
        _view.Object,
        _tabVisibility.Object,
        _tabSelectionState.Object,
        _selectedState.Object,
        _projectState.Object,
        _codeGenerator,
        _codeGenerationService,
        _elementSettingsManager,
        _codeOutputProjectSettingsManager,
        _viewModel,
        _dispatcher.Object,
        _messenger);

    private static ScreenSave CreateScreenWithDefaultState(GumProjectSave project, string name = "MyScreen")
    {
        ScreenSave screen = new() { Name = name };
        StateSave defaultState = new() { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);
        project.Screens.Add(screen);
        return screen;
    }

    [Fact]
    public void GenerateCodeForElement_NoExplicitSettings_FallsBackToViewElementSettings_AndWritesGeneratedFile()
    {
        GumProjectSave project = new();
        ScreenSave screen = CreateScreenWithDefaultState(project);
        ObjectFinder.Self.GumProjectSave = project;

        _view.SetupProperty(v => v.CodeOutputElementSettings,
            new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateManually });
        CodeOutputProjectSettings codeOutputProjectSettings = new()
        {
            CodeProjectRoot = _tempDirectory + Path.DirectorySeparatorChar,
            RootNamespace = "MyGame",
            OutputLibrary = OutputLibrary.MonoGame
        };
        CodeOutputTabController controller = CreateController();

        controller.GenerateCodeForElement(showPopups: false, screen, codeOutputProjectSettings);

        File.Exists(Path.Combine(_tempDirectory, "Screens", "MyScreenRuntime.Generated.cs")).ShouldBeTrue();
    }

    [Fact]
    public void GenerateCodeForElement_StandardElement_NeverReadsViewSettings()
    {
        StandardElementSave element = new() { Name = "Container" };
        CodeOutputTabController controller = CreateController();

        Should.NotThrow(() => controller.GenerateCodeForElement(showPopups: false, element, new CodeOutputProjectSettings()));

        _view.VerifyGet(v => v.CodeOutputElementSettings, Times.Never);
    }

    [Fact]
    public void HandleCodeOutputPropertyChanged_PersistsElementAndProjectSettingsToDisk()
    {
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "Screens"));
        ScreenSave screen = new() { Name = "MyScreen" };
        _selectedState.Setup(s => s.SelectedElement).Returns(screen);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(false);
        _view.SetupProperty(v => v.CodeOutputElementSettings,
            new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateManually });
        CodeOutputTabController controller = CreateController();

        controller.HandleCodeOutputPropertyChanged(new CodeOutputProjectSettings());

        File.Exists(Path.Combine(_tempDirectory, "Screens", "MyScreen.codsj")).ShouldBeTrue();
        File.Exists(Path.Combine(_tempDirectory, "ProjectCodeSettings.codsj")).ShouldBeTrue();
    }

    /// <summary>An unreadable .codsj shows its error, generates nothing, and no edit is saved over it (#9871).</summary>
    [Fact]
    public void UnreadableElementSettings_ShowTheError_GenerateNothing_AndAreNotWrittenOver()
    {
        (ScreenSave screen, CodeOutputProjectSettings settings, string settingsFile) = SelectScreenWithSettingsFile("{");
        CodeOutputTabController controller = CreateController();

        controller.LoadCodeSettingsFile(screen);
        controller.HandleRefreshAndExport(settings);

        _viewModel.ElementSettingsLoadError.ShouldNotBeNull().ShouldContain("MyScreen.codsj");
        _viewModel.Code.ShouldContain("MyScreen.codsj");
        _generatedFileWrites.ShouldBe(0);

        _view.Object.CodeOutputElementSettings!.Namespace = "Typed";
        controller.HandleCodeOutputPropertyChanged(settings);
        File.ReadAllText(settingsFile).ShouldBe("{");

        // Fixed on disk but not loaded yet: the view still holds the stand-in settings.
        File.WriteAllText(settingsFile, "{ \"Namespace\": \"Fixed\" }");
        _view.Object.CodeOutputElementSettings!.Namespace = "Typed";
        controller.HandleCodeOutputPropertyChanged(settings);
        File.ReadAllText(settingsFile).ShouldBe("{ \"Namespace\": \"Fixed\" }");
        _view.Object.CodeOutputElementSettings!.Namespace.ShouldBe("Fixed");
        _viewModel.ElementSettingsLoadError.ShouldBeNull();
    }

    [Fact]
    public void HandleCodeOutputPropertyChanged_WhenTheFileBecameUnreadableSinceItWasLoaded_KeepsTheFile_AndShowsTheError()
    {
        (ScreenSave screen, CodeOutputProjectSettings settings, string settingsFile) = SelectScreenWithSettingsFile("{}");
        CodeOutputTabController controller = CreateController();
        controller.LoadCodeSettingsFile(screen);
        File.WriteAllText(settingsFile, "<<<<<<< HEAD");

        _view.Object.CodeOutputElementSettings!.Namespace = "Typed";
        controller.HandleCodeOutputPropertyChanged(settings);

        File.ReadAllText(settingsFile).ShouldBe("<<<<<<< HEAD");
        _viewModel.ElementSettingsLoadError.ShouldNotBeNull();
    }

    [Fact]
    public void RefreshCodeDisplay_WhenAnElementItsCodeUsesHasUnreadableSettings_ShowsWhichFile()
    {
        (ScreenSave screen, CodeOutputProjectSettings settings, _) = SelectScreenWithSettingsFile("{ \"GenerationBehavior\": 2 }");
        ComponentSave used = new() { Name = "Used", BaseType = "Container" };
        used.States.Add(new StateSave { Name = "Default", ParentContainer = used });
        ObjectFinder.Self.GumProjectSave!.Components.Add(used);
        screen.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Used", ParentContainer = screen });
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "Components"));
        File.WriteAllText(Path.Combine(_tempDirectory, "Components", "Used.codsj"), "null");
        CodeOutputTabController controller = CreateController();

        controller.LoadCodeSettingsFile(screen);
        controller.HandleRefreshAndExport(settings);

        _viewModel.ElementSettingsLoadError.ShouldBeNull();
        _viewModel.Code.ShouldContain("Used.codsj");
        _generatedFileWrites.ShouldBe(0);
    }

    private (ScreenSave Screen, CodeOutputProjectSettings Settings, string SettingsFile) SelectScreenWithSettingsFile(string contents)
    {
        GumProjectSave project = new() { FullFileName = Path.Combine(_tempDirectory, "Game.gumx") };
        ScreenSave screen = CreateScreenWithDefaultState(project);
        ObjectFinder.Self.GumProjectSave = project;
        _projectState.Setup(p => p.GumProjectSave).Returns(project);
        _selectedState.Setup(s => s.SelectedElement).Returns(screen);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(true);
        _view.SetupProperty(v => v.CodeOutputElementSettings);
        string settingsFile = Path.Combine(_tempDirectory, "Screens", "MyScreen.codsj");
        Directory.CreateDirectory(Path.GetDirectoryName(settingsFile)!);
        File.WriteAllText(settingsFile, contents);
        CodeOutputProjectSettings settings = new()
        {
            CodeProjectRoot = _tempDirectory + Path.DirectorySeparatorChar,
            RootNamespace = "MyGame",
            OutputLibrary = OutputLibrary.MonoGame
        };
        return (screen, settings, settingsFile);
    }

    [Fact]
    public void HandleCodeOutputPropertyChanged_OnlyAProjectSettingChanged_WritesNoElementCodsj()
    {
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "Screens"));
        ScreenSave screen = new() { Name = "MyScreen" };
        _selectedState.Setup(s => s.SelectedElement).Returns(screen);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(false);
        // What the view holds for an element with no .codsj: the defaults, untouched.
        _view.SetupProperty(v => v.CodeOutputElementSettings, _elementSettingsManager.LoadOrCreateSettingsFor(screen));
        CodeOutputTabController controller = CreateController();

        controller.HandleCodeOutputPropertyChanged(new CodeOutputProjectSettings { RootNamespace = "MyGame2" });

        File.Exists(Path.Combine(_tempDirectory, "Screens", "MyScreen.codsj")).ShouldBeFalse();
        File.ReadAllText(Path.Combine(_tempDirectory, "ProjectCodeSettings.codsj")).ShouldContain("MyGame2");
    }

    [Fact]
    public void HandleRefreshAndExport_AutoGenerateOnChangeFalse_DoesNotGenerateCode()
    {
        GumProjectSave project = new();
        ScreenSave screen = CreateScreenWithDefaultState(project);
        ObjectFinder.Self.GumProjectSave = project;

        _selectedState.Setup(s => s.SelectedElement).Returns(screen);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(true);
        _view.SetupProperty(v => v.CodeOutputElementSettings,
            new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateManually });
        CodeOutputProjectSettings codeOutputProjectSettings = new()
        {
            CodeProjectRoot = _tempDirectory + Path.DirectorySeparatorChar,
            RootNamespace = "MyGame",
            OutputLibrary = OutputLibrary.MonoGame
        };
        CodeOutputTabController controller = CreateController();

        controller.HandleRefreshAndExport(codeOutputProjectSettings);

        File.Exists(Path.Combine(_tempDirectory, "Screens", "MyScreenRuntime.Generated.cs")).ShouldBeFalse();
    }

    [Fact]
    public void HandleRefreshAndExport_AutoGenerateOnChangeTrue_GeneratesCodeFile()
    {
        GumProjectSave project = new();
        ScreenSave screen = CreateScreenWithDefaultState(project);
        ObjectFinder.Self.GumProjectSave = project;

        _selectedState.Setup(s => s.SelectedElement).Returns(screen);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(true);
        _view.SetupProperty(v => v.CodeOutputElementSettings,
            new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateAutomaticallyOnPropertyChange });
        CodeOutputProjectSettings codeOutputProjectSettings = new()
        {
            CodeProjectRoot = _tempDirectory + Path.DirectorySeparatorChar,
            RootNamespace = "MyGame",
            OutputLibrary = OutputLibrary.MonoGame
        };
        CodeOutputTabController controller = CreateController();

        controller.HandleRefreshAndExport(codeOutputProjectSettings);

        File.Exists(Path.Combine(_tempDirectory, "Screens", "MyScreenRuntime.Generated.cs")).ShouldBeTrue();
    }

    /// <summary>
    /// A Styles edit reaches each referencing element once per reference line.
    /// The referencing element's code is generated once, after the commit, with its own settings,
    /// and the selected Styles element is not regenerated (#5541).
    /// </summary>
    [Fact]
    public void HandleVariableSetThroughReference_OnAnElementThatIsNotSelected_GeneratesThatElementOnceWithItsOwnSettings()
    {
        GumProjectSave project = new();
        ScreenSave styles = CreateScreenWithDefaultState(project, "Styles");
        ScreenSave referencing = CreateScreenWithDefaultState(project, "Referencing");
        ObjectFinder.Self.GumProjectSave = project;
        _projectState.Setup(p => p.GumProjectSave).Returns(project);
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "Screens"));
        _elementSettingsManager.WriteSettingsForElement(referencing,
            new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateAutomaticallyOnPropertyChange });

        _selectedState.Setup(s => s.SelectedElement).Returns(styles);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(true);
        _view.SetupProperty(v => v.CodeOutputElementSettings,
            new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateAutomaticallyOnPropertyChange });
        CodeOutputProjectSettings codeOutputProjectSettings = new()
        {
            CodeProjectRoot = _tempDirectory + Path.DirectorySeparatorChar,
            RootNamespace = "MyGame",
            OutputLibrary = OutputLibrary.MonoGame
        };
        CodeOutputTabController controller = CreateController();

        controller.HandleVariableSetThroughReference(referencing, codeOutputProjectSettings, isFullCommit: true);
        controller.HandleVariableSetThroughReference(referencing, codeOutputProjectSettings, isFullCommit: true);
        _posted.ShouldHaveSingleItem().Invoke();

        File.Exists(Path.Combine(_tempDirectory, "Screens", "ReferencingRuntime.Generated.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(_tempDirectory, "Screens", "StylesRuntime.Generated.cs")).ShouldBeFalse();
    }

    [Fact]
    public void HandleVariableSetThroughReference_IntermediateCommitOnAnElementThatIsNotSelected_QueuesNothing()
    {
        GumProjectSave project = new();
        ScreenSave styles = CreateScreenWithDefaultState(project, "Styles");
        ScreenSave referencing = CreateScreenWithDefaultState(project, "Referencing");
        ObjectFinder.Self.GumProjectSave = project;
        _projectState.Setup(p => p.GumProjectSave).Returns(project);
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "Screens"));
        _elementSettingsManager.WriteSettingsForElement(referencing,
            new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateAutomaticallyOnPropertyChange });
        _selectedState.Setup(s => s.SelectedElement).Returns(styles);
        CodeOutputProjectSettings codeOutputProjectSettings = new()
        {
            CodeProjectRoot = _tempDirectory + Path.DirectorySeparatorChar,
            RootNamespace = "MyGame",
            OutputLibrary = OutputLibrary.MonoGame
        };
        CodeOutputTabController controller = CreateController();

        controller.HandleVariableSetThroughReference(referencing, codeOutputProjectSettings, isFullCommit: false);

        _posted.ShouldBeEmpty();
        File.Exists(Path.Combine(_tempDirectory, "Screens", "ReferencingRuntime.Generated.cs")).ShouldBeFalse();
    }

    [Fact]
    public void HandleRefreshAndExport_IntermediateCommit_NeitherRefreshesTheDisplayNorGeneratesCode()
    {
        // Regenerating the element's code on every tick of a drag is what made a color edit take
        // 10+ seconds with the Code tab open (issue #4946). Everything else here is set up so
        // generation WOULD happen: the tab is selected and the element auto-generates on change.
        GumProjectSave project = new();
        ScreenSave screen = CreateScreenWithDefaultState(project);
        ObjectFinder.Self.GumProjectSave = project;

        _selectedState.Setup(s => s.SelectedElement).Returns(screen);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(true);
        _view.SetupProperty(v => v.CodeOutputElementSettings,
            new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateAutomaticallyOnPropertyChange });
        CodeOutputProjectSettings codeOutputProjectSettings = new()
        {
            CodeProjectRoot = _tempDirectory + Path.DirectorySeparatorChar,
            RootNamespace = "MyGame",
            OutputLibrary = OutputLibrary.MonoGame
        };
        CodeOutputTabController controller = CreateController();

        controller.HandleRefreshAndExport(codeOutputProjectSettings, isFullCommit: false);

        File.Exists(Path.Combine(_tempDirectory, "Screens", "MyScreenRuntime.Generated.cs")).ShouldBeFalse();
        _viewModel.Code.ShouldBeNullOrEmpty();
    }

    [Fact]
    public void LoadCodeSettingsFile_ElementAndProjectLoaded_LoadsDefaultsViaElementSettingsManager()
    {
        ScreenSave screen = new() { Name = "MyScreen" };
        GumProjectSave project = new() { FullFileName = Path.Combine(_tempDirectory, "Project.gumx") };
        _projectState.Setup(p => p.GumProjectSave).Returns(project);
        _view.SetupProperty(v => v.CodeOutputElementSettings);
        CodeOutputTabController controller = CreateController();

        controller.LoadCodeSettingsFile(screen);

        // No .codsj exists on disk yet, so LoadOrCreateSettingsFor's "create defaults" branch runs,
        // which defaults AutoGenerateOnChange (GenerationBehavior) to true - distinct from the
        // "no element/project" branch below, which leaves a brand new CodeOutputElementSettings().
        _view.Object.CodeOutputElementSettings!.GenerationBehavior.ShouldBe(GenerationBehavior.GenerateAutomaticallyOnPropertyChange);
    }

    [Fact]
    public void LoadCodeSettingsFile_NullElement_SetsBrandNewDefaultSettings()
    {
        _view.SetupProperty(v => v.CodeOutputElementSettings);
        CodeOutputTabController controller = CreateController();

        controller.LoadCodeSettingsFile(null);

        _view.Object.CodeOutputElementSettings.ShouldNotBeNull();
        _view.Object.CodeOutputElementSettings!.GenerationBehavior.ShouldBe(GenerationBehavior.NeverGenerate);
    }

    [Fact]
    public void LoadCodeSettingsFile_ProjectNotLoaded_SetsBrandNewDefaultSettings()
    {
        ScreenSave screen = new() { Name = "MyScreen" };
        _projectState.Setup(p => p.GumProjectSave).Returns((GumProjectSave?)null);
        _view.SetupProperty(v => v.CodeOutputElementSettings);
        CodeOutputTabController controller = CreateController();

        controller.LoadCodeSettingsFile(screen);

        _view.Object.CodeOutputElementSettings!.GenerationBehavior.ShouldBe(GenerationBehavior.NeverGenerate);
    }

    [Fact]
    public void RefreshCodeDisplay_ElementSelectedButTabNotActive_ShowsTabButNeverTouchesElementSettings()
    {
        ScreenSave screen = new() { Name = "MyScreen" };
        _selectedState.Setup(s => s.SelectedElement).Returns(screen);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(false);
        CodeOutputTabController controller = CreateController();

        controller.RefreshCodeDisplay(new CodeOutputProjectSettings());

        _tabVisibility.Verify(t => t.Show(), Times.Once);
        _tabVisibility.Verify(t => t.Hide(), Times.Never);
        _view.VerifySet(v => v.CodeOutputProjectSettings = It.IsAny<CodeOutputProjectSettings>(), Times.Never);
    }

    [Fact]
    public void RefreshCodeDisplay_UnsupportedFormsBaseType_ShowsErrorInsteadOfClassWithSentenceAsBase()
    {
        GumProjectSave project = new();
        StandardElementSave sprite = new() { Name = "Sprite" };
        sprite.States.Add(new StateSave { Name = "Default", ParentContainer = sprite });
        project.StandardElements.Add(sprite);
        ComponentSave component = new() { Name = "MySprite", BaseType = "Sprite" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;
        _selectedState.Setup(s => s.SelectedElement).Returns(component);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(true);
        _view.SetupProperty(v => v.CodeOutputElementSettings,
            new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateManually });
        CodeOutputTabController controller = CreateController();

        controller.RefreshCodeDisplay(new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.GumForms });

        _viewModel.Code.ShouldContain("must either inherit from Container");
        _viewModel.Code.ShouldNotContain("partial class");
    }

    [Fact]
    public void RefreshCodeDisplay_CategoryNamedLikeItsGumFormsClass_ShowsErrorInsteadOfUncompilableClass()
    {
        GumProjectSave project = new();
        ComponentSave component = new() { Name = "Mode" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        component.Categories.Add(new StateSaveCategory { Name = "Mode" });
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;
        _selectedState.Setup(s => s.SelectedElement).Returns(component);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(true);
        _view.SetupProperty(v => v.CodeOutputElementSettings,
            new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateManually });
        CodeOutputTabController controller = CreateController();

        controller.RefreshCodeDisplay(new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.GumForms });

        _viewModel.Code.ShouldContain("Category \"Mode\" generates");
        _viewModel.Code.ShouldNotContain("partial class");
    }

    [Fact]
    public void RefreshCodeDisplay_GenerationBehaviorNeverGenerate_ShowsDisabledMessage()
    {
        ScreenSave screen = new() { Name = "MyScreen" };
        _selectedState.Setup(s => s.SelectedElement).Returns(screen);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(true);
        _view.SetupProperty(v => v.CodeOutputElementSettings,
            new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.NeverGenerate });
        CodeOutputTabController controller = CreateController();

        controller.RefreshCodeDisplay(new CodeOutputProjectSettings());

        _viewModel.Code.ShouldBe("// code generation disabled for this object");
        _view.VerifySet(v => v.CodeOutputProjectSettings = It.IsAny<CodeOutputProjectSettings>(), Times.Once);
    }

    [Fact]
    public void RefreshCodeDisplay_ManualGeneration_SelectedElementView_PopulatesGeneratedElementCode()
    {
        GumProjectSave project = new();
        ScreenSave screen = CreateScreenWithDefaultState(project);
        ObjectFinder.Self.GumProjectSave = project;

        _selectedState.Setup(s => s.SelectedElement).Returns(screen);
        _selectedState.Setup(s => s.SelectedInstance).Returns((InstanceSave?)null);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(true);
        _view.SetupProperty(v => v.CodeOutputElementSettings,
            new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateManually });
        _viewModel.WhatToView = WhatToView.SelectedElement;
        CodeOutputTabController controller = CreateController();

        controller.RefreshCodeDisplay(new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.MonoGame, RootNamespace = "MyGame" });

        _viewModel.Code.ShouldStartWith("//Code for");
        _viewModel.Code.ShouldContain("MyScreen");
    }

    [Fact]
    public void RefreshCodeDisplay_ManualGeneration_SelectedStateView_PopulatesGeneratedStateCode()
    {
        GumProjectSave project = new();
        ScreenSave screen = CreateScreenWithDefaultState(project);
        ObjectFinder.Self.GumProjectSave = project;

        _selectedState.Setup(s => s.SelectedElement).Returns(screen);
        _selectedState.Setup(s => s.SelectedStateSave).Returns(screen.States[0]);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(true);
        _view.SetupProperty(v => v.CodeOutputElementSettings,
            new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateManually });
        _viewModel.WhatToView = WhatToView.SelectedState;
        CodeOutputTabController controller = CreateController();

        controller.RefreshCodeDisplay(new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.MonoGame, RootNamespace = "MyGame" });

        _viewModel.Code.ShouldStartWith("//State Code for Default:");
    }

    [Fact]
    public void RefreshCodeDisplay_NoElementSelected_HidesTabAndShowsSelectPrompt()
    {
        _selectedState.Setup(s => s.SelectedElement).Returns((ElementSave?)null);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(true);
        CodeOutputTabController controller = CreateController();

        controller.RefreshCodeDisplay(new CodeOutputProjectSettings());

        _tabVisibility.Verify(t => t.Hide(), Times.Once);
        _tabVisibility.Verify(t => t.Show(), Times.Never);
        _viewModel.Code.ShouldBe("// Select a Screen, Component, or Standard to see generated code");
    }

    // Debug Only (#7200): toggling it regenerates the selected element and the elements that reference it.

    private (ComponentSave widget, ScreenSave host, ScreenSave manualHost, CodeOutputProjectSettings settings) SetUpDebugOnlyProject(bool hostAuto, bool widgetAuto)
    {
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "Components"));
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "Screens"));
        GumProjectSave project = new();
        ComponentSave widget = new() { Name = "Widget" };
        widget.States.Add(new StateSave { Name = "Default", ParentContainer = widget });
        project.Components.Add(widget);
        ScreenSave host = CreateScreenWithDefaultState(project, "Host");
        host.Instances.Add(new InstanceSave { Name = "W", BaseType = "Widget", ParentContainer = host });
        ScreenSave manualHost = CreateScreenWithDefaultState(project, "ManualHost");
        manualHost.Instances.Add(new InstanceSave { Name = "W", BaseType = "Widget", ParentContainer = manualHost });
        CreateScreenWithDefaultState(project, "Unrelated");
        ObjectFinder.Self.GumProjectSave = project;
        _projectState.Setup(p => p.GumProjectSave).Returns(project);

        GenerationBehavior auto = GenerationBehavior.GenerateAutomaticallyOnPropertyChange;
        _elementSettingsManager.WriteSettingsForElement(host, new CodeOutputElementSettings { GenerationBehavior = hostAuto ? auto : GenerationBehavior.GenerateManually });
        _elementSettingsManager.WriteSettingsForElement(manualHost, new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateManually });
        _elementSettingsManager.WriteSettingsForElement(widget, new CodeOutputElementSettings { GenerationBehavior = widgetAuto ? auto : GenerationBehavior.GenerateManually });
        _elementSettingsManager.WriteSettingsForElement(project.Screens[2], new CodeOutputElementSettings { GenerationBehavior = auto });

        _selectedState.Setup(s => s.SelectedElement).Returns(widget);
        _tabSelectionState.Setup(t => t.IsSelected).Returns(false);
        CodeOutputProjectSettings settings = new()
        {
            CodeProjectRoot = _tempDirectory + Path.DirectorySeparatorChar,
            RootNamespace = "MyGame",
            OutputLibrary = OutputLibrary.MonoGame
        };
        return (widget, host, manualHost, settings);
    }

    private string GeneratedFile(string folder, string name) => Path.Combine(_tempDirectory, folder, name + "Runtime.Generated.cs");

    [Fact]
    public void HandleCodeOutputPropertyChanged_DebugOnlyToggled_RegeneratesSelectedAndReferencingElementsThatAreAuto()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: true, widgetAuto: true);
        _view.SetupProperty(v => v.CodeOutputElementSettings, new CodeOutputElementSettings
        {
            GenerationBehavior = GenerationBehavior.GenerateAutomaticallyOnPropertyChange,
            DebugOnly = true
        });
        CodeOutputTabController controller = CreateController();

        controller.HandleCodeOutputPropertyChanged(settings);

        File.ReadAllText(GeneratedFile("Components", "Widget")).ShouldContain("#if DEBUG");
        File.Exists(GeneratedFile("Screens", "Host")).ShouldBeTrue();
        // A referencing element on manual generation, and one that references nothing, are left alone.
        File.Exists(GeneratedFile("Screens", "ManualHost")).ShouldBeFalse();
        File.Exists(GeneratedFile("Screens", "Unrelated")).ShouldBeFalse();
    }

    [Fact]
    public void HandleCodeOutputPropertyChanged_DebugOnlyToggledOnManualElement_DoesNotRegenerateAnything()
    {
        SetUpDebugOnlyProject(hostAuto: false, widgetAuto: false);
        CodeOutputProjectSettings settings = new()
        {
            CodeProjectRoot = _tempDirectory + Path.DirectorySeparatorChar,
            RootNamespace = "MyGame",
            OutputLibrary = OutputLibrary.MonoGame
        };
        _view.SetupProperty(v => v.CodeOutputElementSettings, new CodeOutputElementSettings
        {
            GenerationBehavior = GenerationBehavior.GenerateManually,
            DebugOnly = true
        });
        CodeOutputTabController controller = CreateController();

        controller.HandleCodeOutputPropertyChanged(settings);

        File.Exists(GeneratedFile("Components", "Widget")).ShouldBeFalse();
        File.Exists(GeneratedFile("Screens", "Host")).ShouldBeFalse();
    }

    [Fact]
    public void HandleCodeOutputPropertyChanged_NeitherDebugOnlyNorNamespaceChanged_RegeneratesNothing()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: true, widgetAuto: true);
        _elementSettingsManager.WriteSettingsForElement(widget, new CodeOutputElementSettings
        {
            GenerationBehavior = GenerationBehavior.GenerateAutomaticallyOnPropertyChange,
            Namespace = "Other"
        });
        // Same Namespace and Debug Only as saved; only an unrelated field changes.
        _view.SetupProperty(v => v.CodeOutputElementSettings, new CodeOutputElementSettings
        {
            GenerationBehavior = GenerationBehavior.GenerateAutomaticallyOnPropertyChange,
            Namespace = "Other",
            UsingStatements = "using System.Text;"
        });
        CodeOutputTabController controller = CreateController();

        controller.HandleCodeOutputPropertyChanged(settings);

        File.Exists(GeneratedFile("Components", "Widget")).ShouldBeFalse();
        File.Exists(GeneratedFile("Screens", "Host")).ShouldBeFalse();
    }

    // Moving or resizing something in a base cannot change its derived classes, so it does not pay for them (#9498).
    [Fact]
    public void HandleRefreshAndExportForElement_GeneratesDerivedElements_OnlyWhenWhatTheyDependOnChanged()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: true, widgetAuto: true);
        ComponentSave derived = new() { Name = "DerivedWidget", BaseType = "Widget" };
        derived.States.Add(new StateSave { Name = "Default", ParentContainer = derived });
        ObjectFinder.Self.GumProjectSave!.Components.Add(derived);
        _elementSettingsManager.WriteSettingsForElement(derived, new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateAutomaticallyOnPropertyChange });
        string derivedFile = GeneratedFile("Components", "DerivedWidget");
        CodeOutputTabController controller = CreateController();
        controller.HandleRefreshAndExportForElement(widget, settings);
        File.Exists(derivedFile).ShouldBeTrue();
        File.Delete(derivedFile);

        widget.DefaultState!.SetValue("X", 1f, "float");
        widget.DefaultState!.SetValue("Label.Text", "a", "string");
        controller.HandleRefreshAndExportForElement(widget, settings);
        widget.DefaultState!.SetValue("X", 2f, "float");
        widget.DefaultState!.SetValue("Label.Text", "b", "string");
        File.Delete(derivedFile);
        controller.HandleRefreshAndExportForElement(widget, settings);
        File.Exists(derivedFile).ShouldBeFalse();

        widget.Instances.Add(new InstanceSave { Name = "New", BaseType = "Container", ParentContainer = widget });
        controller.HandleRefreshAndExportForElement(widget, settings);
        File.Exists(derivedFile).ShouldBeTrue();
    }

    // A step can change elements other than the selected one (#9498).
    [Fact]
    public void EndUndoStep_GeneratesWhatTheStepTouched_WithItsDerivedElements()
    {
        (ComponentSave widget, ScreenSave host, ScreenSave manualHost, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: true, widgetAuto: true);
        GumProjectSave project = ObjectFinder.Self.GumProjectSave!;
        ComponentSave derived = new() { Name = "DerivedWidget", BaseType = "Widget" };
        ComponentSave manual = new() { Name = "ManualWidget", BaseType = "Widget" };
        ComponentSave removed = new() { Name = "Removed" };
        foreach (ComponentSave component in new[] { derived, manual, removed })
        {
            component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
            _elementSettingsManager.WriteSettingsForElement(component, new CodeOutputElementSettings
            {
                GenerationBehavior = component == manual ? GenerationBehavior.GenerateManually : GenerationBehavior.GenerateAutomaticallyOnPropertyChange
            });
        }
        project.Components.Add(derived);
        project.Components.Add(manual);
        string widgetFile = GeneratedFile("Components", "Widget");
        string derivedFile = GeneratedFile("Components", "DerivedWidget");
        CodeOutputTabController controller = CreateController();
        controller.HandleRefreshAndExportForElement(widget, settings);
        File.Delete(widgetFile);
        File.Delete(derivedFile);

        controller.EndUndoStep(new ElementSave[] { widget, host, manualHost, removed }, settings);

        File.Exists(widgetFile).ShouldBeTrue();
        // Widget itself is the same as when its derived elements were last generated.
        File.Exists(derivedFile).ShouldBeTrue();
        File.Exists(GeneratedFile("Screens", "Host")).ShouldBeTrue();
        File.Exists(GeneratedFile("Components", "ManualWidget")).ShouldBeFalse();
        File.Exists(GeneratedFile("Screens", "ManualHost")).ShouldBeFalse();
        File.Exists(GeneratedFile("Components", "Removed")).ShouldBeFalse();
    }

    // The derived class was last written by the undo, so making the undone edit again must write it again.
    [Fact]
    public void RepeatingAnUndoneEdit_GeneratesTheDerivedElementsAgain()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: false, widgetAuto: true);
        ComponentSave derived = new() { Name = "DerivedWidget", BaseType = "Widget" };
        derived.States.Add(new StateSave { Name = "Default", ParentContainer = derived });
        ObjectFinder.Self.GumProjectSave!.Components.Add(derived);
        _elementSettingsManager.WriteSettingsForElement(derived, new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateAutomaticallyOnPropertyChange });
        CodeOutputTabController controller = CreateController();
        InstanceSave added = new() { Name = "New", BaseType = "Container", ParentContainer = widget };
        widget.Instances.Add(added);
        controller.HandleRefreshAndExportForElement(widget, settings);
        widget.Instances.Clear();
        controller.EndUndoStep(new ElementSave[] { widget }, settings);
        string derivedFile = GeneratedFile("Components", "DerivedWidget");
        File.Delete(derivedFile);

        widget.Instances.Add(added);
        controller.HandleRefreshAndExportForElement(widget, settings);

        File.Exists(derivedFile).ShouldBeTrue();
    }

    [Fact]
    public void EndUndoStep_WithUnreadableProjectSettings_GeneratesNothing()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: true, widgetAuto: true);
        _viewModel.ProjectSettingsLoadError = "bad file";
        CodeOutputTabController controller = CreateController();

        controller.EndUndoStep(new ElementSave[] { widget }, settings);

        File.Exists(GeneratedFile("Components", "Widget")).ShouldBeFalse();
    }

    // A Namespace edit changes the code of every element that names the edited one (#9174).
    [Fact]
    public void HandleCodeOutputPropertyChanged_NamespaceChanged_RegeneratesReferencingElementsThatAreAuto()
    {
        (_, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: true, widgetAuto: true);
        _view.SetupProperty(v => v.CodeOutputElementSettings, new CodeOutputElementSettings
        {
            GenerationBehavior = GenerationBehavior.GenerateAutomaticallyOnPropertyChange,
            Namespace = "UI"
        });
        CodeOutputTabController controller = CreateController();

        controller.HandleCodeOutputPropertyChanged(settings);

        File.ReadAllText(GeneratedFile("Screens", "Host")).ShouldContain("using UI;");
        File.Exists(GeneratedFile("Screens", "ManualHost")).ShouldBeFalse();
    }

    // An element's Namespace edit in the Code tab goes through the same Update Custom Code prompt a
    // project-level namespace change uses, so its custom file follows (#9173).

    private const string UpdateTitle = "Update Custom Code";

    // Routes the controller's message to the real update flow, the way MainOrphanCodeFilePlugin does.
    private CodeFileBackupService RouteHeaderUpdates(MessageDialogResult answer)
    {
        CodeFileBackupService backups = new(Path.Combine(_tempDirectory, "Backups"), () => DateTime.UtcNow);
        _headerDialog.Setup(d => d.ShowMessage(It.IsAny<string>(), UpdateTitle, It.IsAny<MessageDialogStyle?>())).Returns(answer);
        CustomCodeHeaderUpdater updater = new(_codeGenerator,
            new CodeGenerationFileLocationsService(_codeGenerator, _codeGenNameVerifier, _directoryProvider),
            _elementSettingsManager,
            new CustomCodeHeaderRewriter(_codeGenerator, new CustomCodeGenerator(_codeGenerator, _codeGenNameVerifier)),
            backups,
            new ElementCodeRegenerator(_codeGenerationService),
            _headerDialog.Object);
        _messenger.Register<CustomCodeHeadersChangedMessage>(this, (_, message) =>
            message.RegeneratedElementNames.AddRange(updater.Update(ObjectFinder.Self.GumProjectSave!, new FilePath(Path.Combine(_tempDirectory, "Game.gumx")),
                message.Current, message.Description, message.Previous)));
        return backups;
    }

    private string CustomFile(string folder, string name) => Path.Combine(_tempDirectory, folder, name + "Runtime.cs");

    // Generates the widget once with the given saved settings, the way it is before the Namespace edit.
    private CodeOutputTabController GenerateWidget(ComponentSave widget, CodeOutputProjectSettings settings,
        GenerationBehavior behavior, string savedNamespace)
    {
        _view.SetupProperty(v => v.CodeOutputElementSettings, new CodeOutputElementSettings
        {
            GenerationBehavior = behavior,
            Namespace = savedNamespace
        });
        _elementSettingsManager.WriteSettingsForElement(widget, _view.Object.CodeOutputElementSettings!);
        CodeOutputTabController controller = CreateController();
        controller.GenerateCodeForElement(showPopups: false, widget, settings);
        return controller;
    }

    private void EditNamespace(CodeOutputTabController controller, CodeOutputProjectSettings settings, string newNamespace)
    {
        _view.Object.CodeOutputElementSettings!.Namespace = newNamespace;
        controller.HandleCodeOutputPropertyChanged(settings);
    }

    [Fact]
    public void HandleCodeOutputPropertyChanged_NamespaceChanged_CustomFileDeclaresTheNewNamespace()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: false, widgetAuto: true);
        CodeOutputTabController controller = GenerateWidget(widget, settings, GenerationBehavior.GenerateAutomaticallyOnPropertyChange, savedNamespace: "");
        string customFile = CustomFile("Components", "Widget");
        File.ReadAllText(customFile).ShouldContain("namespace MyGame.Components");
        File.WriteAllText(customFile, File.ReadAllText(customFile).Replace("partial void CustomInitialize()", "// hand-written\n    partial void CustomInitialize()"));
        RouteHeaderUpdates(MessageDialogResult.Affirmative);

        EditNamespace(controller, settings, "UI");

        _headerDialog.Verify(d => d.ShowMessage(
            It.Is<string>(text => text.StartsWith("You changed the Namespace of \"Widget\" from MyGame.Components to UI.")
                && text.Contains("  Components/WidgetRuntime.cs")),
            UpdateTitle, It.Is<MessageDialogStyle?>(style => style != null)), Times.Once);
        File.ReadAllText(GeneratedFile("Components", "Widget")).ShouldContain("namespace UI");
        string custom = File.ReadAllText(customFile);
        custom.ShouldContain("namespace UI;");
        custom.ShouldContain("// hand-written");
    }

    // The reported flow: the element generates manually (Code tab, All, Generate manually), then its Namespace changes.
    [Fact]
    public void HandleCodeOutputPropertyChanged_NamespaceChangedOnManualElement_UpdatesBothFiles()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: false, widgetAuto: false);
        CodeOutputTabController controller = GenerateWidget(widget, settings, GenerationBehavior.GenerateManually, savedNamespace: "");
        RouteHeaderUpdates(MessageDialogResult.Affirmative);

        EditNamespace(controller, settings, "UI");

        File.ReadAllText(GeneratedFile("Components", "Widget")).ShouldContain("namespace UI");
        File.ReadAllText(CustomFile("Components", "Widget")).ShouldContain("namespace UI;");
    }

    [Fact]
    public void HandleCodeOutputPropertyChanged_NamespaceClearedThenSetAgain_CustomFileFollowsEachTime()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: false, widgetAuto: true);
        CodeOutputTabController controller = GenerateWidget(widget, settings, GenerationBehavior.GenerateAutomaticallyOnPropertyChange, savedNamespace: "UI");
        string customFile = CustomFile("Components", "Widget");
        File.ReadAllText(customFile).ShouldContain("namespace UI;");
        RouteHeaderUpdates(MessageDialogResult.Affirmative);

        EditNamespace(controller, settings, "");
        File.ReadAllText(customFile).ShouldContain("namespace MyGame.Components;");
        File.ReadAllText(GeneratedFile("Components", "Widget")).ShouldContain("namespace MyGame.Components");

        EditNamespace(controller, settings, "UI");
        File.ReadAllText(customFile).ShouldContain("namespace UI;");
        _headerDialog.Verify(d => d.ShowMessage(
            It.Is<string>(text => text.StartsWith("You changed the Namespace of \"Widget\" from UI to MyGame.Components.")),
            UpdateTitle, It.Is<MessageDialogStyle?>(style => style != null)), Times.Once);
    }

    // With no Root Namespace, clearing the override leaves the generated half with no namespace, so the custom half loses its own.
    [Fact]
    public void HandleCodeOutputPropertyChanged_NamespaceClearedWithNoRootNamespace_RemovesTheCustomFilesNamespace()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: false, widgetAuto: true);
        settings.RootNamespace = "";
        CodeOutputTabController controller = GenerateWidget(widget, settings, GenerationBehavior.GenerateAutomaticallyOnPropertyChange, savedNamespace: "UI");
        RouteHeaderUpdates(MessageDialogResult.Affirmative);

        EditNamespace(controller, settings, "");

        File.ReadAllText(GeneratedFile("Components", "Widget")).ShouldNotContain("namespace");
        string custom = File.ReadAllText(CustomFile("Components", "Widget"));
        custom.ShouldNotContain("namespace");
        custom.ShouldContain("partial class WidgetRuntime");
    }

    // The reported project: no Root Namespace, so the custom file starts in the global namespace, then the element gets one.
    [Fact]
    public void HandleCodeOutputPropertyChanged_NamespaceSetWithNoRootNamespace_AddsTheNamespaceToTheCustomFile()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: false, widgetAuto: false);
        settings.RootNamespace = "";
        CodeOutputTabController controller = GenerateWidget(widget, settings, GenerationBehavior.GenerateManually, savedNamespace: "");
        File.ReadAllText(CustomFile("Components", "Widget")).ShouldNotContain("namespace");
        RouteHeaderUpdates(MessageDialogResult.Affirmative);

        EditNamespace(controller, settings, "UI");

        File.ReadAllText(GeneratedFile("Components", "Widget")).ShouldContain("namespace UI");
        CustomCodeNamespace.GetDeclaredNamespace(File.ReadAllText(CustomFile("Components", "Widget"))).ShouldBe("UI");
    }

    // Typing the namespace the element already generates into is no change.
    [Fact]
    public void HandleCodeOutputPropertyChanged_NamespaceSetToTheDefaultItAlreadyHad_AsksNothing()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: false, widgetAuto: true);
        CodeOutputTabController controller = GenerateWidget(widget, settings, GenerationBehavior.GenerateAutomaticallyOnPropertyChange, savedNamespace: "");
        RouteHeaderUpdates(MessageDialogResult.Affirmative);

        EditNamespace(controller, settings, "MyGame.Components");
        _view.Object.CodeOutputElementSettings!.GenerationBehavior = GenerationBehavior.GenerateManually;
        controller.HandleCodeOutputPropertyChanged(settings);

        _headerDialog.Verify(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()), Times.Never);
    }

    [Fact]
    public void HandleCodeOutputPropertyChanged_NamespaceChangeCanceled_LeavesTheCustomFileAndKeepsNoBackup()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: false, widgetAuto: true);
        CodeOutputTabController controller = GenerateWidget(widget, settings, GenerationBehavior.GenerateAutomaticallyOnPropertyChange, savedNamespace: "");
        string before = File.ReadAllText(CustomFile("Components", "Widget"));
        CodeFileBackupService backups = RouteHeaderUpdates(MessageDialogResult.Negative);

        EditNamespace(controller, settings, "UI");

        File.ReadAllText(CustomFile("Components", "Widget")).ShouldBe(before);
        backups.List(new FilePath(Path.Combine(_tempDirectory, "Game.gumx"))).ShouldBeEmpty();
    }

    // Restore would put back only the custom file, out of step with the setting, so the undo is changing it back (#9186).
    [Fact]
    public void HandleCodeOutputPropertyChanged_NamespaceChangedBack_PutsTheCustomFileBack()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: false, widgetAuto: true);
        CodeOutputTabController controller = GenerateWidget(widget, settings, GenerationBehavior.GenerateAutomaticallyOnPropertyChange, savedNamespace: "");
        string before = File.ReadAllText(CustomFile("Components", "Widget"));
        RouteHeaderUpdates(MessageDialogResult.Affirmative);

        EditNamespace(controller, settings, "UI");
        File.ReadAllText(CustomFile("Components", "Widget")).ShouldContain("namespace UI");
        EditNamespace(controller, settings, "");

        File.ReadAllText(CustomFile("Components", "Widget")).ShouldBe(before);
    }

    // A Namespace edit regenerates what names the element, under the Debug Only rules (#9174).

    [Fact]
    public void HandleCodeOutputPropertyChanged_NamespaceChanged_RegeneratesElementsThatReferenceItThroughOthers()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: false, widgetAuto: true);
        GumProjectSave project = ObjectFinder.Self.GumProjectSave!;
        ComponentSave panel = new() { Name = "Panel" };
        panel.States.Add(new StateSave { Name = "Default", ParentContainer = panel });
        panel.Instances.Add(new InstanceSave { Name = "W", BaseType = "Widget", ParentContainer = panel });
        project.Components.Add(panel);
        ComponentSave bigWidget = new() { Name = "BigWidget", BaseType = "Widget" };
        bigWidget.States.Add(new StateSave { Name = "Default", ParentContainer = bigWidget });
        project.Components.Add(bigWidget);
        ScreenSave outer = CreateScreenWithDefaultState(project, "Outer");
        outer.Instances.Add(new InstanceSave { Name = "P", BaseType = "Panel", ParentContainer = outer });
        GenerationBehavior auto = GenerationBehavior.GenerateAutomaticallyOnPropertyChange;
        foreach (ElementSave element in new ElementSave[] { panel, bigWidget, outer })
        {
            _elementSettingsManager.WriteSettingsForElement(element, new CodeOutputElementSettings { GenerationBehavior = auto });
        }
        CodeOutputTabController controller = GenerateWidget(widget, settings, auto, savedNamespace: "");

        EditNamespace(controller, settings, "UI");

        File.ReadAllText(GeneratedFile("Components", "Panel")).ShouldContain("using UI;");
        File.ReadAllText(GeneratedFile("Components", "BigWidget")).ShouldContain("using UI;");
        File.Exists(GeneratedFile("Screens", "Outer")).ShouldBeTrue();
        // On manual generation, and so left alone.
        File.Exists(GeneratedFile("Screens", "Host")).ShouldBeFalse();
    }

    // A variable reference is evaluated in the tool, so the reading element's code never names the element.
    [Fact]
    public void HandleCodeOutputPropertyChanged_NamespaceChanged_LeavesAnElementThatOnlyReadsAVariableOfIt()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: false, widgetAuto: true);
        ScreenSave reader = CreateScreenWithDefaultState(ObjectFinder.Self.GumProjectSave!, "Reader");
        reader.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string",
            ValueAsIList = new List<string> { "Width = Components/Widget.Width" }
        });
        _elementSettingsManager.WriteSettingsForElement(reader, new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateAutomaticallyOnPropertyChange });
        CodeOutputTabController controller = GenerateWidget(widget, settings, GenerationBehavior.GenerateAutomaticallyOnPropertyChange, savedNamespace: "");
        string readerCodeBefore = _codeGenerator.GetGeneratedFileText(reader, _elementSettingsManager.LoadOrCreateSettingsFor(reader), settings);

        EditNamespace(controller, settings, "UI");

        File.Exists(GeneratedFile("Screens", "Reader")).ShouldBeFalse();
        _codeGenerator.GetGeneratedFileText(reader, _elementSettingsManager.LoadOrCreateSettingsFor(reader), settings).ShouldBe(readerCodeBefore);
    }

    // A project-level namespace change is the settings page's update prompt alone; the Code tab sends no element change.
    [Fact]
    public void HandleCodeOutputPropertyChanged_RootNamespaceChanged_SendsNoElementChangeAndRegeneratesNothing()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: true, widgetAuto: true);
        CodeOutputTabController controller = GenerateWidget(widget, settings, GenerationBehavior.GenerateAutomaticallyOnPropertyChange, savedNamespace: "");
        List<CustomCodeHeadersChangedMessage> sent = new();
        _messenger.Register<CustomCodeHeadersChangedMessage>(this, (_, message) => sent.Add(message));
        int writesBefore = _generatedFileWrites;

        settings.RootNamespace = "OtherGame";
        controller.HandleCodeOutputPropertyChanged(settings);

        sent.ShouldBeEmpty();
        _generatedFileWrites.ShouldBe(writesBefore);
    }

    // The update prompt regenerates the element whose custom file it rewrote, so the referencing pass skips it.
    [Fact]
    public void HandleCodeOutputPropertyChanged_NamespaceChangedAndUpdated_GeneratesEachElementOnce()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: true, widgetAuto: true);
        CodeOutputTabController controller = GenerateWidget(widget, settings, GenerationBehavior.GenerateAutomaticallyOnPropertyChange, savedNamespace: "");
        RouteHeaderUpdates(MessageDialogResult.Affirmative);
        int writesBefore = _generatedFileWrites;

        EditNamespace(controller, settings, "UI");

        // Widget (by the prompt) and Host (by the referencing pass).
        (_generatedFileWrites - writesBefore).ShouldBe(2);
        File.ReadAllText(GeneratedFile("Components", "Widget")).ShouldContain("namespace UI");
        File.ReadAllText(GeneratedFile("Screens", "Host")).ShouldContain("using UI;");
    }

    // Canceling the prompt still regenerates the edited element when it is auto, like any other setting edit.
    [Fact]
    public void HandleCodeOutputPropertyChanged_NamespaceChangedAndCanceled_StillRegeneratesTheAutoElements()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: true, widgetAuto: true);
        CodeOutputTabController controller = GenerateWidget(widget, settings, GenerationBehavior.GenerateAutomaticallyOnPropertyChange, savedNamespace: "");
        RouteHeaderUpdates(MessageDialogResult.Negative);
        int writesBefore = _generatedFileWrites;

        EditNamespace(controller, settings, "UI");

        (_generatedFileWrites - writesBefore).ShouldBe(2);
        File.ReadAllText(GeneratedFile("Components", "Widget")).ShouldContain("namespace UI");
    }
}
