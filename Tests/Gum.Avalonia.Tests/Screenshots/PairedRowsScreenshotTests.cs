using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaDataUi.Controls;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.Managers;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The Variables tab's position and size rows, at every zoom level, for a PR's before/after images
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter PairedRowsScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class PairedRowsScreenshotTests
{
    [Fact]
    public void PositionAndSizeRows_SomeEditedAndOneSetByAReference() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave leader = grid.Project.AddInstance(button, "Leader", "Container");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Container");
        grid.Select(leader);
        grid.TypeAndEnter("Y", "30");
        grid.Select(label);
        grid.TypeAndEnter("X", "24");
        grid.TypeAndEnter("Width", "120");
        grid.TypeLinesAndApply("VariableReferences", "Y = Leader.Y");
        grid.Input.Window.Height = 560;
        grid.Settle();

        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "position-and-size-rows");
    });

    [Fact]
    public void TextureRectangleRows() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave icon = grid.Project.AddInstance(button, "Icon", "Sprite");
        grid.Select(icon);
        grid.PickComboItem("TextureAddress", "Custom");
        grid.TypeAndEnter("TextureLeft", "16");
        grid.TypeAndEnter("TextureHeight", "32");
        grid.Input.TypeInto(grid.View.FilterTextBox, "Texture");
        grid.Input.Window.Height = 700;
        grid.Settle();

        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "texture-rectangle-rows");
    });

    [Theory]
    [InlineData(300)]
    [InlineData(220)]
    [InlineData(160)]
    public void TextureRectangleRows_WithThePanelDraggedNarrow(int width) => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave icon = grid.Project.AddInstance(button, "Icon", "Sprite");
        grid.Select(icon);
        grid.PickComboItem("TextureAddress", "Custom");
        grid.TypeAndEnter("TextureLeft", "16");
        grid.TypeAndEnter("TextureHeight", "32");
        grid.Input.TypeInto(grid.View.FilterTextBox, "Texture");
        grid.Input.Window.Width = width;
        grid.Input.Window.Height = 520;
        grid.Settle();

        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, $"texture-rectangle-rows-width-{width}");
    });

    [Fact]
    public void GradientRows_OnACircle() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave ring = grid.Project.AddInstance(button, "Ring", "Circle");
        grid.Select(ring);
        grid.Input.Click(grid.Editor<CheckBoxDisplay>("UseGradient").CheckBox);
        grid.Settle();
        grid.TypeAndEnter("GradientX2", "80");
        grid.Input.TypeInto(grid.View.FilterTextBox, "Gradient");
        grid.Input.Window.Height = 700;
        grid.Settle();

        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "gradient-rows");
    });

    /// <summary>
    /// Dropshadow offsets, texture scales and auto grid cells in the real main window, filtered to
    /// the rows around each pair.
    /// </summary>
    [Theory]
    [InlineData("Dropshadow", 0)]
    [InlineData("Dropshadow", 560)]
    [InlineData("Scale", 560)]
    [InlineData("Cells", 560)]
    public void AxisPairRows_InTheMainWindow(string area, int panelWidth) => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        switch (area)
        {
            case "Dropshadow":
                grid.Select(grid.Project.AddInstance(button, "Panel", "Rectangle"));
                grid.Input.Click(grid.Editor<CheckBoxDisplay>("HasDropshadow").CheckBox);
                grid.Settle();
                grid.TypeAndEnter("DropshadowOffsetX", "5");
                break;
            case "Scale":
                grid.Select(grid.Project.AddInstance(button, "Icon", "Sprite"));
                grid.PickComboItem("TextureAddress", "DimensionsBased");
                grid.TypeAndEnter("TextureWidthScale", "2");
                break;
            default:
                grid.Select(grid.Project.AddInstance(button, "Grid", "Container"));
                grid.PressToggle("ChildrenLayout", ChildrenLayout.AutoGridHorizontal);
                grid.TypeAndEnter("AutoGridVerticalCells", "3");
                break;
        }
        grid.Input.TypeInto(grid.View.FilterTextBox, area);
        grid.Settle();

        // The real main window hosts the Variables tab; the harness window gives it up.
        grid.Input.Window.Content = null;
        Dispatcher.UIThread.RunJobs();
        (grid.View.Parent as Panel)?.Children.Remove(grid.View);
        Dispatcher.UIThread.RunJobs();
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        window.MinHeight = 0;
        window.Width = 1200;
        window.Height = 600;
        window.Show();
        foreach (AvaloniaGraphicsDeviceControl canvas in window.GetVisualDescendants().OfType<AvaloniaGraphicsDeviceControl>())
        {
            canvas.IsVisible = false;
        }
        // The harness emptied the tab's content host when it took the view; switching tabs away and
        // back makes the host present it again.
        TabControl tabs = window.GetVisualDescendants().OfType<TabControl>()
            .First(control => control.Items.Contains(ToolStartup.VariablesTab));
        tabs.SelectedItem = tabs.Items.First(item => item != ToolStartup.VariablesTab);
        Dispatcher.UIThread.RunJobs();
        tabs.SelectedItem = ToolStartup.VariablesTab;
        window.RequestedThemeVariant = ThemeVariant.Dark;
        // The States/Variables column dragged wider (0 keeps the tool's default width).
        ColumnDefinition centerColumn = window.GetVisualDescendants().OfType<MainPanelView>().Single().ColumnDefinitions[2];
        GridLength originalWidth = centerColumn.Width;
        if (panelWidth > 0)
        {
            centerColumn.Width = new GridLength(panelWidth, GridUnitType.Pixel);
        }
        Dispatcher.UIThread.RunJobs();

        try
        {
            string widthName = panelWidth > 0 ? $"panel-{panelWidth}" : "panel-default";
            PrScreenshot.SaveWindowAtZoomLevels(window, $"axis-pair-rows-{area.ToLowerInvariant()}-{widthName}");
        }
        finally
        {
            centerColumn.Width = originalWidth;
        }
    });

    [Fact]
    public void PositionAndSizeRows_NothingEdited() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave button = grid.Project.AddComponent("Button");
        InstanceSave label = grid.Project.AddInstance(button, "Label", "Container");
        grid.Select(label);
        grid.Input.Window.Height = 560;
        grid.Settle();

        PrScreenshot.SaveWindowAtZoomLevels(grid.Input.Window, "position-and-size-rows-default");
    });
}
