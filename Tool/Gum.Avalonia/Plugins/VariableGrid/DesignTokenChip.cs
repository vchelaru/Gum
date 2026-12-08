using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Gum.Avalonia.Themes;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.ProjectServices;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Plugins.VariableGrid;

/// <summary>
/// The design token chip and pill of a Variables row. The chip takes the cube marker's place while the row is hovered,
/// on rows whose type matches a token in the project (#8975); the pill covers the value field of a row bound to a token,
/// shows the token's swatch and name, and its x removes the token (#8996). Both open the <see cref="IDesignTokenPicker"/> menu.
/// </summary>
internal static class DesignTokenChip
{
    private const double ChipWidth = 22;
    private const double ChipHeight = 18;

    /// <summary>The style class that marks the chip, for tests and screenshots.</summary>
    public const string ChipClass = "design-token-chip";

    /// <summary>The style class that marks the pill's host over the value field, for tests and screenshots.</summary>
    public const string PillClass = "design-token-pill";

    /// <summary>The style class that marks the pill's remove button.</summary>
    public const string PillRemoveClass = "design-token-pill-remove";

    /// <summary>
    /// Adds the chip to <paramref name="columns"/> in the cube marker's column, in place of <paramref name="marker"/>, shown while <paramref name="row"/> is hovered,
    /// and the pill over the editor column. The chip is opaque and its negative margin keeps it out of the cell's measured size, so the row never shifts.
    /// </summary>
    public static Border Attach(Border row, Grid columns, int markerColumn, Control marker, IDesignTokenPicker picker)
    {
        Border chip = Create();
        Grid.SetColumn(chip, markerColumn);
        columns.Children.Add(chip);
        Border pillHost = CreatePillHost();
        Grid.SetColumn(pillHost, markerColumn + 1);
        columns.Children.Add(pillHost);
        // Hit-testable everywhere, so hovering a gap between editors still counts as the row.
        row.Background = Brushes.Transparent;

        DesignTokenRow? hoveredRow = null;
        bool isMenuOpen = false;
        InstanceMember? watched = null;

        // The marker's Opacity is bound to the row's set state, so it hides by a zero scale, which keeps its layout slot.
        ScaleTransform hidden = new ScaleTransform(0, 0);
        void Show(bool visible)
        {
            chip.IsVisible = visible;
            marker.RenderTransform = visible ? hidden : null;
        }

        void OpenMenu(Control anchor, DesignTokenRow tokenRow)
        {
            MenuFlyout flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
            foreach (DesignTokenMenuItem item in picker.BuildMenu(tokenRow))
            {
                flyout.Items.Add(CreateItem(item));
            }
            flyout.Closed += (_, _) =>
            {
                isMenuOpen = false;
                Show(row.IsPointerOver);
                UpdatePill();
            };
            isMenuOpen = true;
            FlyoutBase.SetAttachedFlyout(anchor, flyout);
            flyout.ShowAt(anchor);
        }

        void UpdatePill()
        {
            InstanceMember? member = row.DataContext as InstanceMember;
            DesignTokenRow? tokenRow = member == null ? null : picker.GetRow(member);
            DesignTokenInfo? token = tokenRow == null ? null : picker.GetBoundToken(tokenRow);
            // Selected instances bound differently (or some unbound): a "Mixed" pill, so the x can still unbind them all.
            bool isMixed = token == null && tokenRow != null && picker.IsAnyBound(tokenRow);
            pillHost.IsVisible = token != null || isMixed;
            if (!pillHost.IsVisible || tokenRow == null || member == null)
            {
                pillHost.Child = null;
                return;
            }
            FitPillHost();
            pillHost.Child = CreatePill(token, () => OpenMenu(pillHost, tokenRow), () =>
            {
                picker.Remove(tokenRow);
                UpdatePill();
            });
        }

        // The host covers the whole value editor (a slider's 0 and 255 labels too), down to the row's detail line, if any.
        void FitPillHost()
        {
            if (!pillHost.IsVisible || row.DataContext is not InstanceMember member)
            {
                return;
            }
            double bottom = 0;
            string? firstDetailLine = member.DetailText?.Split('\n')[0];
            Control? editorCell = columns.Children.FirstOrDefault(child => child != pillHost && Grid.GetColumn(child) == markerColumn + 1);
            if (editorCell != null && !string.IsNullOrEmpty(firstDetailLine))
            {
                TextBlock? hint = editorCell.GetVisualDescendants().OfType<TextBlock>()
                    .FirstOrDefault(text => text.IsEffectivelyVisible && (text.Text ?? text.Inlines?.Text)?.StartsWith(firstDetailLine) == true);
                Point? top = hint?.TranslatePoint(new Point(0, 0), editorCell);
                bottom = top == null ? 0 : Math.Max(0, editorCell.Bounds.Height - top.Value.Y);
            }
            Thickness margin = new Thickness(member.FirstGridLength, 0, 6, bottom);
            if (pillHost.Margin != margin)
            {
                pillHost.Margin = margin;
            }
        }
        columns.LayoutUpdated += (_, _) => FitPillHost();

        void OnMemberChanged(object? sender, PropertyChangedEventArgs e) => UpdatePill();

        row.DataContextChanged += (_, _) =>
        {
            if (watched != null)
            {
                watched.PropertyChanged -= OnMemberChanged;
            }
            watched = row.DataContext as InstanceMember;
            if (watched != null)
            {
                watched.PropertyChanged += OnMemberChanged;
            }
            UpdatePill();
        };
        row.AttachedToVisualTree += (_, _) => UpdatePill();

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
            OpenMenu(chip, hoveredRow);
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
            Header = CreateTokenHeader(item.Header, null, item.Value, item.SwatchColor),
            // A check icon, as the tool's other context menus draw one.
            Icon = item.IsChecked ? GumFluentIcons.Create(FluentIcons.Common.Icon.Checkmark, 14) : null,
            // A section heading ("Brand · color") is a label, not a choice.
            IsEnabled = item.Execute != null,
        };
        if (!string.IsNullOrEmpty(item.Description))
        {
            ToolTip.SetTip(menuItem, item.Description);
        }
        if (item.Execute != null)
        {
            menuItem.Click += (_, _) => item.Execute();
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
        Border? swatch = CreateSwatch(swatchColor);
        if (swatch != null)
        {
            header.Children.Add(swatch);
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

    private static Border? CreateSwatch(string? swatchColor)
    {
        if (swatchColor == null || !Color.TryParse(ToArgb(swatchColor), out Color color))
        {
            return null;
        }
        // The foreground-colored border keeps a white swatch visible on a light menu and a black one on a dark menu.
        return new Border
        {
            Width = 12,
            Height = 12,
            CornerRadius = new CornerRadius(2),
            BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(color),
            VerticalAlignment = VerticalAlignment.Center,
        }.WithThemeResource(Border.BorderBrushProperty, "Frb.Brushes.Foreground");
    }

    // #RRGGBBAA (CSS order) to #AARRGGBB (Avalonia order).
    private static string ToArgb(string hex) => hex.Length == 9 ? "#" + hex.Substring(7, 2) + hex.Substring(1, 6) : hex;

    // The pill's host asks for no size of its own: it is laid over the editor cell, and its margin is set from the
    // editor's layout, so a host that measured its content (or a minimum height) would resize the row it is fitted to
    // and loop the layout.
    private sealed class PillHostBorder : Border
    {
        protected override Type StyleKeyOverride => typeof(Border);

        protected override Size MeasureOverride(Size availableSize)
        {
            base.MeasureOverride(availableSize);
            return default;
        }
    }

    // Covers the value field with the field's own (opaque) color, so the bound value shows only as the pill.
    private static Border CreatePillHost()
    {
        Border host = new PillHostBorder { IsVisible = false };
        host.Classes.Add(PillClass);
        void ApplySolidColors()
        {
            Color window = Flatten(Colors.Black, Resolve(host, "Frb.Brushes.Background") ?? Colors.Black);
            host.Background = new SolidColorBrush(Flatten(window, Resolve(host, "Frb.Brushes.Field.Background") ?? window));
        }
        host.AttachedToVisualTree += (_, _) => ApplySolidColors();
        host.ActualThemeVariantChanged += (_, _) => ApplySolidColors();
        return host;
    }

    // A null token is the "Mixed" pill of a selection whose instances are bound differently.
    private static Border CreatePill(DesignTokenInfo? token, System.Action openMenu, System.Action remove)
    {
        StackPanel content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        Border? swatch = CreateSwatch(token?.Type == "color" ? token.Value : null);
        if (swatch != null)
        {
            content.Children.Add(swatch);
        }
        string name = token == null ? "Mixed" : token.Path.Substring(token.Path.LastIndexOf('.') + 1);
        content.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
        Button removeButton = new Button
        {
            Content = GumFluentIcons.Create(FluentIcons.Common.Icon.Dismiss, 10),
            Padding = new Thickness(2),
            MinHeight = 0,
            MinWidth = 0,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        removeButton.Classes.Add(PillRemoveClass);
        ToolTip.SetTip(removeButton, "Remove token");
        removeButton.Click += (_, e) =>
        {
            e.Handled = true;
            remove();
        };
        content.Children.Add(removeButton);

        Border pill = new Border
        {
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 0, 2, 0),
            Height = 20,
            HorizontalAlignment = HorizontalAlignment.Left,
            // On the field line, the top of a taller host.
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 0, 0),
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = content,
            Tag = token?.Reference,
        };
        ToolTip.SetTip(pill, token == null ? "The selected instances use different tokens" : token.Value ?? token.Reference);
        void ApplySolidColors()
        {
            Color window = Flatten(Colors.Black, Resolve(pill, "Frb.Brushes.Background") ?? Colors.Black);
            Color field = Flatten(window, Resolve(pill, "Frb.Brushes.Field.Background") ?? window);
            pill.Background = new SolidColorBrush(Flatten(field, Resolve(pill, "Frb.Brushes.Primary.Transparent") ?? field));
            pill.BorderBrush = new SolidColorBrush(Flatten(field, Resolve(pill, "Frb.Brushes.Primary") ?? Colors.SteelBlue));
        }
        pill.AttachedToVisualTree += (_, _) => ApplySolidColors();
        pill.ActualThemeVariantChanged += (_, _) => ApplySolidColors();
        pill.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(pill).Properties.IsLeftButtonPressed)
            {
                return;
            }
            e.Handled = true;
            openMenu();
        };
        return pill;
    }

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
