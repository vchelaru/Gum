using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using GumRuntime;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// The tool resolves design tokens (<c>{Brand:color.primary}</c>) in VariableReferences rows and bakes their values,
/// and HeadlessErrorChecker reports a token that gives no value as GUM0051 (#8975).
/// </summary>
public class DesignTokenResolutionTests : IDisposable
{
    private readonly string _directory;
    private readonly GumProjectSave _project;
    private readonly ScreenSave _screen;

    private const string TokenJson = """
        {
          "color": {
            "primary": { "$type": "color", "$value": { "colorSpace": "srgb", "components": [1, 0, 0], "alpha": 0.2 } },
            "legacy": { "$type": "color", "$value": "#00ff00" }
          },
          "spacing": {
            "md": { "$type": "dimension", "$value": { "value": 16, "unit": "px" } },
            "lg": { "$type": "dimension", "$value": { "value": 2, "unit": "rem" } },
            "legacy": { "$type": "dimension", "$value": "12px" }
          },
          "opacity": { "$type": "number", "$value": 0.25 },
          "label": { "$type": "string", "$value": "Hello \"there\"" },
          "hidden": { "$type": "boolean", "$value": false },
          "family": { "$type": "fontFamily", "$value": ["Inter", "Arial"] },
          "weight": { "regular": { "$type": "fontWeight", "$value": 400 } },
          "type": {
            "body": {
              "$type": "typography",
              "$value": {
                "fontFamily": ["Inter", "Arial"],
                "fontSize": { "value": 1, "unit": "rem" },
                "fontWeight": 700,
                "letterSpacing": { "value": 2, "unit": "px" },
                "lineHeight": 1.5
              }
            }
          }
        }
        """;

    public DesignTokenResolutionTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "Gum8975_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        StandardElementsManager.Self.Initialize();
        string projectPath = Path.Combine(_directory, "Project.gumx");
        new ProjectCreator().Create(projectPath);
        _project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = _project;

        Directory.CreateDirectory(Path.Combine(_directory, "Tokens"));
        File.WriteAllText(Path.Combine(_directory, "Tokens", "Brand.tokens.json"), TokenJson);
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Tokens/Brand.tokens.json" });
        _project.DesignTokenRemBase = 10;

        _screen = new ScreenSave { Name = "MainScreen" };
        _screen.States.Add(new StateSave { Name = "Default", ParentContainer = _screen });
        _project.Screens.Add(_screen);

