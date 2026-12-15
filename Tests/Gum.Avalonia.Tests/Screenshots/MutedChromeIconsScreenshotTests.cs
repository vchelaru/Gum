using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Plugins.StateAnimation;
using Gum.Avalonia.Plugins.TreeView;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.DataTypes;
using Gum.Managers;
using Gum.StateAnimation.SaveClasses;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// Chrome icons in the real main window, one contact sheet (zoom 9, 12, 16, 24) per view and theme: the
/// element tree's right-click menu with a hovered item, the Edit menu with a hovered item, the Variables
/// tab's icon toggles, and the Animations tab.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class MutedChromeIconsScreenshotTests
{
    [Fact]
    public void ChromeIcons() => PrScreenshot.Run(() =>
    {
        using ProjectTreeHarness tree = new ProjectTreeHarness();
        ComponentSave button = tree.Project.AddComponent("Button");
        InstanceSave label = tree.Project.AddInstance(button, "Label", "Text");
        tree.Project.AddInstance(button, "Background", "NineSlice");
        tree.SaveAll();
        ElementAnimationsSave animations = new ElementAnimationsSave { ElementName = "Button" };
        animations.Animations.Add(new AnimationSave { Name = "Grow" });
        animations.Save(System.IO.Path.Combine(tree.Project.ProjectFolder, "Components", "ButtonAnimations.ganx"));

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
        ScreenshotWindow.Pump(window);
        TestAppBuilder.Services.GetRequiredService<Gum.Logic.ICopyPasteLogic>().OnCopy(Gum.Logic.CopyType.InstanceOrElement);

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

        // Variables tab (the label's alignment and origin toggles).
        ForEachTheme(themeName => PrScreenshot.SaveContactSheet(window, $"muted-icons-variables-{themeName}"));

        // Element tree right-click menu, second item hovered.
        ContextMenu treeMenu = tree.View.ContextMenu;
        ForEachTheme(themeName => PrScreenshot.SaveContactSheet(window, $"muted-icons-tree-menu-{themeName}",
            prepare: _ =>
            {
                GumTreeNode labelNode = tree.NodeFor(label);
                tree.View.EnsureVisible(labelNode);
                ScreenshotWindow.Pump(window);
                Control row = tree.View.Tree.GetVisualDescendants().OfType<TreeRowView>().Single(r => r.Row?.Node == labelNode);
                Point at = row.TranslatePoint(new Point(row.Bounds.Width * 0.3, row.Bounds.Height / 2), window)!.Value;
                window.MouseMove(at);
                window.MouseDown(at, MouseButton.Right);
                window.MouseUp(at, MouseButton.Right);
                for (int i = 0; i < 100 && !treeMenu.IsOpen; i++)
                {
                    Thread.Sleep(20);
                    ScreenshotWindow.Pump(window);
                }
                treeMenu.IsOpen.ShouldBeTrue("The instance right-click did not open the menu.");
                Hover(window, treeMenu.Items.OfType<MenuItem>().Where(item => item.IsEnabled).Skip(1).First());
            },
            cleanup: () =>
            {
                treeMenu.Close();
                ScreenshotWindow.Pump(window);
            }));

        // The in-window Edit menu, second item hovered.
        Menu mainMenu = window.GetVisualDescendants().OfType<Menu>().First();
        MenuItem edit = mainMenu.Items.OfType<MenuItem>().Single(item => item.Header as string == "_Edit" || item.Header as string == "Edit");
        ForEachTheme(themeName => PrScreenshot.SaveContactSheet(window, $"muted-icons-edit-menu-{themeName}",
            prepare: _ =>
            {
                edit.IsSubMenuOpen = true;
                ScreenshotWindow.Pump(window);
                Thread.Sleep(50);
                ScreenshotWindow.Pump(window);
                Hover(window, edit.Items.OfType<MenuItem>().Where(item => item.IsEnabled).Skip(1).First());
            },
            cleanup: () =>
            {
                edit.IsSubMenuOpen = false;
                window.MouseMove(new Point(1, 1));
                ScreenshotWindow.Pump(window);
            }));

        // States tab with a selected state row.
        Gum.DataTypes.Variables.StateSaveCategory look = tree.Project.AddCategory(button, "Look");
        tree.Project.AddState(button, look, "Big");
        Gum.DataTypes.Variables.StateSave small = tree.Project.AddState(button, look, "Small");
        tree.SelectedState.SelectedElement = null;
        ScreenshotWindow.Pump(window);
        tree.SelectedState.SelectedElement = button;
        ScreenshotWindow.Pump(window);
        var statesVm = (Gum.Plugins.InternalPlugins.StatePlugin.ViewModels.StateTreeViewModel)window.GetVisualDescendants()
            .OfType<Gum.Avalonia.Plugins.States.AvaloniaStateTreeView>().Single().DataContext!;
        statesVm.Categories.Single(c => c.Title == "Look").IsExpanded = true;
        tree.SelectedState.SelectedStateSave = small;
        ScreenshotWindow.Pump(window);
        ForEachTheme(themeName => PrScreenshot.SaveContactSheet(window, $"muted-icons-states-{themeName}"));

        // Animations tab.
        tree.SelectedState.SelectedElement = null;
        ScreenshotWindow.Pump(window);
        tree.SelectedState.SelectedElement = button;
        ScreenshotWindow.Pump(window);
        TabItem animationsTab = window.GetVisualDescendants().OfType<TabItem>().First(t => (t.DataContext as AvaloniaPluginTab)?.Title == "Animations");
        animationsTab.IsSelected = true;
        ScreenshotWindow.Pump(window);
        ForEachTheme(themeName => PrScreenshot.SaveContactSheet(window, $"muted-icons-animations-{themeName}"));
    });

    private static void Hover(Window window, MenuItem item)
    {
        ScreenshotWindow.Pump(window);
        TopLevel top = TopLevel.GetTopLevel(item) ?? window;
        Point at = item.TranslatePoint(new Point(item.Bounds.Width * 0.5, item.Bounds.Height / 2), top)!.Value;
        if (top is Window popupWindow && popupWindow != window)
        {
            popupWindow.MouseMove(at);
        }
        else
        {
            window.MouseMove(at);
        }
        for (int i = 0; i < 5; i++)
        {
            Thread.Sleep(20);
            ScreenshotWindow.Pump(window);
        }
    }
}
