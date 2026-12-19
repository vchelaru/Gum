using Gum.ProjectServices.Screenshot;
using Gum.Tests.Shared.CrossRuntime;
using Raylib_cs;
using Shouldly;

namespace Gum.ProjectServices.Raylib.Tests;

/// <summary>
/// <see cref="RaylibScreenshotService"/> renders an animation of a project older than version 11, whose animation files are found by
/// naming convention rather than listed by the element (#9379), as well as one at the current version.
/// </summary>
public class RaylibScreenshotAnimationTests : IDisposable
{
    private readonly string _tempDirectory = Path.Combine(
        Path.GetTempPath(), "GumRaylibScreenshotAnimation_" + Guid.NewGuid().ToString("N"));

    public RaylibScreenshotAnimationTests() => Directory.CreateDirectory(_tempDirectory);

    [Theory]
    [InlineData(ScreenshotAnimationScene.ProjectKind.PreVersion11Xml)]
    [InlineData(ScreenshotAnimationScene.ProjectKind.PreVersion11Json)]
    [InlineData(ScreenshotAnimationScene.ProjectKind.Current)]
    public void TakeScreenshot_WithAnimation_RendersTheAnimationFrames(ScreenshotAnimationScene.ProjectKind kind)
    {
        string projectPath = ScreenshotAnimationScene.CreateProject(_tempDirectory, kind);
        string outputFolder = Path.Combine(_tempDirectory, "frames");

        ScreenshotResult result = new RaylibScreenshotService().TakeScreenshot(
            ScreenshotAnimationScene.CreateRequest(projectPath, outputFolder));

        result.Success.ShouldBeTrue(result.ErrorMessage);
        ReadProbe(ScreenshotAnimationScene.FramePath(outputFolder, 0)).ShouldBe((byte)0);
        ReadProbe(ScreenshotAnimationScene.FramePath(outputFolder, 2)).ShouldBe((byte)255);
    }

    /// <summary>The red channel at the scene's probe point.</summary>
    private static byte ReadProbe(string path)
    {
        Image image = Raylib_cs.Raylib.LoadImage(path);
        try
        {
            return Raylib_cs.Raylib.GetImageColor(image, ScreenshotAnimationScene.ProbeX, ScreenshotAnimationScene.ProbeY).R;
        }
        finally
        {
            Raylib_cs.Raylib.UnloadImage(image);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }
}
