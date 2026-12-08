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
            Mock.Of<IPluginManager>(), new Lazy<IVariableReferenceLogic>(Mock.Of<IVariableReferenceLogic>));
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

    private static IEnumerable<DesignTokenMenuItem> Flatten(IEnumerable<DesignTokenMenuItem> items) =>
        items.SelectMany(item => new[] { item }.Concat(Flatten(item.Children)));

    private DesignTokenInfo Token(string path) => DesignTokenResolution.GetTokens(_project).Single(token => token.Path == path);

    [Fact]
    public void BuildMenu_ShouldListOnlyCompatibleTokens_ForANumberRow()
    {
        IReadOnlyList<DesignTokenMenuItem> menu = _sut.BuildMenu(Row("X", "number", "dimension"));

        List<string> tokens = Flatten(menu).Where(item => item.Execute != null && item.Header != "No token" && !item.Header.StartsWith("Open"))
            .Select(item => item.Header).ToList();
        tokens.ShouldBe(new[] { "md", "lg" }, ignoreOrder: true);
    }

    [Fact]
    public void BuildMenu_ShouldGroupByPath_AndShowValueAndDescription()
    {
        IReadOnlyList<DesignTokenMenuItem> menu = _sut.BuildMenu(Row("Color", "color"));

        DesignTokenMenuItem group = menu.Single(item => item.Header == "color");
        DesignTokenMenuItem primary = group.Children.Single();
        primary.Header.ShouldBe("primary");
        primary.Value.ShouldBe("#3366FF");
        primary.Description.ShouldBe("Main brand color");
    }

    [Fact]
    public void BuildMenu_ShouldOfferNoTokenAndOpenInEditor()
    {
        IReadOnlyList<DesignTokenMenuItem> menu = _sut.BuildMenu(Row("X", "number", "dimension"));

        menu[0].Header.ShouldBe("No token");
        menu[0].IsChecked.ShouldBeTrue();
        DesignTokenMenuItem open = menu.Single(item => item.Header == "Open Brand.tokens.json in Editor");
        open.Execute!();
        _revealService.Verify(service => service.OpenFile(Path.Combine(_directory, "Tokens", "Brand.tokens.json")));
    }

    [Fact]
    public void BuildMenu_ShouldListTokensUsedInTheElement()
    {
        _button.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string",
            Value = new List<string> { "Width = {Brand:spacing.lg}" },
        });

        IReadOnlyList<DesignTokenMenuItem> menu = _sut.BuildMenu(Row("X", "number", "dimension"));

        int heading = menu.ToList().FindIndex(item => item.Header == "Used in this element");
        heading.ShouldBeGreaterThan(0);
        menu[heading + 1].Header.ShouldBe("lg");
        menu[heading + 1].Group.ShouldBe("spacing");
        menu[heading + 1].Value.ShouldBe("24");
    }

    [Fact]
    public void GetRow_TypesShouldIncludeFontWeight_OnlyForIsBold()
    {
        _sut.HasTokensFor(Row("IsBold", "boolean", "fontWeight")).ShouldBeTrue();
        _sut.BuildMenu(Row("Visible", "boolean")).SelectMany(item => Flatten(new[] { item }))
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

        DesignTokenMenuItem noToken = _sut.BuildMenu(Row("X", "number", "dimension"))[0];
        noToken.IsChecked.ShouldBeFalse();
        noToken.Execute!();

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

        DesignTokenMenuItem md = Flatten(_sut.BuildMenu(row)).Single(item => item.Header == "md");
        md.Execute!();

        _project.DesignTokenFiles.Single().Alias.ShouldBe("Brand");
        _project.DesignTokenFiles.Single().Path.ShouldBe("Tokens/Brand.tokens.json");
        _fileCommands.Verify(commands => commands.TryAutoSaveProject(false));
        Lines().ShouldBe(new[] { "X = {Brand:spacing.md}" });
        _undoManager.Verify(undo => undo.RequestLock(), Times.Once);
        _undoManager.Verify(undo => undo.RecordProjectChange(It.IsAny<Action>(), It.IsAny<Action>()), Times.Once);
    }
    [Fact]
    public void BuildMenu_ShouldGiveEveryColorTokenASwatch_InTheTreeAndTheUsedList()
    {
        _button.DefaultState.VariableLists.Add(new VariableListSave<string>
        {
            Name = "VariableReferences",
            Type = "string",
            Value = new List<string> { "Color = {Brand:color.primary}" },
        });

        IReadOnlyList<DesignTokenMenuItem> menu = _sut.BuildMenu(Row("Color", "color"));

        int heading = menu.ToList().FindIndex(item => item.Header == "Used in this element");
        DesignTokenMenuItem used = menu[heading + 1];
        used.Header.ShouldBe("primary");
        used.Group.ShouldBe("color");
        used.SwatchColor.ShouldBe("#3366FF");
        menu.Single(item => item.Header == "color").Children.Single().SwatchColor.ShouldBe("#3366FF");
    }

    [Fact]
    public void BuildMenu_ShouldGiveNoSwatch_ToANumberToken()
    {
        Flatten(_sut.BuildMenu(Row("X", "number", "dimension"))).ShouldAllBe(item => item.SwatchColor == null);
    }
}
