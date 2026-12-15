using System;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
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
/// The design token chip and bound box of a Variables row. The chip takes the cube marker's place while the row is hovered,
/// on rows whose type matches a token in the project (#8975); the bound box replaces the value editor of a row bound to a token,
/// shaped like the editor's field, with the token's swatch and name inside, and a detach icon on hover removes the token (#8996).
/// Both open the <see cref="IDesignTokenPicker"/> menu.
/// </summary>
internal static class DesignTokenChip
{
    private const double ChipWidth = 22;
    private const double ChipHeight = 18;

    /// <summary>The style class that marks the chip, for tests and screenshots.</summary>
    public const string ChipClass = "design-token-chip";

    /// <summary>The style class that marks the bound box's host over the value editor, for tests and screenshots.</summary>
    public const string BoundBoxClass = "design-token-bound-box";

    /// <summary>The style class that marks the resolved value shown after the token's name in the bound box.</summary>
    public const string BoundValueClass = "design-token-bound-value";

    /// <summary>The style class that marks the copy of a bound check box row's label, drawn over the cover.</summary>
    public const string CheckLabelClass = "design-token-check-label";

    /// <summary>The style class that marks the bound box's detach button.</summary>
    public const string DetachClass = "design-token-detach";

    /// <summary>
    /// Adds the chip to <paramref name="columns"/> in the cube marker's column, in place of <paramref name="marker"/>, shown while <paramref name="row"/> is hovered,
    /// and the bound box over the editor column. The chip is opaque and its negative margin keeps it out of the cell's measured size, so the row never shifts.
    /// </summary>
    public static Border Attach(Border row, Grid columns, int markerColumn, Control marker, IDesignTokenPicker picker)
    {
        Border chip = Create();
        Grid.SetColumn(chip, markerColumn);
        columns.Children.Add(chip);
        Border host = CreateBoundBoxHost();
        Grid.SetColumn(host, markerColumn + 1);
        columns.Children.Add(host);
        // A check box carries the row's label as its content, so on a bound bool row the cover hides the label with the
        // box; this copy of it is drawn over the cover, where the label was.
        TextBlock checkLabel = new TextBlock { Classes = { CheckLabelClass }, IsVisible = false, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        Grid.SetColumn(checkLabel, markerColumn + 1);
        columns.Children.Add(checkLabel);
        // Hit-testable everywhere, so hovering a gap between editors still counts as the row.
        row.Background = Brushes.Transparent;

        DesignTokenRow? hoveredRow = null;
        bool isMenuOpen = false;
        InstanceMember? watched = null;
        Control? detach = null;

        // The marker's Opacity is bound to the row's set state, so it hides by a zero scale, which keeps its layout slot.
        ScaleTransform hidden = new ScaleTransform(0, 0);
        // A bound row has no chip: its box opens the same menu, and the chip's link icon beside the box's x would read
        // as a second bind/unbind control.
        void Show(bool visible)
        {
            visible = visible && !host.IsVisible;
            chip.IsVisible = visible;
            marker.RenderTransform = visible ? hidden : null;
        }

        // The detach icon shows only while the row is hovered (or its menu is open), so a bound row reads as one value.
        void ShowDetach(bool isHovered)
        {
            if (detach != null)
            {
                detach.IsVisible = isHovered || isMenuOpen;
            }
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
                UpdateBoundBox();
                Show(row.IsPointerOver);
            };
            isMenuOpen = true;
            FlyoutBase.SetAttachedFlyout(anchor, flyout);
            flyout.ShowAt(anchor);
        }

        void UpdateBoundBox()
        {
            InstanceMember? member = row.DataContext as InstanceMember;
            DesignTokenRow? tokenRow = member == null ? null : picker.GetRow(member);
            DesignTokenInfo? token = tokenRow == null ? null : picker.GetBoundToken(tokenRow);
            // Selected instances bound differently (or some unbound): a "Mixed" box, so detaching can still unbind them all.
            bool isMixed = token == null && tokenRow != null && picker.IsAnyBound(tokenRow);
            host.IsVisible = token != null || isMixed;
            if (!host.IsVisible || tokenRow == null || member == null)
            {
                host.Child = null;
                detach = null;
                return;
            }
            Border box = CreateBoundBox(token, member.Value, () => OpenMenu(host, tokenRow), () =>
            {
                picker.Remove(tokenRow);
                UpdateBoundBox();
            }, out detach);
            host.Child = box;
            ShowDetach(row.IsPointerOver);
            FitBoundBox();
        }

        // The host covers the whole value editor (a slider's 0 and 255 labels too) down to the row's detail line, if any,
        // starting where the editor starts (the label column shrinks with the panel and grows with the font). The box inside
        // takes the height of the editor's field, so it reads as the input it replaces, and starts at the label column's width,
        // so every bound row's box lines up with the others and with the unbound editors' value column.
        void FitBoundBox()
        {
            if (!host.IsVisible || host.Child is not Border box || row.DataContext is not InstanceMember member)
            {
                checkLabel.IsVisible = false;
                return;
            }
            Control? editorCell = columns.Children.FirstOrDefault(child => child != host && child != checkLabel && Grid.GetColumn(child) == markerColumn + 1);
            if (editorCell == null)
            {
                return;
            }
            double bottom = 0;
            string? firstDetailLine = member.DetailText?.Split('\n')[0];
            if (!string.IsNullOrEmpty(firstDetailLine))
            {
                TextBlock? hint = editorCell.GetVisualDescendants().OfType<TextBlock>()
                    .FirstOrDefault(text => text.IsEffectivelyVisible && (text.Text ?? text.Inlines?.Text)?.StartsWith(firstDetailLine) == true);
                Point? hintTop = hint?.TranslatePoint(new Point(0, 0), editorCell);
                bottom = hintTop == null ? 0 : Math.Max(0, editorCell.Bounds.Height - hintTop.Value.Y);
            }
            // The editor starts at its leftmost input (a color swatch, a field, a slider, a check box).
            double left = member.FirstGridLength;
            foreach (TemplatedControl input in editorCell.GetVisualDescendants().OfType<TemplatedControl>()
                .Where(control => control is TextBox or ComboBox or Slider or Button && control.IsEffectivelyVisible && control.Bounds.Width > 0))
            {
                Point? start = input.TranslatePoint(new Point(0, 0), editorCell);
                if (start != null && start.Value.X > 0)
                {
                    left = Math.Min(left, start.Value.X);
                }
            }
            // The box starts at the label column's full width, so bound rows line up with each other and with the unbound
            // editors, even where a large font squeezed this row's label and its editor moved left. A compact label column (a
            // paired row such as Width/Height) is only as wide as its text, so there the box starts at its editor.
            bool hasFullLabelColumn = editorCell.GetVisualDescendants().OfType<Grid>()
                .Any(grid => grid.ColumnDefinitions.Count > 1 && grid.ColumnDefinitions[0].MaxWidth == member.FirstGridLength);
            double boxLeft = hasFullLabelColumn ? member.FirstGridLength : left;
            CheckBox? checkBox = editorCell.GetVisualDescendants().OfType<CheckBox>().FirstOrDefault(control => control.IsEffectivelyVisible && control.Bounds.Width > 0);
            TextBlock? checkText = checkBox?.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(text => text.IsEffectivelyVisible && !string.IsNullOrEmpty(text.Text));
            Point? checkTextStart = checkText?.TranslatePoint(new Point(0, 0), editorCell);
            checkLabel.IsVisible = checkTextStart != null;
            if (checkText != null && checkTextStart != null)
            {
                checkLabel.Text = checkText.Text;
                checkLabel.FontSize = checkText.FontSize;
                checkLabel.FontFamily = checkText.FontFamily;
                checkLabel.FontWeight = checkText.FontWeight;
                checkLabel.Padding = checkText.Padding;
                // Placed from the grid's own coordinates: the editor may sit inset in its cell, and the copy is laid out
                // from the cell's corner.
                Point labelAt = checkText.TranslatePoint(new Point(0, 0), columns) ?? default;
                double cellLeft = columns.ColumnDefinitions.Take(markerColumn + 1).Sum(column => column.ActualWidth);
                Thickness labelMargin = new Thickness(labelAt.X - cellLeft, labelAt.Y, 0, 0);
                if (checkLabel.Margin != labelMargin)
                {
                    checkLabel.Margin = labelMargin;
                }
                left = Math.Min(left, checkBox!.TranslatePoint(new Point(0, 0), editorCell)?.X ?? left);
                boxLeft = Math.Max(member.FirstGridLength, checkTextStart.Value.X + checkText.DesiredSize.Width + 6);
            }            Thickness margin = new Thickness(left, 0, 6, bottom);
            if (host.Margin != margin)
            {
                host.Margin = margin;
            }

            // The first text field or drop-down of the editor is its field line; a row with neither (a check box) fills the host.
            Control? field = editorCell.GetVisualDescendants().OfType<TemplatedControl>()
                .FirstOrDefault(control => control is TextBox or ComboBox && control.IsEffectivelyVisible && control.Bounds.Height > 0);
            Point? fieldTop = field?.TranslatePoint(new Point(0, 0), editorCell);
            double top = fieldTop == null ? 0 : Math.Max(0, fieldTop.Value.Y);
            double height = field == null ? double.NaN : field.Bounds.Height;
            VerticalAlignment alignment = field == null ? VerticalAlignment.Stretch : VerticalAlignment.Top;
            if (box.VerticalAlignment != alignment)
            {
                box.VerticalAlignment = alignment;
            }
            Thickness boxMargin = new Thickness(Math.Max(0, boxLeft - left), top, 0, 0);
            if (box.Margin != boxMargin)
            {
                box.Margin = boxMargin;
            }
            if (!box.Height.Equals(height))
            {
                box.Height = height;
            }
        }
        columns.LayoutUpdated += (_, _) => FitBoundBox();

        void OnMemberChanged(object? sender, PropertyChangedEventArgs e) => UpdateBoundBox();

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
            UpdateBoundBox();
        };
        row.AttachedToVisualTree += (_, _) => UpdateBoundBox();

