using System.Text.Json;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.Cli.Tests;

public class DescribeValueTests : BaseTestClass
{
    private string CreateProject(string template, string operationsJson)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", template).ExitCode.ShouldBe(0);
        string operationsPath = Path.Combine(TempDirectory, "setup.json");
        File.WriteAllText(operationsPath, operationsJson);
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, operationsPath);
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        return projectPath;
    }

    private static (string Type, JsonElement Value, string? Source, string? Units) DescribeVariable(string projectPath, string name,
        params string[] arguments)
    {
        CliTestHelper result = CliTestHelper.Run(new[] { "describe", projectPath }.Concat(arguments).Append("--json").ToArray());
        result.ExitCode.ShouldBe(0, result.StandardError);
        JsonElement variable = JsonDocument.Parse(result.StandardOutput).RootElement.GetProperty("variables").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == name);
        return (variable.GetProperty("type").GetString()!, variable.GetProperty("value"), variable.GetProperty("source").GetString(),
            variable.TryGetProperty("units", out JsonElement units) ? units.GetString() : null);
    }

    [Fact]
    public void Describe_Instance_ShowsEachValueAndWhereItComesFrom()
    {
        string projectPath = CreateProject("empty", """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Bar" },
              { "op": "setVariable", "element": "Bar", "name": "Height", "value": 32 },
              { "op": "addCategory", "element": "Bar", "name": "Size" },
              { "op": "addState", "element": "Bar", "category": "Size", "name": "Big" },
              { "op": "setVariable", "element": "Bar", "category": "Size", "state": "Big", "name": "Alpha", "value": 9 },
              { "op": "addScreen", "name": "Hud" },
              { "op": "addInstance", "element": "Hud", "name": "Health", "type": "Bar" },
              { "op": "setVariable", "element": "Hud", "name": "Health.X", "value": 16.5 },
              { "op": "setVariable", "element": "Hud", "name": "Health.SizeState", "value": "Big" }
            ] }
            """);

        string text = CliTestHelper.Run("describe", projectPath, "Hud", "--instance", "Health").StandardOutput;

        text.ShouldMatch(@"\n  Health\.X +float = 16\.5 \[set here\]\r?\n");
        text.ShouldMatch(@"\n  Health\.Height +float = 32 \(Health\.HeightUnits = Absolute\) \[from Bar\]\r?\n");
        text.ShouldMatch(@"\n  Health\.Visible +bool = true \[Container default\]\r?\n");
        text.ShouldMatch(@"\n  Health\.Alpha +int = 9 \[state Size/Big of Bar\]\r?\n");
        text.ShouldMatch(@"\n  Health\.MaxHeight +float\?\r?\n");
        (_, JsonElement x, string? source, string? units) = DescribeVariable(projectPath, "Health.X", "Hud", "--instance", "Health");
        x.GetSingle().ShouldBe(16.5f);
        source.ShouldBe("set here");
        units.ShouldBeNull();
    }

    [Fact]
    public void Describe_SizeBehindAnExposedName_ShowsTheUnitsOfThatSize()
    {
        string projectPath = CreateProject("empty", """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Bar" },
              { "op": "addInstance", "element": "Bar", "name": "Fill", "type": "Container" },
              { "op": "setVariable", "element": "Bar", "name": "Fill.WidthUnits", "value": "PercentageOfParent" },
              { "op": "exposeVariable", "element": "Bar", "instance": "Fill", "variable": "Width", "name": "FillPercent" },
              { "op": "addScreen", "name": "Hud" },
              { "op": "addInstance", "element": "Hud", "name": "Health", "type": "Bar" },
              { "op": "setVariable", "element": "Hud", "name": "Health.FillPercent", "value": 60 }
            ] }
            """);

        string bar = CliTestHelper.Run("describe", projectPath, "Bar").StandardOutput;
        string health = CliTestHelper.Run("describe", projectPath, "Hud", "--instance", "Health").StandardOutput;

        bar.ShouldMatch(@"\n  FillPercent +float = .*\(Fill\.WidthUnits = PercentageOfParent\)");
        health.ShouldContain("float = 60 (Health.Fill.WidthUnits = PercentageOfParent) [set here]");
        DescribeVariable(projectPath, "Health.FillPercent", "Hud", "--instance", "Health").Units.ShouldBe("PercentageOfParent");
    }

    // A file stores an enum as its number, and Percentage is an obsolete name for the same number.
    [Fact]
    public void Describe_EnumVariable_ShowsItsValueByItsCurrentName()
    {
        string projectPath = CreateProject("empty", """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Bar" },
              { "op": "addInstance", "element": "Bar", "name": "Fill", "type": "Container" },
              { "op": "setVariable", "element": "Bar", "name": "Fill.WidthUnits", "value": "PercentageOfParent" }
            ] }
            """);

        string text = CliTestHelper.Run("describe", projectPath, "Bar", "--instance", "Fill").StandardOutput;

        text.ShouldContain("DimensionUnitType = \"PercentageOfParent\" [set here]");
        DescribeVariable(projectPath, "Fill.WidthUnits", "Bar", "--instance", "Fill").Value.GetString().ShouldBe("PercentageOfParent");
    }

    [Fact]
    public void Describe_HumanOutput_PrintsAListOfAllowedValuesOnce()
    {
        string projectPath = CreateProject("empty", """{ "version": 1, "operations": [] }""");

        string text = CliTestHelper.Run("describe", projectPath, "Rectangle").StandardOutput;

        text.ShouldMatch(@"\n  [^:\n]*HeightUnits, [^:\n]*WidthUnits: Absolute, PercentageOfParent, RelativeToParent,");
        text.Split("MaintainFileAspectRatio").Length.ShouldBe(2);
    }

    [Fact]
    public void Describe_NoElement_NamesTheDefaultComponentOfEachBehavior()
    {
        string projectPath = CreateProject("forms", """{ "version": 1, "operations": [] }""");

        string text = CliTestHelper.Run("describe", projectPath).StandardOutput;
        string json = CliTestHelper.Run("describe", projectPath, "--json").StandardOutput;

        text.ShouldContain("  Controls/ButtonStandard (Container) - default for ButtonBehavior");
        text.ShouldMatch(@"  Controls/ButtonDeny \(Container\)\r?\n");
        JsonElement[] elements = JsonDocument.Parse(json).RootElement.GetProperty("elements").EnumerateArray().ToArray();
        elements.Single(item => item.GetProperty("name").GetString() == "Controls/ButtonStandard")
            .GetProperty("defaultFor").GetString().ShouldBe("ButtonBehavior");
        elements.Single(item => item.GetProperty("name").GetString() == "Controls/ButtonDeny").TryGetProperty("defaultFor", out _).ShouldBeFalse();
    }

    // The value is read by GetValueRecursive and the source by a walk of its own, so they must agree on whether there is one.
    [Fact]
    public void Describe_EveryFormsElementAndInstance_HasASourceExactlyWhenItHasAValue()
    {
        string projectPath = CreateProject("forms", """{ "version": 1, "operations": [] }""");
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        ElementDescriptionService service = new ElementDescriptionService(new VariableDefinedByTypeLogic(), new DefaultTypeResolver());

        List<string> disagreeing = project.AllElements
            .SelectMany(element => element.Instances.Select(instance => (InstanceSave?)instance).Prepend(null)
                .SelectMany(instance => service.Describe(element, instance).Variables
                    // An explicit null of a nullable type is set, so it has a source.
                    .Where(variable => variable.Value == null ? variable.Source != null && !variable.Type.EndsWith('?') : variable.Source == null)
                    .Select(variable => $"{element.Name}: {variable.Name} = {variable.Value} [{variable.Source}]")))
            .ToList();

        disagreeing.ShouldBeEmpty();
    }
}
