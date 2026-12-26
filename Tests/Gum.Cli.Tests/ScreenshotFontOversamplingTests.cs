using Gum.Cli.Tests.EndToEnd;
using Shouldly;

namespace Gum.Cli.Tests;

/// <summary>
/// The project's <c>UseFontOversampling</c> in <c>gumcli screenshot --zoom</c>, and the note where it does nothing.
/// </summary>
public class ScreenshotFontOversamplingTests : BaseTestClass
{
    private const string NoEffect = "UseFontOversampling has no effect while FontGenerator is BmFont, in a game or in a picture. Set FontGenerator to KernSmith.";

    [SkippableTheory]
    [InlineData("monogame")]
    [InlineData("raylib")]
    public void Zoom_WithKernSmith_DrawsTextFromAFontOfThatSize(string backend)
    {
        // Like the other raylib tests here: raylib's window can hang on the macOS CI machines.
        Skip.If(backend == "raylib" && !OperatingSystem.IsWindows(), "raylib is tested on Windows.");
        Skip.If(!HasDisplay, "The backend's window needs a display.");
        string projectPath = CreateProject("""{ "op": "setProjectProperty", "name": "FontGenerator", "value": "KernSmith" }""");

        byte[] scaled = Screenshot(projectPath, backend, out string scaledErrors);
        Edit(projectPath, OversamplingOn).StandardOutput.ShouldNotContain("has no effect");
        byte[] sharp = Screenshot(projectPath, backend, out string sharpErrors);

        sharp.ShouldNotBe(scaled);
        (scaledErrors + sharpErrors).ShouldNotContain("hint:");

        // A font the project lacks is still reported.
        Screenshot(projectPath, backend, out string missingErrors, "--set", "Title.FontSize=47");
        missingErrors.ShouldContain("Font47");
    }

    [Fact]
    public void WithBmFont_EditAndZoomedScreenshotSayItHasNoEffect()
    {
        string projectPath = CreateProject("""{ "op": "setProjectProperty", "name": "TextureFilter", "value": "Linear" }""");

        Edit(projectPath, OversamplingOn).StandardOutput.ShouldContain(NoEffect + Environment.NewLine);
        Edit(projectPath, """{ "op": "setVariable", "element": "Menu", "name": "Title.X", "value": 1 }""")
            .StandardOutput.ShouldNotContain("has no effect");

        if (HasDisplay)
        {
            Screenshot(projectPath, "monogame", out string errors);
            errors.ShouldContain("hint: " + NoEffect);
        }
        // Skia draws text at its size on screen without the setting.
        Screenshot(projectPath, "skia", out string skiaErrors);
        skiaErrors.ShouldNotContain("hint:");

        Edit(projectPath, """{ "op": "setProjectProperty", "name": "UseFontOversampling", "value": false }""")
            .StandardOutput.ShouldNotContain("has no effect");
    }

    private const string OversamplingOn = """{ "op": "setProjectProperty", "name": "UseFontOversampling", "value": true }""";

    private static bool HasDisplay => !OperatingSystem.IsLinux() || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"));

    // A new project comes with its font at size 18, and not at the 27 that this zoom needs.
    private byte[] Screenshot(string projectPath, string backend, out string errors, params string[] options)
    {
        GumCliProcess result = GumCliProcess.Run(TempDirectory, new[] { "screenshot", projectPath, "Menu", "--backend", backend,
            "--output", "Shot.png", "--zoom", "--size", "300x150" }.Concat(options).ToArray());
        result.ExitCode.ShouldBe(0, result.Transcript);
        errors = result.StandardError;
        return File.ReadAllBytes(Path.Combine(TempDirectory, "Shot.png"));
    }

    private string CreateProject(string operation)
    {
        string projectPath = Path.Combine(TempDirectory, "MyProject", "MyProject.gumj");
        CliTestHelper.Run("new", projectPath).ExitCode.ShouldBe(0);
        Edit(projectPath, """
            { "op": "setProjectProperty", "name": "DefaultCanvasWidth", "value": 200 },
            { "op": "setProjectProperty", "name": "DefaultCanvasHeight", "value": 100 },
            { "op": "addScreen", "name": "Menu" },
            { "op": "addInstance", "element": "Menu", "name": "Title", "type": "Text", "values": { "Text": "Shop", "FontSize": 18 } },
            """ + operation);
        return projectPath;
    }

    private CliTestHelper Edit(string projectPath, string operations)
    {
        string path = Path.Combine(TempDirectory, "ops.json");
        File.WriteAllText(path, "{ \"version\": 1, \"operations\": [ " + operations + " ] }");
        CliTestHelper result = CliTestHelper.Run("edit", projectPath, path);
        result.ExitCode.ShouldBe(0, result.StandardError);
        return result;
    }
}
