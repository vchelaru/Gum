using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Input;
using AvaloniaDataUi;
using Gum.Avalonia.Plugins.TreeView;
using Gum.Avalonia.Services;
using Gum.ViewModels;
using FluentIcons.Avalonia;
using Gum.Avalonia.Themes;
using Gum.Managers;

namespace Gum.Avalonia.Shell;

/// <summary>
/// Renders framework-neutral <see cref="ContextMenuItemViewModel"/> trees as Avalonia menus. Shared
/// by every Avalonia view with a view-model-driven right-click menu; the counterpart of the WPF
/// <c>ContextMenuItemViewModelExtensions</c>. An item's shortcut becomes a <see cref="KeyGesture"/>
/// with the platform's command modifier, which Avalonia renders in the platform's spelling (⌘ on macOS).
/// </summary>
public static class AvaloniaContextMenus
{
    /// <summary>The default icon edge length in menus.</summary>
    public const double DefaultIconSize = 14;

    /// <summary>Replaces <paramref name="menu"/>'s items with <paramref name="items"/>.</summary>
    public static void Populate(ContextMenu menu, IReadOnlyList<ContextMenuItemViewModel> items, double iconSize = DefaultIconSize) =>
        Populate(menu, items, iconSize, PlatformKeyModifiers.Command);

    /// <summary>
    /// Replaces <paramref name="menu"/>'s items with <paramref name="items"/>, showing shortcuts with
    /// <paramref name="commandModifiers"/> as the neutral Ctrl.
    /// </summary>
    public static void Populate(ContextMenu menu, IReadOnlyList<ContextMenuItemViewModel> items, double iconSize, KeyModifiers commandModifiers)
    {
        menu.Items.Clear();
        foreach (ContextMenuItemViewModel item in items)
        {
            menu.Items.Add(ToMenuItem(item, iconSize, commandModifiers));
        }
    }

    /// <summary>
    /// A context menu that rebuilds its items from <paramref name="items"/> each time it opens (so it
    /// always shows the view model's current entries) and stays closed when there are none.
    /// </summary>
    public static ContextMenu CreateRebuildingMenu(Func<IEnumerable<ContextMenuItemViewModel>?> items, double iconSize = DefaultIconSize)
    {
        ContextMenu menu = new ContextMenu();
        menu.Opening += (_, e) =>
        {
            menu.Items.Clear();
            foreach (ContextMenuItemViewModel item in items() ?? Array.Empty<ContextMenuItemViewModel>())
            {
                menu.Items.Add(ToMenuItem(item, iconSize));
            }
            e.Cancel = menu.Items.Count == 0;
        };
        return menu;
    }

    /// <summary>Converts one item and its children, showing shortcuts with the running platform's command modifier.</summary>
    public static Control ToMenuItem(ContextMenuItemViewModel item, double iconSize = DefaultIconSize) =>
        ToMenuItem(item, iconSize, PlatformKeyModifiers.Command);

    /// <summary>Converts one item and its children, showing shortcuts with <paramref name="commandModifiers"/> as the neutral Ctrl.</summary>
    public static Control ToMenuItem(ContextMenuItemViewModel item, double iconSize, KeyModifiers commandModifiers)
    {
        if (item.IsSeparator)
        {
            return new Separator();
        }

        MenuItem menuItem = new MenuItem
        {
            Header = item.ColorName == null ? item.Text : CreateColoredHeader(item.Text, item.ColorName),
            IsEnabled = item.IsEnabled,
            InputGesture = item.Shortcut?.ToKeyGesture(commandModifiers),
        };
        if (item.IconKey != null)
        {
            menuItem.Icon = CreateIcon(item.IconKey, iconSize);
        }
        else if (item.IsChecked)
        {
            menuItem.Icon = FollowZoom(GumFluentIcons.Create(FluentIcons.Common.Icon.Checkmark, iconSize), iconSize);
        }
        else if (item.IconColorName != null)
        {
            menuItem.Icon = CreateColorDot(item.IconColorName);
        }
        if (item.Action != null)
        {
            menuItem.Click += (_, _) => MenuItemActions.InvokeAfterClose(item.Action);
        }
        foreach (ContextMenuItemViewModel child in item.Children)
        {
            menuItem.Items.Add(ToMenuItem(child, iconSize, commandModifiers));
        }
        return menuItem;
    }

    // A dot in a palette color (see CategoryColors), painted from the theme so it follows light and dark.
    private static Border CreateColorDot(string colorName)
    {
        Border dot = new Border { CornerRadius = new CornerRadius(100), VerticalAlignment = VerticalAlignment.Center };
        AvaloniaTreeIcons.FollowBaseFontSize(dot, 10);
        CategoryColorBrushes.Apply(dot, Border.BackgroundProperty, colorName);
        return dot;
    }

    private static StackPanel CreateColoredHeader(string text, string colorName)
    {
        StackPanel header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        header.Children.Add(CreateColorDot(colorName));
        header.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
        return header;
    }

    /// <summary>
    /// The menu icon for <paramref name="key"/>, or null when nothing matches. The States tree's category
    /// and state glyphs are Fluent System Icons, as in the WPF head; a GumIcon geometry key draws that
    /// icon; any other key is a tree icon file name, drawn with the tree's artwork. All of them take the
    /// chrome icon ink, not the tree's type tint: in a menu the label already names the type.
    /// <paramref name="size"/> is for the default zoom and the icon follows the base font size, like the menu text.
    /// </summary>
    public static Control? CreateIcon(string key, double size) => key switch
    {
        ContextMenuIconKeys.Category => FollowZoom(GumFluentIcons.Create(FluentIcons.Common.Icon.DatabaseMultiple, size), size),
        ContextMenuIconKeys.State => FollowZoom(GumFluentIcons.Create(FluentIcons.Common.Icon.Database, size), size),
        _ when GumIcon.Create(key, size) is { } gumIcon => FollowZoom(gumIcon, size),
        _ => CreateTreeArtworkIcon(key, size),
    };

    /// <summary>The style class of a menu icon drawn with tree artwork, which the chrome icon ink styles target.</summary>
    public const string TreeArtworkIconClass = "tree-artwork-icon";

    // The tree artwork as a mask over the inherited text foreground, so the chrome ink styles (and the
    // macOS menu-bar bitmaps, which set the foreground) color it like any other menu icon.
    private static Control? CreateTreeArtworkIcon(string key, double size)
    {
        if (!TreeIconCatalog.TryGetIndex(key, out int index) || AvaloniaTreeIcons.GetBitmap(index) is not { } bitmap)
        {
            return null;
        }

        Rectangle icon = new Rectangle { OpacityMask = new ImageBrush(bitmap) };
        icon.Classes.Add(TreeArtworkIconClass);
        // The artwork is 512 pixels square; the default sampling drops its thin lines at menu size.
        RenderOptions.SetBitmapInterpolationMode(icon, global::Avalonia.Media.Imaging.BitmapInterpolationMode.HighQuality);
        icon.Bind(Shape.FillProperty, icon.GetObservable(TextElement.ForegroundProperty));
        return FollowZoom(icon, size);
    }

    private static Control FollowZoom(Control icon, double size)
    {
        AvaloniaTreeIcons.FollowBaseFontSize(icon, size);
        return icon;
    }
}
