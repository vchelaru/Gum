using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// What <c>gumcli edit</c> prints after saving: the changed elements the edit does not name, and a size's units only when
/// the number is probably not what was meant.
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
    // Fills, margins and percents given with their units.
    [InlineData("RelativeToParent", 0, false)]
    [InlineData("RelativeToParent", -20, false)]
    [InlineData("RelativeToChildren", 0, false)]
    [InlineData("PercentageOfParent", 100, false)]
    [InlineData("PercentageOfParent", 60, false)]
    [InlineData("Ratio", 2, false)]
    // Larger than the parent or the content by a number that looks like pixels.
    [InlineData("RelativeToParent", 200, true)]
    [InlineData("RelativeToChildren", 40, true)]
    public void SizeGivenWithItsUnits_ShowsThemOnlyWhenTheNumberLooksLikePixels(string units, int width, bool isPrinted)
    {
        string projectPath = CreateProject(BoxOperations);

        string output = Edit(projectPath,
            $$"""{ "op": "setVariables", "element": "Menu", "instance": "Box", "values": { "Width": {{width}}, "WidthUnits": "{{units}}" } }""").StandardOutput;

        output.Contains($"Menu: Box.Width = {width} (Box.WidthUnits = {units}: ").ShouldBe(isPrinted, output);
    }

    [Theory]
    // Only the number, on units an earlier edit chose.
    [InlineData("PercentageOfParent", "\"Width\": 60", true)]
    [InlineData("PercentageOfParent", "\"Width\": 100", false)]
    [InlineData("Ratio", "\"Width\": 200", true)]
    [InlineData("Ratio", "\"Width\": 1", false)]
    // Only the units, on the 50 or 100 that was pixels.
    [InlineData("Absolute", "\"WidthUnits\": \"PercentageOfParent\"", true)]
    [InlineData("Absolute", "\"WidthUnits\": \"Ratio\"", true)]
    [InlineData("Absolute", "\"WidthUnits\": \"ScreenPixel\"", false)]
    [InlineData("Absolute", "\"WidthUnits\": \"PercentageOfParent\"", true, 100)]
    public void OneHalfOfASize_ShowsTheUnitsUnlessItFills(string unitsBefore, string value, bool isPrinted, int widthBefore = 50)
    {
        string projectPath = CreateProject(BoxOperations
            + $$""", { "op": "setVariables", "element": "Menu", "instance": "Box", "values": { "Width": {{widthBefore}}, "WidthUnits": "{{unitsBefore}}" } }""");

        string output = Edit(projectPath, $$"""{ "op": "setVariables", "element": "Menu", "instance": "Box", "values": { {{value}} } }""").StandardOutput;

        output.Contains("Menu: Box.Width = ").ShouldBe(isPrinted, output);
    }

    [Fact]
    public void SizesInTheSameUnits_ShareOneLinePerElement()
    {
        string projectPath = CreateProject(BoxOperations + """
            , { "op": "addInstance", "element": "Menu", "name": "Second", "type": "Rectangle" },
            { "op": "addComponent", "name": "Other" }
            """);

        string output = Edit(projectPath, """
            { "op": "setVariables", "element": "Menu", "instance": ["Box", "Second"], "values": { "Width": 40, "WidthUnits": "RelativeToChildren" } },
            { "op": "setVariables", "element": "Menu", "instance": "Box", "values": { "Height": 30, "HeightUnits": "RelativeToParent" } },
            { "op": "setVariables", "element": "Menu", "instance": "Second", "values": { "Height": 20, "HeightUnits": "RelativeToChildren" } },
            { "op": "setVariables", "element": "Other", "values": { "Width": 50, "WidthUnits": "RelativeToChildren" } }
            """).StandardOutput;

        output.ShouldContain("Menu: 3 sizes in RelativeToChildren (pixels added to the size of its content, 0 fits the content): "
            + "Box.Width = 40, Second.Width = 40, Second.Height = 20" + Environment.NewLine);
        output.ShouldContain("Menu: Box.Height = 30 (Box.HeightUnits = RelativeToParent: ");
        output.ShouldContain("Other: Width = 50 (WidthUnits = RelativeToChildren: ");
        output.Split("RelativeToChildren").Length.ShouldBe(3, output);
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
