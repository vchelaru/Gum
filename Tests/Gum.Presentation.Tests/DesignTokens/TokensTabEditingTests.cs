using Gum.Commands;
using Gum.DataTypes;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.DesignTokens;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.DesignTokens;

/// <summary>Editing values and descriptions in the Tokens tab, its inline refusals, and its per-file undo (#9018).</summary>
public class TokensTabEditingTests : BaseTestClass
{
    private readonly string _directory;
    private readonly string _tokenPath;
    private readonly TokensTabViewModel _sut;

    private const string Tokens = """
        {
          "colors": { "$type": "color", "primary": { "$value": "#2255ff" }, "link": { "$value": "{colors.primary}" } },
          "numbers": { "$type": "number", "padding": { "$value": 24 } },
          "strings": { "$type": "string", "title": { "$value": "Card" } },
          "booleans": { "$type": "boolean", "shadow": { "$value": true } },
          "typography": { "$type": "typography", "body": { "$value": {
            "fontFamily": "Arial", "fontSize": { "value": 18, "unit": "px" }, "fontWeight": 400,
            "letterSpacing": { "value": 0, "unit": "px" }, "lineHeight": 1.2 } } }
        }
        """;

    public TokensTabEditingTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "Gum9018e_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _tokenPath = Path.Combine(_directory, "Design.tokens.json");
        File.WriteAllText(_tokenPath, Tokens);
        GumProjectSave project = new GumProjectSave { FullFileName = Path.Combine(_directory, "Project.gumx"), Version = GumProjectSave.NativeVersion };
        project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" });
        Mock<IProjectState> projectState = new();
        projectState.Setup(state => state.GumProjectSave).Returns(project);
        DesignTokenWriter writer = new DesignTokenWriter(projectState.Object, Mock.Of<IFileCommands>(), Mock.Of<IGuiCommands>(),
            Mock.Of<IWireframeObjectManager>(), Mock.Of<IUndoManager>(), Mock.Of<IFileWatchIgnoreList>(), Mock.Of<IOutputManager>());
        _sut = new TokensTabViewModel(projectState.Object, Mock.Of<IFileCommands>(), writer, Mock.Of<IFileSystemRevealService>(),
            Mock.Of<IUndoManager>(), Mock.Of<Gum.Services.Dialogs.IDialogService>());
        _sut.Refresh();
    }

    public override void Dispose()
    {
        try { Directory.Delete(_directory, true); } catch { }
        base.Dispose();
    }

    private DesignTokenTableRow Row(string path) => _sut.Rows.Single(row => row.Path == path);

    [Theory]
    [InlineData("colors.primary", "#00ff0080", "\"$value\": \"#00ff0080\"", "#00FF0080")]
    [InlineData("colors.primary", "33CC99", "\"$value\": \"#33cc99\"", "#33CC99")]
    [InlineData("numbers.padding", "32.5", "\"$value\": 32.5", "32.5")]
    [InlineData("strings.title", "Say \"hi\"", "\"$value\": \"Say \\\"hi\\\"\"", "Say \"hi\"")]
    [InlineData("booleans.shadow", "false", "\"$value\": false", "false")]
    public void TrySetValue_ShouldWriteTheTokensType_AndShowTheNewValue(string path, string text, string written, string shown)
    {
        bool applied = _sut.TrySetValue(Row(path), text);

        applied.ShouldBeTrue();
        File.ReadAllText(_tokenPath).ShouldContain(written);
        Row(path).Value.ShouldBe(shown);
        Row(path).Error.ShouldBeNull();
        _sut.SelectedRow!.Path.ShouldBe(path);
    }

    [Theory]
    [InlineData("numbers.padding", "wide", "Enter a number.")]
    [InlineData("colors.primary", "#12", "Enter a color as #RRGGBB or #RRGGBBAA.")]
    [InlineData("booleans.shadow", "maybe", "Enter true or false.")]
    public void TrySetValue_WithTextTheTypeCannotTake_ShouldLeaveTheFile_AndShowWhyOnTheRow(string path, string text, string error)
    {
        bool applied = _sut.TrySetValue(Row(path), text);

        applied.ShouldBeFalse();
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        Row(path).Error.ShouldBe(error);

        // The next edit that applies clears it.
        _sut.TrySetValue(Row("strings.title"), "Other").ShouldBeTrue();
        Row(path).Error.ShouldBeNull();
    }

    [Fact]
    public void TrySetValue_WithTheValueItAlreadyHas_ShouldWriteNothing()
    {
        _sut.TrySetValue(Row("numbers.padding"), "24").ShouldBeTrue();

        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        _sut.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public void TrySetDescription_ShouldWriteIt_AndAnEmptyOneRemovesIt()
    {
        _sut.TrySetDescription(Row("numbers.padding"), "Space inside cards").ShouldBeTrue();
        File.ReadAllText(_tokenPath).ShouldContain("\"$description\": \"Space inside cards\"");
        Row("numbers.padding").Description.ShouldBe("Space inside cards");

        _sut.TrySetDescription(Row("numbers.padding"), "").ShouldBeTrue();
        File.ReadAllText(_tokenPath).ShouldNotContain("$description");
    }

    [Fact]
    public void Rows_ShouldBeEditable_ForColorNumberStringBooleanAndTypographyValues_NotAliases()
    {
        Row("colors.primary").IsEditable.ShouldBeTrue();
        Row("numbers.padding").IsEditable.ShouldBeTrue();
        Row("strings.title").IsEditable.ShouldBeTrue();
        Row("booleans.shadow").IsEditable.ShouldBeTrue();
        Row("booleans.shadow").IsBooleanEditor.ShouldBeTrue();
        Row("colors.link").IsEditable.ShouldBeFalse("an alias is changed through Set alias, not typed");
        Row("typography.body").IsTypographyEditor.ShouldBeTrue();
        Row("typography.body").IsTextEditor.ShouldBeFalse();
        _sut.TrySetValue(Row("colors.link"), "#000000").ShouldBeFalse();
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
    }

    [Fact]
    public void UndoAndRedo_ShouldStepTheSelectedFile_AndRefreshTheTable()
    {
        _sut.TrySetValue(Row("numbers.padding"), "32");
        _sut.TrySetDescription(Row("numbers.padding"), "Inside");
        _sut.CanUndo.ShouldBeTrue();

        _sut.PerformUndo();
        Row("numbers.padding").Description.ShouldBeNull();
        Row("numbers.padding").Value.ShouldBe("32");

        _sut.PerformUndo();
        Row("numbers.padding").Value.ShouldBe("24");
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        _sut.CanUndo.ShouldBeFalse();

        _sut.PerformRedo();
        Row("numbers.padding").Value.ShouldBe("32");
        _sut.CanRedo.ShouldBeTrue();
    }

    [Fact]
    public void ProjectLoaded_ShouldForgetTheTokenFileHistories()
    {
        _sut.TrySetValue(Row("numbers.padding"), "32");

        _sut.ReactToProjectLoaded();

        _sut.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public void TrySetValue_ValidNumberAfterARefusal_ShouldClearTheRowsError()
    {
        _sut.TrySetValue(Row("numbers.padding"), "32px").ShouldBeFalse();
        Row("numbers.padding").Error.ShouldBe("Enter a number.");
        Row("numbers.padding").Value.ShouldBe("24", "a refused edit leaves the old value");

        _sut.TrySetValue(Row("numbers.padding"), "32").ShouldBeTrue();

        Row("numbers.padding").Error.ShouldBeNull();
        Row("numbers.padding").Value.ShouldBe("32");
    }
}
