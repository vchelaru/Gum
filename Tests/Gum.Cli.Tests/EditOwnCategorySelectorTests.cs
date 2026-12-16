using Gum.DataTypes;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>setVariable</c> refuses a category's own selector in one of that category's states, which is circular (GUM0003).
/// </summary>
public class EditOwnCategorySelectorTests : BaseTestClass
{
    [Fact]
    public void SetVariable_CategorysOwnSelectorInItsOwnState_IsRefusedAndChangesNothing()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        CliTestHelper setup = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Hud" },
              { "op": "addCategory", "element": "Hud", "name": "Size" },
              { "op": "addState", "element": "Hud", "category": "Size", "name": "Small" },
              { "op": "addState", "element": "Hud", "category": "Size", "name": "Large" }
            ] }
            """);
        setup.ExitCode.ShouldBe(0, setup.StandardOutput + setup.StandardError);

        CliTestHelper result = Edit(projectPath, """
            { "version": 1, "operations": [
              { "op": "setVariable", "element": "Hud", "category": "Size", "state": "Large", "name": "SizeState", "value": "Small" }
            ] }
            """);

        result.ExitCode.ShouldNotBe(0);
        (result.StandardOutput + result.StandardError).ShouldContain("SizeState");
        ComponentSave hud = new ProjectLoader().Load(projectPath).Project!.Components.Single(item => item.Name == "Hud");
        hud.Categories.Single().States.ShouldAllBe(state => state.GetVariableSave("SizeState") == null);
    }

    private CliTestHelper Edit(string projectPath, string json)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, json);
        return CliTestHelper.Run("edit", projectPath, path);
    }
}
