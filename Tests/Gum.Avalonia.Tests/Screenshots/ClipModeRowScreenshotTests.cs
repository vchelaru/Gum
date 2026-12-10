using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using RenderingLibrary;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// A container instance's Children rows: no Clip Mode row while Clips Children is off, then the Scissor/Bounds strip
/// after ticking it, with Bounds pressed, at every zoom level
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter ClipModeRowScreenshotTests</c>, #8797).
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
        grid.Input.Window.RequestedThemeVariant = ThemeVariant.Dark;
        grid.Settle();
        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "clip-mode-clipping-off-dark");

        grid.Row("ClipsChildren").GetVisualDescendants().OfType<CheckBox>().First().IsChecked = true;
        grid.Settle();
        grid.PressToggle("ClipMode", ClipMode.Bounds);
        grid.Settle();
        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "clip-mode-clipping-on-dark");
    });
}
