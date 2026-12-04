using Avalonia.Styling;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using RenderingLibrary;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// A container instance's Children rows with the Clip Mode toggle strip after Clips Children: Scissor in the dark
/// theme, Bounds pressed in the light theme, at every zoom level (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter ClipModeRowScreenshotTests</c>, #8797).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class ClipModeRowScreenshotTests
{
    [Fact]
    public void ClipModeRow() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave list = grid.Project.AddComponent("List");
        InstanceSave clipContainer = grid.Project.AddInstance(list, "ClipContainerInstance", "Container");
        grid.Select(clipContainer);
        grid.Input.TypeInto(grid.View.FilterTextBox, "Clip");
        grid.Input.Window.Height = 330;
        grid.Settle();

        grid.Input.Window.RequestedThemeVariant = ThemeVariant.Dark;
        grid.Settle();
        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "8797-clip-mode-scissor-dark");

        grid.PressToggle("ClipMode", ClipMode.Bounds);
        grid.Input.Window.RequestedThemeVariant = ThemeVariant.Light;
        grid.Settle();
        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "8797-clip-mode-bounds-light");
    });
}
