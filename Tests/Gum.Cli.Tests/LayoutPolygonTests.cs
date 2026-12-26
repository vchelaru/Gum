using System.Text.Json;
using System.Xml.Linq;
using Gum.Cli.Tests.EndToEnd;
using Shouldly;
using SkiaSharp;

namespace Gum.Cli.Tests;

/// <summary>
/// The rectangle <c>gumcli layout</c> gives a Polygon. Each run is its own process, for the reasons
/// <see cref="LayoutAndScreenshotSizeTests"/> gives.
/// </summary>
public class LayoutPolygonTests : BaseTestClass
{
    [SkippableTheory]
    [InlineData("monogame", "Ray")]
    [InlineData("raylib", "Ray")]
    [InlineData("skia", "Ray")]
    [InlineData("monogame", "Turned")]
    [InlineData("raylib", "Turned")]
    [InlineData("skia", "Turned")]
    public void Polygon_HasTheRectangleItIsDrawnIn(string backend, string name)
    {
        LayoutTextFitTests.SkipWithoutDisplay(backend);
        string projectPath = CreateProject();
        string set = $"{name}.Visible=true";

        GumCliProcess screenshot = GumCliProcess.Run(TempDirectory, "screenshot", projectPath, "Menu", "--backend", backend,
            "--output", "Shot.png", "--background", "000000", "--set", set);

        screenshot.ExitCode.ShouldBe(0, screenshot.Transcript);
        SKRectI drawn = GetDrawn(Path.Combine(TempDirectory, "Shot.png"));
        JsonElement polygon = GetInstance(projectPath, name, backend, set);
        // A backend can leave a sharp tip a few pixels short.
        polygon.GetProperty("x").GetDouble().ShouldBe(drawn.Left, 3);
        polygon.GetProperty("y").GetDouble().ShouldBe(drawn.Top, 3);
        polygon.GetProperty("width").GetDouble().ShouldBe(drawn.Width, 3);
        polygon.GetProperty("height").GetDouble().ShouldBe(drawn.Height, 3);
    }

    [Fact]
    public void PolygonPoints_DecideHowFarItIsOutside()
    {
        string projectPath = CreateProject();

        JsonElement inside = GetInstance(projectPath, "Ray", "skia", "Ray.Visible=true");
        JsonElement outside = GetInstance(projectPath, "Ray", "skia", "Ray.Visible=true", "Ray.Points=[[0,0],[190,0],[190,20],[0,0]]");

        inside.TryGetProperty("outsideCanvas", out _).ShouldBeFalse();
        outside.GetProperty("width").GetInt32().ShouldBe(190);
        outside.GetProperty("outsideCanvas").GetProperty("right").GetInt32().ShouldBe(40);
        // Its parent is 100 wide.
        outside.GetProperty("outsideParent").GetProperty("right").GetInt32().ShouldBe(100);
    }

    // gumcli edit refuses such a list, so only a file edited by hand has one.
    [SkippableTheory]
    [InlineData("monogame")]
    [InlineData("raylib")]
    [InlineData("skia")]
    public void PolygonWithoutPoints_IsEmptyAtItsPosition(string backend)
    {
        LayoutTextFitTests.SkipWithoutDisplay(backend);
        string projectPath = CreateProject();
        string screenPath = Path.Combine(Path.GetDirectoryName(projectPath)!, "Screens", "Menu.gusx");
        XDocument screen = XDocument.Load(screenPath);
        screen.Descendants("VariableList").Single(list => list.Element("Name")!.Value == "Ray.Points").Element("Value")!.RemoveNodes();
        screen.Save(screenPath);

        JsonElement polygon = GetInstance(projectPath, "Ray", backend, "Ray.Visible=true");

        polygon.GetProperty("x").GetInt32().ShouldBe(50);
        polygon.GetProperty("y").GetInt32().ShouldBe(5);
        polygon.GetProperty("width").GetInt32().ShouldBe(0);
        polygon.GetProperty("height").GetInt32().ShouldBe(0);
    }

    private JsonElement GetInstance(string projectPath, string name, string backend, params string[] sets)
    {
        GumCliProcess result = GumCliProcess.Run(TempDirectory, new[] { "layout", projectPath, "Menu", "--backend", backend, "--json" }
            .Concat(sets.SelectMany(set => new[] { "--set", set })).ToArray());
        result.ExitCode.ShouldBe(0, result.Transcript);
        using JsonDocument document = JsonDocument.Parse(result.StandardOutput);
        return document.RootElement.GetProperty("layouts")[0].GetProperty("instances").EnumerateArray()
            .Single(item => item.GetProperty("name").GetString() == name).Clone();
    }

    private static SKRectI GetDrawn(string path)
    {
        using SKBitmap bitmap = SKBitmap.Decode(path);
        List<(int X, int Y)> pixels = Enumerable.Range(0, bitmap.Width * bitmap.Height)
            .Select(i => (X: i % bitmap.Width, Y: i / bitmap.Width))
            .Where(pixel => bitmap.GetPixel(pixel.X, pixel.Y).Red > 100).ToList();
        return new SKRectI(pixels.Min(pixel => pixel.X), pixels.Min(pixel => pixel.Y),
            pixels.Max(pixel => pixel.X) + 1, pixels.Max(pixel => pixel.Y) + 1);
    }

    // A 200x100 project. Screen Menu has a 100 wide Holder at 40 with a hidden 80x20 Polygon Ray at 10 in it, and a hidden,
    // rotated instance of a component based on Polygon, with points left of and above its position.
    private string CreateProject()
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumx");
        CliTestHelper.Run("new", projectPath, "--template", "empty", "--canvas", "200x100").ExitCode.ShouldBe(0);
        string operationsPath = Path.Combine(TempDirectory, "ops.json");
        File.WriteAllText(operationsPath, """
            { "version": 1, "operations": [
              { "op": "addComponent", "name": "Shape", "baseType": "Polygon" },
              { "op": "addScreen", "name": "Menu" },
              { "op": "addInstance", "element": "Menu", "name": "Holder", "type": "Container", "values": { "X": 40, "Width": 100, "Height": 50 } },
              { "op": "addInstance", "element": "Menu", "name": "Ray", "type": "Polygon", "parent": "Holder",
                "values": { "X": 10, "Y": 5, "Points": [[0, 0], [80, 0], [80, 20], [0, 0]], "Visible": false } },
              { "op": "addInstance", "element": "Menu", "name": "Turned", "type": "Shape",
                "values": { "X": 80, "Y": 50, "Rotation": 30, "Points": [[-20, -10], [60, 0], [60, 30], [-20, -10]], "Visible": false } }
            ] }
            """);
        CliTestHelper edit = CliTestHelper.Run("edit", projectPath, operationsPath);
        edit.ExitCode.ShouldBe(0, edit.StandardError);
        return projectPath;
    }
}
