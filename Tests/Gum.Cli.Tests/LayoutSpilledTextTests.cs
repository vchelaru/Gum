using System.Text.Json;
using Gum.Cli.Tests.EndToEnd;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// The texts <c>gumcli layout</c> lists because they are drawn past their box or are larger than their parent. Each run is
/// its own process, for the reasons <see cref="LayoutAndScreenshotSizeTests"/> gives.
/// </summary>
public class LayoutSpilledTextTests : BaseTestClass
{
    private const string LongText = "This is far too long a text to fit inside of the small bubble";

    [SkippableTheory]
    [InlineData("monogame")]
    [InlineData("raylib")]
    [InlineData("skia")]
    public void TextInAComponent_IsListedUntilItsBoxHasTheNeededHeight(string backend)
    {
        LayoutTextFitTests.SkipWithoutDisplay(backend);
        string projectPath = CreateProject();
        string longText = $"Bubble.Words.Text={LongText}";

        JsonElement problem = GetProblems(projectPath, backend, longText).ShouldHaveSingleItem();

        problem.GetProperty("instance").GetString().ShouldBe("Bubble.Words");
        problem.GetProperty("problem").GetString().ShouldBe("spillsOut");
        problem.GetProperty("parent").GetString().ShouldBe("Bubble");
        // Centered, so it spills as far past the top as past the bottom.
        JsonElement outsideBox = problem.GetProperty("outsideBox");
        double top = outsideBox.GetProperty("top").GetDouble();
        top.ShouldBeGreaterThan(20);
        outsideBox.GetProperty("bottom").GetDouble().ShouldBe(top, 0.1);
        outsideBox.GetProperty("left").GetDouble().ShouldBe(0);
        problem.GetProperty("outsideParent").GetProperty("top").GetDouble().ShouldBe(top, 0.1);
        problem.GetProperty("inFreeRoom").GetBoolean().ShouldBeFalse();
        int needed = problem.GetProperty("neededHeight").GetInt32();
        ((double)needed).ShouldBe(30 + top * 2, 1);
        problem.TryGetProperty("neededWidth", out _).ShouldBeFalse();
        GetProblems(projectPath, backend, longText, $"Bubble.Height={needed}").ShouldBeEmpty();
    }

    [Fact]
    public void SpilledText_SaysWhatItIsDrawnOver()
    {
        string projectPath = CreateProject();
        string[] spills = { "Label.Visible=true", $"Label.Text={LongText}" };

        // The background is under the box too, so the text is not over it because it spills.
        JsonElement free = GetProblems(projectPath, "skia", spills).ShouldHaveSingleItem();
        free.GetProperty("inFreeRoom").GetBoolean().ShouldBeTrue();
        free.GetProperty("over").GetArrayLength().ShouldBe(0);
        free.GetProperty("outsideBox").GetProperty("top").GetDouble().ShouldBe(0);

        JsonElement over = GetProblems(projectPath, "skia", spills.Append("Below.Visible=true").ToArray()).ShouldHaveSingleItem();
        over.GetProperty("over").EnumerateArray().Select(item => item.GetString()).ShouldBe(new[] { "Below" });
        over.GetProperty("inFreeRoom").GetBoolean().ShouldBeFalse();

        JsonElement offCanvas = GetProblems(projectPath, "skia", spills.Append("Label.Y=260").ToArray()).ShouldHaveSingleItem();
        offCanvas.GetProperty("outsideCanvas").GetProperty("bottom").GetDouble().ShouldBeGreaterThan(20);
        offCanvas.GetProperty("inFreeRoom").GetBoolean().ShouldBeFalse();
    }

