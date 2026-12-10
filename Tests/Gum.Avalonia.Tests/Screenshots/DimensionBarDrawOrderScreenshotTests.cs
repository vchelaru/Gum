using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.Avalonia.Shell;
using Gum.DataTypes;
using Gum.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// A selected Text's Width guide where the green origin line crosses its left end cap, at each UI
/// zoom and at canvas zooms 100% and 200%
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter DimensionBarDrawOrderScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class DimensionBarDrawOrderScreenshotTests
{
    [Fact]
    public void WidthGuideOverOriginLines() => PrScreenshot.Run(() =>
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        using CanvasHarness canvas = new CanvasHarness();
        ComponentSave component = canvas.Project.AddComponent("Label");
        InstanceSave text = canvas.AddInstance(component, "TextInstance", "Text", x: 150, y: 150, width: 100, height: 50);
        canvas.Tree.Click(canvas.Tree.NodeFor(text));
        VariableGridHarness grid = canvas.Tree.Grid;
        grid.Settle();
        grid.TextField("Width").Focus();
        grid.Settle();
        try
        {
            canvas.CenterCameraOn(200, 150);
            canvas.Frame();
            // As PrScreenshot.SaveWindowAtZoomLevels, drawing a canvas frame after each zoom so the
            // guide's text follows the font size.
            IAppScaleProvider scale = TestAppBuilder.Services.GetRequiredService<IAppScaleProvider>();
            double originalSize = scale.BaseFontSize;
            using (AppWideWindowInput.FollowBaseFontSize(canvas.Input.Window, scale))
            {
                try
                {
                    foreach (double size in PrScreenshot.ZoomLevels)
                    {
                        scale.BaseFontSize = size;
                        grid.Settle();
                        canvas.Frame();
                        PrScreenshot.SaveWindow(canvas.Input.Window, $"dimbar-ui-zoom-{size}");
                    }
                }
                finally
                {
                    scale.BaseFontSize = originalSize;
                }
            }

            foreach (int percentZoom in new[] { 100, 200 })
            {
                canvas.Editor.PercentZoom = percentZoom;
                canvas.CenterCameraOn(200, 150);
                canvas.Frame();
                string path = PrScreenshot.SaveWindow(canvas.Input.Window, $"dimbar-canvas-zoom-{percentZoom}");
                // Where the Text's origin is, for cropping the PNG to the overlap.
                global::Avalonia.Point origin = canvas.WindowPointOf(150, 150);
                File.WriteAllText(Path.ChangeExtension(path, ".origin.txt"), $"{(int)origin.X} {(int)origin.Y}");
            }
        }
        finally
        {
            canvas.ResetCamera();
            canvas.Frame();
        }
    });
}
