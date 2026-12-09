using Gum.Commands;
using Gum.DataTypes;
using Gum.Logic.FileWatch;
using Gum.Plugins.InternalPlugins.DesignTokens;
using Gum.ProjectServices;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.DesignTokens;

/// <summary>The Tokens tab's view model: the token files, the grouped table, the empty state and Show in Tokens tab (#9018).</summary>
public class TokensTabViewModelTests : BaseTestClass
{
    private readonly string _directory;
    private readonly GumProjectSave _project;
    private readonly Mock<IProjectState> _projectState = new();
    private readonly Mock<IFileCommands> _fileCommands = new();
    private readonly Mock<IFileSystemRevealService> _revealService = new();
    private readonly TokensTabViewModel _sut;

    public TokensTabViewModelTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "Gum9018_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _project = new GumProjectSave { FullFileName = Path.Combine(_directory, "Project.gumx"), Version = GumProjectSave.NativeVersion };
        _projectState.Setup(state => state.GumProjectSave).Returns(_project);
        DesignTokenWriter writer = new DesignTokenWriter(_projectState.Object, _fileCommands.Object, Mock.Of<IGuiCommands>(),
            Mock.Of<Gum.Wireframe.IWireframeObjectManager>(), Mock.Of<IUndoManager>(), Mock.Of<IFileWatchIgnoreList>(), Mock.Of<Gum.Managers.IOutputManager>());
        _sut = new TokensTabViewModel(_projectState.Object, _fileCommands.Object, writer, _revealService.Object, Mock.Of<IUndoManager>(), Mock.Of<Gum.Services.Dialogs.IDialogService>());
    }

    public override void Dispose()
    {
        try { Directory.Delete(_directory, true); } catch { }
        base.Dispose();
    }

    private void ListFile(string alias, string json)
    {
        File.WriteAllText(Path.Combine(_directory, alias + ".tokens.json"), json);
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = alias, Path = alias + ".tokens.json" });
    }

    [Fact]
    public void Refresh_ShouldListTokensUnderTheirTopLevelGroup_WithValueSwatchAndDescription()
    {
        ListFile("Design", """
            {
              "colors": { "$type": "color", "primary": { "$value": "#2255ff", "$description": "Main brand color" } },
              "numbers": { "$type": "number", "padding": { "$value": 24 } },
              "strings": { "$type": "string", "title": { "$value": "Say \"hi\"" } },
              "typography": { "$type": "typography", "body": { "$value": {
                "fontFamily": "Arial", "fontSize": { "value": 18, "unit": "px" }, "fontWeight": 700,
                "letterSpacing": { "value": 0, "unit": "px" }, "lineHeight": 1.2 } } }
            }
            """);

        _sut.Refresh();

        _sut.IsTableVisible.ShouldBeTrue();
        _sut.IsEmptyStateVisible.ShouldBeFalse();
        _sut.IsFilePickerVisible.ShouldBeFalse();
        _sut.Rows.Select(row => (row.IsGroup, row.Name, row.Value, row.SwatchColor, row.Description)).ShouldBe(new (bool, string, string?, string?, string?)[]
        {
            (true, "colors", null, null, null),
            (false, "primary", "#2255FF", "#2255FF", "Main brand color"),
            (true, "numbers", null, null, null),
            (false, "padding", "24", null, null),
            // The text itself, not the C# literal a row's value would bake.
            (true, "strings", null, null, null),
            (false, "title", "Say \"hi\"", null, null),
            (true, "typography", null, null, null),
            (false, "body", "Arial · 18 px · Bold", null, null),
        });
        _sut.Rows[0].Type.ShouldBe("color");
    }

    [Fact]
    public void NewTokenFile_WithNoTokenFile_ShouldCreateDesignTokensJson_ListIt_AndShowTheTable()
    {
        _sut.Refresh();
        _sut.IsEmptyStateVisible.ShouldBeTrue();
        _sut.IsTableVisible.ShouldBeFalse();

        _sut.NewTokenFileCommand.Execute(null);

        File.Exists(Path.Combine(_directory, "Design.tokens.json")).ShouldBeTrue();
        DesignTokenFileReference listed = _project.DesignTokenFiles.ShouldHaveSingleItem();
        listed.Alias.ShouldBe("Design");
        listed.Path.ShouldBe("Design.tokens.json");
        _fileCommands.Verify(commands => commands.TryAutoSaveProject(It.IsAny<bool>()), Times.Once);
        _sut.IsEmptyStateVisible.ShouldBeFalse();
        _sut.IsTableVisible.ShouldBeTrue();
        _sut.SelectedFile!.Alias.ShouldBe("Design");
        _sut.Rows.ShouldBeEmpty();
    }

    [Fact]
    public void Refresh_OnAProjectTooOldForTokens_ShouldExplainInsteadOfOfferingANewFile()
    {
        _project.Version = (int)GumProjectSave.GumxVersions.DesignTokens - 1;

        _sut.Refresh();

        _sut.IsEmptyStateVisible.ShouldBeTrue();
        _sut.CanCreateTokenFile.ShouldBeFalse();
        _sut.EmptyStateMessage.ShouldContain("version");
        _sut.NewTokenFileCommand.CanExecute(null).ShouldBeFalse();
    }

    [Fact]
    public void FilePicker_WithTwoFiles_ShouldShow_AndListTheSelectedFilesTokens()
    {
        ListFile("Brand", """{ "colors": { "$type": "color", "primary": { "$value": "#ff0000" } } }""");
        // Not listed in the .gumx: found in the project folder, as the chip menu finds it.
        File.WriteAllText(Path.Combine(_directory, "Spacing.tokens.json"), """{ "numbers": { "$type": "number", "gap": { "$value": 8 } } }""");

        _sut.Refresh();

        _sut.IsFilePickerVisible.ShouldBeTrue();
        _sut.Files.Select(file => file.DisplayName).ShouldBe(new[] { "Brand · Brand.tokens.json", "Spacing · Spacing.tokens.json" });
        _sut.Rows.Where(row => !row.IsGroup).Select(row => row.Name).ShouldBe(new[] { "primary" });

        _sut.SelectedFile = _sut.Files[1];

        _sut.Rows.Where(row => !row.IsGroup).Select(row => (row.Name, row.Value)).ShouldBe(new[] { ("gap", (string?)"8") });
    }

    [Fact]
    public void ShowToken_ShouldSelectItsFileAndRow_AndAskForTheTab()
    {
        ListFile("Brand", """{ "colors": { "$type": "color", "primary": { "$value": "#ff0000" } } }""");
        ListFile("Spacing", """{ "numbers": { "$type": "number", "gap": { "$value": 8 }, "wide": { "$value": 32 } } }""");
        int showRequests = 0;
        _sut.ShowRequested += () => showRequests++;

        _sut.ShowToken(new DesignTokenInfo("Spacing", "numbers.wide", "number"));

        showRequests.ShouldBe(1);
        _sut.SelectedFile!.Alias.ShouldBe("Spacing");
        _sut.SelectedRow!.Path.ShouldBe("numbers.wide");
    }

    [Fact]
    public void RefreshIfStale_AfterAnOutsideEdit_ShouldShowTheNewValue_AndKeepTheSelectedFile()
    {
        ListFile("Brand", """{ "numbers": { "$type": "number", "gap": { "$value": 8 } } }""");
        ListFile("Spacing", """{ "numbers": { "$type": "number", "gap": { "$value": 8 } } }""");
        _sut.Refresh();
        _sut.SelectedFile = _sut.Files[1];

        File.WriteAllText(Path.Combine(_directory, "Spacing.tokens.json"), """{ "numbers": { "$type": "number", "gap": { "$value": 12 } } }""");
        _sut.RefreshIfStale();
        _sut.Rows.Single(row => !row.IsGroup).Value.ShouldBe("8", "nothing invalidated the token files yet");

        DesignTokenResolution.Invalidate();
        _sut.RefreshIfStale();

        _sut.SelectedFile!.Alias.ShouldBe("Spacing");
        _sut.Rows.Single(row => !row.IsGroup).Value.ShouldBe("12");
    }

    [Theory]
    // A top-level token after a group, before it, and between two groups: never under a group's heading.
    [InlineData("""{ "colors": { "$type": "color", "primary": { "$value": "#ff0000" } }, "base": { "$type": "number", "$value": 4 } }""")]
    [InlineData("""{ "base": { "$type": "number", "$value": 4 }, "colors": { "$type": "color", "primary": { "$value": "#ff0000" } } }""")]
    [InlineData("""{ "colors": { "$type": "color", "primary": { "$value": "#ff0000" } }, "base": { "$type": "number", "$value": 4 }, "numbers": { "$type": "number", "gap": { "$value": 8 } } }""")]
    public void Refresh_ShouldListTopLevelTokensFirst_WithNoHeading(string json)
    {
        ListFile("Design", json);

        _sut.Refresh();

        _sut.Rows[0].ShouldBe(_sut.Rows.Single(row => row.Path == "base"));
        _sut.Rows[0].Name.ShouldBe("base");
        _sut.Rows.Skip(1).First().IsGroup.ShouldBeTrue();
        _sut.Rows.Single(row => row.Path == "colors.primary").ShouldBe(_sut.Rows[2]);
    }

    [Fact]
    public void Refresh_OnAMalformedTokenFile_ShouldNotThrow_AndShowTheParseError()
    {
        ListFile("Broken", """{ "colors": { "$type": "color", "primary": { "$value": """);

        Should.NotThrow(() => _sut.Refresh());

        _sut.SelectedFile!.Alias.ShouldBe("Broken");
        _sut.Rows.ShouldBeEmpty();
        _sut.HasFileError.ShouldBeTrue();
        _sut.FileError.ShouldStartWith("Broken.tokens.json, line 1:");
    }

    [Fact]
    public void Refresh_OnAListedFileThatIsMissing_ShouldSaySo()
    {
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Gone", Path = "Gone.tokens.json" });

        _sut.Refresh();

        _sut.FileError.ShouldBe("Gone.tokens.json was not found.");
    }

    [Fact]
    public void Refresh_OnAWellFormedFile_ShouldShowNoError()
    {
        ListFile("Brand", """{ "numbers": { "$type": "number", "gap": { "$value": 8 } } }""");

        _sut.Refresh();

        _sut.HasFileError.ShouldBeFalse();
        _sut.FileError.ShouldBeEmpty();
    }

    [Fact]
    public void RefreshIfStale_AfterTheProjectVersionIsUpgradedInPlace_ShouldOfferNewTokenFile()
    {
        _project.Version = (int)GumProjectSave.GumxVersions.DesignTokens - 1;
        _sut.Refresh();
        _sut.CanCreateTokenFile.ShouldBeFalse();

        _project.Version = GumProjectSave.NativeVersion;
        _sut.RefreshIfStale();

        _sut.CanCreateTokenFile.ShouldBeTrue();
    }

    [Fact]
    public void OpenInEditor_ShouldOpenTheSelectedFile()
    {
        ListFile("Brand", """{ }""");
        _sut.Refresh();

        _sut.OpenInEditorCommand.Execute(null);

        _revealService.Verify(reveal => reveal.OpenFile(Path.Combine(_directory, "Brand.tokens.json")), Times.Once);
    }
}
