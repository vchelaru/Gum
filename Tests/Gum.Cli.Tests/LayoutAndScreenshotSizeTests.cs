using System.Text.Json;
using Gum.Cli.Tests.EndToEnd;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Managers;
using Gum.ProjectServices;
using Shouldly;
using SkiaSharp;

namespace Gum.Cli.Tests;

/// <summary>
/// <c>gumcli layout</c>, and <c>gumcli screenshot</c>'s <c>--size</c> and <c>--zoom</c>. Renders run gumcli as its own
/// process, for the reasons <see cref="ScreenshotScaleAndOverrideTests"/> and the default backend give.
/// </summary>
public class LayoutAndScreenshotSizeTests : BaseTestClass
{
    [Fact]
    public void Layout_PrintsEveryInstanceUnderItsParent_AndNamesTheOnesOutside()
    {
        string projectPath = CreateProject();

        GumCliProcess result = GumCliProcess.Run(TempDirectory, "layout", projectPath, "Screen", "--backend", "skia");

        result.ExitCode.ShouldBe(0, result.Transcript);
        result.StandardOutput.ReplaceLineEndings("\n").TrimEnd().ShouldBe("""
            Screen on a 200x100 canvas
                          x   y  width  height
            Screen        0   0    200     100
              Box        10  20     50      30
                Wide     50  25     25      10
              Edge      190   0     20      10
              Gone      hidden
              Turned     80  20     10      40
              Holder      0  60     40      20
                InSlot    0  60     10      10
            Outside the canvas or its parent:
              Edge: 10 past the right of the canvas
              Wide: 15 past the right of "Box"
            Texts that don't fit: none
            (A spill no larger than the empty space of a text's line is not listed.)
            """.ReplaceLineEndings("\n"));
    }

    [SkippableTheory]
    [InlineData("monogame")]
    [InlineData("raylib")]
    [InlineData("skia")]
    public void Layout_Json_GivesEachSizeWithParentsAndOverflow(string backend)
    {
        SkipWithoutDisplay(backend);
        string projectPath = CreateProject();

        GumCliProcess result = GumCliProcess.Run(TempDirectory, "layout", projectPath, "Screen", "--backend", backend, "--json",
            "--size", "200x100", "--size", "300x50");

        result.ExitCode.ShouldBe(0, result.Transcript);
        using JsonDocument document = JsonDocument.Parse(result.StandardOutput);
        document.RootElement.GetProperty("element").GetString().ShouldBe("Screen");
        JsonElement[] layouts = document.RootElement.GetProperty("layouts").EnumerateArray().ToArray();
        layouts.Select(layout => (layout.GetProperty("canvas").GetProperty("width").GetInt32(), layout.GetProperty("canvas").GetProperty("height").GetInt32()))
            .ShouldBe(new[] { (200, 100), (300, 50) });
        layouts[1].GetProperty("width").GetInt32().ShouldBe(300);

        JsonElement wide = Instance(layouts[0], "Wide");
        wide.GetProperty("type").GetString().ShouldBe("Rectangle");
        wide.GetProperty("parent").GetString().ShouldBe("Box");
        wide.GetProperty("x").GetInt32().ShouldBe(50);
        wide.GetProperty("outsideParent").GetProperty("right").GetInt32().ShouldBe(15);
        wide.TryGetProperty("outsideCanvas", out _).ShouldBeFalse();
        Instance(layouts[0], "InSlot").GetProperty("parent").GetString().ShouldBe("Holder.Slot");
        Instance(layouts[0], "Gone").GetProperty("visible").GetBoolean().ShouldBeFalse();
        Instance(layouts[0], "Gone").TryGetProperty("x", out _).ShouldBeFalse();
        Instance(layouts[0], "Edge").GetProperty("outsideCanvas").GetProperty("right").GetInt32().ShouldBe(10);
        Instance(layouts[1], "Edge").TryGetProperty("outsideCanvas", out _).ShouldBeFalse();
        Instance(layouts[1], "Holder").GetProperty("outsideCanvas").GetProperty("bottom").GetInt32().ShouldBe(30);
    }

