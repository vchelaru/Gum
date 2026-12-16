using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Gum.Avalonia.Shell;
using Gum.Services;
using Gum.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// Menu icons, in a menu-bar submenu, a right-click menu and a button's menu flyout, draw twice as large at base font 24 as at
/// the default 12, like the text beside them.
/// </summary>
public class MenuIconZoomTests
{
    [AvaloniaTheory]
    [InlineData(ContextMenuIconKeys.Copy)]
    [InlineData(ContextMenuIconKeys.Component)]
    public void SubmenuIcon_FollowsTheBaseFontSize(string key)
    {
        MenuItem item = new MenuItem { Header = "Item", Icon = AvaloniaContextMenus.CreateIcon(key, AvaloniaContextMenus.DefaultIconSize) };
        MenuItem top = new MenuItem { Header = "Top", Items = { item } };
        Menu menu = new Menu { Items = { top } };
        AssertDrawnSizeDoubles(menu, () => top.IsSubMenuOpen = true, () => (Control)item.Icon!);
    }

    [AvaloniaTheory]
    [InlineData(ContextMenuIconKeys.Copy)]
    [InlineData(ContextMenuIconKeys.Component)]
    public void ContextMenuIcon_FollowsTheBaseFontSize(string key)
    {
        Border target = new Border { Width = 100, Height = 100 };
        ContextMenu menu = new ContextMenu();
        AvaloniaContextMenus.Populate(menu, new[] { new ContextMenuItemViewModel { Text = "Item", IconKey = key } });
        target.ContextMenu = menu;
        AssertDrawnSizeDoubles(target, () => menu.Open(target), () => (Control)((MenuItem)menu.Items[0]!).Icon!);
    }

    [AvaloniaFact]
    public void MenuFlyoutIcon_FollowsTheBaseFontSize()
    {
        MenuItem item = new MenuItem { Header = "Item", Icon = AvaloniaContextMenus.CreateIcon(ContextMenuIconKeys.Copy, AvaloniaContextMenus.DefaultIconSize) };
        MenuFlyout flyout = new MenuFlyout { Items = { item } };
        Button button = new Button { Content = "+", Flyout = flyout };
        AssertDrawnSizeDoubles(button, () => flyout.ShowAt(button), () => (Control)item.Icon!);
    }

    // The icon's width as drawn on its top level, so a fixed-size box that scales its content counts.
    private static double DrawnWidth(Control icon)
    {
        Visual top = TopLevel.GetTopLevel(icon)!;
        Matrix transform = icon.TransformToVisual(top)!.Value;
        return new Rect(icon.Bounds.Size).TransformToAABB(transform).Width;
    }

    private static void AssertDrawnSizeDoubles(Control content, Action open, Func<Control> icon)
    {
        Window window = new Window { Content = content, Width = 600, Height = 400 };
        IAppScaleProvider scale = TestAppBuilder.Services.GetRequiredService<IAppScaleProvider>();
        double originalSize = scale.BaseFontSize;
        using IDisposable follower = AppWideWindowInput.FollowBaseFontSize(window, scale);
        try
        {
            window.Show();
            scale.BaseFontSize = 12;
            Dispatcher.UIThread.RunJobs();
            open();
            Dispatcher.UIThread.RunJobs();
            double atDefault = DrawnWidth(icon());
            atDefault.ShouldBeGreaterThan(0);

            scale.BaseFontSize = 24;
            Dispatcher.UIThread.RunJobs();

            DrawnWidth(icon()).ShouldBe(atDefault * 2, tolerance: 0.5);
        }
        finally
        {
            scale.BaseFontSize = originalSize;
            window.Close();
        }
    }
}
