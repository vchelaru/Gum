using System.Numerics;
using System.Text.Json;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// A Polygon's points, which are a list and not a single value.
/// </summary>
public class EditPolygonPointsTests : BaseTestClass
{
    private string CreateProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, """
            { "op": "addScreen", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Arrow", "type": "Polygon" },
            { "op": "addInstance", "element": "Menu", "name": "Box", "type": "Container" },
            { "op": "addCategory", "element": "Menu", "name": "Side" },
            { "op": "addState", "element": "Menu", "category": "Side", "name": "Left" },
            { "op": "addState", "element": "Menu", "category": "Side", "name": "Right" }
            """);
        return projectPath;
    }

    private CliTestHelper Edit(string projectPath, string operations, int expectedExitCode = 0)
    {
        string operationsPath = Path.Combine(TempDirectory, "operations.json");
        File.WriteAllText(operationsPath, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, operationsPath);
        result.ExitCode.ShouldBe(expectedExitCode, result.StandardOutput + result.StandardError);
        return result;
    }

    private static ScreenSave LoadMenu(string projectPath)
    {
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        return project.Screens.Single(item => item.Name == "Menu");
    }

    [Fact]
    public void SetVariable_StoresThePoints()
    {
        string projectPath = CreateProject();

        CliTestHelper result = Edit(projectPath,
            """{ "op": "setVariable", "element": "Menu", "name": "Arrow.Points", "value": [[0, 0], [64, 0], [32, 48.5], [0, 0]] }""");

        VariableListSave points = LoadMenu(projectPath).DefaultState!.VariableLists.Single(item => item.Name == "Arrow.Points");
        points.Type.ShouldBe("Vector2");
        points.ValueAsIList.Cast<Vector2>().ShouldBe(new[] { new Vector2(0, 0), new Vector2(64, 0), new Vector2(32, 48.5f), new Vector2(0, 0) });
        result.StandardOutput.ShouldNotContain("open outline");
    }

    [Fact]
    public void SetVariables_InACategoryState_GivesTheOtherStatesTheDefaultPoints()
    {
        string projectPath = CreateProject();

        Edit(projectPath, """
            { "op": "setVariables", "element": "Menu", "category": "Side", "state": "Left", "instance": "Arrow",
              "values": { "Points": [[9, 0], [0, 9], [9, 18], [9, 0]] } }
            """);

        StateSaveCategory side = LoadMenu(projectPath).Categories.Single(item => item.Name == "Side");
        side.States.Single(item => item.Name == "Left").GetVariableListSave("Arrow.Points")!.ValueAsIList.Count.ShouldBe(4);
        side.States.Single(item => item.Name == "Right").GetVariableListSave("Arrow.Points")!.ValueAsIList.Cast<Vector2>()
            .ShouldBe(new[] { new Vector2(0, 0), new Vector2(32, 0), new Vector2(32, 32), new Vector2(0, 32), new Vector2(0, 0) });
    }

    // Four corners without the closing point is the easiest mistake to make.
    [Fact]
    public void SetVariable_PointsThatDoNotEndWhereTheyStart_SaysTheOutlineIsOpen()
    {
        string projectPath = CreateProject();

        CliTestHelper result = Edit(projectPath,
            """{ "op": "setVariable", "element": "Menu", "name": "Arrow.Points", "value": [[0, 0], [64, 0], [64, 64], [0, 64]] }""");

        result.StandardOutput.ShouldContain("Menu: Arrow.Points is an open outline. To close it, end with the first point.");
    }

    [Theory]
    [InlineData("Arrow.Points", "[[0, 0], [64, 0], [0, 0]]", "needs at least 4 points")]
    [InlineData("Arrow.Points", "[]", "needs at least 4 points")]
    [InlineData("Arrow.Points", "[[0, 0], [64], [9, 9], [0, 0]]", "takes a list of points")]
    [InlineData("Arrow.Points", "[[0, 0], [1e99, 0], [9, 9], [0, 0]]", "1e99 is not a valid float value for \"Arrow.Points\"")]
    [InlineData("Arrow.Points", "\"0,0\"", "takes a list of points")]
    [InlineData("Arrow.Points", "null", "takes a list of points")]
    [InlineData("Box.Points", "[[0, 0], [64, 0], [9, 9], [0, 0]]", "\"Container\" has no variable named \"Points\"")]
    public void SetVariable_BadPoints_IsRefusedAndSavesNothing(string name, string value, string expected)
    {
        string projectPath = CreateProject();
        string screenPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "Screens", "Menu.gusx");
        string before = File.ReadAllText(screenPath);

        CliTestHelper result = Edit(projectPath,
            $$"""{ "op": "setVariable", "element": "Menu", "name": "{{name}}", "value": {{value}} }""", expectedExitCode: 1);

        result.StandardError.ShouldContain(expected);
        File.ReadAllText(screenPath).ShouldBe(before);
    }

    [Fact]
    public void ClearVariable_ReturnsToTheInheritedPoints()
    {
        string projectPath = CreateProject();
        string screenPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "Screens", "Menu.gusx");
        string before = File.ReadAllText(screenPath);
        Edit(projectPath, """{ "op": "setVariable", "element": "Menu", "name": "Arrow.Points", "value": [[0, 0], [64, 0], [9, 9], [0, 0]] }""");

        Edit(projectPath, """{ "op": "clearVariable", "element": "Menu", "name": "Arrow.Points" }""");

        File.ReadAllText(screenPath).ShouldBe(before);
    }

    [Fact]
    public void Describe_ShowsThePointsAsSetVariableTakesThem()
    {
        string projectPath = CreateProject();

        CliTestHelper.Run("describe", projectPath, "Menu", "--instance", "Arrow").StandardOutput
            .ShouldMatch(@"\n  Arrow\.Points +Vector2\[\] = \[\[0,0\],\[32,0\],\[32,32\],\[0,32\],\[0,0\]\] \[Polygon default\]\r?\n");
        Edit(projectPath, """{ "op": "setVariable", "element": "Menu", "name": "Arrow.Points", "value": [[0, 0], [64, 0], [9, 9], [0, 0]] }""");

        string json = CliTestHelper.Run("describe", projectPath, "Menu", "--instance", "Arrow", "--json").StandardOutput;
        JsonElement points = JsonDocument.Parse(json).RootElement.GetProperty("variables").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == "Arrow.Points");
        points.GetProperty("value").GetRawText().Where(letter => !char.IsWhiteSpace(letter)).ShouldBe("[[0,0],[64,0],[9,9],[0,0]]");
        points.GetProperty("source").GetString().ShouldBe("set here");
    }
}
