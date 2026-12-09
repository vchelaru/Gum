using Avalonia;
using Avalonia.Input;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The canvas guides a hovered or focused Variables tab row shows (#9050)
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter VariableHighlightScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class VariableHighlightScreenshotTests
{
    [Fact]
    public void SizeRowGuides() => PrScreenshot.Run(() =>
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        using CanvasHarness canvas = new CanvasHarness();
        ComponentSave button = canvas.Project.AddComponent("Button");
        canvas.AddInstance(button, "Box", "Rectangle", x: 80, y: 80, width: 180, height: 90);
        canvas.AddInstance(button, "Other", "Rectangle", x: 340, y: 120, width: 120, height: 60);
        canvas.Tree.Click(canvas.Tree.NodeFor(button.GetInstance("Box")!));
        VariableGridHarness grid = canvas.Tree.Grid;
        grid.Settle();

        SaveAtZoomLevels(canvas, grid, "highlight-width-hovered", hoveredRow: "Width");

        grid.TextField("Width").Focus();
        SaveAtZoomLevels(canvas, grid, "highlight-width-focused-height-hovered", hoveredRow: "Height");

        grid.Input.Hover(new Point(1, 1599));
        grid.TextField("X").Focus();
        canvas.Tree.Click(canvas.Tree.NodeFor(button.GetInstance("Other")!), RawInputModifiers.Control);
        grid.Settle();
        SaveAtZoomLevels(canvas, grid, "highlight-multiselect-width-hovered", hoveredRow: "Width");
        grid.Input.Hover(new Point(1, 1599));
    });

    // As PrScreenshot.SaveWindowAtZoomLevels, re-hovering the row after each zoom: the grid's rows move
    // under the still pointer when the font size changes, which ends the hover.
    private static void SaveAtZoomLevels(CanvasHarness canvas, VariableGridHarness grid, string name, string hoveredRow)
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
                grid.Input.Hover(grid.Input.CenterOf(grid.TextField(hoveredRow)));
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
