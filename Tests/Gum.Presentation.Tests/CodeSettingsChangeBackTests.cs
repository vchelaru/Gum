using CodeOutputPlugin;
using CodeOutputPlugin.Manager;
using Gum.Commands;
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
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ToolsUtilities;

namespace Gum.Presentation.Tests;

/// <summary>
/// Changing a Code tab setting and then changing it back, through the real scan, migration, header
/// update and backups: the custom code follows each edit and stays the same partial class as the
/// generated code, and the change back leaves it where and as it was. Restore never undoes these
/// edits, so changing the setting back is their undo (#9186).
/// </summary>
public class CodeSettingsChangeBackTests : BaseTestClass
{
    private const string ElementName = "Controls/Button";
    private const string UserCode = "int userField;";

    private readonly string _tempDirectory;
    private readonly FilePath _projectFile;
    private readonly Mock<IDialogService> _dialogService = new();
    private readonly GumProjectSave _project;
    private readonly ComponentSave _component;
    private readonly CodeGenerator _codeGenerator;
    private readonly CustomCodeGenerator _customCodeGenerator;
    private readonly CodeGenerationFileLocationsService _locations;
    private readonly CodeOutputElementSettingsManager _elementSettingsManager;
    private readonly OrphanCodeFileScanService _scanService;
    private readonly CodeFileBackupService _backupService;
    private readonly CodeFileMigrator _migrator;
    private readonly CustomCodeHeaderUpdater _headerUpdater;

    public CodeSettingsChangeBackTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "GumSettingsChangeBack_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _projectFile = new FilePath(Path.Combine(_tempDirectory, "Game.gumx"));
        _dialogService.Setup(d => d.ShowMessage(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()))
            .Returns(MessageDialogResult.Affirmative);
        Mock<IFileCommands> fileCommands = new();
        fileCommands
            .Setup(x => x.MoveToRecycleBin(It.IsAny<IReadOnlyList<FilePath>>()))
            .Callback<IReadOnlyList<FilePath>>(files => files.ToList().ForEach(file => File.Delete(file.FullPath)));

        _project = new GumProjectSave();
        _component = new ComponentSave { Name = ElementName, BaseType = "Container" };
        _component.States.Add(new StateSave { Name = "Default", ParentContainer = _component });
        _project.Components.Add(_component);
        ObjectFinder.Self.GumProjectSave = _project;

        Mock<INameVerifier> nameVerifier = new();
        string? whyNotValid;
        CommonValidationError error;
        nameVerifier.Setup(v => v.IsValidCSharpName(It.IsAny<string>(), out whyNotValid, out error)).Returns(true);
        CommonValidationError startsWithDigit = CommonValidationError.InvalidStartingCharacterForCSharp;
        nameVerifier.Setup(v => v.IsValidCSharpName(It.Is<string>(name => char.IsDigit(name[0])), out whyNotValid, out startsWithDigit)).Returns(false);
        CodeGenerationNameVerifier codeGenNameVerifier = new(nameVerifier.Object);
        FixedProjectDirectoryProvider directoryProvider = new(_tempDirectory + Path.DirectorySeparatorChar);
        _elementSettingsManager = new CodeOutputElementSettingsManager(directoryProvider);
        _codeGenerator = new CodeGenerator(codeGenNameVerifier, new LocalizationService(), _elementSettingsManager, directoryProvider);
        _customCodeGenerator = new CustomCodeGenerator(_codeGenerator, codeGenNameVerifier);
        _locations = new CodeGenerationFileLocationsService(_codeGenerator, codeGenNameVerifier, directoryProvider);
        _backupService = new CodeFileBackupService(Path.Combine(_tempDirectory, "Backups"), () => DateTime.UtcNow);
        CustomCodeHeaderRewriter rewriter = new(_codeGenerator, _customCodeGenerator);

        Mock<IElementCodeRegenerator> regenerator = new();
        regenerator.Setup(r => r.Regenerate(It.IsAny<string>(), It.IsAny<CodeOutputProjectSettings>()))
            .Callback((string _, CodeOutputProjectSettings settings) => WriteGeneratedFile(settings));

