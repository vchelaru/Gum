using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Gum.Avalonia.Plugins.TreeView;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Harness;
using Gum.Avalonia.Themes;
using Gum.Managers;
using Gum.ViewModels;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// A menu item that names a kind of project content shows the element tree's artwork for that kind,
/// drawn in the chrome icon ink rather than the tree's type tint.
/// </summary>
public class ProjectContentMenuIconTests
{
    public static TheoryData<string, int> ProjectContentKeys => new()
    {
        { ContextMenuIconKeys.Screen, TreeNodeImageIndices.ScreenImageIndex },
        { ContextMenuIconKeys.Component, TreeNodeImageIndices.ComponentImageIndex },
        { ContextMenuIconKeys.Instance, TreeNodeImageIndices.InstanceImageIndex },
        { ContextMenuIconKeys.Behavior, TreeNodeImageIndices.BehaviorImageIndex },
        { ContextMenuIconKeys.StandardElements, TreeNodeImageIndices.StandardElementImageIndex },
        { ContextMenuIconKeys.AddFolder, TreeNodeImageIndices.FolderImageIndex },
    };

    [AvaloniaTheory]
    [MemberData(nameof(ProjectContentKeys))]
    public void ProjectContentKey_DrawsTheTreeArtworkForItsKind(string key, int treeImageIndex)
    {
        Control? icon = AvaloniaContextMenus.CreateIcon(key, AvaloniaContextMenus.DefaultIconSize);

        Shape shape = icon.ShouldBeAssignableTo<Shape>()!;
        ImageBrush mask = shape.OpacityMask.ShouldBeOfType<ImageBrush>();
        mask.Source.ShouldBeSameAs(AvaloniaTreeIcons.GetBitmap(treeImageIndex));
    }

    [AvaloniaFact]
    public void TreeArtworkMenuIcon_IsMuted_AndTextColorWhenItsItemIsHighlighted()
    {
        Border target = new Border { Width = 100, Height = 100 };
        ContextMenu menu = new ContextMenu();
        AvaloniaContextMenus.Populate(menu, new[]
        {
            new ContextMenuItemViewModel { Text = "Create Component", IconKey = ContextMenuIconKeys.Component },
            new ContextMenuItemViewModel { Text = "Sprite", IconKey = "Sprite_Instance.png" },
        });
        target.ContextMenu = menu;
        using ScreenshotWindow shot = new ScreenshotWindow(new Window { Content = target, Width = 300, Height = 300 }, ThemeVariant.Dark);
        menu.Open(target);
        Dispatcher.UIThread.RunJobs();
        MenuItem component = (MenuItem)menu.Items[0]!;
        MenuItem sprite = (MenuItem)menu.Items[1]!;

        component.IsSelected = true;
        Dispatcher.UIThread.RunJobs();

        Fill(component).ShouldBe(Resource(component, "Frb.Brushes.Foreground"));
        Fill(sprite).ShouldBe(Resource(sprite, ChromeIconInk.MutedKey));
        menu.Close();
    }

    [AvaloniaFact]
    public void TreeArtworkMenuIcon_OnADisabledItem_TakesTheDisabledForeground()
    {
        Shape icon = (Shape)AvaloniaContextMenus.CreateIcon(ContextMenuIconKeys.Component, AvaloniaContextMenus.DefaultIconSize)!;
        Menu menu = new Menu { Items = { new MenuItem { Header = "Top", Items = { new MenuItem { Header = "Component", Icon = icon, IsEnabled = false } } } } };
        using ScreenshotWindow shot = new ScreenshotWindow(new Window { Content = menu, Width = 200, Height = 100 }, ThemeVariant.Dark);
        ((MenuItem)menu.Items[0]!).IsSubMenuOpen = true;
        Dispatcher.UIThread.RunJobs();

        icon.TryFindResource("Frb.Brushes.Foreground.Disabled", icon.ActualThemeVariant, out object? disabled).ShouldBeTrue();
        icon.Fill.ShouldBeSameAs(disabled);
    }

    private static Color Fill(MenuItem item) => ((ISolidColorBrush)((Shape)item.Icon!).Fill!).Color;

    private static Color Resource(Control control, string key) =>
        control.TryFindResource(key, control.ActualThemeVariant, out object? value) && value is ISolidColorBrush brush
            ? brush.Color
            : throw new ShouldAssertException($"{key} is not a brush resource.");
}
