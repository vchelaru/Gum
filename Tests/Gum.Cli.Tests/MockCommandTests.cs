using Gum.Cli.Tests.EndToEnd;
using Gum.DataTypes;
using Gum.ProjectServices;
using Shouldly;
using SkiaSharp;

namespace Gum.Cli.Tests;

/// <summary><c>gumcli mock</c> draws an operations file and leaves nothing else behind (#9982).</summary>
public class MockCommandTests : BaseTestClass
{
    // Where Path.GetTempPath() looks, on Windows and elsewhere.
    private static readonly string[] TempVariables = { "TMP", "TMPDIR" };

    private readonly Dictionary<string, string?> _previousTemp =
        TempVariables.ToDictionary(name => name, name => Environment.GetEnvironmentVariable(name));

    // The system's temporary folder for the command, so a test sees everything that is left in it.
    private readonly string _systemTemp;

    public MockCommandTests()
    {
        _systemTemp = Path.Combine(TempDirectory, "SystemTemp");
        Directory.CreateDirectory(_systemTemp);
        foreach (string name in TempVariables)
        {
            Environment.SetEnvironmentVariable(name, _systemTemp);
        }
    }

    public override void Dispose()
    {
        foreach ((string name, string? value) in _previousTemp)
        {
            Environment.SetEnvironmentVariable(name, value);
        }
        base.Dispose();
    }

    [SkippableFact]
    public void Mock_FileThatAddsOneScreen_DrawsItWithItsFontsAndRemovesTheProject()
    {
        SkipWithoutDisplay();
        string operations = WriteOperations("""
            { "op": "addScreen", "name": "Hud" },
            { "op": "addInstance", "element": "Hud", "name": "Panel", "type": "Rectangle",
              "values": { "X": 0, "Y": 0, "Width": 32, "Height": 48, "IsFilled": true, "FillColor": "#C80000" } },
            { "op": "addInstance", "element": "Hud", "name": "Label", "type": "Text", "values": { "X": 40, "Text": "I", "FontSize": 31 } }
            """);
        string outputPath = Path.Combine(TempDirectory, "Hud.png");

        // The default backend opens a window, so gumcli runs as its own process.
        GumCliProcess result = GumCliProcess.Run(TempDirectory,
            "mock", operations, "--output", outputPath, "--size", "64x48", "--background", "1E1E24");

        result.ExitCode.ShouldBe(0, result.Transcript);
        result.StandardOutput.Trim().ShouldBe($"Screenshot written to: {outputPath}");
        // Printed when a font the picture needs was not generated.
        result.Transcript.ShouldNotContain("hint:");
        using SKBitmap bitmap = SKBitmap.Decode(outputPath);
        (bitmap.Width, bitmap.Height).ShouldBe((64, 48));
        bitmap.GetPixel(60, 44).ShouldBe(new SKColor(30, 30, 36, 255));
        // Apos.Shapes dithers shape colors, so a solid fill can be one level off.
        SKColor panel = bitmap.GetPixel(16, 24);
        ((int)panel.Red).ShouldBeInRange(199, 201);
        ((int)panel.Green).ShouldBeLessThanOrEqualTo(1);
        Directory.GetFileSystemEntries(_systemTemp, "GumMock*").ShouldBeEmpty();
    }

    [SkippableFact]
    public void Mock_WithKeep_SavesTheProjectAndDrawsTheNamedElement()
    {
        SkipWithoutDisplay();
        string operations = WriteOperations("""
            { "op": "addScreen", "name": "First" },
            { "op": "addScreen", "name": "Second" }
            """);

        GumCliProcess result = GumCliProcess.Run(TempDirectory, "mock", operations, "Second", "--keep", "Kept");

        string projectPath = Path.Combine(TempDirectory, "Kept", "Kept.gumj");
        result.ExitCode.ShouldBe(0, result.Transcript);
        result.StandardOutput.ShouldContain("Created project: ");
        File.Exists(Path.Combine(TempDirectory, "Second.png")).ShouldBeTrue();
        GumProjectSave project = new ProjectLoader().Load(projectPath).Project!;
        project.Screens.Select(screen => screen.Name).ShouldBe(new[] { "First", "Second" });
        Directory.GetFileSystemEntries(_systemTemp, "GumMock*").ShouldBeEmpty();
    }

    [SkippableTheory]
    [InlineData(true)]
    [InlineData(false)]
    public void Mock_WithKeepWhenTheRenderFails_LeavesNoProject(bool folderExists)
    {
        SkipWithoutDisplay();
        string operations = WriteOperations("""{ "op": "addScreen", "name": "Hud" }""");
        string keep = Path.Combine(TempDirectory, "Kept");
        if (folderExists)
        {
            Directory.CreateDirectory(keep);
        }

        GumCliProcess result = GumCliProcess.Run(TempDirectory, "mock", operations, "Missing", "--keep", keep);

        result.ExitCode.ShouldBe(1, result.Transcript);
        result.StandardError.ShouldContain("\"Missing\" not found");
        Directory.Exists(keep).ShouldBe(folderExists);
        if (folderExists)
        {
            Directory.GetFileSystemEntries(keep).ShouldBeEmpty();
        }
    }

    [SkippableFact]
    public void Mock_WhenAFontCannotBeGenerated_DoesNotSayToRunFonts()
    {
        Skip.IfNot(OperatingSystem.IsWindows(), "Only Windows refuses this file name.");
        string operations = WriteOperations("""
            { "op": "addScreen", "name": "Hud" },
            { "op": "addInstance", "element": "Hud", "name": "Label", "type": "Text", "values": { "Font": "Bad?Name", "FontSize": 33 } }
            """);

        GumCliProcess result = GumCliProcess.Run(TempDirectory, "mock", operations);

        result.ExitCode.ShouldBe(0, result.Transcript);
        result.StandardError.ShouldContain("hint: 1 font file is missing");
        result.StandardError.ShouldContain("Use another font.");
        result.StandardError.ShouldNotContain("gumcli fonts");
        result.StandardError.ShouldNotContain("GumMock_");
    }

