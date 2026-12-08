using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Expressions;
using Gum.Managers;
using GumRuntime;
using Shouldly;

namespace Gum.ProjectServices.Tests;

/// <summary>
/// Exploratory edge cases for the design token file lifecycle (#8975): token file edits, deletes, renames and malformed
/// content, and how re-baking covers every element and state.
/// </summary>
public class DesignTokenLifecycleEdgeTests : IDisposable
{
    private readonly string _directory;
    private readonly GumProjectSave _project;
    private readonly ScreenSave _screen;
    private string TokenPath => Path.Combine(_directory, "Tokens", "Brand.tokens.json");

    private const string TokenJson = """
        {
          "spacing": {
            "base": { "$type": "dimension", "$value": { "value": 8, "unit": "px" } },
            "md": { "$type": "dimension", "$value": "{spacing.base}" },
            "lg": { "$type": "dimension", "$value": { "value": 24, "unit": "px" } }
          },
          "color": { "primary": { "$type": "color", "$value": "#ff0000" } }
        }
        """;

    public DesignTokenLifecycleEdgeTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "Gum8975C_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        StandardElementsManager.Self.Initialize();
        string projectPath = Path.Combine(_directory, "Project.gumx");
        new ProjectCreator().Create(projectPath);
        _project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = _project;

        Directory.CreateDirectory(Path.Combine(_directory, "Tokens"));
        File.WriteAllText(TokenPath, TokenJson);
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Tokens/Brand.tokens.json" });

        _screen = new ScreenSave { Name = "MainScreen" };
        _screen.States.Add(new StateSave { Name = "Default", ParentContainer = _screen });
        _project.Screens.Add(_screen);

