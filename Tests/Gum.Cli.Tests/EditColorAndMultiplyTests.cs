using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>Colors as one value, <c>multiply</c>, and what a failed operation names.</summary>
public class EditColorAndMultiplyTests : BaseTestClass
{
    [Fact]
    public void Color_SetsItsChannels_InEveryOperationThatSetsValues()
    {
        string projectPath = CreateProject();

        Edit(projectPath, """
            { "op": "addInstance", "element": "Menu", "name": "Added", "type": "Text", "values": { "Color": "#5C3E2C" } },
            { "op": "setVariables", "element": "Menu", "instance": ["Play", "Quit"], "values": { "Color": "102030" } },
            { "op": "setVariable", "element": "Menu", "name": "Title.Color", "value": "#F80" }
            """);

        StateSave menu = LoadMenu(projectPath);
        ReadColor(menu, "Added").ShouldBe((92, 62, 44));
        ReadColor(menu, "Play").ShouldBe((16, 32, 48));
        ReadColor(menu, "Quit").ShouldBe((16, 32, 48));
        ReadColor(menu, "Title").ShouldBe((255, 136, 0));
        menu.GetValue("Title.Alpha").ShouldBeNull();
        menu.Variables.ShouldNotContain(variable => variable.Name.EndsWith("Color"));
    }

    [Fact]
    public void Color_WithEightDigits_SetsAlphaToo()
    {
        string projectPath = CreateProject();

        Edit(projectPath, """{ "op": "setVariable", "element": "Menu", "name": "Title.Color", "value": "#5C3E2C80" }""");

        StateSave menu = LoadMenu(projectPath);
        ReadColor(menu, "Title").ShouldBe((92, 62, 44));
        menu.GetValue("Title.Alpha").ShouldBe(128);
    }

