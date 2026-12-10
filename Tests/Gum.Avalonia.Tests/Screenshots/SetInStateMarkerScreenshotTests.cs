using Avalonia.Styling;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// An instance's General rows (Name, Base Type, Locked, Is Slot) with a category state selected: no set-in-state
/// marker, while X, set in that state, keeps it (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter SetInStateMarkerScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class SetInStateMarkerScreenshotTests
{
    [Fact]
    public void GeneralRowsInCategoryState() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave background, StateSave enabled) = SetInStateMarkerScenarioTests.BuildButton(grid);
        grid.Select(button);
        grid.Select(background);
        grid.Select(enabled);
        grid.Input.Window.Height = 420;
        grid.Input.Window.RequestedThemeVariant = ThemeVariant.Dark;
        grid.Settle();

        PrScreenshot.SaveWindow(grid.Input.Window, "state-marker-category-state-dark");
    });
}
