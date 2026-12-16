using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaDataUi;
using AvaloniaDataUi.Controls;
using FluentIcons.Avalonia;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Avalonia.Plugins.TreeView;
using Gum.Avalonia.Themes;
using WpfDataUi;
using WpfDataUi.DataTypes;

namespace Gum.Avalonia.Plugins.VariableGrid;

/// <summary>
/// The Variables tab's row frame, as the WPF head's <c>InstanceMember.DefaultColumnTemplate</c>: a
/// separator under each row, and a narrow column that shows the BoxEdit icon when the row's value is
/// set rather than inherited. The icon is the WPF grid's cue for a set value, in place of a
/// default-value tint.
/// </summary>
internal static class VariableGridRows
{
    private static readonly IMultiValueConverter MarkerToolTip = new FuncMultiValueConverter<object?, string?>(
        values => SetMarkerToolTip.For(values.FirstOrDefault() as InstanceMember));

    private static readonly IValueConverter DefaultToOpacity = new FuncValueConverter<bool, double>(isDefault => isDefault ? 0 : 1);

    /// <summary>
    /// Variables that share a row: numeric text fields read, and tabbed, as a horizontal and vertical pair. The nullable
    /// Min and Max sizes stay single rows, since each carries an "Is Null" check box; toggle, check box and angle rows
    /// (units, origins, alignments, flips, arc angles) stay single, since their editors need the width.
    /// </summary>
    public static readonly RowPair[] Pairs =
    {
        new RowPair("X", "Y"),
        new RowPair("Width", "Height"),
        new RowPair("TextureLeft", "TextureTop"),
        new RowPair("TextureWidth", "TextureHeight"),
        new RowPair("TextureWidthScale", "TextureHeightScale"),
        new RowPair("GradientX1", "GradientY1"),
        new RowPair("GradientX2", "GradientY2"),
        new RowPair("DropshadowOffsetX", "DropshadowOffsetY"),
        new RowPair("AutoGridHorizontalCells", "AutoGridVerticalCells"),
        new RowPair("StrokeDashLength", "StrokeGapLength"),
    };

    // The WPF IconInline size: 1.25 times the base font.
    private static readonly IValueConverter IconSize = GumChromeStyles.ScaleFontSize(1.25);

    // A thin bar at the row's left edge in the color of the first colored category that sets the variable.
    // Its width is reserved on every row so labels stay aligned.
    private static Control CreateCategoryBar()
    {
        Border bar = new Border { Margin = new Thickness(0, -1, 2, -1) };
        Border fill = new Border { CornerRadius = new CornerRadius(1) };
        bar.Child = fill;
        AvaloniaTreeIcons.FollowBaseFontSize(bar, Layoutable.MinWidthProperty, 12);
        AvaloniaTreeIcons.FollowBaseFontSize(fill, Layoutable.WidthProperty, 5);
        fill.HorizontalAlignment = HorizontalAlignment.Left;
        CategoryColorBrushes.Follow(bar, fill, Border.BackgroundProperty, nameof(InstanceMember.MarkerColorName),
            context => (context as InstanceMember)?.MarkerColorName);
        return bar;
    }

    /// <summary>
    /// Frames <paramref name="editor"/>, a row of the grid whose DataContext is its member. With a
    /// <paramref name="tokenPicker"/>, hovering the row shows the design token chip over the marker.
    /// </summary>
    public static Control Frame(Control editor, IDesignTokenPicker? tokenPicker = null, VariableRowHighlight? highlight = null)
    {
        FluentIcon setMarker = GumFluentIcons.Create(FluentIcons.Common.Icon.BoxEdit, new Binding(nameof(Window.FontSize))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(Window) },
            Converter = IconSize,
        });
        setMarker.VerticalAlignment = VerticalAlignment.Center;
        // Hidden rather than collapsed, so the column keeps its width on default rows.
        setMarker.Bind(Visual.OpacityProperty, new Binding(nameof(InstanceMember.IsDefault)) { Converter = DefaultToOpacity });

        Border markerCell = new Border
        {
            Margin = new Thickness(0, -1),
            Padding = new Thickness(2, 0, 4, 0),
            BorderThickness = new Thickness(0, 0, 1, 0),
            Child = setMarker,
            // Hit-testable across the whole cell, not only the glyph, for the tooltip and the row menu.
            Background = Brushes.Transparent,
        }.WithThemeResource(Border.BorderBrushProperty, "Frb.Brushes.Contrast.Subtle");
        markerCell.Bind(ToolTip.TipProperty, new MultiBinding
        {
            Bindings = { new Binding(), new Binding(nameof(InstanceMember.IsDefault)) },
            Converter = MarkerToolTip,
        });

        Border editorCell = new Border { Margin = new Thickness(0, 0, 6, 0), Child = editor };
        Grid.SetColumn(editorCell, 2);

        Grid columns = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*") };
        Grid.SetColumn(markerCell, 1);
        // The marker cell stays the first child (a test and the head read it so); the bar is column 0 by position.
        columns.Children.Add(markerCell);
        columns.Children.Add(editorCell);
        columns.Children.Add(CreateCategoryBar());

        Border row = new Border
        {
            // A pixel above and below the 22px field: the WPF row height.
            Padding = new Thickness(0, 1),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Child = columns,
        }.WithThemeResource(Border.BorderBrushProperty, "Frb.Brushes.Contrast.Subtle");
        // The editor carries the row's menu; the frame around it (marker, category bar, separators) offers the same one.
        row.Background = Brushes.Transparent;
        DataUiContextMenus.Attach(row, () => (editor as SingleDataUiContainer)?.Displayer as IDataUi ?? editor as IDataUi);
        if (tokenPicker != null)
        {
            DesignTokenChip.Attach(row, columns, markerColumn: 1, setMarker, tokenPicker);
        }
        if (highlight != null)
        {
            highlight.Attach(row);
        }
        return row;
    }
}
