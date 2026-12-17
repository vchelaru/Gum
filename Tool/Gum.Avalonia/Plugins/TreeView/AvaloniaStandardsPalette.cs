using Gum.Avalonia.Shell;
using Gum.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaDataUi;
using Gum.Avalonia.Services;
using Gum.Avalonia.Themes;

namespace Gum.Avalonia.Plugins.TreeView;

/// <summary>
/// The Standards chip palette pinned below the element tree when the
/// UseStandardsPalette setting is on. Each chip is a standard type that can be clicked to add it to
/// the current element, dragged onto the tree or canvas, or right-clicked for more. The counterpart
/// of the WPF <c>StandardsPaletteView</c>.
/// </summary>
public sealed class AvaloniaStandardsPalette : Border
{
    private const double TwoColumnMinWidth = 160;

    /// <summary>Below this chip width at the default zoom the name is hidden and only the icon shows; it grows with the base font size.</summary>
    public const double IconOnlyBelowWidth = 64;
    private const double ChipIconSize = 14;
    private const double DragThreshold = 4;

    private static readonly IBrush FallbackBorder = new SolidColorBrush(Color.FromArgb(0xff, 0x45, 0x45, 0x45));
    private static readonly IBrush FallbackPrimary = new SolidColorBrush(Color.Parse("#3e9ece"));
    private static readonly IBrush FallbackFill = new SolidColorBrush(Color.FromArgb(0x26, 0x3e, 0x9e, 0xce));

    private IBrush ChipBorderBrush => ThemeBrushes.Get(this, "Frb.Brushes.Border", FallbackBorder);
    private IBrush PrimaryBrush => ThemeBrushes.Get(this, "Frb.Brushes.Primary", FallbackPrimary);
    private IBrush SelectedFillBrush => ThemeBrushes.Get(this, "Frb.Brushes.Primary.Transparent", FallbackFill);

    private readonly UniformGrid _chipsPanel;
    private readonly Dictionary<string, Border> _chipsByType;
    private readonly List<string> _currentTypeNames;
    private string? _selectedTypeName;

    /// <summary>Called with the standard type when a chip is clicked or "Add to current ..." is chosen on it.</summary>
    public Action<string>? AddToCurrentRequested { get; set; }

    /// <summary>Called with the standard type when "Edit defaults..." is chosen on a chip.</summary>
    public Action<string>? EditDefaultsRequested { get; set; }

    /// <summary>Returns the open Screen/Component name, or null if none is open.</summary>
    public Func<string?>? CurrentElementNameProvider { get; set; }

