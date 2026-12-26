using System.Text.Json;
using Gum.Cli.Tests.EndToEnd;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// The texts <c>gumcli layout</c> lists because they do not fit as drawn, and its <c>--zoom</c>. Each run is its own
/// process, for the reasons <see cref="LayoutAndScreenshotSizeTests"/> gives.
/// </summary>
public class LayoutTextFitTests : BaseTestClass
{
    [SkippableTheory]
    [InlineData("monogame")]
    [InlineData("raylib")]
    [InlineData("skia")]
    public void BrokenWord_IsListedUntilTheTextHasTheNeededWidth(string backend)
    {
        SkipWithoutDisplay(backend);
        string projectPath = CreateProject();

        JsonElement problem = GetProblems(projectPath, backend).ShouldHaveSingleItem();

        problem.GetProperty("instance").GetString().ShouldBe("Item.Title");
        problem.GetProperty("problem").GetString().ShouldBe("brokenWord");
        problem.GetProperty("word").GetString().ShouldBe("Drachenschuppenschulterpanzer");
        problem.GetProperty("width").GetInt32().ShouldBe(120);
        int needed = problem.GetProperty("neededWidth").GetInt32();
        needed.ShouldBeGreaterThan(120);
        GetProblems(projectPath, backend, $"Item.Width={needed}").ShouldBeEmpty();
        GetProblems(projectPath, backend, $"Item.Width={needed - 2}").ShouldHaveSingleItem();
    }

