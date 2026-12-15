using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Plugins.States;
using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.Menus;
using Gum.Plugins.InternalPlugins.StatePlugin.ViewModels;
using Gum.ViewModels;
using Avalonia.Media;
using Gum.Managers;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The element tree's right-click menu on an instance, in the real main window, showing the menu
/// icons (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt;</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class MenuIconsScreenshotTests
{
    [Fact]
    public void ElementTreeMenu() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        InstanceSave label = tree.Project.AddInstance(button, "Label", "Text");
        tree.SaveAll();

        tree.Input.Window.Content = null;
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        window.MinHeight = 0;
        window.Width = 1100;
        window.Height = 760;
        window.Show();
        foreach (AvaloniaGraphicsDeviceControl canvas in window.GetVisualDescendants().OfType<AvaloniaGraphicsDeviceControl>())
        {
            canvas.IsVisible = false;
        }
        Dispatcher.UIThread.RunJobs();
        tree.SelectedState.SelectedElement = button;
        tree.SelectedState.SelectedInstance = label;
        ScreenshotWindow.Pump(window);
        // Something on the clipboard, so the menu shows Paste.
        TestAppBuilder.Services.GetRequiredService<Gum.Logic.ICopyPasteLogic>().OnCopy(Gum.Logic.CopyType.InstanceOrElement);

        ContextMenu menu = tree.View.ContextMenu;
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.RequestedThemeVariant = theme;
            ScreenshotWindow.Pump(window);
            GumTreeNode labelNode = tree.NodeFor(label);
            tree.View.EnsureVisible(labelNode);
            ScreenshotWindow.Pump(window);
            Control row = tree.View.Tree.GetVisualDescendants().OfType<Gum.Avalonia.Plugins.TreeView.TreeRowView>().Single(r => r.Row?.Node == labelNode);
            Point at = row.TranslatePoint(new Point(row.Bounds.Width * 0.3, row.Bounds.Height / 2), window)!.Value;
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Right);
            window.MouseUp(at, MouseButton.Right);
            for (int i = 0; i < 100 && !menu.IsOpen; i++)
            {
                Thread.Sleep(20);
                ScreenshotWindow.Pump(window);
            }
            menu.IsOpen.ShouldBeTrue("The instance right-click did not open the menu.");
            ScreenshotWindow.Pump(window);
            Thread.Sleep(100);
            PrScreenshot.SaveWindow(window, $"tree-menu-{theme.Key.ToString()!.ToLowerInvariant()}");
            menu.Close();
            ScreenshotWindow.Pump(window);
        }

        // The States tab's menu on a state.
        StateSaveCategory look = tree.Project.AddCategory(button, "Look");
        tree.Project.AddState(button, look, "Big");
        tree.Project.AddState(button, look, "Small");
        tree.SelectedState.SelectedElement = null;
        ScreenshotWindow.Pump(window);
        tree.SelectedState.SelectedElement = button;
        ScreenshotWindow.Pump(window);
        AvaloniaStateTreeView states = window.GetVisualDescendants().OfType<AvaloniaStateTreeView>().Single();
        StateTreeViewModel statesVm = (StateTreeViewModel)states.DataContext!;
        statesVm.Categories.Single(c => c.Title == "Look").IsExpanded = true;
        ScreenshotWindow.Pump(window);
        TreeView statesTree = states.GetVisualDescendants().OfType<TreeView>().First();
        foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
        {
            window.RequestedThemeVariant = theme;
            ScreenshotWindow.Pump(window);
            Control stateRow = window.GetVisualDescendants().OfType<TreeViewItem>().First(t => (t.DataContext as StateTreeViewItem)?.Title == "Small");
            Point at = stateRow.TranslatePoint(new Point(stateRow.Bounds.Width * 0.4, stateRow.Bounds.Height / 2), window)!.Value;
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Right);
            window.MouseUp(at, MouseButton.Right);
            for (int i = 0; i < 100 && !statesTree.ContextMenu!.IsOpen; i++)
            {
                Thread.Sleep(20);
                ScreenshotWindow.Pump(window);
            }
            statesTree.ContextMenu!.IsOpen.ShouldBeTrue("The state right-click did not open the menu.");
            Thread.Sleep(100);
            PrScreenshot.SaveWindow(window, $"states-menu-{theme.Key.ToString()!.ToLowerInvariant()}");
            statesTree.ContextMenu!.Close();
            ScreenshotWindow.Pump(window);
        }
    });

    /// <summary>
    /// The in-window main menu (Windows and Linux) with File and Edit open, and the bitmaps the macOS menu
    /// bar gets for the same items in its light and dark appearance.
    /// </summary>
    [Fact]
    public void MainMenu() => PrScreenshot.Run(() =>
    {
        MenuModel model = TestAppBuilder.Services.GetRequiredService<StandardMenuModelBuilder>().Model;
        foreach (string header in new[] { "File", "Edit", "Content" })
        {
            foreach (ThemeVariant theme in new[] { ThemeVariant.Dark, ThemeVariant.Light })
            {
                Menu menu = AvaloniaMenuBuilder.Build(model);
                DockPanel panel = new DockPanel { LastChildFill = true };
                DockPanel.SetDock(menu, Dock.Top);
                panel.Children.Add(menu);
                panel.Children.Add(new Border());
                using ScreenshotWindow shot = PrScreenshot.Show(panel, 560, 520, theme);
                MenuItem top = menu.Items.OfType<MenuItem>().Single(item => item.Header as string == header);
                top.IsSubMenuOpen = true;
                ScreenshotWindow.Pump(shot.Window);
                Thread.Sleep(100);
                shot.Save($"main-menu-{header.ToLowerInvariant()}-{theme.Key.ToString()!.ToLowerInvariant()}");
            }
        }

        // The macOS menu-bar bitmaps, light then dark, on the menu backgrounds macOS draws them over.
        string[] keys = typeof(ContextMenuIconKeys).GetFields().Select(field => (string)field.GetValue(null)!).Distinct().ToArray();
        StackPanel rows = new StackPanel();
        foreach ((bool dark, string background) in new[] { (false, "#ECECEC"), (true, "#2B2B2B") })
        {
            WrapPanel row = new WrapPanel { Background = SolidColorBrush.Parse(background) };
            foreach (string key in keys)
            {
                row.Children.Add(new Image { Source = MenuIconBitmaps.Render(key, dark), Width = 18, Height = 18, Margin = new Thickness(4) });
            }
            rows.Children.Add(row);
        }
        using ScreenshotWindow bitmaps = PrScreenshot.Show(rows, 680, 260);
        bitmaps.Save("mac-menu-bar-icons");
    });
}