        _scanService = new OrphanCodeFileScanService(_codeGenerator, _locations, _elementSettingsManager, directoryProvider);
        _migrator = new CodeFileMigrator(
            new CodeFileMigrationPlanner(_codeGenerator, _locations, _elementSettingsManager, new CustomCodeStubDetector()),
            new CodeFileMigrationPlanFormatter(),
            new CodeFileMigrationApplier(_backupService, fileCommands.Object, rewriter, _elementSettingsManager),
            _backupService, regenerator.Object, _dialogService.Object);
        _headerUpdater = new CustomCodeHeaderUpdater(_codeGenerator, _locations, _elementSettingsManager, rewriter,
            _backupService, regenerator.Object, _dialogService.Object);
    }

    [Theory]
    [InlineData("Root Namespace")]
    [InlineData("Append Folder to Namespace")]
    [InlineData("Inheritance Location")]
    [InlineData("Generated Code Folder Prefix")]
    [InlineData("Generated Code Folder")]
    [InlineData("Custom Code Folder")]
    [InlineData("Code Project Root")]
    [InlineData("Output Library")]
    public void ChangingASettingAndBack_KeepsTheCustomCodeInStep_AndPutsItBackAsItWas(string setting)
    {
        CodeOutputProjectSettings before = Settings();
        CodeOutputProjectSettings after = Settings();
        Change(after, setting);
        string customPath = WriteGeneratedAndCustomFiles(before);
        string original = File.ReadAllText(customPath);

        Edit(before, after);

        string movedCustom = _locations.GetCustomCodeFileName(_component, ElementSettings(), after, VisualApi.Gum)!.FullPath;
        File.ReadAllText(movedCustom).ShouldContain(UserCode);
        ShouldBeOneClass(movedCustom, after);
        string.Join("\n", CustomCodeFiles()).ShouldBe(Path.GetFullPath(movedCustom), customMessage: $"{setting}: one custom file, at the new path");

        Edit(after, before);

        File.ReadAllText(customPath).ShouldBe(original);
        ShouldBeOneClass(customPath, before);
        string.Join("\n", CustomCodeFiles()).ShouldBe(Path.GetFullPath(customPath), customMessage: $"{setting}: one custom file, back at its old path");
        _backupService.List(_projectFile).ShouldAllBe(backup => backup.Origin == CodeFileBackupOrigin.SettingsChange);
    }

    [Fact]
    public void ChangingTheCodeProjectRoot_ToAFolderNotCreatedYet_MovesTheCode()
    {
        CodeOutputProjectSettings before = Settings();
        CodeOutputProjectSettings after = Settings();
        after.CodeProjectRoot = "./Code/";
        WriteGeneratedAndCustomFiles(before);

        Should.NotThrow(() => Edit(before, after));

        string movedCustom = _locations.GetCustomCodeFileName(_component, ElementSettings(), after, VisualApi.Gum)!.FullPath;
        File.ReadAllText(movedCustom).ShouldContain(UserCode);
    }

    // The file name leaves out the _ that a leading digit adds to the class name.
    [Theory]
    [InlineData("1Card", "partial class {0} { }", "_1CardRuntime", "_1Card")]
    [InlineData("1Card", "partial class Helper { }\npartial class {0} { }", "_1CardRuntime", "_1Card")]
    [InlineData("Card", "partial class {0} { }", "HandRenamed", "Card")]
    public void ChangingTheOutputLibrary_RenamesTheElementsClass(string elementName, string template, string oldClass, string newClass)
    {
        _component.Name = elementName;
        CodeOutputProjectSettings before = Settings();
        before.OutputLibrary = OutputLibrary.MonoGame;
        string customPath = WriteGeneratedAndCustomFiles(before);
        string Code(string name) => "namespace MyGame.Components;\n" + template.Replace("{0}", name);
        File.WriteAllText(customPath, Code(oldClass));

        Edit(before, Settings());

        string moved = _locations.GetCustomCodeFileName(_component, ElementSettings(), Settings(), VisualApi.Gum)!.FullPath;
        moved.ShouldNotBe(customPath);
        File.ReadAllText(moved).ShouldBe(Code(newClass));
    }

    [Fact]
    public void ChangingTheOutputLibrary_WhenTheClassCannotBeToldApart_SaysWhatToChange()
    {
        CodeOutputProjectSettings after = Settings();
        after.OutputLibrary = OutputLibrary.MonoGame;
        string customPath = WriteGeneratedAndCustomFiles(Settings());
        string custom = "namespace MyGame.Components.Controls;\npartial class First { }\npartial class Second { }";
        File.WriteAllText(customPath, custom);

        Edit(Settings(), after);

        string moved = _locations.GetCustomCodeFileName(_component, ElementSettings(), after, VisualApi.Gum)!.FullPath;
        File.ReadAllText(moved).ShouldBe(custom);
        ShouldHaveShown(Path.GetFullPath(moved), "partial class ButtonRuntime\" in \"namespace MyGame.Components.Controls\"");
    }

    [Fact]
    public void ChangingTheRootNamespace_WhenTheClassCannotBeToldApart_SaysWhatToChange()
    {
        CodeOutputProjectSettings after = Settings();
        after.RootNamespace = "OtherGame";
        string customPath = WriteGeneratedAndCustomFiles(Settings());
        string custom = "namespace MyGame.Components.Controls;\npartial class First { }\npartial class Second { }";
        File.WriteAllText(customPath, custom);

        Edit(Settings(), after);

        File.ReadAllText(customPath).ShouldBe(custom);
        ShouldHaveShown(Path.GetFullPath(customPath), "partial class Button\" in \"namespace OtherGame.Components.Controls\"");
    }

    [Theory]
    [InlineData("Card", "System.ComponentModel.INotifyPropertyChanged")]
    [InlineData("Card", "System.Collections.Generic.IEnumerable<int>")]
    [InlineData("Card", "Drawable")]
    [InlineData("IDCard", "Drawable")]
    public void ChangingASetting_KeepsTheInterfaceOfAnotherDeclaration(string baseElement, string interfaceName)
    {
        ComponentSave card = new ComponentSave { Name = baseElement, BaseType = "Container" };
        card.States.Add(new StateSave { Name = "Default", ParentContainer = card });
        _project.Components.Add(card);
        _component.BaseType = baseElement;
        string Code(string root, string className, string baseName, bool baseFirst) => $"namespace {root}.Components.Controls;\n" + string.Join("\n",
            (baseFirst ? new[] { baseName, interfaceName } : new[] { interfaceName, baseName }).Select(name => $"partial class {className} : {name} {{ }}"));
        CodeOutputProjectSettings before = Settings();
        before.InheritanceLocation = InheritanceLocation.InCustomCode;
        CodeOutputProjectSettings otherRoot = Settings();
        otherRoot.InheritanceLocation = InheritanceLocation.InCustomCode;
        otherRoot.RootNamespace = "OtherGame";
        CodeOutputProjectSettings otherLibrary = Settings();
        otherLibrary.InheritanceLocation = InheritanceLocation.InCustomCode;
        otherLibrary.OutputLibrary = OutputLibrary.MonoGame;

        foreach (bool baseFirst in new[] { true, false })
        {
            string customPath = WriteGeneratedAndCustomFiles(before);
            File.WriteAllText(customPath, Code("MyGame", "Button", $"global::MyGame.Components.{baseElement}", baseFirst));

            Edit(before, otherRoot);
            File.ReadAllText(customPath).ShouldBe(Code("OtherGame", "Button", $"global::OtherGame.Components.{baseElement}", baseFirst));

            // An element's own Namespace edit sends no previous settings.
            _headerUpdater.Update(_project, _projectFile, before, "a namespace");
            File.ReadAllText(customPath).ShouldBe(Code("MyGame", "Button", $"global::MyGame.Components.{baseElement}", baseFirst));

            Edit(before, otherLibrary);
            string moved = _locations.GetCustomCodeFileName(_component, ElementSettings(), otherLibrary, VisualApi.Gum)!.FullPath;
            File.ReadAllText(moved).ShouldBe(Code("MyGame", "ButtonRuntime", $"global::MyGame.Components.{baseElement}Runtime", baseFirst));
            File.Delete(moved);
        }
    }

    private void ShouldHaveShown(string file, string edit) => _dialogService.Verify(d => d.ShowMessage(
        It.Is<string>(text => text.Contains(file) && text.Contains(edit)), It.IsAny<string>(), It.IsAny<MessageDialogStyle?>()), Times.Once);

    // CodeOutputTabController sends the header message for an element's own Namespace with the project settings unchanged.
    [Fact]
    public void ChangingAnElementsNamespaceAndBack_KeepsTheCustomCodeInStep_AndPutsItBackAsItWas()
    {
        CodeOutputProjectSettings settings = Settings();
        string customPath = WriteGeneratedAndCustomFiles(settings);
        string original = File.ReadAllText(customPath);

        SaveElementNamespace("UI");
        WriteGeneratedFile(settings);
        _headerUpdater.Update(_project, _projectFile, settings, "the Namespace of Controls/Button from MyGame.Controls to UI");
        ShouldBeOneClass(customPath, settings);
        File.ReadAllText(customPath).ShouldContain("namespace UI");

        SaveElementNamespace("");
        WriteGeneratedFile(settings);
        _headerUpdater.Update(_project, _projectFile, settings, "the Namespace of Controls/Button from UI to MyGame.Controls");

        File.ReadAllText(customPath).ShouldBe(original);
        ShouldBeOneClass(customPath, settings);
    }

    // What MainOrphanCodeFilePlugin does for the two messages CodeFileLocationWatcher sends after an edit.
    private void Edit(CodeOutputProjectSettings previous, CodeOutputProjectSettings current)
    {
        string? location = new CodeFileLocationChange().Describe(previous, current);
        if (location != null)
        {
            _migrator.Migrate(_project, _projectFile, current, _scanService.Scan(_project, current, previous), location);
        }
        string? header = new CustomCodeHeaderChange().Describe(previous, current);
        if (header != null)
        {
            _headerUpdater.Update(_project, _projectFile, current, header, previous);
        }
        (location ?? header).ShouldNotBeNull("the edit changes a setting the Code tab acts on");
    }

    private void Change(CodeOutputProjectSettings settings, string setting)
    {
        switch (setting)
        {
            case "Root Namespace": settings.RootNamespace = "OtherGame"; break;
            case "Append Folder to Namespace": settings.AppendFolderToNamespace = false; break;
            case "Inheritance Location": settings.InheritanceLocation = InheritanceLocation.InCustomCode; break;
            case "Generated Code Folder Prefix": settings.GeneratedCodeFolderPrefix = "Gum"; break;
            case "Generated Code Folder": settings.GeneratedCodeFolder = "Generated/"; break;
            case "Custom Code Folder": settings.CustomCodeFolder = "Custom/"; break;
            case "Code Project Root":
                settings.CodeProjectRoot = "./Code/";
                // A Code Project Root is normally the game project's existing folder.
                Directory.CreateDirectory(Path.Combine(_tempDirectory, "Code"));
                break;
            case "Output Library": settings.OutputLibrary = OutputLibrary.MonoGame; break;
            default: throw new ArgumentException(setting);
        }
    }

    private string WriteGeneratedAndCustomFiles(CodeOutputProjectSettings settings)
    {
        WriteGeneratedFile(settings);
        string customPath = _locations.GetCustomCodeFileName(_component, ElementSettings(), settings, VisualApi.Gum)!.FullPath;
        string custom = _customCodeGenerator.GetCustomCodeForElement(_component, ElementSettings(), settings)
            .Replace("partial void CustomInitialize()", UserCode + "\n        partial void CustomInitialize()");
        custom.ShouldContain(UserCode);
        Directory.CreateDirectory(Path.GetDirectoryName(customPath)!);
        File.WriteAllText(customPath, custom);
        return customPath;
    }

    private void WriteGeneratedFile(CodeOutputProjectSettings settings)
    {
        string path = _locations.GetGeneratedFileName(_component, ElementSettings(), settings, VisualApi.Gum)!.FullPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, _codeGenerator.GetGeneratedFileText(_component, ElementSettings(), settings));
    }

    // Both halves declare the same namespace and class, and exactly one of them names the base class.
    private void ShouldBeOneClass(string customPath, CodeOutputProjectSettings settings)
    {
        string generatedPath = _locations.GetGeneratedFileName(_component, ElementSettings(), settings, VisualApi.Gum)!.FullPath;
        string generated = File.ReadAllText(generatedPath);
        string custom = File.ReadAllText(customPath);
        Namespace(custom).ShouldBe(Namespace(generated), customMessage: customPath);
        ClassName(custom).ShouldBe(ClassName(generated), customMessage: customPath);
        (HasBaseClass(custom) ^ HasBaseClass(generated)).ShouldBeTrue($"one half names the base class\n{custom}\n{generated}");
    }

    private static string Namespace(string code) => Regex.Match(code, @"^namespace\s+([\w.]+)", RegexOptions.Multiline).Groups[1].Value;

    private static string ClassName(string code) => Regex.Match(code, @"partial class\s+(\w+)").Groups[1].Value;

    private static bool HasBaseClass(string code) => Regex.IsMatch(code, @"partial class\s+\w+\s*:");

    private List<string> CustomCodeFiles() => Directory.EnumerateFiles(_tempDirectory, "*.cs", SearchOption.AllDirectories)
        .Where(file => !file.EndsWith(".Generated.cs", StringComparison.Ordinal) && !file.Contains(Path.Combine(_tempDirectory, "Backups")))
        .Select(Path.GetFullPath)
        .ToList();

    private CodeOutputElementSettings ElementSettings() => _elementSettingsManager.LoadOrCreateSettingsFor(_component);

    private void SaveElementNamespace(string elementNamespace)
    {
        string path = Path.Combine(_tempDirectory, "Components", "Controls", "Button.codsj");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ \"Namespace\": \"" + elementNamespace + "\", \"GenerationBehavior\": 2 }");
    }

    private static CodeOutputProjectSettings Settings() => new CodeOutputProjectSettings
    {
        CodeProjectRoot = "./",
        RootNamespace = "MyGame",
        AppendFolderToNamespace = true,
        InheritanceLocation = InheritanceLocation.InGeneratedCode,
        OutputLibrary = OutputLibrary.GumForms,
    };

    public override void Dispose()
    {
        base.Dispose();
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
