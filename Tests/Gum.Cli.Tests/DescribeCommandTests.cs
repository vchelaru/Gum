using System.Xml.Linq;
using System.Text.Json;
using Gum.Cli.Commands;
using Gum.DataTypes;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Shouldly;

namespace Gum.Cli.Tests;

public class DescribeCommandTests : BaseTestClass
{
    private string CreateHudProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        string operationsPath = Path.Combine(TempDirectory, "setup.json");
        File.WriteAllText(operationsPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Hud" },
              { "op": "addInstance", "element": "Hud", "name": "Label", "type": "Text" },
              { "op": "exposeVariable", "element": "Hud", "instance": "Label", "variable": "Text", "name": "LabelText" },
              { "op": "addVariable", "element": "Hud", "name": "Score", "type": "int" },
              { "op": "addCategory", "element": "Hud", "name": "Size" },
              { "op": "addState", "element": "Hud", "category": "Size", "name": "Big" },
              { "op": "addScreen", "name": "Game" },
              { "op": "addInstance", "element": "Game", "name": "HudInstance", "type": "Hud" }
            ] }
            """);
        CliTestHelper.Run("edit", projectPath, operationsPath).ExitCode.ShouldBe(0);
        return projectPath;
    }

    private static string[] GetListedNames(string projectPath, params string[] describeArguments)
    {
        CliTestHelper result = CliTestHelper.Run(new[] { "describe", projectPath }.Concat(describeArguments).Append("--json").ToArray());
        result.ExitCode.ShouldBe(0, result.StandardError);
        using JsonDocument document = JsonDocument.Parse(result.StandardOutput);
        return document.RootElement.GetProperty("variables").EnumerateArray()
            .Select(item => item.GetProperty("name").GetString()!)
            .ToArray();
    }

    [Fact]
    public void Describe_EveryListedName_IsAcceptedBySetVariableAndAMisspellingIsNot()
    {
        string projectPath = CreateHudProject();
        string[] hudNames = GetListedNames(projectPath, "Hud");
        string[] labelNames = GetListedNames(projectPath, "Hud", "--instance", "Label");
        string[] hudInstanceNames = GetListedNames(projectPath, "Game", "--instance", "HudInstance");
        hudNames.ShouldContain("LabelText");
        hudNames.ShouldContain("Score");
        hudNames.ShouldContain("SizeState");
        labelNames.ShouldContain("Label.Text");
        hudInstanceNames.ShouldContain("HudInstance.SizeState");
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        IEnumerable<object> operations = hudNames.Concat(labelNames).Select(name => new { op = "setVariable", element = "Hud", name, value = (object?)null })
            .Concat(hudInstanceNames.Select(name => new { op = "setVariable", element = "Game", name, value = (object?)null }));

        ProjectEditResult result = EditCommand.CreateEditService().Apply(project,
            JsonSerializer.Serialize(new { version = 1, operations }));
        ProjectEditResult misspelled = EditCommand.CreateEditService().Apply(project,
            """{ "version": 1, "operations": [ { "op": "setVariable", "element": "Hud", "name": "Label.Txet", "value": null } ] }""");

        result.Succeeded.ShouldBeTrue(result.Message);
        misspelled.Failure.ShouldBe(ProjectEditFailure.OperationFailed);
    }

    [Fact]
    public void Describe_Blend_ListsTheBlendsAVariableCanHold()
    {
        string projectPath = CreateHudProject();

        CliTestHelper result = CliTestHelper.Run("describe", projectPath, "Sprite", "--json");

        result.ExitCode.ShouldBe(0, result.StandardError);
        using JsonDocument document = JsonDocument.Parse(result.StandardOutput);
        JsonElement blend = document.RootElement.GetProperty("variables").EnumerateArray().Single(item => item.GetProperty("name").GetString() == "Blend");
        blend.GetProperty("values").EnumerateArray().Select(item => item.GetString())
            .ShouldBe(Enum.GetNames<Gum.RenderingLibrary.Blend>());
    }

    [Fact]
    public void Describe_Json_HasTheDocumentedLayout()
    {
        string projectPath = CreateHudProject();

        CliTestHelper result = CliTestHelper.Run("describe", projectPath, "Hud", "--json");

        result.ExitCode.ShouldBe(0, result.StandardError);
        using JsonDocument document = JsonDocument.Parse(result.StandardOutput);
        JsonElement root = document.RootElement;
        root.GetProperty("element").GetString().ShouldBe("Hud");
        root.GetProperty("instance").ValueKind.ShouldBe(JsonValueKind.Null);
        root.GetProperty("type").GetString().ShouldBe("Hud");
        JsonElement sizeState = root.GetProperty("variables").EnumerateArray().Single(item => item.GetProperty("name").GetString() == "SizeState");
        sizeState.GetProperty("type").GetString().ShouldBe("Size");
        sizeState.GetProperty("values").EnumerateArray().Select(item => item.GetString()).ShouldBe(new[] { "Big" });
        JsonElement score = root.GetProperty("variables").EnumerateArray().Single(item => item.GetProperty("name").GetString() == "Score");
        score.TryGetProperty("values", out _).ShouldBeFalse();
        root.GetProperty("states").EnumerateArray().Select(item => item.GetString()).ShouldBe(new[] { "Default" });
        JsonElement size = root.GetProperty("categories").EnumerateArray().Single();
        size.GetProperty("name").GetString().ShouldBe("Size");
        size.GetProperty("states").EnumerateArray().Select(item => item.GetString()).ShouldBe(new[] { "Big" });
    }

    [Fact]
    public void Describe_HumanOutput_ListsVariablesWithTypesAndValues()
    {
        string projectPath = CreateHudProject();

        CliTestHelper result = CliTestHelper.Run("describe", projectPath, "Hud", "--instance", "Label");

        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardOutput.ShouldContain("Label.Text");
        result.StandardOutput.ShouldContain("Left, Center, Right");
        result.StandardOutput.ShouldContain("Size: Big");
    }

    [Fact]
    public void Describe_OlderProject_NamesTheVariablesItsVersionHides()
    {
        string projectPath = Path.Combine(TempDirectory, "Old", "Old.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        // A version 4 project saved before ColorOperation existed: the load's back-fill leaves it out.
        XDocument gumx = XDocument.Load(projectPath);
        gumx.Root!.Element("Version")!.Value = "4";
        gumx.Save(projectPath);
        string spritePath = Path.Combine(Path.GetDirectoryName(projectPath)!, "Standards", "Sprite.gutx");
        XDocument sprite = XDocument.Load(spritePath);
        sprite.Descendants("Variable").Where(item => (string?)item.Attribute("Name") == "ColorOperation").Remove();
        sprite.Save(spritePath);

        CliTestHelper text = CliTestHelper.Run("describe", projectPath, "Sprite");
        CliTestHelper json = CliTestHelper.Run("describe", projectPath, "Sprite", "--json");

        text.ExitCode.ShouldBe(0, text.StandardError);
        text.StandardOutput.ShouldContain("Not available at project version 4:");
        text.StandardOutput.ShouldMatch(@"\n  ColorOperation +needs version 5\r?\n");
        using JsonDocument document = JsonDocument.Parse(json.StandardOutput);
        document.RootElement.GetProperty("projectVersion").GetInt32().ShouldBe(4);
        JsonElement hidden = document.RootElement.GetProperty("hiddenByVersion").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == "ColorOperation");
        hidden.GetProperty("versionNeeded").GetInt32().ShouldBe(5);
    }

    [Fact]
    public void Describe_CurrentProject_PrintsNoVersionNote()
    {
        string projectPath = CreateHudProject();

        CliTestHelper text = CliTestHelper.Run("describe", projectPath, "Sprite");
        CliTestHelper json = CliTestHelper.Run("describe", projectPath, "Sprite", "--json");

        text.StandardOutput.ShouldNotContain("Not available");
        using JsonDocument document = JsonDocument.Parse(json.StandardOutput);
        document.RootElement.TryGetProperty("hiddenByVersion", out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Nope", null, "Nope")]
    [InlineData("Hud", "Nope", "Nope")]
    public void Describe_UnknownElementOrInstance_ExitsWith2(string element, string? instance, string expectedInMessage)
    {
        string projectPath = CreateHudProject();

        CliTestHelper result = instance == null
            ? CliTestHelper.Run("describe", projectPath, element)
            : CliTestHelper.Run("describe", projectPath, element, "--instance", instance);

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain(expectedInMessage);
    }

    private static (string Name, string Type)[] ReadFields(JsonElement operation, string list) =>
        operation.GetProperty(list).EnumerateArray()
            .Select(field => (field.GetProperty("name").GetString()!, field.GetProperty("type").GetString()!))
            .ToArray();

    [Fact]
    public void EditSchema_Json_ListsEveryOpWithItsTypedFields()
    {
        CliTestHelper result = CliTestHelper.Run("edit", "--schema", "--json");

        result.ExitCode.ShouldBe(0, result.StandardError);
        using JsonDocument document = JsonDocument.Parse(result.StandardOutput);
        document.RootElement.GetProperty("version").GetInt32().ShouldBe(1);
        ReadFields(document.RootElement, "optional").ShouldBe(new[] { ("colorSets", "object") });
        JsonElement setVariable = document.RootElement.GetProperty("operations").EnumerateArray()
            .Single(item => item.GetProperty("op").GetString() == "setVariable");
        ReadFields(setVariable, "required").ShouldBe(new[] { ("element", "string"), ("name", "string"), ("value", "any") });
        ReadFields(setVariable, "optional").ShouldBe(new[] { ("state", "string"), ("category", "string"), ("allowHidden", "bool") });
        document.RootElement.GetProperty("operations").EnumerateArray()
            .Select(item => item.GetProperty("op").GetString()).ShouldContain("removeInstance");
        JsonElement extract = document.RootElement.GetProperty("operations").EnumerateArray()
            .Single(item => item.GetProperty("op").GetString() == "extractToComponent");
        ReadFields(extract, "required")
            .ShouldBe(new[] { ("element", "string"), ("instance", "string"), ("name", "string"), ("replace", "bool") });
        JsonElement references = document.RootElement.GetProperty("operations").EnumerateArray()
            .Single(item => item.GetProperty("op").GetString() == "setVariableReferences");
        ReadFields(references, "required").ShouldBe(new[] { ("element", "string"), ("lines", "string[]") });
        ReadFields(references, "optional")
            .ShouldBe(new[] { ("instance", "string"), ("state", "string"), ("category", "string"), ("allowHidden", "bool") });
        JsonElement projectProperty = document.RootElement.GetProperty("operations").EnumerateArray()
            .Single(item => item.GetProperty("op").GetString() == "setProjectProperty");
        ReadFields(projectProperty, "required").ShouldBe(new[] { ("name", "string"), ("value", "any") });
    }

    [Fact]
    public void EditSchema_EveryTypedField_RejectsAValueOfAnotherType()
    {
        CliTestHelper schema = CliTestHelper.Run("edit", "--schema", "--json");
        schema.ExitCode.ShouldBe(0, schema.StandardError);
        using JsonDocument document = JsonDocument.Parse(schema.StandardOutput);
        Dictionary<string, object?> validValues = new() { ["string"] = "x", ["bool"] = true, ["any"] = null, ["string[]"] = new[] { "x" }, ["int"] = 0, ["number"] = 0, ["object"] = new { Width = 1 }, ["string | string[]"] = "x", ["object[]"] = new[] { new { name = "x" } } };
        Dictionary<string, object> wrongValues = new() { ["string"] = 5, ["bool"] = "true", ["string[]"] = new[] { 5 }, ["int"] = "0", ["number"] = "0", ["object"] = new[] { "x" }, ["string | string[]"] = new[] { 5 }, ["object[]"] = new[] { "x" } };
        int checkedFields = 0;

        foreach (JsonElement operation in document.RootElement.GetProperty("operations").EnumerateArray())
        {
            string op = operation.GetProperty("op").GetString()!;
            (string Name, string Type)[] required = ReadFields(operation, "required");
            (string Name, string Type)[] fields = required.Concat(ReadFields(operation, "optional")).ToArray();
            foreach ((string name, string type) in fields.Where(field => field.Type != "any"))
            {
                Dictionary<string, object?> body = new() { ["op"] = op };
                foreach ((string requiredName, string requiredType) in required)
                {
                    body[requiredName] = validValues[requiredType];
                }
                body[name] = wrongValues[type];

                ProjectEditResult result = EditCommand.CreateEditService().Apply(new GumProjectSave(),
                    JsonSerializer.Serialize(new { version = 1, operations = new[] { body } }));

                result.Failure.ShouldBe(ProjectEditFailure.InvalidFile, $"{op}.{name} ({type}) accepted {body[name]}");
                result.Message.ShouldContain($"\"{name}\"");
                checkedFields++;
            }
        }
        checkedFields.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void EditSchema_HumanOutput_ListsOpsAndTypedFields()
    {
        CliTestHelper result = CliTestHelper.Run("edit", "--schema");

        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardOutput.ShouldContain("setVariable");
        result.StandardOutput.ShouldContain("value: any");
        result.StandardOutput.ShouldContain("[state: string]");
        result.StandardOutput.ShouldContain("replace: bool");
        result.StandardOutput.ShouldContain("[colorSets: object]");
    }

    [Fact]
    public void Edit_WithoutSchemaOrArguments_ExitsWith2()
    {
        CliTestHelper result = CliTestHelper.Run("edit");

        result.ExitCode.ShouldBe(2);
    }
}
