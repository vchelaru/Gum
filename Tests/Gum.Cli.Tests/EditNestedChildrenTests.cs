using Shouldly;

namespace Gum.Cli.Tests;

/// <summary><c>children</c> of <c>addInstance</c> (#9985).</summary>
public class EditNestedChildrenTests : BaseTestClass, IClassFixture<PreparedProjectFixture>
{
    // Badge has a state to pick, Frame puts its children in a slot, and FancyCard gets a copy of each instance of Card.
    private const string Setup = """
        { "op": "addComponent", "name": "Badge" },
        { "op": "addInstance", "element": "Badge", "name": "Label", "type": "Text" },
        { "op": "exposeVariable", "element": "Badge", "instance": "Label", "variable": "Text", "name": "Caption" },
        { "op": "addCategory", "element": "Badge", "name": "Level" },
        { "op": "addState", "element": "Badge", "category": "Level", "name": "Low" },
        { "op": "addComponent", "name": "Frame" },
        { "op": "addInstance", "element": "Frame", "name": "Slot", "type": "Container" },
        { "op": "setVariable", "element": "Frame", "name": "DefaultChildContainer", "value": "Slot" },
        { "op": "addComponent", "name": "Card" },
        { "op": "addCategory", "element": "Card", "name": "Size" },
        { "op": "addState", "element": "Card", "category": "Size", "name": "Small" },
        { "op": "addState", "element": "Card", "category": "Size", "name": "Big" },
        { "op": "addComponent", "name": "FancyCard", "baseType": "Card" }
        """;

    private readonly PreparedProjectFixture _projects;

    public EditNestedChildrenTests(PreparedProjectFixture projects) => _projects = projects;

    [Fact]
    public void Children_WriteTheSameFilesAsSeparateOperations()
    {
        const string after = """
            { "op": "setVariables", "element": "Card", "category": "Size", "state": "Big", "instance": "Icon", "values": { "Width": 90 } },
            { "op": "addInstance", "element": "Card", "name": "Last", "type": "Badge", "parent": "Row" }
            """;
        string separate = CreateProject("Separate");
        string nested = CreateProject("Nested");
        Dictionary<string, byte[]> before = ReadFiles(separate);

        Edit(separate, $$"""
            { "op": "addInstance", "element": "Card", "name": "Panel", "type": "Frame", "dock": "Fill", "margin": 8 },
            { "op": "addInstance", "element": "Card", "name": "Row", "type": "Container", "parent": "Panel", "values": { "ChildrenLayout": "LeftToRightStack" } },
            { "op": "addInstance", "element": "Card", "name": "Icon", "type": "Rectangle", "parent": "Row", "values": { "FillColor": "#5C3E2C80", "Width": 32.5 } },
            { "op": "addInstance", "element": "Card", "name": "Count", "type": "Badge", "parent": "Row", "values": { "Caption": "é \"3\"", "LevelState": "Low" } },
            { "op": "addInstance", "element": "Card", "name": "Title", "type": "Text", "parent": "Panel", "anchor": "Top" },
            {{after}}
            """);
        Edit(nested, $$"""
            { "op": "addInstance", "element": "Card", "name": "Panel", "type": "Frame", "dock": "Fill", "margin": 8, "children": [
              { "name": "Row", "type": "Container", "values": { "ChildrenLayout": "LeftToRightStack" }, "children": [
                { "name": "Icon", "type": "Rectangle", "values": { "FillColor": "#5C3E2C80", "Width": 32.5 } },
                { "name": "Count", "type": "Badge", "values": { "Caption": "é \"3\"", "LevelState": "Low" }, "children": [] } ] },
              { "name": "Title", "type": "Text", "anchor": "Top" } ] },
            {{after}}
            """);

        Dictionary<string, byte[]> expected = ReadFiles(separate);
        Dictionary<string, byte[]> actual = ReadFiles(nested);
        expected.Where(file => !file.Value.SequenceEqual(before[file.Key])).Select(file => file.Key).Order()
            .ShouldBe(new[] { "Components/Card.gucx", "Components/FancyCard.gucx" });
        actual.Keys.ShouldBe(expected.Keys, ignoreOrder: true);
        foreach ((string file, byte[] content) in expected)
        {
            actual[file].ShouldBe(content, file);
        }
    }

