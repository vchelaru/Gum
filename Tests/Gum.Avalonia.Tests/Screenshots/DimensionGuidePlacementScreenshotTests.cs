using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.Services;
using Microsoft.Extensions.DependencyInjection;
using RenderingLibrary;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// Where the Width and Height guides go when the selected object is partly or fully off screen (#9306)
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter DimensionGuidePlacementScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class DimensionGuidePlacementScreenshotTests
{
    private const float BoxX = 300;
    private const float BoxY = 300;
    private const float BoxWidth = 200;
    private const float BoxHeight = 80;

    [Fact]
    public void WidthGuide() => Render("Width", "dimguide-width");

    [Fact]
    public void HeightGuide() => Render("Height", "dimguide-height");

    [Fact]
    public void RotatedGuides()
    {
        Render("Width", "dimguide-rotated-width", rotation: 30, onlyScenario: "on-screen");
        Render("Height", "dimguide-rotated-height", rotation: 30, onlyScenario: "on-screen");
    }

    private static void Render(string row, string prefix, float? rotation = null, string? onlyScenario = null) => PrScreenshot.Run(() =>
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        using CanvasHarness canvas = new CanvasHarness();
        ComponentSave button = canvas.Project.AddComponent("Button");
        InstanceSave box = canvas.AddInstance(button, "Background", "Rectangle", x: BoxX, y: BoxY, width: BoxWidth, height: BoxHeight);
        if (rotation != null)
        {
            button.DefaultState!.SetValue("Background.Rotation", rotation.Value, "float");
            canvas.Wireframe.RefreshAll(forceLayout: true);
            canvas.Frame();
        }
        canvas.Tree.Click(canvas.Tree.NodeFor(box));
        VariableGridHarness grid = canvas.Tree.Grid;
        grid.Settle();
        grid.TextField(row).Focus();
        grid.Settle();
        try
        {
            Camera camera = canvas.Camera;
            float viewWidth = camera.ClientWidth / camera.Zoom;
            float viewHeight = camera.ClientHeight / camera.Zoom;
            float centeredLeft = BoxX + BoxWidth / 2 - viewWidth / 2;
            float centeredTop = BoxY + BoxHeight / 2 - viewHeight / 2;

            // Each scenario places the camera's top-left corner relative to the box.
            (string Name, float Left, float Top)[] scenarios =
            [
                ("on-screen", centeredLeft, centeredTop),
                ("off-left", BoxX + BoxWidth * 0.6f, centeredTop),
                ("off-right", BoxX + BoxWidth * 0.4f - viewWidth, centeredTop),
                ("near-bottom", centeredLeft, BoxY + BoxHeight * 0.5f - viewHeight),
                ("below-bottom", centeredLeft, BoxY - 60 - viewHeight),
                ("near-top", centeredLeft, BoxY - 20),
                ("past-top", centeredLeft, BoxY + BoxHeight * 0.6f),
                ("above-top", centeredLeft, BoxY + BoxHeight + 60),
                ("fully-left", BoxX + BoxWidth + 60, centeredTop),
                ("fully-right", BoxX - 60 - viewWidth, centeredTop),
            ];

            foreach ((string name, float left, float top) in scenarios.Where(scenario => onlyScenario == null || scenario.Name == onlyScenario))
            {
                camera.X = left;
                camera.Y = top;
                TestAppBuilder.Services.GetRequiredService<Gum.Plugins.PluginManager>().CameraChanged();
                canvas.Frame();
                SaveAtZoomLevels(canvas, grid, $"{prefix}-{name}");
            }
        }
        finally
        {
            canvas.ResetCamera();
            canvas.Frame();
        }
    });

    // As PrScreenshot.SaveWindowAtZoomLevels, drawing a canvas frame after each zoom so the guide's
    // text follows the font size.
    private static void SaveAtZoomLevels(CanvasHarness canvas, VariableGridHarness grid, string name)
    {
        IAppScaleProvider scale = TestAppBuilder.Services.GetRequiredService<IAppScaleProvider>();
        double originalSize = scale.BaseFontSize;
        using IDisposable fontSizeFollower = AppWideWindowInput.FollowBaseFontSize(canvas.Input.Window, scale);
        try
        {
            foreach (double size in PrScreenshot.ZoomLevels)
            {
                scale.BaseFontSize = size;
                grid.Settle();
                canvas.Frame();
                PrScreenshot.SaveWindow(canvas.Input.Window, $"{name}-zoom-{size}");
            }
        }
        finally
        {
            scale.BaseFontSize = originalSize;
        }
    }
}
