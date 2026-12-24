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
using ToolsUtilities;

namespace Gum.Presentation.Tests;

/// <summary>
/// Tests for RenameService, which reconciles an element's generated and custom code files on disk
/// when the element's identity (name, containing folder, BaseType) changes. The HandleRename tests
/// run against a real temporary directory so they exercise the whole path - file move, header
/// rewrite, and regeneration - rather than just the string rewriting.
/// </summary>
public class RenameServiceTests : BaseTestClass
{
    private readonly Mock<IDialogService> _dialogService = new();
    private readonly Mock<IFileCommands> _fileCommands = new();
    private readonly Mock<IGuiCommands> _guiCommands = new();
    private readonly RenameService _renameService;
    private readonly string _codeProjectRoot;

    public RenameServiceTests()
    {
        _codeProjectRoot = Path.Combine(Path.GetTempPath(), "GumRenameServiceTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_codeProjectRoot);

        // The real recycle bin removes the file, so the fake does too - otherwise a move onto the
        // recycled path would fail with "file already exists".
        _fileCommands
            .Setup(x => x.MoveToRecycleBin(It.IsAny<FilePath>()))
            .Callback<FilePath>(filePath => File.Delete(filePath.FullPath));

        Mock<INameVerifier> nameVerifier = new();
        string whyNotValid;
        CommonValidationError error;
        nameVerifier
            .Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error))
            .Returns(true);

        Mock<IRetryService> retryService = new();
        retryService
            .Setup(r => r.TryMultipleTimes(It.IsAny<Action>(), It.IsAny<int>()))
            .Callback<Action, int>((action, _) => action());

        CodeGenerationNameVerifier codeGenNameVerifier = new(nameVerifier.Object);
        // Production's project directory always carries a trailing separator (it comes from
        // FileManager.GetDirectory), and element XML paths are built by string concatenation.
        FixedProjectDirectoryProvider directoryProvider = new(_codeProjectRoot + Path.DirectorySeparatorChar);
        CodeOutputElementSettingsManager elementSettingsManager = new(directoryProvider);
        LocalizationService localizationService = new();

        CodeGenerator codeGenerator = new(
            codeGenNameVerifier,
            localizationService,
            elementSettingsManager,
            directoryProvider);

        CustomCodeGenerator customCodeGenerator = new(codeGenerator, codeGenNameVerifier);

        CodeGenerationService codeGenerationService = new(
            _guiCommands.Object,
            codeGenerator,
            _dialogService.Object,
            customCodeGenerator,
            codeGenNameVerifier,
            directoryProvider,
            retryService.Object);