    [SkippableTheory]
    [InlineData("monogame")]
    [InlineData("raylib")]
    [InlineData("skia")]
    public void CutOffText_IsListedUntilTheTextHasTheNeededSize(string backend)
    {
        SkipWithoutDisplay(backend);
        string projectPath = CreateProject();
        string[] fits = { "Item.Title.Text=Shield", "Wraps.Visible=true" };

        // The words wrap between words, so only the missing lines are a problem. The color tags are not text.
        JsonElement byLines = GetProblems(projectPath, backend, fits.Append("Wraps.MaxNumberOfLines=1").ToArray()).ShouldHaveSingleItem();
        byLines.GetProperty("instance").GetString().ShouldBe("Wraps");
        byLines.GetProperty("problem").GetString().ShouldBe("cutOff");
        byLines.GetProperty("missingText").GetString()!.ShouldEndWith("old tower");
        byLines.GetProperty("missingText").GetString()!.ShouldNotContain("[");
        byLines.GetProperty("lines").GetInt32().ShouldBe(1);
        int neededLines = byLines.GetProperty("neededLines").GetInt32();
        neededLines.ShouldBeGreaterThan(1);
        GetProblems(projectPath, backend, fits.Append($"Wraps.MaxNumberOfLines={neededLines}").ToArray()).ShouldBeEmpty();
        int neededWidth = byLines.GetProperty("neededWidth").GetInt32();
        GetProblems(projectPath, backend, fits.Append("Wraps.MaxNumberOfLines=1").Append($"Wraps.Width={neededWidth}").ToArray()).ShouldBeEmpty();

        string[] cutByHeight = fits.Append("Wraps.TextOverflowVerticalMode=TruncateLine").Append("Wraps.TextOverflowHorizontalMode=EllipsisLetter").ToArray();
        JsonElement byHeight = GetProblems(projectPath, backend, cutByHeight.Append("Wraps.Height=30").ToArray()).ShouldHaveSingleItem();
        byHeight.GetProperty("missingText").GetString()!.ShouldEndWith("old tower");
        int neededHeight = byHeight.GetProperty("neededHeight").GetInt32();
        GetProblems(projectPath, backend, cutByHeight.Append($"Wraps.Height={neededHeight}").ToArray()).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Item.Title.Text=Shield")]
    [InlineData("Item.Visible=false")]
    [InlineData("Item.Title.WidthUnits=RelativeToChildren")]
    [InlineData("Item.Title.Text=dragon-scale-shoulder-armor")]
    public void TextThatFitsOrWrapsBetweenWords_IsNotListed(string set) =>
        GetProblems(CreateProject(), "skia", set, "Wraps.Visible=true").ShouldBeEmpty();

    // A place to wrap that MonoGame's lines leave out and Skia's keep.
    [SkippableTheory]
    [InlineData("monogame")]
    [InlineData("skia")]
    public void TextThatWrapsAtAZeroWidthSpace_IsNotListed(string backend)
    {
        SkipWithoutDisplay(backend);

        GetProblems(CreateProject(), backend, "Item.Title.Text=dragonscales\u200Bshoulderarmor").ShouldBeEmpty();
    }

    [Fact]
    public void Text_NamesTheTextWithWhatItNeeds()
    {
        string projectPath = CreateProject();

        GumCliProcess result = GumCliProcess.Run(TempDirectory, "layout", projectPath, "Menu", "--backend", "skia",
            "--set", "Wraps.Visible=true", "--set", "Wraps.MaxNumberOfLines=1");

        result.ExitCode.ShouldBe(0, result.Transcript);
        result.StandardOutput.ShouldContain("Texts that don't fit:");
        result.StandardOutput.ShouldMatch("  Item\\.Title: \"Drachenschuppenschulterpanzer\" is broken, needs a width of \\d+, has 120");
        result.StandardOutput.ShouldMatch("  Wraps: \".*old tower\" is cut off, shows 1 of \\d+ lines, needs a height of \\d+ or a width of \\d+ for one line");
    }

    // The canvas is 200x100. A window twice as high shows a canvas of the same height, and 250 wide in this shape.
    [Fact]
    public void Zoom_LaysOutInTheZoomedCanvas()
    {
        string projectPath = CreateProject();
        string[] args = { "layout", projectPath, "Menu", "--backend", "skia", "--set", "Item.Visible=false", "--zoom", "--size", "500x200" };

        GumCliProcess text = GumCliProcess.Run(TempDirectory, args);
        GumCliProcess json = GumCliProcess.Run(TempDirectory, args.Append("--json").ToArray());

        text.ExitCode.ShouldBe(0, text.Transcript);
        text.StandardOutput.ShouldStartWith("Menu on a 250x100 canvas, zoomed to a 500x200 window");
        using JsonDocument document = JsonDocument.Parse(json.StandardOutput);
        JsonElement layout = document.RootElement.GetProperty("layouts")[0];
        layout.GetProperty("canvas").GetProperty("width").GetInt32().ShouldBe(250);
        layout.GetProperty("window").GetProperty("width").GetInt32().ShouldBe(500);
        layout.GetProperty("instances").EnumerateArray().Single(item => item.GetProperty("name").GetString() == "Corner")
            .GetProperty("x").GetInt32().ShouldBe(240);
    }

    [Fact]
    public void Zoom_WithoutASize_ReturnsExitCode2()
    {
        CliTestHelper result = CliTestHelper.Run("layout", CreateProject(), "Menu", "--backend", "skia", "--zoom");

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("--zoom needs the window's size");
    }

    // Some of these texts are also larger than Item or the canvas, which LayoutSpilledTextTests covers.
    private JsonElement[] GetProblems(string projectPath, string backend, params string[] sets) =>
        GetProblems(TempDirectory, projectPath, "Menu", backend, sets)
            .Where(problem => problem.GetProperty("problem").GetString() is "brokenWord" or "cutOff").ToArray();

    internal static JsonElement[] GetProblems(string workingDirectory, string projectPath, string element, string backend, string[] sets)
    {
        GumCliProcess result = GumCliProcess.Run(workingDirectory, new[] { "layout", projectPath, element, "--backend", backend, "--json" }
            .Concat(sets.SelectMany(set => new[] { "--set", set })).ToArray());
        result.ExitCode.ShouldBe(0, result.Transcript);
        using JsonDocument document = JsonDocument.Parse(result.StandardOutput);
        return document.RootElement.GetProperty("layouts")[0].GetProperty("textProblems").Clone().EnumerateArray().ToArray();
    }

    internal static void SkipWithoutDisplay(string backend)
    {
        // Like the other raylib tests here: raylib's window can hang on the macOS CI machines.
        Skip.If(backend == "raylib" && !OperatingSystem.IsWindows(), "raylib is tested on Windows.");
        Skip.If(backend != "skia" && OperatingSystem.IsLinux() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")),
            "The backend's window needs a display.");
    }

    // A 200x100 project. Component Item is 120 wide and has a Text Title that fills its width. Screen Menu has an Item, a
    // hidden Text of several words in a width of 100, and a 10 wide Corner at the right edge.
    private string CreateProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty", "--canvas", "200x100").ExitCode.ShouldBe(0);
        string operationsPath = Path.Combine(TempDirectory, "ops.json");
        File.WriteAllText(operationsPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Item" },
              { "op": "setVariables", "element": "Item", "values": { "Width": 120, "Height": 40 } },
              { "op": "addInstance", "element": "Item", "name": "Title", "type": "Text",
                "values": { "Text": "Drachenschuppenschulterpanzer", "Width": 0, "WidthUnits": "RelativeToParent" } },
              { "op": "addScreen", "name": "Menu" },
              { "op": "addInstance", "element": "Menu", "name": "Item", "type": "Item" },
              { "op": "addInstance", "element": "Menu", "name": "Wraps", "type": "Text",
                "values": { "Text": "Find the [Color=Red]lost shield[/Color] in the old tower", "Width": 100, "WidthUnits": "Absolute",
                  "HeightUnits": "Absolute", "Height": 300, "Visible": false } },
              { "op": "addInstance", "element": "Menu", "name": "Corner", "type": "Rectangle", "anchor": "TopRight",
                "values": { "Width": 10, "Height": 10 } }
            ] }
            """);
        CliTestHelper edit = CliTestHelper.Run("edit", projectPath, operationsPath);
        edit.ExitCode.ShouldBe(0, edit.StandardError);
        return projectPath;
    }
}
