using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>gumcli edit</c> does not set a variable on an instance whose component hides it, as the tool's Variables tab
/// does not list it there, unless the operation has <c>allowHidden</c>.
/// </summary>
public class EditHiddenVariableTests : BaseTestClass, IClassFixture<PreparedProjectFixture>
{
    private readonly PreparedProjectFixture _projects;

    public EditHiddenVariableTests(PreparedProjectFixture projects)
    {
        _projects = projects;
    }

    private const string RadioRefusal =
        "\"RadioButtonCategoryState\" is hidden from instances of \"Controls/RadioButton\". Set \"IsChecked\" or \"IsEnabled\" instead.";

    private string CreateProject() =>
        _projects.Copy("Menu", TempDirectory, "MyProject.gumx", PrepareProject);

    private void PrepareProject(string projectPath)
    {
        CliTestHelper.Run("new", projectPath).ExitCode.ShouldBe(0);
        PreparedProjectFixture.KeepOnly(projectPath, "Controls/RadioButton", "Controls/ButtonStandard", "Controls/Slider");
        EditSucceeds(projectPath, """
            { "op": "addComponent", "name": "FancyRadio", "baseType": "Controls/RadioButton" },
            { "op": "addComponent", "name": "Tile" },
            { "op": "addInstance", "element": "Tile", "name": "Option", "type": "Controls/RadioButton" },
            { "op": "addCategory", "element": "Tile", "name": "Look" },
            { "op": "addState", "element": "Tile", "category": "Look", "name": "Picked" },
            { "op": "addScreen", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Radio", "type": "Controls/RadioButton" },
            { "op": "addInstance", "element": "Menu", "name": "Fancy", "type": "FancyRadio" },
            { "op": "addInstance", "element": "Menu", "name": "Play", "type": "Controls/ButtonStandard" }
            """);
    }

    private CliTestHelper Edit(string projectPath, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(path, "{ \"version\": 1, \"operations\": [ " + operations + " ] }");
        return CliTestHelper.Run("edit", projectPath, path);
    }

    private void EditSucceeds(string projectPath, string operations)
    {
        CliTestHelper result = Edit(projectPath, operations);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
    }

    private void EditFails(string projectPath, string operations, string expectedMessage)
    {
        CliTestHelper result = Edit(projectPath, operations);
        result.ExitCode.ShouldBe(1, result.StandardOutput + result.StandardError);
        result.StandardError.ShouldContain(expectedMessage);
    }

    private static ElementSave Load(string projectPath, string element) =>
        new ProjectLoader().Load(projectPath).Project!.AllElements.Single(item => item.Name == element);

    private static object? GetDefaultValue(string projectPath, string element, string name) =>
        Load(projectPath, element).GetDefaultStateOrThrow().GetVariableSave(name)?.Value;

    private static StateSave GetPickedState(string projectPath) =>
        Load(projectPath, "Tile").Categories.Single(item => item.Name == "Look").States.Single(item => item.Name == "Picked");

    [Fact]
    public void Edit_SetHiddenVariable_WithAllowHidden_StoresItInTheDefaultState()
    {
        string projectPath = CreateProject();

        EditSucceeds(projectPath, """
            { "op": "setVariable", "element": "Menu", "name": "Radio.RadioButtonCategoryState", "value": "EnabledOn", "allowHidden": true }
            """);

        GetDefaultValue(projectPath, "Menu", "Radio.RadioButtonCategoryState").ShouldBe("EnabledOn");
    }

    [Fact]
    public void Edit_SetHiddenVariable_WithAllowHidden_StoresItInACategoryStateAndClearingNeedsNoField()
    {
        string projectPath = CreateProject();

        EditSucceeds(projectPath, """
            { "op": "setVariable", "element": "Tile", "category": "Look", "state": "Picked", "name": "Option.RadioButtonCategoryState", "value": "EnabledOn", "allowHidden": true }
            """);
        GetPickedState(projectPath).GetVariableSave("Option.RadioButtonCategoryState")!.Value.ShouldBe("EnabledOn");

        EditSucceeds(projectPath, """
            { "op": "clearVariable", "element": "Tile", "category": "Look", "name": "Option.RadioButtonCategoryState" }
            """);
        GetPickedState(projectPath).GetVariableSave("Option.RadioButtonCategoryState").ShouldBeNull();
    }