    // The box around a Polygon's points has empty corners, so a text in that box can be next to the Polygon.
    [Fact]
    public void Polygon_IsNotWhatATextIsDrawnOver()
    {
        string projectPath = CreateProject();

        JsonElement problem = GetProblems(projectPath, "skia", "Label.Visible=true", $"Label.Text={LongText}", "Shape.Visible=true")
            .ShouldHaveSingleItem();

        problem.GetProperty("inFreeRoom").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public void TextLargerThanAPolygonParent_IsListedUntilThePointsAreFarEnoughApart()
    {
        string projectPath = CreateProject();
        string[] shown = { "Shape.Visible=true", "OnShape.Visible=true" };

        JsonElement problem = GetProblems(projectPath, "skia", shown).ShouldHaveSingleItem();

        problem.GetProperty("parent").GetString().ShouldBe("Shape");
        int needed = problem.GetProperty("neededWidth").GetInt32();
        GetProblems(projectPath, "skia", shown.Append($"Shape.Points=[[0,0],[{needed},0],[{needed},32],[0,32],[0,0]]").ToArray()).ShouldBeEmpty();
    }

    [SkippableTheory]
    [InlineData("monogame", "Label.Height=17")]
    [InlineData("skia", "Label.Height=17")]
    [InlineData("monogame", "Label.LineHeightMultiplier=2")]
    [InlineData("skia", "Label.LineHeightMultiplier=2")]
    public void OneLineInABoxLowerThanItsLineHeight_IsNotListed(string backend, string set)
    {
        LayoutTextFitTests.SkipWithoutDisplay(backend);

        GetProblems(CreateProject(), backend, "Label.Visible=true", "Label.Height=21", set).ShouldBeEmpty();
    }

    [Fact]
    public void TextWiderThanItsBox_SpillsToTheSide()
    {
        JsonElement problem = GetProblems(CreateProject(), "skia", "Label.Visible=true", "Label.WidthUnits=RelativeToChildren", "Label.Width=-20")
            .ShouldHaveSingleItem();

        problem.GetProperty("outsideBox").GetProperty("right").GetDouble().ShouldBe(20, 0.1);
        problem.GetProperty("neededWidth").GetInt32().ShouldBeGreaterThan(20);
        problem.TryGetProperty("neededHeight", out _).ShouldBeFalse();
    }

    // Its box follows the text, so only the parent can be too small.
    [Fact]
    public void TextLargerThanItsParent_IsListedUntilTheParentHasTheNeededHeight()
    {
        string projectPath = CreateProject();
        string[] grows = { "Bubble.Words.HeightUnits=RelativeToChildren", "Bubble.Words.Height=0" };

        JsonElement problem = GetProblems(projectPath, "skia", grows.Append($"Bubble.Words.Text={LongText}").ToArray()).ShouldHaveSingleItem();

        problem.GetProperty("problem").GetString().ShouldBe("largerThanParent");
        problem.GetProperty("parent").GetString().ShouldBe("Bubble");
        problem.GetProperty("outsideParent").GetProperty("bottom").GetDouble().ShouldBeGreaterThan(20);
        int needed = problem.GetProperty("neededHeight").GetInt32();
        GetProblems(projectPath, "skia", grows.Append($"Bubble.Words.Text={LongText}").Append($"Bubble.Height={needed}").ToArray()).ShouldBeEmpty();
        // Small enough for its parent, so it is outside because it was placed there.
        GetProblems(projectPath, "skia", grows.Append("Bubble.Words.Y=40").ToArray()).ShouldBeEmpty();
    }

    // The text and its parent grow together, so the row they are in is what can be too small.
    [Fact]
    public void TextInAParentThatGrows_IsListedOnceWithTheRowThatDoesNot()
    {
        string projectPath = CreateProject();
        string[] shown = { "Shelf.Visible=true", $"Row.Title.Text={LongText}" };

        JsonElement problem = GetProblems(projectPath, "skia", shown).ShouldHaveSingleItem();

        problem.GetProperty("instance").GetString().ShouldBe("Row.Title");
        problem.GetProperty("problem").GetString().ShouldBe("largerThanParent");
        problem.GetProperty("parent").GetString().ShouldBe("Row");
        int needed = problem.GetProperty("neededHeight").GetInt32();
        GetProblems(projectPath, "skia", shown.Append($"Row.Height={needed}").Append($"Shelf.Height={needed}").ToArray()).ShouldBeEmpty();
        // A clipping row scrolls what is in it.
        GetProblems(projectPath, "skia", shown.Append("Row.ClipsChildren=true").ToArray()).ShouldBeEmpty();
    }

    [Fact]
    public void TypedTextOfATextBox_IsNotListed()
    {
        string projectPath = Path.Combine(TempDirectory, "Forms", "Forms.gumx");
        CliTestHelper.Run("new", projectPath).ExitCode.ShouldBe(0);

        GetProblems(projectPath, "Controls/TextBox", "skia", new[] { $"TextInstance.Text={LongText}" }).ShouldBeEmpty();
    }

    [Fact]
    public void Text_SaysHowFarWhereAndWhatItNeeds()
    {
        string projectPath = CreateProject();

        string GetText(params string[] sets)
        {
            GumCliProcess result = GumCliProcess.Run(TempDirectory, new[] { "layout", projectPath, "Menu", "--backend", "skia" }
                .Concat(sets.SelectMany(set => new[] { "--set", set })).ToArray());
            result.ExitCode.ShouldBe(0, result.Transcript);
            return result.StandardOutput;
        }

        GetText($"Bubble.Words.Text={LongText}").ShouldMatch(
            "  Bubble\\.Words: [\\d.]+ past the top, [\\d.]+ past the bottom of its box, out of \"Bubble\", needs a height of \\d+");
        GetText("Label.Visible=true", $"Label.Text={LongText}").ShouldMatch(
            "  Label: [\\d.]+ past the bottom of its box, into free room, needs a height of \\d+");
        GetText("Label.Visible=true", $"Label.Text={LongText}", "Label.Y=260", "Below.Visible=true", "Below.Y=292").ShouldMatch(
            "  Label: [\\d.]+ past the bottom of its box, off the canvas and over \"Below\", needs a height of \\d+");
        GetText($"Bubble.Words.Text={LongText}", "Bubble.Words.HeightUnits=RelativeToChildren").ShouldMatch(
            "  Bubble\\.Words: .* past the bottom of \"Bubble\", which needs a height of \\d+");
    }

    private JsonElement[] GetProblems(string projectPath, string backend, params string[] sets) =>
        GetProblems(projectPath, "Menu", backend, sets);

    private JsonElement[] GetProblems(string projectPath, string element, string backend, string[] sets) =>
        LayoutTextFitTests.GetProblems(TempDirectory, projectPath, element, backend, sets);

    // A 400x300 project. Component Bubble is 100x30, with a centered Text Words of the same size. Screen Menu has a
    // background, a Bubble, and hidden: a 100x30 Text Label, a component Panel and a Polygon below it, a Text on the
    // Polygon, and a 100x30 Container Shelf with a Row of the same size, whose Text Title is in a Container that grows with it.
    private string CreateProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty", "--canvas", "400x300").ExitCode.ShouldBe(0);
        string operationsPath = Path.Combine(TempDirectory, "ops.json");
        File.WriteAllText(operationsPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Bubble" },
              { "op": "setVariables", "element": "Bubble", "values": { "Width": 100, "Height": 30 } },
              { "op": "addInstance", "element": "Bubble", "name": "Words", "type": "Text",
                "values": { "Text": "Hi", "Width": 0, "WidthUnits": "RelativeToParent", "Height": 0, "HeightUnits": "RelativeToParent",
                  "VerticalAlignment": "Center" } },
              { "op": "addComponent", "name": "Panel" },
              { "op": "setVariables", "element": "Panel", "values": { "Width": 100, "Height": 40 } },
              { "op": "addInstance", "element": "Panel", "name": "Background", "type": "Rectangle", "values": { "Width": 100, "Height": 40 } },
              { "op": "addInstance", "element": "Panel", "name": "Icon", "type": "Rectangle", "values": { "Width": 30, "Height": 30 } },
              { "op": "addComponent", "name": "Row" },
              { "op": "setVariables", "element": "Row", "values": { "Width": 100, "Height": 30 } },
              { "op": "addInstance", "element": "Row", "name": "Words", "type": "Container",
                "values": { "Width": 0, "WidthUnits": "RelativeToParent", "Height": 0, "HeightUnits": "RelativeToChildren" } },
              { "op": "addInstance", "element": "Row", "name": "Title", "type": "Text", "parent": "Words",
                "values": { "Text": "Hi", "Width": 0, "WidthUnits": "RelativeToParent", "Height": 0, "HeightUnits": "RelativeToChildren" } },
              { "op": "addScreen", "name": "Menu" },
              { "op": "addInstance", "element": "Menu", "name": "Background", "type": "Rectangle", "values": { "Width": 400, "Height": 300 } },
              { "op": "addInstance", "element": "Menu", "name": "Bubble", "type": "Bubble", "values": { "X": 20, "Y": 100 } },
              { "op": "addInstance", "element": "Menu", "name": "Label", "type": "Text",
                "values": { "Text": "Shield", "X": 200, "Y": 100, "Width": 100, "WidthUnits": "Absolute", "Height": 30, "HeightUnits": "Absolute",
                  "VerticalAlignment": "Top", "Visible": false } },
              { "op": "addInstance", "element": "Menu", "name": "Below", "type": "Panel", "values": { "X": 200, "Y": 140, "Visible": false } },
              { "op": "addInstance", "element": "Menu", "name": "Shape", "type": "Polygon", "values": { "X": 200, "Y": 140, "Visible": false } },
              { "op": "addInstance", "element": "Menu", "name": "OnShape", "type": "Text", "parent": "Shape",
                "values": { "Text": "Longer than 32 pixels", "Width": 0, "WidthUnits": "RelativeToChildren", "Visible": false } },
              { "op": "addInstance", "element": "Menu", "name": "Shelf", "type": "Container",
                "values": { "X": 20, "Width": 100, "Height": 30, "Visible": false } },
              { "op": "addInstance", "element": "Menu", "name": "Row", "type": "Row", "parent": "Shelf" }
            ] }
            """);
        CliTestHelper edit = CliTestHelper.Run("edit", projectPath, operationsPath);
        edit.ExitCode.ShouldBe(0, edit.StandardError);
        return projectPath;
    }
}
