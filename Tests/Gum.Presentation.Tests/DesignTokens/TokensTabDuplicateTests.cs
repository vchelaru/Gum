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
using Gum.ProjectServices;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.DesignTokens;

/// <summary>Duplicating a token, and a token in error after an outside edit shown on its row (#9018).</summary>
public class TokensTabDuplicateTests : BaseTestClass
{
    private readonly string _directory;
    private readonly string _tokenPath;
    private readonly GumProjectSave _project;
    private readonly Mock<IDialogService> _dialogs = new();
    private readonly TokensTabViewModel _sut;

    private const string Tokens = """
        {
          "colors": { "$type": "color", "primary": { "$value": "#2255ff", "$description": "Buttons" },
            "accent": { "$value": "{colors.primary}" }, "primaryCopy": { "$value": "#000000" } }
        }
        """;

    public TokensTabDuplicateTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "GumDuplicate_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _tokenPath = Path.Combine(_directory, "Design.tokens.json");
        File.WriteAllText(_tokenPath, Tokens);
        _project = new GumProjectSave { FullFileName = Path.Combine(_directory, "Project.gumx"), Version = GumProjectSave.NativeVersion };
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" });
        ObjectFinder.Self.GumProjectSave = _project;
        Mock<IProjectState> projectState = new();
        projectState.Setup(state => state.GumProjectSave).Returns(_project);
        DesignTokenWriter writer = new DesignTokenWriter(projectState.Object, Mock.Of<IFileCommands>(), Mock.Of<IGuiCommands>(),
            Mock.Of<IWireframeObjectManager>(), Mock.Of<IUndoManager>(), Mock.Of<IFileWatchIgnoreList>(), Mock.Of<IOutputManager>());
        _sut = new TokensTabViewModel(projectState.Object, Mock.Of<IFileCommands>(), writer, Mock.Of<IFileSystemRevealService>(),
            Mock.Of<IUndoManager>(), _dialogs.Object);
        _sut.Refresh();
    }

    public override void Dispose()
    {
        try { Directory.Delete(_directory, true); } catch { }
        base.Dispose();
    }

    private DesignTokenTableRow Row(string path) => _sut.Rows.Single(row => row.Path == path);

    [Fact]
    public void Duplicate_ShouldCopyTheValueAndDescription_AsOneUndoStep()
    {
        _sut.TryDuplicate(Row("colors.primary"), "secondary").ShouldBeTrue();

        DesignTokenTableRow copy = Row("colors.secondary");
        copy.Value.ShouldBe(Row("colors.primary").Value);
        copy.Description.ShouldBe("Buttons");
        _sut.SelectedRow.ShouldBe(copy);

        _sut.PerformUndo();
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
    }

    [Fact]
    public void Duplicate_OfAnAlias_ShouldStayAnAlias()
    {
        _sut.TryDuplicate(Row("colors.accent"), "accent2").ShouldBeTrue();

        Row("colors.accent2").AliasTarget.ShouldBe("colors.primary");
    }

    [Fact]
    public void DuplicateRefusal_ShouldNameATakenName_AndAllowAFreeOne()
    {
        _sut.DuplicateRefusal(Row("colors.primary"), "primaryCopy").ShouldBe("colors already has a token named primaryCopy.");
        _sut.DuplicateRefusal(Row("colors.primary"), "a.b").ShouldBe("A name can't hold {, } or . or start with $.");
        _sut.DuplicateRefusal(Row("colors.primary"), "secondary").ShouldBeNull();
    }

    [Fact]
    public void DuplicateToken_ShouldOfferAFreeName_AndWriteTheAnswer()
    {
        GetUserStringOptions? offered = null;
        _dialogs.Setup(dialogs => dialogs.GetUserString(It.IsAny<string>(), "Duplicate Token", It.IsAny<GetUserStringOptions>()))
            .Callback<string, string?, GetUserStringOptions?>((_, _, options) => offered = options)
            .Returns("primary2");

        _sut.DuplicateToken(Row("colors.primary"));

        offered!.InitialValue.ShouldBe("primary2");
        Row("colors.primary2").Value.ShouldBe(Row("colors.primary").Value);
    }

    [Fact]
    public void AnAliasToAMissingToken_AfterAnOutsideEdit_ShouldShowOnItsRow()
    {
        File.WriteAllText(_tokenPath, Tokens.Replace("{colors.primary}", "{colors.gone}"));
        DesignTokenResolution.Invalidate();

        _sut.Refresh();

        Row("colors.accent").Error.ShouldBe("accent points at colors.gone, which doesn't exist.");
        Row("colors.primary").HasError.ShouldBeFalse();
    }

    [Fact]
    public void ARefusalFromTheTokenFile_ShouldNameNoSpecSection()
    {
        File.WriteAllText(_tokenPath, Tokens.Replace("{colors.primary}", "{colors.gone}"));
        DesignTokenResolution.Invalidate();
        _sut.Refresh();

        // AmberIndex refuses a copy that would add an error, in words that cite the DTCG spec.
        _sut.TryDuplicate(Row("colors.accent"), "accent2").ShouldBeFalse();

        Row("colors.accent").Error.ShouldNotBeNull();
        Row("colors.accent").Error!.ShouldNotContain("spec");
    }

    [Fact]
    public void DuplicateToken_ShouldSkipANumberedNameThatIsTaken()
    {
        _sut.TryDuplicate(Row("colors.primary"), "primary2").ShouldBeTrue();
        GetUserStringOptions? offered = null;
        _dialogs.Setup(dialogs => dialogs.GetUserString(It.IsAny<string>(), "Duplicate Token", It.IsAny<GetUserStringOptions>()))
            .Callback<string, string?, GetUserStringOptions?>((_, _, options) => offered = options)
            .Returns((string?)null);

        _sut.DuplicateToken(Row("colors.primary"));

        offered!.InitialValue.ShouldBe("primary3");
    }
}
