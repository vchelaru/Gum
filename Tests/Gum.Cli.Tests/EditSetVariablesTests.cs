using Gum.Cli.Commands;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Gum.ProjectServices.Editing;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Cli.Tests;

public class EditSetVariablesTests : BaseTestClass
{
    private const string Menu = """
        { "op": "addScreen", "name": "Menu" },
        { "op": "addInstance", "element": "Menu", "name": "Play", "type": "Container" },
        { "op": "addInstance", "element": "Menu", "name": "Quit", "type": "Container" },
        { "op": "addInstance", "element": "Menu", "name": "Title", "type": "Text" },
        { "op": "setVariable", "element": "Menu", "name": "Play.Width", "value": 200 }
        """;

    private string CreateMenuProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, Menu);
        return projectPath;
    }

    private CliTestHelper Edit(string projectPath, string operations, int expectedExitCode = 0)
    {
        string operationsPath = Path.Combine(TempDirectory, "operations.json");
        File.WriteAllText(operationsPath, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, operationsPath);
        result.ExitCode.ShouldBe(expectedExitCode, result.StandardOutput + result.StandardError);
        return result;
    }

    private static StateSave LoadMenu(string projectPath)
    {
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        return project.Screens.Single(item => item.Name == "Menu").DefaultState!;
    }

    [Fact]
    public void Values_SetsSeveralVariablesOfOneOrSeveralInstances()
    {
        string projectPath = CreateMenuProject();

        Edit(projectPath, """
            { "op": "setVariables", "element": "Menu", "instance": ["Play", "Quit"], "values": { "Height": 40, "Visible": false } },
            { "op": "setVariables", "element": "Menu", "instance": "Title", "values": { "Text": "Hi", "HorizontalAlignment": "Center" } },
            { "op": "setVariables", "element": "Menu", "values": { "Play.X": 5, "Quit.X": 6 } }
            """);

        StateSave menu = LoadMenu(projectPath);
        menu.GetValue("Play.Height").ShouldBe(40f);
        menu.GetValue("Quit.Height").ShouldBe(40f);
        menu.GetValue("Play.Visible").ShouldBe(false);
        menu.GetValue("Quit.Visible").ShouldBe(false);
        menu.GetValue("Title.Text").ShouldBe("Hi");
        menu.GetValue("Title.HorizontalAlignment").ShouldBe(HorizontalAlignment.Center);
        menu.GetValue("Play.X").ShouldBe(5f);
        menu.GetValue("Quit.X").ShouldBe(6f);
    }

    [Fact]
    public void Values_WritesTheSameFileAsOneSetVariableEach()
    {
        string projectPath = CreateMenuProject();
        string screenPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "Screens", "Menu.gusx");
        string before = File.ReadAllText(screenPath);
        Edit(projectPath, """
            { "op": "setVariable", "element": "Menu", "name": "Play.Width", "value": 220 },
            { "op": "setVariable", "element": "Menu", "name": "Quit.Y", "value": 7 }
            """);
        string expected = File.ReadAllText(screenPath);
        File.WriteAllText(screenPath, before);

        Edit(projectPath, """{ "op": "setVariables", "element": "Menu", "values": { "Quit.Y": 7 }, "add": { "Play.Width": 20 } }""");

        File.ReadAllText(screenPath).ShouldBe(expected);
    }

    [Theory]
    [InlineData("""{ "values": { "X": 1e99 } }""", "1e99 is not a valid float value for \"Play.X\"")]
    [InlineData("""{ "values": { "X": -1e99 } }""", "-1e99 is not a valid float value for \"Play.X\"")]
    [InlineData("""{ "anchor": "Left", "margin": 1e99 }""", "1e99 is not a valid float value for \"margin\"")]
    [InlineData("""{ "values": { "X": 3e38 }, "add": { "X": 3e38 } }""", "\"Play.X\" gets too large when 3e38 is added")]
    public void ANumberTooLargeForAFloat_IsRefused(string changes, string expected)
    {
        string projectPath = CreateMenuProject();

        CliTestHelper result = Edit(projectPath, $$"""{ "op": "setVariables", "element": "Menu", "instance": "Play", {{changes.Substring(1)}}""", expectedExitCode: 1);

        result.StandardError.ShouldContain(expected);
    }

    [Fact]
    public void Add_ChangesEachInstanceFromItsOwnCurrentValue()
    {
        string projectPath = CreateMenuProject();

        // Quit's width is the Container default, 150.
        CliTestHelper result = Edit(projectPath,
            """{ "op": "setVariables", "element": "Menu", "instance": ["Play", "Quit"], "add": { "Width": 20, "Alpha": -5 } }""");

        StateSave menu = LoadMenu(projectPath);
        menu.GetValue("Play.Width").ShouldBe(220f);
        menu.GetValue("Quit.Width").ShouldBe(170f);
        menu.GetValue("Play.Alpha").ShouldBe(250);
        result.StandardOutput.ShouldContain("Menu: Play.Width 200 -> 220");
        result.StandardOutput.ShouldContain("Menu: Quit.Width 150 -> 170");
    }

    [Fact]
    public void Add_InACategoryState_StartsFromTheDefaultStatesValue()
    {
        string projectPath = CreateMenuProject();

        CliTestHelper result = Edit(projectPath, """
            { "op": "addCategory", "element": "Menu", "name": "Size" },
            { "op": "addState", "element": "Menu", "category": "Size", "name": "Big" },
            { "op": "setVariables", "element": "Menu", "category": "Size", "state": "Big", "instance": "Play", "add": { "Width": 30 } }
            """);

        StateSave menu = LoadMenu(projectPath);
        menu.GetValue("Play.Width").ShouldBe(200f);
        menu.ParentContainer!.Categories.Single().States.Single().GetValue("Play.Width").ShouldBe(230f);
        result.StandardOutput.ShouldContain("Menu [Size/Big]: Play.Width 200 -> 230");
    }

    [Theory]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Play", "add": { "Visible": 1 } }""", "Play.Visible")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Title", "add": { "Text": "x" } }""", "is not a number")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Play", "add": { "MaxWidth": 1 } }""", "has no value to add to")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Play" }""", "nothing to set")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": ["Play", "Nope"], "values": { "X": 1 } }""", "no instance named \"Nope\"")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Play", "values": { "Wdith": 1 } }""", "no variable named \"Wdith\"")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Play", "anchor": "Middle" }""", "\"Middle\" is not a value of \"anchor\"")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Play", "values": { "X": 1 }, "margin": 5 }""", "\"margin\" needs")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Play", "anchor": "Top", "dock": "Fill" }""", "both set X")]
    public void OperationThatCannotApply_FailsAndSavesNothing(string operation, string expectedMessage)
    {
        string projectPath = CreateMenuProject();
        string screenPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "Screens", "Menu.gusx");
        string before = File.ReadAllText(screenPath);

        CliTestHelper result = Edit(projectPath, operation, expectedExitCode: 1);

        result.StandardError.ShouldContain(expectedMessage);
        File.ReadAllText(screenPath).ShouldBe(before);
    }

    [Theory]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": [], "values": { "X": 1 } }""", "\"instance\" is empty")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Play", "values": {} }""", "\"values\" is empty")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Play", "add": {} }""", "\"add\" is empty")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": ["Play", "Play"], "add": { "X": 1 } }""", "\"instance\" lists \"Play\" twice")]
    public void OperationThatNamesNothingOrOneInstanceTwice_IsRefused(string operation, string expectedMessage)
    {
        string projectPath = CreateMenuProject();

        CliTestHelper result = Edit(projectPath, operation, expectedExitCode: 2);

        result.StandardError.ShouldContain(expectedMessage);
    }

    [Fact]
    public void Values_OfAStandardElement_AreSavedInItsDefaultState()
    {
        string projectPath = CreateMenuProject();

        Edit(projectPath, """{ "op": "setVariables", "element": "Text", "values": { "FontSize": 30 } }""");

        new ProjectLoader().Load(projectPath).Project!.StandardElements.Single(item => item.Name == "Text")
            .DefaultState!.GetValue("FontSize").ShouldBe(30);
    }

    [Fact]
    public void AnchorAndDock_SetWhatTheToolsAlignmentTabSets()
    {
        string projectPath = CreateMenuProject();

        CliTestHelper result = Edit(projectPath, """
            { "op": "setVariables", "element": "Menu", "instance": ["Play", "Title"], "anchor": "TopRight", "margin": 16 },
            { "op": "setVariables", "element": "Menu", "instance": "Quit", "dock": "Fill" }
            """);

        StateSave menu = LoadMenu(projectPath);
        foreach (AlignmentValue value in AlignmentValues.For(Anchor.TopRight, 16))
        {
            menu.GetValue("Title." + value.Name).ShouldBe(value.Value);
            menu.GetValue("Play." + value.Name).ShouldBe(value.IsTextOnly ? null : value.Value);
        }
        menu.GetValue("Play.X").ShouldBe(-16f);
        menu.GetValue("Quit.Width").ShouldBe(0f);
        menu.GetValue("Quit.WidthUnits").ShouldBe(DimensionUnitType.RelativeToParent);
        menu.GetValue("Quit.YOrigin").ShouldBe(VerticalAlignment.Center);
        result.StandardOutput.ShouldNotContain("Quit.Width");
    }

    [Fact]
    public void Values_OverrideWhatTheAnchorOfTheSameOperationSets()
    {
        string projectPath = CreateMenuProject();

        Edit(projectPath, """{ "op": "setVariables", "element": "Menu", "instance": "Play", "values": { "Y": 40 }, "anchor": "Top", "dock": "SizeToChildren" }""");

        StateSave menu = LoadMenu(projectPath);
        menu.GetValue("Play.Y").ShouldBe(40f);
        menu.GetValue("Play.XUnits").ShouldBe(PositionUnitType.PixelsFromCenterX);
        menu.GetValue("Play.WidthUnits").ShouldBe(DimensionUnitType.RelativeToChildren);
    }

    [Fact]
    public void AddInstance_TakesValuesAndAnAnchor()
    {
        string projectPath = CreateMenuProject();

        Edit(projectPath, """
            { "op": "addInstance", "element": "Menu", "name": "Score", "type": "Text", "parent": "Play", "anchor": "Center",
              "values": { "Text": "Score", "FontSize": 24 } }
            """);

        StateSave menu = LoadMenu(projectPath);
        menu.GetValue("Score.Text").ShouldBe("Score");
        menu.GetValue("Score.FontSize").ShouldBe(24);
        menu.GetValue("Score.Parent").ShouldBe("Play");
        menu.GetValue("Score.HorizontalAlignment").ShouldBe(HorizontalAlignment.Center);
    }

    [Fact]
    public void SizeThatIsNotInPixels_IsPrintedWithItsUnits()
    {
        string projectPath = CreateMenuProject();

        CliTestHelper result = Edit(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "setVariable", "element": "Card", "name": "HeightUnits", "value": "RelativeToChildren" },
            { "op": "addInstance", "element": "Menu", "name": "Info", "type": "Card" },
            { "op": "setVariable", "element": "Menu", "name": "Info.Height", "value": 40 },
            { "op": "setVariable", "element": "Menu", "name": "Info.Width", "value": 90 },
            { "op": "setVariable", "element": "Menu", "name": "Title.WidthUnits", "value": "PercentageOfParent" }
            """);

        string[] lines = result.StandardOutput.Split('\n').Select(line => line.Trim()).ToArray();
        lines.ShouldContain("Menu: Info.Height = 40 (Info.HeightUnits = RelativeToChildren: pixels added to the size of its content, 0 fits the content)");
        // New units give the old number another meaning.
        lines.ShouldContain(line => line.StartsWith("Menu: Title.Width = ") && line.Contains("(Title.WidthUnits = PercentageOfParent: "));
        lines.ShouldNotContain(line => line.Contains("Info.Width"));
    }

    [Fact]
    public void SizeNote_ShowsTheProjectAfterEveryOperation()
    {
        string projectPath = CreateMenuProject();

        CliTestHelper result = Edit(projectPath, """
            { "op": "setVariables", "element": "Menu", "instance": ["Play", "Quit"], "values": { "HeightUnits": "RelativeToChildren", "Height": 1 } },
            { "op": "setVariable", "element": "Menu", "name": "Play.HeightUnits", "value": "Absolute" },
            { "op": "renameInstance", "element": "Menu", "name": "Quit", "newName": "Exit" },
            { "op": "setVariables", "element": "Menu", "instance": "Title", "values": { "WidthUnits": "Ratio" } },
            { "op": "removeInstance", "element": "Menu", "name": "Title" }
            """);

        result.StandardOutput.ShouldContain("Menu: Exit.Height = 1 (Exit.HeightUnits = RelativeToChildren");
        result.StandardOutput.ShouldNotContain("Play.Height");
        result.StandardOutput.ShouldNotContain("Title.Width");
    }

    [Fact]
    public void Help_ExampleFileAppliesToANewProject()
    {
        string projectPath = CreateMenuProject();
        string operationsPath = Path.Combine(TempDirectory, "example.json");
        File.WriteAllText(operationsPath, EditHelp.ExampleOperations);

        string help = CliTestHelper.Run("edit", "--help").StandardOutput;
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, operationsPath);

        help.ShouldContain("\"op\": \"addComponent\"");
        help.ShouldContain("<Category>State");
        help.ShouldContain("TopRight");
        result.ExitCode.ShouldBe(0, result.StandardOutput + result.StandardError);
        CliTestHelper.Run("--help").StandardOutput.ShouldNotContain("Example operations file");
        CliTestHelper.Run("describe", "--help").StandardOutput.ShouldNotContain("Example operations file");
    }

    [Fact]
    public void Help_ExplainsEveryUnitThatIsNotObsolete()
    {
        string projectPath = CreateMenuProject();
        string help = CliTestHelper.Run("edit", "--help").StandardOutput;
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        ObjectFinder.Self.GumProjectSave = project;
        ElementDescription container = new ElementDescriptionService(new VariableDefinedByTypeLogic(), new DefaultTypeResolver())
            .Describe(project.StandardElements.Single(item => item.Name == "Container"), instance: null);

        IEnumerable<string> units = container.Variables.Where(item => item.Name is "WidthUnits" or "HeightUnits" or "XUnits" or "YUnits")
            .SelectMany(item => item.Values!).Distinct().Where(unit => unit != nameof(PositionUnitType.PixelsFromCenterYInverted));

        foreach (string unit in units)
        {
            help.ShouldMatch($@"\n  {unit} +[a-z]");
        }
    }
}
