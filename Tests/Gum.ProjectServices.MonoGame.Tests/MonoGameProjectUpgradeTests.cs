using Gum.ProjectServices.Screenshot;
using Gum.Tests.Shared.CrossRuntime;
using Shouldly;
using SkiaSharp;

namespace Gum.ProjectServices.MonoGame.Tests;

/// <summary>
/// Upgrading a project from any older version keeps how it draws, compared pixel by pixel (#9460). The scene is in
/// <see cref="ProjectUpgradeScene"/>.
/// </summary>
public class MonoGameProjectUpgradeTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(Path.GetTempPath(), "MonoGameProjectUpgradeTests_" + Guid.NewGuid().ToString("N"));

    public MonoGameProjectUpgradeTests() => Directory.CreateDirectory(_tempDirectory);

    [Theory]
    [MemberData(nameof(ProjectUpgradeScene.OlderVersions), MemberType = typeof(ProjectUpgradeScene))]
    public void Upgrade_AProjectOfAnOlderVersion_DrawsTheSamePixels(int version)
    {
        string projectPath = ProjectUpgradeScene.CreateProject(_tempDirectory, version, hasLegacyShapes: false);
        SKColor[] before = Draw(projectPath, $"{version}-before");
        before.Distinct().Count().ShouldBeGreaterThan(3, "the scene should draw its shapes");

        ProjectUpgradeScene.Upgrade(projectPath);

        CountDifferent(before, Draw(projectPath, $"{version}-after")).ShouldBe(0);
    }

    // A game that already runs a hand-raised project shows the 2 pixel outline, and loading must not take it back.
    [Fact]
    public void RaiseVersionByHand_AVersion2Project_DrawsTheNewOutline()
    {
        string projectPath = ProjectUpgradeScene.CreateProject(_tempDirectory, version: 2, hasLegacyShapes: false);
        SKColor[] before = Draw(projectPath, "not-raised");

        ProjectUpgradeScene.RaiseVersionByHand(projectPath);

        CountDifferent(before, Draw(projectPath, "raised-by-hand")).ShouldBeGreaterThan(100);
    }

    private SKColor[] Draw(string projectPath, string name)
    {
        string outputPath = Path.Combine(_tempDirectory, name + ".png");
        ScreenshotResult result = new MonoGameScreenshotService().TakeScreenshot(new ScreenshotRequest
        {
            ProjectPath = projectPath,
            ElementName = ProjectUpgradeScene.ScreenName,
            OutputPath = outputPath,
            Width = ProjectUpgradeScene.Width,
            Height = ProjectUpgradeScene.Height,
        });
        result.Success.ShouldBeTrue(result.ErrorMessage);
        if (Environment.GetEnvironmentVariable("GUM_SCREENSHOT_DIR") is { Length: > 0 } keep)
        {
            File.Copy(outputPath, Path.Combine(keep, "MonoGameProjectUpgradeTests-" + name + ".png"), overwrite: true);
        }
        using SKBitmap image = SKBitmap.Decode(outputPath);
        return image.Pixels;
    }

    private static int CountDifferent(SKColor[] before, SKColor[] after) => before.Zip(after).Count(pair => pair.First != pair.Second);

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
