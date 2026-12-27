using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// What <c>gumcli edit</c> prints after saving: the changed elements the edit does not name, and the sizes it changed by an amount.
/// </summary>
public class EditReportTests : BaseTestClass
{
    [Fact]
    public void ElementsChangedThroughReferences_AreNamed()
    {
        string projectPath = CreateProject("""
            { "op": "addComponent", "name": "Colors" },
            { "op": "addVariable", "element": "Colors", "name": "Size", "type": "float", "value": 10 },
            { "op": "addComponent", "name": "A" },
            { "op": "setVariableReferences", "element": "A", "lines": ["Width = Components/Colors.Size"] },
            { "op": "addComponent", "name": "Unrelated" }
            """);

        CliTestHelper result = Edit(projectPath, """{ "op": "setVariable", "element": "Colors", "name": "Size", "value": 20 }""");

        result.StandardOutput.ShouldContain("Also changed 1 element the edit does not name: A" + Environment.NewLine);
    }

    [Fact]
    public void ElementsOnlyLoadingWouldChange_AreNeitherNamedNorWritten()
    {
        string projectPath = CreateProject("""
            { "op": "addComponent", "name": "Colors" },
            { "op": "addVariable", "element": "Colors", "name": "Size", "type": "float", "value": 10 },
            { "op": "addComponent", "name": "A" },
            { "op": "setVariableReferences", "element": "A", "lines": ["Width = Components/Colors.Size"] },
            { "op": "addComponent", "name": "Unrelated" }
            """);
        string unrelated = Directory.GetFiles(Path.GetDirectoryName(projectPath)!, "Unrelated.guc*", SearchOption.AllDirectories).Single();
        File.AppendAllText(unrelated, "\n");
        byte[] before = File.ReadAllBytes(unrelated);

        CliTestHelper result = Edit(projectPath, """{ "op": "setVariable", "element": "Colors", "name": "Size", "value": 20 }""");

        result.StandardOutput.ShouldContain("Also changed 1 element the edit does not name: A" + Environment.NewLine);
        File.ReadAllBytes(unrelated).ShouldBe(before);
    }

    [Fact]
    public void ManyChangedElements_AreCountedAndShortened()
    {
        string names = string.Join(",\n", "ABCDEFG".Select(name =>
            $$"""{ "op": "addComponent", "name": "{{name}}" }, { "op": "setVariableReferences", "element": "{{name}}", "lines": ["Width = Components/Colors.Size"] }"""));
        string projectPath = CreateProject($$"""
            { "op": "addComponent", "name": "Colors" },
            { "op": "addVariable", "element": "Colors", "name": "Size", "type": "float", "value": 10 },
            {{names}}
            """);

        CliTestHelper result = Edit(projectPath, """{ "op": "setVariable", "element": "Colors", "name": "Size", "value": 20 }""");

        result.StandardOutput.ShouldContain("Also changed 7 elements the edit does not name: A, B, C, D, E and 2 more" + Environment.NewLine);
    }

    // Each operation names every element it changes: by name, by new name, by target.
    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "Colors", "name": "Width", "value": 20 }""")]
    [InlineData("""{ "op": "addComponent", "name": "New" }""")]
    [InlineData("""{ "op": "duplicateComponent", "name": "Colors", "newName": "New" }""")]
    [InlineData("""{ "op": "setVariable", "element": "Colors", "name": "Width", "value": 20 }, { "op": "renameElement", "name": "Colors", "newName": "New" }""")]
    [InlineData("""{ "op": "copyInstance", "element": "Colors", "instance": "Box", "toElement": "Other" }""")]
    [InlineData("""{ "op": "extractToComponent", "element": "Colors", "instance": "Box", "name": "New", "replace": true }""")]
    public void ElementsTheEditNames_AreNotRepeated(string operations)
    {
        string projectPath = CreateProject("""
            { "op": "addComponent", "name": "Colors" },
            { "op": "addInstance", "element": "Colors", "name": "Box", "type": "Rectangle" },
            { "op": "addComponent", "name": "Other" }
            """);

        Edit(projectPath, operations).StandardOutput.ShouldNotContain("Also changed");
    }

    [Theory]
    [InlineData("\"Width\": 40, \"WidthUnits\": \"RelativeToChildren\"")]
    [InlineData("\"Width\": 60")]
    [InlineData("\"WidthUnits\": \"Ratio\"")]
    public void SizeSetOutright_IsNotPrinted(string values)
    {
        string projectPath = CreateProject(BoxOperations
            + """, { "op": "setVariables", "element": "Menu", "instance": "Box", "values": { "Width": 50, "WidthUnits": "PercentageOfParent" } }""");

        string output = Edit(projectPath,
            $$"""{ "op": "setVariables", "element": "Menu", "instance": "Box", "values": { {{values}} } }""").StandardOutput;

        output.ShouldBe($"No errors found.{Environment.NewLine}Saved {projectPath}");
    }

    [Fact]
    public void SizeChangedByAnAmount_IsPrintedWithItsUnits()
    {
        string projectPath = CreateProject(BoxOperations
            + """, { "op": "setVariables", "element": "Menu", "instance": "Box", "values": { "Width": 50, "WidthUnits": "PercentageOfParent" } }""");

        string output = Edit(projectPath, """{ "op": "setVariables", "element": "Menu", "instance": "Box", "add": { "Width": 10 } }""").StandardOutput;

        output.ShouldContain("Menu: Box.Width 50 -> 60 (Box.WidthUnits = PercentageOfParent: percent of the parent's size, 100 fills the parent)" + Environment.NewLine);
    }

    [Fact]
    public void Help_SaysWhichNamesAnInstanceCannotHave() =>
        CliTestHelper.Run("edit", "--help").StandardOutput.ShouldContain("An instance can't have the name of a standard variable, such as Red, Width or Text.");

    [Fact]
    public void Help_SaysThatAChildsOffsetCountsAsContent() =>
        CliTestHelper.Run("edit", "--help").StandardOutput.ShouldContain("a child at Y 12 makes it 12 taller");

    private const string BoxOperations = """
        { "op": "addScreen", "name": "Menu" },
        { "op": "addInstance", "element": "Menu", "name": "Box", "type": "Rectangle" }
        """;

    private string CreateProject(string operations)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, operations);
        return projectPath;
    }

    private CliTestHelper Edit(string projectPath, string operations)
    {
        string operationsPath = Path.Combine(TempDirectory, "ops.json");
        File.WriteAllText(operationsPath, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, operationsPath);
        result.ExitCode.ShouldBe(0, result.StandardError);
        return result;
    }
}
