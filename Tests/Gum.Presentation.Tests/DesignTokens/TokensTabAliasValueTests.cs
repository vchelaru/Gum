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
using AmberIndex;
using Gum.ProjectServices;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.DesignTokens;

public class TokensTabAliasValueTests : BaseTestClass
{
    private readonly string _directory;
    private readonly string _tokenPath;
    private readonly GumProjectSave _project;
    private readonly TokensTabViewModel _sut;

    private const string Tokens = """
        {
          "sizes": { "$type": "dimension", "base": { "$value": { "value": 16, "unit": "px" } }, "gap": { "$value": "{sizes.base}" } },
          "typography": { "$type": "typography", "heading": { "$value": {
            "fontFamily": ["Arial", "sans-serif"], "fontSize": { "value": 1.5, "unit": "rem" }, "fontWeight": 700,
            "letterSpacing": { "value": 0, "unit": "px" }, "lineHeight": 1.2 } },
            "heavy": { "$value": { "fontFamily": "Arial", "fontSize": { "value": 16, "unit": "px" }, "fontWeight": 800,
            "letterSpacing": { "value": 0, "unit": "px" }, "lineHeight": 1.2 } },
            "medium": { "$value": { "fontFamily": "Arial", "fontSize": { "value": 16, "unit": "px" }, "fontWeight": 500,
            "letterSpacing": { "value": 0, "unit": "px" }, "lineHeight": 1.2 } } }
        }
        """;

    public TokensTabAliasValueTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "GumAliasValue_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _tokenPath = Path.Combine(_directory, "Design.tokens.json");
        File.WriteAllText(_tokenPath, Tokens);
        _project = new GumProjectSave { FullFileName = Path.Combine(_directory, "Project.gumx"), Version = GumProjectSave.NativeVersion };
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" });
        Mock<IProjectState> projectState = new();
        projectState.Setup(state => state.GumProjectSave).Returns(_project);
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
    public void BoldOff_OnWeight700_ShouldWrite400_AndGumReadsItNotBold_AndUndoRestoresTheFile()
    {
        Row("typography.heading").Typography!.IsBold.ShouldBeTrue();

        _sut.TrySetTypography(Row("typography.heading"), DesignTokenTypographyField.Bold, "false").ShouldBeTrue();

        File.ReadAllText(_tokenPath).ShouldContain("\"fontWeight\": 400");
        File.ReadAllText(_tokenPath).ShouldContain("\"value\": 1.5, \"unit\": \"rem\"");
        Row("typography.heading").Typography!.IsBold.ShouldBeFalse();
        DesignTokenResolution.TryGetTypographyValue(_project, _project.DesignTokenFiles[0], "typography.heading", out TokenTypography read).ShouldBeTrue();
        (read.FontWeight.Value >= 600).ShouldBeFalse();

        _sut.PerformUndo();
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
    }

    [Theory]
    [InlineData("typography.heavy", "true")]
    [InlineData("typography.medium", "false")]
    public void Bold_SetToTheStateTheWeightAlreadyHas_ShouldLeaveTheFileUnchanged(string path, string bold)
    {
        _sut.TrySetTypography(Row(path), DesignTokenTypographyField.Bold, bold).ShouldBeTrue();

        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
    }

    [Fact]
    public void ClearAlias_OnADimension_ShouldWriteADimensionValue()
    {
        _sut.ClearAlias(Row("sizes.gap")).ShouldBeTrue();

        string text = File.ReadAllText(_tokenPath);
        text.Substring(text.IndexOf("\"gap\"")).Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)[0].ShouldBe("\"gap\": { \"$value\": { \"value\": 16, \"unit\": \"px\" } } },");
    }
}
