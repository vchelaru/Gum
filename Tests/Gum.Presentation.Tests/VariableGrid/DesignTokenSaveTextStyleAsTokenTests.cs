using System.Text.Json;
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

namespace Gum.Presentation.Tests.VariableGrid;

/// <summary>Save Text Style as Token on a Font row: one typography token and a Typography row (#9019).</summary>
public class DesignTokenSaveTextStyleAsTokenTests : BaseTestClass
{
    private readonly string _directory;
    private readonly GumProjectSave _project;
    private readonly ComponentSave _button;
    private readonly InstanceSave _label;
    private readonly Mock<IUndoManager> _undoManager = new();
    private readonly Mock<IDialogService> _dialogService = new();
    private readonly DesignTokenPicker _sut;

    public DesignTokenSaveTextStyleAsTokenTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "Gum9019_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);

        _project = new GumProjectSave { FullFileName = Path.Combine(_directory, "Project.gumx"), Version = GumProjectSave.NativeVersion };
        _button = new ComponentSave { Name = "Button" };
        _button.States.Add(new StateSave { Name = "Default", ParentContainer = _button });
        _label = new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = _button };
        _button.Instances.Add(_label);
        _project.Components.Add(_button);

        _dialogService.Setup(dialog => dialog.GetUserString(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<GetUserStringOptions?>()))
            .Returns("body");

        Mock<IProjectState> projectState = new();
        projectState.Setup(state => state.GumProjectSave).Returns(_project);
        _sut = new DesignTokenPicker(projectState.Object, Mock.Of<ISetVariableLogic>(), Mock.Of<IFileCommands>(), Mock.Of<IFileSystemRevealService>(),
            _undoManager.Object, Mock.Of<IPluginManager>(), new Lazy<IVariableReferenceLogic>(Mock.Of<IVariableReferenceLogic>),
            _dialogService.Object,
            new Gum.Plugins.InternalPlugins.DesignTokens.DesignTokenWriter(projectState.Object, Mock.Of<IFileCommands>(), Mock.Of<IGuiCommands>(), Mock.Of<Gum.Wireframe.IWireframeObjectManager>(), _undoManager.Object, Mock.Of<IFileWatchIgnoreList>(), Mock.Of<IOutputManager>()),
            Mock.Of<Gum.Plugins.InternalPlugins.DesignTokens.IDesignTokensTab>());
    }

    public override void Dispose()
    {
        try { Directory.Delete(_directory, true); } catch { }
        base.Dispose();
    }

    private void SetStyle(string font, int fontSize, bool isBold, float letterSpacing, float lineHeight)
    {
        StateSave state = _button.DefaultState!;
        state.SetValue("Label.Font", font, "string");
        state.SetValue("Label.FontSize", fontSize, "int");
        state.SetValue("Label.IsBold", isBold, "bool");
        state.SetValue("Label.LetterSpacing", letterSpacing, "float");
        state.SetValue("Label.LineHeightMultiplier", lineHeight, "float");
    }

    private DesignTokenRow Row(string leftSide, params string[] types) =>
        new DesignTokenRow(leftSide, types, _button, _label, _button.DefaultState!);

    private DesignTokenRow FontRow() => Row("Font", "string", "fontFamily", "typography");

    private string Resolve(string rightSide)
    {
        DesignTokenResolution.Invalidate();
        DesignTokenResolution.Resolve(_project, rightSide, out string resolved, out _).ShouldBeTrue(rightSide);
        return resolved;
    }

    [Fact]
    public void SaveTextStyleAsToken_ShouldWriteOneTypographyToken_AndBindTheTypographyRow()
    {
        SetStyle("Verdana", 24, isBold: true, letterSpacing: 2, lineHeight: 1.5f);

        _sut.SaveTextStyleAsToken(FontRow());

        using JsonDocument json = JsonDocument.Parse(File.ReadAllText(Path.Combine(_directory, "Design.tokens.json")));
        JsonElement group = json.RootElement.GetProperty("typography");
        group.GetProperty("$type").GetString().ShouldBe("typography");
        JsonElement value = group.GetProperty("body").GetProperty("$value");
        value.GetProperty("fontWeight").GetInt32().ShouldBe(700);
        value.GetProperty("fontSize").GetProperty("unit").GetString().ShouldBe("px");
        value.GetProperty("letterSpacing").GetProperty("unit").GetString().ShouldBe("px");

        // Read back the way a Typography row reads it; the resolver wraps numbers in parentheses.
        Resolve("{Design:typography.body}.FontFamily").ShouldBe("\"Verdana\"");
        Resolve("{Design:typography.body}.FontSize").ShouldBe("(24)");
        Resolve("{Design:typography.body}.IsBold").ShouldBe("true");
        Resolve("{Design:typography.body}.LetterSpacing").ShouldBe("(2)");
        Resolve("{Design:typography.body}.LineHeight").ShouldBe("(1.5)");

        List<string> lines = ((VariableListSave<string>)_button.DefaultState!.VariableLists.Single(list => list.Name == "Label.VariableReferences")).Value;
        lines.ShouldBe(new[] { "Typography = {Design:typography.body}" });
        _undoManager.Verify(undo => undo.RequestLock(), Times.Once);
    }

    [Fact]
    public void SaveTextStyleAsToken_NotBold_ShouldWriteWeight400()
    {
        SetStyle("Arial", 18, isBold: false, letterSpacing: 0, lineHeight: 1);

        _sut.SaveTextStyleAsToken(FontRow());

        using JsonDocument json = JsonDocument.Parse(File.ReadAllText(Path.Combine(_directory, "Design.tokens.json")));
        json.RootElement.GetProperty("typography").GetProperty("body").GetProperty("$value").GetProperty("fontWeight").GetInt32().ShouldBe(400);
    }

    [Fact]
    public void CanSaveTextStyleAsToken_ShouldBeOffered_OnAnUnboundFontRowWithAllFiveValues_Only()
    {
        SetStyle("Arial", 18, isBold: false, letterSpacing: 0, lineHeight: 1);

        _sut.CanSaveTextStyleAsToken(FontRow()).ShouldBeTrue();
        _sut.CanSaveTextStyleAsToken(Row("FontSize", "number", "dimension")).ShouldBeFalse();

        // A Typography row already binds the element.
        _button.DefaultState!.VariableLists.Add(new VariableListSave<string>
        {
            Name = "Label.VariableReferences", Type = "string", Value = { "Typography = {Brand:type.body}" },
        });
        _sut.CanSaveTextStyleAsToken(FontRow()).ShouldBeFalse();
    }

    [Fact]
    public void CanSaveTextStyleAsToken_ShouldBeHidden_WhenAStyleValueIsMissing()
    {
        StateSave state = _button.DefaultState!;
        state.SetValue("Label.Font", "Arial", "string");
        state.SetValue("Label.FontSize", 18, "int");

        _sut.CanSaveTextStyleAsToken(FontRow()).ShouldBeFalse();
    }

    // A font file in Font is Gum's normal font and is saved like a family name. With Use Custom Font the Font value is
    // ignored, so the Font row offers no token.
    [Theory]
    [InlineData("Fonts/LiberationSans-Regular.ttf", false, true)]
    [InlineData("Arial", false, true)]
    [InlineData("Arial", true, false)]
    public void FontRow_ShouldOfferTokens_UnlessUseCustomFont(string font, bool useCustomFont, bool offered)
    {
        SetStyle(font, 18, isBold: false, letterSpacing: 0, lineHeight: 1);
        _button.DefaultState!.SetValue("Label.UseCustomFont", useCustomFont, "bool");

        _sut.CanSaveTextStyleAsToken(FontRow()).ShouldBe(offered);
        _sut.CanSaveAsToken(FontRow()).ShouldBe(offered);
        _sut.CanSaveAsToken(Row("FontSize", "number", "dimension")).ShouldBeTrue();
    }

    [Fact]
    public void SaveTextStyleAsToken_WithAFontFile_ShouldKeepThePathAsFontFamily()
    {
        SetStyle("Fonts/LiberationSans-Regular.ttf", 18, isBold: false, letterSpacing: 0, lineHeight: 1);

        _sut.SaveTextStyleAsToken(FontRow());

        Resolve("{Design:typography.body}.FontFamily").ShouldBe("\"Fonts/LiberationSans-Regular.ttf\"");
    }
}
