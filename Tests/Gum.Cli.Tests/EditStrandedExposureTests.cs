using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.Tests.Shared;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// #9447: setting an exposed variable in a category state copies the exposed name onto the state's variable. No
/// <c>gumcli edit</c> operation may leave a copy whose name the default state does not have.
/// </summary>
public class EditStrandedExposureTests : BaseTestClass
{
    // Button exposes Label.Width and sets it in two category states; Fancy inherits that and does the same.
    private const string Scene = """
        { "op": "addComponent", "name": "Button" },
        { "op": "addInstance", "element": "Button", "name": "Label", "type": "Text" },
        { "op": "exposeVariable", "element": "Button", "instance": "Label", "variable": "Width", "name": "LabelWidth" },
        { "op": "addCategory", "element": "Button", "name": "Looks" },
        { "op": "addState", "element": "Button", "category": "Looks", "name": "Pressed" },
        { "op": "addState", "element": "Button", "category": "Looks", "name": "Hover" },
        { "op": "setVariable", "element": "Button", "name": "Label.Width", "value": 11, "category": "Looks", "state": "Pressed" },
        { "op": "setVariable", "element": "Button", "name": "Label.Width", "value": 12, "category": "Looks", "state": "Hover" },
        { "op": "addComponent", "name": "Fancy", "baseType": "Button" },
        { "op": "addCategory", "element": "Fancy", "name": "Moods" },
        { "op": "addState", "element": "Fancy", "category": "Moods", "name": "Happy" },
        { "op": "addState", "element": "Fancy", "category": "Moods", "name": "Sad" },
        { "op": "setVariable", "element": "Fancy", "name": "Label.Width", "value": 13, "category": "Moods", "state": "Happy" },
        { "op": "setVariable", "element": "Fancy", "name": "Label.Width", "value": 14, "category": "Moods", "state": "Sad" },
        { "op": "addComponent", "name": "Other" },
        { "op": "addInstance", "element": "Other", "name": "Label", "type": "Text" }
        """;

    private string CreateScene()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        EditOk(projectPath, Scene);
        Load(projectPath);
        // The copies the operations have to keep right.
        Copies("Button").ShouldBe(new[] { "LabelWidth=11", "LabelWidth=12" });
        Copies("Fancy").ShouldBe(new[] { "LabelWidth=13", "LabelWidth=14" });
        return projectPath;
    }

    private void EditOk(string projectPath, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{ \"version\": 1, \"operations\": [" + operations + "] }");
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, path);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    private static void Load(string projectPath) =>
        ObjectFinder.Self.GumProjectSave = new ProjectLoader().Load(projectPath).Project!;

    private static List<string> Copies(string component, string variable = "Label.Width") =>
        ObjectFinder.Self.GumProjectSave!.GetComponentSave(component)!.Categories
            .SelectMany(category => category.States)
            .SelectMany(state => state.Variables)
            .Where(item => item.Name == variable)
            .Select(item => $"{item.ExposedAsName}={item.Value}")
            .ToList();

    [Theory]
    [InlineData("""{ "op": "renameVariable", "element": "Button", "name": "LabelWidth", "newName": "Wide" }""")]
    [InlineData("""{ "op": "unexposeVariable", "element": "Button", "name": "LabelWidth" }, { "op": "exposeVariable", "element": "Button", "instance": "Label", "variable": "Width", "name": "Wide" }""")]
    [InlineData("""{ "op": "unexposeVariable", "element": "Button", "name": "LabelWidth" }""")]
    [InlineData("""{ "op": "clearVariable", "element": "Button", "name": "Label.Width" }""")]
    [InlineData("""{ "op": "clearVariable", "element": "Button", "name": "Label.Width", "category": "Looks", "state": "Hover" }""")]
    [InlineData("""{ "op": "addState", "element": "Button", "category": "Looks", "name": "Third" }""")]
    [InlineData("""{ "op": "addCategory", "element": "Button", "name": "Sizes" }, { "op": "moveState", "element": "Button", "category": "Looks", "name": "Hover", "toCategory": "Sizes" }""")]
    [InlineData("""{ "op": "removeState", "element": "Button", "category": "Looks", "name": "Hover" }""")]
    [InlineData("""{ "op": "removeInstance", "element": "Button", "name": "Label" }""")]
    [InlineData("""{ "op": "renameInstance", "element": "Button", "name": "Label", "newName": "Title" }""")]
    [InlineData("""{ "op": "setBaseType", "element": "Button", "instance": "Label", "baseType": "Container" }""")]
    [InlineData("""{ "op": "setBaseType", "element": "Fancy", "baseType": "Container" }""")]
    [InlineData("""{ "op": "setBaseType", "element": "Fancy", "baseType": "Other" }""")]
    [InlineData("""{ "op": "duplicateComponent", "name": "Button", "newName": "Button2" }""")]
    [InlineData("""{ "op": "duplicateComponent", "name": "Fancy", "newName": "Fancy2" }""")]
    [InlineData("""{ "op": "extractToComponent", "element": "Button", "instance": "Label", "name": "Extracted", "replace": true }""")]
    public void Edit_Operation_LeavesNoStrandedExposure(string operations)
    {
        string projectPath = CreateScene();

        EditOk(projectPath, operations);

        Load(projectPath);
        StrandedExposures.ShouldBeNone(operations);
    }

    [Fact]
    public void Edit_RenameVariable_UpdatesTheCopies_AndKeepsTheirValues()
    {
        string projectPath = CreateScene();

        EditOk(projectPath, """{ "op": "renameVariable", "element": "Button", "name": "LabelWidth", "newName": "Wide" }""");

        Load(projectPath);
        Copies("Button", "Label.Width").ShouldBe(new[] { "Wide=11", "Wide=12" });
        Copies("Fancy", "Label.Width").ShouldBe(new[] { "Wide=13", "Wide=14" });
    }

    [Fact]
    public void Edit_ExposeAVariableCategoryStatesAlreadySet_LeavesNoStrandedExposure()
    {
        string projectPath = CreateScene();
        EditOk(projectPath, """
            { "op": "setVariable", "element": "Button", "name": "Label.Height", "value": 5, "category": "Looks", "state": "Pressed" },
            { "op": "exposeVariable", "element": "Button", "instance": "Label", "variable": "Height", "name": "LabelHeight" },
            { "op": "setVariable", "element": "Button", "name": "Label.Height", "value": 6, "category": "Looks", "state": "Hover" }
            """);

        Load(projectPath);
        StrandedExposures.ShouldBeNone("exposing after a category state set the variable");
    }

    [Fact]
    public void Edit_SetInACategoryStateAfterUnexpose_LeavesNoStrandedExposure()
    {
        string projectPath = CreateScene();
        EditOk(projectPath, """
            { "op": "unexposeVariable", "element": "Button", "name": "LabelWidth" },
            { "op": "setVariable", "element": "Button", "name": "Label.Width", "value": 6, "category": "Looks", "state": "Hover" },
            { "op": "addScreen", "name": "Menu" }
            """);

        Load(projectPath);
        StrandedExposures.ShouldBeNone("setting after un-expose");
    }
}