    [Fact]
    public void Layout_WithSet_LaysOutThatState()
    {
        string projectPath = CreateProject();

        GumCliProcess result = GumCliProcess.Run(TempDirectory, "layout", projectPath, "Holder", "--backend", "skia",
            "--set", "SizeState=Big");

        result.ExitCode.ShouldBe(0, result.Transcript);
        result.StandardOutput.ReplaceLineEndings("\n").TrimEnd().ShouldBe("""
            Holder on a 200x100 canvas
                    x  y  width  height
            Holder  0  0     90      20
              Slot  0  0     90      20
            Outside the canvas or its parent: none
            Texts that don't fit: none
            (A spill no larger than the empty space of a text's line is not listed.)
            """.ReplaceLineEndings("\n"));
    }

    [Theory]
    [InlineData(2, "Invalid --size value '200'", "Screen", "--size", "200")]
    [InlineData(2, "Invalid --set value 'Width'", "Screen", "--set", "Width")]
    [InlineData(1, "\"Missing\" not found", "Missing")]
    [InlineData(1, "\"Huge\" is not a state of category \"Size\"", "Holder", "--set", "SizeState=Huge")]
    public void Layout_ThatCannotRun_SaysWhyAndPrintsNothing(int exitCode, string message, params string[] args)
    {
        string projectPath = CreateProject();

        GumCliProcess result = GumCliProcess.Run(TempDirectory,
            new[] { "layout", projectPath }.Concat(args).Concat(new[] { "--backend", "skia" }).ToArray());

        result.ExitCode.ShouldBe(exitCode, result.Transcript);
        result.StandardError.ShouldContain(message);
        result.StandardOutput.ShouldBeEmpty();
    }

    // The canvas is 200x100, so a 100x50 window shows the 50x30 box at half its size, and one past 200x100 enlarges it.
    [SkippableTheory]
    [InlineData("monogame")]
    [InlineData("raylib")]
    [InlineData("skia")]
    public void Screenshot_WithSizesAndZoom_WritesOneZoomedPicturePerSize(string backend)
    {
        SkipWithoutDisplay(backend);
        string projectPath = CreateProject();

        GumCliProcess result = GumCliProcess.Run(TempDirectory, "screenshot", projectPath, "Screen", "--backend", backend,
            "--output", "Shot.png", "--background", "000000", "--zoom", "--size", "100x50", "--size", "500x200");

        result.ExitCode.ShouldBe(0, result.Transcript);
        File.Exists(Path.Combine(TempDirectory, "Shot.png")).ShouldBeFalse();
        using SKBitmap small = SKBitmap.Decode(Path.Combine(TempDirectory, "Shot_100x50.png"));
        using SKBitmap large = SKBitmap.Decode(Path.Combine(TempDirectory, "Shot_500x200.png"));
        (small.Width, small.Height, large.Width, large.Height).ShouldBe((100, 50, 500, 200));
        // Edge is at 190,0 and 20x10.
        small.GetPixel(93, 2).Red.ShouldBeLessThan((byte)10);
        small.GetPixel(97, 2).Red.ShouldBeGreaterThan((byte)245);
        large.GetPixel(376, 10).Red.ShouldBeLessThan((byte)10);
        large.GetPixel(384, 10).Red.ShouldBeGreaterThan((byte)245);
        large.GetPixel(416, 10).Red.ShouldBeGreaterThan((byte)245);
        large.GetPixel(424, 10).Red.ShouldBeLessThan((byte)10);
    }

    [Fact]
    public void Screenshot_WithOneSizeAndNoZoom_WritesTheOutputWithThatCanvas()
    {
        string projectPath = CreateProject();

        GumCliProcess result = GumCliProcess.Run(TempDirectory, "screenshot", projectPath, "Screen", "--backend", "skia",
            "--output", "Shot.png", "--background", "000000", "--size", "400x200");

        result.ExitCode.ShouldBe(0, result.Transcript);
        using SKBitmap picture = SKBitmap.Decode(Path.Combine(TempDirectory, "Shot.png"));
        (picture.Width, picture.Height).ShouldBe((400, 200));
        picture.GetPixel(200, 5).ShouldBe(SKColors.White);
        picture.GetPixel(384, 10).ShouldBe(SKColors.Black);
    }

