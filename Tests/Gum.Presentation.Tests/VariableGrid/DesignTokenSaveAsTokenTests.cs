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
    private string? _promptAnswer = "accent";

    private const string BrandJson = """
        {
          "colors": { "$type": "color", "primary": { "$value": "#3366ff" } }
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
            _dialogService.Object,
            new Gum.Plugins.InternalPlugins.DesignTokens.DesignTokenWriter(projectState.Object, _fileCommands.Object, Mock.Of<IGuiCommands>(), Mock.Of<Gum.Wireframe.IWireframeObjectManager>(), _undoManager.Object, _ignoreList.Object, _outputManager.Object),
            Mock.Of<Gum.Plugins.InternalPlugins.DesignTokens.IDesignTokensTab>());
    }

    public override void Dispose()
    {
        try { Directory.Delete(_directory, true); } catch { }
        base.Dispose();
    }

    private string DesignPath => Path.Combine(_directory, "Design.tokens.json");
    private string BrandPath => Path.Combine(_directory, "Brand.tokens.json");

    private void SetChannels(string prefix, int red, int green, int blue, int alpha)
    {
        foreach ((string channel, int value) in new[] { ("Red", red), ("Green", green), ("Blue", blue), ("Alpha", alpha) })
        {
            _button.DefaultState!.SetValue($"Label.{prefix}{channel}", value, "int");
        }
    }

    private void ListBrand()
    {
        File.WriteAllText(BrandPath, BrandJson);
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
    }

    private DesignTokenRow ColorRow(string leftSide = "Color") =>
        new DesignTokenRow(leftSide, new[] { "color" }, _button, _label, _button.DefaultState!);

    private List<string> Lines() =>
        ((VariableListSave<string>)_button.DefaultState!.VariableLists.Single(list => list.Name == "Label.VariableReferences")).Value;

    private DesignTokenInfo SavedToken(string path)
    {
        DesignTokenResolution.Invalidate();
        return DesignTokenResolution.GetTokens(_project).Single(token => token.Path == path);
    }

    [Fact]
    public void SaveAsToken_WithNoTokenFile_ShouldCreateTokensFile_ListIt_AndBindTheRow()
    {
        _sut.SaveAsToken(ColorRow());

        File.Exists(DesignPath).ShouldBeTrue();
        DesignTokenFileReference listed = _project.DesignTokenFiles.Single();
        listed.Alias.ShouldBe("Design");
        listed.Path.ShouldBe("Design.tokens.json");
        DesignTokenInfo token = SavedToken("colors.accent");
        token.Type.ShouldBe("color");
        token.Value.ShouldBe("#2255FF80");
        Lines().ShouldBe(new[] { "Color = {Design:colors.accent}" });
        _undoManager.Verify(undo => undo.RequestLock(), Times.Once);
    }

    [Theory]
    [InlineData(34, 85, 255, 128, "#2255ff80", "#2255FF80")]
    [InlineData(1, 2, 3, 255, "#010203", "#010203")]
    public void SaveAsToken_Color_ShouldWriteAHexString_ThatResolvesToTheRowsColor(int red, int green, int blue, int alpha,
        string writtenHex, string resolvedValue)
    {
        SetChannels("", red, green, blue, alpha);

        _sut.SaveAsToken(ColorRow());

        string text = File.ReadAllText(DesignPath);
        text.ShouldContain($"\"$value\": \"{writtenHex}\"");
        text.ShouldNotContain("colorSpace");
        text.ShouldNotContain("components");
        SavedToken("colors.accent").Value.ShouldBe(resolvedValue);
    }

    public static TheoryData<string, object, string?, object?, string[], string, string> TypedRows => new()
    {
        // Left side, value, units variable, units value, the types the row takes (DesignTokenRow.TypesFor), saved type, shown value.
        // Every numeric row saves a plain number, whatever its unit.
        { "X", 12f, "XUnits", Gum.Managers.PositionUnitType.PixelsFromLeft, new[] { "number", "dimension" }, "number", "12" },
        { "Width", 30f, "WidthUnits", DimensionUnitType.RelativeToParent, new[] { "number", "dimension" }, "number", "30" },
        { "Width", 50f, "WidthUnits", DimensionUnitType.PercentageOfParent, new[] { "number", "dimension" }, "number", "50" },
        { "Height", 2f, "HeightUnits", DimensionUnitType.Ratio, new[] { "number", "dimension" }, "number", "2" },
        { "FontSize", 20, null, null, new[] { "number", "dimension" }, "number", "20" },
        { "Font", "Arial", null, null, new[] { "string", "fontFamily", "typography" }, "string", "\"Arial\"" },
        { "Text", "Hello", null, null, new[] { "string", "fontFamily" }, "string", "\"Hello\"" },
        { "IsBold", true, null, null, new[] { "boolean", "fontWeight" }, "boolean", "true" },
        { "Visible", false, null, null, new[] { "boolean" }, "boolean", "false" },
    };

    private static readonly Dictionary<string, string> GroupNames = new()
    {
        ["color"] = "colors", ["number"] = "numbers", ["string"] = "strings", ["boolean"] = "booleans",
    };

    // An existing group whose $type is missing or another type keeps it; the token says its type itself, for every type.
    [Fact]
    public void SaveAsToken_IntoAnExistingGroupOfAnotherType_GivesTheTokenItsOwnType()
    {
        File.WriteAllText(BrandPath, """{ "numbers": { "$type": "dimension", "gap": { "$value": "4px" } } }""");
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        _button.DefaultState!.SetValue("Label.FontSize", 20, "int");
        _promptAnswer = "size";

        _sut.SaveAsToken(new DesignTokenRow("FontSize", new[] { "number", "dimension" }, _button, _label, _button.DefaultState!));

        using System.Text.Json.JsonDocument json = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(BrandPath));
        System.Text.Json.JsonElement numbers = json.RootElement.GetProperty("numbers");
        numbers.GetProperty("$type").GetString().ShouldBe("dimension");
        numbers.GetProperty("size").GetProperty("$type").GetString().ShouldBe("number");
        SavedToken("numbers.size").Value.ShouldBe("20");
        Lines().ShouldBe(new[] { "FontSize = {Brand:numbers.size}" });
    }

    [Theory]
    [MemberData(nameof(TypedRows))]
    public void SaveAsToken_ShouldSaveEachRowTypeAsItsTokenType_AndBindTheRow(string leftSide, object value, string? unitsVariable,
        object? units, string[] types, string savedType, string shownValue)
    {
        _button.DefaultState!.SetValue("Label." + leftSide, value, value is string ? "string" : value is bool ? "bool" : value is int ? "int" : "float");
        if (unitsVariable != null)
        {
            _button.DefaultState!.SetValue("Label." + unitsVariable, units, units!.GetType().Name);
        }
        _promptAnswer = "saved";
        DesignTokenRow row = new DesignTokenRow(leftSide, types, _button, _label, _button.DefaultState!);
        string group = GroupNames[savedType];

        _sut.CanSaveAsToken(row).ShouldBeTrue();
        _sut.SaveAsToken(row);

        // The prompt asks for the name inside the type's top-level group, which carries the $type.
        _promptOptions!.InitialValue.ShouldBe("");
        using (System.Text.Json.JsonDocument json = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(DesignPath)))
        {
            System.Text.Json.JsonElement groupElement = json.RootElement.GetProperty(group);
            groupElement.GetProperty("$type").GetString().ShouldBe(savedType);
            groupElement.GetProperty("saved").TryGetProperty("$type", out _).ShouldBeFalse();
        }
        DesignTokenInfo token = SavedToken(group + ".saved");
        token.Type.ShouldBe(savedType);
        token.Value.ShouldBe(shownValue);
        Lines().ShouldBe(new[] { $"{leftSide} = {{Design:{group}.saved}}" });
        _sut.CanSaveAsToken(row).ShouldBeFalse("the row is bound now");
    }

    [Fact]
    public void SaveAsToken_ShouldAddToTheFirstListedFile_KeepingItsTokens()
    {
        ListBrand();

        _sut.SaveAsToken(ColorRow());

        File.Exists(DesignPath).ShouldBeFalse();
        _project.DesignTokenFiles.Count.ShouldBe(1);
        SavedToken("colors.primary").Value.ShouldBe("#3366FF");
        SavedToken("colors.accent").Value.ShouldBe("#2255FF80");
        Lines().ShouldBe(new[] { "Color = {Brand:colors.accent}" });
    }

    // A color goes in a top-level "colors" group typed "color", so the token carries no $type. A colors group the file
    // already has keeps its own $type; when that is missing or another type, the token gets "$type": "color" itself.
    public static TheoryData<string?, string?, bool> ColorsGroups => new()
    {
        // File content (null: no file), the colors group's $type afterwards, whether the saved token has its own $type.
        { null, "color", false },
        { """{ "colors": { "$type": "color", "primary": { "$value": "#3366ff" } } }""", "color", false },
        { """{ "colors": { "primary": { "$type": "color", "$value": "#3366ff" } } }""", null, true },
        { """{ "colors": { "$type": "dimension", "gap": { "$value": "4px" } } }""", "dimension", true },
    };

    [Theory]
    [MemberData(nameof(ColorsGroups))]
    public void SaveAsToken_Color_ShouldGoInTheColorsGroup(string? fileContent, string? groupType, bool tokenHasType)
    {
        if (fileContent != null)
        {
            File.WriteAllText(BrandPath, fileContent);
            _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });
        }
        string alias = fileContent == null ? "Design" : "Brand";

        _sut.SaveAsToken(ColorRow());

        using System.Text.Json.JsonDocument json = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(fileContent == null ? DesignPath : BrandPath));
        System.Text.Json.JsonElement colors = json.RootElement.GetProperty("colors");
        (colors.TryGetProperty("$type", out System.Text.Json.JsonElement type) ? type.GetString() : null).ShouldBe(groupType);
        colors.GetProperty("accent").TryGetProperty("$type", out _).ShouldBe(tokenHasType);
        DesignTokenInfo token = SavedToken("colors.accent");
        token.Type.ShouldBe("color");
        token.Value.ShouldBe("#2255FF80");
        Lines().ShouldBe(new[] { $"Color = {{{alias}:colors.accent}}" });
    }

    [Fact]
    public void SaveAsToken_ShouldReadTheChannelsOfAPrefixedColorRow()
    {
        SetChannels("Fill", 1, 2, 3, 255);

        _sut.SaveAsToken(ColorRow("FillColor"));

        SavedToken("colors.accent").Value.ShouldBe("#010203");
        Lines().ShouldBe(new[] { "FillColor = {Design:colors.accent}" });
    }

    [Fact]
    public void SaveAsToken_PromptShouldRefuseANameTheFileHas_AndOfferColorPrefix()
    {
        ListBrand();
        _promptAnswer = null;

        _sut.SaveAsToken(ColorRow());

        _promptOptions.ShouldNotBeNull();
        _promptOptions.InitialValue.ShouldBe("");
        _promptOptions.Validator!("primary").ShouldNotBeNullOrEmpty();
        _promptOptions.Validator!("accent").ShouldBeNull();
        _promptOptions.Validator!("").ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public void SaveAsToken_Cancelled_ShouldWriteNothing()
    {
        ListBrand();
        _promptAnswer = null;

        _sut.SaveAsToken(ColorRow());

        File.ReadAllText(BrandPath).ShouldBe(BrandJson);
        _button.DefaultState!.VariableLists.ShouldBeEmpty();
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
        File.Exists(DesignPath).ShouldBeFalse();
        _projectChanges[0].Redo();
        File.Exists(DesignPath).ShouldBeTrue();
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

        menu.Select(item => item.Header).ShouldBe(new[] { "primary", "", DesignTokenPicker.SaveAsTokenHeader, "Open \"Brand.tokens.json\" in Editor" });
    }

    // The right-click menu adds the item only when CanSaveAsToken is true (CompositeMemberLogicApplyTests), so this hides it there too.
    [Fact]
    public void SaveAsToken_ShouldNotBeOffered_OnAColorRowAlreadyBoundToAToken()
    {
        ListBrand();
        _button.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Label.VariableReferences",
            Type = "string",
            Value = new List<string> { "Color = {Brand:colors.primary}" },
        });

        _sut.CanSaveAsToken(ColorRow()).ShouldBeFalse();
        _sut.BuildMenu(ColorRow()).ShouldNotContain(item => item.Header == DesignTokenPicker.SaveAsTokenHeader);
    }

    [Fact]
    public void BuildMenu_ShouldOfferSaveAsToken_OnAnUnboundNumberRow()
    {
        File.WriteAllText(BrandPath, """{ "space": { "md": { "$type": "number", "$value": 4 } } }""");
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Brand.tokens.json" });

        IReadOnlyList<DesignTokenMenuItem> menu = _sut.BuildMenu(new DesignTokenRow("X", new[] { "number", "dimension" }, _button, _label, _button.DefaultState!));

        menu.Select(item => item.Header).ShouldBe(new[] { "md", "", DesignTokenPicker.SaveAsTokenHeader, "Open \"Brand.tokens.json\" in Editor" });
    }

    [Fact]
    public void SaveAsToken_ReadOnlyTokenFile_ShouldSayWhy_AndBindNothing()
    {
        ListBrand();
        File.SetAttributes(BrandPath, FileAttributes.ReadOnly);
        try
        {
            _sut.SaveAsToken(ColorRow());
        }
        finally
        {
            File.SetAttributes(BrandPath, FileAttributes.Normal);
        }

        File.ReadAllText(BrandPath).ShouldBe(BrandJson);
        _dialogService.Verify(dialog => dialog.ShowMessage(It.Is<string>(text => text.Contains("Brand.tokens.json")), It.IsAny<string?>(), It.IsAny<Gum.Services.Dialogs.MessageDialogStyle?>()));
        _button.DefaultState!.VariableLists.ShouldBeEmpty();
        _undoManager.Verify(undo => undo.RequestLock(), Times.Never);
    }
}
