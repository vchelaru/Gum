using Shouldly;

namespace Gum.Cli.Tests;

/// <summary><c>colorSets</c> of an operations file (#9985).</summary>
public class EditColorSetsTests : BaseTestClass, IClassFixture<PreparedProjectFixture>
{
    private const string Sets = """
        { "Dark": { "accent": "#3FA7D6", "text": "#FFFFFF" }, "White": { "accent": "#C2410C", "text": "#222222" } }
        """;

    private const string Setup = """
        { "op": "addComponent", "name": "Card" },
        { "op": "addInstance", "element": "Card", "name": "Panel", "type": "Rectangle", "values": { "IsFilled": true } },
        { "op": "addInstance", "element": "Card", "name": "Title", "type": "Text" },
        { "op": "addCategory", "element": "Card", "name": "Size" },
        { "op": "addState", "element": "Card", "category": "Size", "name": "Big" }
        """;

    private const string AddColorsAndStates = """
        { "op": "addInstance", "element": "Styles", "name": "DarkAccent", "type": "Rectangle", "parent": "Colors", "values": { "IsFilled": true, "FillColor": "#3FA7D6" } },
        { "op": "addInstance", "element": "Styles", "name": "DarkText", "type": "Rectangle", "parent": "Colors", "values": { "IsFilled": true, "FillColor": "#FFFFFF" } },
        { "op": "addInstance", "element": "Styles", "name": "WhiteAccent", "type": "Rectangle", "parent": "Colors", "values": { "IsFilled": true, "FillColor": "#C2410C" } },
        { "op": "addInstance", "element": "Styles", "name": "WhiteText", "type": "Rectangle", "parent": "Colors", "values": { "IsFilled": true, "FillColor": "#222222" } },
        """;

    private const string AddColorSetStates = """
        { "op": "addCategory", "element": "Card", "name": "ColorSet" },
        { "op": "addState", "element": "Card", "category": "ColorSet", "name": "Dark" },
        { "op": "addState", "element": "Card", "category": "ColorSet", "name": "White" }
        """;

    private readonly PreparedProjectFixture _projects;

    public EditColorSetsTests(PreparedProjectFixture projects) => _projects = projects;

