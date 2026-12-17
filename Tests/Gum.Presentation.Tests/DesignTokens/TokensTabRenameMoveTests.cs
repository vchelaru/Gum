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

    private const string PrimaryChanges = "The following rows will be updated:\n• Screens/Main · Title.Text (BBCode tag)\n• Components/Card · Red" +
        "\n\nThe following aliases in \"Design.tokens.json\" will be updated:\n• colors.accent";

    [Fact]
    public void ChangesDetails_ShouldListEachRowAndEachAlias_AndBeEmptyWhenNothingReadsTheToken()
    {
        _sut.ChangesDetails(Row("colors.primary")).ShouldBe(PrimaryChanges);
        _sut.ChangesDetails(Row("numbers.gap")).ShouldBeEmpty();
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
    public void RenameToken_ShouldAskForTheName_ThenConfirmListingWhatChanges_AsAnElementRenameDoes()
    {
        string? message = null;
        string? title = null;
        string? initial = null;
        string?[] validated = Array.Empty<string?>();
        string? confirmation = null;
        // The dialog is open while the user types, so the validator is called before the rename.
        _dialogs.Setup(dialogs => dialogs.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>()))
            .Callback((string text, string? caption, GetUserStringOptions? options) =>
            {
                message = text;
                title = caption;
                initial = options!.InitialValue;
                validated = new[] { options.Validator!("primaryDark"), options.Validator("fresh") };
            })
            .Returns("base");
        _dialogs.Setup(dialogs => dialogs.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Callback((string text, string? _, MessageDialogStyle? _) => confirmation = text)
            .Returns(MessageDialogResult.Affirmative);

        _sut.RenameToken(Row("colors.primary"));

        message.ShouldBe("Enter new name:");
        title.ShouldBe("Rename Token");
        initial.ShouldBe("primary");
        validated.ShouldBe(new[] { "colors already has a token named primaryDark.", null });
        confirmation.ShouldBe("Are you sure you want to rename \"colors.primary\" to \"colors.base\"?\n\n" + PrimaryChanges);
        CardLine.ShouldBe("Red = {Design:colors.base}.Red");
    }

    [Fact]
    public void RenameToken_WhenTheConfirmationIsDeclined_ShouldChangeNothing()
    {
        _dialogs.Setup(dialogs => dialogs.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>())).Returns("base");
        _dialogs.Setup(dialogs => dialogs.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Returns(MessageDialogResult.Negative);

        _sut.RenameToken(Row("colors.primary"));

        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        CardLine.ShouldBe("Red = {Design:colors.primary}.Red");
    }

    [Fact]
    public void RenameToken_OfATokenNothingReads_ShouldNotConfirm()
    {
        _dialogs.Setup(dialogs => dialogs.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>())).Returns("spacing");

        _sut.RenameToken(Row("numbers.gap"));

        Row("numbers.spacing").ShouldNotBeNull();
        _dialogs.Verify(dialogs => dialogs.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()), Times.Never);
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

        message.ShouldBe("Are you sure you want to move \"colors.primary\" to \"brand.primary\"?\n\n" + PrimaryChanges);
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
