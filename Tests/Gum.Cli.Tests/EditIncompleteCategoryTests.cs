using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// An op that edits a state in a category sets every variable the category's states are missing, like an edit in
/// the tool does (#9464).
/// </summary>
public class EditIncompleteCategoryTests : BaseTestClass
{
    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "Button", "category": "Looks", "state": "Hover", "name": "X", "value": 30 }""")]
    [InlineData("""{ "op": "clearVariable", "element": "Button", "category": "Looks", "state": "Hover", "name": "Height" }""")]
    [InlineData("""{ "op": "setVariableReferences", "element": "Button", "category": "Looks", "state": "Hover", "lines": [ "Height = Width" ] }""")]
    [InlineData("""{ "op": "addState", "element": "Button", "category": "Looks", "name": "Disabled" }""")]
    public void EditingAState_SetsEveryMissingVariable(string operation)
    {
        string projectPath = CreateProjectWithIncompleteCategory();

        Edit(projectPath, operation);

        foreach (StateSave state in LoadStates(projectPath))
        {
            state.GetVariableSave("Width").ShouldNotBeNull(state.Name).SetsValue.ShouldBeTrue();
            state.GetVariableSave("Height").ShouldNotBeNull(state.Name).SetsValue.ShouldBeTrue();
        }
        LoadStates(projectPath)[0].GetValue("Width").ShouldBe(200f);
        LoadStates(projectPath)[0].GetValue("Height").ShouldBe(20f);
    }

    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "Button", "name": "X", "value": 30 }""")]
    [InlineData("""{ "op": "renameState", "element": "Button", "category": "Looks", "name": "Hover", "newName": "Over" }""")]
    public void AnEditThatChangesNoValueInTheCategory_LeavesItAsItIs(string operation)
    {
        string projectPath = CreateProjectWithIncompleteCategory();

        Edit(projectPath, operation);

        List<StateSave> states = LoadStates(projectPath);
        states[0].Variables.Select(variable => variable.Name).ShouldBe(new[] { "Width" });
        states[1].Variables.Select(variable => variable.Name).ShouldBe(new[] { "Height" });
    }

    [Fact]
    public void RemovingAllLinesOfOneState_KeepsAnEmptyList_InsteadOfTakingTheDefaultStatesLines()
    {
        string projectPath = CreateProjectWithIncompleteCategory();
        Edit(projectPath, """
            { "op": "setVariableReferences", "element": "Button", "lines": [ "Height = Width" ] },
            { "op": "setVariableReferences", "element": "Button", "category": "Looks", "state": "Pressed", "lines": [ "Height = Width" ] }
            """);

        Edit(projectPath, """{ "op": "setVariableReferences", "element": "Button", "category": "Looks", "state": "Hover", "lines": [] }""");

        List<StateSave> states = LoadStates(projectPath);
        states[0].GetVariableListSave("VariableReferences")!.ValueAsIList.Count.ShouldBe(1);
        states[1].GetVariableListSave("VariableReferences").ShouldNotBeNull().ValueAsIList.Count.ShouldBe(0);
    }

    // Looks: Pressed sets only Width, Hover sets only Height, as a file edited by hand can.
    private string CreateProjectWithIncompleteCategory()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, """
            { "op": "addComponent", "name": "Button" },
            { "op": "setVariable", "element": "Button", "name": "Width", "value": 10 },
            { "op": "setVariable", "element": "Button", "name": "Height", "value": 20 },
            { "op": "addCategory", "element": "Button", "name": "Looks" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Pressed" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Hover" }
            """);
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ComponentSave button = project.Components.Single(component => component.Name == "Button");
        List<StateSave> states = button.Categories.Single().States;
        states[0].Variables.Add(new VariableSave { Name = "Width", Type = "float", Value = 200f, SetsValue = true });
        states[1].Variables.Add(new VariableSave { Name = "Height", Type = "float", Value = 50f, SetsValue = true });
        project.Save(projectPath, saveElements: true);
        return projectPath;
    }

    private void Edit(string projectPath, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, path);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    private static List<StateSave> LoadStates(string projectPath) =>
        new ProjectLoader().Load(projectPath).Project!.Components.Single(component => component.Name == "Button").Categories.Single().States;
}
