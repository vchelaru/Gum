using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// A row whose "Set by" lines link to a reference source in another element and to a category, with the
/// pointer over the category link, at every zoom level, for a PR's before/after images
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter DetailLinkScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class DetailLinkScreenshotTests
{
    [Fact]
    public void SetByLinks_CategoryHovered() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave styles = grid.Project.AddComponent("Styles");
        grid.Project.AddInstance(styles, "Accent", "Container");
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave follower = grid.Project.AddInstance(button, "Follower", "Container");
        StateSaveCategory category = grid.Project.AddCategory(button, "ButtonCategory");
        StateSave highlighted = grid.Project.AddState(button, category, "Highlighted");
        highlighted.SetValue("Follower.Width", 40f, "float");
        grid.Select(button);
        grid.Select(follower);
        grid.TypeLinesAndApply("VariableReferences", "Y = Components/Styles.Accent.Y");
        grid.Input.TypeInto(grid.View.FilterTextBox, "Width");
        grid.Settle();
        grid.HoverDetailLink("Width", "ButtonCategory");

        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "set-by-category-link-hovered");

        grid.Input.TypeInto(grid.View.FilterTextBox, "Y");
        grid.Settle();
        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "set-by-reference-link");
    });
}
