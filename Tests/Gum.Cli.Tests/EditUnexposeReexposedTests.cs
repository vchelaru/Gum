using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// #9644: a variable that is exposed again on other components follows when its own exposure goes. The tool's result is in
/// UnexposeReexposedScenarioTests (Gum.Avalonia.Tests).
/// </summary>
public class EditUnexposeReexposedTests : BaseTestClass
{
    // Root <- Card <- Fancy. Outer <- OuterDerived <- OuterLeaf expose a Fancy's BoxHeight again, and Top exposes that again.
    private const string Scene = """
        { "op": "addComponent", "name": "Root" },
        { "op": "addInstance", "element": "Root", "name": "Box", "type": "Container" },
        { "op": "exposeVariable", "element": "Root", "instance": "Box", "variable": "Height", "name": "BoxHeight" },
        { "op": "addCategory", "element": "Root", "name": "Looks" },
        { "op": "addState", "element": "Root", "category": "Looks", "name": "Wide" },
        { "op": "addComponent", "name": "Card", "baseType": "Root" },
        { "op": "addComponent", "name": "Fancy", "baseType": "Card" },
        { "op": "addComponent", "name": "Outer" },
        { "op": "addInstance", "element": "Outer", "name": "Inst", "type": "Fancy" },
        { "op": "exposeVariable", "element": "Outer", "instance": "Inst", "variable": "BoxHeight", "name": "CardHeight" },
        { "op": "exposeVariable", "element": "Outer", "instance": "Inst", "variable": "LooksState", "name": "CardLooks" },
        { "op": "addComponent", "name": "OuterDerived", "baseType": "Outer" },
        { "op": "addComponent", "name": "OuterLeaf", "baseType": "OuterDerived" },
        { "op": "setVariable", "element": "OuterLeaf", "name": "CardHeight", "value": 6 },
        { "op": "addComponent", "name": "Top" },
        { "op": "addInstance", "element": "Top", "name": "Mid", "type": "Outer" },
        { "op": "exposeVariable", "element": "Top", "instance": "Mid", "variable": "CardHeight", "name": "TopHeight" },
        { "op": "exposeVariable", "element": "Top", "instance": "Mid", "variable": "CardLooks", "name": "TopLooks" },
        { "op": "addScreen", "name": "Game" },
        { "op": "addInstance", "element": "Game", "name": "C", "type": "Container" },
        { "op": "addInstance", "element": "Game", "name": "O", "type": "Outer" },
        { "op": "addInstance", "element": "Game", "name": "OL", "type": "OuterLeaf" },
        { "op": "addInstance", "element": "Game", "name": "T", "type": "Top" },
        { "op": "addCategory", "element": "Game", "name": "Modes" },
        { "op": "addState", "element": "Game", "category": "Modes", "name": "Paused" },
        { "op": "setVariable", "element": "Game", "name": "O.CardHeight", "value": 47 },
        { "op": "setVariable", "element": "Game", "name": "OL.CardHeight", "value": 48 },
        { "op": "setVariable", "element": "Game", "name": "T.TopHeight", "value": 49 },
        { "op": "setVariable", "element": "Game", "name": "O.CardLooks", "value": "Wide" },
        { "op": "setVariable", "element": "Game", "name": "T.TopLooks", "value": "Wide" },
        { "op": "setVariable", "element": "Game", "name": "T.TopHeight", "value": 50, "category": "Modes", "state": "Paused" }
        """;

    private const string Unexpose = """{ "op": "unexposeVariable", "element": "Root", "name": "BoxHeight" }""";

    private string CreateScene()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        EditOk(projectPath, Scene);
        return projectPath;
    }

    private CliTestHelper Edit(string projectPath, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{ \"version\": 1, \"operations\": [" + operations + "] }");
        return CliTestHelper.Run("edit", projectPath, path);
    }

    private void EditOk(string projectPath, string operations)
    {
        CliTestHelper result = Edit(projectPath, operations);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    private static ElementSave Load(string projectPath, string element)
    {
        ObjectFinder.Self.GumProjectSave = new ProjectLoader().Load(projectPath).Project!;
        return ObjectFinder.Self.GetElementSave(element)!;
    }

    private static Dictionary<string, string> Files(string projectPath) =>
        Directory.GetFiles(Path.GetDirectoryName(projectPath)!, "*", SearchOption.AllDirectories)
            .ToDictionary(file => file, File.ReadAllText);

    private static string[] AllNames(string projectPath) =>
        new[] { "Fancy", "Outer", "OuterDerived", "OuterLeaf", "Top", "Game" }
            .SelectMany(element => Load(projectPath, element).AllStates.SelectMany(state => state.Variables))
            .Select(item => item.Name).ToArray();

    [Theory]
    [InlineData(Unexpose, "Height")]
    [InlineData("""{ "op": "removeCategory", "element": "Root", "name": "Looks" }""", "Looks")]
    public void LosingAnExposedVariable_RemovesWhatIsExposedAgainAndItsValues(string operation, string lost)
    {
        string projectPath = CreateScene();

        EditOk(projectPath, operation);

        string[] names = AllNames(projectPath);
        names.ShouldNotContain(item => item.Contains(lost));
        names.ShouldContain(item => item.Contains(lost == "Height" ? "T.TopLooks" : "T.TopHeight"));
        CliTestHelper.Run("check", projectPath).StandardOutput.ShouldContain("No errors found.");
    }

    [Fact]
    public void Unexpose_WhenALineSetsTheNameItIsExposedAgainUnder_IsRefused()
    {
        string projectPath = CreateScene();
        EditOk(projectPath, """{ "op": "setVariableReferences", "element": "Game", "instance": "T", "lines": ["TopHeight = C.Width"] }""");
        Dictionary<string, string> before = Files(projectPath);

        CliTestHelper result = Edit(projectPath, Unexpose);

        result.ExitCode.ShouldBe(1);
        (result.StandardOutput + result.StandardError).ShouldContain("TopHeight = C.Width");
        Files(projectPath).ShouldBe(before);
    }
}