    [Theory]
    // Not a valid file, an operation that fails, and an error the check finds afterwards.
    [InlineData("""{ "op": "addScreen", "title": "Hud" }""", 2)]
    [InlineData("""{ "op": "addScreen", "name": "Hud" }, { "op": "setVariable", "element": "Hud", "name": "Nope", "value": 1 }""", 1)]
    [InlineData("""{ "op": "addScreen", "name": "Hud" }, { "op": "addInstance", "element": "Hud", "name": "Box", "type": "Nope" }""", 1)]
    public void Mock_WhenTheEditFails_ReportsWhatEditReportsAndRemovesTheProject(string operationsJson, int exitCode)
    {
        string operations = WriteOperations(operationsJson);
        string projectPath = Path.Combine(TempDirectory, "Edited", "Edited.gumj");
        CliTestHelper.Run("new", projectPath).ExitCode.ShouldBe(0);
        CliTestHelper edit = CliTestHelper.Run("edit", projectPath, operations);

        CliTestHelper mock = CliTestHelper.Run("mock", operations);

        mock.ExitCode.ShouldBe(exitCode);
        edit.ExitCode.ShouldBe(exitCode);
        mock.StandardError.ShouldBe(edit.StandardError);
        mock.StandardOutput.ShouldBe(edit.StandardOutput);
        Directory.GetFileSystemEntries(_systemTemp, "GumMock*").ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{ "op": "addComponent", "name": "Card" }""", "adds no Screen")]
    [InlineData("""{ "op": "addScreen", "name": "First" }, { "op": "addScreen", "name": "Second" }""", "adds 2 Screens")]
    public void Mock_WhenTheFileDoesNotAddExactlyOneScreen_AsksForTheElementAndRemovesTheProject(string operationsJson, string message)
    {
        CliTestHelper result = CliTestHelper.Run("mock", WriteOperations(operationsJson));

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain(message);
        Directory.GetFileSystemEntries(_systemTemp, "GumMock*").ShouldBeEmpty();
    }

    // The template would overwrite the picture and the conversion to JSON would delete the standard. One project is named
    // after the folder and the other is not. The operations file applies in one case and fails in the other.
    [Theory]
    [InlineData("ExampleSpriteFrame.png", "Hud")]
    [InlineData("ExampleSpriteFrame.png", "")]
    [InlineData("Standards/Text.gutx", "Hud")]
    [InlineData("Standards/Text.gutx", "")]
    [InlineData("Kept.gumj", "Hud")]
    [InlineData("Other.gumx", "Hud")]
    [InlineData(".hidden", "Hud")]
    [InlineData("Empty/", "Hud")]
    public void Mock_WithKeepOnAFolderThatIsNotEmpty_RefusesAndChangesNothing(string content, string screenName)
    {
        string keep = Path.Combine(TempDirectory, "Kept");
        string path = Path.Combine(keep, content);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!content.EndsWith('/'))
        {
            File.WriteAllText(path, "not touched");
            if (content == ".hidden")
            {
                File.SetAttributes(path, FileAttributes.Hidden);
            }
        }
        string[] before = Directory.GetFileSystemEntries(keep, "*", SearchOption.AllDirectories);

        // Its own process, because a run that is not refused opens a window.
        GumCliProcess result = GumCliProcess.Run(TempDirectory,
            "mock", WriteOperations($$"""{ "op": "addScreen", "name": "{{screenName}}" }"""), "--keep", keep);

        result.ExitCode.ShouldBe(2, result.Transcript);
        result.StandardError.ShouldContain(keep);
        result.StandardError.ShouldContain("Give --keep an empty folder or one that does not exist yet.");
        Directory.GetFileSystemEntries(keep, "*", SearchOption.AllDirectories).ShouldBe(before);
        if (File.Exists(path))
        {
            File.ReadAllText(path).ShouldBe("not touched");
        }
    }

    [Fact]
    public void Mock_WithKeepOnAFile_RefusesAndChangesNothing()
    {
        string keep = Path.Combine(TempDirectory, "Kept");
        File.WriteAllText(keep, "not touched");

        CliTestHelper result = CliTestHelper.Run(
            "mock", WriteOperations("""{ "op": "addScreen", "name": "Hud" }"""), "--keep", keep);

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain($"error: {keep} is a file. Give --keep an empty folder or one that does not exist yet.");
        File.ReadAllText(keep).ShouldBe("not touched");
    }

    [Theory]
    [InlineData("--size", "wide")]
    [InlineData("--background", "blue")]
    public void Mock_WithAnInvalidPictureOption_ReturnsExitCode2(string option, string value)
    {
        CliTestHelper result = CliTestHelper.Run(
            "mock", WriteOperations("""{ "op": "addScreen", "name": "Hud" }"""), option, value);

        result.ExitCode.ShouldBe(2);
        result.StandardError.ShouldContain($"Invalid {option} value '{value}'");
    }

    private static void SkipWithoutDisplay() =>
        Skip.If(OperatingSystem.IsLinux() && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")),
            "MonoGame's window needs a display.");

    private string WriteOperations(string operations)
    {
        string path = Path.Combine(TempDirectory, "ops.json");
        File.WriteAllText(path, $$"""{ "version": 1, "operations": [ {{operations}} ] }""");
        return path;
    }
}
