using Avalonia.Styling;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// A container instance's Children rows with the Clip Mode row after Clips Children, both themes at every zoom level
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
        grid.Settle();

        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            grid.Input.Window.RequestedThemeVariant = theme;
            grid.Settle();
            PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, $"8797-clip-mode-{theme.Key.ToString()!.ToLowerInvariant()}");
        }
    });
}
