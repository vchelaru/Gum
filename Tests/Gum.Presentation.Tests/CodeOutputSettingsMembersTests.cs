using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CodeOutputPlugin;
using CodeOutputPlugin.ViewModels;
using Gum.Commands;
using Gum.DataTypes;
using Gum.ProjectServices.CodeGeneration;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Moq;
using Shouldly;
using WpfDataUi;
using WpfDataUi.DataTypes;

namespace Gum.Presentation.Tests;

/// <summary>
/// The Code tab's settings rows, shared by both heads' Code views: which rows exist, and how a
/// value written through a row lands in the settings and tells the view to save or rebuild.
/// </summary>
public class CodeOutputSettingsMembersTests
{
    private readonly Mock<IProjectState> _projectState;
    private readonly CodeWindowViewModel _viewModel;
    private readonly CodeOutputSettingsMembers _sut;

    public CodeOutputSettingsMembersTests()
    {
        _projectState = new Mock<IProjectState>();
        _viewModel = new CodeWindowViewModel(
            _projectState.Object,
            Mock.Of<IFileCommands>(),
            Mock.Of<IDialogService>(),
            Mock.Of<IGuiCommands>(),
            Mock.Of<ICodeGenerationAutoSetupService>());
        _sut = new CodeOutputSettingsMembers(
            _projectState.Object,
            new SyntaxVersionDetectionService(Mock.Of<ICodeGenLogger>()),
            _viewModel);
    }

    private InstanceMember Member(string name) =>
        _sut.BuildCategories().SelectMany(category => category.Members).First(member => member.Name == name);

