using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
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

    // Each state of ButtonCategory sets Background's color, and one of them is always applied (#9534).
    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "BUTTON", "name": "Background.Color", "value": "COLOR" }""", "Background.Color")]
    [InlineData("""{ "op": "setVariables", "element": "BUTTON", "instance": "Background", "values": { "Color": "COLOR" } }""", "Background.Color")]
    [InlineData("""{ "op": "setVariable", "element": "BUTTON", "name": "BackColor", "value": "COLOR" }""", "BackColor", false)]
    [InlineData("""{ "op": "setVariable", "element": "Menu", "name": "Play.BackColor", "value": "COLOR" }""", "Play.BackColor")]
    [InlineData("""{ "op": "addInstance", "element": "Menu", "name": "Quit", "type": "BUTTON", "values": { "BackColor": "COLOR" } }""", "Quit.BackColor")]
    [InlineData("""{ "op": "addInstance", "element": "Menu", "name": "Row", "type": "Container", "children": [ { "name": "Quit", "type": "BUTTON", "values": { "BackColor": "COLOR" } } ] }""", "Quit.BackColor")]
    [InlineData("""{ "op": "copyInstance", "element": "Menu", "instance": "Play", "newName": "Quit", "values": { "BackColor": "COLOR" } }""", "Quit.BackColor")]
    [InlineData("""{ "op": "addScreen", "name": "Other" }, { "op": "moveInstanceToElement", "element": "Menu", "instance": "Play", "toElement": "Other", "values": { "BackColor": "COLOR" } }""", "Play.BackColor")]
    public void AColorAnAlwaysAppliedCategorySets_IsRefused(string operations, string name, bool isHexRefused = true)
    {
        const string button = "Controls/ButtonStandard";
        const string reason = "a \"ButtonCategory\" state is always applied on top of this state and sets it.";
        string projectPath = _projects.Copy("Button", Path.Combine(TempDirectory, "Button"), "MyProject.gumx", path =>
        {
            CliTestHelper.Run("new", path).ExitCode.ShouldBe(0);
            PreparedProjectFixture.KeepOnly(path, "Styles", button);
            Edit(path, null, $$"""
                { "op": "exposeVariable", "element": "{{button}}", "instance": "Background", "variable": "Red", "name": "BackRed" },
                { "op": "exposeVariable", "element": "{{button}}", "instance": "Background", "variable": "Green", "name": "BackGreen" },
                { "op": "exposeVariable", "element": "{{button}}", "instance": "Background", "variable": "Blue", "name": "BackBlue" },
                { "op": "addScreen", "name": "Menu" },
                { "op": "addInstance", "element": "Menu", "name": "Play", "type": "{{button}}" }
                """);
        });
        string withName = operations.Replace("BUTTON", button).Replace("COLOR", "@accent");

        // edit accepts a hex value for the button's own exposed name.
        if (isHexRefused)
        {
            ShouldFail(projectPath, null, operations.Replace("BUTTON", button).Replace("COLOR", "#3FA7D6"), exitCode: 1, reason);
        }
        ShouldFail(projectPath, Sets, withName, exitCode: 1, $"\"{name}\" can't be set: {reason}");
    }

    [Theory]
    [InlineData("""{ "op": "addComponent", "name": "Chip", "baseType": "Rectangle" }, { "op": "setVariable", "element": "Chip", "name": "FillColor", "value": "@accent" }""",
        "Chip", null, "FillColor")]
    [InlineData("""
        { "op": "addComponent", "name": "Tag" },
        { "op": "addInstance", "element": "Tag", "name": "Back", "type": "Rectangle" },
        { "op": "exposeVariable", "element": "Tag", "instance": "Back", "variable": "FillRed", "name": "BackRed" },
        { "op": "exposeVariable", "element": "Tag", "instance": "Back", "variable": "FillGreen", "name": "BackGreen" },
        { "op": "exposeVariable", "element": "Tag", "instance": "Back", "variable": "FillBlue", "name": "BackBlue" },
        { "op": "setVariables", "element": "Tag", "values": { "BackColor": "@accent" } }
        """, "Tag", null, "BackColor")]
    [InlineData("""{ "op": "addScreen", "name": "Hud" }, { "op": "addInstance", "element": "Hud", "name": "Back", "type": "Rectangle", "values": { "FillColor": "@accent" } }""",
        "Hud", "Back", "FillColor")]
    public void AColorName_LinksTheDefaultStateAndEveryColorSetState(string operations, string elementName, string? instance, string variable)
    {
        string projectPath = CreateProject("Project");

        Edit(projectPath, Sets, operations);

        ElementSave element = Load(projectPath).AllElements.Single(item => item.Name == elementName);
        StateSaveCategory category = element.Categories.Single(item => item.Name == "ColorSet");
        category.States.Select(state => state.Name).ShouldBe(new[] { "Dark", "White" });
        InstanceSave? owner = instance == null ? null : element.GetInstance(instance);
        OwnReferenceLines.Get(element.DefaultState, owner).ShouldBe(new[] { $"{variable} = Components/Styles.DarkAccent.FillColor" });
        OwnReferenceLines.Get(category.States[0], owner).ShouldBe(new[] { $"{variable} = Components/Styles.DarkAccent.FillColor" });
        OwnReferenceLines.Get(category.States[1], owner).ShouldBe(new[] { $"{variable} = Components/Styles.WhiteAccent.FillColor" });
    }

    [Theory]
    // Values, a reference to another color, and the colors of the two sets the other way around.
    [InlineData("""{ "op": "setVariables", "element": "Card", "category": "ColorSet", "state": "White", "instance": "Panel", "values": { "FillColor": "#00FF00" } }""")]
    [InlineData("""{ "op": "setVariable", "element": "Card", "category": "ColorSet", "state": "White", "name": "Panel.FillGreen", "value": 5 }""")]
    [InlineData("""{ "op": "setVariableReferences", "element": "Card", "category": "ColorSet", "state": "White", "instance": "Panel", "lines": [ "FillColor = Title.Color" ] }""")]
    [InlineData("""
        { "op": "setVariableReferences", "element": "Card", "category": "ColorSet", "state": "Dark", "instance": "Panel", "lines": [ "FillColor = Components/Styles.WhiteText.FillColor" ] },
        { "op": "setVariableReferences", "element": "Card", "category": "ColorSet", "state": "White", "instance": "Panel", "lines": [ "FillColor = Components/Styles.DarkText.FillColor" ] }
        """)]
    public void AColorSetCategoryWithOtherValuesForTheColor_IsRefused(string handMade)
    {
        string projectPath = CreateProject("Project");
        Edit(projectPath, null, $"{AddColorsAndStates} {AddColorSetStates}, {handMade}");

        ShouldFail(projectPath, Sets, """{ "op": "setVariable", "element": "Card", "name": "Panel.FillColor", "value": "@accent" }""", exitCode: 1,
            "\"Card\"'s category \"ColorSet\" already has its own values for \"Panel.FillColor\", which \"@accent\" would replace.");
    }

    [Fact]
    public void AColorSetCategoryWithValuesOfOtherVariables_KeepsThem()
    {
        string projectPath = CreateProject("Project");
        Edit(projectPath, null, $$"""
            {{AddColorSetStates}},
            { "op": "setVariable", "element": "Card", "category": "ColorSet", "state": "White", "name": "Panel.Width", "value": 77 }
            """);

        Edit(projectPath, Sets, """{ "op": "setVariable", "element": "Card", "name": "Panel.FillColor", "value": "@accent" }""");

        ElementSave card = Load(projectPath).AllElements.Single(item => item.Name == "Card");
        StateSave white = card.Categories.Single(item => item.Name == "ColorSet").States[1];
        white.GetValue("Panel.Width").ShouldBe(77f);
        OwnReferenceLines.Get(white, card.GetInstance("Panel")).ShouldBe(new[] { "FillColor = Components/Styles.WhiteAccent.FillColor" });
    }

    [Theory]
    [InlineData("Panel", "FillColor", "FillRed")]
    [InlineData("Panel", "FillColor", "FillGreen")]
    [InlineData("Panel", "FillColor", "FillBlue")]
    [InlineData("Panel", "StrokeColor", "StrokeGreen")]
    [InlineData("Title", "Color", "Blue")]
    public void AColorWithAReferenceOnOneChannel_IsRefusedLikeAHexValue(string instance, string color, string channel)
    {
        string projectPath = CreateProject("Project");
        Edit(projectPath, null, $$"""
            { "op": "setVariableReferences", "element": "Card", "instance": "{{instance}}", "lines": [ "{{channel}} = 5" ] }
            """);
        string operation = $$"""{ "op": "setVariable", "element": "Card", "name": "{{instance}}.{{color}}", "value": "COLOR" }""";
        string reason = $"the variable reference \"{channel} = 5\" on \"{instance}\" in \"Card\" (Default state) sets it.";

        ShouldFail(projectPath, null, operation.Replace("COLOR", "#3FA7D6"), exitCode: 1, reason);
        ShouldFail(projectPath, Sets, operation.Replace("COLOR", "@accent"), exitCode: 1, $"\"{instance}.{color}\" can't be set: {reason}");
    }

    [Fact]
    public void AColorWithAReferenceOnOneChannelInAColorSetState_IsRefused()
    {
        const string operation = """{ "op": "setVariable", "element": "Card", "name": "Panel.FillColor", "value": "@accent" }""";
        string projectPath = CreateProject("Project");
        Edit(projectPath, Sets, operation + """
            , { "op": "setVariableReferences", "element": "Card", "category": "ColorSet", "state": "White", "instance": "Panel",
              "lines": [ "FillColor = Components/Styles.WhiteAccent.FillColor", "FillRed = 5" ] }
            """);

        ShouldFail(projectPath, Sets, operation, exitCode: 1,
            "\"Panel.FillColor\" can't be set: the variable reference \"FillRed = 5\" on \"Panel\" in \"Card\" (White state) sets it.");
    }

    // A color without alpha leaves the alpha alone, as a hex value does.
    [Fact]
    public void AReferenceOnTheAlpha_StaysBesideAColorName()
    {
        string projectPath = CreateProject("Project");
        Edit(projectPath, null, """{ "op": "setVariableReferences", "element": "Card", "instance": "Panel", "lines": [ "FillAlpha = 100" ] }""");

        Edit(projectPath, Sets, """{ "op": "setVariable", "element": "Card", "name": "Panel.FillColor", "value": "@accent" }""");

        ElementSave card = Load(projectPath).AllElements.Single(item => item.Name == "Card");
        OwnReferenceLines.Get(card.DefaultState, card.GetInstance("Panel"))
            .ShouldBe(new[] { "FillAlpha = 100", "FillColor = Components/Styles.DarkAccent.FillColor" });
        card.DefaultState!.GetValue("Panel.FillAlpha").ShouldBe(100);
        card.DefaultState.GetValue("Panel.FillRed").ShouldBe(0x3F);
    }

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

    private static GumProjectSave Load(string projectPath) => new ProjectLoader().Load(projectPath).Project!;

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
