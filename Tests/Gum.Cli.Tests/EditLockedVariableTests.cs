using Gum.DataTypes;
using Gum.DataTypes.Variables;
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
        string project = CreateFormsProject();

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

    // Panel exposes the button's exposed color again. In a state of another category the value shows once a game applies the state.
    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "BUTTON", "name": "BackRed", "value": 5 }""", "BackRed")]
    [InlineData("""{ "op": "setVariables", "element": "BUTTON", "values": { "BackRed": 5 } }""", "BackRed")]
    [InlineData("""{ "op": "setVariables", "element": "BUTTON", "add": { "BackRed": 5 } }""", "BackRed")]
    [InlineData("""{ "op": "setVariable", "element": "Fancy", "name": "BackRed", "value": 5 }""", "BackRed")]
    [InlineData("""{ "op": "setVariable", "element": "Panel", "name": "PanelRed", "value": 5 }""", "PanelRed")]
    [InlineData("""{ "op": "setVariable", "element": "Menu", "name": "One.PanelRed", "value": 5 }""", "One.PanelRed")]
    [InlineData("""{ "op": "addInstance", "element": "Menu", "name": "Two", "type": "Panel", "values": { "PanelRed": 5 } }""", "Two.PanelRed")]
    [InlineData("""{ "op": "copyInstance", "element": "Menu", "instance": "One", "newName": "Two", "values": { "PanelRed": 5 } }""", "Two.PanelRed")]
    public void AnExposedValueAForcedCategorySets_IsRefused(string operation, string name)
    {
        string project = CreateFormsProject();
        AddExposures(project);

        CliTestHelper result = Edit(project, operation.Replace("BUTTON", Button));

        result.ExitCode.ShouldNotBe(0);
        (result.StandardOutput + result.StandardError).ShouldContain($"\"{name}\" can't be set: a \"ButtonCategory\" state is always applied on top "
            + $"of this state and sets it. Edit it in the \"ButtonCategory\" states of \"{Button}\": Enabled, Disabled");
    }

    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "BUTTON", "name": "BackX", "value": 5 }""")]
    [InlineData("""{ "op": "setVariable", "element": "Panel", "name": "PanelX", "value": 5 }""")]
    [InlineData("""{ "op": "setVariable", "element": "Menu", "name": "One.PanelX", "value": 5 }""")]
    [InlineData("""{ "op": "setVariable", "element": "BUTTON", "category": "Looks", "state": "Big", "name": "BackRed", "value": 5 }""")]
    [InlineData("""{ "op": "setVariable", "element": "Menu", "category": "Looks", "state": "Big", "name": "One.PanelRed", "value": 5 }""")]
    [InlineData("""{ "op": "clearVariable", "element": "Panel", "name": "PanelRed" }""")]
    public void AnExposedValueThatShows_OrIsCleared_IsAccepted(string operation)
    {
        string project = CreateFormsProject();
        AddExposures(project);

        CliTestHelper result = Edit(project, operation.Replace("BUTTON", Button));

        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    // Refusing the button's own IconColor takes nothing away: Default's value never shows, only the state the control picks does.
    [Theory]
    [InlineData("ButtonClose", "Icon")]
    [InlineData("ButtonIcon", "Icon")]
    [InlineData("ButtonStandardIcon", "Icon")]
    [InlineData("ScrollBarButton", "Icon")]
    [InlineData("TreeViewToggle", "IconInstance")]
    public void AnIconColorStoredOnAStockIconButton_NeverShows(string buttonName, string iconName)
    {
        string path = CreateFormsProject();
        GumProjectSave project = new ProjectLoader().Load(path).Project!;
        ComponentSave button = project.Components.Single(item => item.Name == "Controls/" + buttonName);
        string original = Draw(path, button.Name);

        button.DefaultState!.SetValue(iconName + ".ColorCategoryState", "Danger", "ColorCategory");
        project.Save(path, saveElements: true);
        Draw(path, button.Name).ShouldBe(original);

        foreach (StateSave state in button.Categories.Single().States)
        {
            state.SetValue(iconName + ".ColorCategoryState", "Danger", "ColorCategory");
        }
        project.Save(path, saveElements: true);
        Draw(path, button.Name).ShouldNotBe(original);
    }

    private string Draw(string project, string element)
    {
        string picture = Path.Combine(TempDirectory, "Button.png");
        CliTestHelper result = CliTestHelper.Run("screenshot", project, element, "--output", picture, "--backend", "skia");
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        return Convert.ToBase64String(File.ReadAllBytes(picture));
    }

    private void AddExposures(string project)
    {
        CliTestHelper setup = Edit(project, $$"""
            { "op": "exposeVariable", "element": "{{Button}}", "instance": "Background", "variable": "Red", "name": "BackRed" },
            { "op": "exposeVariable", "element": "{{Button}}", "instance": "Background", "variable": "X", "name": "BackX" },
            { "op": "addCategory", "element": "{{Button}}", "name": "Looks" },
            { "op": "addState", "element": "{{Button}}", "category": "Looks", "name": "Big" },
            { "op": "addComponent", "name": "Fancy", "baseType": "{{Button}}" },
            { "op": "addComponent", "name": "Panel" },
            { "op": "addInstance", "element": "Panel", "name": "Inner", "type": "{{Button}}" },
            { "op": "exposeVariable", "element": "Panel", "instance": "Inner", "variable": "BackRed", "name": "PanelRed" },
            { "op": "exposeVariable", "element": "Panel", "instance": "Inner", "variable": "BackX", "name": "PanelX" },
            { "op": "addScreen", "name": "Menu" },
            { "op": "addCategory", "element": "Menu", "name": "Looks" },
            { "op": "addState", "element": "Menu", "category": "Looks", "name": "Big" },
            { "op": "addInstance", "element": "Menu", "name": "One", "type": "Panel" }
            """);
        setup.ExitCode.ShouldBe(0, setup.StandardOutput + setup.StandardError);
    }

    // A value Default stores under such a category never shows, but a new state of the category takes it (#9922).
    [Fact]
    public void ClearVariable_OfADefaultValueAForcedCategorySets_RemovesIt_AndSettingItStaysRefused()
    {
        string project = CreateFormsProject();
        Edit(project, $$"""
            { "op": "setVariable", "element": "{{Button}}", "name": "Background.Alpha", "value": 5 },
            { "op": "setVariable", "element": "{{Button}}", "category": "ButtonCategory", "state": "Enabled", "name": "Background.Alpha", "value": 200 }
            """).ExitCode.ShouldBe(0);
        ButtonValue(project, "Background.Alpha").ShouldBe(5);

        CliTestHelper cleared = Edit(project, $$"""
            { "op": "clearVariable", "element": "{{Button}}", "name": "Background.Alpha" },
            { "op": "addState", "element": "{{Button}}", "category": "ButtonCategory", "name": "Extra" }
            """);
        CliTestHelper set = Edit(project, $$"""{ "op": "setVariable", "element": "{{Button}}", "name": "Background.Alpha", "value": 7 }""");

        cleared.ExitCode.ShouldBe(0, cleared.StandardOutput + cleared.StandardError);
        ButtonValue(project, "Background.Alpha").ShouldBeNull();
        ButtonValue(project, "Background.Alpha", "Extra").ShouldNotBe(5);
        ButtonValue(project, "Background.Alpha", "Enabled").ShouldBe(200);
        set.ExitCode.ShouldNotBe(0);
        (set.StandardOutput + set.StandardError).ShouldContain(
            "\"Background.Alpha\" can't be set: a \"ButtonCategory\" state is always applied on top of this state and sets it.");
    }

    // The category is the button's, and the covered value is stored in the screen that uses it.
    [Fact]
    public void ClearVariable_OfAnInstancesExposedValueItsForcedCategorySets_RemovesIt()
    {
        string project = CreateFormsProject();
        Edit(project, $$"""
            { "op": "exposeVariable", "element": "{{Button}}", "instance": "Background", "variable": "Alpha", "name": "BackAlpha" },
            { "op": "addScreen", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Play", "type": "{{Button}}" },
            { "op": "setVariable", "element": "Menu", "name": "Play.BackAlpha", "value": 5 },
            { "op": "setVariable", "element": "{{Button}}", "category": "ButtonCategory", "state": "Enabled", "name": "Background.Alpha", "value": 200 }
            """).ExitCode.ShouldBe(0);

        CliTestHelper set = Edit(project, """{ "op": "setVariable", "element": "Menu", "name": "Play.BackAlpha", "value": 7 }""");
        CliTestHelper cleared = Edit(project, """{ "op": "clearVariable", "element": "Menu", "name": "Play.BackAlpha" }""");

        set.ExitCode.ShouldNotBe(0);
        cleared.ExitCode.ShouldBe(0, cleared.StandardOutput + cleared.StandardError);
        Value(project, "Play.BackAlpha").ShouldBeNull();
    }

    // A state of the screen's own category must keep the variable, so it takes the default state's value.
    [Fact]
    public void ClearVariable_OfACoveredInstanceValueInTheScreensOwnCategoryState_TakesTheDefaultStatesValue()
    {
        string project = CreateFormsProject();
        const string big = "\"element\": \"Menu\", \"category\": \"Looks\", \"state\": \"Big\", \"name\": \"Play.BackAlpha\"";
        CliTestHelper setup = Edit(project, $$"""
            { "op": "exposeVariable", "element": "{{Button}}", "instance": "Background", "variable": "Alpha", "name": "BackAlpha" },
            { "op": "addScreen", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Play", "type": "{{Button}}" },
            { "op": "addCategory", "element": "Menu", "name": "Looks" },
            { "op": "addState", "element": "Menu", "category": "Looks", "name": "Big" },
            { "op": "setVariable", "element": "Menu", "name": "Play.BackAlpha", "value": 5 },
            { "op": "setVariable", {{big}}, "value": 9 },
            { "op": "setVariable", "element": "{{Button}}", "category": "ButtonCategory", "state": "Enabled", "name": "Background.Alpha", "value": 200 }
            """);
        setup.ExitCode.ShouldBe(0, setup.StandardOutput + setup.StandardError);

        CliTestHelper set = Edit(project, $$"""{ "op": "setVariable", {{big}}, "value": 7 }""");
        CliTestHelper cleared = Edit(project, $$"""{ "op": "clearVariable", {{big}} }""");

        set.ExitCode.ShouldNotBe(0);
        cleared.ExitCode.ShouldBe(0, cleared.StandardOutput + cleared.StandardError);
        new ProjectLoader().Load(project).Project!.Screens.Single().Categories.Single().States.Single()
            .GetValue("Play.BackAlpha").ShouldBe(5);
        Value(project, "Play.BackAlpha").ShouldBe(5);
    }

    // The tool shows this text as one row per parameter, which clears the same way (ForcedCategoryShaderRowScenarioTests).
    [Fact]
    public void ClearVariable_OfCoveredShaderParameters_RemovesThem()
    {
        string project = CreateFormsProject();
        CliTestHelper setup = Edit(project, $$"""
            { "op": "addInstance", "element": "{{Button}}", "name": "Box", "type": "Container" },
            { "op": "setVariable", "element": "{{Button}}", "name": "Box.ShaderParameters", "value": "Thickness=4.0" },
            { "op": "setVariable", "element": "{{Button}}", "category": "ButtonCategory", "state": "Enabled", "name": "Box.ShaderParameters", "value": "Thickness=9.0" }
            """);
        setup.ExitCode.ShouldBe(0, setup.StandardOutput + setup.StandardError);

        CliTestHelper cleared = Edit(project, $$"""{ "op": "clearVariable", "element": "{{Button}}", "name": "Box.ShaderParameters" }""");

        cleared.ExitCode.ShouldBe(0, cleared.StandardOutput + cleared.StandardError);
        ButtonValue(project, "Box.ShaderParameters").ShouldBeNull();
    }

    [Fact]
    public void ClearVariable_OfAValueALineSets_FailsAndNamesTheLine()
    {
        string project = CreateProject();

        CliTestHelper result = Edit(project, """{ "op": "clearVariable", "element": "Menu", "name": "Quit.Width" }""");

        result.ExitCode.ShouldNotBe(0);
        (result.StandardOutput + result.StandardError).ShouldContain(
            "\"Quit.Width\" can't be cleared: the variable reference \"Width = Play.Width\"");
        Value(project, "Quit.Width").ShouldBe(300f);
    }

    private const string Button = "Controls/ButtonStandard";

    private string CreateFormsProject()
    {
        string project = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", project, "--template", "empty").ExitCode.ShouldBe(0);
        CliTestHelper.Run("add-forms", project).ExitCode.ShouldBe(0);
        return project;
    }

    // From Default, or from a state of ButtonCategory.
    private static object? ButtonValue(string project, string name, string? state = null)
    {
        ComponentSave button = new ProjectLoader().Load(project).Project!.Components.Single(item => item.Name == Button);
        return (state == null
            ? button.DefaultState!
            : button.Categories.Single(item => item.Name == "ButtonCategory").States.Single(item => item.Name == state)).GetValue(name);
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
