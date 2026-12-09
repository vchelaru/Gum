using Gum.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices;
using Gum.Services;
using Gum.ToolStates;
using Gum.Undo;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests.VariableGrid;

/// <summary>The Variables tab's design token picker: which rows take which tokens, its menu, and the rows it writes (#8975).</summary>
public class DesignTokenPickerTests : BaseTestClass
{
    private readonly string _directory;
    private readonly GumProjectSave _project;
    private readonly ComponentSave _button;
    private readonly InstanceSave _label;
    private readonly Mock<ISetVariableLogic> _setVariableLogic = new();
    private readonly Mock<IFileCommands> _fileCommands = new();
    private readonly Mock<IFileSystemRevealService> _revealService = new();
    private readonly Mock<IUndoManager> _undoManager = new();
    private readonly DesignTokenPicker _sut;

    private const string BrandJson = """
        {
          "color": { "primary": { "$type": "color", "$value": "#3366ff", "$description": "Main brand color" } },
          "spacing": { "md": { "$type": "dimension", "$value": "16px" }, "lg": { "$type": "number", "$value": 24 } },
          "family": { "$type": "fontFamily", "$value": ["Inter", "Arial"] },
          "weight": { "$type": "fontWeight", "$value": 700 },
          "hidden": { "$type": "boolean", "$value": true },
          "type": { "body": { "$type": "typography", "$value": { "fontFamily": "Inter", "fontSize": "16px", "fontWeight": 400, "letterSpacing": "0px", "lineHeight": 1.2 } } }
        }
        """;

    public DesignTokenPickerTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "Gum8975p3_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_directory, "Tokens"));
        File.WriteAllText(Path.Combine(_directory, "Tokens", "Brand.tokens.json"), BrandJson);

        _project = new GumProjectSave { FullFileName = Path.Combine(_directory, "Project.gumx"), Version = GumProjectSave.NativeVersion };
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Tokens/Brand.tokens.json" });

