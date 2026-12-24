using System.Collections;
using Avalonia;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Styling;
using Avalonia.Threading;
using Gum.Avalonia.Shell;
using Microsoft.Extensions.DependencyInjection;

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// Makes the container's one <see cref="MainWindow"/> usable by any number of screenshot tests in a process. A tab's
/// view has one instance, which the harnesses host in windows of their own, and a tab control asks for its view only
/// when its selection changes. So the window holds no tabs between screenshots, and takes them, with their views, each
/// time it is shown.
/// </summary>
internal static class SharedMainWindow
{
    private sealed record StartState(
        double Width, double Height, double MinHeight, ThemeVariant? Theme,
        double LeftColumnWidth, double CenterColumnWidth, double BottomRightHeight);

    private static readonly Dictionary<TabControl, IEnumerable> TakenTabs = new Dictionary<TabControl, IEnumerable>();
    private static StartState? _start;

    /// <summary>
    /// Hides the window, takes its tabs and puts back what a screenshot changes on it: size, theme, column widths,
    /// hidden tools and the tab in front of each region. <see cref="PrScreenshot.Run"/> calls it around every capture.
    /// </summary>
    public static void Release()
    {
        ToolStartup.EnsureInitialized();
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        if (_start == null)
        {
            _start = new StartState(window.Width, window.Height, window.MinHeight, window.RequestedThemeVariant,
                tabs.LeftColumnWidth, tabs.CenterColumnWidth, tabs.BottomRightHeight);
            window.PropertyChanged += (_, e) =>
            {
                if (e.Property == Visual.IsVisibleProperty && window.IsVisible)
                {
                    GiveTabsBack();
                }
            };
        }

        window.Hide();
        foreach (TabControl region in ((ILogical)window).GetLogicalDescendants().OfType<TabControl>()
            .Where(control => control.ItemsSource is IEnumerable<AvaloniaPluginTab>).ToList())
        {
            TakenTabs[region] = region.ItemsSource!;
            region.ItemsSource = null;
        }

        window.MinHeight = _start.MinHeight;
        window.Width = _start.Width;
        window.Height = _start.Height;
        window.RequestedThemeVariant = _start.Theme;
        // The panel reads the sizes when the tools are shown again.
        tabs.IsToolsVisible = false;
        tabs.LeftColumnWidth = _start.LeftColumnWidth;
        tabs.CenterColumnWidth = _start.CenterColumnWidth;
        tabs.BottomRightHeight = _start.BottomRightHeight;
        tabs.IsToolsVisible = true;
        ToolStartup.ResetTabSelection();
        Dispatcher.UIThread.RunJobs();
    }

    private static void GiveTabsBack()
    {
        foreach ((TabControl region, IEnumerable tabs) in TakenTabs)
        {
            // The region brings its first tab to the front when it gets its tabs.
            AvaloniaPluginTab? front = tabs.OfType<AvaloniaPluginTab>().FirstOrDefault(tab => tab.IsSelected);
            region.ItemsSource = tabs;
            if (front != null)
            {
                region.SelectedItem = front;
            }
        }
        TakenTabs.Clear();
    }
}
