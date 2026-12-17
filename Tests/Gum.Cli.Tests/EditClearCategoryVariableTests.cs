using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>clearVariable</c> with a category and no state removes the variable from every state of the category, as the
/// tool's X on a category's variable does (#8767).
/// </summary>
public class EditClearCategoryVariableTests : BaseTestClass
{
    private string CreateHudProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        CliTestHelper setup = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Hud" },
              { "op": "setVariable", "element": "Hud", "name": "Width", "value": 100 },
              { "op": "addCategory", "element": "Hud", "name": "Size" },
              { "op": "addState", "element": "Hud", "category": "Size", "name": "Small" },
              { "op": "addState", "element": "Hud", "category": "Size", "name": "Large" },
              { "op": "setVariable", "element": "Hud", "category": "Size", "state": "Large", "name": "Width", "value": 300 },
              { "op": "addCategory", "element": "Hud", "name": "Look" },
              { "op": "addState", "element": "Hud", "category": "Look", "name": "Wide" },
              { "op": "setVariable", "element": "Hud", "category": "Look", "state": "Wide", "name": "Width", "value": 500 }
            ] }
            """);
        setup.ExitCode.ShouldBe(0, setup.StandardOutput + setup.StandardError);
        return projectPath;
    }

    private CliTestHelper Edit(string projectPath, string json)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, json);
        return CliTestHelper.Run("edit", projectPath, path);
    }

    private static ComponentSave LoadHud(string projectPath) =>
        new ProjectLoader().Load(projectPath).Project!.Components.Single(item => item.Name == "Hud");

    [Fact]
    public void ClearVariable_CategoryWithoutState_RemovesItFromEveryStateOfOnlyThatCategory()
    {
        string projectPath = CreateHudProject();

        CliTestHelper result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "clearVariable", "element": "Hud", "category": "Size", "name": "Width" }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        ComponentSave hud = LoadHud(projectPath);
        StateSaveCategory size = hud.Categories.Single(item => item.Name == "Size");
        size.States.ShouldAllBe(state => state.GetVariableSave("Width") == null);
        hud.Categories.Single(item => item.Name == "Look").States.Single().GetValue("Width").ShouldBe(500f);
        hud.DefaultState.GetValue("Width").ShouldBe(100f);
    }

    [Fact]
    public void ClearVariable_CategoryAndState_StillKeepsTheVariableWithTheDefaultValue()
    {
        string projectPath = CreateHudProject();

        CliTestHelper result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "clearVariable", "element": "Hud", "category": "Size", "state": "Large", "name": "Width" }
            ] }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        StateSaveCategory size = LoadHud(projectPath).Categories.Single(item => item.Name == "Size");
        size.States.Single(item => item.Name == "Large").GetValue("Width").ShouldBe(100f);
        size.States.Single(item => item.Name == "Small").GetValue("Width").ShouldBe(100f);
    }

    [Theory]
    [InlineData("""{ "op": "clearVariable", "element": "Hud", "category": "Nope", "name": "Width" }""", "Nope")]
    [InlineData("""{ "op": "clearVariable", "element": "Hud", "category": "Size", "name": "Height" }""", "\"Size\" does not set \"Height\"")]
    public void ClearVariable_CategoryWithoutState_ThatCannotApply_FailsAndNamesTheProblem(string operation, string expectedInMessage)
    {
        string projectPath = CreateHudProject();

        CliTestHelper result = Edit(projectPath, "{ \"version\": 1, \"operations\": [ " + operation + " ] }");

        result.ExitCode.ShouldBe(1);
        result.StandardError.ShouldContain(expectedInMessage);
        LoadHud(projectPath).Categories.Single(item => item.Name == "Size").States
            .ShouldAllBe(state => state.GetVariableSave("Width") != null);
    }
}
