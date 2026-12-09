using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.DesignTokens;
using Gum.ProjectServices;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using GumRuntime;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.DesignTokens;

/// <summary>Renaming a token and moving it to another group, rewriting every reference (#9018 decision 3).</summary>
public class TokensTabRenameMoveTests : BaseTestClass
{
    private readonly string _directory;
    private readonly string _tokenPath;
    private readonly GumProjectSave _project;
    private readonly ComponentSave _card;
    private readonly ScreenSave _screen;
    private readonly Mock<IDialogService> _dialogs = new();
    private readonly TokensTabViewModel _sut;

    private const string Tokens = """
        {
          "colors": { "$type": "color", "primary": { "$value": "#2255ff" }, "accent": { "$value": "{colors.primary}" },
            "primaryDark": { "$value": "#112288" } },
          "brand": { "$type": "color", "main": { "$value": "#e03030" }, "primaryDark": { "$value": "#661111" } },
          "numbers": { "$type": "number", "gap": { "$value": 8 } }
        }
        """;

    public TokensTabRenameMoveTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "GumRenameMove_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _tokenPath = Path.Combine(_directory, "Design.tokens.json");
        File.WriteAllText(_tokenPath, Tokens);
        _project = new GumProjectSave { FullFileName = Path.Combine(_directory, "Project.gumx"), Version = GumProjectSave.NativeVersion };
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" });

