using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gum.Avalonia.Canvas;
using Gum.Services;
using Gum.ToolStates;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The Code tab's per-element rows for a screen and for a component in the real main window, at every zoom level
/// (#8815): Localize Element shows only for the component.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class LocalizeElementRowScreenshotTests
{
    [Fact]
    public void ElementRows_ForAScreenAndAComponent() => PrScreenshot.Run(() =>
    {
        using CodeTabHarness code = new CodeTabHarness(projectFolder => File.WriteAllText(
            Path.Combine(projectFolder, "ProjectCodeSettings.codsj"),
            """{ "SyntaxVersion": "3", "Version": 1, "AppendFolderToNamespace": true }"""));
        ComponentSave card = code.Project.AddComponent("Card");
        ScreenSave menu = code.Project.AddScreen("Menu");
        code.Tree.SaveAll();
        code.Select(card);
        code.SetUpManualGeneration();

        // The real main window hosts the Code tab; the harness window gives it up.
        code.Input.Window.Content = null;
        code.Tree.Input.Window.Content = null;
        Dispatcher.UIThread.RunJobs();
        (code.View.Parent as Panel)?.Children.Remove(code.View);
        Dispatcher.UIThread.RunJobs();
        // A taller bottom-right dock so the element rows fit at every zoom.
        double dockHeight = code.TabManager.BottomRightHeight;
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        window.MinHeight = 0;
        window.Width = 1600;
        window.Height = 1500;
        window.Show();
        foreach (AvaloniaGraphicsDeviceControl canvas in window.GetVisualDescendants().OfType<AvaloniaGraphicsDeviceControl>())
        {
            canvas.IsVisible = false;
        }
        foreach (Grid grid in window.GetVisualDescendants().OfType<Grid>())
        {
            if (grid.RowDefinitions.Count == 3 && grid.RowDefinitions[2].Height.IsAbsolute && grid.RowDefinitions[2].Height.Value == dockHeight)
            {
                grid.RowDefinitions[2].Height = new GridLength(700);
            }
        }
        code.Tab.IsSelected = true;
        Dispatcher.UIThread.RunJobs();

        Save(window, code, "component");

        // The tree left the harness window, so select through the state a tree click sets.
        TestAppBuilder.Services.GetRequiredService<ISelectedState>().SelectedElement = menu;
        Dispatcher.UIThread.RunJobs();
        Save(window, code, "screen");
    });

    private static void Save(Window window, CodeTabHarness code, string element)
    {
        IAppScaleProvider scale = TestAppBuilder.Services.GetRequiredService<IAppScaleProvider>();
        double originalSize = scale.BaseFontSize;
        using IDisposable follower = AppWideWindowInput.FollowBaseFontSize(window, scale);
        window.RequestedThemeVariant = ThemeVariant.Dark;
        try
        {
            foreach (double size in PrScreenshot.ZoomLevels)
            {
                scale.BaseFontSize = size;
                Dispatcher.UIThread.RunJobs();
                // The Code tab's settings scroll; show the element rows at the bottom.
                code.Row("Debug Only").GetVisualAncestors().OfType<ScrollViewer>().FirstOrDefault()?.ScrollToEnd();
                PrScreenshot.SaveWindow(window, $"localize-element-{element}-zoom-{size}");
            }
        }
        finally
        {
            scale.BaseFontSize = originalSize;
        }
    }
}
