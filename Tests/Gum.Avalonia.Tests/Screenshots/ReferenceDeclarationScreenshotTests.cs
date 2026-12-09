using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// A Button's Background color set by a reference in Default, seen from the Enabled state and from a component deriving
/// from Button, at every zoom level, for a PR's before/after images
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter ReferenceDeclarationScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class ReferenceDeclarationScreenshotTests
{
    [Fact]
    public void InheritedReference_SaysWhereItIsSet() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave styles = grid.Project.AddComponent("Styles");
        grid.Project.AddInstance(styles, "Primary", "Text");
        ComponentSave button = grid.Project.AddComponent("Button");
        ComponentSave primaryButton = grid.Project.AddComponent("PrimaryButton", "Button");
        InstanceSave background = grid.Project.AddInstance(button, "Background", "Text");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave enabled = grid.Project.AddState(button, category, "Enabled");
        grid.Select(button);
        grid.Select(background);
        grid.TypeLinesAndApply("VariableReferences", "Color = Components/Styles.Primary.Color");
        grid.Select(enabled);
        grid.Input.TypeInto(grid.View.FilterTextBox, "Color");
        grid.Settle();

        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "9070-enabled-state");

        grid.Select(primaryButton);
        grid.Select(primaryButton.GetInstance("Background")!);
        grid.Input.TypeInto(grid.View.FilterTextBox, "Color");
        grid.Settle();
        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "9070-derived-component");
    });

    [Fact]
    public void ReferenceInTheInstanceType_SaysWhereItIsSet() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        grid.Project.AddInstance(button, "Leader", "Container");
        grid.Select(button);
        grid.TypeLinesAndApply("VariableReferences", "Y = Leader.Y");
        ScreenSave screen = grid.Project.AddScreen("MainScreen");
        InstanceSave buttonInstance = grid.Project.AddInstance(screen, "ButtonInstance", "Button");
        grid.Select(screen);
        grid.Select(buttonInstance);
        grid.Input.TypeInto(grid.View.FilterTextBox, "Y");
        grid.Settle();

        PrScreenshot.SaveWindow(grid.Input.Window, "9073-instance-type");
    });
}
