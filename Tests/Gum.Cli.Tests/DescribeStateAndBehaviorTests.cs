using System.Text.Json;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>describe --state</c> (what one state sets), <c>describe --short</c> (what the element itself sets) and
/// <c>describe</c> on a behavior.
/// </summary>
public class DescribeStateAndBehaviorTests : BaseTestClass
{
    private string CreateProject(string operationsJson, string template = "empty")
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumj");
        CliTestHelper.Run("new", projectPath, "--template", template).ExitCode.ShouldBe(0);
        string operationsPath = Path.Combine(TempDirectory, "setup.json");
        File.WriteAllText(operationsPath, $$"""{ "version": 1, "operations": [ {{operationsJson}} ] }""");
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, operationsPath);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        return projectPath;
    }

    private string CreateBarProject() => CreateProject("""
        { "op": "addComponent", "name": "Bar" },
        { "op": "setVariable", "element": "Bar", "name": "Height", "value": 32 },
        { "op": "addInstance", "element": "Bar", "name": "Fill", "type": "Rectangle" },
        { "op": "addInstance", "element": "Bar", "name": "Label", "type": "Text" },
        { "op": "addInstance", "element": "Bar", "name": "Tip", "type": "Polygon" },
        { "op": "addCategory", "element": "Bar", "name": "Level" },
        { "op": "addState", "element": "Bar", "category": "Level", "name": "Low" },
        { "op": "addState", "element": "Bar", "category": "Level", "name": "High" },
        { "op": "setVariable", "element": "Bar", "category": "Level", "state": "Low", "name": "Fill.WidthUnits", "value": "PercentageOfParent" },
        { "op": "setVariable", "element": "Bar", "category": "Level", "state": "Low", "name": "Fill.Width", "value": 20 },
        { "op": "setVariable", "element": "Bar", "category": "Level", "state": "Low", "name": "Label.Text", "value": "Danger" },
        { "op": "setVariable", "element": "Bar", "category": "Level", "state": "Low", "name": "Tip.Points", "value": [[0, 0], [8, 0], [4, 6], [0, 0]] },
        { "op": "setVariable", "element": "Bar", "category": "Level", "state": "High", "name": "Fill.Width", "value": 90 },
        { "op": "setVariableReferences", "element": "Bar", "category": "Level", "state": "Low", "instance": "Label", "lines": ["X = Fill.Width"] }
        """);

    private static string Describe(string projectPath, params string[] arguments)
    {
        CliTestHelper result = CliTestHelper.Run(new[] { "describe", projectPath }.Concat(arguments).ToArray());
        result.ExitCode.ShouldBe(0, result.StandardError);
        return result.StandardOutput.ReplaceLineEndings("\n");
    }

    [Fact]
    public void Describe_State_ShowsTheValuesThatStateSets()
    {
        string projectPath = CreateBarProject();

        string text = Describe(projectPath, "Bar", "--state", "Level/Low");
        JsonElement json = JsonDocument.Parse(Describe(projectPath, "Bar", "--state", "Level/Low", "--json")).RootElement;

        text.ShouldStartWith("Bar in state Level/Low\n");
        text.ShouldMatch(@"\n  Fill\.Width +float = 20 \(Fill\.WidthUnits = PercentageOfParent\)\n");
        text.ShouldMatch(@"\n  Fill\.WidthUnits +DimensionUnitType = ""PercentageOfParent""\n");
        text.ShouldMatch(@"\n  Label\.Text +string = ""Danger""\n");
        text.ShouldMatch(@"\n  Tip\.Points +Vector2\[\] = \[\[0,0\],\[8,0\],\[4,6\],\[0,0\]\]\n");
        text.ShouldContain("Label [Level/Low]: X = Fill.Width");
        // Set in the default state, so not by this one.
        text.ShouldNotContain("  Height");
        json.GetProperty("state").GetString().ShouldBe("Level/Low");
        json.GetProperty("variables").EnumerateArray().Single(item => item.GetProperty("name").GetString() == "Fill.Width")
            .GetProperty("value").GetSingle().ShouldBe(20);
        json.GetProperty("variableReferences").EnumerateArray().Single().GetProperty("lines")[0].GetString().ShouldBe("X = Fill.Width");
    }

    [Fact]
    public void Describe_StateWithInstance_ShowsOnlyThatInstance()
    {
        string projectPath = CreateBarProject();

        string fill = Describe(projectPath, "Bar", "--state", "Level/Low", "--instance", "Fill");

        fill.ShouldStartWith("Bar.Fill in state Level/Low\n");
        fill.ShouldContain("Fill.Width ");
        fill.ShouldNotContain("Label");
        fill.ShouldNotContain("Tip.");
    }

    [Fact]
    public void Describe_UncategorizedState_IsNamedWithoutACategory()
    {
        string projectPath = CreateBarProject();

        Describe(projectPath, "Bar", "--state", "Default").ShouldMatch(@"\n  Height +float = 32 ");
    }

    [Theory]
    [InlineData("Bar", "Level/Huge", "\"Bar\" has no state named \"Level/Huge\"")]
    [InlineData("Bar", "Low", "Category/State")]
    [InlineData(null, "Level/Low", "--state needs an element")]
    public void Describe_StateThatDoesNotExist_ExitsWith2(string? element, string state, string expected)
    {
        string projectPath = CreateBarProject();
        string[] arguments = element == null ? new[] { "describe", projectPath } : new[] { "describe", projectPath, element };

        CliTestHelper result = CliTestHelper.Run(arguments.Concat(new[] { "--state", state }).ToArray());

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain(expected);
    }

    [Fact]
    public void Describe_Short_ShowsOnlyWhatTheElementSets()
    {
        string projectPath = CreateBarProject();

        string text = Describe(projectPath, "Bar", "--short");
        JsonElement json = JsonDocument.Parse(Describe(projectPath, "Bar", "--short", "--json")).RootElement;

        text.ShouldMatch(@"\n  Height +float = 32 \(HeightUnits = Absolute\)\n");
        text.ShouldNotContain("  Visible");
        text.ShouldNotContain("Allowed values:");
        text.ShouldNotContain("X = Fill.Width");
        text.ShouldContain("  Level: Low, High");
        text.ShouldContain("  Fill (Rectangle)");
        json.GetProperty("variables").EnumerateArray().ShouldAllBe(item => item.GetProperty("source").GetString() == "set here");
        json.GetProperty("variables").EnumerateArray().Select(item => item.GetProperty("name").GetString()).ShouldContain("Height");
    }

    [Fact]
    public void Describe_Behavior_ShowsWhatAComponentNeeds()
    {
        string projectPath = CreateProject("", template: "forms");

        string text = Describe(projectPath, "SliderBehavior");
        JsonElement json = JsonDocument.Parse(Describe(projectPath, "SliderBehavior", "--json")).RootElement;

        text.ShouldStartWith("SliderBehavior (behavior)\nDefault component: Controls/Slider\n");
        text.ShouldContain("Required instances:\n  TrackInstance (Container)\n");
        text.ShouldContain("Categories:\n  SliderCategory: Enabled, ");
        text.ShouldContain("  Maximum double = 100\n");
        json.GetProperty("behavior").GetString().ShouldBe("SliderBehavior");
        json.GetProperty("requiredInstances")[0].GetProperty("name").GetString().ShouldBe("TrackInstance");
        json.GetProperty("categories")[0].GetProperty("name").GetString().ShouldBe("SliderCategory");
        json.GetProperty("properties").EnumerateArray().Single(item => item.GetProperty("name").GetString() == "Maximum")
            .GetProperty("default").GetDouble().ShouldBe(100);
    }

    [Fact]
    public void Describe_BehaviorItCannotDescribe_ExitsWith2()
    {
        string projectPath = CreateProject("", template: "forms");

        CliTestHelper withInstance = CliTestHelper.Run("describe", projectPath, "SliderBehavior", "--instance", "TrackInstance");
        File.Delete(Path.Combine(Path.GetDirectoryName(projectPath)!, "Behaviors", "SliderBehavior.behj"));
        CliTestHelper missingFile = CliTestHelper.Run("describe", projectPath, "SliderBehavior");

        withInstance.ExitCode.ShouldBe(2);
        withInstance.StandardError.ShouldContain("\"SliderBehavior\" is a behavior");
        missingFile.ExitCode.ShouldBe(2);
        missingFile.StandardError.ShouldContain("file of behavior \"SliderBehavior\" is missing");
    }
}
