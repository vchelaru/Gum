using Avalonia;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Plugins.States;
using Gum.Avalonia.Services;
using Gum.Services;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Plugins.InternalPlugins.StatePlugin.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// A screen's States tab with the Default state and two categories, in the real main window
/// (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt;</c>): once with no colored category, once with one colored.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class StateTreeDotAlignmentScreenshotTests
{
    [Fact]
    public void StatesTabWithAndWithoutColoredCategory() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ScreenSave screen = tree.Project.AddScreen("GameScreen");
        StateSaveCategory players = tree.Project.AddCategory(screen, "NumberOfPlayers");
        tree.Project.AddState(screen, players, "OnePlayer");
        tree.Project.AddState(screen, players, "TwoPlayers");
        StateSaveCategory mode = tree.Project.AddCategory(screen, "Mode");
        tree.Project.AddState(screen, mode, "Easy");
        tree.SaveAll();

        tree.Input.Window.Content = null;
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        window.MinHeight = 0;
        window.Width = 1200;
        window.Height = 1000;
        window.Show();
        foreach (AvaloniaGraphicsDeviceControl canvas in window.GetVisualDescendants().OfType<AvaloniaGraphicsDeviceControl>())
        {
            canvas.IsVisible = false;
        }
        Dispatcher.UIThread.RunJobs();
        IAppScaleProvider scale = TestAppBuilder.Services.GetRequiredService<IAppScaleProvider>();
        using IDisposable fontSizeFollower = AppWideWindowInput.FollowBaseFontSize(window, scale);

        void Reselect()
        {
            tree.SelectedState.SelectedElement = null;
            ScreenshotWindow.Pump(window);
            tree.SelectedState.SelectedElement = screen;
            ScreenshotWindow.Pump(window);
            StateTreeViewModel statesVm = (StateTreeViewModel)window.GetVisualDescendants().OfType<AvaloniaStateTreeView>().Single().DataContext!;
            statesVm.Categories.Single(c => c.Title == "NumberOfPlayers").IsExpanded = true;
            ScreenshotWindow.Pump(window);
        }

        foreach ((string label, string? color) in new[] { ("none-colored", (string?)null), ("one-colored", "Teal") })
        {
            mode.ColorName = color;
            Reselect();
            foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                window.RequestedThemeVariant = theme;
                ScreenshotWindow.Pump(window);
                string name = $"states-{label}-{theme.Key.ToString()!.ToLowerInvariant()}";
                double originalSize = scale.BaseFontSize;
                try
                {
                    foreach (double size in PrScreenshot.ZoomLevels)
                    {
                        scale.BaseFontSize = size;
                        string path = PrScreenshot.SaveWindow(window, $"{name}-zoom-{size}");
                        // The States panel's bounds, so the before/after sheet can crop to it.
                        AvaloniaStateTreeView view = window.GetVisualDescendants().OfType<AvaloniaStateTreeView>().Single();
                        Point topLeft = view.TranslatePoint(new Point(0, 0), window)!.Value;
                        File.WriteAllText(Path.ChangeExtension(path, ".bounds"),
                            FormattableString.Invariant($"{topLeft.X},{topLeft.Y},{view.Bounds.Width},{view.Bounds.Height}"));
                    }
                }
                finally
                {
                    scale.BaseFontSize = originalSize;
                }
            }
        }
    });
}
