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

/// <summary>
/// The Tokens tab's filter box, Show usages, and decision 3's checks before a rename or move: a refusal while a row that
/// reads the token does not resolve, and a warning for a token file outside the project folder (#9018).
/// </summary>
public class TokensTabUsagesFilterTests : BaseTestClass
{
    private readonly string _directory;
    private readonly string _projectDirectory;
    private readonly string _tokenPath;
    private readonly GumProjectSave _project;
    private readonly ComponentSave _card;
    private readonly Mock<IDialogService> _dialogs = new();
    private readonly Mock<IDesignTokenUsageNavigator> _navigator = new();
    private readonly TokensTabViewModel _sut;

    private const string Tokens = """
        {
          "colors": { "$type": "color", "primary": { "$value": "#2255ff" }, "accent": { "$value": "#e03030" } },
          "numbers": { "$type": "number", "gap": { "$value": 8 }, "padding": { "$value": 24 } }
        }
        """;

    public TokensTabUsagesFilterTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "GumUsagesFilter_" + Guid.NewGuid().ToString("N"));
        _projectDirectory = Path.Combine(_directory, "Project");
        Directory.CreateDirectory(_projectDirectory);
        _tokenPath = Path.Combine(_projectDirectory, "Design.tokens.json");
        File.WriteAllText(_tokenPath, Tokens);
        _project = new GumProjectSave { FullFileName = Path.Combine(_projectDirectory, "Project.gumx"), Version = GumProjectSave.NativeVersion };
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" });

        _card = new ComponentSave { Name = "Card", BaseType = "Container" };
        StateSave cardState = new StateSave { Name = "Default", ParentContainer = _card };
        cardState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string",
            Value = new List<string> { "Red = {Design:colors.primary}.Red", "Width = {Design:numbers.gap}" },
        });
        _card.States.Add(cardState);
        _project.Components.Add(_card);
        ObjectFinder.Self.GumProjectSave = _project;
        GumExpressionService.Initialize();
        DesignTokenResolution.Install();
        DesignTokenResolution.Invalidate();

        Mock<IProjectState> projectState = new();
        projectState.Setup(state => state.GumProjectSave).Returns(_project);
        DesignTokenWriter writer = new DesignTokenWriter(projectState.Object, Mock.Of<IFileCommands>(), Mock.Of<IGuiCommands>(),
            Mock.Of<IWireframeObjectManager>(), Mock.Of<IUndoManager>(), Mock.Of<IFileWatchIgnoreList>(), Mock.Of<IOutputManager>());
        _sut = new TokensTabViewModel(projectState.Object, Mock.Of<IFileCommands>(), writer, Mock.Of<IFileSystemRevealService>(),
            Mock.Of<IUndoManager>(), _dialogs.Object, _navigator.Object);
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

    private List<string> CardLines => _card.DefaultState!.VariableLists.Single().ValueAsIList!.Cast<string>().ToList();

    [Fact]
    public void Filter_ShouldKeepTokensWhosePathHasTheText_AndTheirGroupHeadings()
    {
        _sut.FilterText = "PRI";

        _sut.Rows.Select(row => row.Path).ShouldBe(new[] { "colors", "colors.primary" });

        _sut.FilterText = "numbers";

        _sut.Rows.Select(row => row.Path).ShouldBe(new[] { "numbers", "numbers.gap", "numbers.padding" });

        _sut.FilterText = string.Empty;

        _sut.Rows.Count(row => row.IsToken).ShouldBe(4);
    }

    [Fact]
    public void Filter_ShouldStay_WhenTheTableIsFilledAgainAfterAnEdit()
    {
        _sut.FilterText = "gap";

        _sut.TrySetValue(Row("numbers.gap"), "10").ShouldBeTrue();

        _sut.Rows.Select(row => row.Path).ShouldBe(new[] { "numbers", "numbers.gap" });
    }

    [Fact]
    public void Usages_ShouldListTheRowsThatReadTheToken_AndShowUsageNavigatesToOne()
    {
        IReadOnlyList<DesignTokenUsage> usages = _sut.Usages(Row("numbers.gap"));

        usages.Select(usage => usage.Describe()).ShouldBe(new[] { "Components/Card · Width" });
        _sut.Usages(Row("numbers.padding")).ShouldBeEmpty();

        _sut.ShowUsage(usages[0]);

        _navigator.Verify(navigator => navigator.Show(usages[0]), Times.Once);
    }

    [Fact]
    public void RenameAndMove_ShouldBeRefusedUpFront_WhileARowThatReadsTheTokenDoesNotResolve()
    {
        _card.DefaultState!.VariableLists.Single().ValueAsIList!.Add("Height = {Design:colors.primary}.Missing");

        _sut.TryRename(Row("colors.primary"), "base").ShouldBeFalse();

        Row("colors.primary").Error.ShouldBe(
            "Components/Card · Height doesn't give a value now, so renaming or moving the token could not keep it working. Fix that row first.");
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        CardLines[0].ShouldBe("Red = {Design:colors.primary}.Red");

        _sut.TryMove(Row("colors.primary"), "numbers").ShouldBeFalse();
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
    }

    [Fact]
    public void Rename_OfATokenFileOutsideTheProjectFolder_ShouldWarnThatOtherProjectsAreNotRewritten()
    {
        string outside = Path.Combine(_directory, "Shared.tokens.json");
        File.WriteAllText(outside, Tokens);
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Shared", Path = "../Shared.tokens.json" });
        _sut.Refresh();
        _sut.SelectedFile = _sut.Files.Single(file => file.Alias == "Shared");
        string? confirmation = null;
        _dialogs.Setup(dialogs => dialogs.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>())).Returns("spacing");
        _dialogs.Setup(dialogs => dialogs.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Callback((string text, string? _, MessageDialogStyle? _) => confirmation = text)
            .Returns(MessageDialogResult.Affirmative);

        // Nothing in this project reads Shared:numbers.gap, but another project may.
        _sut.RenameToken(Row("numbers.gap"));

        confirmation.ShouldBe("Are you sure you want to rename \"numbers.gap\" to \"numbers.spacing\"?\n\n" +
            "Shared.tokens.json is outside the project folder, so other projects that use it are not rewritten.");
        File.ReadAllText(outside).ShouldContain("\"spacing\"");
    }

    [Fact]
    public void Filter_MatchingNothing_ShowsNoRows_AndDropsAFilteredOutSelection()
    {
        _sut.SelectedRow = Row("numbers.gap");
        _sut.FilterText = "zzz";
        _sut.Rows.ShouldBeEmpty();
        _sut.SelectedRow.ShouldBeNull();
    }

    [Fact]
    public void Rename_IsNotBlocked_ByAnUnresolvedRowReadingAnotherToken()
    {
        _card.DefaultState!.VariableLists.Single().ValueAsIList!.Add("Height = {Design:colors.primary}.Missing");
        _sut.TryRename(Row("numbers.gap"), "spacing").ShouldBeTrue();
        CardLines.ShouldContain("Width = {Design:numbers.spacing}");
    }

    [Fact]
    public void Rename_InsideTheProjectFolder_WithNoUsages_AsksNothing()
    {
        _dialogs.Setup(dialogs => dialogs.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>())).Returns("inset");
        _sut.RenameToken(Row("numbers.padding"));
        _dialogs.Verify(dialogs => dialogs.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()), Times.Never);
        File.ReadAllText(_tokenPath).ShouldContain("\"inset\"");
    }

    [Fact]
    public void Move_OfATokenFileOutsideTheProjectFolder_Warns()
    {
        string outside = Path.Combine(_directory, "Shared.tokens.json");
        File.WriteAllText(outside, """{ "a": { "$type": "number", "gap": { "$value": 8 } }, "b": { "$type": "number", "x": { "$value": 1 } } }""");
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Shared", Path = "../Shared.tokens.json" });
        _sut.Refresh();
        _sut.SelectedFile = _sut.Files.Single(file => file.Alias == "Shared");
        string? confirmation = null;
        _dialogs.Setup(dialogs => dialogs.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Callback((string text, string? _, MessageDialogStyle? _) => confirmation = text)
            .Returns(MessageDialogResult.Affirmative);

        _sut.TryMove(Row("a.gap"), "b").ShouldBeTrue();

        confirmation.ShouldNotBeNull();
        confirmation.ShouldContain("is outside the project folder");
    }
}
