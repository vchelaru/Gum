using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.Harness;

/// <summary>The main window shows every tab's view for each screenshot test, whatever the one before it hosted or changed.</summary>
public class SharedMainWindowTests
{
    [AvaloniaFact]
    public void Release_AfterAHarnessTookTheViews_TheWindowShowsThemAgain()
    {
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        AvaloniaTabManager tabs = TestAppBuilder.Services.GetRequiredService<AvaloniaTabManager>();
        List<string> frontTabs = new List<string>();
        List<double> widths = new List<double>();

        for (int i = 0; i < 2; i++)
        {
            SharedMainWindow.Release();
            using ProjectTreeHarness tree = new ProjectTreeHarness();
            tree.Grid.Select(tree.Project.AddComponent("Button"));
            tree.Input.Window.Content = null;
            tree.Grid.Input.Window.Content = null;
            window.Show();
            HiddenCanvases.HideUntilDetached(window);
            Dispatcher.UIThread.RunJobs();

            TopLevel.GetTopLevel(tree.View.Tree).ShouldBe(window, $"the project tree, time {i + 1}");
            TopLevel.GetTopLevel(tree.Grid.View).ShouldBe(window, $"the Variables tab, time {i + 1}");
            frontTabs.Add(string.Join(", ", window.GetVisualDescendants().OfType<TabControl>()
                .Select(region => region.SelectedItem).OfType<AvaloniaPluginTab>().Select(tab => tab.Title)));
            widths.Add(tabs.LeftColumnWidth);
            tree.Grid.Grid.Categories.ShouldAllBe(category => category.IsExpanded);

            // What a screenshot test leaves behind.
            tabs.Select(tabs.RightBottom.Last());
            tree.Grid.Grid.Categories.First().IsExpanded = false;
            window.GetVisualDescendants().OfType<MainPanelView>().Single().ColumnDefinitions[0].Width = new GridLength(333);
            Dispatcher.UIThread.RunJobs();
        }
        SharedMainWindow.Release();

        frontTabs[0].ShouldBe("Project, Button States, Variables, Editor, Performance");
        frontTabs[1].ShouldBe(frontTabs[0]);
        widths[1].ShouldBe(widths[0]);
        window.IsVisible.ShouldBeFalse();
    }
}
