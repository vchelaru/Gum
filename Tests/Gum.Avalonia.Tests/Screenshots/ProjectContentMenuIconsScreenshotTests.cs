using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Plugins.TreeView;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.DataTypes.Behaviors;
using Gum.Managers;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// Menu items that name project content (Screen, Component, Instance, Behavior, Folder) next to the element
/// tree's icons for the same kinds, in the real main window, one contact sheet (zoom 9, 12, 16, 24) per view
/// and theme: an instance's right-click menu with its add-object submenu open, the Components folder's
/// right-click menu, the Behaviors folder's right-click menu, and Edit > Add.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class ProjectContentMenuIconsScreenshotTests
{
    [Fact]
    public void ProjectContentMenuIcons() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        tree.Project.AddScreen("Title");
        tree.Project.AddComponent("Panel");
        ComponentSave button = tree.Project.AddComponent("Button");
        InstanceSave label = tree.Project.AddInstance(button, "Label", "Text");
        tree.Project.AddInstance(button, "Background", "Container");
        tree.SaveAll();
        tree.Dialogs.AnswerNextUserString("Clickable");
        tree.RightClick(tree.RootNode("Behaviors"));
        tree.PickMenu("Add Behavior");
        BehaviorSave behavior = tree.Project.Project.Behaviors.Single();

        tree.Input.Window.Content = null;
        MainWindow window = TestAppBuilder.Services.GetRequiredService<MainWindow>();
        window.MinHeight = 0;
        window.Width = 1200;
        window.Height = 800;
        window.Show();
        foreach (AvaloniaGraphicsDeviceControl canvas in window.GetVisualDescendants().OfType<AvaloniaGraphicsDeviceControl>())
        {
            canvas.IsVisible = false;
        }
        Dispatcher.UIThread.RunJobs();
        tree.SelectedState.SelectedElement = button;
        tree.SelectedState.SelectedInstance = label;
        tree.View.EnsureVisible(tree.NodeFor(tree.Project.Project.Screens.Single()));
        tree.View.EnsureVisible(tree.NodeFor(behavior));
        tree.View.EnsureVisible(tree.NodeFor(label));
        ScreenshotWindow.Pump(window);

        string[] themes = { "dark", "light" };
        void ForEachTheme(Action<string> save)
        {
            foreach (string themeName in themes)
            {
                window.RequestedThemeVariant = themeName == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
                ScreenshotWindow.Pump(window);
                save(themeName);
            }
        }

        ContextMenu treeMenu = tree.View.ContextMenu;
        void SaveTreeMenu(string name, GumTreeNode node, bool openSubmenu)
        {
            ForEachTheme(themeName => PrScreenshot.SaveContactSheet(window, $"{name}-{themeName}",
                prepare: _ =>
                {
                    OpenTreeMenu(window, tree, node);
                    if (openSubmenu)
                    {
                        MenuItem add = treeMenu.Items.OfType<MenuItem>().First(item => item.Items.Count > 0);
                        add.IsSubMenuOpen = true;
                        Settle(window);
                    }
                },
                cleanup: () =>
                {
                    treeMenu.Close();
                    ScreenshotWindow.Pump(window);
                }));
        }

        SaveTreeMenu("menu-icons-instance-menu", tree.NodeFor(label), openSubmenu: true);
        SaveTreeMenu("menu-icons-components-folder-menu", tree.RootNode("Components"), openSubmenu: false);
        SaveTreeMenu("menu-icons-behaviors-folder-menu", tree.RootNode("Behaviors"), openSubmenu: false);

        // Edit > Add (Screen, Component, Instance).
        Menu mainMenu = window.GetVisualDescendants().OfType<Menu>().First();
        MenuItem edit = mainMenu.Items.OfType<MenuItem>().Single(item => item.Header as string == "_Edit" || item.Header as string == "Edit");
        ForEachTheme(themeName => PrScreenshot.SaveContactSheet(window, $"menu-icons-edit-add-menu-{themeName}",
            prepare: _ =>
            {
                edit.IsSubMenuOpen = true;
                Settle(window);
                MenuItem add = edit.Items.OfType<MenuItem>().Single(item => item.Header as string == "Add");
                add.IsSubMenuOpen = true;
                Settle(window);
            },
            cleanup: () =>
            {
                edit.IsSubMenuOpen = false;
                window.MouseMove(new Point(1, 1));
                ScreenshotWindow.Pump(window);
            }));
    });

    private static void OpenTreeMenu(Window window, ProjectTreeHarness tree, GumTreeNode node)
    {
        tree.View.EnsureVisible(node);
        ScreenshotWindow.Pump(window);
        Control row = tree.View.Tree.GetVisualDescendants().OfType<TreeRowView>().Single(r => r.Row?.Node == node);
        Point at = row.TranslatePoint(new Point(row.Bounds.Width * 0.3, row.Bounds.Height / 2), window)!.Value;
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Right);
        window.MouseUp(at, MouseButton.Right);
        for (int i = 0; i < 100 && !tree.View.ContextMenu.IsOpen; i++)
        {
            Thread.Sleep(20);
            ScreenshotWindow.Pump(window);
        }
        tree.View.ContextMenu.IsOpen.ShouldBeTrue($"The right-click on {node.Text} did not open the menu.");
    }

    private static void Settle(Window window)
    {
        for (int i = 0; i < 3; i++)
        {
            ScreenshotWindow.Pump(window);
            Thread.Sleep(30);
        }
        ScreenshotWindow.Pump(window);
    }
}
