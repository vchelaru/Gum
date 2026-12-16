using Avalonia;
using Avalonia.Controls;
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
using Gum.Managers;
using Gum.Plugins.InternalPlugins.StatePlugin.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The Project tree (a component with nested instances) and the States tab (a category expanded) in
/// the real main window at every zoom level (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt;</c>), to show the
/// indent and expander column following the base font size.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class TreeIndentZoomScreenshotTests
{
    [Fact]
    public void ProjectTreeAndStatesTabAtEachZoom() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        tree.Project.AddInstance(button, "Box", "Container");
        tree.Project.AddInstance(button, "Label", "Text");
        button.DefaultState.SetValue("Label.Parent", "Box", "string");
        StateSaveCategory look = tree.Project.AddCategory(button, "Look");
        tree.Project.AddState(button, look, "Big");
        tree.Project.AddState(button, look, "Small");
        tree.SaveAll();
        tree.TreeManager.RefreshUi();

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

        tree.SelectedState.SelectedElement = button;
        ScreenshotWindow.Pump(window);
        GumTreeNode buttonNode = tree.NodeFor(button);
        buttonNode.IsExpanded = true;
        foreach (GumTreeNode child in buttonNode.Nodes)
        {
            child.IsExpanded = true;
        }
        tree.SelectedState.SelectedElement = button;
        ScreenshotWindow.Pump(window);
        StateTreeViewModel statesVm = (StateTreeViewModel)window.GetVisualDescendants().OfType<AvaloniaStateTreeView>().Single().DataContext!;
        statesVm.Categories.Single(c => c.Title == "Look").IsExpanded = true;
        ScreenshotWindow.Pump(window);

        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.RequestedThemeVariant = theme;
            ScreenshotWindow.Pump(window);
            string name = $"trees-{theme.Key.ToString()!.ToLowerInvariant()}";
            double originalSize = scale.BaseFontSize;
            try
            {
                foreach (double size in PrScreenshot.ZoomLevels)
                {
                    scale.BaseFontSize = size;
                    ScreenshotWindow.Pump(window);
                    string path = PrScreenshot.SaveWindow(window, $"{name}-zoom-{size}");
                    // The panels' bounds, so the before/after sheet can crop to them.
                    Control states = window.GetVisualDescendants().OfType<AvaloniaStateTreeView>().Single();
                    Control project = tree.View.Tree;
                    File.WriteAllText(Path.ChangeExtension(path, ".bounds"), Bounds(states, window) + ";" + Bounds(project, window));
                }
            }
            finally
            {
                scale.BaseFontSize = originalSize;
            }
        }
    });

    private static string Bounds(Control control, Window window)
    {
        Point topLeft = control.TranslatePoint(new Point(0, 0), window)!.Value;
        return FormattableString.Invariant($"{topLeft.X},{topLeft.Y},{control.Bounds.Width},{control.Bounds.Height}");
    }
}
