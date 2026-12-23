using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// An op that sets a value in a category's state, or adds a state, sets every variable the category's states are
/// missing, like an edit in the tool does. A removal, a reset or a rename sets none (#9464).
/// </summary>
public class EditIncompleteCategoryTests : BaseTestClass
{
    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "Button", "category": "Looks", "state": "Hover", "name": "X", "value": 30 }""")]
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
    [InlineData("""{ "op": "clearVariable", "element": "Button", "category": "Looks", "state": "Hover", "name": "Height" }""")]
    [InlineData("""{ "op": "addAnimation", "element": "Button", "name": "Blink" }""")]
    public void AnEditThatChangesNoValueInTheCategory_LeavesItAsItIs(string operation)
    {
        string projectPath = CreateProjectWithIncompleteCategory();

        Edit(projectPath, operation);

        List<StateSave> states = LoadStates(projectPath);
        states[0].Variables.Select(variable => variable.Name).ShouldBe(new[] { "Width" });
        states[1].Variables.Select(variable => variable.Name).ShouldBe(new[] { "Height" });
    }

    [Fact]
    public void RemovingAllLinesOfOneState_EmptiesOnlyThatList()
    {
        string projectPath = CreateProjectWithIncompleteCategory();
        Edit(projectPath, """
            { "op": "setVariableReferences", "element": "Button", "lines": [ "Height = Width" ] },
            { "op": "setVariableReferences", "element": "Button", "category": "Looks", "state": "Pressed", "lines": [ "X = Width" ] }
            """);
        LoadStates(projectPath)[1].GetVariableListSave("VariableReferences").ShouldNotBeNull();

        Edit(projectPath, """{ "op": "setVariableReferences", "element": "Button", "category": "Looks", "state": "Hover", "lines": [] }""");

        List<StateSave> states = LoadStates(projectPath);
        states[0].GetVariableListSave("VariableReferences")!.ValueAsIList.ShouldBe(new[] { "X = Width", "Height = Width" });
        states[1].GetVariableListSave("VariableReferences").ShouldNotBeNull().ValueAsIList.Count.ShouldBe(0);
    }

    // Pressed's line gives Hover the Default state's line, which writes a Height no state stored until now. Wide has
    // its own Height line but was never evaluated, and Bare shows what the Default state's line gives with its Width.
    [Theory]
    [InlineData("", "Height")]
    [InlineData("Box.", "Height")]
    [InlineData("", "Color")]
    public void FilledReferenceLines_StoreTheValuesTheyGive_InEveryState(string prefix, string property)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        string instance = prefix == "" ? "" : "\"instance\": \"Box\", ";
        string source = property == "Color" ? "Source.Red" : prefix + "Width";
        string written = property == "Color" ? "Red" : prefix + "Height";
        string line = property == "Color" ? "Color = Source.Color" : $"Height = {prefix}Width";
        Edit(projectPath, $$"""
            { "op": "addComponent", "name": "Button", "baseType": "Text" },
            { "op": "addInstance", "element": "Button", "name": "Box", "type": "Container" },
            { "op": "addInstance", "element": "Button", "name": "Source", "type": "Text" },
            { "op": "setVariable", "element": "Button", "name": "{{source}}", "value": 10 },
            { "op": "setVariableReferences", "element": "Button", {{instance}}"lines": [ "{{line}}" ] },
            { "op": "addCategory", "element": "Button", "name": "Looks" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Pressed" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Hover" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Wide" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Bare" }
            """);
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        List<StateSave> states = project.Components.Single(component => component.Name == "Button").Categories.Single().States;
        string type = property == "Color" ? "int" : "float";
        object[] sources = property == "Color" ? new object[] { 10, 20, 30, 40 } : new object[] { 10f, 200f, 300f, 400f };
        for (int i = 0; i < states.Count; i++)
        {
            states[i].Variables.Add(new VariableSave { Name = source, Type = type, Value = sources[i], SetsValue = true });
        }
        string listName = prefix + "VariableReferences";
        states[2].VariableLists.Add(new VariableListSave<string> { Name = listName, Type = "string", Value = new List<string> { line } });
        states[3].VariableLists.Add(new VariableListSave<string> { Name = listName, Type = "string" });
        project.Save(projectPath, saveElements: true);

        Edit(projectPath, $$"""{ "op": "setVariableReferences", "element": "Button", {{instance}}"category": "Looks", "state": "Pressed", "lines": [ "Y = {{prefix}}X" ] }""");

        LoadStates(projectPath).Select(state => state.GetVariableSave(written)?.Value).ShouldBe(sources);
        CliTestHelper check = CliTestHelper.Run("check-references", projectPath);
        check.ExitCode.ShouldBe(0, check.StandardOutput);

        Edit(projectPath, """{ "op": "addState", "element": "Button", "category": "Looks", "name": "Disabled" }""");
        LoadStates(projectPath)[4].GetVariableSave(written).ShouldNotBeNull().Value.ShouldBe(sources[0]);
        CliTestHelper.Run("check-references", projectPath).ExitCode.ShouldBe(0);
    }

    // Fresh follows the style through the Default state's line until Pressed sets the color. The fill then stores the
    // color in Fresh, and with it the line. Hover stored a color and its line was cleared, so it gets none.
    [Theory]
    [InlineData("")]
    [InlineData("Caption.")]
    public void AStateGivenAValueByAFill_KeepsFollowingTheDefaultStatesLine(string prefix)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        string instance = prefix == "" ? "" : "\"instance\": \"Caption\", ";
        Edit(projectPath, $$"""
            { "op": "addComponent", "name": "Styles" },
            { "op": "addInstance", "element": "Styles", "name": "Primary", "type": "Text" },
            { "op": "addInstance", "element": "Styles", "name": "Dark", "type": "Text" },
            { "op": "addComponent", "name": "Button", "baseType": "Text" },
            { "op": "addInstance", "element": "Button", "name": "Caption", "type": "Text" },
            { "op": "setVariableReferences", "element": "Button", {{instance}}"lines": [ "Color = Components/Styles.Primary.Color" ] },
            { "op": "addCategory", "element": "Button", "name": "Looks" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Pressed" },
            { "op": "setVariableReferences", "element": "Button", {{instance}}"category": "Looks", "state": "Pressed", "lines": [ "X = Y" ] },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Fresh" }
            """);
        // Hover is added last so that nothing of its own reaches the other states before Pressed's edit.
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ComponentSave button = project.Components.Single(component => component.Name == "Button");
        StateSave hover = new StateSave { Name = "Hover", ParentContainer = button };
        foreach (string channel in new[] { "Red", "Green", "Blue" })
        {
            hover.SetValue(prefix + channel, 5, "int");
        }
        hover.VariableLists.Add(new VariableListSave<string> { Name = prefix + "VariableReferences", Type = "string", Value = new List<string> { "Color = Components/Styles.Dark.Color" } });
        button.Categories.Single().States.Add(hover);
        project.Save(projectPath, saveElements: true);
        Edit(projectPath, $$"""{ "op": "setVariableReferences", "element": "Button", {{instance}}"category": "Looks", "state": "Hover", "lines": [] }""");
        LoadStates(projectPath)[1].GetVariableSave(prefix + "Red").ShouldBeNull();

        Edit(projectPath, $$"""{ "op": "setVariableReferences", "element": "Button", {{instance}}"category": "Looks", "state": "Pressed", "lines": [ "Color = Components/Styles.Dark.Color" ] }""");
        Edit(projectPath, """{ "op": "setVariable", "element": "Styles", "name": "Primary.Red", "value": 77 }""");

        List<StateSave> states = LoadStates(projectPath);
        states[1].GetVariableSave(prefix + "Red").ShouldNotBeNull().Value.ShouldBe(77);
        states[1].GetVariableListSave(prefix + "VariableReferences").ShouldNotBeNull().ValueAsIList
            .ShouldBe(new[] { "Color = Components/Styles.Primary.Color" });
        states[0].GetVariableSave(prefix + "Red").ShouldNotBeNull().Value.ShouldNotBe(77);
        states[2].GetVariableSave(prefix + "Red").ShouldNotBeNull().Value.ShouldBe(5);
        states[2].GetVariableListSave(prefix + "VariableReferences").ShouldNotBeNull().ValueAsIList.Count.ShouldBe(0);
        CliTestHelper.Run("check-references", projectPath).ExitCode.ShouldBe(0);
    }

    // The line that drives Caption is in Label, its type. Normal keeps following it when Big gets a line of its own. A
    // plain value in Big is stored in every state, and Normal gets Label's line with it, so it follows too (#9534).
    [Theory]
    [InlineData("Components/Styles.Strong.Height", "Styles", "Strong.Height", true)]
    [InlineData("Width", "Label", "Width", true)]
    [InlineData("Components/Styles.Strong.Height", "Styles", "Strong.Height", false)]
    public void AStateThatFollowsALineOfTheInstancesType_IsFilledOnlyForAPlainValue(string typeSource, string sourceElement, string sourceName, bool bigGetsALine)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        string SetSource(int value) => $$"""{ "op": "setVariable", "element": "{{sourceElement}}", "name": "{{sourceName}}", "value": {{value}} }""";
        Edit(projectPath, $$"""
            { "op": "addComponent", "name": "Styles" },
            { "op": "addInstance", "element": "Styles", "name": "Strong", "type": "Container" },
            { "op": "addComponent", "name": "Label" },
            {{SetSource(18)}},
            { "op": "setVariableReferences", "element": "Label", "lines": [ "Height = {{typeSource}}" ] },
            { "op": "addComponent", "name": "Button" },
            { "op": "addInstance", "element": "Button", "name": "Caption", "type": "Label" },
            { "op": "addCategory", "element": "Button", "name": "Looks" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Normal" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Big" }
            """);

        Edit(projectPath, bigGetsALine
            ? """{ "op": "setVariableReferences", "element": "Button", "instance": "Caption", "category": "Looks", "state": "Big", "lines": [ "Height = 15 * 2" ] }"""
            : """{ "op": "setVariable", "element": "Button", "category": "Looks", "state": "Big", "name": "Caption.Height", "value": 30 }""");

        foreach (int value in new[] { 18, 77, 99 })
        {
            Edit(projectPath, SetSource(value));
            List<StateSave> states = LoadStates(projectPath);
            states[0].GetVariableSave("Caption.Height")?.Value.ShouldBe(bigGetsALine ? null : (float)value);
            (states[0].GetVariableSave("Caption.Height") == null).ShouldBe(bigGetsALine);
            states[1].GetVariableSave("Caption.Height").ShouldNotBeNull().Value.ShouldBe(30f);
        }
        CliTestHelper.Run("check-references", projectPath).ExitCode.ShouldBe(0);
    }

    // Big's edit gave Normal Label's lines. A value set in Normal afterwards still wins, and the lines of the other
    // variables stay.
    [Fact]
    public void AValueSetInAState_ReplacesTheLineAFillGaveIt()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, """
            { "op": "addComponent", "name": "Styles", "baseType": "Text" },
            { "op": "addComponent", "name": "Label", "baseType": "Text" },
            { "op": "setVariableReferences", "element": "Label", "lines": [ "Color = Components/Styles.Color", "Height = Components/Styles.Height" ] },
            { "op": "addComponent", "name": "Button" },
            { "op": "addInstance", "element": "Button", "name": "Caption", "type": "Label" },
            { "op": "addCategory", "element": "Button", "name": "Looks" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Normal" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Big" },
            { "op": "setVariable", "element": "Button", "category": "Looks", "state": "Big", "name": "Caption.Height", "value": 30 },
            { "op": "setVariable", "element": "Button", "category": "Looks", "state": "Big", "name": "Caption.Red", "value": 3 }
            """);
        LoadStates(projectPath)[0].GetVariableListSave("Caption.VariableReferences").ShouldNotBeNull().ValueAsIList
            .ShouldBe(new[] { "Height = Components/Styles.Height", "Color = Components/Styles.Color" });

        Edit(projectPath, """
            { "op": "setVariable", "element": "Button", "category": "Looks", "state": "Normal", "name": "Caption.Height", "value": 40 },
            { "op": "setVariable", "element": "Button", "category": "Looks", "state": "Normal", "name": "Caption.Red", "value": 4 },
            { "op": "setVariable", "element": "Styles", "name": "Height", "value": 77 },
            { "op": "setVariable", "element": "Styles", "name": "Red", "value": 77 },
            { "op": "setVariable", "element": "Styles", "name": "Green", "value": 77 }
            """);

        StateSave normal = LoadStates(projectPath)[0];
        normal.GetValue("Caption.Height").ShouldBe(40f);
        normal.GetValue("Caption.Red").ShouldBe(4);
        normal.GetValue("Caption.Green").ShouldBe(77);
        normal.GetVariableListSave("Caption.VariableReferences").ShouldNotBeNull().ValueAsIList
            .ShouldBe(new[] { "Green = Components/Styles.Green", "Blue = Components/Styles.Blue" });
        CliTestHelper.Run("check-references", projectPath).ExitCode.ShouldBe(0);
    }

    // Normal shows Caption in the Tall state of its type, not as the type's default state has it.
    [Theory]
    [InlineData("\"op\": \"setVariableReferences\", \"instance\": \"Caption\", \"lines\": [ \"Height = 15 * 2\" ]", "Height", 44f)]
    [InlineData("\"op\": \"setVariable\", \"name\": \"Caption.Height\", \"value\": 30", "Height", 44f)]
    [InlineData("\"op\": \"setVariableReferences\", \"instance\": \"Caption\", \"lines\": [ \"Color = Source.Color\" ]", "Red", 5)]
    [InlineData("\"op\": \"setVariableReferences\", \"instance\": \"Caption\", \"lines\": [ \"Width = 15 * 2\" ]", "Width", null)]
    public void AStateThatSelectsAStateOfTheInstancesType_IsFilledWithTheValueItShows(string bigEdit, string variable, object? expected)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, """
            { "op": "addComponent", "name": "Label", "baseType": "Text" },
            { "op": "setVariable", "element": "Label", "name": "Height", "value": 150 },
            { "op": "addCategory", "element": "Label", "name": "Style" },
            { "op": "addState", "element": "Label", "category": "Style", "name": "Plain" },
            { "op": "addState", "element": "Label", "category": "Style", "name": "Tall" },
            { "op": "setVariable", "element": "Label", "category": "Style", "state": "Tall", "name": "Height", "value": 44 },
            { "op": "setVariable", "element": "Label", "category": "Style", "state": "Tall", "name": "Red", "value": 5 },
            { "op": "setVariableReferences", "element": "Label", "category": "Style", "state": "Tall", "lines": [ "Width = Y" ] },
            { "op": "addComponent", "name": "Button" },
            { "op": "addInstance", "element": "Button", "name": "Caption", "type": "Label" },
            { "op": "addInstance", "element": "Button", "name": "Source", "type": "Text" },
            { "op": "addCategory", "element": "Button", "name": "Looks" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Normal" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Big" },
            { "op": "setVariable", "element": "Button", "category": "Looks", "state": "Normal", "name": "Caption.StyleState", "value": "Tall" }
            """);
        // A selector without a value gets the first state, so that Big resets what Normal selects.
        LoadStates(projectPath)[1].GetValue("Caption.StyleState").ShouldBe("Plain");

        Edit(projectPath, $$"""{ {{bigEdit}}, "element": "Button", "category": "Looks", "state": "Big" }""");

        StateSave normal = LoadStates(projectPath)[0];
        // Width follows a line of the Tall state, so nothing is stored for it.
        normal.GetVariableSave("Caption." + variable)?.Value.ShouldBe(expected);
        (normal.GetVariableSave("Caption." + variable) == null).ShouldBe(expected == null);
        CliTestHelper.Run("check-references", projectPath).ExitCode.ShouldBe(0);
    }

    // A's own selector is applied after the Default state's plain value, so it wins.
    [Fact]
    public void AStatesOwnTypeState_BeatsTheDefaultStatesPlainValue_InAFill()
    {
        string projectPath = CreateProjectWithSelectors("One.StyleState", "Icon", """
            { "op": "setVariable", "element": "Host", "name": "One.Height", "value": 50 }
            """);

        Edit(projectPath, """{ "op": "setVariable", "element": "Host", "category": "Looks", "state": "B", "name": "One.Height", "value": 33 }""");

        LoadHostStates(projectPath).Select(state => state.GetValue("One.Height")).ShouldBe(new object?[] { 64f, 33f });
    }

    // Without the second selector, a state keeps what the previously applied state selected.
    // The tool does the same (IncompleteCategoryScenarioTests.AddingAState_FillsEveryUnsetSelectorOfAnInstance).
    [Fact]
    public void AddState_FillsEveryUnsetSelectorOfAnInstance()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, """
            { "op": "addComponent", "name": "Leaf" },
            { "op": "addCategory", "element": "Leaf", "name": "Mode" },
            { "op": "addState", "element": "Leaf", "category": "Mode", "name": "Bright" },
            { "op": "addState", "element": "Leaf", "category": "Mode", "name": "Dim" },
            { "op": "addCategory", "element": "Leaf", "name": "Style" },
            { "op": "addState", "element": "Leaf", "category": "Style", "name": "On" },
            { "op": "addState", "element": "Leaf", "category": "Style", "name": "Off" },
            { "op": "addComponent", "name": "Host" },
            { "op": "addInstance", "element": "Host", "name": "Two", "type": "Leaf" },
            { "op": "addCategory", "element": "Host", "name": "Looks" },
            { "op": "addState", "element": "Host", "category": "Looks", "name": "A" },
            { "op": "addState", "element": "Host", "category": "Looks", "name": "B" }
            """);
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        StateSave b = project.Components.Single(component => component.Name == "Host").Categories.Single().States[1];
        b.SetValue("Two.ModeState", "Dim", "Mode");
        b.SetValue("Two.StyleState", "Off", "Style");
        project.Save(projectPath, saveElements: true);

        Edit(projectPath, """{ "op": "addState", "element": "Host", "category": "Looks", "name": "C" }""");

        List<StateSave> states = LoadHostStates(projectPath);
        states.Select(state => state.GetVariableSave("Two.ModeState")?.Value).ShouldBe(new object?[] { "Bright", "Dim", "Bright" });
        states.Select(state => state.GetVariableSave("Two.StyleState")?.Value).ShouldBe(new object?[] { "On", "Off", "On" });
    }

    // Low selects a state of the instance inside Mid, which beats the value Host's Default state gives InnerHeight.
    // The tool does the same (IncompleteCategoryScenarioTests.ASelectorSetByAnEdit_ShowsItsInnerValue_WhenASiblingSetsTheVariable).
    [Theory]
    [InlineData("A", "B")]
    [InlineData("B", "A")]
    public void ASelectorSetByAnEdit_ShowsItsInnerValue_WhenASiblingSetsTheVariable(string editedState, string sibling)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, """
            { "op": "addComponent", "name": "Leaf" },
            { "op": "addCategory", "element": "Leaf", "name": "Style" },
            { "op": "addState", "element": "Leaf", "category": "Style", "name": "Off" },
            { "op": "setVariable", "element": "Leaf", "category": "Style", "state": "Off", "name": "Height", "value": 158 },
            { "op": "addComponent", "name": "Mid" },
            { "op": "addInstance", "element": "Mid", "name": "Inner", "type": "Leaf" },
            { "op": "exposeVariable", "element": "Mid", "instance": "Inner", "variable": "Height", "name": "InnerHeight" },
            { "op": "addCategory", "element": "Mid", "name": "Tone" },
            { "op": "addState", "element": "Mid", "category": "Tone", "name": "On" },
            { "op": "addState", "element": "Mid", "category": "Tone", "name": "Low" },
            { "op": "setVariable", "element": "Mid", "category": "Tone", "state": "Low", "name": "Inner.StyleState", "value": "Off" },
            { "op": "addComponent", "name": "Host" },
            { "op": "addInstance", "element": "Host", "name": "One", "type": "Mid" },
            { "op": "setVariable", "element": "Host", "name": "One.InnerHeight", "value": 484 },
            { "op": "addCategory", "element": "Host", "name": "Looks" },
            { "op": "addState", "element": "Host", "category": "Looks", "name": "A" },
            { "op": "addState", "element": "Host", "category": "Looks", "name": "B" }
            """);
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        project.Components.Single(component => component.Name == "Host").Categories.Single().States
            .Single(state => state.Name == sibling).SetValue("One.InnerHeight", 970f, "float");
        project.Save(projectPath, saveElements: true);

        Edit(projectPath, $$"""{ "op": "setVariable", "element": "Host", "category": "Looks", "state": "{{editedState}}", "name": "One.ToneState", "value": "Low" }""");

        List<StateSave> states = LoadHostStates(projectPath);
        states.Single(state => state.Name == editedState).GetVariableSave("One.InnerHeight").ShouldNotBeNull().Value.ShouldBe(158f);
        states.Single(state => state.Name == sibling).GetVariableSave("One.InnerHeight").ShouldNotBeNull().Value.ShouldBe(970f);
    }

    // B gets a copy of the Default state's selector, which on its own would beat the plain value B showed until then.
    // The tool does the same (IncompleteCategoryScenarioTests.AFilledSelector_KeepsTheValuesTheStateShows).
    [Theory]
    [InlineData("A", "X", "5", 439f)]
    [InlineData("B", "X", "5", 439f)]
    [InlineData("B", "Two.ModeState", "\"Dim\"", 372f)]
    public void AFilledSelector_KeepsTheValuesTheStateShows(string editedState, string variable, string value, float expectedWidth)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        string defaultWidth = variable == "X" ? """{ "op": "setVariable", "element": "Host", "name": "Two.Width", "value": 439 },""" : "";
        Edit(projectPath, $$"""
            { "op": "addComponent", "name": "Leaf" },
            { "op": "addCategory", "element": "Leaf", "name": "Mode" },
            { "op": "addState", "element": "Leaf", "category": "Mode", "name": "Bright" },
            { "op": "addState", "element": "Leaf", "category": "Mode", "name": "Dim" },
            { "op": "setVariable", "element": "Leaf", "category": "Mode", "state": "Dim", "name": "Width", "value": 372 },
            { "op": "addCategory", "element": "Leaf", "name": "Style" },
            { "op": "addState", "element": "Leaf", "category": "Style", "name": "Off" },
            { "op": "addState", "element": "Leaf", "category": "Style", "name": "On" },
            { "op": "setVariable", "element": "Leaf", "category": "Style", "state": "On", "name": "Width", "value": 349 },
            { "op": "addComponent", "name": "Host" },
            { "op": "addInstance", "element": "Host", "name": "Two", "type": "Leaf" },
            {{defaultWidth}}
            { "op": "setVariable", "element": "Host", "name": "Two.StyleState", "value": "On" },
            { "op": "addCategory", "element": "Host", "name": "Looks" },
            { "op": "addState", "element": "Host", "category": "Looks", "name": "A" },
            { "op": "addState", "element": "Host", "category": "Looks", "name": "B" }
            """);
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        project.Components.Single(component => component.Name == "Host").Categories.Single().States[0].SetValue("Two.StyleState", "Off", "Style");
        project.Save(projectPath, saveElements: true);

        Edit(projectPath, $$"""{ "op": "setVariable", "element": "Host", "category": "Looks", "state": "{{editedState}}", "name": "{{variable}}", "value": {{value}} }""");

        StateSave b = LoadHostStates(projectPath)[1];
        b.GetVariableSave("Two.StyleState").ShouldNotBeNull().Value.ShouldBe("On");
        b.GetVariableSave("Two.Width").ShouldNotBeNull().Value.ShouldBe(expectedWidth);
    }

    // Mid exposes its icon's selector: the icon's Big state sets the icon's Height, not Mid's.
    [Fact]
    public void AnExposedSelectorOfAnInnerInstance_DoesNotGiveTheInstanceTheInnerValue_InAFill()
    {
        string projectPath = CreateProjectWithSelectors("One.InnerStyle", "Mid", """
            { "op": "setVariable", "element": "Mid", "name": "Height", "value": 30 }
            """);

        Edit(projectPath, """{ "op": "setVariable", "element": "Host", "category": "Looks", "state": "B", "name": "One.Height", "value": 33 }""");

        LoadHostStates(projectPath).Select(state => state.GetValue("One.Height")).ShouldBe(new object?[] { 30f, 33f });
    }

    // Host has the states A and B, which both set the selector of its instance One to Big, a state in which Icon is 64 high.
    private string CreateProjectWithSelectors(string selector, string typeOfOne, string operations)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, $$"""
            { "op": "addComponent", "name": "Icon" },
            { "op": "setVariable", "element": "Icon", "name": "Height", "value": 16 },
            { "op": "addCategory", "element": "Icon", "name": "Style" },
            { "op": "addState", "element": "Icon", "category": "Style", "name": "Small" },
            { "op": "addState", "element": "Icon", "category": "Style", "name": "Big" },
            { "op": "setVariable", "element": "Icon", "category": "Style", "state": "Big", "name": "Height", "value": 64 },
            { "op": "addComponent", "name": "Mid" },
            { "op": "addInstance", "element": "Mid", "name": "Inner", "type": "Icon" },
            { "op": "exposeVariable", "element": "Mid", "instance": "Inner", "variable": "StyleState", "name": "InnerStyle" },
            { "op": "addComponent", "name": "Host" },
            { "op": "addInstance", "element": "Host", "name": "One", "type": "{{typeOfOne}}" },
            { "op": "addCategory", "element": "Host", "name": "Looks" },
            { "op": "addState", "element": "Host", "category": "Looks", "name": "A" },
            { "op": "addState", "element": "Host", "category": "Looks", "name": "B" },
            { "op": "setVariable", "element": "Host", "category": "Looks", "state": "A", "name": "{{selector}}", "value": "Big" },
            { "op": "setVariable", "element": "Host", "category": "Looks", "state": "B", "name": "{{selector}}", "value": "Big" },
            {{operations}}
            """);
        return projectPath;
    }

    private List<StateSave> LoadHostStates(string projectPath) =>
        new ProjectLoader().Load(projectPath).Project!.Components.Single(component => component.Name == "Host").Categories.Single().States;

    // The Default state's Height line is copied only into a category that sets Height, and then its value is stored too.
    [Theory]
    [InlineData("Height = Width", 1, 10f)]
    [InlineData("Y = Width", 0, null)]
    public void AddState_GetsTheLinesForTheCategorysVariables_AndTheirValues(string pressedLine, int lineCount, object? height)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, $$"""
            { "op": "addComponent", "name": "Button" },
            { "op": "setVariable", "element": "Button", "name": "Width", "value": 10 },
            { "op": "setVariableReferences", "element": "Button", "lines": [ "Height = Width" ] },
            { "op": "addCategory", "element": "Button", "name": "Looks" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Pressed" },
            { "op": "setVariableReferences", "element": "Button", "category": "Looks", "state": "Pressed", "lines": [ "{{pressedLine}}" ] }
            """);

        Edit(projectPath, """{ "op": "addState", "element": "Button", "category": "Looks", "name": "Disabled" }""");

        List<StateSave> states = LoadStates(projectPath);
        states.Select(state => state.GetVariableSave("Height")?.Value).ShouldBe(new[] { height, height });
        states[1].GetVariableListSave("VariableReferences").ShouldNotBeNull().ValueAsIList.Count.ShouldBe(lineCount);
        CliTestHelper check = CliTestHelper.Run("check-references", projectPath);
        check.ExitCode.ShouldBe(0, check.StandardOutput);
    }

    // The new state keeps following the style: a copied value alone would freeze its color.
    [Theory]
    [InlineData("")]
    [InlineData("Fill.")]
    public void AnAddedState_FollowsTheSourceOfTheDefaultStatesLines(string prefix)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        string instance = prefix == "" ? "" : "\"instance\": \"Fill\", ";
        Edit(projectPath, $$"""
            { "op": "addComponent", "name": "Styles" },
            { "op": "addInstance", "element": "Styles", "name": "Primary", "type": "Text" },
            { "op": "addInstance", "element": "Styles", "name": "Dark", "type": "Text" },
            { "op": "addComponent", "name": "Button", "baseType": "Text" },
            { "op": "addInstance", "element": "Button", "name": "Fill", "type": "Text" },
            { "op": "setVariableReferences", "element": "Button", {{instance}}"lines": [ "Color = Components/Styles.Primary.Color" ] },
            { "op": "addCategory", "element": "Button", "name": "Looks" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Pressed" },
            { "op": "setVariableReferences", "element": "Button", {{instance}}"category": "Looks", "state": "Pressed", "lines": [ "Color = Components/Styles.Dark.Color" ] }
            """);

        Edit(projectPath, """{ "op": "addState", "element": "Button", "category": "Looks", "name": "Disabled" }""");
        Edit(projectPath, """{ "op": "setVariable", "element": "Styles", "name": "Primary.Red", "value": 77 }""");

        ComponentSave button = new ProjectLoader().Load(projectPath).Project!.Components.Single(component => component.Name == "Button");
        button.DefaultState!.GetValue(prefix + "Red").ShouldBe(77);
        button.Categories.Single().States[1].GetValue(prefix + "Red").ShouldBe(77);
        button.Categories.Single().States[0].GetValue(prefix + "Red").ShouldNotBe(77);
    }

    // Pressed's line leaves Hover without a list. The Default state's line would turn Hover's Height into its Width
    // on the next edit, so Hover is given an empty list.
    [Theory]
    [InlineData("own lines")]
    [InlineData("an instance's lines")]
    [InlineData("lines inherited from a base component")]
    public void AStateWithoutReferenceLines_KeepsItsValues_WhenASiblingGetsLines(string lines)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        string prefix = lines == "an instance's lines" ? "Box." : "";
        string instance = lines == "an instance's lines" ? "\"instance\": \"Box\", " : "";
        string lineOwner = lines == "lines inherited from a base component" ? "Root" : "Button";
        Edit(projectPath, $$"""
            { "op": "addComponent", "name": "Root" },
            { "op": "addComponent", "name": "Button", "baseType": "Root" },
            { "op": "addInstance", "element": "Button", "name": "Box", "type": "Container" },
            { "op": "setVariable", "element": "{{lineOwner}}", "name": "{{prefix}}Width", "value": 10 },
            { "op": "setVariableReferences", "element": "{{lineOwner}}", {{instance}}"lines": [ "Height = {{prefix}}Width" ] },
            { "op": "addCategory", "element": "Button", "name": "Looks" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Pressed" },
            { "op": "addState", "element": "Button", "category": "Looks", "name": "Hover" },
            { "op": "setVariable", "element": "Button", "category": "Looks", "state": "Hover", "name": "{{prefix}}Height", "value": 50 }
            """);

        Edit(projectPath, $$"""{ "op": "setVariableReferences", "element": "Button", {{instance}}"category": "Looks", "state": "Pressed", "lines": [ "Y = {{prefix}}Width" ] }""");
        Edit(projectPath, $$"""{ "op": "setVariable", "element": "Button", "category": "Looks", "state": "Hover", "name": "{{prefix}}X", "value": 30 }""");
        Edit(projectPath, $$"""{ "op": "setVariable", "element": "Button", "category": "Looks", "state": "Hover", "name": "{{prefix}}Width", "value": 70 }""");
        Edit(projectPath, """{ "op": "addState", "element": "Button", "category": "Looks", "name": "Disabled" }""");

        List<StateSave> states = LoadStates(projectPath);
        states[1].GetValue(prefix + "Height").ShouldBe(50f);
        states[1].GetVariableListSave(prefix + "VariableReferences").ShouldNotBeNull().ValueAsIList.Count.ShouldBe(0);
        // The added state stores nothing of its own, so it shows and follows what the Default state does.
        states[2].GetValue(prefix + "Width").ShouldBe(10f);
        states[2].GetValue(prefix + "Height").ShouldBe(10f);
        states[2].GetVariableListSave(prefix + "VariableReferences").ShouldNotBeNull().ValueAsIList.Count.ShouldBe(1);
    }

    [Fact]
    public void ClearingLinesAStateDoesNotHave_KeepsTheDefaultStatesLinesOutOfIt()
    {
        string projectPath = CreateProjectWithIncompleteCategory();
        Edit(projectPath, """{ "op": "setVariableReferences", "element": "Button", "lines": [ "X = Width" ] }""");

        Edit(projectPath, """{ "op": "setVariableReferences", "element": "Button", "category": "Looks", "state": "Hover", "lines": [] }""");
        Edit(projectPath, """{ "op": "setVariableReferences", "element": "Button", "category": "Looks", "state": "Pressed", "lines": [ "Y = Width" ] }""");

        LoadStates(projectPath)[1].GetVariableListSave("VariableReferences").ShouldNotBeNull().ValueAsIList.Count.ShouldBe(0);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ClearedReferenceLines_StayCleared_AndLaterEditsKeepTheStatesValues(bool inSeparateRuns)
    {
        string projectPath = CreateProjectWithIncompleteCategory();
        string[] operations =
        {
            """{ "op": "setVariableReferences", "element": "Button", "lines": [ "Height = Width" ] }""",
            """{ "op": "setVariableReferences", "element": "Button", "category": "Looks", "state": "Hover", "lines": [ "Y = Width" ] }""",
            """{ "op": "setVariableReferences", "element": "Button", "category": "Looks", "state": "Hover", "lines": [] }""",
            """{ "op": "setVariable", "element": "Button", "category": "Looks", "state": "Hover", "name": "X", "value": 30 }""",
            """{ "op": "setVariable", "element": "Button", "category": "Looks", "state": "Hover", "name": "Width", "value": 70 }""",
        };

        foreach (string edit in inSeparateRuns ? operations : new[] { string.Join(",", operations) })
        {
            Edit(projectPath, edit);
        }

        StateSave hover = LoadStates(projectPath)[1];
        hover.GetVariableListSave("VariableReferences").ShouldNotBeNull().ValueAsIList.Count.ShouldBe(0);
        hover.GetValue("Height").ShouldBe(50f);
    }

    [Fact]
    public void ClearingAVariableFromTheWholeCategory_FillsNoOtherGap()
    {
        string projectPath = CreateProjectWithIncompleteCategory();

        Edit(projectPath, """{ "op": "clearVariable", "element": "Button", "category": "Looks", "name": "Width" }""");

        List<StateSave> states = LoadStates(projectPath);
        states[0].Variables.ShouldBeEmpty();
        states[1].Variables.Select(variable => variable.Name).ShouldBe(new[] { "Height" });
    }

    [Fact]
    public void InstanceRenameAndRemoval_FillNoGap()
    {
        string projectPath = CreateProjectWithIncompleteCategory();
        Edit(projectPath, """{ "op": "addInstance", "element": "Button", "name": "Box", "type": "Container" }""");
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        StateSave pressed = project.Components.Single(component => component.Name == "Button").Categories.Single().States[0];
        pressed.Variables.Add(new VariableSave { Name = "Box.X", Type = "float", Value = 5f, SetsValue = true });
        project.Save(projectPath, saveElements: true);

        Edit(projectPath, """{ "op": "renameInstance", "element": "Button", "name": "Box", "newName": "Crate" }""");
        LoadStates(projectPath)[0].Variables.Select(variable => variable.Name).ShouldBe(new[] { "Crate.X", "Width" }, ignoreOrder: true);
        LoadStates(projectPath)[1].Variables.Select(variable => variable.Name).ShouldBe(new[] { "Height" });

        Edit(projectPath, """{ "op": "removeInstance", "element": "Button", "name": "Crate" }""");
        LoadStates(projectPath)[0].Variables.Select(variable => variable.Name).ShouldBe(new[] { "Width" });
        LoadStates(projectPath)[1].Variables.Select(variable => variable.Name).ShouldBe(new[] { "Height" });
    }

    [Fact]
    public void SeveralOperations_EachFollowTheRule_AndAFailingOneWritesNothing()
    {
        string projectPath = CreateProjectWithIncompleteCategory();
        string componentPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "Components", "Button.gucx");
        string before = File.ReadAllText(componentPath);
        const string setX = """{ "op": "setVariable", "element": "Button", "category": "Looks", "state": "Hover", "name": "X", "value": 30 }""";

        Run(projectPath, setX + """, { "op": "removeState", "element": "Button", "category": "Looks", "name": "Missing" }""").ExitCode.ShouldNotBe(0);
        File.ReadAllText(componentPath).ShouldBe(before);

        // The edit fills Width and Height; the removal after it takes Width out and nothing puts it back.
        Edit(projectPath, setX + """, { "op": "clearVariable", "element": "Button", "category": "Looks", "name": "Width" }""");
        foreach (StateSave state in LoadStates(projectPath))
        {
            state.Variables.Select(variable => variable.Name).ShouldBe(new[] { "Height", "X" }, ignoreOrder: true, state.Name);
        }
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
        CliTestHelper result = Run(projectPath, operations);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    private CliTestHelper Run(string projectPath, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        return CliTestHelper.Run("edit", projectPath, path);
    }

    private static List<StateSave> LoadStates(string projectPath) =>
        new ProjectLoader().Load(projectPath).Project!.Components.Single(component => component.Name == "Button").Categories.Single().States;
}
