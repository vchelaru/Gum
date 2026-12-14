using Avalonia.Styling;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// A Text instance in a categorized state where Font is not set: Font Source shows no set marker
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter FontSourceSetMarkerScreenshotTests</c>, #9209).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class FontSourceSetMarkerScreenshotTests
{
    [Fact]
    public void Dark() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave enabled = grid.Project.AddState(button, category, "Enabled");
        grid.Select(label);
        grid.Select(enabled);

        grid.Input.Window.RequestedThemeVariant = ThemeVariant.Dark;
        grid.Input.TypeInto(grid.View.FilterTextBox, "Font");
        grid.Input.Window.Height = 260;
        grid.Settle();

        PrScreenshot.SaveWindow(grid.Input.Window, "9209-font-source-dark");
    });
}