    [Fact]
    public void BuildCategories_ListsTheProjectRowsThenTheElementRows()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.GumForms };
        _sut.Element = new ComponentSave();
        _sut.ElementSettings = new CodeOutputElementSettings();

        List<MemberCategory> categories = _sut.BuildCategories();

        categories.Select(category => category.Name).ShouldBe(new[] { "Project-Wide Code Generation", "Element Code Generation" });
        categories[0].Members.Select(member => member.Name).ShouldBe(new[]
        {
            "Output Library", "Object Instantiation Type", "Syntax Version",
            "Code Project Root", "Generated Code Folder", "Custom Code Folder", "Generated Code Folder Prefix", "Mark Generated Folder",
            "Root Namespace", "Append Folder to Namespace", "Default Screen Base", "Project-wide Using Statements",
        });
        categories[1].Members.Select(member => member.Name).ShouldBe(new[]
        {
            "Generation Behavior", "Using Statements", "Namespace", "Generated File Name", "Localize Element", "Debug Only",
        });
    }

    [Fact]
    public void BuildProjectSections_GroupsRowsByIntent()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.GumForms };

        List<MemberCategory> sections = _sut.BuildProjectSections();

        sections.Select(section => section.Name).ShouldBe(new[] { "Output", "Locations", "Namespaces and usings" });
        sections[0].Members.Select(member => member.Name).ShouldBe(new[] { "Output Library", "Object Instantiation Type", "Syntax Version" });
        sections[1].Members.Select(member => member.Name).ShouldBe(new[]
        {
            "Code Project Root", "Generated Code Folder", "Custom Code Folder", "Generated Code Folder Prefix", "Mark Generated Folder", "Resolves to",
        });
        sections[2].Members.Select(member => member.Name).ShouldBe(new[]
        {
            "Root Namespace", "Append Folder to Namespace", "Default Screen Base", "Project-wide Using Statements",
        });
    }

    [Fact]
    public void BuildProjectSections_PutsLegacyOnlyRowsInACollapsedFourthSection()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.XamarinForms };

        List<MemberCategory> sections = _sut.BuildProjectSections();

        MemberCategory legacy = sections.Last();
        sections.Count.ShouldBe(4);
        legacy.Name.ShouldStartWith("Legacy");
        legacy.IsExpanded.ShouldBeFalse();
        legacy.Members.Select(member => member.Name).ShouldContain("Adjust Pixel Values for Density");
        sections.Take(3).SelectMany(section => section.Members).Select(member => member.Name)
            .ShouldNotContain("Adjust Pixel Values for Density");
    }

    [Theory]
    [InlineData(OutputLibrary.GumForms)]
    [InlineData(OutputLibrary.XamarinForms)]
    public void BuildProjectSections_GivesEveryRowAOneLineHintAndTheWideLabelColumn(OutputLibrary library)
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { OutputLibrary = library };

        foreach (InstanceMember member in _sut.BuildProjectSections().SelectMany(section => section.Members))
        {
            member.DetailText.ShouldNotBeNullOrWhiteSpace(member.Name + " has no hint");
            member.DetailText!.ShouldNotContain("\n", customMessage: member.Name + " hint is not one line");
            member.DetailText.ShouldNotBe(member.Name);
            member.FirstGridLength.ShouldBe(202, member.Name);
            member.IsSpaciousRow.ShouldBeTrue(member.Name);
        }
    }

    [Fact]
    public void ObjectInstantiationType_ShowsTheExperimentalNoteAsAWarning_OnlyForFullyInCodeGumForms()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings
        {
            OutputLibrary = OutputLibrary.GumForms, ObjectInstantiationType = ObjectInstantiationType.FullyInCode,
        };
        _sut.BuildProjectSections().SelectMany(section => section.Members)
            .Single(member => member.Name == "Object Instantiation Type").WarningText.ShouldNotBeNullOrEmpty();

        _sut.ProjectSettings.ObjectInstantiationType = ObjectInstantiationType.FindByName;
        _sut.BuildProjectSections().SelectMany(section => section.Members)
            .Single(member => member.Name == "Object Instantiation Type").WarningText.ShouldBeNullOrEmpty();
    }

    [Fact]
    public void ResolvesTo_ShowsBothFoldersForAScreenAndAComponent_AndFollowsAnEdit()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings
        {
            OutputLibrary = OutputLibrary.GumForms, CodeProjectRoot = "Code/", GeneratedCodeFolder = "Gen", CustomCodeFolder = "Mine",
            GeneratedCodeFolderPrefix = "Gum",
        };
        List<InstanceMember> members = _sut.BuildProjectSections().SelectMany(section => section.Members).ToList();
        InstanceMember resolves = members.Single(member => member.Name == "Resolves to");
        int changes = 0;
        resolves.PropertyChanged += (_, args) => { if (args.PropertyName == "Value") { changes++; } };

        string text = (string)resolves.Value!;

        text.Split('\n').ShouldBe(new[]
        {
            "Screens →     Gen/GumScreens/MyScreen.Generated.cs",
            "              Mine/GumScreens/MyScreen.cs",
            "Components →  Gen/GumComponents/MyComponent.Generated.cs",
            "              Mine/GumComponents/MyComponent.cs",
        });
        members.Single(member => member.Name == "Custom Code Folder").SetValue("", SetPropertyCommitType.Full);
        changes.ShouldBeGreaterThan(0);
        ((string)resolves.Value!).ShouldContain("Gen/GumScreens/MyScreen.cs");
    }

    [Fact]
    public void ProjectRows_ExposeLabelAndHintAsSearchTerms()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.GumForms };

        IEnumerable<string> terms = _sut.BuildProjectSections().SelectMany(section => section.Members)
            .SelectMany(member => new[] { member.Name, member.DetailText ?? "" });

        terms.ShouldContain("Custom Code Folder");
        terms.ShouldContain(term => term.Contains("Files you edit"));
    }

    [Fact]
    public void BuildProjectCategory_ListsOnlyTheProjectRows()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.GumForms };

        MemberCategory category = _sut.BuildProjectCategory();

        category.Name.ShouldBe("Project-Wide Code Generation");
        category.Members.Select(member => member.Name).ShouldBe(new[]
        {
            "Output Library", "Object Instantiation Type", "Syntax Version",
            "Code Project Root", "Generated Code Folder", "Custom Code Folder", "Generated Code Folder Prefix", "Mark Generated Folder",
            "Root Namespace", "Append Folder to Namespace", "Default Screen Base", "Project-wide Using Statements",
        });
    }

    [Fact]
    public void BuildElementCategory_ListsOnlyTheElementRows()
    {
        _sut.Element = new ComponentSave();
        _sut.ElementSettings = new CodeOutputElementSettings();

        MemberCategory category = _sut.BuildElementCategory();

        category.Name.ShouldBe("Element Code Generation");
        category.Members.Select(member => member.Name).ShouldBe(new[]
        {
            "Generation Behavior", "Using Statements", "Namespace", "Generated File Name", "Localize Element", "Debug Only",
        });
    }

    [Fact]
    public void LocalizeElement_ShowsOnlyForAComponent()
    {
        _sut.ElementSettings = new CodeOutputElementSettings();

        _sut.Element = new ScreenSave();
        _sut.BuildElementCategory().Members.Select(member => member.Name).ShouldNotContain("Localize Element");

        _sut.Element = new StandardElementSave();
        _sut.BuildElementCategory().Members.Select(member => member.Name).ShouldNotContain("Localize Element");

        _sut.Element = new ComponentSave();
        _sut.BuildElementCategory().Members.Select(member => member.Name).ShouldContain("Localize Element");
    }

    [Fact]
    public void BuildElementCategory_UpdatesWhetherTheViewModelCanGenerate()
    {
        _sut.ElementSettings = new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.GenerateManually };
        _sut.BuildElementCategory();
        _viewModel.CanGenerateCode.ShouldBeTrue();

        _sut.ElementSettings = new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.NeverGenerate };
        _sut.BuildElementCategory();

        _viewModel.CanGenerateCode.ShouldBeFalse();
    }

    [Fact]
    public void BuildCategories_AddsTheDensityRows_ForMaui()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.Maui };

        _sut.BuildCategories()[0].Members.Select(member => member.Name).ShouldContain("Adjust Pixel Values for Density");
    }

    [Theory]
    [InlineData("Code Project Root")]
    [InlineData("Generated Code Folder")]
    public void FolderRows_UseTheFolderPicker(string memberName)
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings();

        InstanceMember member = Member(memberName);

        member.PreferredDisplayer.ShouldBe(typeof(StandardDisplayers.FileSelection));
        member.PropertiesToSetOnDisplayer["IsFolderDialog"].ShouldBe(true);
    }

    [Fact]
    public void GeneratedCodeFolder_RevealsRelativeToTheCurrentCodeProjectRoot()
    {
        string projectDirectory = Path.Combine(Path.GetTempPath(), "GumProject") + Path.DirectorySeparatorChar;
        _projectState.Setup(p => p.ProjectDirectory).Returns(projectDirectory);
        _sut.ProjectSettings = new CodeOutputProjectSettings { CodeProjectRoot = "../Code/" };

        Func<string?> relativeTo = (Func<string?>)Member("Generated Code Folder").PropertiesToSetOnDisplayer["RevealRelativeTo"];
        string? before = relativeTo();
        // Read when the button is clicked, so a later Code Project Root edit is picked up.
        _sut.ProjectSettings.CodeProjectRoot = "../Other/";
        string? after = relativeTo();

        before.ShouldBe(projectDirectory + "../Code/");
        after.ShouldBe(projectDirectory + "../Other/");
    }

    [Fact]
    public void CodeProjectRoot_GetsANativeTrailingSeparator_AndReportsTheChange()
    {
        // A literal "\" appended on macOS/Linux would be a file-name character there.
        _sut.ProjectSettings = new CodeOutputProjectSettings();
        int changes = 0;
        _sut.SettingsChanged += (_, _) => changes++;

        Member("Code Project Root").SetValue("Code/Project", SetPropertyCommitType.Full);

        _sut.ProjectSettings.CodeProjectRoot.ShouldBe("Code/Project" + Path.DirectorySeparatorChar);
        changes.ShouldBe(1);
    }

    [Fact]
    public void CodeProjectRoot_FromAnAbsoluteFolder_IsStoredRelativeToTheProject_OnEveryOS()
    {
        // A folder picker returns an OS-native absolute path with no trailing separator, which
        // the setter appends before making the path relative.
        string root = Path.Combine(Path.GetTempPath(), "GumCodeRootTest");
        string projectDirectory = Path.Combine(root, "Content", "GumProject") + Path.DirectorySeparatorChar;
        _projectState.Setup(state => state.ProjectDirectory).Returns(projectDirectory);
        _sut.ProjectSettings = new CodeOutputProjectSettings();

        Member("Code Project Root").SetValue(root, SetPropertyCommitType.Full);

        string stored = _sut.ProjectSettings.CodeProjectRoot!;
        Path.IsPathRooted(stored).ShouldBeFalse();
        string resolved = Path.GetFullPath(Path.Combine(projectDirectory, stored.Replace('\\', '/')));
        resolved.TrimEnd('/', '\\').ShouldBe(root);
    }

    [Fact]
    public void GeneratedCodeFolder_IsStoredTrimmed_AndReportsTheChange()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { CodeProjectRoot = "Code/" };
        int changes = 0;
        _sut.SettingsChanged += (_, _) => changes++;

        Member("Generated Code Folder").SetValue("  Gum/Generated  ", SetPropertyCommitType.Full);

        _sut.ProjectSettings.GeneratedCodeFolder.ShouldBe("Gum/Generated");
        _sut.ProjectSettings.CodeProjectRoot.ShouldBe("Code/", "the .csproj folder stays the syntax-detection root");
        Member("Generated Code Folder").Value.ShouldBe("Gum/Generated");
        changes.ShouldBe(1);
    }

    [Fact]
    public void MarkGeneratedFolder_IsAnOffToggleInLocations_WithAHint()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { CodeProjectRoot = "Code/", GeneratedCodeFolder = "Gen", CustomCodeFolder = "Mine" };

        MemberCategory locations = _sut.BuildProjectSections().First(section => section.Name == "Locations");
        InstanceMember member = locations.Members.First(m => m.Name == "Mark Generated Folder");

        member.DisplayName.ShouldBe("Mark generated folder");
        member.Value.ShouldBe(false);
        member.IsReadOnly.ShouldBeFalse();
        member.IsSpaciousRow.ShouldBeTrue();
        member.ToggleText.ShouldBe("Write an .editorconfig");
        member.DetailText.ShouldBe("Adds an .editorconfig with generated_code = true to the generated folder.");
    }

    [Fact]
    public void MarkGeneratedFolder_WritesTheSetting_AndReportsTheChange()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { CodeProjectRoot = "Code/", GeneratedCodeFolder = "Gen", CustomCodeFolder = "Mine" };
        int changes = 0;
        _sut.SettingsChanged += (_, _) => changes++;

        Member("Mark Generated Folder").SetValue(true, SetPropertyCommitType.Full);

        _sut.ProjectSettings.MarkGeneratedCodeFolder.ShouldBeTrue();
        changes.ShouldBe(1);
    }

    [Theory]
    [InlineData("", "Mine")]
    [InlineData("Gen", "")]
    [InlineData("Gen", "Gen/Sub")]
    public void MarkGeneratedFolder_IsDisabled_AndSaysWhy_WhenTheGeneratedFolderIsNotItsOwn(string generated, string custom)
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { CodeProjectRoot = "Code/", GeneratedCodeFolder = generated, CustomCodeFolder = custom };

        InstanceMember member = Member("Mark Generated Folder");

        member.IsReadOnly.ShouldBeTrue();
        member.DetailText.ShouldNotBe("Adds an .editorconfig with generated_code = true to the generated folder.");
        member.DetailText.ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void EditingAFolder_AsksForARebuild_OnlyWhenItChangesWhetherMarkingIsAvailable()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { CodeProjectRoot = "Code/", GeneratedCodeFolder = "Gen", CustomCodeFolder = "Mine" };
        List<MemberCategory> sections = _sut.BuildProjectSections();
        InstanceMember rootNamespace = sections.SelectMany(section => section.Members).First(member => member.Name == "Root Namespace");
        int rebuilds = 0;
        _sut.RebuildRequested += (_, _) => rebuilds++;

        _sut.ProjectSettings.GeneratedCodeFolder = "Gen2";
        rootNamespace.SetValue("Game", SetPropertyCommitType.Full);
        rebuilds.ShouldBe(0);

        _sut.ProjectSettings.CustomCodeFolder = "";
        rootNamespace.SetValue("Game2", SetPropertyCommitType.Full);
        rebuilds.ShouldBe(1);
    }

    [Fact]
    public void CustomCodeFolder_IsStoredRelativeToTheCodeRoot_AndReportsTheChange()
    {
        string projectDirectory = Path.Combine(Path.GetTempPath(), "GumProject") + Path.DirectorySeparatorChar;
        _projectState.Setup(p => p.ProjectDirectory).Returns(projectDirectory);
        _sut.ProjectSettings = new CodeOutputProjectSettings { CodeProjectRoot = "Code/" };
        int changes = 0;
        _sut.SettingsChanged += (_, _) => changes++;

        Member("Custom Code Folder").SetValue(Path.Combine(projectDirectory, "Code", "Mine"), SetPropertyCommitType.Full);

        _sut.ProjectSettings.CustomCodeFolder.ShouldBe("Mine");
        _sut.ProjectSettings.GeneratedCodeFolder.ShouldBe(string.Empty);
        changes.ShouldBe(1);
    }

    [Fact]
    public void GeneratedCodeFolderPrefix_IsStoredTrimmed_KeepsATrailingSlash_AndReportsTheChange()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { CodeProjectRoot = "Code/" };
        int changes = 0;
        _sut.SettingsChanged += (_, _) => changes++;

        Member("Generated Code Folder Prefix").SetValue("  GumCodeGen/  ", SetPropertyCommitType.Full);

        _sut.ProjectSettings.GeneratedCodeFolderPrefix.ShouldBe("GumCodeGen/");
        Member("Generated Code Folder Prefix").Value.ShouldBe("GumCodeGen/");
        changes.ShouldBe(1);
    }

    [Fact]
    public void GeneratedCodeFolderPrefix_WhenCleared_IsStoredEmpty()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { CodeProjectRoot = "Code/", GeneratedCodeFolderPrefix = "Gum" };

        Member("Generated Code Folder Prefix").SetValue(null, SetPropertyCommitType.Full);

        _sut.ProjectSettings.GeneratedCodeFolderPrefix.ShouldBe(string.Empty);
    }

    [Fact]
    public void GeneratedCodeFolder_FromAnAbsoluteFolder_IsStoredRelativeToTheCodeProjectRoot()
    {
        // An absolute path would only exist on the machine that saved the .codsj.
        string projectDirectory = Path.Combine(Path.GetTempPath(), "GumGeneratedFolderTest") + Path.DirectorySeparatorChar;
        _projectState.Setup(state => state.ProjectDirectory).Returns(projectDirectory);
        _sut.ProjectSettings = new CodeOutputProjectSettings { CodeProjectRoot = "Code/" };
        string absolute = Path.Combine(projectDirectory, "Code", "Gum", "Generated");

        Member("Generated Code Folder").SetValue(absolute, SetPropertyCommitType.Full);

        string stored = _sut.ProjectSettings.GeneratedCodeFolder;
        Path.IsPathRooted(stored).ShouldBeFalse();
        Path.GetFullPath(Path.Combine(projectDirectory, "Code", stored.Replace('\\', '/'))).TrimEnd('/', '\\').ShouldBe(absolute);
    }

    [Fact]
    public void OutputLibrary_WritesTheLibrary_AndAsksForARebuild()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings { OutputLibrary = OutputLibrary.GumForms };
        int rebuilds = 0;
        _sut.RebuildRequested += (_, _) => rebuilds++;
        InstanceMember library = Member("Output Library");

        library.SetValue("Raylib (deprecated)", SetPropertyCommitType.Full);

        _sut.ProjectSettings.OutputLibrary.ShouldBe(OutputLibrary.Raylib);
        library.Value.ShouldBe("Raylib (deprecated)");
        rebuilds.ShouldBe(1);
    }

    [Fact]
    public void GenerationBehavior_DecidesWhetherCodeCanBeGenerated()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings();
        _sut.ElementSettings = new CodeOutputElementSettings { GenerationBehavior = GenerationBehavior.NeverGenerate };
        _sut.BuildCategories();
        _viewModel.CanGenerateCode.ShouldBeFalse();

        Member("Generation Behavior").SetValue(GenerationBehavior.GenerateManually, SetPropertyCommitType.Full);
        _sut.BuildCategories();

        _viewModel.CanGenerateCode.ShouldBeTrue();
    }

    [Fact]
    public void ChooseManualSetup_HidesTheSetupPrompt_AndAsksForARebuild()
    {
        _sut.ProjectSettings = new CodeOutputProjectSettings();
        int rebuilds = 0;
        _sut.RebuildRequested += (_, _) => rebuilds++;

        _sut.ChooseManualSetup();
        _sut.BuildCategories();

        rebuilds.ShouldBe(1);
        _sut.HasClickedManualSetup.ShouldBeTrue();
        _viewModel.NeedsSetup.ShouldBeFalse();
    }

    [Fact]
    public void SyntaxVersion_IsReadOnly_AndNotApplicableWithoutSettings()
    {
        InstanceMember syntax = Member("Syntax Version");

        syntax.IsReadOnly.ShouldBeTrue();
        syntax.Value.ShouldBe("N/A");
    }
}
