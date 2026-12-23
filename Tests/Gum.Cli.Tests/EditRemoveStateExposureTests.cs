using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// removeState clears the values that select the state and keeps the exposures of its category's variable. The tool's result is
/// in DeleteStateExposureScenarioTests (Gum.Avalonia.Tests).
/// </summary>
public class EditRemoveStateExposureTests : BaseTestClass
{
    // Outer <- OuterDerived exposes a Root's LooksState, and Top exposes that again. Follower reads what the state sets on T.
    private const string Scene = """
        { "op": "addComponent", "name": "Root" },
        { "op": "addInstance", "element": "Root", "name": "Box", "type": "Container" },
        { "op": "exposeVariable", "element": "Root", "instance": "Box", "variable": "Height", "name": "BoxHeight" },
        { "op": "addCategory", "element": "Root", "name": "Looks" },
        { "op": "addState", "element": "Root", "category": "Looks", "name": "Wide" },
        { "op": "addState", "element": "Root", "category": "Looks", "name": "Small" },
        { "op": "setVariable", "element": "Root", "name": "BoxHeight", "value": 80, "category": "Looks", "state": "Wide" },
        { "op": "addComponent", "name": "Outer" },
        { "op": "addInstance", "element": "Outer", "name": "Inst", "type": "Root" },
        { "op": "exposeVariable", "element": "Outer", "instance": "Inst", "variable": "LooksState", "name": "CardLooks" },
        { "op": "setVariable", "element": "Outer", "name": "CardLooks", "value": "Wide" },
        { "op": "addComponent", "name": "OuterDerived", "baseType": "Outer" },
        { "op": "addComponent", "name": "Top" },
        { "op": "addInstance", "element": "Top", "name": "Mid", "type": "OuterDerived" },
        { "op": "exposeVariable", "element": "Top", "instance": "Mid", "variable": "CardLooks", "name": "TopLooks" },
        { "op": "setVariable", "element": "Top", "name": "TopLooks", "value": "Wide" },
        { "op": "addScreen", "name": "Game" },
        { "op": "addInstance", "element": "Game", "name": "T", "type": "Top" },
        { "op": "addInstance", "element": "Game", "name": "Other", "type": "Top" },
        { "op": "addInstance", "element": "Game", "name": "D", "type": "Root" },
        { "op": "addInstance", "element": "Game", "name": "Follower", "type": "Container" },
        { "op": "setVariable", "element": "Game", "name": "T.TopLooks", "value": "Wide" },
        { "op": "setVariable", "element": "Game", "name": "Other.TopLooks", "value": "Small" },
        { "op": "setVariable", "element": "Game", "name": "D.LooksState", "value": "Wide" },
        { "op": "setVariableReferences", "element": "Game", "instance": "Follower", "lines": ["Width = D.BoxHeight"] }
        """;

    private void EditOk(string projectPath, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{ \"version\": 1, \"operations\": [" + operations + "] }");
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, path);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    [Fact]
    public void RemoveState_ClearsItsValuesAndKeepsTheExposures()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        EditOk(projectPath, Scene);
        DefaultOf("Game").GetValue("Follower.Width").ShouldBe(80f);

        EditOk(projectPath, """{ "op": "removeState", "element": "Root", "category": "Looks", "name": "Wide" }""");

        foreach ((string element, string name, string exposedName) in new[]
            { ("Outer", "Inst.LooksState", "CardLooks"), ("Top", "Mid.CardLooks", "TopLooks") })
        {
            VariableSave exposed = DefaultOf(element).GetVariableSave(name).ShouldNotBeNull(element);
            (exposed.ExposedAsName, exposed.Value, exposed.SetsValue).ShouldBe((exposedName, null, false), element);
        }
        StateSave game = DefaultOf("Game");
        game.Variables.ShouldNotContain(item => item.Name == "T.TopLooks" || item.Name == "D.LooksState");
        game.GetValue("Other.TopLooks").ShouldBe("Small");
        game.GetValue("Follower.Width").ShouldBe(150f);
        CliTestHelper.Run("check", projectPath).StandardOutput.ShouldContain("No errors found.");

        StateSave DefaultOf(string element)
        {
            ObjectFinder.Self.GumProjectSave = new ProjectLoader().Load(projectPath).Project!;
            return ObjectFinder.Self.GetElementSave(element)!.GetDefaultStateOrThrow();
        }
    }
}