    // The Variables tab shows BarRed, BarGreen and BarBlue as one Bar Color row.
    [Fact]
    public void Color_ExposedByAComponent_IsSetOnItsInstanceAndOnItself()
    {
        string projectPath = CreateProject();

        Edit(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addInstance", "element": "Card", "name": "Label", "type": "Text" },
            { "op": "exposeVariable", "element": "Card", "instance": "Label", "variable": "Red", "name": "BarRed" },
            { "op": "exposeVariable", "element": "Card", "instance": "Label", "variable": "Green", "name": "BarGreen" },
            { "op": "exposeVariable", "element": "Card", "instance": "Label", "variable": "Blue", "name": "BarBlue" },
            { "op": "setVariable", "element": "Card", "name": "BarColor", "value": "#010203" },
            { "op": "addInstance", "element": "Menu", "name": "Info", "type": "Card", "values": { "BarColor": "#040506" } }
            """);

        StateSave menu = LoadMenu(projectPath);
        ReadColor(menu, "Info", "Bar").ShouldBe((4, 5, 6));
        ReadColor(ObjectFinder.Self.GetComponent("Card")!.DefaultState!, "Label").ShouldBe((1, 2, 3));
        string noAlpha = Edit(projectPath,
            """{ "op": "setVariable", "element": "Menu", "name": "Info.BarColor", "value": "#04050607" }""", expectedExitCode: 1).StandardError;
        noAlpha.ShouldContain("\"Info.BarColor\" has no alpha");
        noAlpha.ShouldContain("Use \"#RRGGBB\".");
    }

    [Fact]
    public void Color_InACategoryState_SetsThatState()
    {
        string projectPath = CreateProject();

        Edit(projectPath, """
            { "op": "addCategory", "element": "Menu", "name": "Mood" },
            { "op": "addState", "element": "Menu", "category": "Mood", "name": "Calm" },
            { "op": "setVariables", "element": "Menu", "category": "Mood", "state": "Calm", "instance": "Title", "values": { "Color": "#010203" } }
            """);

        LoadMenu(projectPath);
        StateSave calm = ObjectFinder.Self.GetScreen("Menu")!.Categories.Single().States.Single();
        ReadColor(calm, "Title").ShouldBe((1, 2, 3));
    }

    [Theory]
    [InlineData("\"brown\"")]
    [InlineData("\"#12345\"")]
    [InlineData("5")]
    public void Color_ThatIsNotHex_FailsAndSaysWhatToType(string value)
    {
        string error = Edit(CreateProject(),
            $$"""{ "op": "setVariable", "element": "Menu", "name": "Title.Color", "value": {{value}} }""", expectedExitCode: 1).StandardError;

        error.ShouldContain($"{value} is not a color for \"Title.Color\". Use \"#RRGGBB\", or \"#RRGGBBAA\" to set \"Title.Alpha\" too.");
    }

    [Fact]
    public void Color_OnATypeWithoutThoseChannels_IsNotAVariable()
    {
        string error = Edit(CreateProject(),
            """{ "op": "setVariable", "element": "Menu", "name": "Title.FillColor", "value": "#010203" }""", expectedExitCode: 1).StandardError;

        error.ShouldContain("\"Text\" has no variable named \"FillColor\"");
    }

    // In float arithmetic 33.3 * 1.2 is 39.960003, and in double arithmetic 100 * 1.15 is 114.99999999999999.
    [Fact]
    public void Multiply_RoundsAsTheNumberBoxesDo_AndPrintsBeforeAndAfter()
    {
        string projectPath = CreateProject();

        CliTestHelper result = Edit(projectPath, """
            { "op": "setVariables", "element": "Menu", "instance": ["Play", "Quit"], "values": { "Width": 33.3, "WidthUnits": "Absolute" } },
            { "op": "setVariables", "element": "Menu", "instance": ["Play", "Quit"], "multiply": { "Width": 1.2 } },
            { "op": "setVariables", "element": "Menu", "instance": "Play", "values": { "FontSize": 100 }, "multiply": { "FontSize": 1.15 } },
            { "op": "setVariables", "element": "Menu", "instance": "Quit", "values": { "FontSize": 18 }, "multiply": { "FontSize": 1.2 } },
            { "op": "setVariables", "element": "Menu", "instance": "Title", "values": { "X": 10 }, "add": { "X": 5 }, "multiply": { "X": 2 } }
            """);

        StateSave menu = LoadMenu(projectPath);
        menu.GetValue("Play.Width").ShouldBe(39.96f);
        menu.GetValue("Quit.Width").ShouldBe(39.96f);
        menu.GetValue("Play.FontSize").ShouldBe(115);
        menu.GetValue("Quit.FontSize").ShouldBe(21);
        menu.GetValue("Title.X").ShouldBe(25f);
        result.StandardOutput.ShouldContain("Menu: Play.Width 33.3 -> 39.96");
    }

    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "Menu", "name": "Title.Red", "value": 400 }""", "Title.Red", 400)]
    [InlineData("""{ "op": "setVariable", "element": "Menu", "name": "Title.Green", "value": -5 }""", "Title.Green", -5)]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Title", "values": { "Alpha": 256 } }""", "Title.Alpha", 256)]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Box", "multiply": { "FillRed": 4 } }""", "Box.FillRed", 396)]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Box", "add": { "FillRed": 400 } }""", "Box.FillRed", 499)]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Box", "values": { "StrokeAlpha": 300 } }""", "Box.StrokeAlpha", 300)]
    [InlineData("""{ "op": "copyInstance", "element": "Menu", "instance": "Box", "newName": "Box2", "multiply": { "FillRed": 4 } }""", "Box2.FillRed", 396)]
    [InlineData("""{ "op": "setVariable", "element": "Menu", "name": "Info.Tint", "value": 400 }""", "Info.Tint", 400)]
    [InlineData("""{ "op": "setVariable", "element": "Card", "name": "Tint", "value": 400 }""", "Tint", 400)]
    [InlineData("""{ "op": "setVariable", "element": "Text", "name": "Blue", "value": 400 }""", "Blue", 400)]
    public void ColorChannel_OutsideItsRange_Fails(string operation, string name, int value)
    {
        string projectPath = CreateProject();
        Edit(projectPath, """
            { "op": "addComponent", "name": "Card" },
            { "op": "addInstance", "element": "Card", "name": "Label", "type": "Text" },
            { "op": "exposeVariable", "element": "Card", "instance": "Label", "variable": "Red", "name": "Tint" },
            { "op": "addInstance", "element": "Menu", "name": "Info", "type": "Card" },
            { "op": "addInstance", "element": "Menu", "name": "Box", "type": "Rectangle", "values": { "FillRed": 99 } }
            """);

        string error = Edit(projectPath, operation, expectedExitCode: 1).StandardError;

        error.ShouldContain($"\"{name}\" cannot be {value}. A color value goes from 0 to 255.");
    }

    [Fact]
    public void ColorChannel_TakesBothEndsOfItsRange_AndACustomVariableOfThatNameTakesAnyNumber()
    {
        string projectPath = CreateProject();

        Edit(projectPath, """
            { "op": "setVariables", "element": "Menu", "instance": "Title", "values": { "Red": 0, "Green": 255 } },
            { "op": "addVariable", "element": "Menu", "name": "Red", "type": "int", "value": 1 },
            { "op": "setVariable", "element": "Menu", "name": "Red", "value": 400 }
            """);

        StateSave menu = LoadMenu(projectPath);
        menu.GetValue("Title.Red").ShouldBe(0);
        menu.GetValue("Title.Green").ShouldBe(255);
        menu.GetValue("Red").ShouldBe(400);
    }

    [Fact]
    public void Multiply_OnACopy_ChangesTheCopyOnly()
    {
        string projectPath = CreateProject();

        Edit(projectPath, """
            { "op": "setVariable", "element": "Menu", "name": "Play.Width", "value": 100 },
            { "op": "copyInstance", "element": "Menu", "instance": "Play", "newName": "Wide", "multiply": { "Width": 1.5 } }
            """);

        StateSave menu = LoadMenu(projectPath);
        menu.GetValue("Play.Width").ShouldBe(100f);
        menu.GetValue("Wide.Width").ShouldBe(150f);
    }

    [Theory]
    [InlineData("""{ "Text": 2 }""", "\"Title.Text\" is not a number, so it cannot be multiplied.")]
    [InlineData("""{ "Width": "2" }""", "\"Title.Width\" cannot be multiplied by \"2\". Use a number, such as 1.2.")]
    [InlineData("""{ "FontSize": 1000000000000 }""", "\"Title.FontSize\" gets too large when it is multiplied by 1000000000000.")]
    [InlineData("""{ "Parent": 2 }""", "\"Title.Parent\" has no value to multiply. Set it in \"values\".")]
    public void Multiply_ThatCannotApply_SaysWhy(string multiply, string expected)
    {
        string error = Edit(CreateProject(),
            $$"""{ "op": "setVariables", "element": "Menu", "instance": "Title", "multiply": {{multiply}} }""", expectedExitCode: 1).StandardError;

        error.ShouldContain(expected);
    }

    [Theory]
    [InlineData("""{ "op": "setVariable", "element": "Menu", "name": "Title.Widht", "value": 5 }""", "operations[0] (setVariable \"Menu\" \"Title.Widht\"): ")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": ["Play", "Title"], "values": { "Width": 5, "X": "left" } }""", "operations[0] (setVariables \"Menu\" \"Play.X\"): ")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Title", "values": { "Widht": 5 } }""", "operations[0] (setVariables \"Menu\" \"Title.Widht\"): ")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Title", "values": { "Color": "red" } }""", "operations[0] (setVariables \"Menu\" \"Title.Color\"): ")]
    [InlineData("""{ "op": "setVariables", "element": "Menu", "instance": "Title", "add": { "Text": 1 } }""", "operations[0] (setVariables \"Menu\" \"Title.Text\"): ")]
    [InlineData("""{ "op": "addInstance", "element": "Menu", "name": "New", "type": "Text", "values": { "Widht": 5 } }""", "operations[0] (addInstance \"Menu\" \"New.Widht\"): ")]
    [InlineData("""{ "op": "exposeVariable", "element": "Menu", "instance": "Title", "variable": "Widht", "name": "TitleWidth" }""", "operations[0] (exposeVariable \"Menu\" \"Title\" \"Widht\" \"TitleWidth\"): ")]
    public void FailedOperation_NamesItsElementAndVariable(string operation, string expected) =>
        Edit(CreateProject(), operation, expectedExitCode: 1).StandardError.ShouldContain(expected);

    [Fact]
    public void InvalidOperation_NamesItsElement() =>
        Edit(CreateProject(), """{ "op": "setVariable", "element": "Menu", "name": "Title.X" }""", expectedExitCode: 2)
            .StandardError.ShouldContain("operations[0] (setVariable \"Menu\" \"Title.X\"): setVariable needs \"value\".");

    [Fact]
    public void ZeroThatFitsTheContent_IsNotPrinted()
    {
        CliTestHelper result = Edit(CreateProject(), """
            { "op": "setVariables", "element": "Menu", "instance": "Play", "values": { "Height": 0, "HeightUnits": "RelativeToChildren" } },
            { "op": "setVariables", "element": "Menu", "instance": "Quit", "values": { "Height": 8, "HeightUnits": "RelativeToChildren" } },
            { "op": "setVariables", "element": "Menu", "instance": "Title", "values": { "Width": 0, "WidthUnits": "RelativeToParent" } }
            """);

        result.StandardOutput.ShouldNotContain("Play.Height");
        result.StandardOutput.ShouldContain("Menu: Quit.Height = 8 (Quit.HeightUnits = RelativeToChildren");
        result.StandardOutput.ShouldContain("Menu: Title.Width = 0 (Title.WidthUnits = RelativeToParent");
    }

    private string CreateProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty").ExitCode.ShouldBe(0);
        Edit(projectPath, """
            { "op": "addScreen", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Play", "type": "Text" },
            { "op": "addInstance", "element": "Menu", "name": "Quit", "type": "Text" },
            { "op": "addInstance", "element": "Menu", "name": "Title", "type": "Text" }
            """);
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

    private static (object?, object?, object?) ReadColor(StateSave state, string instance, string prefix = "") =>
        (state.GetValue($"{instance}.{prefix}Red"), state.GetValue($"{instance}.{prefix}Green"), state.GetValue($"{instance}.{prefix}Blue"));
}
