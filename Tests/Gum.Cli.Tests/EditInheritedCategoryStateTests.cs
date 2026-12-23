using Gum.DataTypes;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>setVariable</c> takes the state of a category an instance's type inherits, inside a component as in a screen,
/// which is what the Variables tab's row offers.
/// </summary>
public class EditInheritedCategoryStateTests : BaseTestClass
{
    [Fact]
    public void SetVariable_InheritedCategoryOnAnInstance_TakesItsStatesOnly_AndNotWhenHidden()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        CliTestHelper setup = Edit(projectPath, """
            { "op": "addComponent", "name": "Toggle" },
            { "op": "addCategory", "element": "Toggle", "name": "Looks" },
            { "op": "addState", "element": "Toggle", "category": "Looks", "name": "Big" },
            { "op": "addComponent", "name": "IconToggle", "baseType": "Toggle" },
            { "op": "addComponent", "name": "LeafToggle", "baseType": "IconToggle" },
            { "op": "addComponent", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Item", "type": "LeafToggle" },
            { "op": "addScreen", "name": "Main" },
            { "op": "addInstance", "element": "Main", "name": "Item", "type": "LeafToggle" }
            """);
        setup.ExitCode.ShouldBe(0, setup.StandardOutput + setup.StandardError);

        foreach (string element in new[] { "Menu", "Main" })
        {
            CliTestHelper unknownState = SetLooks(projectPath, element, "Huge");
            unknownState.ExitCode.ShouldBe(1, unknownState.StandardOutput + unknownState.StandardError);

            CliTestHelper listedState = SetLooks(projectPath, element, "Big");
            listedState.ExitCode.ShouldBe(0, listedState.StandardOutput + listedState.StandardError);
            StoredLooks(projectPath, element).ShouldBe("Big");
        }

        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        project.Components.Single(item => item.Name == "Toggle").VariablesHiddenFromInstances.Add("LooksState");
        project.Save(projectPath, saveElements: true);
        foreach (string element in new[] { "Menu", "Main" })
        {
            CliTestHelper hidden = SetLooks(projectPath, element, "Big");
            hidden.ExitCode.ShouldBe(1, hidden.StandardOutput + hidden.StandardError);
            hidden.StandardError.ShouldContain("\"LooksState\" is hidden from instances of \"LeafToggle\"");
        }
    }

    private static object? StoredLooks(string projectPath, string element) =>
        new ProjectLoader().Load(projectPath).Project!.AllElements.Single(item => item.Name == element)
            .GetDefaultStateOrThrow().GetVariableSave("Item.LooksState")?.Value;

    private CliTestHelper SetLooks(string projectPath, string element, string state) => Edit(projectPath,
        "{ \"op\": \"setVariable\", \"element\": \"" + element + "\", \"name\": \"Item.LooksState\", \"value\": \"" + state + "\" }");

    private CliTestHelper Edit(string projectPath, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{ \"version\": 1, \"operations\": [ " + operations + " ] }");
        return CliTestHelper.Run("edit", projectPath, path);
    }
}
