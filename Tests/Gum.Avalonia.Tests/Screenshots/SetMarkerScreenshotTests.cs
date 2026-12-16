using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaDataUi;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Tests.VariableGrid;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// A row's set-value marker in a category state, in the real main window: its "Set in Enabled state" tooltip, and the row
/// menu opened from it (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter SetMarkerScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class SetMarkerScreenshotTests
{
    // One test: the main window is shared, so a second test in the class could not host the Variables tab again.
    [Fact]
    public void ToolTipAndMenu() => PrScreenshot.Run(() =>
    {
        using VariableGridHarness grid = new VariableGridHarness();
        (ComponentSave button, InstanceSave background, StateSave enabled) = SetInStateMarkerScenarioTests.BuildButton(grid);
        grid.Select(button);
        grid.Select(background);
        grid.Select(enabled);
        grid.ViewModel.VariableFilterText = "X";
        grid.Settle();

        // The real main window hosts the Variables tab; the harness window gives it up.
        grid.Input.Window.Content = null;
        Dispatcher.UIThread.RunJobs();
        (grid.View.Parent as Panel)?.Children.Remove(grid.View);
        Dispatcher.UIThread.RunJobs();
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        window.MinHeight = 0;
        window.Width = 1000;
        window.Height = 700;
        window.Show();
        foreach (AvaloniaGraphicsDeviceControl canvas in window.GetVisualDescendants().OfType<AvaloniaGraphicsDeviceControl>())
        {
            canvas.IsVisible = false;
        }
        ToolStartup.VariablesTab.IsSelected = true;
        Dispatcher.UIThread.RunJobs();

        foreach ((string name, bool menu) in new[] { ("set-marker-tooltip", false), ("set-marker-menu", true) })
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.RequestedThemeVariant = theme;
            Dispatcher.UIThread.RunJobs();
            PrScreenshot.SaveContactSheet(window, $"{name}-{theme.Key.ToString()!.ToLowerInvariant()}",
                prepare: _ =>
                {
                    Border marker = MarkerCell(window);
                    marker.BringIntoView();
                    Dispatcher.UIThread.RunJobs();
                    if (menu)
                    {
                        // The context request a right-click on the marker raises; with no pointer, the menu opens under the row's left end.
                        Border row = (Border)marker.GetVisualAncestors().OfType<Grid>().First().Parent!;
                        row.ContextMenu!.Placement = PlacementMode.BottomEdgeAlignedLeft;
                        marker.RaiseEvent(new ContextRequestedEventArgs());
                    }
                    else
                    {
                        // No pointer moves in a screenshot, so place the tip under the marker rather than at the pointer.
                        global::Avalonia.Controls.ToolTip.SetPlacement(marker, PlacementMode.Bottom);
                        global::Avalonia.Controls.ToolTip.SetIsOpen(marker, true);
                    }
                    // Let the popup's fade-in finish so it is captured opaque.
                    System.Diagnostics.Stopwatch elapsed = System.Diagnostics.Stopwatch.StartNew();
                    while (elapsed.ElapsedMilliseconds < 500)
                    {
                        Thread.Sleep(10);
                        ScreenshotWindow.Pump(window);
                    }
                },
                cleanup: () =>
                {
                    Border marker = MarkerCell(window);
                    if (menu)
                    {
                        ((Border)marker.GetVisualAncestors().OfType<Grid>().First().Parent!).ContextMenu!.Close();
                    }
                    else
                    {
                        global::Avalonia.Controls.ToolTip.SetIsOpen(marker, false);
                    }
                });
        }
    });

    private static Border MarkerCell(Window window)
    {
        SingleDataUiContainer row = window.GetVisualDescendants().OfType<SingleDataUiContainer>()
            .First(container => container.Member?.Name == "Background.X");
        return (Border)row.GetVisualAncestors().OfType<Grid>().First().Children[0];
    }
}
