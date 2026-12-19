using Gum.ProjectServices.MonoGame;
using Gum.ProjectServices.Screenshot;
using Gum.Tests.Shared.CrossRuntime;
using Shouldly;
using SkiaSharp;

namespace Gum.ProjectServices.MonoGame.Tests;

/// <summary>
/// <see cref="MonoGameScreenshotService"/> renders an animation of a project older than version 11, whose animation files are found by
/// naming convention rather than listed by the element (#9379), as well as one at the current version.
/// </summary>
public class MonoGameScreenshotAnimationTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(
        Path.GetTempPath(), "GumMonoGameScreenshotAnimation_" + Guid.NewGuid().ToString("N"));

    public MonoGameScreenshotAnimationTests() => Directory.CreateDirectory(_tempDirectory);

    [Theory]
    [InlineData(ScreenshotAnimationScene.ProjectKind.PreVersion11Xml)]
    [InlineData(ScreenshotAnimationScene.ProjectKind.PreVersion11Json)]
    [InlineData(ScreenshotAnimationScene.ProjectKind.Current)]
    public void TakeScreenshot_WithAnimation_RendersTheAnimationFrames(ScreenshotAnimationScene.ProjectKind kind)
    {
        string projectPath = ScreenshotAnimationScene.CreateProject(_tempDirectory, kind);
        string outputFolder = Path.Combine(_tempDirectory, "frames");

        ScreenshotResult result = new MonoGameScreenshotService().TakeScreenshot(
            ScreenshotAnimationScene.CreateRequest(projectPath, outputFolder));

        result.Success.ShouldBeTrue(result.ErrorMessage);
        ReadProbe(ScreenshotAnimationScene.FramePath(outputFolder, 0)).ShouldBe((byte)0);
        ReadProbe(ScreenshotAnimationScene.FramePath(outputFolder, 2)).ShouldBe((byte)255);
    }

    /// <summary>The red channel at the scene's probe point.</summary>
    private static byte ReadProbe(string path)
    {
        using SKBitmap bitmap = SKBitmap.Decode(path);
        return bitmap.GetPixel(ScreenshotAnimationScene.ProbeX, ScreenshotAnimationScene.ProbeY).Red;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
