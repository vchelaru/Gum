using CodeOutputPlugin.Manager;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Localization;
using Gum.Managers;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services.Dialogs;
using Moq;
using OrphanCodeFilePlugin;
using Shouldly;
using System;
using System.IO;
using System.Linq;
using ToolsUtilities;

namespace Gum.Presentation.Tests;

/// <summary>
/// Tests for <see cref="CustomCodeHeaderUpdater"/>, which rewrites custom code headers after a Code
/// tab edit changes the namespace or inheritance settings (issue #5855).
/// </summary>
public class CustomCodeHeaderUpdaterTests : BaseTestClass
{
    private const string Title = "Update Custom Code";

    private readonly string _tempDirectory;
    private readonly FilePath _projectFile;
    private readonly CodeFileBackupService _backupService;
    private readonly Mock<IElementCodeRegenerator> _regenerator = new();
    private readonly Mock<IDialogService> _dialogService = new();
    private readonly GumProjectSave _project;

    public CustomCodeHeaderUpdaterTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumHeaderUpdaterTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _projectFile = new FilePath(Path.Combine(_tempDirectory, "Game.gumx"));
        _backupService = new CodeFileBackupService(Path.Combine(_tempDirectory, "Backups"), () => DateTime.UtcNow);

        _project = new GumProjectSave();
        _project.Components.Add(CreateComponent("Controls/ButtonClose"));
        _project.Components.Add(CreateComponent("Controls/Icon"));
        _project.Components.Add(CreateComponent("Controls/Never"));
    }

    [Fact]
    public void Update_RewritesStaleCustomCode_BacksItUp_AndRegenerates_WhenConfirmed()
    {
        string oldCode = """
            namespace OldGame.Components.Controls
            {
                partial class ButtonClose
                {
                    partial void CustomInitialize()
                    {
                        Width = 10;
                    }
                }
            }
            """;
        FilePath stale = WriteFile("Components/Controls/ButtonClose.cs", oldCode);
        // Already in the new namespace, so it is neither listed nor touched.
        string current = "namespace MyGame.Components.Controls\n{\n    partial class Icon\n    {\n    }\n}\n";
        FilePath matching = WriteFile("Components/Controls/Icon.cs", current);
        // Never generated, so its generated half would not follow; left alone.
        string neverCode = "namespace OldGame.Components.Controls\n{\n    partial class Never\n    {\n    }\n}\n";
        FilePath never = WriteFile("Components/Controls/Never.cs", neverCode);
        WriteFile("Components/Controls/Never.codsj", "{ \"GenerationBehavior\": 0 }");
        CodeOutputProjectSettings settings = CreateProjectSettings();
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.Is<MessageDialogStyle>(s => s != null && s.AffirmativeText == "Update")))
            .Returns(MessageDialogResult.Affirmative);

        CreateUpdater().Update(_project, _projectFile, settings, "Root Namespace from OldGame to MyGame");

        _dialogService.Verify(d => d.ShowMessage(
            It.Is<string>(text => text.StartsWith("You changed Root Namespace from OldGame to MyGame.")
                && text.Contains("  Components/Controls/ButtonClose.cs") && !text.Contains("Icon.cs")),
            Title, It.IsAny<MessageDialogStyle>()));
        string rewritten = File.ReadAllText(stale.FullPath);
        rewritten.ShouldContain("namespace MyGame.Components.Controls");
        rewritten.ShouldContain("Width = 10;");
        File.ReadAllText(matching.FullPath).ShouldBe(current);
        File.ReadAllText(never.FullPath).ShouldBe(neverCode);
        _regenerator.Verify(r => r.Regenerate("Controls/ButtonClose", settings), Times.Once);
        _regenerator.Verify(r => r.Regenerate("Controls/Icon", It.IsAny<CodeOutputProjectSettings>()), Times.Never);

        // Restore would put back only the files, out of step with the setting, so the undo is changing the setting back (#9186).
        _dialogService.Verify(d => d.ShowMessage(
            It.Is<string>(text => text.StartsWith("Updated 1 file(s)")
                && text.Contains("To undo it, change the setting back (Root Namespace from OldGame to MyGame)")
                && !text.Contains("Restore Last Code File Migration")),
            Title, null));
        _backupService.List(_projectFile).ShouldHaveSingleItem();
        CreateMigrator().RestoreLast(_projectFile);
        _dialogService.Verify(d => d.ShowMessage("This project has no code file migration to restore.",
            "Restore Last Code File Migration", null));
        File.ReadAllText(stale.FullPath).ShouldBe(rewritten);
    }

    // Changing the element's Namespace back offers the update again and puts the custom file back in step (#9186).
    [Fact]
    public void Update_NamesAnElementWhoseCodeSettingsCannotBeRead_AndStillUpdatesTheOthers()
    {
        string untouched = CustomCode("OldGame", "partial class Icon", fileScoped: true);
        FilePath icon = WriteFile("Components/Controls/Icon.cs", untouched);
        WriteFile("Components/Controls/Icon.codsj", "{");
        FilePath button = WriteFile("Components/Controls/ButtonClose.cs", CustomCode("OldGame", "partial class ButtonClose", fileScoped: true));
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);

        CreateUpdater().Update(_project, _projectFile, CreateProjectSettings(), "Root Namespace from OldGame to MyGame");

        File.ReadAllText(icon.FullPath).ShouldBe(untouched);
        File.ReadAllText(button.FullPath).ShouldContain("namespace MyGame.Components.Controls");
        _dialogService.Verify(d => d.ShowMessage(It.Is<string>(text => text.Contains("\"Controls/Icon\"") && text.Contains("Icon.codsj")),
            Title, It.IsAny<MessageDialogStyle?>()), Times.Once);
    }

    [Fact]
    public void Update_PutsTheCustomFileBack_WhenAnElementsNamespaceIsClearedAndSetAgain()
    {
        string inUi = CustomCode("UI", "partial class ButtonClose", fileScoped: true);
        FilePath custom = WriteFile("Components/Controls/ButtonClose.cs", inUi);
        CodeOutputProjectSettings settings = CreateProjectSettings();
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);
        CustomCodeHeaderUpdater updater = CreateUpdater();

        WriteFile("Components/Controls/ButtonClose.codsj", "{ \"Namespace\": \"\", \"GenerationBehavior\": 2 }");
        updater.Update(_project, _projectFile, settings, "the Namespace of Controls/ButtonClose from UI to MyGame.Components.Controls");
        File.ReadAllText(custom.FullPath).ShouldBe(CustomCode("MyGame.Components.Controls", "partial class ButtonClose", fileScoped: true));

        WriteFile("Components/Controls/ButtonClose.codsj", "{ \"Namespace\": \"UI\", \"GenerationBehavior\": 2 }");
        updater.Update(_project, _projectFile, settings, "the Namespace of Controls/ButtonClose from MyGame.Components.Controls to UI");

        File.ReadAllText(custom.FullPath).ShouldBe(inUi);
    }

    // Changing the Root Namespace back offers the update again and puts the custom file back in step (#9186).
    [Fact]
    public void Update_PutsTheCustomFileBack_WhenTheRootNamespaceIsChangedBack()
    {
        string original = CustomCode("OldGame.Components.Controls", "partial class ButtonClose", fileScoped: false);
        FilePath custom = WriteFile("Components/Controls/ButtonClose.cs", original);
        CodeOutputProjectSettings settings = CreateProjectSettings();
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);
        CustomCodeHeaderUpdater updater = CreateUpdater();

        updater.Update(_project, _projectFile, settings, "Root Namespace from OldGame to MyGame");
        File.ReadAllText(custom.FullPath).ShouldBe(CustomCode("MyGame.Components.Controls", "partial class ButtonClose", fileScoped: false));

        settings.RootNamespace = "OldGame";
        updater.Update(_project, _projectFile, settings, "Root Namespace from MyGame to OldGame");

        File.ReadAllText(custom.FullPath).ShouldBe(original);
    }

    [Fact]
    public void Update_MovesTheBaseClassOutOfCustomCode_KeepingOtherBases()
    {
        FilePath custom = WriteFile("Components/Controls/ButtonClose.cs",
            "namespace MyGame.Components.Controls\n{\n    partial class ButtonClose : global::Gum.Forms.Controls.FrameworkElement, System.IDisposable\n    {\n    }\n}\n");
        CodeOutputProjectSettings settings = CreateProjectSettings();
        settings.InheritanceLocation = InheritanceLocation.InGeneratedCode;
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);

        CreateUpdater().Update(_project, _projectFile, settings, "Inheritance Location from InCustomCode to InGeneratedCode");

        File.ReadAllText(custom.FullPath).ShouldContain("partial class ButtonClose : System.IDisposable\n");
    }

    [Fact]
    public void Update_ChangesNothing_WhenDeclined_AndAsksNothing_WhenEveryFileMatches()
    {
        string oldCode = "namespace OldGame.Components.Controls\n{\n    partial class ButtonClose\n    {\n    }\n}\n";
        FilePath stale = WriteFile("Components/Controls/ButtonClose.cs", oldCode);
        CodeOutputProjectSettings settings = CreateProjectSettings();
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Negative);

        CustomCodeHeaderUpdater updater = CreateUpdater();
        updater.Update(_project, _projectFile, settings, "Root Namespace from OldGame to MyGame");
        File.ReadAllText(stale.FullPath).ShouldBe(oldCode);

        settings.RootNamespace = "OldGame";
        updater.Update(_project, _projectFile, settings, "Root Namespace from MyGame to OldGame");

        _dialogService.Verify(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle>()), Times.Once);
        _regenerator.VerifyNoOtherCalls();
        _backupService.List(_projectFile).ShouldBeEmpty();
    }

    // A namespace setting change rewrites the custom file and regenerates the generated file, for
    // both the root namespace and the folder suffix, keeping whichever namespace form the file uses (#8512).
    [Theory]
    [InlineData(false, "OldGame.Components.Controls", true, "MyGame.Components.Controls")]
    [InlineData(true, "OldGame.Components.Controls", true, "MyGame.Components.Controls")]
    [InlineData(false, "MyGame.Components.Controls", false, "MyGame.Components")]
    [InlineData(true, "MyGame.Components.Controls", false, "MyGame.Components")]
    public void Update_RewritesTheNamespaceInTheFilesOwnForm_AndRegenerates_WhenANamespaceSettingChanges(
        bool fileScoped, string oldNamespace, bool appendFolderToNamespace, string expectedNamespace)
    {
        FilePath custom = WriteFile("Components/Controls/ButtonClose.cs",
            CustomCode(oldNamespace, "partial class ButtonClose", fileScoped));
        CodeOutputProjectSettings settings = CreateProjectSettings();
        settings.AppendFolderToNamespace = appendFolderToNamespace;
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);

        CreateUpdater().Update(_project, _projectFile, settings, "a namespace setting");

        File.ReadAllText(custom.FullPath).ShouldBe(CustomCode(expectedNamespace, "partial class ButtonClose", fileScoped));
        _regenerator.Verify(r => r.Regenerate("Controls/ButtonClose", settings), Times.Once);
    }

    [Fact]
    public void Update_RewritesAMixedProject_KeepingEachFilesNamespaceForm()
    {
        FilePath block = WriteFile("Components/Controls/ButtonClose.cs",
            CustomCode("OldGame.Components.Controls", "partial class ButtonClose", fileScoped: false));
        FilePath fileScoped = WriteFile("Components/Controls/Icon.cs",
            CustomCode("OldGame.Components.Controls", "partial class Icon", fileScoped: true));
        CodeOutputProjectSettings settings = CreateProjectSettings();
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);

        CreateUpdater().Update(_project, _projectFile, settings, "Root Namespace from OldGame to MyGame");

        File.ReadAllText(block.FullPath).ShouldBe(CustomCode("MyGame.Components.Controls", "partial class ButtonClose", fileScoped: false));
        File.ReadAllText(fileScoped.FullPath).ShouldBe(CustomCode("MyGame.Components.Controls", "partial class Icon", fileScoped: true));
    }

    [Theory]
    [InlineData(false, InheritanceLocation.InCustomCode, "partial class ButtonClose", "partial class ButtonClose : global::Gum.Forms.Controls.FrameworkElement")]
    [InlineData(true, InheritanceLocation.InCustomCode, "partial class ButtonClose", "partial class ButtonClose : global::Gum.Forms.Controls.FrameworkElement")]
    [InlineData(false, InheritanceLocation.InGeneratedCode, "partial class ButtonClose : global::Gum.Forms.Controls.FrameworkElement, System.IDisposable", "partial class ButtonClose : System.IDisposable")]
    [InlineData(true, InheritanceLocation.InGeneratedCode, "partial class ButtonClose : global::Gum.Forms.Controls.FrameworkElement, System.IDisposable", "partial class ButtonClose : System.IDisposable")]
    public void Update_MovesTheBaseClass_InTheFilesOwnNamespaceForm_WhenInheritanceLocationChanges(
        bool fileScoped, InheritanceLocation newLocation, string oldHeader, string expectedHeader)
    {
        FilePath custom = WriteFile("Components/Controls/ButtonClose.cs",
            CustomCode("MyGame.Components.Controls", oldHeader, fileScoped));
        CodeOutputProjectSettings settings = CreateProjectSettings();
        settings.InheritanceLocation = newLocation;
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);

        CreateUpdater().Update(_project, _projectFile, settings, "Inheritance Location");

        File.ReadAllText(custom.FullPath).ShouldBe(CustomCode("MyGame.Components.Controls", expectedHeader, fileScoped));
    }

    // Written while the generated half declared the base, the list holds only interfaces, and every one stays.
    [Fact]
    public void Update_KeepsEveryInterface_WhenTheBaseMovesIntoCustomCode()
    {
        FilePath custom = WriteFile("Components/Controls/ButtonClose.cs",
            CustomCode("MyGame.Components.Controls", "partial class ButtonClose : System.IDisposable, IFoo", fileScoped: true));
        CodeOutputProjectSettings previous = CreateProjectSettings();
        previous.InheritanceLocation = InheritanceLocation.InGeneratedCode;
        CodeOutputProjectSettings settings = CreateProjectSettings();
        settings.InheritanceLocation = InheritanceLocation.InCustomCode;
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);

        CreateUpdater().Update(_project, _projectFile, settings, "Inheritance Location", previous);

        File.ReadAllText(custom.FullPath).ShouldBe(CustomCode("MyGame.Components.Controls",
            "partial class ButtonClose : global::Gum.Forms.Controls.FrameworkElement, System.IDisposable, IFoo", fileScoped: true));
    }

    // A custom file with no namespace is stale once its generated half has one, and gets the generator's form (#9173).
    [Fact]
    public void Update_AddsANamespaceToACustomFileThatHasNone()
    {
        FilePath custom = WriteFile("Components/Controls/ButtonClose.cs",
            "using System;\n\npartial class ButtonClose\n{\n    partial void CustomInitialize()\n    {\n        Width = 10;\n    }\n}\n");
        CodeOutputProjectSettings settings = CreateProjectSettings();
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);

        CreateUpdater().Update(_project, _projectFile, settings, "Root Namespace from (none) to MyGame");

        File.ReadAllText(custom.FullPath).ShouldBe(
            "using System;\n\nnamespace MyGame.Components.Controls;\n\npartial class ButtonClose\n{\n    partial void CustomInitialize()\n    {\n        Width = 10;\n    }\n}\n");
        _regenerator.Verify(r => r.Regenerate("Controls/ButtonClose", settings), Times.Once);
    }

    // With no namespace to generate into, the generated half is in the global namespace, so the custom half's namespace goes.
    [Fact]
    public void Update_RemovesTheNamespace_WhenTheRootNamespaceIsCleared()
    {
        FilePath custom = WriteFile("Components/Controls/ButtonClose.cs",
            CustomCode("MyGame.Components.Controls", "partial class ButtonClose", fileScoped: false));
        CodeOutputProjectSettings settings = CreateProjectSettings();
        settings.RootNamespace = "";
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);

        CreateUpdater().Update(_project, _projectFile, settings, "Root Namespace from MyGame to (none)");

        File.ReadAllText(custom.FullPath).ShouldBe(
            "partial class ButtonClose\n{\n    partial void CustomInitialize()\n    {\n        Width = 10;\n    }\n}\n");
    }

    // An element's own Namespace replaces the root and folder namespace, so a root change leaves its file alone.
    [Fact]
    public void Update_LeavesAnElementWithItsOwnNamespace_WhenTheRootNamespaceChanges()
    {
        string own = CustomCode("UI", "partial class ButtonClose", fileScoped: true);
        FilePath custom = WriteFile("Components/Controls/ButtonClose.cs", own);
        WriteFile("Components/Controls/ButtonClose.codsj", "{ \"Namespace\": \"UI\", \"GenerationBehavior\": 2 }");
        FilePath derived = WriteFile("Components/Controls/Icon.cs", CustomCode("OldGame.Components.Controls", "partial class Icon", fileScoped: true));
        CodeOutputProjectSettings settings = CreateProjectSettings();
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);

        CreateUpdater().Update(_project, _projectFile, settings, "Root Namespace from OldGame to MyGame");

        File.ReadAllText(custom.FullPath).ShouldBe(own);
        File.ReadAllText(derived.FullPath).ShouldContain("namespace MyGame.Components.Controls;");
        _regenerator.Verify(r => r.Regenerate("Controls/ButtonClose", It.IsAny<CodeOutputProjectSettings>()), Times.Never);
    }

    [Theory]
    [InlineData(true, "\r\n")]
    [InlineData(false, "\n")]
    public void Update_KeepsTheFilesByteOrderMarkAndLineEndings(bool byteOrderMark, string newLine)
    {
        string oldCode = CustomCode("OldGame.Components.Controls", "partial class ButtonClose", fileScoped: false).Replace("\n", newLine);
        string fullPath = Path.Combine(_tempDirectory, "Components", "Controls", "ButtonClose.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, oldCode, new System.Text.UTF8Encoding(byteOrderMark));
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);

        CreateUpdater().Update(_project, _projectFile, CreateProjectSettings(), "Root Namespace from OldGame to MyGame");

        byte[] bytes = File.ReadAllBytes(fullPath);
        (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF).ShouldBe(byteOrderMark);
        File.ReadAllText(fullPath).ShouldBe(oldCode.Replace("OldGame", "MyGame"));
    }

    // A file that cannot be written stops the update and puts back every file already written.
    [Fact]
    public void Update_ReportsAReadOnlyFile_AndPutsEveryFileBack()
    {
        string buttonCode = CustomCode("OldGame.Components.Controls", "partial class ButtonClose", fileScoped: true);
        string iconCode = CustomCode("OldGame.Components.Controls", "partial class Icon", fileScoped: true);
        FilePath button = WriteFile("Components/Controls/ButtonClose.cs", buttonCode);
        FilePath icon = WriteFile("Components/Controls/Icon.cs", iconCode);
        File.SetAttributes(icon.FullPath, FileAttributes.ReadOnly);
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);

        try
        {
            CreateUpdater().Update(_project, _projectFile, CreateProjectSettings(), "Root Namespace from OldGame to MyGame");
        }
        finally
        {
            // The backup copy keeps the attribute too.
            foreach (string file in Directory.EnumerateFiles(_tempDirectory, "*", SearchOption.AllDirectories))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }
        }

        _dialogService.Verify(d => d.ShowMessage(It.Is<string>(text => text.StartsWith("The update stopped:")), Title, null), Times.Once);
        File.ReadAllText(button.FullPath).ShouldBe(buttonCode);
        File.ReadAllText(icon.FullPath).ShouldBe(iconCode);
        _regenerator.VerifyNoOtherCalls();
    }

    // A write that stops partway must not leave a half-written file the rollback can't see (#9289).
    [Fact]
    public void Update_PutsTheFileBack_WhenItsWriteStopsPartway()
    {
        string buttonCode = CustomCode("OldGame.Components.Controls", "partial class ButtonClose", fileScoped: true);
        FilePath button = WriteFile("Components/Controls/ButtonClose.cs", buttonCode);
        CodeFileBackupService backupService = new CodeFileBackupService(Path.Combine(_tempDirectory, "Backups"), () => DateTime.UtcNow,
            (path, bytes) =>
            {
                File.WriteAllBytes(path, bytes.Take(bytes.Length / 2).ToArray());
                throw new IOException("The disk is full.");
            });
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);

        CreateUpdater(backupService).Update(_project, _projectFile, CreateProjectSettings(), "Root Namespace from OldGame to MyGame");

        _dialogService.Verify(d => d.ShowMessage(It.Is<string>(text => text.StartsWith("The update stopped: The disk is full.")), Title, null), Times.Once);
        File.ReadAllText(button.FullPath).ShouldBe(buttonCode);
        Directory.GetFiles(Path.GetDirectoryName(button.FullPath)!).ShouldBe(new[] { button.FullPath });
    }

    [Fact]
    public void Update_AsksNothing_WhenTheCustomFileIsMissing()
    {
        CreateUpdater().Update(_project, _projectFile, CreateProjectSettings(), "Root Namespace from OldGame to MyGame");

        _dialogService.VerifyNoOtherCalls();
        _regenerator.VerifyNoOtherCalls();
    }

    // An element's own Namespace is used as it is: Append Folder to Namespace adds nothing to it.
    [Fact]
    public void Update_UsesAnElementsOwnNamespaceWithoutItsFolder()
    {
        FilePath custom = WriteFile("Components/Controls/ButtonClose.cs", CustomCode("MyGame.Components.Controls", "partial class ButtonClose", fileScoped: true));
        WriteFile("Components/Controls/ButtonClose.codsj", "{ \"Namespace\": \"UI\", \"GenerationBehavior\": 1 }");
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), Title, It.IsAny<MessageDialogStyle>()))
            .Returns(MessageDialogResult.Affirmative);

        CreateUpdater().Update(_project, _projectFile, CreateProjectSettings(), "the Namespace of Controls/ButtonClose from MyGame.Components.Controls to UI");

        File.ReadAllText(custom.FullPath).ShouldBe(CustomCode("UI", "partial class ButtonClose", fileScoped: true));
    }

    // With no Code Project Root, a per-element generated file name still places the custom file (#9283).
    [Fact]
    public void Update_ListsTheFullPath_WhenThereIsNoCodeProjectRoot()
    {
        FilePath stale = WriteFile("Components/Controls/ButtonClose.cs", CustomCode("OldGame.Components.Controls", "partial class ButtonClose", fileScoped: false));
        WriteFile("Components/Controls/ButtonClose.codsj",
            "{ \"GeneratedFileName\": \"Components/Controls/ButtonClose.Generated.cs\", \"GenerationBehavior\": 2 }");
        CodeOutputProjectSettings settings = CreateProjectSettings();
        settings.CodeProjectRoot = "";

        CreateUpdater().Update(_project, _projectFile, settings, "Root Namespace from OldGame to MyGame");

        _dialogService.Verify(d => d.ShowMessage(
            It.Is<string>(text => text.Contains("  " + stale.FullPath + "\n")), Title, It.IsAny<MessageDialogStyle>()));
    }

    /// <summary>A custom code file holding hand-written code, in either namespace form.</summary>
    private static string CustomCode(string namespaceName, string classHeader, bool fileScoped) => fileScoped
        ? $"namespace {namespaceName};\n\n{classHeader}\n{{\n    partial void CustomInitialize()\n    {{\n        Width = 10;\n    }}\n}}\n"
        : $"namespace {namespaceName}\n{{\n    {classHeader}\n    {{\n        partial void CustomInitialize()\n        {{\n            Width = 10;\n        }}\n    }}\n}}\n";

    private CustomCodeHeaderUpdater CreateUpdater(CodeFileBackupService? backupService = null)
    {
        ObjectFinder.Self.GumProjectSave = _project;

        Mock<INameVerifier> nameVerifier = new();
        string? whyNotValid;
        CommonValidationError error;
        nameVerifier.Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error)).Returns(true);
        CodeGenerationNameVerifier codeGenNameVerifier = new(nameVerifier.Object);
        FixedProjectDirectoryProvider directoryProvider = new(_tempDirectory + Path.DirectorySeparatorChar);
        CodeOutputElementSettingsManager elementSettingsManager = new(directoryProvider);
        CodeGenerator codeGenerator = new(codeGenNameVerifier, new LocalizationService(), elementSettingsManager, directoryProvider);
        CustomCodeHeaderRewriter rewriter = new(codeGenerator, new CustomCodeGenerator(codeGenerator, codeGenNameVerifier));
        CodeGenerationFileLocationsService fileLocations = new(codeGenerator, codeGenNameVerifier, directoryProvider);

        return new CustomCodeHeaderUpdater(codeGenerator, fileLocations, elementSettingsManager, rewriter,
            backupService ?? _backupService, _regenerator.Object, _dialogService.Object);
    }

    private CodeFileMigrator CreateMigrator() => new CodeFileMigrator(new Mock<ICodeFileMigrationPlanner>().Object,
        new CodeFileMigrationPlanFormatter(), new Mock<ICodeFileMigrationApplier>().Object, _backupService, _regenerator.Object,
        _dialogService.Object);

    private static ComponentSave CreateComponent(string name)
    {
        ComponentSave component = new ComponentSave { Name = name, BaseType = "Container" };
        component.States.Add(new StateSave { Name = "Default", ParentContainer = component });
        return component;
    }

    private static CodeOutputProjectSettings CreateProjectSettings() => new CodeOutputProjectSettings
    {
        CodeProjectRoot = "./",
        RootNamespace = "MyGame",
        AppendFolderToNamespace = true,
        OutputLibrary = OutputLibrary.GumForms
    };

    private FilePath WriteFile(string relativePath, string contents)
    {
        string fullPath = Path.Combine(_tempDirectory, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, contents);
        return new FilePath(Path.GetFullPath(fullPath));
    }

    public override void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
        base.Dispose();
    }
}
