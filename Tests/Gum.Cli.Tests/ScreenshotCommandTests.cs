using System.Runtime.InteropServices;
using Gum.Cli.Tests.EndToEnd;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.ProjectServices;
using Shouldly;
using SkiaSharp;

namespace Gum.Cli.Tests;

public class ScreenshotCommandTests : BaseTestClass
{
    // Proves `--backend raylib` actually dispatches to RaylibScreenshotService end-to-end through
    // the CLI's option parsing (#4174) — pixel-level rendering correctness is covered by
    // Gum.ProjectServices.Raylib.Tests. The default (MonoGame) backend is covered by
    // Screenshot_DefaultBackend_JsonProject_DrawsOnlyTheCardOverExactBackground, in its own process.
    //
    // Windows-only: raylib's window creation hangs on macOS CI runners (GLFW/Cocoa needs the main
    // thread — see RaylibGum.Tests' CI history, #3233), and this project's CI step runs on both
    // OSes, unlike RaylibGum.Tests' own step which is gated to Windows.
    [Fact]
    public void Screenshot_WithRaylibBackend_WritesPngFile()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return;
        }

        string projectPath = CreateProjectWithScreen();
        string outputPath = Path.Combine(TempDirectory, "Screen.png");

        CliTestHelper result = CliTestHelper.Run(
            "screenshot", projectPath, "Screen", "--output", outputPath, "--backend", "raylib");

        result.ExitCode.ShouldBe(0, result.StandardError);
        File.Exists(outputPath).ShouldBeTrue();
    }

    // Proves `--backend skia` dispatches to SkiaGumScreenshotService (#7965); pixel checks are in
    // Gum.ProjectServices.SkiaGum.Tests. Skia renders to a CPU raster, so no OS gate is needed.
    [Fact]
    public void Screenshot_WithSkiaBackend_WritesPngWithBackgroundColor()
    {
        string projectPath = CreateProjectWithScreen();
        string outputPath = Path.Combine(TempDirectory, "Screen.png");

        CliTestHelper result = CliTestHelper.Run(
            "screenshot", projectPath, "Screen", "--output", outputPath,
            "--backend", "skia", "--background", "1E2A38", "--width", "64", "--height", "32");

        result.ExitCode.ShouldBe(0, result.StandardError);

        using SKBitmap bitmap = SKBitmap.Decode(outputPath);
        bitmap.Width.ShouldBe(64);
        bitmap.Height.ShouldBe(32);
        bitmap.GetPixel(10, 10).ShouldBe(new SKColor(0x1E, 0x2A, 0x38, 255));
    }

    [Fact]
    public void Screenshot_WithUnknownBackend_ReturnsExitCode2()
    {
        string projectPath = CreateProjectWithScreen();

        CliTestHelper result = CliTestHelper.Run(
            "screenshot", projectPath, "Screen", "--backend", "nonexistent");

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("Unknown backend");
    }

    // Windows-only for the same reason as Screenshot_WithRaylibBackend_WritesPngFile above:
    // raylib's window creation hangs on macOS CI (GLFW/Cocoa main-thread requirement, #3233).
    [Fact]
    public void Screenshot_WithBackgroundOption_RendersOpaqueBackgroundColor()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return;
        }

        string projectPath = CreateProjectWithScreen();
        string outputPath = Path.Combine(TempDirectory, "Screen.png");

        CliTestHelper result = CliTestHelper.Run(
            "screenshot", projectPath, "Screen", "--output", outputPath,
            "--backend", "raylib", "--background", "1E2A38");

        result.ExitCode.ShouldBe(0, result.StandardError);

        // The Screen has no content, so every pixel is the clear color.
        using SKBitmap bitmap = SKBitmap.Decode(outputPath);
        SKColor pixel = bitmap.GetPixel(0, 0);
        pixel.Red.ShouldBe((byte)0x1E);
        pixel.Green.ShouldBe((byte)0x2A);
        pixel.Blue.ShouldBe((byte)0x38);
        pixel.Alpha.ShouldBe((byte)255);
    }

    [Fact]
    public void Screenshot_Help_ShowsMonoGameAsTheDefaultBackend() =>
        CliTestHelper.Run("screenshot", "--help").StandardOutput.ShouldContain("[default: monogame]");

    // The default backend, MonoGame, opens a window, so gumcli runs as its own process.
    [SkippableTheory]
    [InlineData("Cards/Card", true)]
    [InlineData("CardScreen", true)]
    [InlineData("Cards/Blank", false)]
    public void Screenshot_DefaultBackend_JsonProject_DrawsOnlyTheCardOverExactBackground(string element, bool drawsCard)
    {
        Skip.If(OperatingSystem.IsLinux() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")),
            "MonoGame's window needs a display.");
        string projectPath = CreateJsonCardProject(canvasWidth: 64, canvasHeight: 48, cardWidth: 32, cardHeight: 16);
        string outputPath = Path.Combine(TempDirectory, "Element.png");

        GumCliProcess result = GumCliProcess.Run(TempDirectory,
            "screenshot", projectPath, element, "--output", outputPath, "--background", "1E1E24");

        result.ExitCode.ShouldBe(0, result.Transcript);
        result.StandardOutput.ShouldContain("Screenshot written to:");
        using SKBitmap bitmap = SKBitmap.Decode(outputPath);
        (bitmap.Width, bitmap.Height).ShouldBe((64, 48));
        SKColor background = new SKColor(30, 30, 36, 255);
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                SKColor pixel = bitmap.GetPixel(x, y);
                if (drawsCard && x < 32 && y < 16)
                {
                    // Apos.Shapes dithers shape colors, so a solid fill can be one level off.
                    Math.Min(pixel.Red, Math.Min(pixel.Green, pixel.Blue)).ShouldBeGreaterThanOrEqualTo((byte)254, $"pixel ({x}, {y})");
                    pixel.Alpha.ShouldBe((byte)255, $"pixel ({x}, {y})");
                }
                else
                {
                    pixel.ShouldBe(background, $"pixel ({x}, {y})");
                }
            }
        }
    }

    [Fact]
    public void Screenshot_WithInvalidBackgroundOption_ReturnsExitCode2()
    {
        string projectPath = CreateProjectWithScreen();

        CliTestHelper result = CliTestHelper.Run(
            "screenshot", projectPath, "Screen", "--background", "notacolor");

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain("Invalid --background value");
    }

    // The hint comes from watching what the render reports, so every backend that logs the missing
    // font shares it; raylib is the one a test can run here (see the Windows note above).
    [Fact]
    public void Screenshot_WithMissingFont_PrintsOneFontsHint()
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            return;
        }

        string projectPath = CreateProjectWithScreen(addText: true);
        string outputPath = Path.Combine(TempDirectory, "Screen.png");

        CliTestHelper result = CliTestHelper.Run(
            "screenshot", projectPath, "Screen", "--output", outputPath, "--backend", "raylib");

        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardError.ShouldContain("No usable font could be resolved");
        result.StandardError.ShouldContain("gumcli fonts");
        result.StandardError.Split("gumcli fonts").Length.ShouldBe(2, "the hint is printed once");
    }

    [Fact]
    public void Screenshot_WithoutMissingFont_PrintsNoFontsHint()
    {
        string projectPath = CreateProjectWithScreen(addText: false);
        string outputPath = Path.Combine(TempDirectory, "Screen.png");

        CliTestHelper result = CliTestHelper.Run(
            "screenshot", projectPath, "Screen", "--output", outputPath, "--backend", "skia");

        result.ExitCode.ShouldBe(0, result.StandardError);
        result.StandardError.ShouldNotContain("gumcli fonts");
    }

    // A .gumj project with no XML files left: component Cards/Card (a filled white Rectangle its own size), component
    // Cards/Blank (one hidden Sprite) and screen CardScreen (one Card).
    private string CreateJsonCardProject(int canvasWidth, int canvasHeight, float cardWidth, float cardHeight)
    {
        string xmlPath = Path.Combine(TempDirectory, "Project.gumx");
        GumProjectSave project = new ProjectCreator().Create(xmlPath);
        project.DefaultCanvasWidth = canvasWidth;
        project.DefaultCanvasHeight = canvasHeight;

        ComponentSave card = new ComponentSave { Name = "Cards/Card", BaseType = "Container" };
        StateSave cardState = new StateSave { Name = "Default", ParentContainer = card };
        card.States.Add(cardState);
        card.Instances.Add(new InstanceSave { Name = "Fill", BaseType = "Rectangle", ParentContainer = card });
        cardState.SetValue("Width", cardWidth, "float");
        cardState.SetValue("Height", cardHeight, "float");
        cardState.SetValue("Fill.Width", cardWidth, "float");
        cardState.SetValue("Fill.Height", cardHeight, "float");
        cardState.SetValue("Fill.IsFilled", true, "bool");

        ComponentSave blank = new ComponentSave { Name = "Cards/Blank", BaseType = "Container" };
        StateSave blankState = new StateSave { Name = "Default", ParentContainer = blank };
        blank.States.Add(blankState);
        blank.Instances.Add(new InstanceSave { Name = "Icon", BaseType = "Sprite", ParentContainer = blank });
        blankState.SetValue("Icon.Visible", false, "bool");

        ScreenSave screen = new ScreenSave { Name = "CardScreen" };
        screen.States.Add(new StateSave { Name = "Default", ParentContainer = screen });
        screen.Instances.Add(new InstanceSave { Name = "Card", BaseType = "Cards/Card", ParentContainer = screen });

        foreach (ComponentSave component in new[] { card, blank })
        {
            project.Components.Add(component);
            project.ComponentReferences.Add(new ElementReference { Name = component.Name, ElementType = ElementType.Component });
        }
        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference { Name = screen.Name, ElementType = ElementType.Screen });
        project.Save(xmlPath, saveElements: true);

        CliTestHelper.Run("convert-to-json", xmlPath).ExitCode.ShouldBe(0);
        foreach (string file in Directory.GetFiles(TempDirectory, "*", SearchOption.AllDirectories))
        {
            if (Path.GetExtension(file) is ".gumx" or ".gusx" or ".gucx" or ".gutx" or ".behx")
            {
                File.Delete(file);
            }
        }
        return Path.ChangeExtension(xmlPath, ".gumj");
    }

    private string CreateProjectWithScreen(bool addText = false)
    {
        string projectPath = Path.Combine(TempDirectory, "Project.gumx");

        ProjectCreator creator = new ProjectCreator();
        GumProjectSave project = creator.Create(projectPath);

        ScreenSave screen = new ScreenSave { Name = "Screen" };
        StateSave defaultState = new StateSave { Name = "Default", ParentContainer = screen };
        screen.States.Add(defaultState);

        if (addText)
        {
            // A new project ships its default Text font baked; emptying FontCache makes this Text's font missing.
            screen.Instances.Add(new InstanceSave { Name = "Label", BaseType = "Text", ParentContainer = screen });
            foreach (string cachedFile in Directory.GetFiles(Path.Combine(TempDirectory, "FontCache")))
            {
                File.Delete(cachedFile);
            }
        }

        project.Screens.Add(screen);
        project.ScreenReferences.Add(new ElementReference
        {
            Name = "Screen",
            ElementType = ElementType.Screen,
        });

        project.Save(projectPath, saveElements: true);

        return projectPath;
    }
}