        _button = new ComponentSave { Name = "Button" };
        _button.States.Add(new StateSave { Name = "Default", ParentContainer = _button });
        _label = new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = _button };
        _button.Instances.Add(_label);
        _project.Components.Add(_button);

        Mock<IProjectState> projectState = new();
        projectState.Setup(state => state.GumProjectSave).Returns(_project);
        _sut = new DesignTokenPicker(projectState.Object, _setVariableLogic.Object, _fileCommands.Object, _revealService.Object, _undoManager.Object,
            Mock.Of<IPluginManager>(), new Lazy<IVariableReferenceLogic>(Mock.Of<IVariableReferenceLogic>),
            Mock.Of<Gum.Services.Dialogs.IDialogService>(), Mock.Of<Gum.Logic.FileWatch.IFileWatchIgnoreList>(), Mock.Of<Gum.Managers.IOutputManager>());
    }

    public override void Dispose()
    {
        try { Directory.Delete(_directory, true); } catch { }
        base.Dispose();
    }

    private DesignTokenRow Row(string leftSide, params string[] types) =>
        new DesignTokenRow(leftSide, types, _button, _label, _button.DefaultState);

    private List<string> Lines() =>
        ((VariableListSave<string>)_button.DefaultState.VariableLists.Single(list => list.Name == "Label.VariableReferences")).Value;

    private DesignTokenInfo Token(string path) => DesignTokenResolution.GetTokens(_project).Single(token => token.Path == path);

    [Fact]
    public void BuildMenu_ShouldListOnlyCompatibleTokens_ForANumberRow()
    {
        IReadOnlyList<DesignTokenMenuItem> menu = _sut.BuildMenu(Row("X", "number", "dimension"));

        List<string> tokens = menu.Where(item => item.Execute != null && item.Header != "No token" && !item.Header.StartsWith("Open")
                && item.Header != DesignTokenPicker.SaveAsTokenHeader)
            .Select(item => item.Header).ToList();
        tokens.ShouldBe(new[] { "md", "lg" }, ignoreOrder: true);
    }

    [Fact]
    public void BuildMenu_ShouldListTokensFlat_AndShowValueAndDescription()
    {
        IReadOnlyList<DesignTokenMenuItem> menu = _sut.BuildMenu(Row("Color", "color"));

        DesignTokenMenuItem primary = menu.Single(item => item.Header == "primary");
        primary.Value.ShouldBe("#3366FF");
        primary.Description.ShouldBe("Main brand color");
    }

    [Fact]
    public void BuildMenu_ShouldBeOneFlatList_BoundTokenChecked_ThenOpenInEditor()
    {
        _button.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Label.VariableReferences",
            Type = "string",
            Value = new List<string> { "X = {Brand:spacing.md}" },
        });

        IReadOnlyList<DesignTokenMenuItem> menu = _sut.BuildMenu(Row("X", "number", "dimension"));

        // One source (Brand, spacing): no section header, no "No token", no "Used in this element", no submenu.
        menu.Select(item => item.Header).ShouldBe(new[] { "md", "lg", "", "Open Brand.tokens.json in Editor" });
        menu[0].IsChecked.ShouldBeTrue();
        menu[1].IsChecked.ShouldBeFalse();
        menu[3].Execute!();
        _revealService.Verify(service => service.OpenFile(Path.Combine(_directory, "Tokens", "Brand.tokens.json")));
    }

    [Fact]
    public void BuildMenu_OnABoundRow_ShouldOfferShowInTokensTab_BeforeOpenInEditor_OnlyWhileTheTokenExists()
    {
        Mock<Gum.Plugins.InternalPlugins.DesignTokens.IDesignTokensTab> tokensTab = new();
        Mock<IProjectState> projectState = new();
        projectState.Setup(state => state.GumProjectSave).Returns(_project);
        DesignTokenPicker sut = new DesignTokenPicker(projectState.Object, _setVariableLogic.Object, _fileCommands.Object, _revealService.Object,
            _undoManager.Object, Mock.Of<IPluginManager>(), new Lazy<IVariableReferenceLogic>(Mock.Of<IVariableReferenceLogic>),
            Mock.Of<Gum.Services.Dialogs.IDialogService>(), Mock.Of<Gum.Logic.FileWatch.IFileWatchIgnoreList>(), Mock.Of<Gum.Managers.IOutputManager>(),
            tokensTab.Object);
        VariableListSave<string> references = new VariableListSave<string>
        {
            Name = "Label.VariableReferences",
            Type = "string",
            Value = new List<string> { "X = {Brand:spacing.md}" },
        };
        _button.DefaultState!.VariableLists.Add(references);

        IReadOnlyList<DesignTokenMenuItem> menu = sut.BuildMenu(Row("X", "number", "dimension"));

        menu.Select(item => item.Header).ShouldBe(new[] { "md", "lg", "", "Show in Tokens tab", "Open Brand.tokens.json in Editor" });
        menu[3].Execute!();
        tokensTab.Verify(tab => tab.ShowToken(It.Is<DesignTokenInfo>(token => token.Alias == "Brand" && token.Path == "spacing.md")), Times.Once);

        // A binding to a token its file no longer has: nothing to show.
        references.Value[0] = "X = {Brand:spacing.gone}";
        sut.BuildMenu(Row("X", "number", "dimension")).Select(item => item.Header).ShouldNotContain("Show in Tokens tab");

        // An unbound row: nothing to show either.
        references.Value.Clear();
        sut.BuildMenu(Row("X", "number", "dimension")).Select(item => item.Header).ShouldNotContain("Show in Tokens tab");
    }

    [Fact]
    public void BuildMenu_ShouldHeadEachSet_WhenTokensComeFromSeveralFilesOrGroups()
    {
        File.WriteAllText(Path.Combine(_directory, "Tokens", "Theme.tokens.json"),
            """{ "space": { "sm": { "$type": "dimension", "$value": "4px" } } }""");
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Theme", Path = "Tokens/Theme.tokens.json" });

        IReadOnlyList<DesignTokenMenuItem> menu = _sut.BuildMenu(Row("X", "number", "dimension"));

        menu.TakeWhile(item => !item.IsSeparator).Select(item => item.Header)
            .ShouldBe(new[] { "Brand · spacing", "md", "lg", "Theme · space", "sm" });
        DesignTokenMenuItem header = menu.First(item => item.Header == "Brand · spacing");
        header.Execute.ShouldBeNull();
        header.IsChecked.ShouldBeFalse();
    }

    [Fact]
    public void GetBoundToken_ShouldReturnTheBindingsToken_OrNull()
    {
        DesignTokenRow row = Row("Color", "color");
        _sut.GetBoundToken(row).ShouldBeNull();

        _button.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Label.VariableReferences",
            Type = "string",
            Value = new List<string> { "Color = {Brand:color.primary}" },
        });

        DesignTokenInfo token = _sut.GetBoundToken(row)!;
        token.Path.ShouldBe("color.primary");
        token.Value.ShouldBe("#3366FF");
    }

    [Fact]
    public void GetRow_TypesShouldIncludeFontWeight_OnlyForIsBold()
    {
        _sut.HasTokensFor(Row("IsBold", "boolean", "fontWeight")).ShouldBeTrue();
        _sut.BuildMenu(Row("Visible", "boolean"))
            .ShouldNotContain(item => item.Header == "weight");
    }

    [Fact]
    public void HasTokensFor_ShouldBeFalse_WhenNoTokenHasTheRowType()
    {
        File.WriteAllText(Path.Combine(_directory, "Tokens", "Brand.tokens.json"), """{ "c": { "$type": "color", "$value": "#ffffff" } }""");

        _sut.HasTokensFor(Row("X", "number", "dimension")).ShouldBeFalse();
    }

    [Fact]
    public void Pick_ShouldWriteOneLine_AndCommitItOnce()
    {
        _sut.Pick(Row("X", "number", "dimension"), Token("spacing.md"));

        Lines().ShouldBe(new[] { "X = {Brand:spacing.md}" });
        _setVariableLogic.Verify(logic => logic.PropertyValueChanged("VariableReferences", It.IsAny<object?>(), _label, _button.DefaultState,
            true, true, true, true), Times.Once);
    }

    [Fact]
    public void Pick_ShouldReplaceTheLineAssigningTheRow_InPlace()
    {
        _button.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Label.VariableReferences",
            Type = "string",
            Value = new List<string> { "Y = 3", "X = Other.X", "Width = 4" },
        });

        _sut.Pick(Row("X", "number", "dimension"), Token("spacing.lg"));

        Lines().ShouldBe(new[] { "Y = 3", "X = {Brand:spacing.lg}", "Width = 4" });
        _sut.GetBinding(Row("X", "number", "dimension")).ShouldBe("{Brand:spacing.lg}");
    }

    [Fact]
    public void Pick_TypographyToken_ShouldWriteTypographyAndReplaceAFontToken()
    {
        _button.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Label.VariableReferences",
            Type = "string",
            Value = new List<string> { "Font = {Brand:family}" },
        });
        DesignTokenRow font = Row("Font", "string", "fontFamily", "typography");

        _sut.Pick(font, Token("type.body"));

        Lines().ShouldBe(new[] { "Typography = {Brand:type.body}" });
        _sut.GetBinding(font).ShouldBe("{Brand:type.body}");
    }

    [Fact]
    public void Remove_ShouldDeleteOnlyTheBindingLine()
    {
        _button.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Label.VariableReferences",
            Type = "string",
            Value = new List<string> { "Y = 3", "X = {Brand:spacing.md}" },
        });

        _sut.Remove(Row("X", "number", "dimension"));

        Lines().ShouldBe(new[] { "Y = 3" });
        _setVariableLogic.Verify(logic => logic.PropertyValueChanged("VariableReferences", It.IsAny<object?>(), _label, _button.DefaultState,
            true, true, true, true), Times.Once);
        // One undo step, under a lock like a pick.
        _undoManager.Verify(undo => undo.RequestLock(), Times.Once);
    }

    [Fact]
    public void Pick_FromAnUnlistedFile_ShouldAddItToTheProjectUnderItsFileName()
    {
        _project.DesignTokenFiles.Clear();
        File.WriteAllText(Path.Combine(_directory, "Tokens", "Brand.tokens.json"), BrandJson);
        DesignTokenRow row = Row("X", "number", "dimension");

        DesignTokenMenuItem md = _sut.BuildMenu(row).Single(item => item.Header == "md");
        md.Execute!();

        _project.DesignTokenFiles.Single().Alias.ShouldBe("Brand");
        _project.DesignTokenFiles.Single().Path.ShouldBe("Tokens/Brand.tokens.json");
        _fileCommands.Verify(commands => commands.TryAutoSaveProject(false));
        Lines().ShouldBe(new[] { "X = {Brand:spacing.md}" });
        _undoManager.Verify(undo => undo.RequestLock(), Times.Once);
        _undoManager.Verify(undo => undo.RecordProjectChange(It.IsAny<Action>(), It.IsAny<Action>()), Times.Once);
    }
    [Fact]
    public void BuildMenu_ShouldGiveEveryColorTokenASwatch()
    {
        IReadOnlyList<DesignTokenMenuItem> menu = _sut.BuildMenu(Row("Color", "color"));

        menu.Single(item => item.Header == "primary").SwatchColor.ShouldBe("#3366FF");
    }

    [Fact]
    public void BuildMenu_ShouldGiveNoSwatch_ToANumberToken()
    {
        _sut.BuildMenu(Row("X", "number", "dimension")).ShouldAllBe(item => item.SwatchColor == null);
    }
}
