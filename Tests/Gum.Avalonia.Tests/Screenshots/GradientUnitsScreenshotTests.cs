using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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
using WpfDataUi.Controls;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The Variables tab's gradient unit rows for a radial-gradient Circle, for a PR's before/after table
/// (<c>Tools/pr-screenshots.ps1 -Filter GradientUnitsScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class GradientUnitsScreenshotTests
{
    [Fact]
    public void GradientUnitRows_ForARadialCircle() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave circle = grid.Project.AddInstance(card, "Ring", "Circle");
        grid.Select(circle);
        grid.Input.Click(grid.Editor<CheckBoxDisplay>("UseGradient").CheckBox);
        grid.Settle();
        grid.PickComboItem("GradientType", "Radial");
        grid.ViewModel.VariableFilterText = "Gradient";
        grid.Settle();
        grid.Input.Window.Height = 520;
        grid.Settle();

        PrScreenshot.SaveWindow(grid.Input.Window, "gradient-units");
    });

    /// <summary>
    /// A linear-gradient Rectangle's gradient rows in the real main window, with the percentage button of the
    /// X1 units strip showing its tooltip, both themes, at every zoom level.
    /// </summary>
    [Fact]
    public void GradientPercentageTooltip_InMainWindow() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        ComponentSave card = grid.Project.AddComponent("Card");
        InstanceSave rectangle = grid.Project.AddInstance(card, "Panel", "Rectangle");
        grid.Select(rectangle);
        grid.Input.Click(grid.Editor<CheckBoxDisplay>("UseGradient").CheckBox);
        grid.Settle();
        grid.PressToggle("GradientX1Units", PositionUnitType.PercentageWidth);
        grid.PressToggle("GradientY1Units", PositionUnitType.PercentageHeight);
        grid.ViewModel.VariableFilterText = "Gradient";
        grid.Settle();

        // The real main window hosts the Variables tab; the harness window gives it up.
        grid.Input.Window.Content = null;
        Dispatcher.UIThread.RunJobs();
        (grid.View.Parent as Panel)?.Children.Remove(grid.View);
        Dispatcher.UIThread.RunJobs();
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        window.MinHeight = 0;
        window.Width = 1000;
        window.Height = 800;
        window.Show();
        foreach (AvaloniaGraphicsDeviceControl canvas in window.GetVisualDescendants().OfType<AvaloniaGraphicsDeviceControl>())
        {
            canvas.IsVisible = false;
        }
        ToolStartup.VariablesTab.IsSelected = true;
        Dispatcher.UIThread.RunJobs();

        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.RequestedThemeVariant = theme;
            Dispatcher.UIThread.RunJobs();
            PrScreenshot.SaveContactSheet(window, $"gradient-units-tooltip-{theme.Key.ToString()!.ToLowerInvariant()}",
                prepare: _ =>
                {
                    ToggleButton percentage = PercentageButton(window, "GradientX1Units");
                    percentage.BringIntoView();
                    Dispatcher.UIThread.RunJobs();
                    // No pointer moves in a screenshot, so place the tip under the button rather than at the pointer.
                    ToolTip.SetPlacement(percentage, PlacementMode.Bottom);
                    ToolTip.SetIsOpen(percentage, true);
                    // Let the tip's fade-in finish so it is captured opaque.
                    System.Diagnostics.Stopwatch elapsed = System.Diagnostics.Stopwatch.StartNew();
                    while (elapsed.ElapsedMilliseconds < 500)
                    {
                        Thread.Sleep(10);
                        ScreenshotWindow.Pump(window);
                    }
                },
                cleanup: () => ToolTip.SetIsOpen(PercentageButton(window, "GradientX1Units"), false));
        }
    });

    private static ToggleButton PercentageButton(Window window, string memberName) =>
        window.GetVisualDescendants().OfType<ToggleButtonOptionDisplay>()
            .First(display => display.InstanceMember?.Name.EndsWith(memberName, StringComparison.Ordinal) == true)
            .Buttons.First(button => button.Tag is ToggleButtonOption option && Equals(option.Value, PositionUnitType.PercentageWidth));
}
