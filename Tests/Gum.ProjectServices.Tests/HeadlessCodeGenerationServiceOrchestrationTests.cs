using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Moq;
using Newtonsoft.Json;
using Shouldly;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// Tests for <see cref="HeadlessCodeGenerationService.GenerateCodeForElements"/>, the single
/// orchestrator both <c>gumcli codegen</c> and the tool's Generate All go through (issue #6046).
/// </summary>
public class HeadlessCodeGenerationServiceOrchestrationTests : BaseTestClass
{
    private readonly string _tempDirectory;

    public HeadlessCodeGenerationServiceOrchestrationTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumHeadlessCodeGenOrchestrationTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
    }

    private HeadlessCodeGenerationService CreateService(ICodeFileWriter? fileWriter = null, ICodeGenLogger? logger = null)
    {
        Mock<INameVerifier> mockNameVerifier = new Mock<INameVerifier>();
        string? whyNotValid = null;
        CommonValidationError error = default;
        mockNameVerifier
            .Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error))
            .Returns(true);
        CodeGenerationNameVerifier codeGenNameVerifier = new CodeGenerationNameVerifier(mockNameVerifier.Object);
        FixedProjectDirectoryProvider directoryProvider = new FixedProjectDirectoryProvider(_tempDirectory + Path.DirectorySeparatorChar);
        CodeOutputElementSettingsManager elementSettingsManager = new CodeOutputElementSettingsManager(directoryProvider);
        CodeGenerator codeGenerator = new CodeGenerator(
            codeGenNameVerifier, new LocalizationService(), elementSettingsManager, directoryProvider);
        CustomCodeGenerator customCodeGenerator = new CustomCodeGenerator(codeGenerator, codeGenNameVerifier);
        CodeGenerationFileLocationsService fileLocationsService = new CodeGenerationFileLocationsService(
            codeGenerator, codeGenNameVerifier, directoryProvider);

        return new HeadlessCodeGenerationService(
            codeGenerator, customCodeGenerator, fileLocationsService, elementSettingsManager,
            logger ?? new NullCodeGenLogger(), fileWriter);
    }

    private CodeOutputProjectSettings CreateProjectSettings() => new CodeOutputProjectSettings
    {
        CodeProjectRoot = _tempDirectory + Path.DirectorySeparatorChar,
        RootNamespace = "MyGame",
        OutputLibrary = OutputLibrary.MonoGame
    };

    private string FallbackFilePath => Path.Combine(_tempDirectory, "StandardElements.Generated.cs");

    private ComponentSave AddComponent(string name)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        Project.Components.Add(component);
        return component;
    }

    private ScreenSave AddScreen(string name)
    {
        ScreenSave screen = new ScreenSave { Name = name };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        Project.Screens.Add(screen);
        return screen;
    }

    private static ElementCodeGenerator Recording(List<(string Name, bool CheckForMissing)> calls) =>
        (element, settings, checkForMissing) =>
        {
            calls.Add((element.Name, checkForMissing));
            return true;
        };

    [Fact]
    public void GenerateCodeForElement_WritesCustomStubBesideGeneratedFile_WhenCustomFolderIsEmpty()
    {
        ComponentSave button = AddComponent("Button");

        CodeOutputProjectSettings forms = CreateProjectSettings();
        forms.OutputLibrary = OutputLibrary.GumForms;
        CreateService().GenerateCodeForElement(button, new CodeOutputElementSettings(), forms, checkForMissing: false);

        File.Exists(Path.Combine(_tempDirectory, "Components", "Button.Generated.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(_tempDirectory, "Components", "Button.cs")).ShouldBeTrue();
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.MonoGame)]
    public void GenerateCodeForElement_RowsReadingEachOther_FinishesWithoutFreezing(OutputLibrary library)
    {
        ComponentSave panel = AddComponent("Panel");
        ComponentSave other = AddComponent("Other");
        foreach ((ComponentSave component, string instance, string row) in new[]
        {
            (panel, "A", "Width = B.Width + 1"),
            (panel, "B", "Width = A.Width + 1"),
            (panel, "C", "Width = Components/Other.D.Width + 1"),
            (other, "D", "Width = Components/Panel.C.Width + 1"),
        })
        {
            component.Instances.Add(new InstanceSave { Name = instance, BaseType = "Container", ParentContainer = component });
            component.DefaultState!.VariableLists.Add(new VariableListSave<string>
            {
                Name = instance + ".VariableReferences",
                Type = "string",
                Value = new List<string> { row }
            });
        }
        CodeOutputProjectSettings settings = CreateProjectSettings();
        settings.OutputLibrary = library;
        HeadlessCodeGenerationService service = CreateService();

        foreach (ComponentSave component in new[] { panel, other })
        {
            Gum.Tests.Shared.FreezeGuard.Run(() =>
                service.GenerateCodeForElement(component, new CodeOutputElementSettings(), settings, checkForMissing: false),
                "code generation froze on a circular reference (#6871)");
        }
    }

    [Fact]
    public void GenerateCodeForElement_WritesCustomStubToCustomFolder_AndGeneratedFileToGeneratedFolder()
    {
        ComponentSave button = AddComponent("Button");
        CodeOutputProjectSettings settings = CreateProjectSettings();
        settings.OutputLibrary = OutputLibrary.GumForms;
        settings.GeneratedCodeFolder = "Gen/";
        settings.CustomCodeFolder = "Mine/";

        CreateService().GenerateCodeForElement(button, new CodeOutputElementSettings(), settings, checkForMissing: false);

        File.Exists(Path.Combine(_tempDirectory, "Gen", "Components", "Button.Generated.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(_tempDirectory, "Mine", "Components", "Button.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(_tempDirectory, "Gen", "Components", "Button.cs")).ShouldBeFalse();
    }

    [Fact]
    public void GenerateCodeForElement_DoesNotCreateADuplicateStub_WhenTheUserAlreadyMovedTheCustomFile()
    {
        ComponentSave button = AddComponent("Button");
        CodeOutputProjectSettings settings = CreateProjectSettings();
        settings.OutputLibrary = OutputLibrary.GumForms;
        settings.GeneratedCodeFolder = "Gen/";
        settings.CustomCodeFolder = "Mine/";
        string mine = Path.Combine(_tempDirectory, "Mine", "Components", "Button.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(mine)!);
        File.WriteAllText(mine, "// user code");

        CreateService().GenerateCodeForElement(button, new CodeOutputElementSettings(), settings, checkForMissing: false);

        File.ReadAllText(mine).ShouldBe("// user code");
        File.Exists(Path.Combine(_tempDirectory, "Gen", "Components", "Button.cs")).ShouldBeFalse();
    }


    [Fact]
    public void GenerateCodeForElements_WritesNoEditorConfig_WhenTheOptionIsOff()
    {
        AddComponent("Button");
        CodeOutputProjectSettings settings = CreateProjectSettings();
        settings.OutputLibrary = OutputLibrary.GumForms;
        settings.GeneratedCodeFolder = "Gen/";
        settings.CustomCodeFolder = "Mine/";

        CreateService().GenerateCodeForElements(Project, settings);

        File.Exists(Path.Combine(_tempDirectory, "Gen", "Components", "Button.Generated.cs")).ShouldBeTrue();
        Directory.GetFiles(_tempDirectory, ".editorconfig", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Fact]
    public void GenerateCodeForElements_WritesTheEditorConfigIntoTheGeneratedFolder_WhenTheOptionIsOn()
    {
        AddComponent("Button");
        CodeOutputProjectSettings settings = CreateProjectSettings();
        settings.OutputLibrary = OutputLibrary.GumForms;
        settings.GeneratedCodeFolder = "Gen/";
        settings.CustomCodeFolder = "Mine/";
        settings.MarkGeneratedCodeFolder = true;

        CreateService().GenerateCodeForElements(Project, settings);

        File.ReadAllText(Path.Combine(_tempDirectory, "Gen", ".editorconfig")).ShouldBe(GeneratedFolderEditorConfig.Contents);
        File.Exists(Path.Combine(_tempDirectory, "Mine", ".editorconfig")).ShouldBeFalse();
    }
    [Fact]
    public void GenerateCodeForElements_WithNoSubset_GeneratesScreensThenComponentsAndWritesFallbackFile()
    {
        AddScreen("MainMenu");
        AddComponent("Button");
        List<(string Name, bool CheckForMissing)> calls = new();

        CodeGenerationRunResult result = CreateService().GenerateCodeForElements(
            Project, CreateProjectSettings(), new CodeGenerationRunOptions { ElementGenerator = Recording(calls) });

        calls.ShouldBe(new[] { ("MainMenu", false), ("Button", false) });
        result.GeneratedCount.ShouldBe(2);
        File.Exists(FallbackFilePath).ShouldBeTrue();
    }

    [Fact]
    public void GenerateCodeForElements_WithSubset_GeneratesOnlySubsetChecksForMissingAndSkipsFallbackFile()
    {
        AddScreen("MainMenu");
        ComponentSave button = AddComponent("Button");
        List<(string Name, bool CheckForMissing)> calls = new();

        CodeGenerationRunResult result = CreateService().GenerateCodeForElements(
            Project, CreateProjectSettings(), new CodeGenerationRunOptions
            {
                Elements = new ElementSave[] { button },
                ElementGenerator = Recording(calls)
            });

        calls.ShouldBe(new[] { ("Button", true) });
        result.GeneratedCount.ShouldBe(1);
        File.Exists(FallbackFilePath).ShouldBeFalse();
    }

    // #9498
    [Fact]
    public void GenerateCodeForElements_WithSubset_AlsoGeneratesDerivedElementsOnceExceptTheOnesTurnedOff()
    {
        ObjectFinder.Self.GumProjectSave = Project;
        ComponentSave card = AddComponent("Card");
        ComponentSave mid = AddComponent("Mid");
        mid.BaseType = "Card";
        AddComponent("Leaf").BaseType = "Mid";
        AddComponent("Off").BaseType = "Card";
        AddComponent("UnderOff").BaseType = "Off";
        AddComponent("Unrelated");
        SetBehavior("Off", GenerationBehavior.NeverGenerate);
        List<(string Name, bool CheckForMissing)> calls = new();

        CodeGenerationRunResult result = CreateService().GenerateCodeForElements(
            Project, CreateProjectSettings(), new CodeGenerationRunOptions
            {
                Elements = new ElementSave[] { mid, card },
                ElementGenerator = Recording(calls)
            });

        calls.ShouldBe(new[] { ("Mid", true), ("Card", true), ("Leaf", false), ("UnderOff", false) }, ignoreOrder: true);
        result.GeneratedCount.ShouldBe(4);
    }

    [Fact]
    public void GenerateCodeForDerivedElements_OnlyAutomatic_LeavesManualElementsAlone()
    {
        ObjectFinder.Self.GumProjectSave = Project;
        ComponentSave card = AddComponent("Card");
        AddComponent("Manual").BaseType = "Card";
        AddComponent("Automatic").BaseType = "Manual";
        SetBehavior("Manual", GenerationBehavior.GenerateManually);
        SetBehavior("Automatic", GenerationBehavior.GenerateAutomaticallyOnPropertyChange);
        List<(string Name, bool CheckForMissing)> calls = new();

        CreateService().GenerateCodeForDerivedElements(new ElementSave[] { card }, CreateProjectSettings(),
            new CodeGenerationRunOptions { OnlyAutomatic = true, ElementGenerator = Recording(calls) });

        calls.ShouldBe(new[] { ("Automatic", false) });
    }

    [Fact]
    public void GenerateCodeForElement_WhenTheContentIsUnchanged_DoesNotRewriteTheFile()
    {
        ComponentSave button = AddComponent("Button");
        CodeOutputProjectSettings settings = CreateProjectSettings();
        CreateService().GenerateCodeForElement(button, new CodeOutputElementSettings(), settings);
        Mock<ICodeFileWriter> writer = new Mock<ICodeFileWriter>();

        CreateService(writer.Object).GenerateCodeForElement(button, new CodeOutputElementSettings(), settings).ShouldBeTrue();

        writer.Verify(item => item.TryWrite(It.IsAny<string>(), It.IsAny<string>()), Times.Never);
    }

    private void SetBehavior(string component, GenerationBehavior behavior)
    {
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "Components"));
        File.WriteAllText(Path.Combine(_tempDirectory, "Components", component + ".codsj"),
            JsonConvert.SerializeObject(new CodeOutputElementSettings { GenerationBehavior = behavior }));
    }

    [Fact]
    public void GenerateCodeForElements_WithEmptySubset_GeneratesNothingAndSkipsFallbackFile()
    {
        AddComponent("Button");

        CodeGenerationRunResult result = CreateService().GenerateCodeForElements(
            Project, CreateProjectSettings(), new CodeGenerationRunOptions { Elements = Array.Empty<ElementSave>() });

        result.GeneratedCount.ShouldBe(0);
        File.Exists(FallbackFilePath).ShouldBeFalse();
    }

    [Fact]
    public void GenerateCodeForElements_WhenGateRejectsAnElement_SkipsItCountsItBlockedAndStillWritesFallbackFile()
    {
        AddComponent("Good");
        AddComponent("Bad");
        List<(string Name, bool CheckForMissing)> calls = new();

        CodeGenerationRunResult result = CreateService().GenerateCodeForElements(
            Project, CreateProjectSettings(), new CodeGenerationRunOptions
            {
                Gate = element => element.Name != "Bad",
                ElementGenerator = Recording(calls)
            });

        calls.ShouldBe(new[] { ("Good", false) });
        result.GeneratedCount.ShouldBe(1);
        result.BlockedCount.ShouldBe(1);
        File.Exists(FallbackFilePath).ShouldBeTrue();
    }

    [Fact]
    public void GenerateCodeForElements_WhenElementIsNeverGenerate_SkipsItWithoutConsultingGate()
    {
        AddComponent("Skipped");
        Directory.CreateDirectory(Path.Combine(_tempDirectory, "Components"));
        File.WriteAllText(
            Path.Combine(_tempDirectory, "Components", "Skipped.codsj"),
            JsonConvert.SerializeObject(new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.NeverGenerate }));
        List<string> gated = new();
        List<(string Name, bool CheckForMissing)> calls = new();

        CodeGenerationRunResult result = CreateService().GenerateCodeForElements(
            Project, CreateProjectSettings(), new CodeGenerationRunOptions
            {
                Gate = element => { gated.Add(element.Name); return true; },
                ElementGenerator = Recording(calls)
            });

        calls.ShouldBeEmpty();
        gated.ShouldBeEmpty();
        result.GeneratedCount.ShouldBe(0);
        result.BlockedCount.ShouldBe(0);
    }

    [Fact]
    public void GenerateCodeForElements_WhenElementGeneratorFails_DoesNotCountIt()
    {
        AddComponent("Button");

        CodeGenerationRunResult result = CreateService().GenerateCodeForElements(
            Project, CreateProjectSettings(), new CodeGenerationRunOptions
            {
                ElementGenerator = (element, settings, checkForMissing) => false
            });

        result.GeneratedCount.ShouldBe(0);
    }

    [Fact]
    public void GenerateCodeForElements_WritesFallbackFileThroughTheInjectedWriter()
    {
        Mock<ICodeFileWriter> writer = new Mock<ICodeFileWriter>();
        writer.Setup(x => x.TryWrite(It.IsAny<string>(), It.IsAny<string>())).Returns(true);

        CreateService(writer.Object).GenerateCodeForElements(Project, CreateProjectSettings());

        writer.Verify(
            x => x.TryWrite(
                It.Is<string>(path => Path.GetFileName(path) == "StandardElements.Generated.cs"),
                It.Is<string>(contents => contents.Contains("RegisterFallbackStandardElements"))),
            Times.Once);
        File.Exists(FallbackFilePath).ShouldBeFalse();
    }

    [Fact]
    public void GenerateCodeForElements_ForMauiOutputLibrary_DoesNotWriteFallbackFile()
    {
        CodeOutputProjectSettings projectSettings = CreateProjectSettings();
        projectSettings.OutputLibrary = OutputLibrary.Maui;

        CreateService().GenerateCodeForElements(Project, projectSettings);

        File.Exists(FallbackFilePath).ShouldBeFalse();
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
    public void GenerateCodeForElement_PrintsWhatItWrote_AndWhatWasAlreadyUpToDate()
    {
        ObjectFinder.Self.GumProjectSave = Project;
        AddComponent("Card");
        ScreenSave title = AddScreen("Title");
        title.Instances.Add(new InstanceSave { Name = "Card1", BaseType = "Card", ParentContainer = title });
        CodeOutputProjectSettings settings = CreateProjectSettings();
        settings.OutputLibrary = OutputLibrary.GumForms;
        settings.GeneratedCodeFolder = "Gen/";
        settings.CustomCodeFolder = "Mine/";
        settings.MarkGeneratedCodeFolder = true;
        RecordingCodeGenLogger logger = new RecordingCodeGenLogger();
        HeadlessCodeGenerationService service = CreateService(logger: logger);

        service.GenerateCodeForElement(title, new CodeOutputElementSettings(), settings).ShouldBeTrue();
        service.GenerateCodeForElement(title, new CodeOutputElementSettings(), settings).ShouldBeTrue();

        logger.Lines.ShouldBe(new[]
        {
            "output: Generating missing referenced elements: Card",
            "output: Generated code to Card.Generated.cs",
            "output: Generated code to Title.Generated.cs",
            "output: Title.Generated.cs is already up to date",
        });
        // Marking the folder is left to the end of a run.
        File.Exists(Path.Combine(_tempDirectory, "Gen", ".editorconfig")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Button.Generated.cs", "")]
    [InlineData("Button.cs", "output: Generated code to Button.Generated.cs")]
    public void GenerateCodeForElement_WhenAFileCannotBeWritten_ReturnsFalse_AndStopsThere(string failingFile, string expectedOutput)
    {
        ComponentSave button = AddComponent("Button");
        CodeOutputProjectSettings settings = CreateProjectSettings();
        settings.OutputLibrary = OutputLibrary.GumForms;
        List<string> attempts = new List<string>();
        Mock<ICodeFileWriter> writer = new Mock<ICodeFileWriter>();
        writer.Setup(x => x.TryWrite(It.IsAny<string>(), It.IsAny<string>())).Returns<string, string>((path, _) =>
        {
            attempts.Add(Path.GetFileName(path));
            return Path.GetFileName(path) != failingFile;
        });
        RecordingCodeGenLogger logger = new RecordingCodeGenLogger();

        CreateService(writer.Object, logger).GenerateCodeForElement(button, new CodeOutputElementSettings(), settings).ShouldBeFalse();

        attempts[^1].ShouldBe(failingFile);
        string.Join("\n", logger.Lines).ShouldBe(expectedOutput);
    }

    [Theory]
    [InlineData(null, "", "error: Generated file name could not be determined for \"Button\"")]
    [InlineData("", "", "error: Generated file name could not be determined for \"Button\"")]
    [InlineData("", "Custom.Generated.cs", "error: Code project root must be specified before generating code")]
    public void GenerateCodeForElement_WithNoCodeProjectRoot_PrintsAnError(string? codeProjectRoot, string generatedFileName, string expected)
    {
        ComponentSave button = AddComponent("Button");
        CodeOutputProjectSettings settings = CreateProjectSettings();
        settings.CodeProjectRoot = codeProjectRoot!;
        RecordingCodeGenLogger logger = new RecordingCodeGenLogger();

        CreateService(logger: logger).GenerateCodeForElement(
            button, new CodeOutputElementSettings { GeneratedFileName = generatedFileName }, settings).ShouldBeFalse();

        logger.Lines.ShouldBe(new[] { expected });
    }

    [Theory]
    [InlineData("Title")]
    [InlineData("Title", "Bad")]
    [InlineData("Bad", "Title")]
    public void GenerateCodeForElements_WhenGateRejectsAMissingReference_SkipsAndCountsItOnce(params string[] elements)
    {
        AddTitleReferencing("Good", "Bad");
        List<string> gated = new List<string>();

        CodeGenerationRunResult result = CreateService().GenerateCodeForElements(
            Project, CreateProjectSettings(), new CodeGenerationRunOptions
            {
                Elements = elements.Select(name => ObjectFinder.Self.GetElementSave(name)!).ToList(),
                Gate = element => { gated.Add(element.Name); return element.Name != "Bad"; }
            });

        gated.ShouldBe(new[] { "Title", "Good", "Bad" }, ignoreOrder: true);
        GeneratedFiles().ShouldBe(new[] { "GoodRuntime.Generated.cs", "TitleRuntime.Generated.cs" });
        result.GeneratedCount.ShouldBe(1);
        result.BlockedCount.ShouldBe(1);
    }

    [Fact]
    public void GenerateCodeForElements_WhenAMissingReferenceIsNeverGenerate_LeavesItOut()
    {
        AddTitleReferencing("Good", "Off");
        SetBehavior("Off", GenerationBehavior.NeverGenerate);
        List<string> gated = new List<string>();

        CreateService().GenerateCodeForElements(Project, CreateProjectSettings(), new CodeGenerationRunOptions
        {
            Elements = new[] { ObjectFinder.Self.GetElementSave("Title")! },
            Gate = element => { gated.Add(element.Name); return true; }
        });

        gated.ShouldBe(new[] { "Title", "Good" });
        GeneratedFiles().ShouldBe(new[] { "GoodRuntime.Generated.cs", "TitleRuntime.Generated.cs" });
    }

    private void AddTitleReferencing(params string[] components)
    {
        ObjectFinder.Self.GumProjectSave = Project;
        ScreenSave title = AddScreen("Title");
        foreach (string component in components)
        {
            AddComponent(component);
            title.Instances.Add(new InstanceSave { Name = component + "1", BaseType = component, ParentContainer = title });
        }
    }

    private string[] GeneratedFiles() => Directory.GetFiles(_tempDirectory, "*.Generated.cs", SearchOption.AllDirectories)
        .Select(path => Path.GetFileName(path)).OrderBy(name => name, StringComparer.Ordinal).ToArray();

    private class RecordingCodeGenLogger : ICodeGenLogger
    {
        public List<string> Lines { get; } = new List<string>();
        public void PrintOutput(string message) => Lines.Add("output: " + message);
        public void PrintError(string message) => Lines.Add("error: " + message);
    }

    private class NullCodeGenLogger : ICodeGenLogger
    {
        public void PrintOutput(string message) { }
        public void PrintError(string message) { }
    }
}