        _card = new ComponentSave { Name = "Card", BaseType = "Container" };
        StateSave cardState = new StateSave { Name = "Default", ParentContainer = _card };
        cardState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string", Value = new List<string> { "Red = {Design:colors.primary}.Red" },
        });
        _card.States.Add(cardState);
        _project.Components.Add(_card);
        _screen = new ScreenSave { Name = "Main" };
        StateSave screenState = new StateSave { Name = "Default", ParentContainer = _screen };
        screenState.Variables.Add(new VariableSave
        {
            Name = "Title.Text", Type = "string", SetsValue = true, Value = "[Color={Design:colors.primary}]Hi[/Color]",
        });
        _screen.States.Add(screenState);
        _project.Screens.Add(_screen);
        ObjectFinder.Self.GumProjectSave = _project;
        GumExpressionService.Initialize();
        DesignTokenResolution.Install();
        DesignTokenResolution.Invalidate();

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
        ElementSaveExtensions.CustomResolveDesignTokens = null;
        ElementSaveExtensions.CustomEvaluateExpression = null;
        try { Directory.Delete(_directory, true); } catch { }
        base.Dispose();
    }

    private DesignTokenTableRow Row(string path) => _sut.Rows.Single(row => row.Path == path);

    private string CardLine => (string)_card.DefaultState!.VariableLists.Single().ValueAsIList![0]!;

    private string TitleText => (string)_screen.DefaultState!.Variables.Single().Value!;

    [Fact]
    public void Impact_ShouldCountTheRowsTheirElementsAndTheAliasesInTheFile()
    {
        DesignTokenRenameImpact impact = _sut.Impact(Row("colors.primary"));

        impact.Rows.ShouldBe(2);
        impact.Elements.ShouldBe(2);
        impact.Aliases.ShouldBe(1);
        impact.Describe("Design.tokens.json").ShouldBe("Rewrites 2 rows in 2 elements and 1 alias in Design.tokens.json.");
        _sut.Impact(Row("numbers.gap")).Describe("Design.tokens.json").ShouldBe("Nothing else reads it.");
    }

    [Fact]
    public void Rename_ShouldRewriteTheFileItsAliasesAndEveryRow_UsedByFollows_AndOneUndoRestoresAll()
    {
        _sut.TryRename(Row("colors.primary"), "base").ShouldBeTrue();

        string text = File.ReadAllText(_tokenPath);
        text.ShouldContain("\"base\": { \"$value\": \"#2255ff\" }");
        text.ShouldContain("\"accent\": { \"$value\": \"{colors.base}\" }");
        CardLine.ShouldBe("Red = {Design:colors.base}.Red");
        TitleText.ShouldBe("[Color={Design:colors.base}]Hi[/Color]");
        Row("colors.base").UsedBy.ShouldBe(2);
        _sut.SelectedRow!.Path.ShouldBe("colors.base");
        _sut.HistoryItems.ShouldBe(new[] { "Rename colors.primary to base" });

        _sut.PerformUndo();

        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        CardLine.ShouldBe("Red = {Design:colors.primary}.Red");
        TitleText.ShouldBe("[Color={Design:colors.primary}]Hi[/Color]");
        Row("colors.primary").UsedBy.ShouldBe(2);
    }

    [Theory]
    [InlineData("primaryDark", "colors already has a token named primaryDark.")]
    [InlineData("a.b", "A name can't hold {, } or . or start with $.")]
    [InlineData("$x", "A name can't hold {, } or . or start with $.")]
    [InlineData(" ", "Enter a name.")]
    public void Rename_ToANameThatIsTakenOrInvalid_ShouldBeRefusedWithAPlainMessage_AndChangeNothing(string name, string message)
    {
        _sut.RenameRefusal(Row("colors.primary"), name).ShouldBe(message);

        _sut.TryRename(Row("colors.primary"), name).ShouldBeFalse();

        Row("colors.primary").Error.ShouldBe(message);
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        CardLine.ShouldBe("Red = {Design:colors.primary}.Red");
    }

    [Fact]
    public void RenameToken_ShouldAskForTheNameShowingTheImpact_AndValidateAsTheUserTypes()
    {
        string? message = null;
        string? initial = null;
        string?[] validated = Array.Empty<string?>();
        // The dialog is open while the user types, so the validator is called before the rename.
        _dialogs.Setup(dialogs => dialogs.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>()))
            .Callback((string text, string? _, GetUserStringOptions? options) =>
            {
                message = text;
                initial = options!.InitialValue;
                validated = new[] { options.Validator!("primaryDark"), options.Validator("fresh") };
            })
            .Returns("base");

        _sut.RenameToken(Row("colors.primary"));

        message.ShouldBe("Rename colors.primary. Rewrites 2 rows in 2 elements and 1 alias in Design.tokens.json.");
        initial.ShouldBe("primary");
        validated.ShouldBe(new[] { "colors already has a token named primaryDark.", null });
        CardLine.ShouldBe("Red = {Design:colors.base}.Red");
    }

    [Fact]
    public void MoveTargets_ShouldListTheOtherGroupsOfTheSameType()
    {
        _sut.MoveTargets(Row("colors.primary")).ShouldBe(new[] { "brand" });
        _sut.MoveTargets(Row("numbers.gap")).ShouldBeEmpty();
    }

    [Fact]
    public void Move_AfterConfirmingTheImpact_ShouldRewriteEverything_AndOneUndoRestoresAll()
    {
        string? message = null;
        _dialogs.Setup(dialogs => dialogs.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Callback((string text, string? _, MessageDialogStyle? _) => message = text)
            .Returns(MessageDialogResult.Affirmative);

        _sut.TryMove(Row("colors.primary"), "brand").ShouldBeTrue();

        message.ShouldBe("Move colors.primary to brand? Rewrites 2 rows in 2 elements and 1 alias in Design.tokens.json.");
        File.ReadAllText(_tokenPath).ShouldContain("\"accent\": { \"$value\": \"{brand.primary}\" }");
        CardLine.ShouldBe("Red = {Design:brand.primary}.Red");
        TitleText.ShouldBe("[Color={Design:brand.primary}]Hi[/Color]");
        Row("brand.primary").UsedBy.ShouldBe(2);
        _sut.HistoryItems.ShouldBe(new[] { "Move colors.primary to brand" });

        _sut.PerformUndo();

        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        CardLine.ShouldBe("Red = {Design:colors.primary}.Red");
    }

    [Fact]
    public void Move_WhenTheImpactIsDeclined_ShouldChangeNothing()
    {
        _dialogs.Setup(dialogs => dialogs.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Returns(MessageDialogResult.Negative);

        _sut.TryMove(Row("colors.primary"), "brand").ShouldBeFalse();

        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        CardLine.ShouldBe("Red = {Design:colors.primary}.Red");
    }

    [Fact]
    public void Move_IntoAGroupThatHasTheName_ShouldBeRefusedWithAPlainMessage_AndAskNothing()
    {
        _sut.TryMove(Row("colors.primaryDark"), "brand").ShouldBeFalse();

        Row("colors.primaryDark").Error.ShouldBe("brand already has a token named primaryDark.");
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        _dialogs.Verify(dialogs => dialogs.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()), Times.Never);
    }
}
