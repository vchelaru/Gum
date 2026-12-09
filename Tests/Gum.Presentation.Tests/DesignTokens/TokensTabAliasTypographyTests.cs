using Gum.Commands;
using Gum.DataTypes;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.DesignTokens;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.DesignTokens;

/// <summary>The Tokens tab's alias editing, typography editor and kept refused text (#9018).</summary>
public class TokensTabAliasTypographyTests : BaseTestClass
{
    private readonly string _directory;
    private readonly string _tokenPath;
    private readonly TokensTabViewModel _sut;

    private const string Tokens = """
        {
          "colors": { "$type": "color",
            "primary": { "$value": "#2255ff" },
            "accent": { "$value": "{colors.primary}" },
            "danger": { "$value": "#e03030" } },
          "numbers": { "$type": "number", "padding": { "$value": 24 } },
          "typography": { "$type": "typography", "body": { "$value": {
            "fontFamily": ["Arial", "sans-serif"], "fontSize": { "value": 1.5, "unit": "rem" }, "fontWeight": 400,
            "letterSpacing": { "value": 0, "unit": "px" }, "lineHeight": 1.2 } } }
        }
        """;

    public TokensTabAliasTypographyTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "Gum9018t_" + Guid.NewGuid().ToString("N"));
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
            Mock.Of<IUndoManager>(), Mock.Of<IDialogService>());
        _sut.Refresh();
    }

    public override void Dispose()
    {
        try { Directory.Delete(_directory, true); } catch { }
        base.Dispose();
    }

    private DesignTokenTableRow Row(string path) => _sut.Rows.Single(row => row.Path == path);

    [Fact]
    public void AliasCandidates_ShouldBeTheOtherTokensOfTheSameType()
    {
        _sut.AliasCandidates(Row("colors.danger")).ShouldBe(new[] { "colors.primary", "colors.accent" });
        _sut.AliasCandidates(Row("numbers.padding")).ShouldBeEmpty();
    }

    [Fact]
    public void AnAliasRow_ShouldShowItsTarget_AndTheResolvedSwatch()
    {
        DesignTokenTableRow accent = Row("colors.accent");

        accent.AliasTarget.ShouldBe("colors.primary");
        accent.SwatchColor.ShouldBe("#2255FF");
        accent.IsEditable.ShouldBeFalse();
    }

    [Fact]
    public void SetAlias_ShouldWriteTheAlias_AsOneStep()
    {
        _sut.SetAlias(Row("colors.danger"), "colors.primary").ShouldBeTrue();

        File.ReadAllText(_tokenPath).ShouldContain("\"danger\": { \"$value\": \"{colors.primary}\" }");
        Row("colors.danger").AliasTarget.ShouldBe("colors.primary");
        _sut.HistoryItems.ShouldBe(new[] { "Alias colors.danger to colors.primary" });
        _sut.PerformUndo();
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
    }

    [Fact]
    public void SetAlias_ThatClosesALoop_ShouldBeRefusedOnTheRow_AndWriteNothing()
    {
        _sut.SetAlias(Row("colors.primary"), "colors.accent").ShouldBeFalse();

        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        Row("colors.primary").Error.ShouldBe("colors.primary can't point at colors.accent: that makes a loop (colors.primary → colors.accent → colors.primary).");
        _sut.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public void SetAlias_ToAnotherType_ShouldBeRefused()
    {
        _sut.SetAlias(Row("numbers.padding"), "colors.primary").ShouldBeFalse();

        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        Row("numbers.padding").Error.ShouldBe("numbers.padding can't point at colors.primary: it is a color token, and numbers.padding is a number.");
    }

    [Fact]
    public void ClearAlias_ShouldWriteTheResolvedValue_AndMakeTheRowEditable()
    {
        _sut.ClearAlias(Row("colors.accent")).ShouldBeTrue();

        File.ReadAllText(_tokenPath).ShouldContain("\"accent\": { \"$value\": \"#2255ff\" }");
        Row("colors.accent").AliasTarget.ShouldBeNull();
        Row("colors.accent").IsEditable.ShouldBeTrue();
        _sut.HistoryItems.ShouldBe(new[] { "Set colors.accent to #2255FF" });
    }

    [Fact]
    public void TypographyRow_ShouldShowTheFieldsGumApplies()
    {
        DesignTokenTypographyFields fields = Row("typography.body").Typography!;

        fields.Font.ShouldBe("Arial");
        fields.Size.ShouldBe("24");
        fields.IsBold.ShouldBeFalse();
        fields.LetterSpacing.ShouldBe("0");
        fields.LineHeight.ShouldBe("1.2");
        Row("typography.body").IsEditable.ShouldBeTrue();
    }

    [Fact]
    public void TrySetTypography_ShouldRewriteOnlyTheEditedValue()
    {
        _sut.TrySetTypography(Row("typography.body"), DesignTokenTypographyField.Bold, "true").ShouldBeTrue();

        string written = File.ReadAllText(_tokenPath);
        written.ShouldContain("\"fontWeight\": 700");
        written.ShouldContain("\"fontFamily\": [\"Arial\", \"sans-serif\"]");
        written.ShouldContain("\"value\": 1.5, \"unit\": \"rem\"");
        _sut.HistoryItems.ShouldBe(new[] { "Set Bold of typography.body to true" });

        _sut.TrySetTypography(Row("typography.body"), DesignTokenTypographyField.Size, "20").ShouldBeTrue();
        File.ReadAllText(_tokenPath).ShouldContain("\"fontSize\": { \"value\": 20, \"unit\": \"px\" }");
        Row("typography.body").Typography!.Size.ShouldBe("20");

        _sut.TrySetTypography(Row("typography.body"), DesignTokenTypographyField.Font, "Verdana").ShouldBeTrue();
        File.ReadAllText(_tokenPath).ShouldContain("\"fontFamily\": [\"Verdana\", \"sans-serif\"]");
    }

    [Fact]
    public void TrySetTypography_NotANumber_ShouldKeepTheTypedText_WithTheReason()
    {
        _sut.TrySetTypography(Row("typography.body"), DesignTokenTypographyField.LineHeight, "tall").ShouldBeFalse();

        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        DesignTokenTableRow row = Row("typography.body");
        row.Error.ShouldBe("Enter a number.");
        row.RefusedField.ShouldBe(DesignTokenTypographyField.LineHeight);
        row.RefusedText.ShouldBe("tall");
    }

    [Fact]
    public void TrySetValue_Refused_ShouldKeepTheTypedText_UntilAValidEdit()
    {
        _sut.TrySetValue(Row("numbers.padding"), "32px").ShouldBeFalse();

        Row("numbers.padding").RefusedText.ShouldBe("32px");
        Row("numbers.padding").RefusedField.ShouldBeNull();

        _sut.TrySetValue(Row("numbers.padding"), "32").ShouldBeTrue();
        Row("numbers.padding").RefusedText.ShouldBeNull();
    }
}