        _renameService = new RenameService(
            codeGenerationService,
            codeGenerator,
            customCodeGenerator,
            codeGenNameVerifier,
            _dialogService.Object,
            directoryProvider,
            _fileCommands.Object);
    }

    public override void Dispose()
    {
        base.Dispose();
        if (Directory.Exists(_codeProjectRoot))
        {
            Directory.Delete(_codeProjectRoot, recursive: true);
        }
    }

    /// <summary>
    /// Builds an element with a Default state and registers it in ObjectFinder, which the rename and
    /// generation paths both consult.
    /// </summary>
    private ComponentSave GivenComponentInProject(string name)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });

        GumProjectSave project = new GumProjectSave { FullFileName = Path.Combine(_codeProjectRoot, "Test.gumx") };
        project.Components.Add(component);
        ObjectFinder.Self.GumProjectSave = project;

        return component;
    }

    private CodeOutputProjectSettings GivenProjectSettings(string rootNamespace, bool appendFolderToNamespace)
    {
        return new CodeOutputProjectSettings
        {
            CodeProjectRoot = _codeProjectRoot + Path.DirectorySeparatorChar,
            RootNamespace = rootNamespace,
            AppendFolderToNamespace = appendFolderToNamespace,
            // GumForms names a component's class after the element, with no "Runtime" suffix,
            // so the file names below read the same as the element names.
            OutputLibrary = OutputLibrary.GumForms
        };
    }

    /// <summary>
    /// Writes a file under the temp code project root. The relative path is given with forward
    /// slashes and split here - a backslash is a legal file name character on macOS and Linux, so a
    /// "Components\MyComponent.cs" literal would create one oddly named file in the root rather than
    /// the nested file the test means.
    /// </summary>
    private void GivenFile(string relativePath, string contents)
    {
        string fullPath = Path.Combine(_codeProjectRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, contents);
    }

    /// <summary>Unreadable settings, its own or those of an element it uses, leave the code files alone (#9871).</summary>
    [Theory]
    [InlineData("OldName")]
    [InlineData("Used")]
    public void HandleRename_WhenCodeSettingsCannotBeRead_LeavesTheCodeFiles_AndSaysWhy(string unreadable)
    {
        ComponentSave element = GivenComponentUsingAnother("NewName");
        GivenFile("Components/OldName.cs", "partial class OldName\r\n{\r\n}\r\n");
        GivenFile("Components/OldName.Generated.cs", "//Code for OldName");
        GivenFile($"Components/{unreadable}.codsj", "{");

        _renameService.HandleRename(element, oldName: "OldName", GivenProjectSettings("MyGame", appendFolderToNamespace: true), VisualApi.Gum);

        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "OldName.cs")).ShouldBe("partial class OldName\r\n{\r\n}\r\n");
        File.Exists(Path.Combine(_codeProjectRoot, "Components", "OldName.Generated.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(_codeProjectRoot, "Components", "NewName.cs")).ShouldBeFalse();
        // The element's own settings file follows the element.
        string settingsFile = unreadable == "OldName" ? "NewName.codsj" : "Used.codsj";
        VerifyLeftAsTheyAre(settingsFile, "move this custom code file by hand",
            new FilePath(Path.Combine(_codeProjectRoot, "Components", "OldName.cs")).FullPath,
            new FilePath(Path.Combine(_codeProjectRoot, "Components", "NewName.cs")).FullPath);
    }

    /// <summary>Moving an element to another folder is a rename too.</summary>
    [Fact]
    public void HandleRename_ToAnotherFolderWithUnreadableCodeSettings_NamesBothCustomCodeFiles()
    {
        ComponentSave element = GivenComponentInProject("Menus/Button");
        GivenFile("Components/Button.cs", "partial class Button\r\n{\r\n}\r\n");
        GivenFile("Components/Menus/Button.codsj", "{");

        _renameService.HandleRename(element, oldName: "Button", GivenProjectSettings("MyGame", appendFolderToNamespace: true), VisualApi.Gum);

        VerifyLeftAsTheyAre("Button.codsj",
            new FilePath(Path.Combine(_codeProjectRoot, "Components", "Button.cs")).FullPath,
            new FilePath(Path.Combine(_codeProjectRoot, "Components", "Menus", "Button.cs")).FullPath);
    }

    /// <summary>The unreadable settings may put the custom code somewhere else, so the message can't name it.</summary>
    [Fact]
    public void HandleRename_WhenTheCustomCodeFileIsNotAtItsDefaultPath_SaysToRenameItByHand()
    {
        ComponentSave element = GivenComponentInProject("NewName");
        GivenFile("Components/OldName.codsj", "{");

        _renameService.HandleRename(element, oldName: "OldName", GivenProjectSettings("MyGame", appendFolderToNamespace: true), VisualApi.Gum);

        VerifyLeftAsTheyAre("NewName.codsj", "rename the element's custom code file by hand if it has one");
    }

    [Theory]
    [InlineData("MyComponent")]
    [InlineData("Used")]
    public void HandleVariableSet_WhenBaseTypeChangedAndCodeSettingsCannotBeRead_LeavesTheCodeFiles_AndSaysWhy(string unreadable)
    {
        ComponentSave element = GivenComponentUsingAnother("MyComponent");
        element.BaseType = "Rectangle";
        const string customCode = "partial class MyComponent : Container\r\n{\r\n}\r\n";
        GivenFile("Components/MyComponent.cs", customCode);
        GivenFile($"Components/{unreadable}.codsj", "null");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        projectSettings.InheritanceLocation = InheritanceLocation.InCustomCode;

        _renameService.HandleVariableSet(element, instance: null, "BaseType", oldValue: "Container", projectSettings);

        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "MyComponent.cs")).ShouldBe(customCode);
        element.BaseType.ShouldBe("Rectangle");
        VerifyLeftAsTheyAre(unreadable + ".codsj", "generate the code again", "names the old base class");
    }

    private ComponentSave GivenComponentUsingAnother(string name)
    {
        ComponentSave element = GivenComponentInProject(name);
        ComponentSave used = new ComponentSave { Name = "Used", BaseType = "Container" };
        used.States.Add(new StateSave { Name = "Default", ParentContainer = used });
        ObjectFinder.Self.GumProjectSave!.Components.Add(used);
        element.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Used", ParentContainer = element });
        return element;
    }

    // Migrate Code Files finds nothing to do in any of these cases, or lists the custom code for deletion.
    private void VerifyLeftAsTheyAre(string settingsFile, params string[] steps) =>
        _dialogService.Verify(x => x.ShowMessage(
            It.Is<string>(message => message.Contains("its code files were left as they are") && message.Contains(settingsFile) &&
                steps.All(step => message.Contains(step)) && !message.Contains("Migrate Code Files")),
            It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()), Times.Once);

    [Fact]
    public void HandleRename_WhenCollidingFileCannotBeRecycled_ShowsAnExplanatoryMessage()
    {
        GivenFile("Components/OldName.cs", "partial class OldName\r\n{\r\n}\r\n");
        GivenFile("Components/NewName.cs", "//already at the rename target, and locked");

        ComponentSave element = GivenComponentInProject("NewName");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);

        string? errorMessage = null;
        _dialogService
            .Setup(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()))
            .Callback<string, string, MessageDialogStyle?>((message, _, style) =>
            {
                // A null style is the plain error popup; the overwrite prompt uses YesNo.
                if (style == null)
                {
                    errorMessage = message;
                }
            })
            .Returns(MessageDialogResult.Affirmative);

        _fileCommands
            .Setup(x => x.MoveToRecycleBin(It.IsAny<FilePath>()))
            .Throws(new UnauthorizedAccessException("Access to the path is denied."));

        _renameService.HandleRename(element, oldName: "OldName", projectSettings, VisualApi.Gum);

        errorMessage.ShouldNotBeNull();
        errorMessage.ShouldContain("NewName.cs");
        errorMessage.ShouldContain("read-only");
        // A raw exception dump names the exception type and its stack; the user gets a sentence.
        errorMessage.ShouldNotContain(nameof(UnauthorizedAccessException));
    }

    [Fact]
    public void HandleRename_WhenElementMovedOutOfFolderToRoot_UpdatesNamespace()
    {
        GivenFile("Components/Widgets/MyComponent.cs",
            "namespace MyGame.Components.Widgets\r\n" +
            "{\r\n" +
            "    partial class MyComponent\r\n" +
            "    {\r\n" +
            "    }\r\n" +
            "}\r\n");

        ComponentSave element = GivenComponentInProject("MyComponent");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);

        _renameService.HandleRename(element, oldName: "Widgets/MyComponent", projectSettings, VisualApi.Gum);

        File.Exists(Path.Combine(_codeProjectRoot, "Components", "Widgets", "MyComponent.cs")).ShouldBeFalse();

        string movedCustomCode = File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "MyComponent.cs"));
        movedCustomCode.ShouldContain("namespace MyGame.Components\r");
        movedCustomCode.ShouldNotContain("Widgets");
    }

    [Fact]
    public void HandleRename_WhenElementMovedToFolder_MovesCustomFileAndUpdatesNamespaceToMatchGeneratedFile()
    {
        GivenFile("Components/MyComponent.cs",
            "namespace MyGame.Components\r\n" +
            "{\r\n" +
            "    partial class MyComponent\r\n" +
            "    {\r\n" +
            "        partial void CustomInitialize()\r\n" +
            "        {\r\n" +
            "            HandWrittenMarker();\r\n" +
            "        }\r\n" +
            "    }\r\n" +
            "}\r\n");
        GivenFile("Components/MyComponent.Generated.cs", "//stale generated file");

        // The tool renames the element (folder moves arrive as a rename to "Folder/Name") before
        // notifying the rename service, so the element already carries its new identity here.
        ComponentSave element = GivenComponentInProject("Widgets/MyComponent");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);

        _renameService.HandleRename(element, oldName: "MyComponent", projectSettings, VisualApi.Gum);

        // HandleRename funnels every failure into an error dialog, so a quiet run is part of the assertion.
        _dialogService.Verify(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()), Times.Never);

        File.Exists(Path.Combine(_codeProjectRoot, "Components", "MyComponent.cs")).ShouldBeFalse();
        File.Exists(Path.Combine(_codeProjectRoot, "Components", "MyComponent.Generated.cs")).ShouldBeFalse();

        string movedCustomCode = File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Widgets", "MyComponent.cs"));
        movedCustomCode.ShouldContain("namespace MyGame.Components.Widgets");
        movedCustomCode.ShouldNotContain("namespace MyGame.Components\r");
        movedCustomCode.ShouldContain("partial class MyComponent");
        movedCustomCode.ShouldContain("HandWrittenMarker();");

        // The whole point of the namespace rewrite: the two partials must still declare the same type.
        string regeneratedCode = File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Widgets", "MyComponent.Generated.cs"));
        regeneratedCode.ShouldContain("namespace MyGame.Components.Widgets");
    }

    [Theory]
    [InlineData("GumCodeGen/", "GumCodeGen/Components")]
    [InlineData("Gum", "GumComponents")]
    public void HandleRename_WithAPrefix_MovesTheCodeWithinTheFolderAndKeepsTheNamespace(string prefix, string componentsFolder)
    {
        string codeFolder = Path.Combine(componentsFolder.Split('/'));
        GivenFile(componentsFolder + "/MyComponent.cs",
            "namespace MyGame.Components\r\n" +
            "{\r\n" +
            "    partial class MyComponent\r\n" +
            "    {\r\n" +
            "        partial void CustomInitialize()\r\n" +
            "        {\r\n" +
            "            HandWrittenMarker();\r\n" +
            "        }\r\n" +
            "    }\r\n" +
            "}\r\n");
        GivenFile(componentsFolder + "/MyComponent.Generated.cs", "//stale generated file");
        // The per-element settings sit next to the element in the Gum project, not in the code folder.
        GivenFile("Components/MyComponent.codsj", "{\"UsingStatements\":\"using MovedSettingsMarker;\"}");

        ComponentSave element = GivenComponentInProject("Widgets/MyComponent");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        projectSettings.GeneratedCodeFolderPrefix = prefix;

        _renameService.HandleRename(element, oldName: "MyComponent", projectSettings, VisualApi.Gum);

        _dialogService.Verify(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()), Times.Never);
        File.Exists(Path.Combine(_codeProjectRoot, codeFolder, "MyComponent.cs")).ShouldBeFalse();
        File.Exists(Path.Combine(_codeProjectRoot, codeFolder, "MyComponent.Generated.cs")).ShouldBeFalse();
        string movedCustomCode = File.ReadAllText(Path.Combine(_codeProjectRoot, codeFolder, "Widgets", "MyComponent.cs"));
        movedCustomCode.ShouldContain("namespace MyGame.Components.Widgets");
        movedCustomCode.ShouldNotContain("namespace MyGame.Gum");
        movedCustomCode.ShouldContain("HandWrittenMarker();");
        string regeneratedCode = File.ReadAllText(Path.Combine(_codeProjectRoot, codeFolder, "Widgets", "MyComponent.Generated.cs"));
        regeneratedCode.ShouldContain("namespace MyGame.Components.Widgets");
        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Widgets", "MyComponent.codsj")).ShouldContain("MovedSettingsMarker");
    }

    [Fact]
    public void HandleRename_WithACustomFolder_MovesEachHalfWithinItsOwnFolder()
    {
        GivenFile("Mine/Components/OldName.cs",
            "namespace MyGame.Components\r\n" +
            "{\r\n" +
            "    partial class OldName\r\n" +
            "    {\r\n" +
            "        partial void CustomInitialize()\r\n" +
            "        {\r\n" +
            "            HandWrittenMarker();\r\n" +
            "        }\r\n" +
            "    }\r\n" +
            "}\r\n");
        GivenFile("Gen/Components/OldName.Generated.cs", "//stale generated file");

        ComponentSave element = GivenComponentInProject("NewName");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        projectSettings.GeneratedCodeFolder = "Gen";
        projectSettings.CustomCodeFolder = "Mine";

        _renameService.HandleRename(element, oldName: "OldName", projectSettings, VisualApi.Gum);

        File.Exists(Path.Combine(_codeProjectRoot, "Mine", "Components", "OldName.cs")).ShouldBeFalse();
        File.Exists(Path.Combine(_codeProjectRoot, "Gen", "Components", "OldName.Generated.cs")).ShouldBeFalse();
        string movedCustomCode = File.ReadAllText(Path.Combine(_codeProjectRoot, "Mine", "Components", "NewName.cs"));
        movedCustomCode.ShouldContain("partial class NewName");
        movedCustomCode.ShouldContain("HandWrittenMarker();");
        File.Exists(Path.Combine(_codeProjectRoot, "Gen", "Components", "NewName.Generated.cs")).ShouldBeTrue();
        File.Exists(Path.Combine(_codeProjectRoot, "Gen", "Components", "NewName.cs")).ShouldBeFalse("the custom file never lands beside the generated one");
    }

    [Fact]
    public void HandleRename_WithAPrefix_RenamesAnElementInPlace()
    {
        GivenFile("GumComponents/OldName.cs",
            "namespace MyGame.Components\r\n" +
            "{\r\n" +
            "    partial class OldName\r\n" +
            "    {\r\n" +
            "        partial void CustomInitialize()\r\n" +
            "        {\r\n" +
            "            HandWrittenMarker();\r\n" +
            "        }\r\n" +
            "    }\r\n" +
            "}\r\n");
        GivenFile("GumComponents/OldName.Generated.cs", "//stale generated file");

        ComponentSave element = GivenComponentInProject("NewName");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        projectSettings.GeneratedCodeFolderPrefix = "Gum";

        _renameService.HandleRename(element, oldName: "OldName", projectSettings, VisualApi.Gum);

        File.Exists(Path.Combine(_codeProjectRoot, "GumComponents", "OldName.cs")).ShouldBeFalse();
        File.Exists(Path.Combine(_codeProjectRoot, "GumComponents", "OldName.Generated.cs")).ShouldBeFalse();
        string movedCustomCode = File.ReadAllText(Path.Combine(_codeProjectRoot, "GumComponents", "NewName.cs"));
        movedCustomCode.ShouldContain("partial class NewName");
        movedCustomCode.ShouldContain("HandWrittenMarker();");
        File.Exists(Path.Combine(_codeProjectRoot, "GumComponents", "NewName.Generated.cs")).ShouldBeTrue();
        Directory.Exists(Path.Combine(_codeProjectRoot, "Components")).ShouldBeFalse("nothing is written to the default folder");
    }

    [Fact]
    public void HandleRename_WhenElementMovedToFolder_MovesElementSettingsFile()
    {
        // The .codsj holding per-element code settings sits next to the element XML, so it has to
        // follow the element into its new folder or the settings silently revert to defaults.
        GivenFile("Components/MyComponent.codsj", "{\"UsingStatements\":\"using MovedSettingsMarker;\"}");

        ComponentSave element = GivenComponentInProject("Widgets/MyComponent");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);

        _renameService.HandleRename(element, oldName: "MyComponent", projectSettings, VisualApi.Gum);

        File.Exists(Path.Combine(_codeProjectRoot, "Components", "MyComponent.codsj")).ShouldBeFalse();
        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Widgets", "MyComponent.codsj"))
            .ShouldContain("MovedSettingsMarker");
    }

    [Fact]
    public void HandleRename_WhenElementRenamedInPlace_MovesElementSettingsFile()
    {
        GivenFile("Components/OldName.codsj", "{\"UsingStatements\":\"using RenamedSettingsMarker;\"}");

        ComponentSave element = GivenComponentInProject("NewName");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);

        _renameService.HandleRename(element, oldName: "OldName", projectSettings, VisualApi.Gum);

        File.Exists(Path.Combine(_codeProjectRoot, "Components", "OldName.codsj")).ShouldBeFalse();
        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "NewName.codsj"))
            .ShouldContain("RenamedSettingsMarker");
    }

    [Fact]
    public void HandleRename_WhenElementRenamedInPlace_RenamesClassAndKeepsNamespace()
    {
        GivenFile("Components/OldName.cs",
            "namespace MyGame.Components\r\n" +
            "{\r\n" +
            "    partial class OldName\r\n" +
            "    {\r\n" +
            "        partial void CustomInitialize()\r\n" +
            "        {\r\n" +
            "            HandWrittenMarker();\r\n" +
            "        }\r\n" +
            "    }\r\n" +
            "}\r\n");

        ComponentSave element = GivenComponentInProject("NewName");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);

        _renameService.HandleRename(element, oldName: "OldName", projectSettings, VisualApi.Gum);

        File.Exists(Path.Combine(_codeProjectRoot, "Components", "OldName.cs")).ShouldBeFalse();

        string movedCustomCode = File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "NewName.cs"));
        movedCustomCode.ShouldContain("namespace MyGame.Components");
        movedCustomCode.ShouldContain("partial class NewName");
        movedCustomCode.ShouldNotContain("OldName");
        movedCustomCode.ShouldContain("HandWrittenMarker();");
    }

    // A custom file in the global namespace gets the generated half's namespace when its element is renamed (#9173).
    [Fact]
    public void HandleRename_WhenTheCustomFileHasNoNamespace_AddsTheGeneratedNamespace()
    {
        GivenFile("Components/OldName.cs",
            "partial class OldName\r\n" +
            "{\r\n" +
            "    partial void CustomInitialize()\r\n" +
            "    {\r\n" +
            "        HandWrittenMarker();\r\n" +
            "    }\r\n" +
            "}\r\n");
        ComponentSave element = GivenComponentInProject("Widgets/NewName");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);

        _renameService.HandleRename(element, oldName: "OldName", projectSettings, VisualApi.Gum);

        string movedCustomCode = File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Widgets", "NewName.cs"));
        CustomCodeNamespace.GetDeclaredNamespace(movedCustomCode).ShouldBe("MyGame.Components.Widgets");
        movedCustomCode.ShouldContain("partial class NewName");
        movedCustomCode.ShouldContain("HandWrittenMarker();");
    }

    [Fact]
    public void HandleRename_WhenOnlyCasingChanges_KeepsCustomCodeAndCorrectsFileNameCasing()
    {
        GivenFile("Components/MyComponent.cs",
            "namespace MyGame.Components\r\n" +
            "{\r\n" +
            "    partial class MyComponent\r\n" +
            "    {\r\n" +
            "        partial void CustomInitialize()\r\n" +
            "        {\r\n" +
            "            HandWrittenMarker();\r\n" +
            "        }\r\n" +
            "    }\r\n" +
            "}\r\n");

        ComponentSave element = GivenComponentInProject("mycomponent");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);

        _renameService.HandleRename(element, oldName: "MyComponent", projectSettings, VisualApi.Gum);

        // Old and new point at the same physical file on a case-insensitive filesystem, so there is
        // nothing to overwrite - no prompt, and above all no delete of the user's code.
        _dialogService.Verify(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()), Times.Never);

        string customCodeDirectory = Path.Combine(_codeProjectRoot, "Components");
        File.ReadAllText(Path.Combine(customCodeDirectory, "mycomponent.cs")).ShouldContain("HandWrittenMarker();");
        Directory.GetFiles(customCodeDirectory, "*.cs").Select(Path.GetFileName).ShouldContain("mycomponent.cs");
    }

    [Fact]
    public void HandleRename_WhenTargetCustomFileExists_MovesItToTheRecycleBinRatherThanDeletingIt()
    {
        GivenFile("Components/OldName.cs",
            "namespace MyGame.Components\r\n" +
            "{\r\n" +
            "    partial class OldName\r\n" +
            "    {\r\n" +
            "        partial void CustomInitialize()\r\n" +
            "        {\r\n" +
            "            HandWrittenMarker();\r\n" +
            "        }\r\n" +
            "    }\r\n" +
            "}\r\n");
        GivenFile("Components/NewName.cs", "//already at the rename target");

        ComponentSave element = GivenComponentInProject("NewName");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);

        // MessageDialogStyle.YesNo hands back a new instance per call, so it cannot be matched by
        // value - match the overwrite prompt on its title instead.
        _dialogService
            .Setup(x => x.ShowMessage(It.IsAny<string>(), "Overwrite?", It.IsAny<MessageDialogStyle?>()))
            .Returns(MessageDialogResult.Affirmative);

        _renameService.HandleRename(element, oldName: "OldName", projectSettings, VisualApi.Gum);

        // Custom code is user-authored and Gum's undo does not restore files, so the overwritten
        // file has to be recoverable from the recycle bin.
        FilePath overwrittenFile = new FilePath(Path.Combine(_codeProjectRoot, "Components", "NewName.cs"));
        _fileCommands.Verify(x => x.MoveToRecycleBin(overwrittenFile), Times.Once);

        File.Exists(Path.Combine(_codeProjectRoot, "Components", "OldName.cs")).ShouldBeFalse();
        File.ReadAllText(overwrittenFile.FullPath).ShouldContain("HandWrittenMarker();");
    }

    [Fact]
    public void HandleRename_WithAppendFolderToNamespaceOff_LeavesNamespaceUnchangedAcrossFolderMove()
    {
        GivenFile("Components/MyComponent.cs",
            "namespace MyGame.Components\r\n" +
            "{\r\n" +
            "    partial class MyComponent\r\n" +
            "    {\r\n" +
            "    }\r\n" +
            "}\r\n");

        ComponentSave element = GivenComponentInProject("Widgets/MyComponent");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: false);

        _renameService.HandleRename(element, oldName: "MyComponent", projectSettings, VisualApi.Gum);

        string movedCustomCode = File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Widgets", "MyComponent.cs"));
        movedCustomCode.ShouldContain("namespace MyGame.Components\r");
        movedCustomCode.ShouldNotContain("Widgets");
    }

    [Fact]
    public void HandleRename_WithEmptyCodeProjectRoot_DoesNothing()
    {
        ComponentSave element = GivenComponentInProject("MyComponent");

        _renameService.HandleRename(
            element,
            oldName: "OldName",
            codeOutputProjectSettings: new CodeOutputProjectSettings(), // CodeProjectRoot defaults to empty
            visualApi: VisualApi.Gum);

        _dialogService.VerifyNoOtherCalls();
    }

    [Fact]
    public void HandleVariableSet_WhenBaseTypeChangedWithInheritanceInCustomCode_RewritesTheBaseType()
    {
        GivenFile("Components/MyComponent.cs",
            "namespace MyGame.Components\r\n" +
            "{\r\n" +
            "    partial class MyComponent : Container\r\n" +
            "    {\r\n" +
            "        partial void CustomInitialize()\r\n" +
            "        {\r\n" +
            "            HandWrittenMarker();\r\n" +
            "        }\r\n" +
            "    }\r\n" +
            "}\r\n");

        ComponentSave element = GivenComponentInProject("MyComponent");
        element.BaseType = "Rectangle";
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        projectSettings.InheritanceLocation = InheritanceLocation.InCustomCode;

        _renameService.HandleVariableSet(element, instance: null, "BaseType", oldValue: "Container", projectSettings);

        string customCode = File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "MyComponent.cs"));
        customCode.ShouldContain("HandWrittenMarker();");
        customCode.ShouldNotContain(": Container");
    }

    [Fact]
    public void UpdateHeadersInCustomCode_WithElementNamespaceOverride_UsesTheOverride()
    {
        ComponentSave element = GivenComponentInProject("Widgets/MyComponent");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        CodeOutputElementSettings elementSettings = new CodeOutputElementSettings { Namespace = "MyGame.Overridden" };
        string contents =
            "namespace MyGame.Components\r\n" +
            "{\r\n" +
            "    partial class MyComponent\r\n" +
            "    {\r\n" +
            "    }\r\n" +
            "}\r\n";

        string updated = _renameService.UpdateHeadersInCustomCode(contents, element, elementSettings, projectSettings);

        updated.ShouldContain("namespace MyGame.Overridden");
    }

    [Fact]
    public void UpdateHeadersInCustomCode_WithFileScopedNamespace_UpdatesNamespaceAndKeepsSemicolon()
    {
        ComponentSave element = GivenComponentInProject("Widgets/MyComponent");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        string contents =
            "namespace MyGame.Components;\r\n" +
            "\r\n" +
            "partial class MyComponent\r\n" +
            "{\r\n" +
            "}\r\n";

        string updated = _renameService.UpdateHeadersInCustomCode(contents, element, elementSettings: null, projectSettings);

        updated.ShouldContain("namespace MyGame.Components.Widgets;");
    }

    [Fact]
    public void UpdateHeadersInCustomCode_WithInheritanceInCustomCode_DoesNotDoubleUpTheBaseList()
    {
        ComponentSave element = GivenComponentInProject("Widgets/MyComponent");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        projectSettings.InheritanceLocation = InheritanceLocation.InCustomCode;
        string contents =
            "namespace MyGame.Components\r\n" +
            "{\r\n" +
            "    partial class MyComponent : SomeOldBase\r\n" +
            "    {\r\n" +
            "    }\r\n" +
            "}\r\n";

        string updated = _renameService.UpdateHeadersInCustomCode(contents, element, elementSettings: null, projectSettings);

        // Codegen owns the base list here, so its version replaces the old one instead of being
        // concatenated onto it (which would emit "X : New : Old" and not compile).
        updated.ShouldNotContain("SomeOldBase");
        updated.ShouldContain("partial class MyComponent : ");
    }

    [Fact]
    public void UpdateHeadersInCustomCode_WithInheritanceInGeneratedCode_KeepsUserAddedBaseType()
    {
        ComponentSave element = GivenComponentInProject("Widgets/MyComponent");
        // InheritanceLocation defaults to InGeneratedCode, so the generated partial owns the base list
        // and anything the user added to the custom partial (an interface, say) has to survive.
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        string contents =
            "namespace MyGame.Components\r\n" +
            "{\r\n" +
            "    partial class MyComponent : IDisposable\r\n" +
            "    {\r\n" +
            "    }\r\n" +
            "}\r\n";

        string updated = _renameService.UpdateHeadersInCustomCode(contents, element, elementSettings: null, projectSettings);

        updated.ShouldContain("partial class MyComponent : IDisposable");
    }

    [Fact]
    public void UpdateHeadersInCustomCode_WithNoRootNamespace_RemovesTheNamespaceToMatchTheGeneratedCode()
    {
        ComponentSave element = GivenComponentInProject("Widgets/MyComponent");
        // Without a RootNamespace the generated half is in the global namespace, so the custom half
        // must be too, or the two halves are separate classes (#9173).
        CodeOutputProjectSettings projectSettings = GivenProjectSettings(rootNamespace: string.Empty, appendFolderToNamespace: true);
        string contents =
            "namespace MyHandWrittenNamespace\r\n" +
            "{\r\n" +
            "    partial class MyComponent\r\n" +
            "    {\r\n" +
            "    }\r\n" +
            "}\r\n";

        string updated = _renameService.UpdateHeadersInCustomCode(contents, element, elementSettings: null, projectSettings);

        updated.ShouldBe("partial class MyComponent\r\n{\r\n}\r\n");
    }

    [Fact]
    public void UpdateHeadersInCustomCode_WithWindowsLineEndings_DoesNotStripTheCarriageReturn()
    {
        ComponentSave element = GivenComponentInProject("Widgets/MyComponent");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        string contents =
            "namespace MyGame.Components\r\n" +
            "{\r\n" +
            "    partial class MyComponent\r\n" +
            "    {\r\n" +
            "    }\r\n" +
            "}\r\n";

        string updated = _renameService.UpdateHeadersInCustomCode(contents, element, elementSettings: null, projectSettings);

        updated.ShouldContain("partial class MyComponent\r\n");
    }

    // Existing projects have block-namespace custom files and new stubs are file-scoped (#8512), so
    // every rewrite must work on both and keep the form the file already has.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HandleRename_WhenRenamedAndMovedToFolder_RewritesTheHeaderInTheFilesOwnNamespaceForm(bool fileScoped)
    {
        GivenFile("Components/OldName.cs", CustomCodeWithMarker("MyGame.Components", "partial class OldName", fileScoped));
        GivenFile("Components/OldName.Generated.cs", "//stale generated file");

        ComponentSave element = GivenComponentInProject("Widgets/NewName");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);

        _renameService.HandleRename(element, oldName: "OldName", projectSettings, VisualApi.Gum);

        _dialogService.Verify(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()), Times.Never);
        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Widgets", "NewName.cs"))
            .ShouldBe(CustomCodeWithMarker("MyGame.Components.Widgets", "partial class NewName", fileScoped));
        string regeneratedCode = File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Widgets", "NewName.Generated.cs"));
        regeneratedCode.ShouldContain("namespace MyGame.Components.Widgets");
        regeneratedCode.ShouldContain("partial class NewName");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HandleVariableSet_WhenBaseTypeChangedWithInheritanceInCustomCode_RewritesTheBaseTypeInTheFilesOwnNamespaceForm(bool fileScoped)
    {
        string original = CustomCodeWithMarker("MyGame.Components", "partial class MyComponent : SomeOldBase", fileScoped);
        GivenFile("Components/MyComponent.cs", original);

        ComponentSave element = GivenComponentInProject("MyComponent");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        projectSettings.InheritanceLocation = InheritanceLocation.InCustomCode;

        _renameService.HandleVariableSet(element, instance: null, "BaseType", oldValue: "Container", projectSettings);

        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "MyComponent.cs"))
            .ShouldBe(CustomCodeWithMarker("MyGame.Components", "partial class MyComponent : global::Gum.Forms.Controls.FrameworkElement", fileScoped));
    }

    [Fact]
    public void HandleRename_WhenTheCustomFileIsReadOnly_SaysWhatToChangeInIt_AndRegeneratesTheRest()
    {
        string original = CustomCodeWithMarker("MyGame.Components", "partial class OldName : IMine", fileScoped: true);
        GivenFile("Components/OldName.cs", original);
        string oldPath = Path.Combine(_codeProjectRoot, "Components", "OldName.cs");
        string newPath = Path.Combine(_codeProjectRoot, "Components", "Moved", "NewName.cs");
        ComponentSave element = GivenComponentInProject("Moved/NewName");
        ComponentSave user = new ComponentSave { Name = "User", BaseType = "Container" };
        user.States.Add(new StateSave { Name = "Default", ParentContainer = user });
        user.Instances.Add(new InstanceSave { Name = "Inner", BaseType = "Moved/NewName", ParentContainer = user });
        ObjectFinder.Self.GumProjectSave!.Components.Add(user);
        List<string> messages = RecordMessages();

        File.SetAttributes(oldPath, FileAttributes.ReadOnly);
        try
        {
            _renameService.HandleRename(element, oldName: "OldName", GivenProjectSettings("MyGame", appendFolderToNamespace: true), VisualApi.Gum);
        }
        finally
        {
            File.SetAttributes(File.Exists(newPath) ? newPath : oldPath, FileAttributes.Normal);
        }

        string message = messages.ShouldHaveSingleItem();
        message.ShouldContain(newPath);
        message.ShouldContain("Change \"partial class OldName : IMine\" to \"partial class NewName : IMine\".");
        message.ShouldContain("Change \"namespace MyGame.Components\" to \"namespace MyGame.Components.Moved\".");
        message.ShouldNotContain(nameof(UnauthorizedAccessException));
        File.ReadAllText(newPath).ShouldBe(original);
        File.ReadAllText(Path.ChangeExtension(newPath, ".Generated.cs")).ShouldContain("partial class NewName");
        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "User.Generated.cs")).ShouldContain("Moved.NewName");
    }

    // The base is declared in the generated half, so nothing in the custom file has to change.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HandleVariableSet_WhenTheCustomFileIsReadOnlyOrMissing_AndNeedsNoChange_SaysNothing(bool exists)
    {
        string path = Path.Combine(_codeProjectRoot, "Components", "MyComponent.cs");
        ComponentSave element = GivenComponentInProject("MyComponent");
        List<string> messages = RecordMessages();
        if (exists)
        {
            GivenFile("Components/MyComponent.cs", CustomCodeWithMarker("MyGame.Components", "partial class MyComponent", fileScoped: true));
            File.SetAttributes(path, FileAttributes.ReadOnly);
        }

        try
        {
            _renameService.HandleVariableSet(element, instance: null, "BaseType", oldValue: "Rectangle",
                GivenProjectSettings("MyGame", appendFolderToNamespace: true));
        }
        finally
        {
            if (exists)
            {
                File.SetAttributes(path, FileAttributes.Normal);
            }
        }

        messages.ShouldBeEmpty();
        File.Exists(path).ShouldBe(exists);
    }

    [Fact]
    public void HandleVariableSet_WhenTheReadOnlyCustomFileDeclaresTheOldBase_SaysWhatToChangeInIt()
    {
        string original = CustomCodeWithMarker("MyGame.Components", "partial class MyComponent : SomeOldBase", fileScoped: true);
        GivenFile("Components/MyComponent.cs", original);
        string path = Path.Combine(_codeProjectRoot, "Components", "MyComponent.cs");
        ComponentSave element = GivenComponentInProject("MyComponent");
        CodeOutputProjectSettings projectSettings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        projectSettings.InheritanceLocation = InheritanceLocation.InCustomCode;
        List<string> messages = RecordMessages();

        File.SetAttributes(path, FileAttributes.ReadOnly);
        try
        {
            _renameService.HandleVariableSet(element, instance: null, "BaseType", oldValue: "Container", projectSettings);
        }
        finally
        {
            File.SetAttributes(path, FileAttributes.Normal);
        }

        messages.ShouldHaveSingleItem().ShouldContain(
            "Change \"partial class MyComponent : SomeOldBase\" to \"partial class MyComponent : global::Gum.Forms.Controls.FrameworkElement\".");
        File.ReadAllText(path).ShouldBe(original);
    }

    // Deeper names its own base, which keeps its name.
    [Theory]
    [InlineData(InheritanceLocation.InCustomCode)]
    [InlineData(InheritanceLocation.InGeneratedCode)]
    public void HandleRename_WithDerivedComponents_ChangesOnlyTheBaseInTheirCustomCode(InheritanceLocation location)
    {
        bool inCustom = location == InheritanceLocation.InCustomCode;
        // Unix line endings, a byte order mark, the brace on the class line, and the old name in other places.
        string derivedCode = "// Card and OldCards\nnamespace MyGame.Components\n{\n" +
            "    partial class Derived" + (inCustom ? " : Card" : " :") + "/* a Card */" + (inCustom ? ", " : " ") + "ICardOwner { // Card\n" +
            "        string Card2 = \"Card\";\t\n    }\n    interface ICardOwner { }\n}";
        string deeperCode = CustomCodeWithoutMarker("partial class Deeper" + (inCustom ? " : Derived" : ""));
        GivenFile("Components/Card.cs", CustomCodeWithoutMarker("partial class Card" + (inCustom ? " : global::Gum.Forms.Controls.FrameworkElement" : "")));
        GivenFile("Components/Derived.cs", "");
        string derivedPath = Path.Combine(_codeProjectRoot, "Components", "Derived.cs");
        File.WriteAllText(derivedPath, derivedCode, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        GivenFile("Components/Deeper.cs", deeperCode);
        ComponentSave card = GivenComponentInProject("Moved/Panel");
        AddDerived(new ComponentSave { Name = "Derived", BaseType = "Moved/Panel" });
        AddDerived(new ComponentSave { Name = "Deeper", BaseType = "Derived" });
        CodeOutputProjectSettings settings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        settings.InheritanceLocation = location;

        _renameService.HandleRename(card, oldName: "Card", settings, VisualApi.Gum);

        _dialogService.Verify(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()), Times.Never);
        File.ReadAllBytes(derivedPath).ShouldBe(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(System.Text.Encoding.UTF8.GetBytes(
            derivedCode.Replace("Derived : Card", "Derived : global::MyGame.Components.Moved.Panel"))).ToArray());
        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Deeper.cs")).ShouldBe(deeperCode);
    }

    [Fact]
    public void HandleRename_WithADerivedScreen_UpdatesTheBaseInItsCustomCode()
    {
        GivenFile("Screens/Menu.cs", CustomCodeWithMarker("MyGame.Screens", "partial class Menu : global::MyGame.Screens.BaseScreen", fileScoped: true));
        GumProjectSave project = new GumProjectSave { FullFileName = Path.Combine(_codeProjectRoot, "Test.gumx") };
        ObjectFinder.Self.GumProjectSave = project;
        ScreenSave renamed = new ScreenSave { Name = "RootScreen" };
        AddDerived(renamed);
        AddDerived(new ScreenSave { Name = "Menu", BaseType = "RootScreen" });
        CodeOutputProjectSettings settings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        settings.InheritanceLocation = InheritanceLocation.InCustomCode;

        _renameService.HandleRename(renamed, oldName: "BaseScreen", settings, VisualApi.Gum);

        File.ReadAllText(Path.Combine(_codeProjectRoot, "Screens", "Menu.cs")).ShouldBe(
            CustomCodeWithMarker("MyGame.Screens", "partial class Menu : global::MyGame.Screens.RootScreen", fileScoped: true));
    }

    [Fact]
    public void HandleRename_WhenDerivedFilesAreReadOnlyOrMissing_ReportsTheReadOnlyOnesTogether_AndUpdatesTheRest()
    {
        string Code(string name) => CustomCodeWithMarker("MyGame.Components", $"partial class {name} : Card", fileScoped: true);
        string PathOf(string name) => Path.Combine(_codeProjectRoot, "Components", name + ".cs");
        ComponentSave card = GivenComponentInProject("Panel");
        foreach (string name in new[] { "LockedA", "LockedB", "Missing", "Free", "Manual" })
        {
            AddDerived(new ComponentSave { Name = name, BaseType = "Panel" },
                name == "Manual" ? GenerationBehavior.NeverGenerate : GenerationBehavior.GenerateManually);
            if (name != "Missing")
            {
                GivenFile($"Components/{name}.cs", Code(name));
            }
        }
        CodeOutputProjectSettings settings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        settings.InheritanceLocation = InheritanceLocation.InCustomCode;
        List<string> messages = RecordMessages();
        using CapturedToolLog log = new CapturedToolLog();

        File.SetAttributes(PathOf("LockedA"), FileAttributes.ReadOnly);
        File.SetAttributes(PathOf("LockedB"), FileAttributes.ReadOnly);
        try
        {
            _renameService.HandleRename(card, oldName: "Card", settings, VisualApi.Gum);
        }
        finally
        {
            File.SetAttributes(PathOf("LockedA"), FileAttributes.Normal);
            File.SetAttributes(PathOf("LockedB"), FileAttributes.Normal);
        }

        string message = messages.ShouldHaveSingleItem();
        foreach (string name in new[] { "LockedA", "LockedB" })
        {
            message.ShouldContain(PathOf(name));
            message.ShouldContain($"Change \"partial class {name} : Card\" to \"partial class {name} : global::MyGame.Components.Panel\".");
            File.ReadAllText(PathOf(name)).ShouldBe(Code(name));
        }
        File.ReadAllText(PathOf("Free")).ShouldContain("partial class Free : global::MyGame.Components.Panel\r\n");
        // Generation writes the missing stub, which already names the new base.
        File.ReadAllText(PathOf("Missing")).ShouldContain("partial class Missing : global::MyGame.Components.Panel");
        // Never generated, so its code is the user's alone.
        File.ReadAllText(PathOf("Manual")).ShouldBe(Code("Manual"));
        string[] lines = log.Lines("codegen.renameBase");
        lines.Length.ShouldBe(5);
        lines.Count(line => line.Contains("failed")).ShouldBe(2);
        lines.ShouldContain(line => line.Contains("Free: updated"));
        lines.ShouldContain(line => line.Contains("Manual: skipped"));
    }

    [Theory]
    [InlineData(": Old {", ": global::Gum.Forms.Controls.FrameworkElement {")]
    [InlineData("{", ": global::Gum.Forms.Controls.FrameworkElement {")]
    [InlineData("\n    : Old, IMine\n{", "\n    : global::Gum.Forms.Controls.FrameworkElement, IMine\n{")]
    public void HandleRename_WhenTheRenamedFileHasAnotherLayout_KeepsEverythingButTheHeaderNames(string header, string expectedHeader)
    {
        File.WriteAllText(Directory.CreateDirectory(Path.Combine(_codeProjectRoot, "Components")).FullName + "/OldName.cs",
            $"namespace MyGame.Components;\npartial class OldName {header} // mine\n}}", new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        ComponentSave element = GivenComponentInProject("NewName");
        CodeOutputProjectSettings settings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        settings.InheritanceLocation = InheritanceLocation.InCustomCode;

        _renameService.HandleRename(element, oldName: "OldName", settings, VisualApi.Gum);

        File.ReadAllBytes(Path.Combine(_codeProjectRoot, "Components", "NewName.cs")).ShouldBe(
            new byte[] { 0xEF, 0xBB, 0xBF }.Concat(System.Text.Encoding.UTF8.GetBytes(
                $"namespace MyGame.Components;\npartial class NewName {expectedHeader} // mine\n}}")).ToArray());
    }

    // The class named like the element is rewritten wherever it is, and no other one.
    [Theory]
    [InlineData("partial class Helper { }\npartial class {0} { }")]
    [InlineData("partial class Y : Card { }\npartial class {0} { }")]
    [InlineData("partial class {0} { }\npartial class Y : Card { }")]
    public void HandleRename_WhenAFileHasOtherPartialClasses_ChangesOnlyTheElementsOwn(string template)
    {
        string Code(string declaration) => "namespace MyGame.Components;\n" + template.Replace("{0} ", declaration);
        GivenFile("Components/Card.cs", Code("Card : Old "));
        GivenFile("Components/Derived.cs", Code("Derived : Card "));
        ComponentSave card = GivenComponentInProject("Panel");
        AddDerived(new ComponentSave { Name = "Derived", BaseType = "Panel" });
        CodeOutputProjectSettings settings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        settings.InheritanceLocation = InheritanceLocation.InCustomCode;
        using CapturedToolLog log = new CapturedToolLog();

        _renameService.HandleRename(card, oldName: "Card", settings, VisualApi.Gum);

        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Panel.cs")).ShouldBe(Code("Panel : global::Gum.Forms.Controls.FrameworkElement "));
        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Derived.cs")).ShouldBe(Code("Derived : global::MyGame.Components.Panel "));
        log.Lines("codegen.customHeader").ShouldHaveSingleItem().ShouldContain("updated");
        log.Lines("codegen.renameBase").ShouldHaveSingleItem().ShouldContain("updated");
    }

    // {0} is the element's own class, with its old or new name and base. Card is renamed to Moved/Panel.
    [Theory]
    [InlineData("namespace MyGame.Components;\npartial class {0} { }\npartial class {0} { }")]
    [InlineData("namespace MyGame.Components { partial class {0} { } }\nnamespace MyGame.Components { partial class {0} { } }")]
    [InlineData("namespace MyGame.Components;\npartial class {0} { }\npartial class {1} : IMine { }")]
    [InlineData("namespace MyGame.Components;\npartial class {1} { }\npartial class {0} { }")]
    [InlineData("namespace MyGame.Components;\npartial class {1} : IMine { }\npartial class {0} { }")]
    [InlineData("namespace MyGame.Components;\npartial class Outer { partial class {2} : Old { } }\npartial class {0} { }")]
    [InlineData("namespace Other { partial class {2} : Old { } }\nnamespace MyGame.Components { partial class {0} { } }")]
    [InlineData("namespace MyGame.Components;\npartial class {2}<T> { }\npartial class {0} { }")]
    [InlineData("namespace MyGame.Components;\n#if A\npartial class {0} {\n#else\npartial class {0} {\n#endif\n}")]
    public void HandleRename_FindsEveryDeclarationOfTheRightClass(string template)
    {
        string Code(string name, string baseList, string originalName) => template
            .Replace("{0}", $"{name} : {baseList}").Replace("{1}", name).Replace("{2}", originalName);
        GivenFile("Components/Card.cs", Code("Card", "FrameworkElement", "Card"));
        GivenFile("Components/Derived.cs", Code("Derived", "Card", "Derived"));
        ComponentSave card = GivenComponentInProject("Moved/Panel");
        AddDerived(new ComponentSave { Name = "Derived", BaseType = "Moved/Panel" });
        CodeOutputProjectSettings settings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        settings.InheritanceLocation = InheritanceLocation.InCustomCode;
        List<string> messages = RecordMessages();

        _renameService.HandleRename(card, oldName: "Card", settings, VisualApi.Gum);

        messages.ShouldBeEmpty();
        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Moved", "Panel.cs")).ShouldBe(
            Code("Panel", "global::Gum.Forms.Controls.FrameworkElement", "Card").Replace("namespace MyGame.Components", "namespace MyGame.Components.Moved"));
        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Derived.cs")).ShouldBe(
            Code("Derived", "global::MyGame.Components.Moved.Panel", "Derived"));
    }

    // Only the declaration that names the old base changes, whatever the other one's interface is called.
    [Theory]
    [InlineData("Card", "System.ComponentModel.INotifyPropertyChanged")]
    [InlineData("global::MyGame.Components.Card", "System.Collections.Generic.IEnumerable<int>")]
    [InlineData("Components.Card", "@IFoo")]
    [InlineData("Card", "Drawable")]
    [InlineData("IDCard", "Drawable")]
    [InlineData("IDCard", "IFoo")]
    public void HandleVariableSet_WhenTheBaseTypeChanges_KeepsTheInterfaceOfAnotherDeclaration(string oldBase, string interfaceName)
    {
        string Code(string baseName, bool baseFirst) => "namespace MyGame.Components;\n" + string.Join("\n",
            (baseFirst ? new[] { baseName, interfaceName } : new[] { interfaceName, baseName }).Select(name => $"partial class Derived : {name} {{ }}"));
        ComponentSave derived = GivenComponentInProject("Derived");
        derived.BaseType = "Second";
        AddDerived(new ComponentSave { Name = "Card", BaseType = "Container" });
        AddDerived(new ComponentSave { Name = "IDCard", BaseType = "Container" });
        AddDerived(new ComponentSave { Name = "Second", BaseType = "Container" });
        CodeOutputProjectSettings settings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        settings.InheritanceLocation = InheritanceLocation.InCustomCode;
        List<string> messages = RecordMessages();

        foreach (bool baseFirst in new[] { true, false })
        {
            GivenFile("Components/Derived.cs", Code(oldBase, baseFirst));

            _renameService.HandleVariableSet(derived, instance: null, "BaseType", oldValue: oldBase.Split('.').Last(), settings);

            File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Derived.cs")).ShouldBe(Code("global::MyGame.Components.Second", baseFirst));
        }
        messages.ShouldBeEmpty();
    }

    // No declaration names the old base Card. The base is added to the first one, unless that could declare two.
    [Theory]
    [InlineData("", " : Drawable", true)]
    [InlineData(" : Drawable", "", false)]
    [InlineData("", " : IDCard", false)]
    public void HandleVariableSet_WhenNoDeclarationNamesTheOldBase_NeverReplacesAnEntry(string first, string second, bool isAdded)
    {
        string Code(string firstList) => $"namespace MyGame.Components;\npartial class Derived{firstList} {{ }}\npartial class Derived{second} {{ }}";
        ComponentSave derived = GivenComponentInProject("Derived");
        derived.BaseType = "Second";
        AddDerived(new ComponentSave { Name = "Card", BaseType = "Container" });
        AddDerived(new ComponentSave { Name = "IDCard", BaseType = "Container" });
        AddDerived(new ComponentSave { Name = "Second", BaseType = "Container" });
        GivenFile("Components/Derived.cs", Code(first));
        CodeOutputProjectSettings settings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        settings.InheritanceLocation = InheritanceLocation.InCustomCode;
        List<string> messages = RecordMessages();

        _renameService.HandleVariableSet(derived, instance: null, "BaseType", oldValue: "Card", settings);

        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Derived.cs")).ShouldBe(
            Code(isAdded ? " : global::MyGame.Components.Second" : first));
        messages.Count.ShouldBe(isAdded ? 0 : 1);
        messages.ShouldAllBe(message => message.Contains("Make \"global::MyGame.Components.Second\" its base class"));
    }

    // The user renamed the class, or an earlier rename left it stale, so the file's only class is the element's.
    [Theory]
    [InlineData("Panel")]
    [InlineData("Moved/Card")]
    public void HandleRename_WhenTheOnlyClassHasAnotherName_UsesIt(string newName)
    {
        GivenFile("Components/Card.cs", "namespace Stale;\npartial class HandRenamed : FrameworkElement { }\npartial class HandRenamed { }");
        GivenFile("Components/Derived.cs", "namespace MyGame.Components;\npartial class OtherName : Card { }");
        ComponentSave card = GivenComponentInProject(newName);
        AddDerived(new ComponentSave { Name = "Derived", BaseType = newName });
        CodeOutputProjectSettings settings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        settings.InheritanceLocation = InheritanceLocation.InCustomCode;

        _renameService.HandleRename(card, oldName: "Card", settings, VisualApi.Gum);

        string className = newName.Split('/').Last();
        string qualified = "MyGame.Components." + newName.Replace('/', '.');
        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", newName + ".cs")).ShouldBe(
            $"namespace {qualified.Substring(0, qualified.LastIndexOf('.'))};\npartial class {className} : global::Gum.Forms.Controls.FrameworkElement {{ }}\npartial class {className} {{ }}");
        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Derived.cs")).ShouldBe(
            $"namespace MyGame.Components;\npartial class OtherName : global::{qualified} {{ }}");
    }

    [Theory]
    [InlineData("namespace MyGame.Components;\npartial class First : Card { }\npartial class Second { }")]
    [InlineData("namespace A { partial class {0} : Card { } }\nnamespace B { partial class {0} { } }")]
    public void HandleRename_WhenTheElementsClassCannotBeToldApart_LeavesTheFile_AndSaysWhatToChange(string template)
    {
        string own = template.Replace("{0}", "Card");
        string derived = template.Replace("{0}", "Derived");
        GivenFile("Components/Card.cs", own);
        GivenFile("Components/Derived.cs", derived);
        ComponentSave card = GivenComponentInProject("Panel");
        AddDerived(new ComponentSave { Name = "Derived", BaseType = "Panel" });
        CodeOutputProjectSettings settings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        settings.InheritanceLocation = InheritanceLocation.InCustomCode;
        List<string> messages = RecordMessages();

        _renameService.HandleRename(card, oldName: "Card", settings, VisualApi.Gum);

        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Panel.cs")).ShouldBe(own);
        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Derived.cs")).ShouldBe(derived);
        messages.Count.ShouldBe(2);
        messages[0].ShouldContain("Declare the element's class as \"partial class Panel : global::Gum.Forms.Controls.FrameworkElement\" in \"namespace MyGame.Components\".");
        messages[1].ShouldContain("change the base \"Card\" to \"global::MyGame.Components.Panel\".");
    }

    [Fact]
    public void HandleRename_WhenAnotherClassIsInAnotherNamespace_ChangesTheElementsNamespaceOnly()
    {
        GivenFile("Components/Card.cs", "namespace Other { partial class Helper { } }\nnamespace MyGame.Components { partial class Card { } }");

        _renameService.HandleRename(GivenComponentInProject("Moved/Panel"), oldName: "Card",
            GivenProjectSettings("MyGame", appendFolderToNamespace: true), VisualApi.Gum);

        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Moved", "Panel.cs")).ShouldBe(
            "namespace Other { partial class Helper { } }\nnamespace MyGame.Components.Moved { partial class Panel { } }");
    }

    [Fact]
    public void HandleRename_WithAPrimaryConstructor_KeepsItsParametersAndTheBaseArguments()
    {
        GivenFile("Components/Card.cs", "namespace MyGame.Components;\npartial class Card(int x) : Old(x), IMine { }");
        CodeOutputProjectSettings settings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        settings.InheritanceLocation = InheritanceLocation.InCustomCode;

        _renameService.HandleRename(GivenComponentInProject("Panel"), oldName: "Card", settings, VisualApi.Gum);

        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Panel.cs")).ShouldBe(
            "namespace MyGame.Components;\npartial class Panel(int x) : global::Gum.Forms.Controls.FrameworkElement(x), IMine { }");
    }

    [Theory]
    [InlineData("<T> : Card", "Change \"partial class Card<T> : Card\" to \"partial class Panel<T> : global::Gum.Forms.Controls.FrameworkElement\".",
        "Change \"partial class Derived<T> : Card\" to \"partial class Derived<T> : global::MyGame.Components.Panel\".")]
    [InlineData("\n#if A\n : Card\n#endif\n", "Make \"global::Gum.Forms.Controls.FrameworkElement\" its base class.",
        "Change its base \"Card\" to \"global::MyGame.Components.Panel\".")]
    public void HandleRename_WhenAClassIsGenericOrHasAConditionalBase_LeavesTheFile_AndSaysWhatToChange(
        string header, string ownEdit, string derivedEdit)
    {
        string own = $"namespace MyGame.Components;\npartial class Card{header} {{ }}";
        string derived = $"namespace MyGame.Components;\npartial class Derived{header} {{ }}";
        GivenFile("Components/Card.cs", own);
        GivenFile("Components/Derived.cs", derived);
        ComponentSave card = GivenComponentInProject("Panel");
        AddDerived(new ComponentSave { Name = "Derived", BaseType = "Panel" });
        CodeOutputProjectSettings settings = GivenProjectSettings("MyGame", appendFolderToNamespace: true);
        settings.InheritanceLocation = InheritanceLocation.InCustomCode;
        List<string> messages = RecordMessages();

        _renameService.HandleRename(card, oldName: "Card", settings, VisualApi.Gum);

        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Panel.cs")).ShouldBe(own);
        File.ReadAllText(Path.Combine(_codeProjectRoot, "Components", "Derived.cs")).ShouldBe(derived);
        messages.Count.ShouldBe(2);
        messages[0].ShouldContain(ownEdit);
        messages[0].ShouldContain("\"partial class Panel");
        messages[0].ShouldNotContain("read-only");
        messages[1].ShouldContain(derivedEdit);
    }

    private void AddDerived(ElementSave element, GenerationBehavior generationBehavior = GenerationBehavior.GenerateManually)
    {
        element.States.Add(new StateSave { Name = "Default", ParentContainer = element });
        GumProjectSave project = ObjectFinder.Self.GumProjectSave!;
        if (element is ScreenSave screen)
        {
            project.Screens.Add(screen);
        }
        else
        {
            project.Components.Add((ComponentSave)element);
        }
        GivenFile($"{(element is ScreenSave ? "Screens" : "Components")}/{element.Name}.codsj",
            "{\"GenerationBehavior\":" + (int)generationBehavior + "}");
    }

    private static string CustomCodeWithoutMarker(string classHeader) =>
        CustomCodeWithMarker("MyGame.Components", classHeader, fileScoped: true).Replace("HandWrittenMarker();", "");

    private List<string> RecordMessages()
    {
        List<string> messages = new List<string>();
        _dialogService
            .Setup(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()))
            .Callback<string, string, MessageDialogStyle?>((message, _, _) => messages.Add(message))
            .Returns(MessageDialogResult.Affirmative);
        return messages;
    }

    /// <summary>
    /// A custom code file holding hand-written code, laid out the way <see cref="CustomCodeGenerator"/>
    /// writes it in either namespace form.
    /// </summary>
    private static string CustomCodeWithMarker(string namespaceName, string classHeader, bool fileScoped) => fileScoped
        ? $"namespace {namespaceName};\r\n" +
          "\r\n" +
          $"{classHeader}\r\n" +
          "{\r\n" +
          "    partial void CustomInitialize()\r\n" +
          "    {\r\n" +
          "        HandWrittenMarker();\r\n" +
          "    }\r\n" +
          "}\r\n"
        : $"namespace {namespaceName}\r\n" +
          "{\r\n" +
          $"    {classHeader}\r\n" +
          "    {\r\n" +
          "        partial void CustomInitialize()\r\n" +
          "        {\r\n" +
          "            HandWrittenMarker();\r\n" +
          "        }\r\n" +
          "    }\r\n" +
          "}\r\n";
}
