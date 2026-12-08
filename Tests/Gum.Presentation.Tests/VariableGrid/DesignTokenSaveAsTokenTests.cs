using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Logic.FileWatch;
using Gum.Managers;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.ToolStates;
using Gum.Undo;
using Moq;
using Shouldly;
using ToolsUtilities;

namespace Gum.Presentation.Tests.VariableGrid;

/// <summary>Save as Token on a color row: the token file write, the prompt's refusals, the binding and its undo (#9016).</summary>
public class DesignTokenSaveAsTokenTests : BaseTestClass
{
    private readonly string _directory;
    private readonly GumProjectSave _project;
    private readonly ComponentSave _button;
    private readonly InstanceSave _label;
    private readonly Mock<ISetVariableLogic> _setVariableLogic = new();
    private readonly Mock<IFileCommands> _fileCommands = new();
    private readonly Mock<IUndoManager> _undoManager = new();
    private readonly Mock<IDialogService> _dialogService = new();
    private readonly Mock<IFileWatchIgnoreList> _ignoreList = new();
    private readonly Mock<IOutputManager> _outputManager = new();
    private readonly List<(Action Undo, Action Redo)> _projectChanges = new();
    private readonly DesignTokenPicker _sut;
    private GetUserStringOptions? _promptOptions;
    private string? _promptAnswer = "color.accent";

    private const string BrandJson = """
        {
          "color": { "primary": { "$type": "color", "$value": "#3366ff" } }
        }
        """;

    public DesignTokenSaveAsTokenTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "Gum9016_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);

        _project = new GumProjectSave { FullFileName = Path.Combine(_directory, "Project.gumx"), Version = GumProjectSave.NativeVersion };

