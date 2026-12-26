using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary><c>setVariableType</c> converts every stored value, and <c>unexposeVariable</c> can keep them.</summary>
public class EditVariableTypeTests : BaseTestClass
{
    // Hud <- BigHud. Panel exposes its Hud's Score again as Points.
    private const string Scene = """
        { "op": "addComponent", "name": "Hud" },
        { "op": "addVariable", "element": "Hud", "name": "Score", "type": "int", "value": 5 },
        { "op": "addCategory", "element": "Hud", "name": "Mood" },
        { "op": "addState", "element": "Hud", "category": "Mood", "name": "Happy" },
        { "op": "setVariable", "element": "Hud", "category": "Mood", "state": "Happy", "name": "Score", "value": 6 },
        { "op": "addComponent", "name": "BigHud", "baseType": "Hud" },
        { "op": "setVariable", "element": "BigHud", "name": "Score", "value": 7 },
        { "op": "addComponent", "name": "Panel" },
        { "op": "addInstance", "element": "Panel", "name": "Inner", "type": "Hud" },
        { "op": "setVariable", "element": "Panel", "name": "Inner.Score", "value": 8 },
        { "op": "exposeVariable", "element": "Panel", "instance": "Inner", "variable": "Score", "name": "Points" },
        { "op": "addScreen", "name": "Game" },
        { "op": "addInstance", "element": "Game", "name": "Big", "type": "BigHud" },
        { "op": "addInstance", "element": "Game", "name": "Side", "type": "Panel" },
        { "op": "setVariable", "element": "Game", "name": "Big.Score", "value": 9 },
        { "op": "setVariable", "element": "Game", "name": "Side.Points", "value": 10 }
        """;

