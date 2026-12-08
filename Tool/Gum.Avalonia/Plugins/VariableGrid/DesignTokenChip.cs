using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Gum.Avalonia.Themes;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Plugins.VariableGrid;

/// <summary>
/// The token chip in a Variables row's marker cell (#8975): it takes the cube marker's place while the row is hovered,
/// on rows whose type matches a token in the project, and opens the <see cref="IDesignTokenPicker"/> menu.
/// </summary>
internal static class DesignTokenChip
{
    private const double ChipWidth = 22;
    private const double ChipHeight = 18;

    /// <summary>The style class that marks the chip, for tests and screenshots.</summary>
    public const string ChipClass = "design-token-chip";

    /// <summary>
    /// Adds the chip to <paramref name="columns"/> in the cube marker's column, in place of <paramref name="marker"/>, shown while <paramref name="row"/> is hovered. The
    /// chip is opaque and its negative margin keeps it out of the cell's measured size, so the row never shifts.
    /// </summary>
    public static Border Attach(Border row, Grid columns, int markerColumn, Control marker, IDesignTokenPicker picker)
    {
        Border chip = Create();
        Grid.SetColumn(chip, markerColumn);
        columns.Children.Add(chip);
        // Hit-testable everywhere, so hovering a gap between editors still counts as the row.
        row.Background = Brushes.Transparent;

        DesignTokenRow? hoveredRow = null;
        bool isMenuOpen = false;

        // The marker's Opacity is bound to the row's set state, so it hides by a zero scale, which keeps its layout slot.
        ScaleTransform hidden = new ScaleTransform(0, 0);
        void Show(bool visible)
        {
            chip.IsVisible = visible;
            marker.RenderTransform = visible ? hidden : null;
        }

        row.PointerEntered += (_, _) =>
        {
            hoveredRow = row.DataContext is InstanceMember member ? picker.GetRow(member) : null;
            Show(hoveredRow != null && picker.HasTokensFor(hoveredRow));
        };
        row.PointerExited += (_, _) =>
        {
            if (!isMenuOpen)
            {
                Show(false);
            }
        };
        chip.PointerPressed += (_, e) =>
        {
            if (hoveredRow == null || !e.GetCurrentPoint(chip).Properties.IsLeftButtonPressed)
            {
                return;
            }
            e.Handled = true;
            MenuFlyout flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
            foreach (DesignTokenMenuItem item in picker.BuildMenu(hoveredRow))
            {
                flyout.Items.Add(CreateItem(item));
            }
            flyout.Closed += (_, _) =>
            {
                isMenuOpen = false;
                Show(row.IsPointerOver);
            };
            isMenuOpen = true;
            FlyoutBase.SetAttachedFlyout(chip, flyout);
            flyout.ShowAt(chip);
        };
        return chip;
    }

    private static object CreateItem(DesignTokenMenuItem item)
    {
        if (item.IsSeparator)
        {
            return new Separator();
        }
        MenuItem menuItem = new MenuItem
        {
            Header = CreateTokenHeader(item.Header, item.Group, item.Value, item.SwatchColor),
            // A check icon, as the tool's other context menus draw one: a CheckBox toggle draws differently in a submenu.
            Icon = item.IsChecked ? GumFluentIcons.Create(FluentIcons.Common.Icon.Checkmark, 14) : null,
            // A heading ("Used in this element") is a label, not a choice.
            IsEnabled = item.Execute != null || item.Children.Count > 0 || item.IsChecked,
        };
        if (!string.IsNullOrEmpty(item.Description))
        {
            ToolTip.SetTip(menuItem, item.Description);
        }
        if (item.Execute != null)
        {
            menuItem.Click += (_, _) => item.Execute();
        }
        List<object> children = new List<object>();
        foreach (DesignTokenMenuItem child in item.Children)
        {
            children.Add(CreateItem(child));
        }
        if (children.Count > 0)
        {
            menuItem.ItemsSource = children;
        }
        return menuItem;
    }