        _button = new ComponentSave { Name = "Button" };
        _button.States.Add(new StateSave { Name = "Default", ParentContainer = _button });
        _label = new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = _button };
        _button.Instances.Add(_label);
        _project.Components.Add(_button);
        SetChannels("", 34, 85, 255, 128);

        _dialogService.Setup(dialog => dialog.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>()))
            .Callback<string, string?, GetUserStringOptions?>((_, _, options) => _promptOptions = options)
            .Returns(() => _promptAnswer);
        _undoManager.Setup(undo => undo.RecordProjectChange(It.IsAny<Action>(), It.IsAny<Action>()))
            .Callback<Action, Action>((undo, redo) => _projectChanges.Add((undo, redo)));

        Mock<IProjectState> projectState = new();
        projectState.Setup(state => state.GumProjectSave).Returns(_project);
        _sut = new DesignTokenPicker(projectState.Object, _setVariableLogic.Object, _fileCommands.Object, Mock.Of<IFileSystemRevealService>(),
            _undoManager.Object, Mock.Of<IPluginManager>(), new Lazy<IVariableReferenceLogic>(Mock.Of<IVariableReferenceLogic>),
            _dialogService.Object, _ignoreList.Object, _outputManager.Object);
    }

    public override void Dispose()
    {
        try { Directory.Delete(_directory, true); } catch { }
        base.Dispose();
    }

    private string TokensPath => Path.Combine(_directory, "Tokens.tokens.json");
    private string BrandPath => Path.Combine(_directory, "Brand.tokens.json");

    private void SetChannels(string prefix, int red, int green, int blue, int alpha)
    {
        foreach ((string channel, int value) in new[] { ("Red", red), ("Green", green), ("Blue", blue), ("Alpha", alpha) })
        {
            _button.DefaultState.SetValue($"Label.{prefix}{channel}", value, "int");
        }
    }

    private void ListBrand()
    {
        File.WriteAllText(BrandPath, BrandJson);
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
    }

    private DesignTokenRow ColorRow(string leftSide = "Color") =>
        new DesignTokenRow(leftSide, new[] { "color" }, _button, _label, _button.DefaultState);

    private List<string> Lines() =>
        ((VariableListSave<string>)_button.DefaultState.VariableLists.Single(list => list.Name == "Label.VariableReferences")).Value;

    private DesignTokenInfo SavedToken(string path)
    {
        DesignTokenResolution.Invalidate();
        return DesignTokenResolution.GetTokens(_project).Single(token => token.Path == path);
    }

    [Fact]
    public void SaveAsToken_WithNoTokenFile_ShouldCreateTokensFile_ListIt_AndBindTheRow()
    {
        _sut.SaveAsToken(ColorRow());

        File.Exists(TokensPath).ShouldBeTrue();
        DesignTokenFileReference listed = _project.DesignTokenFiles.Single();
        listed.Alias.ShouldBe("Tokens");
        listed.Path.ShouldBe("Tokens.tokens.json");
        DesignTokenInfo token = SavedToken("color.accent");
        token.Type.ShouldBe("color");
        token.Value.ShouldBe("#2255FF80");
        Lines().ShouldBe(new[] { "Color = {Tokens:color.accent}" });
        _undoManager.Verify(undo => undo.RequestLock(), Times.Once);
    }

    [Fact]
    public void SaveAsToken_ShouldAddToTheFirstListedFile_KeepingItsTokens()
    {
        ListBrand();

        _sut.SaveAsToken(ColorRow());

        File.Exists(TokensPath).ShouldBeFalse();
        _project.DesignTokenFiles.Count.ShouldBe(1);
        SavedToken("color.primary").Value.ShouldBe("#3366FF");
        SavedToken("color.accent").Value.ShouldBe("#2255FF80");
        Lines().ShouldBe(new[] { "Color = {Brand:color.accent}" });
    }

    [Fact]
    public void SaveAsToken_ShouldReadTheChannelsOfAPrefixedColorRow()
    {
        SetChannels("Fill", 1, 2, 3, 255);

        _sut.SaveAsToken(ColorRow("FillColor"));

        SavedToken("color.accent").Value.ShouldBe("#010203");
        Lines().ShouldBe(new[] { "FillColor = {Tokens:color.accent}" });
    }

    [Fact]
    public void SaveAsToken_PromptShouldRefuseANameTheFileHas_AndOfferColorPrefix()
    {
        ListBrand();
        _promptAnswer = null;

        _sut.SaveAsToken(ColorRow());

        _promptOptions.ShouldNotBeNull();
        _promptOptions.InitialValue.ShouldBe("color.");
        _promptOptions.Validator!("color.primary").ShouldNotBeNullOrEmpty();
        _promptOptions.Validator!("color.accent").ShouldBeNull();
        _promptOptions.Validator!("").ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void SaveAsToken_Cancelled_ShouldWriteNothing()
    {
        ListBrand();
        _promptAnswer = null;

        _sut.SaveAsToken(ColorRow());

        File.ReadAllText(BrandPath).ShouldBe(BrandJson);
        _button.DefaultState.VariableLists.ShouldBeEmpty();
        _undoManager.Verify(undo => undo.RequestLock(), Times.Never);
    }

    [Fact]
    public void SaveAsToken_ShouldTellTheFileWatcherAboutItsWrite()
    {
        ListBrand();

        _sut.SaveAsToken(ColorRow());

        _ignoreList.Verify(list => list.IgnoreNextChangeUntil(new FilePath(BrandPath), null));
        _ignoreList.Verify(list => list.RecordWrittenContent(new FilePath(BrandPath), It.Is<byte[]>(bytes => bytes.SequenceEqual(File.ReadAllBytes(BrandPath)))));
    }

    [Fact]
    public void SaveAsToken_UndoAndRedo_ShouldRestoreAndRewriteTheFile()
    {
        ListBrand();
        byte[] before = File.ReadAllBytes(BrandPath);
        _sut.SaveAsToken(ColorRow());
        byte[] after = File.ReadAllBytes(BrandPath);

        (Action undo, Action redo) = _projectChanges.Single();
        undo();
        File.ReadAllBytes(BrandPath).ShouldBe(before);
        redo();
        File.ReadAllBytes(BrandPath).ShouldBe(after);
    }

    [Fact]
    public void SaveAsToken_UndoOfACreatedFile_ShouldDeleteIt()
    {
        _sut.SaveAsToken(ColorRow());

        // The file write, then the .gumx entry.
        _projectChanges.Count.ShouldBe(2);
        _projectChanges[0].Undo();
        File.Exists(TokensPath).ShouldBeFalse();
        _projectChanges[0].Redo();
        File.Exists(TokensPath).ShouldBeTrue();
    }

    [Fact]
    public void SaveAsToken_Undo_ShouldSkipAFileChangedOutsideGum()
    {
        ListBrand();
        _sut.SaveAsToken(ColorRow());
        const string outside = """{ "edited": { "$type": "number", "$value": 1 } }""";
        File.WriteAllText(BrandPath, outside);

        _projectChanges.Single().Undo();

        File.ReadAllText(BrandPath).ShouldBe(outside);
        _outputManager.Verify(output => output.AddOutput(It.Is<string>(line => line.Contains("Brand.tokens.json"))));
    }

    [Fact]
    public void BuildMenu_ShouldOfferSaveAsToken_OnAColorRow_BeforeTheOpenItems()
    {
        ListBrand();

        IReadOnlyList<DesignTokenMenuItem> menu = _sut.BuildMenu(ColorRow());

        menu.Select(item => item.Header).ShouldBe(new[] { "primary", "", DesignTokenPicker.SaveAsTokenHeader, "Open Brand.tokens.json in Editor" });
    }

    // The right-click menu adds the item only when CanSaveAsToken is true (CompositeMemberLogicApplyTests), so this hides it there too.
    [Fact]
    public void SaveAsToken_ShouldNotBeOffered_OnAColorRowAlreadyBoundToAToken()
    {
        ListBrand();
        _button.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Label.VariableReferences",
            Type = "string",
            Value = new List<string> { "Color = {Brand:color.primary}" },
        });

        _sut.CanSaveAsToken(ColorRow()).ShouldBeFalse();
        _sut.BuildMenu(ColorRow()).ShouldNotContain(item => item.Header == DesignTokenPicker.SaveAsTokenHeader);
    }

    [Fact]
    public void BuildMenu_ShouldNotOfferSaveAsToken_OnANumberRow()
    {
        File.WriteAllText(BrandPath, """{ "space": { "md": { "$type": "number", "$value": 4 } } }""");
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });

        IReadOnlyList<DesignTokenMenuItem> menu = _sut.BuildMenu(new DesignTokenRow("X", new[] { "number" }, _button, _label, _button.DefaultState));

        menu.ShouldNotContain(item => item.Header == DesignTokenPicker.SaveAsTokenHeader);
    }
}
