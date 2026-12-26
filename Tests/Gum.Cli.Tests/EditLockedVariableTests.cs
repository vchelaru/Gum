using Gum.DataTypes;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>setVariable refuses what the Variables tab shows read-only, and names what sets it (#9534).</summary>
public class EditLockedVariableTests : BaseTestClass
{
    [Fact]
    public void SetVariable_OfAValueALineSets_FailsAndNamesTheLine()
    {
        string project = CreateProject();

        CliTestHelper result = Edit(project, """{ "op": "setVariable", "element": "Menu", "name": "Quit.Width", "value": 5 }""");

        result.ExitCode.ShouldNotBe(0);
        string output = result.StandardOutput + result.StandardError;
        output.ShouldContain("\"Quit.Width\" can't be set");
        output.ShouldContain("Width = Play.Width");
        Value(project, "Quit.Width").ShouldBe(300f);
    }

    [Fact]
    public void SetVariable_OfAValueALineOfTheInstancesComponentSets_Fails()
    {
        string project = CreateProject();
        Edit(project, """
            { "op": "addComponent", "name": "Icon" },
            { "op": "setVariableReferences", "element": "Icon", "lines": [ "Width = Height" ] },
            { "op": "addInstance", "element": "Menu", "name": "One", "type": "Icon" }
            """).ExitCode.ShouldBe(0);

        CliTestHelper result = Edit(project, """{ "op": "setVariable", "element": "Menu", "name": "One.Width", "value": 5 }""");

        result.ExitCode.ShouldNotBe(0);
        (result.StandardOutput + result.StandardError).ShouldContain("\"Width = Height\" on \"Icon\"");
    }

    // The Default state's line locks the value in a category state too, until that state has a line of its own.
    [Fact]
    public void SetVariable_InACategoryState_OfAValueDefaultsLineSets_Fails_AndALineThereWorks()
    {
        string project = CreateProject();
        Edit(project, """
            { "op": "addCategory", "element": "Menu", "name": "Looks" },
            { "op": "addState", "element": "Menu", "category": "Looks", "name": "Big" }
            """).ExitCode.ShouldBe(0);

        CliTestHelper value = Edit(project, """{ "op": "setVariable", "element": "Menu", "category": "Looks", "state": "Big", "name": "Quit.Width", "value": 5 }""");
        CliTestHelper line = Edit(project, """{ "op": "setVariableReferences", "element": "Menu", "instance": "Quit", "category": "Looks", "state": "Big", "lines": [ "Width = Play.Height" ] }""");

        value.ExitCode.ShouldNotBe(0);
        (value.StandardOutput + value.StandardError).ShouldContain("\"Quit.Width\" can't be set: the variable reference \"Width = Play.Width\"");
        line.ExitCode.ShouldBe(0, line.StandardOutput + line.StandardError);
    }

    [Fact]
    public void SetVariable_AfterRemovingItsLineInTheSameEdit_Works()
    {
        string project = CreateProject();

        CliTestHelper result = Edit(project, """
            { "op": "setVariableReferences", "element": "Menu", "instance": "Quit", "lines": [] },
            { "op": "setVariable", "element": "Menu", "name": "Quit.Width", "value": 5 }
            """);

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        Value(project, "Quit.Width").ShouldBe(5f);
    }

    [Fact]
    public void SetVariable_OfAnotherVariableOfTheInstance_Works()
    {
        string project = CreateProject();

        Edit(project, """{ "op": "setVariable", "element": "Menu", "name": "Quit.Height", "value": 5 }""").ExitCode.ShouldBe(0);

        Value(project, "Quit.Height").ShouldBe(5f);
    }

    [Fact]
    public void SetVariable_OnALockedInstance_FailsUntilItIsUnlockedOrSetThroughItsExposedName()
    {
        string project = CreateProject();
        Edit(project, """
            { "op": "exposeVariable", "element": "Menu", "instance": "Play", "variable": "Height", "name": "PlayHeight" },
            { "op": "setInstanceProperty", "element": "Menu", "instance": "Play", "property": "Locked", "value": true }
            """).ExitCode.ShouldBe(0);

        CliTestHelper result = Edit(project, """{ "op": "setVariable", "element": "Menu", "name": "Play.X", "value": 5 }""");

        result.ExitCode.ShouldNotBe(0);
        (result.StandardOutput + result.StandardError).ShouldContain("the instance \"Play\" is locked");
        Edit(project, """{ "op": "setVariable", "element": "Menu", "name": "PlayHeight", "value": 7 }""").ExitCode.ShouldBe(0);
        Value(project, "Play.Height").ShouldBe(7f);
        Edit(project, """
            { "op": "setInstanceProperty", "element": "Menu", "instance": "Play", "property": "Locked", "value": false },
            { "op": "setVariable", "element": "Menu", "name": "Play.X", "value": 5 }
            """).ExitCode.ShouldBe(0);
        Value(project, "Play.X").ShouldBe(5f);
    }

    [Theory]
    [InlineData("""{ "op": "renameInstance", "element": "Box", "name": "Play", "newName": "Start" }""")]
    [InlineData("""{ "op": "setBaseType", "element": "Box", "instance": "Play", "baseType": "Sprite" }""")]
    [InlineData("""{ "op": "setInstanceProperty", "element": "Box", "instance": "Play", "property": "IsSlot", "value": true }""")]
    [InlineData("""{ "op": "setVariableReferences", "element": "Box", "instance": "Play", "lines": [ "X = Y" ] }""")]
    public void AnOperationOnALockedInstance_FailsUntilTheSameEditUnlocksIt(string operation)
    {
        string project = CreateProject();
        Edit(project, """{ "op": "addComponent", "name": "Box" }, { "op": "addInstance", "element": "Box", "name": "Play", "type": "Container" }, { "op": "setInstanceProperty", "element": "Box", "instance": "Play", "property": "Locked", "value": true }""")
            .ExitCode.ShouldBe(0);

        CliTestHelper refused = Edit(project, operation);
        CliTestHelper unlocked = Edit(project,
            """{ "op": "setInstanceProperty", "element": "Box", "instance": "Play", "property": "Locked", "value": false },""" + operation);

        refused.ExitCode.ShouldNotBe(0);
        (refused.StandardOutput + refused.StandardError).ShouldContain("the instance \"Play\" is locked. Set its Locked to false first.");
        unlocked.ExitCode.ShouldBe(0, unlocked.StandardOutput + unlocked.StandardError);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"category\": \"Looks\", \"state\": \"Big\", ")]
    [InlineData("\"category\": \"Looks\", ")]
    public void ClearVariable_OnALockedInstance_FailsUntilTheSameEditUnlocksIt(string place)
    {
        string project = CreateProject();
        Edit(project, """
            { "op": "setVariable", "element": "Menu", "name": "Play.X", "value": 5 },
            { "op": "addCategory", "element": "Menu", "name": "Looks" },
            { "op": "addState", "element": "Menu", "category": "Looks", "name": "Big" },
            { "op": "setVariable", "element": "Menu", "category": "Looks", "state": "Big", "name": "Play.X", "value": 9 },
            { "op": "setInstanceProperty", "element": "Menu", "instance": "Play", "property": "Locked", "value": true }
            """).ExitCode.ShouldBe(0);
        string clear = $$"""{ "op": "clearVariable", "element": "Menu", {{place}}"name": "Play.X" }""";

        CliTestHelper refused = Edit(project, clear);
        CliTestHelper unlocked = Edit(project,
            """{ "op": "setInstanceProperty", "element": "Menu", "instance": "Play", "property": "Locked", "value": false },""" + clear);

        refused.ExitCode.ShouldNotBe(0);
        (refused.StandardOutput + refused.StandardError).ShouldContain("\"Play.X\" can't be cleared: the instance \"Play\" is locked.");
        unlocked.ExitCode.ShouldBe(0, unlocked.StandardOutput + unlocked.StandardError);
    }

    // The behavior's line always picks a ButtonCategory state, and each of them sets Background.Red.
    [Fact]
    public void SetVariable_OfAValueAForcedCategorySets_FailsInDefault_AndWorksInTheCategory()
    {
        string project = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", project, "--template", "empty").ExitCode.ShouldBe(0);
        CliTestHelper.Run("add-forms", project).ExitCode.ShouldBe(0);

        CliTestHelper result = Edit(project,
            """{ "op": "setVariable", "element": "Controls/ButtonStandard", "name": "Background.Red", "value": 5 }""");

        result.ExitCode.ShouldNotBe(0);
        (result.StandardOutput + result.StandardError).ShouldContain("a \"ButtonCategory\" state is always applied on top of this state and sets it. "
            + "Edit it in the \"ButtonCategory\" states of \"Controls/ButtonStandard\": Enabled, Disabled");
        CliTestHelper inCategory = Edit(project, """
            { "op": "setVariable", "element": "Controls/ButtonStandard", "category": "ButtonCategory", "state": "Enabled", "name": "Background.Alpha", "value": 5 }
            """);
        inCategory.ExitCode.ShouldBe(0, inCategory.StandardOutput + inCategory.StandardError);
    }

    private string CreateProject()
    {
        string project = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", project, "--template", "empty").ExitCode.ShouldBe(0);
        CliTestHelper result = Edit(project, """
            { "op": "addScreen", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Play", "type": "Container" },
            { "op": "addInstance", "element": "Menu", "name": "Quit", "type": "Container" },
            { "op": "setVariable", "element": "Menu", "name": "Play.Width", "value": 300 },
            { "op": "setVariableReferences", "element": "Menu", "instance": "Quit", "lines": [ "Width = Play.Width" ] }
            """);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        return project;
    }

    private CliTestHelper Edit(string project, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        return CliTestHelper.Run("edit", project, path);
    }

    private static object? Value(string project, string name) =>
        new ProjectLoader().Load(project).Project!.Screens.Single().DefaultState!.GetValue(name);
}