    /// <summary>Builds an empty palette.</summary>
    public AvaloniaStandardsPalette()
    {
        _chipsByType = new Dictionary<string, Border>();
        _currentTypeNames = new List<string>();
        BorderThickness = new Thickness(0, 1, 0, 0);
        BorderBrush = ChipBorderBrush;
        Padding = new Thickness(4, 6);
        Margin = new Thickness(0, 4, 0, 0);

        WrapPanel header = new WrapPanel { Margin = new Thickness(2, 0, 2, 6) };
        TextBlock title = new TextBlock
        {
            Text = "STANDARDS",
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AvaloniaTreeIcons.FollowBaseFontSize(title, TextBlock.FontSizeProperty, 10.5);
        TextBlock hint = new TextBlock
        {
            Text = "click or drag to add",
            FontStyle = FontStyle.Italic,
            Opacity = 0.6,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AvaloniaTreeIcons.FollowBaseFontSize(hint, TextBlock.FontSizeProperty, 10);
        header.Children.Add(title);
        header.Children.Add(hint);

        _chipsPanel = new UniformGrid { Columns = 2 };
        _chipsPanel.SizeChanged += (_, e) => _chipsPanel.Columns = e.NewSize.Width >= TwoColumnMinWidth * AvaloniaTreeIcons.GetZoomScale(this) ? 2 : 1;

        StackPanel root = new StackPanel();
        root.Children.Add(header);
        root.Children.Add(_chipsPanel);
        Child = root;
    }

    /// <summary>Rebuilds the chips for the given standard types, in display order. Does nothing when they are unchanged.</summary>
    public void RefreshChips(IReadOnlyList<string> standardTypeNames)
    {
        if (standardTypeNames.SequenceEqual(_currentTypeNames))
        {
            return;
        }

        _chipsPanel.Children.Clear();
        _chipsByType.Clear();
        _currentTypeNames.Clear();
        _currentTypeNames.AddRange(standardTypeNames);
        foreach (string typeName in standardTypeNames)
        {
            Border chip = CreateChip(typeName);
            _chipsByType[typeName] = chip;
            _chipsPanel.Children.Add(chip);
        }
        SetSelectedStandardType(_selectedTypeName);
    }

    /// <summary>Highlights the chip being edited, or none when <paramref name="typeName"/> is null.</summary>
    public void SetSelectedStandardType(string? typeName)
    {
        _selectedTypeName = typeName;
        foreach (KeyValuePair<string, Border> pair in _chipsByType)
        {
            ApplySelectionVisual(pair.Value, pair.Key == typeName);
        }
    }

    private void ApplySelectionVisual(Border chip, bool isSelected)
    {
        chip.BorderBrush = isSelected ? PrimaryBrush : ChipBorderBrush;
        chip.Background = isSelected ? SelectedFillBrush : Brushes.Transparent;
    }

    private Border CreateChip(string typeName)
    {
        // The icon and the text both follow the base font size.
        // The name takes what is left beside the icon, trimmed rather than drawn past the chip's edge
        // (#4694), and goes altogether once the chip is too narrow to show more than the icon.
        Grid content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        if (AvaloniaTreeIcons.CreateIcon(typeName + ".png", ChipIconSize) is { } icon)
        {
            icon.Margin = new Thickness(0, 0, 6, 0);
            content.Children.Add(icon);
        }
        TextBlock name = new TextBlock
        {
            Text = typeName,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        AvaloniaTreeIcons.FollowBaseFontSize(name, TextBlock.FontSizeProperty, 12);
        Grid.SetColumn(name, 1);
        content.Children.Add(name);

        Border chip = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 5),
            Margin = new Thickness(2),
            Background = Brushes.Transparent,
            BorderBrush = ChipBorderBrush,
            ClipToBounds = true,
            Child = content,
        };
        chip.SizeChanged += (_, e) => name.IsVisible = e.NewSize.Width >= IconOnlyBelowWidth * AvaloniaTreeIcons.GetZoomScale(this);
        ToolTip.SetTip(chip, $"Click to add a {typeName} to the current Screen/Component (inside the selected container, if any).\nDrag onto a Screen/Component or the canvas to add it there.\nRight-click for more options.");
        chip.PointerEntered += (_, _) => chip.BorderBrush = PrimaryBrush;
        chip.PointerExited += (_, _) => ApplySelectionVisual(chip, _selectedTypeName == typeName);
        chip.ContextMenu = CreateChipContextMenu(typeName);
        WireDrag(chip, typeName);
        return chip;
    }

    private void WireDrag(Border chip, string typeName)
    {
        Point startPoint = default;
        bool pressed = false;
        PointerPressedEventArgs? pressEvent = null;

        chip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(chip).Properties.IsLeftButtonPressed)
            {
                return;
            }
            pressed = true;
            pressEvent = e;
            startPoint = e.GetPosition(null);
        };
        // A left release that no drag took is a click: it adds an instance of this standard at the
        // add destination, as "Add to ..." does. Starting a drag clears pressed, so the release that
        // ends one adds nothing, and with no Screen/Component open the click is ignored, as that
        // menu item is disabled then.
        chip.PointerReleased += (_, e) =>
        {
            bool isClick = pressed && e.InitialPressMouseButton == MouseButton.Left
                && new Rect(chip.Bounds.Size).Contains(e.GetPosition(chip));
            pressed = false;
            if (isClick)
            {
                if (CurrentElementNameProvider?.Invoke() != null)
                {
                    AddToCurrentRequested?.Invoke(typeName);
                }
                e.Handled = true;
            }
        };
        chip.PointerCaptureLost += (_, _) => pressed = false;
        chip.PointerMoved += async (_, e) =>
        {
            if (!pressed || !e.GetCurrentPoint(chip).Properties.IsLeftButtonPressed)
            {
                return;
            }
            Point current = e.GetPosition(null);
            if (Math.Abs(current.X - startPoint.X) < DragThreshold && Math.Abs(current.Y - startPoint.Y) < DragThreshold)
            {
                return;
            }

            pressed = false;
            chip.Background = SelectedFillBrush;
            try
            {
                DataTransfer data = new DataTransfer();
                data.Add(DataTransferItem.Create(AvaloniaDragFormats.StandardElementName, typeName));
                await AvaloniaDragSource.Start(pressEvent!, data, DragDropEffects.Copy);
            }
            catch (Exception)
            {
                // A failed or cancelled drag must never destabilize the tool.
            }
            finally
            {
                ApplySelectionVisual(chip, _selectedTypeName == typeName);
            }
        };
    }

    private ContextMenu CreateChipContextMenu(string typeName)
    {
        MenuItem addToCurrent = new MenuItem { Icon = AvaloniaContextMenus.CreateIcon(ContextMenuIconKeys.Add, AvaloniaContextMenus.DefaultIconSize) };
        addToCurrent.Click += (_, _) => MenuItemActions.InvokeAfterClose(() => AddToCurrentRequested?.Invoke(typeName));
        MenuItem editDefaults = new MenuItem { Header = "Edit defaults...", Icon = AvaloniaContextMenus.CreateIcon(ContextMenuIconKeys.EditDefaults, AvaloniaContextMenus.DefaultIconSize) };
        editDefaults.Click += (_, _) => MenuItemActions.InvokeAfterClose(() => EditDefaultsRequested?.Invoke(typeName));

        ContextMenu menu = new ContextMenu();
        // The open element changes over the palette's lifetime, so resolve the label on each open.
        menu.Opening += (_, _) =>
        {
            string? currentElementName = CurrentElementNameProvider?.Invoke();
            addToCurrent.IsEnabled = currentElementName != null;
            addToCurrent.Header = currentElementName != null ? $"Add to \"{currentElementName}\"" : "Add to current element";
        };
        menu.Items.Add(addToCurrent);
        menu.Items.Add(new Separator());
        menu.Items.Add(editDefaults);
        return menu;
    }
}