    [Theory]
    // The file is not valid.
    [InlineData("""{ "name": "Deep", "type": "Text", "element": "Card" }""", 2, "\"Deep\"", "a child takes no \"element\"")]
    [InlineData("""{ "name": "Deep", "type": "Text", "parent": "Panel" }""", 2, "\"Deep\"", "a child takes no \"parent\"")]
    [InlineData("""{ "op": "setVariable", "name": "Deep", "type": "Text" }""", 2, "\"Deep\"", "a child takes no \"op\"")]
    [InlineData("""{ "name": "Deep", "type": "Text", "colour": "Red" }""", 2, "\"Deep\"", "addInstance has an unknown field \"colour\"")]
    [InlineData("""{ "type": "Text" }""", 2, null, "addInstance needs \"name\"")]
    // The operation cannot apply.
    [InlineData("""{ "name": "Deep", "type": "Text", "values": { "Widht": 5 } }""", 1, "\"Deep.Widht\"", "\"Widht\"")]
    [InlineData("""{ "name": "Panel", "type": "Text" }""", 1, "\"Panel\"", "Panel")]
    public void AChildThatFails_IsNamedWithItsPathAndNothingIsSaved(string child, int exitCode, string? name, string expectedMessage)
    {
        string projectPath = CreateProject("Project");
        Dictionary<string, byte[]> before = ReadFiles(projectPath);

        CliTestHelper result = Edit(projectPath, $$"""
            { "op": "addInstance", "element": "Card", "name": "Panel", "type": "Container", "children": [
              { "name": "First", "type": "Text" },
              { "name": "Row", "type": "Container", "children": [ {{child}} ] } ] }
            """, exitCode);

        string error = result.StandardError.Split('\n').Single(line => line.StartsWith("error:"));
        error.ShouldStartWith($"error: operations[0].children[1].children[0] (addInstance \"Card\"{(name == null ? "" : " " + name)}): ");
        error.ShouldContain(expectedMessage);
        Dictionary<string, byte[]> after = ReadFiles(projectPath);
        after.Keys.ShouldBe(before.Keys, ignoreOrder: true);
        after.ShouldAllBe(file => file.Value.SequenceEqual(before[file.Key]));
    }

    [Fact]
    public void AnOperationAfterOneWithChildren_KeepsItsPlaceInTheMessage()
    {
        string projectPath = CreateProject("Project");

        CliTestHelper result = Edit(projectPath, """
            { "op": "addInstance", "element": "Card", "name": "Panel", "type": "Container", "children": [
              { "name": "First", "type": "Text" }, { "name": "Second", "type": "Text" } ] },
            { "op": "setVariable", "element": "Card", "name": "Widht", "value": 5 }
            """, expectedExitCode: 1);

        result.StandardError.ShouldContain("error: operations[1] (setVariable \"Card\" \"Widht\"): ");
    }

    private string CreateProject(string folder) =>
        _projects.Copy("Card", Path.Combine(TempDirectory, folder), "MyProject.gumx", path =>
        {
            CliTestHelper.Run("new", path, "--template", "empty").ExitCode.ShouldBe(0);
            Edit(path, Setup);
        });

    private CliTestHelper Edit(string projectPath, string operations, int expectedExitCode = 0)
    {
        string operationsPath = Path.Combine(TempDirectory, "operations.json");
        File.WriteAllText(operationsPath, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, operationsPath);
        result.ExitCode.ShouldBe(expectedExitCode, result.StandardOutput + result.StandardError);
        return result;
    }

    private static Dictionary<string, byte[]> ReadFiles(string projectPath)
    {
        string directory = Path.GetDirectoryName(projectPath)!;
        return ProjectFiles.Read(directory)
            .ToDictionary(file => Path.GetRelativePath(directory, file.Key).Replace('\\', '/'), file => file.Value);
    }
}
