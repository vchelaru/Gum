using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.Avalonia.Themes;
using Gum.Plugins.InternalPlugins.DesignTokens;

namespace Gum.Avalonia.Plugins.DesignTokens;

/// <summary>
/// The Tokens tab (#9018): a toolbar (file picker with two or more files, Open in Editor), a Name / Value / Description
/// table grouped by top-level group, and the empty state with New token file. Binds <see cref="TokensTabViewModel"/>.
/// </summary>
public sealed class TokensTabView : Grid
{
    private const string Columns = "170,260,*";

    /// <summary>Builds the view.</summary>
    public TokensTabView()
    {
        Children.Add(CreateTable());
        Children.Add(CreateEmptyState());
    }

    private static Control CreateTable()
    {
        DockPanel table = new DockPanel();
        table.Bind(IsVisibleProperty, new Binding(nameof(TokensTabViewModel.IsTableVisible)));

        DockPanel toolbar = new DockPanel { Margin = new Thickness(4, 2), LastChildFill = false };
        ComboBox files = new ComboBox { MinWidth = 220, VerticalAlignment = VerticalAlignment.Center };
        files.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(TokensTabViewModel.Files)));
        files.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(TokensTabViewModel.SelectedFile)) { Mode = BindingMode.TwoWay });
        files.Bind(IsVisibleProperty, new Binding(nameof(TokensTabViewModel.IsFilePickerVisible)));
        files.ItemTemplate = new FuncDataTemplate<DesignTokenFileItem>((file, _) => new TextBlock { Text = file?.DisplayName });
        DockPanel.SetDock(files, Dock.Left);
        toolbar.Children.Add(files);

        Button openInEditor = new Button { Content = "Open in Editor", Padding = new Thickness(8, 1), VerticalAlignment = VerticalAlignment.Center };
        openInEditor.Bind(Button.CommandProperty, new Binding(nameof(TokensTabViewModel.OpenInEditorCommand)));
        DockPanel.SetDock(openInEditor, Dock.Right);
        toolbar.Children.Add(openInEditor);
        DockPanel.SetDock(toolbar, Dock.Top);
        table.Children.Add(toolbar);

        TextBlock error = new TextBlock { Margin = new Thickness(8, 2), TextWrapping = TextWrapping.Wrap }
            .WithThemeResource(TextBlock.ForegroundProperty, "Frb.Brushes.Error");
        error.Bind(TextBlock.TextProperty, new Binding(nameof(TokensTabViewModel.FileError)));
        error.Bind(IsVisibleProperty, new Binding(nameof(TokensTabViewModel.HasFileError)));
        DockPanel.SetDock(error, Dock.Top);
        table.Children.Add(error);

        Grid header = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), Margin = new Thickness(4, 2, 4, 2) };
        header.Children.Add(HeaderCell("Name", 0));
        header.Children.Add(HeaderCell("Value", 1));
        header.Children.Add(HeaderCell("Description", 2));
        DockPanel.SetDock(header, Dock.Top);
        table.Children.Add(header);

        ListBox rows = new ListBox { Background = Brushes.Transparent };
        rows.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(TokensTabViewModel.Rows)));
        rows.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(TokensTabViewModel.SelectedRow)) { Mode = BindingMode.TwoWay });
        rows.ItemTemplate = new FuncDataTemplate<DesignTokenTableRow>((row, _) => row == null ? new Panel() : WithSeparator(CreateRow(row)));
        table.Children.Add(rows);
        return table;
    }

    private static TextBlock HeaderCell(string text, int column)
    {
        TextBlock cell = new TextBlock { Text = text, Opacity = 0.6, Margin = new Thickness(4, 0) };
        Grid.SetColumn(cell, column);
        return cell;
    }

    // A line under each row, as the Variables tab draws between its rows, so the eye can follow a row across the columns.
    private static Border WithSeparator(Control content) => new Border
    {
        Padding = new Thickness(0, 1),
        BorderThickness = new Thickness(0, 0, 0, 1),
        Child = content,
    }.WithThemeResource(Border.BorderBrushProperty, "Frb.Brushes.Contrast.Subtle");

    // Rows are records rebuilt on each refresh, so a row's controls are made from its values once.
    private static Control CreateRow(DesignTokenTableRow row)
    {
        if (row.IsGroup)
        {
            StackPanel group = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            group.Children.Add(new TextBlock { Text = row.Name, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            if (row.Type != null)
            {
                group.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(6, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock { Text = row.Type, Opacity = 0.7, FontSize = 11 },
                }.WithThemeResource(Border.BackgroundProperty, "Frb.Brushes.Field.Background"));
            }
            return group;
        }

        Grid cells = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns) };
        cells.Children.Add(new TextBlock { Text = row.Name, Margin = new Thickness(16, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });

        StackPanel value = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(4, 0) };
        Border? swatch = DesignTokenChip.CreateSwatch(row.SwatchColor);
        if (swatch != null)
        {
            value.Children.Add(swatch);
        }
        value.Children.Add(new TextBlock { Text = row.Value ?? string.Empty, VerticalAlignment = VerticalAlignment.Center });
        Grid.SetColumn(value, 1);
        cells.Children.Add(value);

        TextBlock description = new TextBlock
        {
            Text = row.Description ?? string.Empty,
            Margin = new Thickness(4, 0),
            Opacity = 0.8,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(description, 2);
        cells.Children.Add(description);
        return cells;
    }

    private static Control CreateEmptyState()
    {
        StackPanel empty = new StackPanel
        {
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12),
        };
        empty.Bind(IsVisibleProperty, new Binding(nameof(TokensTabViewModel.IsEmptyStateVisible)));
        empty.Children.Add(new TextBlock { Text = "This project has no design token file", FontSize = 14, HorizontalAlignment = HorizontalAlignment.Center });
        TextBlock message = new TextBlock { Opacity = 0.7, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        message.Bind(TextBlock.TextProperty, new Binding(nameof(TokensTabViewModel.EmptyStateMessage)));
        empty.Children.Add(message);

        Button create = new Button { Content = "New token file", HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(10, 2) };
        create.Bind(Button.CommandProperty, new Binding(nameof(TokensTabViewModel.NewTokenFileCommand)));
        create.Bind(IsVisibleProperty, new Binding(nameof(TokensTabViewModel.CanCreateTokenFile)));
        empty.Children.Add(create);

        TextBlock hint = new TextBlock
        {
            Text = "Creates Design.tokens.json beside the .gumx, alias Design. Right-click any variable and pick Save as Token to add the first token.",
            FontSize = 11,
            Opacity = 0.6,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
        };
        hint.Bind(IsVisibleProperty, new Binding(nameof(TokensTabViewModel.CanCreateTokenFile)));
        empty.Children.Add(hint);
        return empty;
    }
}