    /// <summary>
    /// A color token's swatch, the token's name with its group dimmed underneath, then its value dimmed. Tag is the name.
    /// The picker menu and the References box suggestions show tokens with it.
    /// </summary>
    internal static Control CreateTokenHeader(string text, string? group, string? value, string? swatchColor)
    {
        StackPanel header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Tag = text };
        if (swatchColor != null && Color.TryParse(ToArgb(swatchColor), out Color color))
        {
            // The foreground-colored border keeps a white swatch visible on a light menu and a black one on a dark menu.
            header.Children.Add(new Border
            {
                Width = 12,
                Height = 12,
                CornerRadius = new CornerRadius(2),
                BorderThickness = new Thickness(1),
                Background = new SolidColorBrush(color),
                VerticalAlignment = VerticalAlignment.Center,
            }.WithThemeResource(Border.BorderBrushProperty, "Frb.Brushes.Foreground"));
        }
        StackPanel name = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        name.Children.Add(new TextBlock { Text = text });
        if (group != null)
        {
            name.Children.Add(new TextBlock { Text = group, Opacity = 0.6, FontSize = 10 });
        }
        header.Children.Add(name);
        if (value != null)
        {
            header.Children.Add(new TextBlock { Text = value, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center });
        }
        return header;
    }

    // #RRGGBBAA (CSS order) to #AARRGGBB (Avalonia order).
    private static string ToArgb(string hex) => hex.Length == 9 ? "#" + hex.Substring(7, 2) + hex.Substring(1, 6) : hex;

    private static Border Create()
    {
        Border chip = new Border
        {
            Width = ChipWidth,
            Height = ChipHeight,
            CornerRadius = new CornerRadius(3),
            BorderThickness = new Thickness(1),
            Cursor = new Cursor(StandardCursorType.Hand),
            // On the first line (the field), not the middle of a row that has a caption below.
            VerticalAlignment = VerticalAlignment.Top,
            HorizontalAlignment = HorizontalAlignment.Center,
            IsVisible = false,
            Margin = new Thickness(-4, 2, -4, -2),
        };
        // Opaque in both themes: the theme brushes may carry alpha, so they are flattened over the window background.
        void ApplySolidColors()
        {
            Color window = Flatten(Colors.Black, Resolve(chip, "Frb.Brushes.Background") ?? Colors.Black);
            Color field = Flatten(window, Resolve(chip, "Frb.Brushes.Field.Background") ?? window);
            chip.Background = new SolidColorBrush(Flatten(field, Resolve(chip, "Frb.Brushes.Primary.Transparent") ?? field));
            chip.BorderBrush = new SolidColorBrush(Flatten(field, Resolve(chip, "Frb.Brushes.Primary") ?? Colors.SteelBlue));
        }
        chip.AttachedToVisualTree += (_, _) => ApplySolidColors();
        chip.ActualThemeVariantChanged += (_, _) => ApplySolidColors();
        Control? link = GumIcon.Create("ChainLinked", 14);
        if (link != null)
        {
            link.HorizontalAlignment = HorizontalAlignment.Center;
            link.VerticalAlignment = VerticalAlignment.Center;
            link.WithThemeResource(TextElement.ForegroundProperty, "Frb.Brushes.Foreground");
            chip.Child = link;
        }
        chip.Classes.Add(ChipClass);
        ToolTip.SetTip(chip, "Bind to token");
        return chip;
    }

    private static Color? Resolve(Control control, string key) =>
        control.TryFindResource(key, control.ActualThemeVariant, out object? value) && value is ISolidColorBrush brush
            ? Color.FromArgb((byte)(brush.Color.A * brush.Opacity), brush.Color.R, brush.Color.G, brush.Color.B)
            : null;

    // Paints over onto under and returns the opaque result.
    private static Color Flatten(Color under, Color over)
    {
        double a = over.A / 255.0;
        byte Mix(byte u, byte o) => (byte)System.Math.Round(o * a + u * (1 - a));
        return Color.FromRgb(Mix(under.R, over.R), Mix(under.G, over.G), Mix(under.B, over.B));
    }
}
