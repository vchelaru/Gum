using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.Managers;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// A stacking container instance's Children rows with Reverses Children checked, in the dark theme, at every zoom
/// level (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter ReversesChildrenRowScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class ReversesChildrenRowScreenshotTests
{
    [Fact]
    public void ReversesChildrenRow() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave list = grid.Project.AddComponent("List");
        InstanceSave stack = grid.Project.AddInstance(list, "StackInstance", "Container");
        grid.Select(stack);
        list.GetDefaultStateOrThrow().SetValue("StackInstance.ChildrenLayout", ChildrenLayout.TopToBottomStack, "ChildrenLayout");
        grid.Select(list);
        grid.Select(stack);
        grid.Settle();
        grid.Row("ReversesChildren").GetVisualDescendants().OfType<CheckBox>().First().IsChecked = true;
        grid.Input.Window.Height = 1700;
        grid.Input.Window.RequestedThemeVariant = ThemeVariant.Dark;
        grid.Settle();

        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "reverses-children-row-dark");
    });
}