        GumExpressionService.Initialize();
        DesignTokenResolution.Install();
    }

    public void Dispose()
    {
        ElementSaveExtensions.CustomResolveDesignTokens = null;
        ObjectFinder.Self.GumProjectSave = null;
        DesignTokenResolution.Invalidate();
        try { Directory.Delete(_directory, true); } catch { }
    }

    private static void AddRows(StateSave state, string sourceObject, params string[] rows)
    {
        string name = string.IsNullOrEmpty(sourceObject) ? "VariableReferences" : sourceObject + ".VariableReferences";
        VariableListSave<string> list = new VariableListSave<string> { Name = name, Type = "string" };
        list.Value.AddRange(rows);
        state.VariableLists.Add(list);
    }

    private void AddInstance(string name, string baseType, params string[] rows)
    {
        _screen.Instances.Add(new InstanceSave { Name = name, BaseType = baseType, ParentContainer = _screen });
        AddRows(_screen.DefaultState, name, rows);
    }

    private void ChangeFile(string json)
    {
        File.WriteAllText(TokenPath, json);
        DesignTokenResolution.Invalidate();
    }

    private List<DesignTokenDetails> TokenErrors(ElementSave element) =>
        new HeadlessErrorChecker(new DefaultTypeResolver()).GetErrorsFor(element, _project)
            .Where(error => error.Code == "GUM0051").Select(error => (DesignTokenDetails)error.Details!).ToList();

    [Fact]
    public void Reapply_TokenInACategoryState_RebakesThatState()
    {
        _screen.Instances.Add(new InstanceSave { Name = "Box", BaseType = "Container", ParentContainer = _screen });
        StateSaveCategory category = new StateSaveCategory { Name = "Size" };
        StateSave big = new StateSave { Name = "Big", ParentContainer = _screen };
        AddRows(big, "Box", "Width = {Brand:spacing.lg}");
        category.States.Add(big);
        _screen.Categories.Add(category);
        DesignTokenReapplier.Reapply(_project);
        big.GetValue("Box.Width").ShouldBe(24f);

        ChangeFile(TokenJson.Replace("\"value\": 24", "\"value\": 30"));
        DesignTokenReapplier.Reapply(_project).ShouldContain(_screen);

        big.GetValue("Box.Width").ShouldBe(30f);
    }

    [Fact]
    public void Reapply_AliasChainTargetChanged_RebakesTheAliasingToken()
    {
        AddInstance("Box", "Container", "Width = {Brand:spacing.md}");
        DesignTokenReapplier.Reapply(_project);
        _screen.DefaultState.GetValue("Box.Width").ShouldBe(8f);

        ChangeFile(TokenJson.Replace("\"value\": 8", "\"value\": 12"));
        DesignTokenReapplier.Reapply(_project);

        _screen.DefaultState.GetValue("Box.Width").ShouldBe(12f);
    }

    // A styling component holds the token rows and other elements read it through an element path
    // (Components/Styles.Width), the usual Gum styling pattern. The load-time re-bake must bring those readers along,
    // or a project opened after a token edit shows the new value on Styles and the old one everywhere that reads it.
    [Fact]
    public void Reapply_ReaderInAnotherElement_FollowsTheRebakedToken()
    {
        ComponentSave styles = new ComponentSave { Name = "Styles", BaseType = "Container" };
        styles.States.Add(new StateSave { Name = "Default", ParentContainer = styles });
        AddRows(styles.DefaultState, string.Empty, "Width = {Brand:spacing.lg}");
        _project.Components.Add(styles);
        AddInstance("Box", "Container", "Width = Components/Styles.Width");
        DesignTokenReapplier.Reapply(_project);
        _screen.ApplyVariableReferences(_screen.DefaultState);
        _screen.DefaultState.GetValue("Box.Width").ShouldBe(24f);

        ChangeFile(TokenJson.Replace("\"value\": 24", "\"value\": 30"));
        DesignTokenReapplier.Reapply(_project);

        styles.DefaultState.GetValue("Width").ShouldBe(30f);
        _screen.DefaultState.GetValue("Box.Width").ShouldBe(30f);
    }

    [Fact]
    public void Reapply_TokenDeleted_KeepsBakedValueAndReportsMissingToken()
    {
        AddInstance("Box", "Container", "Width = {Brand:spacing.lg}");
        DesignTokenReapplier.Reapply(_project);

        ChangeFile(TokenJson.Replace("\"lg\"", "\"xl\""));

        DesignTokenReapplier.Reapply(_project).ShouldBeEmpty();
        _screen.DefaultState.GetValue("Box.Width").ShouldBe(24f);
        TokenErrors(_screen).Single().Kind.ShouldBe("MissingToken");
    }

    [Fact]
    public void Reapply_TokenTypeChangedToColor_KeepsBakedValueAndReportsWrongType()
    {
        AddInstance("Box", "Container", "Width = {Brand:spacing.lg}");
        DesignTokenReapplier.Reapply(_project);

        ChangeFile(TokenJson.Replace("\"lg\": { \"$type\": \"dimension\", \"$value\": { \"value\": 24, \"unit\": \"px\" } }",
            "\"lg\": { \"$type\": \"color\", \"$value\": \"#00ff00\" }"));

        DesignTokenReapplier.Reapply(_project).ShouldBeEmpty();
        _screen.DefaultState.GetValue("Box.Width").ShouldBe(24f);
        TokenErrors(_screen).Single().Kind.ShouldBe("WrongType");
    }

    [Theory]
    [InlineData("Font = {Brand:type.body}")]
    [InlineData("Font = {Brand:color.primary}")]
    public void GetErrorsFor_TokenWhoseTypeCannotSetTheVariable_ReportsWrongType(string row)
    {
        ChangeFile(TokenJson.Replace("\"color\":", """
            "type": { "body": { "$type": "typography", "$value": { "fontFamily": "Arial", "fontSize": { "value": 16, "unit": "px" }, "fontWeight": 700, "letterSpacing": { "value": 0, "unit": "px" }, "lineHeight": 1.5 } } },
            "color":
            """));
        AddInstance("Label", "Text", row);

        TokenErrors(_screen).Single().Kind.ShouldBe("WrongType");
    }

    [Fact]
    public void Reapply_FileDeletedThenRestored_ReportsThenClears()
    {
        AddInstance("Box", "Container", "Width = {Brand:spacing.lg}");
        DesignTokenReapplier.Reapply(_project);

        File.Delete(TokenPath);
        DesignTokenResolution.Invalidate();
        DesignTokenReapplier.Reapply(_project).ShouldBeEmpty();
        _screen.DefaultState.GetValue("Box.Width").ShouldBe(24f);
        TokenErrors(_screen).ShouldHaveSingleItem();

        ChangeFile(TokenJson);
        TokenErrors(_screen).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ \"spacing\": { \"lg\": { \"$type\": \"dimension\", \"$val")]
    public void Reapply_PartialWriteThenComplete_KeepsValueThenRebakes(string partial)
    {
        AddInstance("Box", "Container", "Width = {Brand:spacing.lg}");
        DesignTokenReapplier.Reapply(_project);

        ChangeFile(partial);
        DesignTokenReapplier.Reapply(_project).ShouldBeEmpty();
        _screen.DefaultState.GetValue("Box.Width").ShouldBe(24f);
        TokenErrors(_screen).ShouldHaveSingleItem();

        ChangeFile(TokenJson.Replace("\"value\": 24", "\"value\": 30"));
        DesignTokenReapplier.Reapply(_project).ShouldContain(_screen);
        _screen.DefaultState.GetValue("Box.Width").ShouldBe(30f);
        TokenErrors(_screen).ShouldBeEmpty();
    }

    [Fact]
    public void Apply_FileOutsideTheProjectFolder_Resolves()
    {
        string shared = Path.Combine(Path.GetDirectoryName(_directory)!, Path.GetFileName(_directory) + "_Shared");
        Directory.CreateDirectory(shared);
        try
        {
            File.WriteAllText(Path.Combine(shared, "Shared.tokens.json"), TokenJson);
            _project.DesignTokenFiles.Add(new DesignTokenFileReference
            {
                Alias = "Shared", Path = "../" + Path.GetFileName(shared) + "/Shared.tokens.json"
            });
            _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Abs", Path = Path.Combine(shared, "Shared.tokens.json") });
            AddInstance("Box", "Container", "Width = {Shared:spacing.lg}", "Height = {Abs:spacing.md}");

            _screen.ApplyVariableReferences(_screen.DefaultState);

            _screen.DefaultState.GetValue("Box.Width").ShouldBe(24f);
            _screen.DefaultState.GetValue("Box.Height").ShouldBe(8f);
        }
        finally
        {
            Directory.Delete(shared, true);
        }
    }

    [Fact]
    public void Apply_TwoAliasesForOneFile_BothResolve()
    {
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Same", Path = "Tokens/Brand.tokens.json" });
        AddInstance("Box", "Container", "Width = {Brand:spacing.lg}", "Height = {Same:spacing.lg}");

        _screen.ApplyVariableReferences(_screen.DefaultState);

        _screen.DefaultState.GetValue("Box.Width").ShouldBe(24f);
        _screen.DefaultState.GetValue("Box.Height").ShouldBe(24f);
    }

    // Two .gumx entries with one alias: the second file is never read, and nothing says so.
    [Fact]
    public void GetErrorsFor_DuplicateAliasInTheList_IsReported()
    {
        File.WriteAllText(Path.Combine(_directory, "Tokens", "Other.tokens.json"),
            TokenJson.Replace("\"value\": 24", "\"value\": 99"));
        _project.DesignTokenFiles.Add(new DesignTokenFileReference { Alias = "Brand", Path = "Tokens/Other.tokens.json" });
        AddInstance("Box", "Container", "Width = {Brand:spacing.lg}");

        new HeadlessErrorChecker(new DefaultTypeResolver()).GetErrorsFor(_screen, _project)
            .ShouldContain(error => error.Code == "GUM0051" && error.Message.Contains("Brand")
                && ((DesignTokenDetails)error.Details!).Kind == "DuplicateAlias");
    }

    // A path that matches the file only by case resolves on no OS, so a project that works here also works on Linux CI
    // or a teammate's machine: the row keeps its baked value and names the file's real casing.
    [Fact]
    public void GetErrorsFor_ListedPathDiffersInCaseOnly_IsReportedTheSameOnEveryFileSystem()
    {
        _project.DesignTokenFiles[0].Path = "tokens/brand.tokens.json";
        AddInstance("Box", "Container", "Width = {Brand:spacing.lg}");
        _screen.DefaultState.SetValue("Box.Width", 5f, "float");

        _screen.ApplyVariableReferences(_screen.DefaultState);

        _screen.DefaultState.GetValue("Box.Width").ShouldBe(5f);
        DesignTokenDetails error = TokenErrors(_screen).ShouldHaveSingleItem();
        error.Kind.ShouldBe("MissingFile");
        new HeadlessErrorChecker(new DefaultTypeResolver()).GetErrorsFor(_screen, _project)
            .Single(item => item.Code == "GUM0051").Message.ShouldContain("Tokens/Brand.tokens.json");
    }

    // Color on a Rectangle (which has FillColor and StrokeColor) must not hint "write Color = ...", the line already written.
    [Fact]
    public void GetErrorsFor_ColorTokenOnAnObjectWithoutColor_NamesItsColorRows()
    {
        AddInstance("Box", "Rectangle", "Color = {Brand:color.primary}");

        string message = new HeadlessErrorChecker(new DefaultTypeResolver()).GetErrorsFor(_screen, _project)
            .Single(item => item.Code == "GUM0051").Message;

        message.ShouldNotContain("so write Color =");
        message.ShouldContain("FillColor = {Brand:color.primary}");
        message.ShouldContain("StrokeColor = {Brand:color.primary}");
    }

    // A row reading a *.tokens.json the .gumx does not list, applied headlessly (gumcli, a hand-edited file): the row
    // keeps its baked value and the Errors tab names the unknown alias. Typing the row in the tool adds the file instead
    // (DesignTokenStructureScenarioTests.TypingARowReadingAnUnlistedTokenFile_AddsTheFile_InTheSameUndoStep).
    [Fact]
    public void GetErrorsFor_RowReadingAnUnlistedTokenFile_ReportsUnknownAlias()
    {
        File.WriteAllText(Path.Combine(_directory, "Tokens", "Theme.tokens.json"), TokenJson);
        AddInstance("Box", "Container", "Width = {Theme:spacing.lg} * 2");
        _screen.DefaultState.SetValue("Box.Width", 5f, "float");

        _screen.ApplyVariableReferences(_screen.DefaultState);

        _screen.DefaultState.GetValue("Box.Width").ShouldBe(5f);
        TokenErrors(_screen).Single().Kind.ShouldBe("UnknownAlias");
    }

    // A project below version 12 skips token rows: the baked value stays, and nothing tells the user the row is dead.
    [Fact]
    public void GetErrorsFor_TokenRowInProjectBelowVersion12_IsReported()
    {
        _project.Version = (int)GumProjectSave.GumxVersions.ExplicitAnimationFileReferences;
        AddInstance("Box", "Container", "Width = {Brand:spacing.lg}");

        DesignTokenDetails error = TokenErrors(_screen).ShouldHaveSingleItem();
        error.Kind.ShouldBe("ProjectVersion");
        new HeadlessErrorChecker(new DefaultTypeResolver()).GetErrorsFor(_screen, _project)
            .Single(item => item.Code == "GUM0051").Message.ShouldContain("version 12");
    }
}