        GumExpressionService.Initialize();
        DesignTokenResolution.Install();
    }

    public void Dispose()
    {
        ElementSaveExtensions.CustomResolveDesignTokens = null;
        DesignTokenValues.CustomGetCurrent = null;
        ObjectFinder.Self.GumProjectSave = null;
        try { Directory.Delete(_directory, true); } catch { }
    }

    private InstanceSave AddInstance(string name, string baseType, params string[] rows)
    {
        InstanceSave instance = new InstanceSave { Name = name, BaseType = baseType, ParentContainer = _screen };
        _screen.Instances.Add(instance);
        VariableListSave<string> list = new VariableListSave<string> { Name = name + ".VariableReferences", Type = "string" };
        list.Value.AddRange(rows);
        _screen.DefaultState.VariableLists.Add(list);
        return instance;
    }

    private object? Value(string name) => _screen.DefaultState.GetValue(name);

    [Fact]
    public void CustomGetDesignTokenFiles_Installed_GivesTypedValues()
    {
        DesignTokenFileSet files = (DesignTokenFileSet)DesignTokenValues.CustomGetCurrent!()!;

        files.TryGetColor("{Brand:color.primary}", out System.Drawing.Color color, out _).ShouldBeTrue();
        color.ShouldBe(System.Drawing.Color.FromArgb(51, 255, 0, 0));
        files.TryGetNumber("{Brand:spacing.lg}", out float rem, out _).ShouldBeTrue();
        rem.ShouldBe(20f);
        files.TryGetNumber("{Brand:opacity}", out float opacity, out _).ShouldBeTrue();
        opacity.ShouldBe(0.25f);
        files.TryGetString("{Brand:label}", out string label, out _).ShouldBeTrue();
        label.ShouldBe("Hello \"there\"");
        files.TryGetString("{Brand:family}", out string family, out _).ShouldBeTrue();
        family.ShouldBe("Inter");
        files.TryGetBool("{Brand:hidden}", out bool hidden, out _).ShouldBeTrue();
        hidden.ShouldBeFalse();
        files.TryGetTypography("{Brand:type.body}", out DesignTokenTypography? typography, out _).ShouldBeTrue();
        typography!.FontFamily.ShouldBe("Inter");
        typography.FontSize.ShouldBe(10f);
        typography.IsBold.ShouldBeTrue();
        typography.LetterSpacing.ShouldBe(2f);
        typography.LineHeight.ShouldBe(1.5f);
    }

    [Fact]
    public void CustomGetDesignTokenFiles_WrongTypeOrMissingToken_FailsWithKind()
    {
        DesignTokenFileSet files = (DesignTokenFileSet)DesignTokenValues.CustomGetCurrent!()!;

        files.TryGetColor("{Brand:spacing.md}", out _, out DesignTokenFailure? wrongType).ShouldBeFalse();
        wrongType!.Kind.ShouldBe("WrongType");
        files.TryGetNumber("{Brand:spacing.nope}", out _, out DesignTokenFailure? missing).ShouldBeFalse();
        missing.ShouldNotBeNull();
        files.TryGetTypography("{Nope:type.body}", out _, out DesignTokenFailure? alias).ShouldBeFalse();
        alias.ShouldNotBeNull();
    }

    [Fact]
    public void Apply_ColorToken_SetsRedGreenBlueAndAlpha()
    {
        AddInstance("Label", "Text", "Color = {Brand:color.primary}");
        AddInstance("Legacy", "Text", "Color = {Brand:color.legacy}");

        _screen.ApplyVariableReferences(_screen.DefaultState);

        Value("Label.Red").ShouldBe(255);
        Value("Label.Green").ShouldBe(0);
        Value("Label.Blue").ShouldBe(0);
        Value("Label.Alpha").ShouldBe(51);
        Value("Legacy.Red").ShouldBe(0);
        Value("Legacy.Green").ShouldBe(255);
        Value("Legacy.Alpha").ShouldBe(255);
    }

    [Fact]
    public void Apply_DimensionAndNumberTokens_BakeNumbersIncludingMixedExpressions()
    {
        AddInstance("Box", "Container",
            "Width = {Brand:spacing.md} * 2 + 1",
            "Height = {Brand:spacing.lg}",
            "X = {Brand:spacing.legacy}",
            "Y = {Brand:opacity} * 100");

        _screen.ApplyVariableReferences(_screen.DefaultState);

        Value("Box.Width").ShouldBe(33f);
        Value("Box.Height").ShouldBe(20f);
        Value("Box.X").ShouldBe(12f);
        Value("Box.Y").ShouldBe(25f);
    }

    [Fact]
    public void Apply_StringBooleanFontTokens_BakeValues()
    {
        AddInstance("Label", "Text",
            "Text = {Brand:label}",
            "Visible = {Brand:hidden}",
            "Font = {Brand:family}",
            "IsBold = {Brand:weight.regular}");
        _screen.DefaultState.SetValue("Label.IsBold", true, "bool");

        _screen.ApplyVariableReferences(_screen.DefaultState);

        Value("Label.Text").ShouldBe("Hello \"there\"");
        Value("Label.Visible").ShouldBe(false);
        Value("Label.Font").ShouldBe("Inter");
        Value("Label.IsBold").ShouldBe(false);
    }

    [Fact]
    public void Apply_TypographyToken_SetsTextVariables()
    {
        AddInstance("Label", "Text", "Typography = {Brand:type.body}");

        _screen.ApplyVariableReferences(_screen.DefaultState);

        Value("Label.Font").ShouldBe("Inter");
        Value("Label.FontSize").ShouldBe(10);
        Value("Label.IsBold").ShouldBe(true);
        Value("Label.LetterSpacing").ShouldBe(2f);
        Value("Label.LineHeightMultiplier").ShouldBe(1.5f);
    }

    [Fact]
    public void Apply_TokenFileChanged_ReadsNewValueAfterInvalidate()
    {
        AddInstance("Box", "Container", "Width = {Brand:spacing.md}");
        _screen.ApplyVariableReferences(_screen.DefaultState);
        Value("Box.Width").ShouldBe(16f);

        File.WriteAllText(Path.Combine(_directory, "Tokens", "Brand.tokens.json"),
            TokenJson.Replace("\"value\": 16", "\"value\": 40"));
        DesignTokenResolution.Invalidate();
        _screen.ApplyVariableReferences(_screen.DefaultState);

        Value("Box.Width").ShouldBe(40f);
    }

    [Fact]
    public void Reapply_TokenFileChanged_UpdatesAndReturnsOnlyElementsThatChanged()
    {
        AddInstance("Box", "Container", "Width = {Brand:spacing.md}", "Height = Box.Width + 1");
        ComponentSave untouched = new ComponentSave { Name = "Untouched", BaseType = "Container" };
        untouched.States.Add(new StateSave { Name = "Default", ParentContainer = untouched });
        _project.Components.Add(untouched);
        DesignTokenReapplier.Reapply(_project);

        File.WriteAllText(Path.Combine(_directory, "Tokens", "Brand.tokens.json"),
            TokenJson.Replace("\"value\": 16", "\"value\": 40"));
        DesignTokenResolution.Invalidate();
        IReadOnlyList<ElementSave> changed = DesignTokenReapplier.Reapply(_project);

        changed.ShouldBe(new ElementSave[] { _screen });
        Value("Box.Width").ShouldBe(40f);
        Value("Box.Height").ShouldBe(41f);
        DesignTokenReapplier.Reapply(_project).ShouldBeEmpty();
    }

    [Fact]
    public void GetFailures_TokenRows_ValidatesResolvedValuesAndKeepsUnresolvedRows()
    {
        InstanceSave label = AddInstance("Label", "Text");
        Gum.ProjectServices.Editing.VariableReferenceValidator sut = new Gum.ProjectServices.Editing.VariableReferenceValidator();

        var failures = sut.GetFailures(_screen, label, new[]
        {
            "Color = {Brand:color.primary}",
            "Width = {Brand:spacing.md} * 2",
            "Typography = {Brand:type.body}",
            "Height = {Brand:spacing.missing}",
            "Text = {Brand:spacing.md} * \"x\"",
        }, liveRoot: null);

        failures.Select(failure => failure.Line).ShouldBe(new[] { "Text = {Brand:spacing.md} * \"x\"" });
    }

    [Fact]
    public void Save_TokenFileListAndRemBase_RoundTripInXmlAndJson()
    {
        string path = Path.Combine(_directory, "Saved.gumx");

        _project.Save(path, saveElements: false);
        File.ReadAllText(path).ShouldContain("<DesignTokenFileReference Alias=\"Brand\" Path=\"Tokens/Brand.tokens.json\" />");
        GumProjectSave fromXml = GumProjectSave.Load(path);
        GumProjectSave fromJson = Gum.DataTypes.Serialization.Json.GumJsonFileSerializer.DeserializeProject(
            Gum.DataTypes.Serialization.Json.GumJsonFileSerializer.SerializeProject(_project));

        foreach (GumProjectSave loaded in new[] { fromXml, fromJson })
        {
            loaded.DesignTokenFiles.Count.ShouldBe(1);
            loaded.DesignTokenFiles[0].Alias.ShouldBe("Brand");
            loaded.DesignTokenFiles[0].Path.ShouldBe("Tokens/Brand.tokens.json");
            loaded.DesignTokenRemBase.ShouldBe(10f);
        }

        _project.DesignTokenFiles.Clear();
        _project.DesignTokenRemBase = GumProjectSave.DefaultDesignTokenRemBase;
        _project.Save(path, saveElements: false);
        File.ReadAllText(path).ShouldNotContain("DesignToken");
        Gum.DataTypes.Serialization.Json.GumJsonFileSerializer.SerializeProject(_project).ShouldNotContain("DesignToken");
    }

    [Fact]
    public void GetTokens_ListsEachTokenWithAliasPathAndType()
    {
        IReadOnlyList<DesignTokenInfo> tokens = DesignTokenResolution.GetTokens(_project);

        tokens.ShouldContain(token => token.Alias == "Brand" && token.Path == "color.primary" && token.Type == "color"
            && token.Reference == "{Brand:color.primary}");
        tokens.ShouldContain(token => token.Path == "spacing.lg" && token.Type == "dimension");
        tokens.ShouldContain(token => token.Path == "hidden" && token.Type == "boolean");
        tokens.ShouldContain(token => token.Path == "type.body" && token.Type == "typography");
        tokens.ShouldNotContain(token => token.Path == "spacing");
    }

    [Fact]
    public void Apply_ProjectBelowDesignTokensVersion_LeavesTokenRowsAlone()
    {
        _project.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
        AddInstance("Box", "Container", "Width = {Brand:spacing.md}");
        _screen.DefaultState.SetValue("Box.Width", 5f, "float");

        _screen.ApplyVariableReferences(_screen.DefaultState);

        Value("Box.Width").ShouldBe(5f);
    }

    private List<DesignTokenDetails> TokenErrors() =>
        new HeadlessErrorChecker(new DefaultTypeResolver()).GetErrorsFor(_screen, _project)
            .Where(error => error.Code == "GUM0051").Select(error => (DesignTokenDetails)error.Details!).ToList();

    [Fact]
    public void GetErrorsFor_MalformedTokenFile_ReportsUnreadableWithoutThrowing()
    {
        File.WriteAllText(Path.Combine(_directory, "Tokens", "Broken.tokens.json"), "{ \"spacing\": { \"$type\": ");
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Broken", Path = "Tokens/Broken.tokens.json" });
        AddInstance("Box", "Container", "Width = {Broken:spacing}");
        _screen.DefaultState.SetValue("Box.Width", 5f, "float");

        _screen.ApplyVariableReferences(_screen.DefaultState);

        Value("Box.Width").ShouldBe(5f);
        TokenErrors().Single().Kind.ShouldBe("UnreadableFile");
        DesignTokenResolution.GetTokens(_project).ShouldNotContain(token => token.Alias == "Broken");
    }

    [Theory]
    [InlineData("//server/share/Brand.tokens.json")]
    [InlineData("\\\\server\\share\\Brand.tokens.json")]
    [InlineData("\\\\.\\device\\Brand.tokens.json")]
    public void Apply_NetworkOrDevicePathInTheList_ReportsUnreadableWithoutThrowing(string path)
    {
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Remote", Path = path });
        AddInstance("Box", "Container", "Width = {Remote:spacing}", "Height = {Brand:spacing.md}");

        _screen.ApplyVariableReferences(_screen.DefaultState);
        DesignTokenReapplier.Reapply(_project);

        Value("Box.Height").ShouldBe(16f);
        TokenErrors().Single().Kind.ShouldBe("UnreadableFile");
    }

    [Theory]
    [InlineData("Width = {Brand:label}")]
    [InlineData("Width = {Brand:hidden}")]
    [InlineData("Width = {Brand:label} * 2")]
    [InlineData("Visible = {Brand:spacing.md}")]
    [InlineData("Visible = {Brand:label}")]
    [InlineData("Typography = {Brand:type.body}")]
    public void GetErrorsFor_TokenOfATypeTheVariableCannotTake_ReportsWrongType(string line)
    {
        AddInstance("Box", "Container", line);

        TokenErrors().Single().Kind.ShouldBe("WrongType");
    }

    [Theory]
    [InlineData("Width = {Brand:opacity} * 100")]
    [InlineData("Visible = {Brand:spacing.md} > 3")]
    [InlineData("Width = {Brand:hidden} ? 1 : 2")]
    [InlineData("Width = \"Hi\"")]
    public void GetErrorsFor_TokenOperandTheExpressionCanUse_ReportsNoGum0051(string line)
    {
        AddInstance("Box", "Container", line);

        TokenErrors().ShouldBeEmpty();
    }

    [Fact]
    public void GetErrorsFor_TokenWithNoValue_ReportsGum0051AndNotGum0009()
    {
        AddInstance("Box", "Container",
            "Width = {Nope:spacing.md}",
            "Height = {Brand:spacing.missing}",
            "X = {Brand:color.primary}",
            "Y = {Brand:spacing.md} * 2");
        HeadlessErrorChecker sut = new HeadlessErrorChecker(new DefaultTypeResolver());

        List<ErrorResult> errors = sut.GetErrorsFor(_screen, _project).ToList();

        errors.ShouldNotContain(error => error.Code == "GUM0009" || error.Code == "GUM0047");
        List<ErrorResult> tokenErrors = errors.Where(error => error.Code == "GUM0051").ToList();
        tokenErrors.Count.ShouldBe(3);
        tokenErrors.Select(error => ((DesignTokenDetails)error.Details!).Kind)
            .ShouldBe(new[] { "UnknownAlias", "MissingToken", "WrongType" }, ignoreOrder: true);
        ((DesignTokenDetails)tokenErrors[0].Details!).Line.ShouldBe("Width = {Nope:spacing.md}");
    }
}