    [Theory]
    [InlineData("\"element\": \"Menu\", \"name\": \"Radio.RadioButtonCategoryState\"")]
    [InlineData("\"element\": \"Tile\", \"category\": \"Look\", \"state\": \"Picked\", \"name\": \"Option.RadioButtonCategoryState\"")]
    public void Edit_SetHiddenVariable_FailsAndNamesThePropertiesToSet(string target)
    {
        string projectPath = CreateProject();

        EditFails(projectPath, "{ \"op\": \"setVariable\", " + target + ", \"value\": \"EnabledOn\" }", RadioRefusal);
    }

    [Fact]
    public void Edit_SetVariableHiddenByABaseComponent_Fails()
    {
        string projectPath = CreateProject();

        EditFails(projectPath, """
            { "op": "setVariable", "element": "Menu", "name": "Fancy.RadioButtonCategoryState", "value": "EnabledOn" }
            """, "\"RadioButtonCategoryState\" is hidden from instances of \"FancyRadio\". Set \"IsChecked\" or \"IsEnabled\" instead.");
    }

    [Fact]
    public void Edit_SetHiddenVariableNoPropertyComputes_NamesAllowHidden()
    {
        string projectPath = CreateProject();

        EditFails(projectPath, """
            { "op": "setVariable", "element": "Menu", "name": "Play.ClipsChildren", "value": true }
            """, "\"ClipsChildren\" is hidden from instances of \"Controls/ButtonStandard\". Add \"allowHidden\": true to the operation to set it anyway.");
    }

    [Fact]
    public void Edit_SetVariablesWithAHiddenVariable_NeedsAllowHidden()
    {
        string projectPath = CreateProject();

        EditFails(projectPath, """
            { "op": "setVariables", "element": "Menu", "instance": "Play", "values": { "ClipsChildren": true } }
            """, "Add \"allowHidden\": true to the operation to set it anyway.");
        EditSucceeds(projectPath, """
            { "op": "setVariables", "element": "Menu", "instance": "Play", "values": { "ClipsChildren": true }, "allowHidden": true }
            """);

        GetDefaultValue(projectPath, "Menu", "Play.ClipsChildren").ShouldBe(true);
    }

    [Fact]
    public void Edit_OfAnotherInstance_KeepsAValueStoredWithAllowHidden()
    {
        string projectPath = CreateProject();
        EditSucceeds(projectPath, """
            { "op": "addCategory", "element": "Menu", "name": "Mode" },
            { "op": "addInstance", "element": "Menu", "name": "Box", "type": "Container" },
            { "op": "setVariable", "element": "Menu", "name": "Play.ButtonCategoryState", "value": "Disabled", "allowHidden": true }
            """);

        EditSucceeds(projectPath, """
            { "op": "setVariable", "element": "Menu", "name": "Box.X", "value": 5 }
            """);

        GetDefaultValue(projectPath, "Menu", "Play.ButtonCategoryState").ShouldBe("Disabled");
    }

    [Fact]
    public void Edit_SetHiddenExposedVariable_NamesThePropertyThatComputesIt()
    {
        string projectPath = CreateProject();

        EditFails(projectPath, """
            { "op": "addInstance", "element": "Menu", "name": "Volume", "type": "Controls/Slider" },
            { "op": "setVariable", "element": "Menu", "name": "Volume.SliderPercent", "value": 50 }
            """, "\"SliderPercent\" is hidden from instances of \"Controls/Slider\". Set \"Maximum\", \"Minimum\" or \"Value\" instead.");
    }

    [Fact]
    public void Edit_SetExposedVariableABehaviorComputes_FailsAndTheExposureSurvivesOtherEdits()
    {
        string projectPath = CreateProject();
        EditSucceeds(projectPath, """
            { "op": "addInstance", "element": "Tile", "name": "Btn", "type": "Controls/ButtonStandard" },
            { "op": "exposeVariable", "element": "Tile", "instance": "Btn", "variable": "ButtonCategoryState", "name": "Mood" }
            """);

        EditFails(projectPath, """
            { "op": "setVariable", "element": "Tile", "name": "Mood", "value": "Disabled" }
            """, "A behavior computes \"Mood\" on \"Tile\", so the value would not be kept. Set \"Btn.IsEnabled\" instead.");
        EditSucceeds(projectPath, """
            { "op": "setVariable", "element": "Tile", "name": "Btn.IsEnabled", "value": false }
            """);
        EditSucceeds(projectPath, """
            { "op": "setVariable", "element": "Tile", "name": "Btn.IsEnabled", "value": true }
            """);

        VariableSave exposed = Load(projectPath, "Tile").GetDefaultStateOrThrow().GetVariableSave("Btn.ButtonCategoryState")!;
        exposed.ExposedAsName.ShouldBe("Mood");
        exposed.Value.ShouldBeNull();
    }