    [Theory]
    [InlineData("Invalid --size value '1280'", "--size", "1280")]
    [InlineData("Invalid --size value '0x50'", "--size", "0x50")]
    [InlineData("--size cannot be combined with --width or --height", "--size", "100x50", "--width", "100")]
    [InlineData("--zoom needs the window's size", "--zoom")]
    [InlineData("--zoom needs the window's size", "--zoom", "--width", "100")]
    public void Screenshot_WithSizeOptionsThatDoNotFit_ReturnsExitCode2(string message, params string[] options)
    {
        string projectPath = CreateProject();

        CliTestHelper result = CliTestHelper.Run(
            new[] { "screenshot", projectPath, "Screen", "--backend", "skia" }.Concat(options).ToArray());

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain(message);
    }

    private static void SkipWithoutDisplay(string backend)
    {
        // Like the other raylib tests here: raylib's window can hang on the macOS CI machines.
        Skip.If(backend == "raylib" && !OperatingSystem.IsWindows(), "raylib is tested on Windows.");
        Skip.If(backend != "skia" && OperatingSystem.IsLinux() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")),
            "The backend's window needs a display.");
    }

    private static JsonElement Instance(JsonElement layout, string name) =>
        layout.GetProperty("instances").EnumerateArray().Single(item => item.GetProperty("name").GetString() == name);

    /// <summary>
    /// A 200x100 project. Component Holder is 40x20, or 90 wide in state Size/Big, and its instance Slot fills it. Screen
    /// has the instances <see cref="Layout_PrintsEveryInstanceUnderItsParent_AndNamesTheOnesOutside"/> lists, where Turned
    /// is 40x10 turned a quarter counterclockwise and InSlot is in Holder's Slot.
    /// </summary>
    private string CreateProject()
    {
        string projectPath = Path.Combine(TempDirectory, "Project.gumx");
        GumProjectSave project = new ProjectCreator().Create(projectPath);
        project.DefaultCanvasWidth = 200;
        project.DefaultCanvasHeight = 100;

        ComponentSave holder = new ComponentSave { Name = "Holder", BaseType = "Container" };
        StateSave holderState = new StateSave { Name = "Default", ParentContainer = holder };
        holder.States.Add(holderState);
        holderState.SetValue("Width", 40f, "float");
        holderState.SetValue("Height", 20f, "float");
        holder.Instances.Add(new InstanceSave { Name = "Slot", BaseType = "Container", ParentContainer = holder });
        foreach (string size in new[] { "Width", "Height" })
        {
            holderState.SetValue($"Slot.{size}", 0f, "float");
            holderState.SetValue($"Slot.{size}Units", DimensionUnitType.RelativeToParent, "DimensionUnitType");
        }
        StateSave big = new StateSave { Name = "Big", ParentContainer = holder };
        big.SetValue("Width", 90f, "float");
        holder.Categories.Add(new StateSaveCategory { Name = "Size", States = { big } });

        ScreenSave screen = new ScreenSave { Name = "Screen" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(state);
        void Add(string name, string type, float x, float y, float width, float height)
        {
            screen.Instances.Add(new InstanceSave { Name = name, BaseType = type, ParentContainer = screen });
            state.SetValue($"{name}.X", x, "float");
            state.SetValue($"{name}.Y", y, "float");
            state.SetValue($"{name}.Width", width, "float");
            state.SetValue($"{name}.Height", height, "float");
            if (type == "Rectangle")
            {
                state.SetValue($"{name}.IsFilled", true, "bool");
            }
        }
        Add("Box", "Container", 10, 20, 50, 30);
        Add("Edge", "Rectangle", 190, 0, 20, 10);
        Add("Gone", "Rectangle", 300, 0, 20, 10);
        state.SetValue("Gone.Visible", false, "bool");
        Add("Turned", "Rectangle", 80, 60, 40, 10);
        state.SetValue("Turned.Rotation", 90f, "float");
        Add("Holder", "Holder", 0, 60, 40, 20);
        Add("InSlot", "Rectangle", 0, 0, 10, 10);
        state.SetValue("InSlot.Parent", "Holder.Slot", "string");
        Add("Wide", "Rectangle", 40, 5, 25, 10);
        state.SetValue("Wide.Parent", "Box", "string");

        project.Components.Add(holder);
        project.ComponentReferences.Add(new ElementReference { Name = "Holder", ElementType = ElementType.Component });
        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = "Screen", ElementType = ElementType.Screen });
        project.Save(projectPath, saveElements: true);
        return projectPath;
    }
}
