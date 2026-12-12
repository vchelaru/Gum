using CodeOutputPlugin;
using CodeOutputPlugin.Manager;
using CodeOutputPlugin.ViewModels;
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
        // Trailing separator matters: the code-generation path helpers do plain string
        // concatenation ("folder" + "Screens\\Foo.cs"), not Path.Combine.
        FixedProjectDirectoryProvider directoryProvider = new(_tempDirectory + Path.DirectorySeparatorChar);
        _elementSettingsManager = new CodeOutputElementSettingsManager(directoryProvider);
        LocalizationService localizationService = new();
        _codeGenerator = new CodeGenerator(codeGenNameVerifier, localizationService, _elementSettingsManager, directoryProvider);
        CustomCodeGenerator customCodeGenerator = new(_codeGenerator, codeGenNameVerifier);

        Mock<IRetryService> retryService = new();
        retryService
            .Setup(r => r.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>()))
            .Callback<Action, int>((action, _) => action());

        _codeGenerationService = new CodeGenerationService(
            Mock.Of<IGuiCommands>(),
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
        _dispatcher.Object);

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
    public void HandleCodeOutputPropertyChanged_DebugOnlyUnchanged_RegeneratesNothing()
    {
        (_, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: true, widgetAuto: true);
        _view.SetupProperty(v => v.CodeOutputElementSettings, new CodeOutputElementSettings
        {
            GenerationBehavior = GenerationBehavior.GenerateAutomaticallyOnPropertyChange,
            Namespace = "Other"
        });
        CodeOutputTabController controller = CreateController();

        controller.HandleCodeOutputPropertyChanged(settings);

        File.Exists(GeneratedFile("Components", "Widget")).ShouldBeFalse();
        File.Exists(GeneratedFile("Screens", "Host")).ShouldBeFalse();
    }

    // An element's Namespace edit in the Code tab: its custom file must follow, and elements that reference it regenerate.

    [Fact]
    public void HandleCodeOutputPropertyChanged_NamespaceChanged_CustomFileDeclaresTheNewNamespace()
    {
        (ComponentSave widget, _, _, CodeOutputProjectSettings settings) = SetUpDebugOnlyProject(hostAuto: false, widgetAuto: true);
        _view.SetupProperty(v => v.CodeOutputElementSettings, new CodeOutputElementSettings
        {
            GenerationBehavior = GenerationBehavior.GenerateAutomaticallyOnPropertyChange
        });
        CodeOutputTabController controller = CreateController();
        controller.GenerateCodeForElement(showPopups: false, widget, settings);
        string customFile = Path.Combine(_tempDirectory, "Components", "WidgetRuntime.cs");
        File.ReadAllText(customFile).ShouldContain("namespace MyGame.Components");

        _view.Object.CodeOutputElementSettings!.Namespace = "UI";
        controller.HandleCodeOutputPropertyChanged(settings);
        controller.GenerateCodeForElement(showPopups: false, widget, settings);

        File.ReadAllText(GeneratedFile("Components", "Widget")).ShouldContain("namespace UI");
        File.ReadAllText(customFile).ShouldContain("namespace UI");
    }
}