    [Fact]
    public void Edit_SetVariableABehaviorComputes_OnTheComponentItself_Fails()
    {
        string projectPath = CreateProject();

        EditFails(projectPath, """
            { "op": "setVariable", "element": "Controls/RadioButton", "name": "RadioButtonCategoryState", "value": "EnabledOn" }
            """, "A behavior computes \"RadioButtonCategoryState\" on \"Controls/RadioButton\", so the value would not be kept. Set \"IsChecked\" or \"IsEnabled\" instead.");
    }

    [Fact]
    public void Edit_SetHiddenVariable_OnTheComponentItself_StillWorks()
    {
        string projectPath = CreateProject();

        EditSucceeds(projectPath, """
            { "op": "setVariable", "element": "Controls/ButtonStandard", "name": "ClipsChildren", "value": true }
            """);

        GetDefaultValue(projectPath, "Controls/ButtonStandard", "ClipsChildren").ShouldBe(true);
    }

    // The tool hides a color by hiding its three channels, so the composite line and each channel are refused.
    [Fact]
    public void Edit_SetHiddenColor_FailsForAChannelAndForAColorLine()
    {
        string projectPath = CreateProject();
        EditSucceeds(projectPath, """
            { "op": "addComponent", "name": "Label", "baseType": "Text" },
            { "op": "addInstance", "element": "Menu", "name": "Title", "type": "Label" },
            { "op": "addInstance", "element": "Menu", "name": "Source", "type": "Text" }
            """);
        string labelFile = Path.Combine(Path.GetDirectoryName(projectPath)!, "Components", "Label.gucx");
        File.WriteAllText(labelFile, File.ReadAllText(labelFile).Replace("</ComponentSave>",
            "<VariablesHiddenFromInstances><string>Red</string><string>Green</string><string>Blue</string></VariablesHiddenFromInstances></ComponentSave>"));
        Load(projectPath, "Label").VariablesHiddenFromInstances.ShouldBe(new[] { "Red", "Green", "Blue" });

        EditFails(projectPath, """
            { "op": "setVariable", "element": "Menu", "name": "Title.Green", "value": 5 }
            """, "\"Green\" is hidden from instances of \"Label\".");
        EditFails(projectPath, """
            { "op": "setVariableReferences", "element": "Menu", "instance": "Title", "lines": [ "Color = Source.Color" ] }
            """, "\"Red\" is hidden from instances of \"Label\".");
    }

    [Fact]
    public void Edit_SetVariableReferences_RefusesOnlyANewLineThatSetsAHiddenVariable()
    {
        string projectPath = CreateProject();
        string hiddenLine = "RadioButtonCategoryState = Play.Visible ? \\\"EnabledOn\\\" : \\\"EnabledOff\\\"";
        string operationStart = "{ \"op\": \"setVariableReferences\", \"element\": \"Menu\", \"instance\": \"Radio\", \"lines\": [ \"" + hiddenLine + "\"";

        EditFails(projectPath, operationStart + " ] }", RadioRefusal);
        EditSucceeds(projectPath, operationStart + ", \"Width = Play.Width\" ], \"allowHidden\": true }");
        EditSucceeds(projectPath, operationStart + " ] }");

        VariableListSave references = Load(projectPath, "Menu").GetDefaultStateOrThrow().GetVariableListSave("Radio.VariableReferences")!;
        references.ValueAsIList.Count.ShouldBe(1);
    }

    [Fact]
    public void Describe_Instance_LeavesOutHiddenVariablesTheComponentItselfLists()
    {
        string projectPath = CreateProject();

        CliTestHelper instance = CliTestHelper.Run("describe", projectPath, "Menu", "--instance", "Radio");
        CliTestHelper component = CliTestHelper.Run("describe", projectPath, "Controls/RadioButton");

        instance.StandardOutput.ShouldContain("Radio.IsChecked");
        instance.StandardOutput.ShouldNotContain("RadioButtonCategoryState");
        component.StandardOutput.ShouldContain("RadioButtonCategoryState");
    }
}
