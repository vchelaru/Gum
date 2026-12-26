using Gum.Cli.Tests.EndToEnd;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>gumcli edit</c> says which category states it saved have no effect because the Forms control sets its own when it
/// loads, and says nothing about the ones that last.
/// </summary>
public class EditStoredStateTests : BaseTestClass, IClassFixture<PreparedProjectFixture>
{
    private readonly PreparedProjectFixture _projects;
    private string _projectPath = "";

    public EditStoredStateTests(PreparedProjectFixture projects)
    {
        _projects = projects;
    }

    private const string NoEffect = " has no effect, in a game or in a picture: the Forms control sets Enabled when it loads. "
        + "For a picture of it, use gumcli screenshot --set ";

    [Fact]
    public void StatesTheControlReplaces_ShareOneNote()
    {
        GumCliProcess result = Edit("""
            { "op": "setVariables", "element": "Shop", "instance": ["Row", "Row2"], "allowHidden": true, "values": { "ListBoxItemCategoryState": "Selected" } }
            """);

        result.StandardOutput.ShouldContain("Shop: Row.ListBoxItemCategoryState, Row2.ListBoxItemCategoryState = Selected" + NoEffect
            + "Row.ListBoxItemCategoryState=Selected." + Environment.NewLine);
    }

    [Fact]
    public void StateThroughAnExposedName_IsReportedByThatName()
    {
        GumCliProcess result = Edit("""
            { "op": "setVariables", "element": "Shop", "instance": "Card", "values": { "RowLook": "Selected" } }
            """);

        result.StandardOutput.ShouldContain("Shop: Card.RowLook = Selected" + NoEffect + "Card.RowLook=Selected." + Environment.NewLine);
    }

    [Theory]
    // Any later value of the instance removes the state from the file.
    [InlineData("""{ "op": "setVariables", "element": "Shop", "instance": "Row", "allowHidden": true, "values": { "ListBoxItemCategoryState": "Selected", "Width": 60 } }""")]
    [InlineData("""{ "op": "setVariables", "element": "Shop", "instance": "Row", "allowHidden": true, "values": { "Width": 60, "ListBoxItemCategoryState": "Selected" } }""")]
    [InlineData(SetSelected + ", " + SetWidth)]
    [InlineData(SetWidth + ", " + SetSelected)]
    // The control puts its own state in the file.
    [InlineData(SetSelected + """, { "op": "setVariable", "element": "Shop", "name": "Row.IsEnabled", "value": false }""", "Disabled")]
    public void StateSetWithAnotherValue_IsReportedInEitherOrder(string operations, string shownState = "Enabled")
    {
        GumCliProcess result = Edit(operations);

        result.StandardOutput.ShouldContain("Shop: Row.ListBoxItemCategoryState = Selected"
            + NoEffect.Replace("sets Enabled", "sets " + shownState) + "Row.ListBoxItemCategoryState=Selected." + Environment.NewLine);
    }

    [Fact]
    public void StateFromAnEarlierEdit_GetsNoNoteWhenALaterEditRemovesIt()
    {
        Edit(SetSelected);

        Run(_projectPath, SetWidth, exitCode: 0).StandardOutput.ShouldNotContain("has no effect");
    }

    [Theory]
    // The last state given is the one the control ends up in.
    [InlineData(SetSelected + ", " + SetWidth + """, { "op": "setVariable", "element": "Shop", "name": "Row.ListBoxItemCategoryState", "value": "Enabled", "allowHidden": true }""")]
    // Cleared again.
    [InlineData(SetSelected + """, { "op": "clearVariable", "element": "Shop", "name": "Row.ListBoxItemCategoryState" }""")]
    // The state the control ends up in anyway.
    [InlineData("""{ "op": "setVariable", "element": "Shop", "name": "Row.ListBoxItemCategoryState", "value": "Enabled", "allowHidden": true }""")]
    // Only a property's setter applies this category, so the stored state stays.
    [InlineData("""{ "op": "setVariable", "element": "Shop", "name": "Input.LineModeCategoryState", "value": "Multi", "allowHidden": true }""")]
    // Not a Forms control.
    [InlineData("""{ "op": "setVariable", "element": "Shop", "name": "Picture.IconCategoryState", "value": "Heart" }""")]
    // A state applied after the load.
    [InlineData("""{ "op": "setVariable", "element": "Shop", "category": "Mode", "state": "Open", "name": "Row.ListBoxItemCategoryState", "value": "Selected", "allowHidden": true }""")]
    public void StateThatLasts_GetsNoNote(string operation) =>
        Edit(operation).StandardOutput.ShouldNotContain("has no effect");

