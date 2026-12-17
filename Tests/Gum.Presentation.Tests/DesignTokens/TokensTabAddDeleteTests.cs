using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.DesignTokens;
using Gum.ProjectServices;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using Gum.Wireframe;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.DesignTokens;

/// <summary>The Tokens tab's + Token, Delete with its warning, the Used by count, and the history it lists (#9018).</summary>
public class TokensTabAddDeleteTests : BaseTestClass
{
    private readonly string _directory;
    private readonly string _tokenPath;
    private readonly GumProjectSave _project;
    private readonly Mock<IDialogService> _dialogService = new();
    private readonly Mock<IUndoManager> _undoManager = new();
    private readonly TokensTabViewModel _sut;
    private GetUserStringOptions? _promptOptions;
    private string? _promptMessage;
    private string? _promptTitle;
    private string? _promptAnswer;
    private string? _shownMessage;
    private MessageDialogResult _messageAnswer = MessageDialogResult.Affirmative;

    private const string Tokens = """
        {
          "colors": { "$type": "color", "primary": { "$value": "#2255ff" }, "link": { "$value": "{colors.primary}" } },
          "numbers": { "$type": "number", "padding": { "$value": 24 } }
        }
        """;

    public TokensTabAddDeleteTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "Gum9018a_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _tokenPath = Path.Combine(_directory, "Design.tokens.json");
        File.WriteAllText(_tokenPath, Tokens);
        _project = new GumProjectSave { FullFileName = Path.Combine(_directory, "Project.gumx"), Version = GumProjectSave.NativeVersion };
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Design", Path = "Design.tokens.json" });
        ComponentSave card = new ComponentSave { Name = "Card", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = card };
        state.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Background.VariableReferences",
            Type = "string",
            Value = new List<string> { "FillColor = {Design:colors.primary}", "Width = {Design:numbers.padding}" },
        });
        state.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences", Type = "string", Value = new List<string> { "Height = {Design:numbers.padding}" },
        });
        card.States.Add(state);
        _project.Components.Add(card);

        Mock<IProjectState> projectState = new();
        projectState.Setup(item => item.GumProjectSave).Returns(_project);
        _dialogService
            .Setup(dialog => dialog.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>()))
            .Callback<string, string?, GetUserStringOptions?>((message, title, options) =>
            {
                _promptMessage = message;
                _promptTitle = title;
                _promptOptions = options;
            })
            .Returns(() => _promptAnswer);
        _dialogService
            .Setup(dialog => dialog.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Callback<string, string?, MessageDialogStyle?>((message, _, _) => _shownMessage = message)
            .Returns(() => _messageAnswer);
        DesignTokenWriter writer = new DesignTokenWriter(projectState.Object, Mock.Of<IFileCommands>(), Mock.Of<IGuiCommands>(),
            Mock.Of<IWireframeObjectManager>(), Mock.Of<IUndoManager>(), Mock.Of<IFileWatchIgnoreList>(), Mock.Of<IOutputManager>());
        _sut = new TokensTabViewModel(projectState.Object, Mock.Of<IFileCommands>(), writer, Mock.Of<IFileSystemRevealService>(),
            _undoManager.Object, _dialogService.Object);
        _sut.Refresh();
    }

    public override void Dispose()
    {
        try { Directory.Delete(_directory, true); } catch { }
        base.Dispose();
    }

    private DesignTokenTableRow Row(string path) => _sut.Rows.Single(row => row.Path == path);

    [Fact]
    public void Rows_ShouldCountTheRowsThatUseEachToken()
    {
        Row("colors.primary").UsedBy.ShouldBe(1);
        Row("numbers.padding").UsedBy.ShouldBe(2);
        Row("colors.link").UsedBy.ShouldBe(0);
    }

    [Theory]
    [InlineData("color", "colors.accent", "\"$value\": \"#ffffff\"", "New Color Token")]
    [InlineData("number", "numbers.gap", "\"$value\": 0", "New Number Token")]
    [InlineData("string", "strings.gap", "\"$value\": \"\"", "New String Token")]
    [InlineData("boolean", "booleans.gap", "\"$value\": false", "New Boolean Token")]
    public void AddToken_ShouldAskForTheName_AndAddItToTheTypesGroup_AsOneStep(string type, string path, string written, string title)
    {
        _promptAnswer = path.Substring(path.IndexOf('.') + 1);

        _sut.AddToken(type);

        _promptTitle.ShouldBe(title);
        _promptMessage.ShouldBe($"Name of the token in the {path.Substring(0, path.IndexOf('.'))} group of \"Design.tokens.json\".");
        File.ReadAllText(_tokenPath).ShouldContain(written);
        _sut.SelectedRow!.Path.ShouldBe(path);
        _sut.HistoryItems.ShouldBe(new[] { "Add " + path });
        _sut.PerformUndo();
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
    }

    [Fact]
    public void AddToken_NameValidator_ShouldRefuseANameTheGroupHas_AndCancelWritesNothing()
    {
        _promptAnswer = null;

        _sut.AddToken("color");

        _promptOptions!.Validator!("primary").ShouldNotBeNullOrEmpty();
        _promptOptions.Validator!("accent").ShouldBeNull();
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        _sut.CanUndo.ShouldBeFalse();
    }

    [Fact]
    public void DeleteToken_UsedByRows_ShouldNameThemFirst_AndDeleteOnlyOnYes()
    {
        _messageAnswer = MessageDialogResult.Negative;

        _sut.DeleteToken(Row("numbers.padding"));

        _shownMessage.ShouldBe("Delete \"numbers.padding\"? These rows will lose their value and show GUM0051:\n" +
            "• Components/Card · Background.Width\n• Components/Card · Height");
        File.ReadAllText(_tokenPath).ShouldBe(Tokens);

        _messageAnswer = MessageDialogResult.Affirmative;
        _sut.DeleteToken(Row("numbers.padding"));

        File.ReadAllText(_tokenPath).ShouldNotContain("padding");
        _sut.Rows.Any(row => row.Path == "numbers.padding").ShouldBeFalse();
        _sut.HistoryItems.ShouldBe(new[] { "Delete numbers.padding" });
    }

    [Fact]
    public void DeleteToken_UnusedToken_ShouldDeleteWithoutAsking()
    {
        _sut.DeleteToken(Row("colors.link"));

        _shownMessage.ShouldBeNull();
        File.ReadAllText(_tokenPath).ShouldNotContain("link");
    }

    [Fact]
    public void HistoryItems_ShouldListTheShownFilesSteps_AndRaiseHistoryChanged()
    {
        int raised = 0;
        _sut.HistoryChanged += () => raised++;

        _sut.TrySetValue(Row("numbers.padding"), "32");
        _sut.TrySetDescription(Row("numbers.padding"), "Inside cards");
        _sut.PerformUndo();

        _sut.HistoryItems.ShouldBe(new[] { "Set numbers.padding to 32", "Set description of numbers.padding" });
        _sut.UndoIndex.ShouldBe(0);
        raised.ShouldBe(3);
    }

    [Fact]
    public void AddToken_Prompt_ShouldKeepOkDisabled_WhileTheNameIsTaken()
    {
        _sut.AddToken("color");

        GetUserStringDialogViewModel prompt = new GetUserStringDialogViewModel(_promptOptions) { Value = "primary" };
        prompt.AffirmativeCommand.CanExecute(null).ShouldBeFalse();
        prompt.Value = "accent";
        prompt.AffirmativeCommand.CanExecute(null).ShouldBeTrue();
    }

    [Fact]
    public void HistoryName_ShouldNameTheShownFile()
    {
        _sut.HistoryName.ShouldBe("Design · Design.tokens.json");
    }

    [Fact]
    public void RefreshIfStale_WithRecount_ShouldPickUpANewUsage_AndWithoutItSkipTheScan()
    {
        StateSave state = _project.Components[0].States[0];
        ((VariableListSave<string>)state.VariableLists.Single(list => list.Name == "VariableReferences")).Value.Add("X = {Design:colors.link}");

        _sut.RefreshIfStale();
        Row("colors.link").UsedBy.ShouldBe(0);

        _sut.RefreshIfStale(recountUsages: true);
        Row("colors.link").UsedBy.ShouldBe(1);
    }

    [Fact]
    public void DeleteToken_ThenUndo_ShouldRestoreTheToken_AndItsUsages()
    {
        _sut.DeleteToken(Row("numbers.padding"));

        _sut.PerformUndo();

        File.ReadAllText(_tokenPath).ShouldBe(Tokens);
        Row("numbers.padding").UsedBy.ShouldBe(2);
        DesignTokenResolution.GetTokenTable(_project, _project.DesignTokenFiles)
            .Single(token => token.Path == "numbers.padding").Value.ShouldBe("24");
    }

    [Theory]
    [InlineData(UndoOperation.Undo)]
    [InlineData(UndoOperation.Redo)]
    public void ElementUndoOrRedo_WhileShown_ShouldRecountUsedBy(UndoOperation operation)
    {
        _sut.IsShown = true;
        StateSave state = _project.Components[0].States[0];
        ((VariableListSave<string>)state.VariableLists.Single(list => list.Name == "VariableReferences")).Value.Add("X = {Design:colors.link}");

        _undoManager.Raise(manager => manager.UndosChanged += null, _undoManager.Object, new UndoOperationEventArgs { Operation = operation });

        Row("colors.link").UsedBy.ShouldBe(1);
    }
}