    [Fact]
    public void ColorSets_WriteTheSameFilesAsSeparateOperations()
    {
        const string hud = """
            { "op": "addScreen", "name": "Hud" },
            { "op": "addInstance", "element": "Hud", "name": "First", "type": "Card" },
            { "op": "addInstance", "element": "Hud", "name": "Second", "type": "Card", "values": { "ColorSetState": "White" } }
            """;
        string separate = CreateProject("Separate");
        string sets = CreateProject("Sets");

        Edit(separate, null, $$"""
            {{AddColorsAndStates}}
            { "op": "setVariables", "element": "Card", "instance": "Panel", "values": { "Width": 90 } },
            {{AddColorSetStates}},
            {{SetReferences("Panel", "FillColor = Components/Styles.{0}Accent.FillColor", "StrokeColor = Components/Styles.{0}Text.FillColor")}},
            { "op": "addInstance", "element": "Card", "name": "Row", "type": "Container" },
            { "op": "addInstance", "element": "Card", "name": "Label", "type": "Text", "parent": "Row", "values": { "Text": "@home" } },
            {{SetReferences("Label", "Color = Components/Styles.{0}Text.FillColor")}},
            {{hud}}
            """);
        Edit(sets, Sets, $$"""
            { "op": "setVariables", "element": "Card", "instance": "Panel", "values": { "FillColor": "@accent", "Width": 90, "StrokeColor": "@text" } },
            { "op": "addInstance", "element": "Card", "name": "Row", "type": "Container", "children": [
              { "name": "Label", "type": "Text", "values": { "Text": "@home", "Color": "@text" } } ] },
            {{hud}}
            """);

        ShouldHaveSameFiles(ReadFiles(sets), ReadFiles(separate));
    }

    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "Card", "name": "Title.Color", "value": "@accent" }""", "Title")]
    [InlineData("""{ "op": "copyInstance", "element": "Card", "instance": "Title", "newName": "Copy", "values": { "Color": "@accent" } }""", "Copy")]
    public void AColorName_WorksInEveryOperationThatSetsAColor(string operation, string instance)
    {
        string projectPath = CreateProject("Project");

        Edit(projectPath, Sets, operation);

        string card = ReadCard(projectPath);
        card.ShouldContain("Color = Components/Styles.DarkAccent.FillColor");
        card.ShouldContain("Color = Components/Styles.WhiteAccent.FillColor");
        card.ShouldContain($"{instance}.VariableReferences");
    }

    [Fact]
    public void AColorName_ReplacesTheReferenceOfTheSameVariableAndKeepsTheOthers()
    {
        string projectPath = CreateProject("Project");
        Edit(projectPath, Sets, """
            { "op": "setVariables", "element": "Card", "instance": "Panel", "values": { "FillColor": "@accent", "StrokeColor": "@accent" } }
            """);

        Edit(projectPath, Sets, """
            { "op": "setVariable", "element": "Card", "name": "Panel.FillColor", "value": "@text" }
            """);

        string card = ReadCard(projectPath);
        card.ShouldNotContain("FillColor = Components/Styles.DarkAccent.FillColor");
        card.ShouldNotContain("FillColor = Components/Styles.WhiteAccent.FillColor");
        card.ShouldContain("FillColor = Components/Styles.DarkText.FillColor");
        card.ShouldContain("FillColor = Components/Styles.WhiteText.FillColor");
        card.ShouldContain("StrokeColor = Components/Styles.DarkAccent.FillColor");
        card.ShouldContain("StrokeColor = Components/Styles.WhiteAccent.FillColor");
    }

    [Fact]
    public void TheSameSetsAgain_ChangeNothing()
    {
        const string operation = """
            { "op": "setVariables", "element": "Card", "instance": "Panel", "values": { "FillColor": "@accent" } }
            """;
        string projectPath = CreateProject("Project");
        Edit(projectPath, Sets, operation);
        Dictionary<string, byte[]> before = ReadFiles(projectPath);

        Edit(projectPath, Sets, operation);

        ShouldHaveSameFiles(ReadFiles(projectPath), before);
    }

    [Theory]
    // A color of the sets has another value in Styles.
    [InlineData("""{ "Dark": { "accent": "#3FA7D6" }, "White": { "accent": "#00FF00" } }""",
        "error: colorSets: \"Styles\" already has a \"WhiteAccent\", and its color is #C2410C, not #00FF00.")]
    // The component's states are those of other sets.
    [InlineData("""{ "Dark": { "accent": "#3FA7D6" }, "Red": { "accent": "#FF0000" } }""",
        "\"Card\" already has a category \"ColorSet\" with the states Dark, White, but the color sets are Dark, Red.")]
    [InlineData("""{ "White": { "accent": "#C2410C" }, "Dark": { "accent": "#3FA7D6" } }""",
        "\"Card\" already has a category \"ColorSet\" with the states Dark, White, but the color sets are White, Dark.")]
    public void OtherSetsLater_AreRefused(string sets, string expectedMessage)
    {
        const string operation = """
            { "op": "setVariables", "element": "Card", "instance": "Panel", "values": { "FillColor": "@accent" } }
            """;
        string projectPath = CreateProject("Project");
        Edit(projectPath, Sets, operation);

        ShouldFail(projectPath, sets, operation, exitCode: 1, expectedMessage);
    }

    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "Card", "name": "Panel.FillColor", "value": "@accnt" }""",
        "operations[0] (setVariable \"Card\" \"Panel.FillColor\"): the color sets have no color \"accnt\". They have: accent, text.")]
    [InlineData("""{ "op": "addInstance", "element": "Card", "name": "Row", "type": "Container", "children": [ { "name": "Deep", "type": "Text", "values": { "Color": "@accnt" } } ] }""",
        "operations[0].children[0] (addInstance \"Card\" \"Deep.Color\"): the color sets have no color \"accnt\".")]
    [InlineData("""{ "op": "setVariables", "element": "Card", "category": "Size", "state": "Big", "instance": "Panel", "values": { "FillColor": "@accent" } }""",
        "operations[0] (setVariables \"Card\" \"Panel.FillColor\"): \"@accent\" can only be set in the default state.")]
    [InlineData("""{ "op": "setVariable", "element": "Rectangle", "name": "FillColor", "value": "@accent" }""",
        "\"Rectangle\" is a standard element, so it cannot use \"@accent\". Set it in a Screen or Component.")]
    [InlineData("""{ "op": "setVariable", "element": "Styles", "name": "DarkText.FillColor", "value": "@accent" }""",
        "\"Styles\" holds the colors of the sets, so it cannot use \"@accent\".")]
    [InlineData("""{ "op": "addComponent", "name": "Fancy", "baseType": "Card" }, { "op": "setVariable", "element": "Card", "name": "Panel.FillColor", "value": "@accent" }, { "op": "setVariable", "element": "Fancy", "name": "Title.Color", "value": "@accent" }""",
        "operations[2] (setVariable \"Fancy\" \"Title.Color\"): the category \"ColorSet\" comes from \"Card\", so \"@accent\" cannot be set in \"Fancy\".")]
    public void AColorNameThatCannotBeUsed_IsRefused(string operations, string expectedMessage) =>
        ShouldFail(CreateProject("Project"), Sets, operations, exitCode: 1, expectedMessage);

    // An instance of Fancy that picks White would show the White of Fancy's own category only, not that of Card's parts.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AColorNameInABaseWhoseDerivedComponentHasTheSets_IsRefused(bool inOneFile)
    {
        const string derived = """
            { "op": "addComponent", "name": "Fancy", "baseType": "Card" },
            { "op": "addInstance", "element": "Fancy", "name": "Bar", "type": "Rectangle", "values": { "FillColor": "@accent" } }
            """;
        const string inBase = """{ "op": "setVariable", "element": "Card", "name": "Panel.FillColor", "value": "@accent" }""";
        string projectPath = CreateProject("Project");
        if (!inOneFile)
        {
            Edit(projectPath, Sets, derived);
        }

        ShouldFail(projectPath, Sets, inOneFile ? $"{derived}, {inBase}" : inBase, exitCode: 1,
            $"operations[{(inOneFile ? 2 : 0)}] (setVariable \"Card\" \"Panel.FillColor\"): "
                + "\"Fancy\" derives from \"Card\" and has its own category \"ColorSet\", so \"@accent\" cannot be set in \"Card\".");
    }

    [Fact]
    public void AColorName_WorksInMoveInstanceToElement()
    {
        string projectPath = CreateProject("Project");

        Edit(projectPath, Sets, """
            { "op": "addComponent", "name": "Source" },
            { "op": "addInstance", "element": "Source", "name": "Moved", "type": "Rectangle" },
            { "op": "moveInstanceToElement", "element": "Source", "instance": "Moved", "toElement": "Card", "values": { "FillColor": "@accent" } }
            """);

        string card = ReadCard(projectPath);
        card.ShouldContain("Moved.VariableReferences");
        card.ShouldContain("FillColor = Components/Styles.DarkAccent.FillColor");
        card.ShouldContain("FillColor = Components/Styles.WhiteAccent.FillColor");
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(projectPath)!, "Components", "Source.gucx")).ShouldNotContain("ColorSet");
    }

    [Theory]
    [InlineData("""{ "Dark": { "accent": "#111111", "text": "#FFFFFF" }, "White": { "accent": "#222222" } }""", "the set \"White\" has no color \"text\", which \"Dark\" has.")]
    [InlineData("""{ "Dark": { "accent": "#111111" }, "White": { "accent": "#222222", "text": "#000000" } }""", "the set \"Dark\" has no color \"text\", which \"White\" has.")]
    [InlineData("""{ "Dark": { "accent": "red" } }""", "the set \"Dark\": \"red\" is not a color for \"accent\". Use \"#RRGGBB\".")]
    [InlineData("""{ "Dark": { "accent": "#11223380" } }""", "the set \"Dark\": \"accent\" has no alpha")]
    [InlineData("""{ "Dark": { "accent": "#111111", "Accent": "#222222" } }""", "two colors would be named \"DarkAccent\" in \"Styles\".")]
    [InlineData("""{ "Dark": { "muted-text": "#111111" } }""", "\"muted-text\" is not a valid name. Use letters, digits and underscores, and start with a letter.")]
    [InlineData("""{ "Very dark": { "text": "#111111" } }""", "\"Very dark\" is not a valid name.")]
    [InlineData("""{ "Dark": {} }""", "the set \"Dark\" must be an object of color names and values.")]
    [InlineData("""{ "Dark": "#111111" }""", "the set \"Dark\" must be an object of color names and values.")]
    [InlineData("{}", "must be an object of sets")]
    [InlineData("[]", "must be an object of sets")]
    public void SetsThatAreNotValid_AreRefused(string sets, string expectedMessage) =>
        ShouldFail(CreateProject("Project"), sets, """{ "op": "addScreen", "name": "Hud" }""", exitCode: 2, "error: colorSets: ", expectedMessage);

    [Fact]
    public void AProjectWithoutStyles_IsRefused()
    {
        string projectPath = Path.Combine(TempDirectory, "Empty", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);

        ShouldFail(projectPath, Sets, Setup, exitCode: 1,
            "error: colorSets: the project has no component named \"Styles\", which holds the colors.");
    }

    [Fact]
    public void AFailureAfterAColorWasUsed_SavesNothing() =>
        ShouldFail(CreateProject("Project"), Sets, """
            { "op": "setVariable", "element": "Card", "name": "Panel.FillColor", "value": "@accent" },
            { "op": "setVariable", "element": "Card", "name": "Panel.Widht", "value": 5 }
            """, exitCode: 1, "operations[1]");

    [Fact]
    public void AFileWithoutSets_ReadsAColorNameAsBefore()
    {
        string projectPath = CreateProject("Project");
        ShouldFail(projectPath, null, """{ "op": "setVariable", "element": "Card", "name": "Panel.FillColor", "value": "@accent" }""",
            exitCode: 1, "\"@accent\" is not a color for \"Panel.FillColor\". Use \"#RRGGBB\"");
        Dictionary<string, byte[]> before = ReadFiles(projectPath);

        Edit(projectPath, null, """
            { "op": "setVariables", "element": "Card", "instance": "Title", "values": { "Text": "@home", "Color": "#3FA7D6" } }
            """);

        ReadFiles(projectPath).Where(file => !file.Value.SequenceEqual(before[file.Key])).Select(file => file.Key)
            .ShouldBe(new[] { "Components/Card.gucx" });
        ReadCard(projectPath).ShouldNotContain("ColorSet");
    }

    // The lines in the default state, which shows the first set, and in the state of each set.
    private static string SetReferences(string instance, params string[] lines)
    {
        string Lines(string set) => string.Join(", ", lines.Select(line => $"\"{string.Format(line, set)}\""));
        string start = $"{{ \"op\": \"setVariableReferences\", \"element\": \"Card\", \"instance\": \"{instance}\"";
        return $$"""
            {{start}}, "lines": [ {{Lines("Dark")}} ] },
            {{start}}, "category": "ColorSet", "state": "Dark", "lines": [ {{Lines("Dark")}} ] },
            {{start}}, "category": "ColorSet", "state": "White", "lines": [ {{Lines("White")}} ] }
            """;
    }

    private string CreateProject(string folder) =>
        _projects.Copy("Card", Path.Combine(TempDirectory, folder), "MyProject.gumx", path =>
        {
            CliTestHelper.Run("new", path).ExitCode.ShouldBe(0);
            PreparedProjectFixture.KeepOnly(path, "Styles");
            Edit(path, null, Setup);
        });

    private void ShouldFail(string projectPath, string? colorSets, string operations, int exitCode, params string[] expectedMessages)
    {
        Dictionary<string, byte[]> before = ReadFiles(projectPath);

        CliTestHelper result = Edit(projectPath, colorSets, operations, exitCode);

        foreach (string expectedMessage in expectedMessages)
        {
            result.StandardError.ShouldContain(expectedMessage);
        }
        ShouldHaveSameFiles(ReadFiles(projectPath), before);
    }

    private CliTestHelper Edit(string projectPath, string? colorSets, string operations, int expectedExitCode = 0)
    {
        string operationsPath = Path.Combine(TempDirectory, "operations.json");
        string setsField = colorSets == null ? "" : $"\"colorSets\": {colorSets}, ";
        File.WriteAllText(operationsPath, $$"""{ "version": 1, {{setsField}}"operations": [ {{operations}} ] }""");
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, operationsPath);
        result.ExitCode.ShouldBe(expectedExitCode, result.StandardOutput + result.StandardError);
        return result;
    }

    private static string ReadCard(string projectPath) =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(projectPath)!, "Components", "Card.gucx"));

    private static void ShouldHaveSameFiles(Dictionary<string, byte[]> actual, Dictionary<string, byte[]> expected)
    {
        actual.Keys.ShouldBe(expected.Keys, ignoreOrder: true);
        foreach ((string file, byte[] content) in expected)
        {
            System.Text.Encoding.UTF8.GetString(actual[file]).ShouldBe(System.Text.Encoding.UTF8.GetString(content), file);
        }
    }

    private static Dictionary<string, byte[]> ReadFiles(string projectPath)
    {
        string directory = Path.GetDirectoryName(projectPath)!;
        return ProjectFiles.Read(directory)
            .ToDictionary(file => Path.GetRelativePath(directory, file.Key).Replace('\\', '/'), file => file.Value);
    }
}
