using CodeOutputPlugin.Manager;
using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services;
using Gum.Services.Dialogs;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>
/// Characterization (pinning) tests for CodeGenerationService, relocated out of
/// Gum/CodeOutputPlugin/Manager (Gum.csproj) into the headless Gum.Presentation assembly (#3905) -
/// it had no WPF dependency of its own, only interfaces (IGuiCommands/IDialogService/IRetryService)
/// that already lived in Gum.Presentation. Bumped from internal to public so the plugin (still in
/// Gum.csproj) can construct it across the new assembly boundary.
/// </summary>
public class CodeGenerationServiceTests : BaseTestClass
{
    private readonly Mock<IGuiCommands> _guiCommands = new();
    private readonly Mock<IDialogService> _dialogService = new();
    private readonly Mock<IRetryService> _retryService = new();
    private readonly CodeGenerationService _codeGenerationService;

    public CodeGenerationServiceTests()
    {
        _codeGenerationService = CreateService(projectDirectory: null);
    }

    private CodeGenerationService CreateService(string? projectDirectory)
    {
        Mock<INameVerifier> nameVerifier = new();
        string whyNotValid;
        CommonValidationError error;
        nameVerifier
            .Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error))
            .Returns(true);

        CodeGenerationNameVerifier codeGenNameVerifier = new(nameVerifier.Object);
        FixedProjectDirectoryProvider directoryProvider = new(projectDirectory);
        CodeOutputElementSettingsManager elementSettingsManager = new(directoryProvider);
        LocalizationService localizationService = new();

        CodeGenerator codeGenerator = new(
            codeGenNameVerifier,
            localizationService,
            elementSettingsManager,
            directoryProvider);

        CustomCodeGenerator customCodeGenerator = new(codeGenerator, codeGenNameVerifier);

        return new CodeGenerationService(
            _guiCommands.Object,
            codeGenerator,
            _dialogService.Object,
            customCodeGenerator,
            codeGenNameVerifier,
            directoryProvider,
            _retryService.Object);
    }

    private static ComponentSave CreateComponent()
    {
        var component = new ComponentSave { Name = "MyComponent" };
        var defaultState = new StateSave { Name = "Default", ParentContainer = component };
        component.States.Add(defaultState);
        return component;
    }

    private static StandardElementSave CreateSpriteStandard()
    {
        StandardElementSave sprite = new() { Name = "Sprite" };
        sprite.States.Add(new StateSave { Name = "Default", ParentContainer = sprite });
        return sprite;
    }

    private static ComponentSave CreateBehaviorlessSpriteComponent()
    {
        GumProjectSave project = new();
        project.StandardElements.Add(CreateSpriteStandard());
        ObjectFinder.Self.GumProjectSave = project;

        ComponentSave component = new() { Name = "MySprite", BaseType = "Sprite" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        project.Components.Add(component);
        return component;
    }

    private static CodeOutputProjectSettings CreateFormsSettings() => new()
    {
        CodeProjectRoot = Path.Combine(Path.GetTempPath(), "GumCodeGenerationServiceTests_NeverWritten") + Path.DirectorySeparatorChar,
        OutputLibrary = OutputLibrary.GumForms
    };

    [Fact]
    public void GenerateCodeForAllElements_WritesStandardElementsFallbackFileThroughRetryService()
    {
        GumProjectSave project = new();
        project.StandardElements.Add(CreateSpriteStandard());
        ObjectFinder.Self.GumProjectSave = project;
        string fallbackPath = Path.Combine(
            Path.GetTempPath(), "GumCodeGenerationServiceTests_NeverWritten", "StandardElements.Generated.cs");

        int count = _codeGenerationService.GenerateCodeForAllElements(project, CreateFormsSettings());

        count.ShouldBe(0);
        _retryService.Verify(x => x.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>()), Times.Once);
        File.Exists(fallbackPath).ShouldBeFalse();
    }

    [Fact]
    public void GenerateCodeForElement_WritesGeneratedAndCustomFilesWithOneLineEnding()
    {
        string root = Path.Combine(Path.GetTempPath(), "GumCodeGenerationServiceTests_" + Guid.NewGuid().ToString("N")) + Path.DirectorySeparatorChar;
        RunRetriedActions();
        ComponentSave component = CreateComponent();
        CodeOutputProjectSettings settings = new() { CodeProjectRoot = root, OutputLibrary = OutputLibrary.MonoGame };
        try
        {
            _codeGenerationService.GenerateCodeForElement(component, new CodeOutputElementSettings(), settings, showPopups: false);

            string[] files = Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories);
            files.Length.ShouldBe(2);
            foreach (string path in files)
            {
                string text = File.ReadAllText(path);
                text.ShouldContain("\r\n", customMessage: path);
                text.Replace("\r\n", string.Empty).ShouldNotContain("\n", customMessage: path);
            }
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void GenerateCodeForElement_WithCustomCodeFolder_WritesTheStubThereOnce_AndKeepsTheUsersText()
    {
        using GeneratedCodeFolders folders = CreateGeneratedCodeFolders();
        ComponentSave card = AddComponent("Controls/Card");

        _codeGenerationService.GenerateCodeForElement(card, new CodeOutputElementSettings(), folders.Settings, showPopups: false).ShouldBeTrue();

        folders.Files().ShouldBe(new[] { "Gum/Custom/Components/Controls/Card.cs", "Gum/Gen/Components/Controls/Card.Generated.cs" });
        folders.Read("Gum/Custom/Components/Controls/Card.cs").ShouldContain("partial void CustomInitialize()");

        folders.Write("Gum/Custom/Components/Controls/Card.cs", "// mine");
        card.Instances.Add(new InstanceSave { Name = "AddedLater", BaseType = "Container", ParentContainer = card });
        _codeGenerationService.GenerateCodeForElement(card, new CodeOutputElementSettings(), folders.Settings, showPopups: false).ShouldBeTrue();

        folders.Read("Gum/Gen/Components/Controls/Card.Generated.cs").ShouldContain("AddedLater");
        folders.Read("Gum/Custom/Components/Controls/Card.cs").ShouldBe("// mine");
        folders.Files().Length.ShouldBe(2);
    }

    [Fact]
    public void GenerateCodeForElement_NoPopups_GeneratesReferencedElementsWithoutCode_AndNothingElse()
    {
        using GeneratedCodeFolders folders = CreateGeneratedCodeFolders();
        AddComponent("Controls/Card");
        AddComponent("Unused");
        ScreenSave title = new() { Name = "Title" };
        title.States.Add(new StateSave { Name = "Default", ParentContainer = title });
        title.Instances.Add(new InstanceSave { Name = "Card1", BaseType = "Controls/Card", ParentContainer = title });
        ObjectFinder.Self.GumProjectSave!.Screens.Add(title);
        string[] expected =
        {
            "Gum/Custom/Components/Controls/Card.cs", "Gum/Custom/Screens/Title.cs",
            "Gum/Gen/Components/Controls/Card.Generated.cs", "Gum/Gen/Screens/Title.Generated.cs",
        };

        _codeGenerationService.GenerateCodeForElement(title, new CodeOutputElementSettings(), folders.Settings, showPopups: false).ShouldBeTrue();

        folders.Files().ShouldBe(expected);

        // A referenced element that has its generated file is left alone.
        folders.Write("Gum/Gen/Components/Controls/Card.Generated.cs", "// already there");
        folders.Write("Gum/Custom/Components/Controls/Card.cs", "// mine");
        _codeGenerationService.GenerateCodeForElement(title, new CodeOutputElementSettings(), folders.Settings, showPopups: false);

        folders.Read("Gum/Gen/Components/Controls/Card.Generated.cs").ShouldBe("// already there");

        // One that lost it gets it back, without touching its custom file.
        folders.Delete("Gum/Gen/Components/Controls/Card.Generated.cs");
        _codeGenerationService.GenerateCodeForElement(title, new CodeOutputElementSettings(), folders.Settings, showPopups: false);

        folders.Files().ShouldBe(expected);
        folders.Read("Gum/Gen/Components/Controls/Card.Generated.cs").ShouldContain("partial class Card");
        folders.Read("Gum/Custom/Components/Controls/Card.cs").ShouldBe("// mine");
    }

    [Fact]
    public void GenerateCodeForElement_Popups_AsksAboutTheMissingFile_ThenGeneratesItQuietly_AndShowsOneDialog()
    {
        using GeneratedCodeFolders folders = CreateGeneratedCodeFolders();
        ScreenSave title = AddTitleScreen("Card");
        List<string> log = RecordMessagesAndRetries(MessageDialogResult.Affirmative);

        _codeGenerationService.GenerateCodeForElement(title, new CodeOutputElementSettings(), folders.Settings, showPopups: true).ShouldBeTrue();

        log.ShouldBe(new[]
        {
            "dialog Generate missing files?: The following elements are missing code generation files:\nCard\n\nGenerate this file too?" + BaitAndSwitchHint,
            "retry", "retry", "output: Generated code to \"Card.Generated.cs\"",
            "retry", "retry", "dialog : Generated code to \"Title.Generated.cs\"",
        });
        folders.Files().Length.ShouldBe(4);

        // Unchanged: nothing is written, and the dialog still answers the click.
        log.Clear();
        _codeGenerationService.GenerateCodeForElement(title, new CodeOutputElementSettings(), folders.Settings, showPopups: true).ShouldBeTrue();
        log.ShouldBe(new[] { "dialog : Generated code to \"Title.Generated.cs\"" });
    }

    [Fact]
    public void GenerateCodeForElement_Popups_MissingFilesDeclined_GeneratesOnlyTheElement()
    {
        using GeneratedCodeFolders folders = CreateGeneratedCodeFolders();
        ScreenSave title = AddTitleScreen("Card", "Badge");
        List<string> log = RecordMessagesAndRetries(MessageDialogResult.Negative);

        _codeGenerationService.GenerateCodeForElement(title, new CodeOutputElementSettings(), folders.Settings, showPopups: true).ShouldBeTrue();

        log[0].ShouldBe("dialog Generate missing files?: The following elements are missing code generation files:\nCard\nBadge\n\nGenerate these files too?" + BaitAndSwitchHint);
        folders.Files().ShouldBe(new[] { "Gum/Custom/Screens/Title.cs", "Gum/Gen/Screens/Title.Generated.cs" });
    }

    [Fact]
    public void GenerateCodeForElement_NoPopups_PrintsWhatItWrote_AndNothingWhenUnchanged()
    {
        using GeneratedCodeFolders folders = CreateGeneratedCodeFolders();
        ScreenSave title = AddTitleScreen("Card");
        folders.Settings.MarkGeneratedCodeFolder = true;
        List<string> log = RecordMessagesAndRetries(MessageDialogResult.Negative);

        _codeGenerationService.GenerateCodeForElement(title, new CodeOutputElementSettings(), folders.Settings, showPopups: false).ShouldBeTrue();

        // One element is enough to mark the folder; gumcli does it at the end of a run.
        folders.Files().ShouldContain("Gum/Gen/.editorconfig");
        log.Where(line => line != "retry").Select(line => line.StartsWith("output: Wrote ") ? "output: Wrote .editorconfig" : line).ShouldBe(new[]
        {
            "output: The following elements are missing code generation files:\nCard",
            "output: Wrote .editorconfig",
            "output: Generated code to \"Card.Generated.cs\"",
            "output: Generated code to \"Title.Generated.cs\"",
        });

        log.Clear();
        _codeGenerationService.GenerateCodeForElement(title, new CodeOutputElementSettings(), folders.Settings, showPopups: false).ShouldBeTrue();
        log.ShouldBeEmpty();
    }

    [Fact]
    public void GenerateCodeForElement_WhenTheFolderCannotBeCreated_PrintsWhy_AndWritesNothing()
    {
        using GeneratedCodeFolders folders = CreateGeneratedCodeFolders();
        ComponentSave card = AddComponent("Card");
        List<string> log = RecordMessagesAndRetries(MessageDialogResult.Negative);
        folders.Write("Gum", "a file where the folder goes");

        _codeGenerationService.GenerateCodeForElement(card, new CodeOutputElementSettings(), folders.Settings, showPopups: true).ShouldBeFalse();

        log.Count.ShouldBe(3);
        log[0].ShouldBe("retry");
        log[1].ShouldStartWith("output: Error writing \"");
        log[2].ShouldStartWith("dialog : Could not write \"");
        folders.Files().ShouldBe(new[] { "Gum" });
    }

    [Theory]
    [InlineData("Gum/Gen/Components/Card.Generated.cs/", "Gum/Gen/Components/Card.Generated.cs", 1)]
    [InlineData("Gum/Custom/Components/", "Gum/Custom/Components/Card.cs", 2)]
    public void GenerateCodeForElement_WhenAFileCannotBeWritten_ReportsItOnce_AndReturnsFalse(string blockedPath, string reportedFile, int retries)
    {
        using GeneratedCodeFolders folders = CreateGeneratedCodeFolders();
        ComponentSave card = AddComponent("Card");
        List<string> log = RecordMessagesAndRetries(MessageDialogResult.Negative);
        folders.Block(blockedPath);

        _codeGenerationService.GenerateCodeForElement(card, new CodeOutputElementSettings(), folders.Settings, showPopups: true).ShouldBeFalse();

        string path = folders.FullPath(reportedFile);
        log.Count.ShouldBe(retries + 2);
        log.Take(retries).ShouldAllBe(line => line == "retry");
        log[^2].ShouldStartWith($"output: Error writing \"{path}\": ");
        log[^1].ShouldBe($"dialog : Could not write \"{path}\". The Output tab says why.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GenerateCodeForAllElements_WhenOneFileIsReadOnlyOrLocked_ReportsItOnce_AndGeneratesTheRest(bool isReadOnly)
    {
        using GeneratedCodeFolders folders = CreateGeneratedCodeFolders();
        AddComponent("Badge");
        AddComponent("Card");
        AddComponent("Panel");
        const string cardFile = "Gum/Gen/Components/Card.Generated.cs";
        string cardPath = folders.FullPath(cardFile);
        Directory.CreateDirectory(Path.GetDirectoryName(cardPath)!);
        folders.Write(cardFile, "// old");
        List<string> log = RecordMessagesAndRetries(MessageDialogResult.Negative);

        int count;
        FileStream? otherProgram = null;
        try
        {
            if (isReadOnly)
            {
                File.SetAttributes(cardPath, FileAttributes.ReadOnly);
            }
            else
            {
                otherProgram = new FileStream(cardPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
            count = _codeGenerationService.GenerateCodeForAllElements(ObjectFinder.Self.GumProjectSave!, folders.Settings);
        }
        finally
        {
            otherProgram?.Dispose();
            File.SetAttributes(cardPath, FileAttributes.Normal);
        }

        count.ShouldBe(2);
        log.Where(line => line.Contains("Error")).ShouldHaveSingleItem().ShouldStartWith($"output: Error writing \"{cardPath}\": ");
        log.ShouldNotContain(line => line.StartsWith("dialog"));
        folders.Read(cardFile).ShouldBe("// old");
        folders.Files().ShouldBe(new[]
        {
            "Gum/Custom/Components/Badge.cs", "Gum/Custom/Components/Panel.cs",
            "Gum/Gen/Components/Badge.Generated.cs", cardFile, "Gum/Gen/Components/Panel.Generated.cs",
            "Gum/Gen/StandardElements.Generated.cs",
        });
    }

    [Fact]
    public void GenerateCodeForElement_WhenTheReferenceIsNeverGenerate_NeitherAsksNorGeneratesIt()
    {
        using GeneratedCodeFolders folders = CreateGeneratedCodeFolders();
        ScreenSave title = AddTitleScreen("Card");
        string projectDirectory = folders.Settings.CodeProjectRoot!;
        Directory.CreateDirectory(Path.Combine(projectDirectory, "Components"));
        new CodeOutputElementSettingsManager(new FixedProjectDirectoryProvider(projectDirectory)).WriteSettingsForElement(
            ObjectFinder.Self.GetElementSave("Card")!, new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.NeverGenerate });
        List<string> log = RecordMessagesAndRetries(MessageDialogResult.Affirmative);

        CreateService(projectDirectory).GenerateCodeForElement(title, new CodeOutputElementSettings(), folders.Settings, showPopups: true).ShouldBeTrue();

        log.Where(line => line != "retry").ShouldBe(new[] { "dialog : Generated code to \"Title.Generated.cs\"" });
        folders.Files().Where(file => file.EndsWith(".cs")).ShouldBe(new[] { "Gum/Custom/Screens/Title.cs", "Gum/Gen/Screens/Title.Generated.cs" });
    }

    [Fact]
    public void GenerateCodeForElement_WhenTheReferenceIsNeverGenerate_NeitherAsksNorGeneratesIt()
    {
        using GeneratedCodeFolders folders = CreateGeneratedCodeFolders();
        ScreenSave title = AddTitleScreen("Card");
        string projectDirectory = folders.Settings.CodeProjectRoot!;
        Directory.CreateDirectory(Path.Combine(projectDirectory, "Components"));
        new CodeOutputElementSettingsManager(new FixedProjectDirectoryProvider(projectDirectory)).WriteSettingsForElement(
            ObjectFinder.Self.GetElementSave("Card")!, new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.NeverGenerate });
        List<string> log = RecordMessagesAndRetries(MessageDialogResult.Affirmative);

        CreateService(projectDirectory).GenerateCodeForElement(title, new CodeOutputElementSettings(), folders.Settings, showPopups: true).ShouldBeTrue();

        log.Where(line => line != "retry").ShouldBe(new[] { "dialog : Generated code to \"Title.Generated.cs\"" });
        folders.Files().Where(file => file.EndsWith(".cs")).ShouldBe(new[] { "Gum/Custom/Screens/Title.cs", "Gum/Gen/Screens/Title.Generated.cs" });
    }

    private const string BaitAndSwitchHint = "\n\nYou should click \"Yes\" unless you intend to create the code for these components by hand, or if you are using " +
        "an existing UI framework and would like to \"bait-and-switch\" these components.";

    private static ScreenSave AddTitleScreen(params string[] components)
    {
        ScreenSave title = new() { Name = "Title" };
        title.States.Add(new StateSave { Name = "Default", ParentContainer = title });
        foreach (string component in components)
        {
            AddComponent(component);
            title.Instances.Add(new InstanceSave { Name = component + "1", BaseType = component, ParentContainer = title });
        }
        ObjectFinder.Self.GumProjectSave!.Screens.Add(title);
        return title;
    }

    // Every dialog, Output line and retried action, in order.
    private List<string> RecordMessagesAndRetries(MessageDialogResult answer)
    {
        List<string> log = new();
        _guiCommands.Setup(x => x.PrintOutput(It.IsAny<string>())).Callback<string>(message => log.Add("output: " + message));
        _dialogService.Setup(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()))
            .Callback<string, string?, MessageDialogStyle?>((message, title, _) => log.Add($"dialog {title}: {message}"))
            .Returns(answer);
        _retryService.Setup(x => x.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>()))
            .Callback<Action, int>((action, _) =>
            {
                log.Add("retry");
                action();
            });
        return log;
    }

    private static ComponentSave AddComponent(string name)
    {
        ComponentSave component = new() { Name = name, BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        ObjectFinder.Self.GumProjectSave!.Components.Add(component);
        return component;
    }

    private GeneratedCodeFolders CreateGeneratedCodeFolders()
    {
        RunRetriedActions();
        StandardElementSave container = new() { Name = "Container" };
        container.States.Add(new StateSave { Name = "Default", ParentContainer = container });
        GumProjectSave project = new();
        project.StandardElements.Add(container);
        ObjectFinder.Self.GumProjectSave = project;
        return new GeneratedCodeFolders();
    }

    private void RunRetriedActions() => _retryService
        .Setup(x => x.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>()))
        .Callback<Action, int>((action, _) => action());

    // A temp Code Project Root with separate generated and custom folders, stored with the backslashes Windows saves.
    private sealed class GeneratedCodeFolders : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "GumCodeGenerationServiceTests_" + Guid.NewGuid().ToString("N"));

        public GeneratedCodeFolders()
        {
            Directory.CreateDirectory(_root);
            Settings = new CodeOutputProjectSettings
            {
                CodeProjectRoot = _root + Path.DirectorySeparatorChar,
                GeneratedCodeFolder = @"Gum\Gen\",
                CustomCodeFolder = @"Gum\Custom\",
                OutputLibrary = OutputLibrary.GumForms,
                ObjectInstantiationType = ObjectInstantiationType.FindByName,
            };
            // What loading the settings from their .codsj does.
            Settings.NormalizePathSeparators();
        }

        public CodeOutputProjectSettings Settings { get; }

        public string[] Files() => Directory.GetFiles(_root, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(_root, path).Replace('\\', '/')).OrderBy(path => path, StringComparer.Ordinal).ToArray();

        public string FullPath(string relativePath) => Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));

        public string Read(string relativePath) => File.ReadAllText(Path.Combine(_root, relativePath));

        public void Write(string relativePath, string text) => File.WriteAllText(Path.Combine(_root, relativePath), text);

        // A folder (path ending in '/') takes a file's place, or a file takes a folder's.
        public void Block(string relativePath)
        {
            string path = Path.Combine(_root, relativePath.TrimEnd('/'));
            if (relativePath.EndsWith(".cs/", StringComparison.Ordinal))
            {
                Directory.CreateDirectory(path);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, "a file where the folder goes");
            }
        }

        public void Delete(string relativePath) => File.Delete(Path.Combine(_root, relativePath));

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void GenerateCodeForAllElements_WhenAnElementCannotBeGenerated_DoesNotCountIt()
    {
        ComponentSave component = CreateBehaviorlessSpriteComponent();

        int count = _codeGenerationService.GenerateCodeForAllElements(
            ObjectFinder.Self.GumProjectSave!, CreateFormsSettings());

        count.ShouldBe(0);
        _guiCommands.Verify(
            x => x.PrintOutput(It.Is<string>(m => m.Contains(component.Name))), Times.Once);
    }

    [Fact]
    public void GenerateCodeForElement_UnsupportedFormsBaseType_PrintsErrorAndWritesNothing()
    {
        ComponentSave component = CreateBehaviorlessSpriteComponent();

        _codeGenerationService.GenerateCodeForElement(
            component, new CodeOutputElementSettings(), CreateFormsSettings(), showPopups: false);

        _guiCommands.Verify(
            x => x.PrintOutput(It.Is<string>(m => m.Contains("MySprite") && m.Contains("must either inherit from Container"))),
            Times.Once);
        _retryService.Verify(x => x.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void GenerateCodeForElement_CategoryNamedLikeItsGumFormsClass_PrintsErrorAndWritesNothing()
    {
        // Gum Forms names the class "MyComponent", so the nested enum "MyComponent" is CS0542 (#7141).
        ComponentSave component = CreateComponent();
        component.Categories.Add(new StateSaveCategory { Name = "MyComponent" });

        _codeGenerationService.GenerateCodeForElement(
            component, new CodeOutputElementSettings(), CreateFormsSettings(), showPopups: false);

        _guiCommands.Verify(
            x => x.PrintOutput(It.Is<string>(m => m.Contains("Category \"MyComponent\" generates"))),
            Times.Once);
        _retryService.Verify(x => x.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void GenerateCodeForElement_UnsupportedFormsBaseType_AndShowPopups_ShowsErrorInDialog()
    {
        ComponentSave component = CreateBehaviorlessSpriteComponent();

        _codeGenerationService.GenerateCodeForElement(
            component, new CodeOutputElementSettings(), CreateFormsSettings(), showPopups: true);

        _dialogService.Verify(
            x => x.ShowMessage(It.Is<string>(m => m.Contains("MySprite")), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()),
            Times.Once);
        _retryService.Verify(x => x.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>()), Times.Never);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void GenerateCodeForElement_WithEmptyCodeProjectRoot_AndShowPopups_ShowsErrorMessage(string? codeProjectRoot)
    {
        var element = CreateComponent();
        var elementSettings = new CodeOutputElementSettings();
        var projectSettings = new CodeOutputProjectSettings { CodeProjectRoot = codeProjectRoot! };

        _codeGenerationService.GenerateCodeForElement(element, elementSettings, projectSettings, showPopups: true);

        _dialogService.Verify(
            x => x.ShowMessage("You must first specify a Code Project Root before generating code", null, null),
            Times.Once);
        _guiCommands.Verify(x => x.PrintOutput(It.IsAny<string>()), Times.Never);
        _retryService.Verify(x => x.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public void GenerateCodeForElement_WithEmptyCodeProjectRoot_AndNoPopups_DoesNotShowDialog()
    {
        var element = CreateComponent();
        var elementSettings = new CodeOutputElementSettings();
        var projectSettings = new CodeOutputProjectSettings(); // CodeProjectRoot defaults to empty

        _codeGenerationService.GenerateCodeForElement(element, elementSettings, projectSettings, showPopups: false);

        _dialogService.Verify(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()), Times.Never);
        _guiCommands.Verify(x => x.PrintOutput(It.IsAny<string>()), Times.Never);
        _retryService.Verify(x => x.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>()), Times.Never);
    }
}
