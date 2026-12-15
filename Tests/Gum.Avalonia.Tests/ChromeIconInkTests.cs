using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Gum.Avalonia.Plugins.TreeView;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Themes;
using Gum.ViewModels;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// Chrome icons draw in the muted icon ink, a step dimmer than the text, and go up to the text color
/// when their menu item or button is highlighted; tree icons keep their tint.
/// </summary>
public class ChromeIconInkTests
{
    private static Color Resource(Control control, string key) =>
        control.TryFindResource(key, control.ActualThemeVariant, out object? value) && value is ISolidColorBrush brush
            ? brush.Color
            : throw new ShouldAssertException($"{key} is not a brush resource.");

    private static Color Ink(Control icon) => ((ISolidColorBrush)TextElement.GetForeground(icon)!).Color;

    [AvaloniaTheory]
    [InlineData("Dark")]
    [InlineData("Light")]
    public void GumIcon_InPlainChrome_IsMuted(string themeName)
    {
        GumIcon icon = GumIcon.Create("AnchorTopLeft", 16)!;
        using ScreenshotWindow shot = new ScreenshotWindow(new Window { Content = new StackPanel { Children = { icon } }, Width = 100, Height = 100 },
            themeName == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        Dispatcher.UIThread.RunJobs();

        Ink(icon).ShouldBe(Resource(icon, ChromeIconInk.MutedKey));
        Ink(icon).ShouldNotBe(Resource(icon, "Frb.Brushes.Foreground"));
    }

    [AvaloniaFact]
    public void GumIcon_InCheckedToggle_IsTextColor()
    {
        GumIcon icon = GumIcon.Create("AnchorTopLeft", 16)!;
        ToggleButton toggle = new ToggleButton { Content = icon, IsChecked = true };
        using ScreenshotWindow shot = new ScreenshotWindow(new Window { Content = toggle, Width = 100, Height = 100 }, ThemeVariant.Dark);
        Dispatcher.UIThread.RunJobs();

        Ink(icon).ShouldBe(Resource(icon, "Frb.Brushes.Foreground"));
    }

    [AvaloniaTheory]
    [InlineData("primary")]
    [InlineData(GumChromeStyles.IconButtonClass)]
    [InlineData(GumChromeStyles.FlatButtonClass)]
    [InlineData("toggle")]
    [InlineData("menu")]
    public void GumIcon_InDisabledControl_TakesTheDisabledForeground(string kind)
    {
        GumIcon icon = GumIcon.Create("AnchorTopLeft", 16)!;
        Control host = kind switch
        {
            "primary" => new Button { Content = icon, IsEnabled = false },
            "toggle" => new ToggleButton { Content = icon, IsChecked = true, IsEnabled = false },
            "menu" => new Menu { Items = { new MenuItem { Header = "Top", Items = { new MenuItem { Header = "Item", Icon = icon, IsEnabled = false } } } } },
            _ => new Button { Content = icon, IsEnabled = false, Classes = { kind } },
        };
        using ScreenshotWindow shot = new ScreenshotWindow(new Window { Content = host, Width = 200, Height = 100 }, ThemeVariant.Dark);
        if (host is Menu menu)
        {
            ((MenuItem)menu.Items[0]!).IsSubMenuOpen = true;
        }
        Dispatcher.UIThread.RunJobs();

        icon.TryFindResource("Frb.Brushes.Foreground.Disabled", icon.ActualThemeVariant, out object? disabled).ShouldBeTrue();
        TextElement.GetForeground(icon).ShouldBeSameAs(disabled);
    }

    [AvaloniaFact]
    public void GumIcon_InPrimaryButton_TakesTheButtonForeground()
    {
        GumIcon icon = GumIcon.Create("ChainLinked", 16)!;
        Button button = new Button { Content = icon };
        using ScreenshotWindow shot = new ScreenshotWindow(new Window { Content = button, Width = 100, Height = 100 }, ThemeVariant.Dark);
        Dispatcher.UIThread.RunJobs();

        Ink(icon).ShouldBe(Resource(icon, "Frb.Brushes.Primary.Contrast"));
    }

    [AvaloniaFact]
    public void GumIcon_InSelectedTreeRow_IsTextColor_AndItsUnselectedChildStaysMuted()
    {
        GumIcon parentIcon = GumIcon.Create("AnchorTopLeft", 16)!;
        GumIcon childIcon = GumIcon.Create("AnchorTopLeft", 16)!;
        TreeViewItem child = new TreeViewItem { Header = childIcon };
        TreeViewItem parent = new TreeViewItem { Header = parentIcon, IsExpanded = true, Items = { child } };
        TreeView tree = new TreeView { Items = { parent } };
        using ScreenshotWindow shot = new ScreenshotWindow(new Window { Content = tree, Width = 200, Height = 200 }, ThemeVariant.Dark);
        Dispatcher.UIThread.RunJobs();

        tree.SelectedItem = parent;
        Dispatcher.UIThread.RunJobs();

        Ink(parentIcon).ShouldBe(Resource(parentIcon, "Frb.Brushes.Foreground"));
        Ink(childIcon).ShouldBe(Resource(childIcon, ChromeIconInk.MutedKey));
    }

    [AvaloniaFact]
    public void FluentIcon_InSelectedListRow_IsTextColor()
    {
        FluentIcons.Avalonia.FluentIcon icon = GumFluentIcons.Create(FluentIcons.Common.Icon.Database, 16);
        ListBoxItem item = new ListBoxItem { Content = icon };
        ListBox list = new ListBox { Items = { item, new ListBoxItem { Content = "other" } } };
        using ScreenshotWindow shot = new ScreenshotWindow(new Window { Content = list, Width = 200, Height = 200 }, ThemeVariant.Dark);
        Dispatcher.UIThread.RunJobs();
        Ink(icon).ShouldBe(Resource(icon, ChromeIconInk.MutedKey));

        list.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();

        Ink(icon).ShouldBe(Resource(icon, "Frb.Brushes.Foreground"));
    }

    [AvaloniaFact]
    public void MenuIcon_IsMuted_AndTextColorWhenItsItemIsHighlighted()
    {
        Border target = new Border { Width = 100, Height = 100 };
        ContextMenu menu = new ContextMenu();
        AvaloniaContextMenus.Populate(menu, new[]
        {
            new ContextMenuItemViewModel { Text = "Copy", IconKey = ContextMenuIconKeys.Copy },
            new ContextMenuItemViewModel { Text = "Cut", IconKey = ContextMenuIconKeys.Cut },
        });
        target.ContextMenu = menu;
        using ScreenshotWindow shot = new ScreenshotWindow(new Window { Content = target, Width = 300, Height = 300 }, ThemeVariant.Dark);
        menu.Open(target);
        Dispatcher.UIThread.RunJobs();
        MenuItem copy = (MenuItem)menu.Items[0]!;
        MenuItem cut = (MenuItem)menu.Items[1]!;

        copy.IsSelected = true;
        Dispatcher.UIThread.RunJobs();

        Ink((Control)copy.Icon!).ShouldBe(Resource(copy, "Frb.Brushes.Foreground"));
        Ink((Control)cut.Icon!).ShouldBe(Resource(cut, ChromeIconInk.MutedKey));
        menu.Close();
    }

    [AvaloniaFact]
    public void TreeIcon_InAMenu_KeepsItsTint()
    {
        Shape icon = (Shape)AvaloniaContextMenus.CreateIcon("Sprite_Instance.png", AvaloniaContextMenus.DefaultIconSize)!;
        IBrush? tint = icon.Fill;
        MenuItem item = new MenuItem { Header = "Sprite", Icon = icon };
        Menu menu = new Menu { Items = { new MenuItem { Header = "Add", Items = { item } } } };
        using ScreenshotWindow shot = new ScreenshotWindow(new Window { Content = menu, Width = 300, Height = 300 }, ThemeVariant.Dark);
        ((MenuItem)menu.Items[0]!).IsSubMenuOpen = true;
        item.IsSelected = true;
        Dispatcher.UIThread.RunJobs();

        icon.Fill.ShouldBeSameAs(tint);
        icon.Fill.ShouldNotBeNull();
    }
}