        row.PointerEntered += (_, _) =>
        {
            hoveredRow = row.DataContext is InstanceMember member ? picker.GetRow(member) : null;
            Show(hoveredRow != null && picker.HasTokensFor(hoveredRow));
            ShowDetach(true);
        };
        row.PointerExited += (_, _) =>
        {
            if (!isMenuOpen)
            {
                Show(false);
            }
            ShowDetach(false);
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
            Icon = item.IconKey != null
                ? Gum.Avalonia.Shell.AvaloniaContextMenus.CreateIcon(item.IconKey, Gum.Avalonia.Shell.AvaloniaContextMenus.DefaultIconSize)
                : item.IsChecked ? GumFluentIcons.Create(FluentIcons.Common.Icon.Checkmark, 14) : null,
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

    /// <summary>A token swatch for a <c>#RRGGBB</c> or <c>#RRGGBBAA</c> value; null when there is none. The Tokens tab shows the same.</summary>
    internal static Border? CreateSwatch(string? swatchColor)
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

    // The bound box's host asks for no size of its own: it is laid over the editor cell, and its margin is set from the
    // editor's layout, so a host that measured its content (or a minimum height) would resize the row it is fitted to
    // and loop the layout.
    private sealed class BoundBoxHostBorder : Border
    {
        protected override Type StyleKeyOverride => typeof(Border);

        protected override Size MeasureOverride(Size availableSize)
        {
            base.MeasureOverride(availableSize);
            return default;
        }
    }

    // Covers the whole value editor with the (opaque) color behind the row, so nothing of the bound editor shows around the box
    // and the cover itself does not show.
    private static Border CreateBoundBoxHost()
    {
        Border host = new BoundBoxHostBorder { IsVisible = false };
        host.Classes.Add(BoundBoxClass);
        void ApplySolidColors() => host.Background = new SolidColorBrush(ColorBehind(host));

        host.AttachedToVisualTree += (_, _) => ApplySolidColors();
        host.ActualThemeVariantChanged += (_, _) => ApplySolidColors();
        return host;
    }

    // The opaque color painted behind control: the window background with every ancestor's background over it. Only what
    // paints counts: a templated control's Background is drawn by a Border or presenter in its template, which is an
    // ancestor too, so counting the control as well would paint it twice. The bound box's own cover is skipped.
    private static Color ColorBehind(Control control)
    {
        Color behind = Flatten(Colors.Black, Resolve(control, "Frb.Brushes.Background") ?? Colors.Black);
        foreach (Visual ancestor in control.GetVisualAncestors().Reverse())
        {
            IBrush? background = ancestor switch
            {
                BoundBoxHostBorder => null,
                Border border => border.Background,
                Panel panel => panel.Background,
                ContentPresenter presenter => presenter.Background,
                _ => null,
            };
            if (background is ISolidColorBrush brush)
            {
                behind = Flatten(behind, Color.FromArgb((byte)(brush.Color.A * brush.Opacity), brush.Color.R, brush.Color.G, brush.Color.B));
            }
        }
        return behind;
    }
    // The box drawn like the editor's own field (its background, border and corner radius), with the token's swatch and name
    // inside and the detach icon at its right end. A null token is the "Mixed" box of a selection bound differently.
    // The token's name reads with the value it resolves to: "body · 18", a read-only check box for a bool, and for a color
    // the swatch, with the hex after the name only when it fits whole.
    private static Border CreateBoundBox(DesignTokenInfo? token, object? value, System.Action openMenu, System.Action remove, out Control detach)
    {
        Grid content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto") };
        bool isColor = token?.Type == "color";
        Border? swatch = CreateSwatch(isColor ? token!.Value : null);
        CheckBox? check = token != null && !isColor && value is bool isChecked
            ? new CheckBox { IsChecked = isChecked, IsHitTestVisible = false, Focusable = false, MinWidth = 0, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center }
            : null;
        Control? lead = (Control?)swatch ?? check;
        if (lead != null)
        {
            lead.Margin = new Thickness(0, 0, 6, 0);
            content.Children.Add(lead);
        }
        string name = token == null ? "Mixed" : token.Path.Substring(token.Path.LastIndexOf('.') + 1);
        TextBlock text = new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(text, 1);
        content.Children.Add(text);
        string? shownValue = token == null || check != null ? null
            : isColor ? token.Value?.ToUpperInvariant()
            : value switch
            {
                null => null,
                float number => number.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
                double number => number.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
                IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.InvariantCulture),
                _ => value.ToString(),
            };
        if (!string.IsNullOrEmpty(shownValue))
        {
            TextBlock valueText = new TextBlock
            {
                Text = "· " + shownValue,
                Margin = new Thickness(5, 0, 0, 0),
                Opacity = 0.75,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };
            valueText.Classes.Add(BoundValueClass);
            Grid.SetColumn(valueText, 2);
            content.Children.Add(valueText);
            if (isColor)
            {
                // The swatch already shows the color; a cut-off hex would only crowd the name.
                valueText.SizeChanged += (_, _) =>
                {
                    if (valueText.IsVisible && valueText.TextLayout.TextLines.Any(line => line.HasCollapsed))
                    {
                        valueText.IsVisible = false;
                    }
                };
            }
        }

        FluentIcons.Avalonia.FluentIcon icon = GumFluentIcons.Create(FluentIcons.Common.Icon.Dismiss, 12);
        icon.WithThemeResource(TextElement.ForegroundProperty, "Frb.Brushes.Foreground");
        Button detachButton = new Button
        {
            Content = icon,
            Padding = new Thickness(4, 0),
            MinHeight = 0,
            MinWidth = 0,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            IsVisible = false,
        };
        detachButton.Classes.Add(DetachClass);
        ToolTip.SetTip(detachButton, "Remove token");
        detachButton.Click += (_, e) =>
        {
            e.Handled = true;
            remove();
        };
        Grid.SetColumn(detachButton, 3);
        content.Children.Add(detachButton);
        detach = detachButton;

        Border box = new Border
        {
            BorderThickness = new Thickness(1),
            Padding = new Thickness(6, 0, 2, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Cursor = new Cursor(StandardCursorType.Hand),
            Child = content,
            Tag = token?.Reference,
        };
        ToolTip.SetTip(box, token == null ? "The selected instances use different tokens" : token.Value ?? token.Reference);
        void ApplySolidColors()
        {
            Color behind = ColorBehind(box);
            Color field = Flatten(behind, Resolve(box, "Frb.Brushes.Field.Background") ?? behind);
            box.Background = new SolidColorBrush(field);
            box.BorderBrush = new SolidColorBrush(field);
            box.CornerRadius = box.TryFindResource("ControlCornerRadius", box.ActualThemeVariant, out object? radius) && radius is CornerRadius r
                ? r
                : new CornerRadius(2);
        }
        box.AttachedToVisualTree += (_, _) => ApplySolidColors();
        box.ActualThemeVariantChanged += (_, _) => ApplySolidColors();
        // The swatch and the x grow with the field, as the editor's own swatch does with the font.
        box.SizeChanged += (_, e) =>
        {
            double inner = Math.Max(10, e.NewSize.Height - 10);
            if (swatch != null)
            {
                swatch.Width = swatch.Height = inner;
            }
            double x = Math.Max(12, Math.Round(e.NewSize.Height * 0.55));
            icon.FontSize = icon.Width = icon.Height = x;
        };
        box.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(box).Properties.IsLeftButtonPressed)
            {
                return;
            }
            e.Handled = true;
            openMenu();
        };
        return box;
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