    private string CreateScene()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, Scene);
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

    private static VariableSave GetVariable(string projectPath, string element, string name, string? category = null)
    {
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        ElementSave owner = ObjectFinder.Self.GetElementSave(element)!;
        StateSave state = category == null ? owner.DefaultState! : owner.Categories.Single(item => item.Name == category).States[0];
        return state.GetVariableSave(name).ShouldNotBeNull($"{element} {name}");
    }

    [Theory]
    [InlineData("float", 5f, 6f, 7f, 8f, 9f, 10f)]
    [InlineData("string", "5", "6", "7", "8", "9", "10")]
    public void SetVariableType_ConvertsEveryStoredValue(string type, params object[] expected)
    {
        string projectPath = CreateScene();

        Edit(projectPath, $$"""{ "op": "setVariableType", "element": "Hud", "name": "Score", "type": "{{type}}" }""");

        VariableSave[] variables =
        {
            GetVariable(projectPath, "Hud", "Score"),
            GetVariable(projectPath, "Hud", "Score", "Mood"),
            GetVariable(projectPath, "BigHud", "Score"),
            GetVariable(projectPath, "Panel", "Inner.Score"),
            GetVariable(projectPath, "Game", "Big.Score"),
            GetVariable(projectPath, "Game", "Side.Points"),
        };
        variables.Select(item => item.Value).ShouldBe(expected);
        variables.Select(item => item.Type).Distinct().ShouldBe(new[] { type });
        CliTestHelper.Run("check", projectPath).ExitCode.ShouldBe(0);
    }

    [Fact]
    public void SetVariableType_BackToTheFirstType_RestoresTheValues()
    {
        string projectPath = CreateScene();

        Edit(projectPath, """
            { "op": "setVariableType", "element": "Hud", "name": "Score", "type": "string" },
            { "op": "setVariableType", "element": "Hud", "name": "Score", "type": "float" },
            { "op": "setVariableType", "element": "Hud", "name": "Score", "type": "int" }
            """);

        GetVariable(projectPath, "Game", "Big.Score").Value.ShouldBe(9);
    }

    [Theory]
    [InlineData("""{ "op": "setVariableType", "element": "Hud", "name": "Score", "type": "int" }""", "already has the type int")]
    [InlineData("""{ "op": "setVariableType", "element": "Hud", "name": "Score", "type": "double" }""", "Use one of: float, int, string, bool")]
    [InlineData("""{ "op": "setVariableType", "element": "Hud", "name": "Width", "type": "int" }""", "has no custom variable named \"Width\"")]
    [InlineData("""
        { "op": "setVariableReferences", "element": "Game", "instance": "Big", "lines": ["Width = Side.Points"] },
        { "op": "setVariableType", "element": "Hud", "name": "Score", "type": "float" }
        """, "Width = Side.Points in Big.VariableReferences")]
    public void SetVariableType_NotAllowed_IsRefusedAndSavesNothing(string operations, string expected)
    {
        string projectPath = CreateScene();

        CliTestHelper result = Edit(projectPath, operations, expectedExitCode: 1);

        result.StandardError.ReplaceLineEndings("\n").ShouldContain(expected);
        VariableSave stored = GetVariable(projectPath, "Game", "Big.Score");
        stored.Type.ShouldBe("int");
        stored.Value.ShouldBe(9);
    }

    [Fact]
    public void SetVariableType_ClearsAndNamesAValueTheNewTypeCannotHold()
    {
        string projectPath = CreateScene();

        CliTestHelper result = Edit(projectPath, """
            { "op": "setVariableType", "element": "Hud", "name": "Score", "type": "float" },
            { "op": "setVariable", "element": "Hud", "category": "Mood", "state": "Happy", "name": "Score", "value": 2.5 },
            { "op": "setVariable", "element": "Game", "name": "Side.Points", "value": 1.5 },
            { "op": "setVariableType", "element": "Hud", "name": "Score", "type": "int" }
            """);

        result.StandardOutput.ShouldContain("Hud [Mood/Happy]: Score was cleared, because 2.5 is not a valid int.");
        result.StandardOutput.ShouldContain("Game: Side.Points was cleared, because 1.5 is not a valid int.");
        GetVariable(projectPath, "Game", "Side.Points").Value.ShouldBeNull();
        GetVariable(projectPath, "Game", "Big.Score").Value.ShouldBe(9);
    }

    // Earlier tool versions left values on another component's exposed name with the old type.
    [Theory]
    [InlineData("int", "5", "float", 5)]
    [InlineData("float", "1.5", "string", 1.5f)]
    [InlineData("bool", "true", "string", true)]
    [InlineData("string", "\"Hi\"", "int", "Hi")]
    public void SetVariableType_KeepsAValueThatAlreadyHasTheNewType(string type, string value, string typeBetween, object expected)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, $$"""
            { "op": "addComponent", "name": "Hud" },
            { "op": "addVariable", "element": "Hud", "name": "Score", "type": "{{type}}" },
            { "op": "addComponent", "name": "Panel" },
            { "op": "addInstance", "element": "Panel", "name": "Inner", "type": "Hud" },
            { "op": "exposeVariable", "element": "Panel", "instance": "Inner", "variable": "Score", "name": "Points" },
            { "op": "addScreen", "name": "Game" },
            { "op": "addInstance", "element": "Game", "name": "Side", "type": "Panel" },
            { "op": "setVariable", "element": "Game", "name": "Side.Points", "value": {{value}} }
            """);
        string gamePath = Path.Combine(Path.GetDirectoryName(projectPath)!, "Screens", "Game.gusx");
        string game = File.ReadAllText(gamePath);
        Edit(projectPath, $$"""{ "op": "setVariableType", "element": "Hud", "name": "Score", "type": "{{typeBetween}}" }""");
        File.WriteAllText(gamePath, game);

        CliTestHelper result = Edit(projectPath, $$"""{ "op": "setVariableType", "element": "Hud", "name": "Score", "type": "{{type}}" }""");

        result.StandardOutput.ShouldNotContain("Side.Points was cleared");
        VariableSave stored = GetVariable(projectPath, "Game", "Side.Points");
        stored.Type.ShouldBe(type);
        stored.Value.ShouldBe(expected);
    }

    [Fact]
    public void UnexposeVariable_KeepValues_LeavesWhatInstancesSetAndExposingAgainBringsItBack()
    {
        string projectPath = CreateScene();

        Edit(projectPath, """{ "op": "unexposeVariable", "element": "Panel", "name": "Points", "keepValues": true }""");

        GetVariable(projectPath, "Panel", "Inner.Score").ExposedAsName.ShouldBeNull();
        GetVariable(projectPath, "Game", "Side.Points").Value.ShouldBe(10);

        Edit(projectPath, """{ "op": "exposeVariable", "element": "Panel", "instance": "Inner", "variable": "Score", "name": "Points" }""");

        CliTestHelper.Run("describe", projectPath, "Game", "--instance", "Side").StandardOutput.ShouldContain("Points");
        GetVariable(projectPath, "Game", "Side.Points").Value.ShouldBe(10);
    }
}
