using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// A ListBox instance's FrameworkElementTemplate row with its list open, for #8477's PR images
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter FrameworkElementTemplateScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class FrameworkElementTemplateScreenshotTests
{
    [Fact]
    public void ListBoxTemplateRowWithTheListOpen() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        InstanceSave listBox = FormsTemplateInstanceVariablesScenarioTests.AddStandardInstance(grid, "ListBoxInstance", "Controls/ListBox");
        grid.Select(listBox);
        grid.Input.TypeInto(grid.View.FilterTextBox, "Template");
        grid.Input.Window.Height = 420;
        grid.Combo("FrameworkElementTemplate").IsDropDownOpen = true;
        grid.Settle();

        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "8477-framework-element-template-open");
    });
}