    [Fact]
    public void RefusalOfAHiddenState_NamesSetForAPicture()
    {
        GumCliProcess result = Edit("""
            { "op": "setVariable", "element": "Shop", "name": "Row.ListBoxItemCategoryState", "value": "Selected" }
            """, exitCode: 1);

        result.StandardError.ShouldContain("Set \"IsEnabled\" instead. For a picture of a state, use gumcli screenshot --set Row.ListBoxItemCategoryState=<state>.");
    }

    [Fact]
    public void RefusalOfAnotherHiddenVariable_DoesNotNameSet() =>
        Edit("""{ "op": "setVariable", "element": "Shop", "name": "Row.ClipsChildren", "value": true }""", exitCode: 1)
            .StandardError.ShouldNotContain("--set");

    private const string SetSelected = """{ "op": "setVariable", "element": "Shop", "name": "Row.ListBoxItemCategoryState", "value": "Selected", "allowHidden": true }""";

    private const string SetWidth = """{ "op": "setVariable", "element": "Shop", "name": "Row.Width", "value": 60 }""";

    // Its own process, because the check starts a runtime.
    private GumCliProcess Edit(string operations, int exitCode = 0)
    {
        _projectPath = _projects.Copy("Shop", TempDirectory, "MyProject.gumx", PrepareProject);
        return Run(_projectPath, operations, exitCode);
    }

    private void PrepareProject(string projectPath)
    {
        CliTestHelper.Run("new", projectPath).ExitCode.ShouldBe(0);
        PreparedProjectFixture.KeepOnly(projectPath, "Controls/ListBoxItem", "Controls/TextBox", "Elements/Icon");
        Run(projectPath, """
            { "op": "addComponent", "name": "Holder" },
            { "op": "addInstance", "element": "Holder", "name": "Inner", "type": "Controls/ListBoxItem" },
            { "op": "exposeVariable", "element": "Holder", "instance": "Inner", "variable": "ListBoxItemCategoryState", "name": "RowLook" },
            { "op": "addScreen", "name": "Shop" },
            { "op": "addInstance", "element": "Shop", "name": "Row", "type": "Controls/ListBoxItem" },
            { "op": "addInstance", "element": "Shop", "name": "Row2", "type": "Controls/ListBoxItem" },
            { "op": "addInstance", "element": "Shop", "name": "Input", "type": "Controls/TextBox" },
            { "op": "addInstance", "element": "Shop", "name": "Picture", "type": "Elements/Icon" },
            { "op": "addInstance", "element": "Shop", "name": "Card", "type": "Holder" },
            { "op": "addCategory", "element": "Shop", "name": "Mode" },
            { "op": "addState", "element": "Shop", "category": "Mode", "name": "Open" }
            """, exitCode: 0);
    }

    private GumCliProcess Run(string projectPath, string operations, int exitCode)
    {
        string path = Path.Combine(TempDirectory, "ops.json");
        File.WriteAllText(path, "{ \"version\": 1, \"operations\": [ " + operations + " ] }");
        GumCliProcess result = GumCliProcess.Run(TempDirectory, "edit", projectPath, path);
        result.ExitCode.ShouldBe(exitCode, result.Transcript);
        result.StandardError.ShouldNotContain("warning:");
        return result;
    }
}
