using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The canvas's zoomed text with the project's font oversampling off and on (#9456), and frame by frame through one
/// zoom (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter ZoomedTextScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class ZoomedTextScreenshotTests
{
    [Theory]
    [InlineData(FontGeneratorType.KernSmith)]
    [InlineData(FontGeneratorType.BmFont)]
    public void OffAndOn(FontGeneratorType generator)
    {
        SkipUnlessCapturing();
        ZoomedTextScenarioTests.OnCanvas(generator, canvas =>
        {
            ZoomedTextScenarioTests.AddTexts(canvas);
            canvas.Project.SelectedState.SelectedInstance = null;
            canvas.Editor.PercentZoom = 300;
            canvas.Camera.X = 0;
            canvas.Camera.Y = 0;
            foreach (bool on in new[] { false, true })
            {
                ZoomedTextScenarioTests.TurnOversampling(canvas, on);
                ZoomedTextScenarioTests.WaitForZoomFonts(canvas);
                PrScreenshot.SaveWindow(canvas.Input.Window, $"zoomed-text-{generator}-300-{(on ? "on" : "off")}");
            }
        });
    }

    // Only 200% has a font of its own when the zoom starts.
    [Fact]
    public void OneZoom()
    {
        SkipUnlessCapturing();
        ZoomedTextScenarioTests.OnCanvas(FontGeneratorType.KernSmith, canvas =>
        {
            ZoomedTextScenarioTests.AddTexts(canvas);
            ZoomedTextScenarioTests.TurnOversampling(canvas, on: true);
            canvas.Editor.PercentZoom = 200;
            Save("1-200-settled", settled: true);
            canvas.Editor.PercentZoom = 250;
            Save("2-250-zooming", settled: false);
            canvas.Editor.PercentZoom = 300;
            Save("3-300-zooming", settled: false);
            canvas.Editor.PercentZoom = 400;
            Save("4-400-zooming", settled: false);
            Save("5-400-settled", settled: true);
            canvas.Editor.PercentZoom = 200;
            Save("6-200-first-frame-back", settled: false);

            void Save(string name, bool settled)
            {
                canvas.Camera.X = 0;
                canvas.Camera.Y = 0;
                canvas.Frame();
                if (settled)
                {
                    ZoomedTextScenarioTests.WaitForZoomFonts(canvas);
                }
                PrScreenshot.SaveWindow(canvas.Input.Window, "zoom-frames-" + name);
            }
        });
    }

    private static void SkipUnlessCapturing() =>
        Assert.SkipWhen(PrScreenshot.OutputDirectory == null, $"screenshot test; set {PrScreenshot.DirectoryVariable} to an output folder to run it");
}
