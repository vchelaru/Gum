using System;
using Gum.Avalonia.Shell;
using Gum.ViewModels;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Gum.Avalonia.Plugins.VariableGrid;
using Gum.Avalonia.Services;
using Gum.Avalonia.Themes;
using Gum.Plugins.InternalPlugins.DesignTokens;

namespace Gum.Avalonia.Plugins.DesignTokens;

/// <summary>
/// The Tokens tab (#9018): a toolbar (file picker with two or more files, Open in Editor), a Name / Value / Description
/// table grouped by top-level group whose values and descriptions are edited in place, and the empty state with New
/// token file. Ctrl+Z and Ctrl+Y step the shown file's history while focus is inside. Binds <see cref="TokensTabViewModel"/>.
/// </summary>
public sealed class TokensTabView : Grid
{
    private const string Columns = "150,250,70,*";

    /// <summary>Builds the view.</summary>
    public TokensTabView()
    {
        Children.Add(CreateTable());
        Children.Add(CreateEmptyState());
    }

    private TokensTabViewModel? ViewModel => DataContext as TokensTabViewModel;

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        // Ctrl+Z and Ctrl+Y step the shown file's history while focus is in the tab (#9018).
        UndoScope.SetTarget(this, ViewModel);
        if (_subscribed != null)
        {
            _subscribed.PropertyChanged -= HandleViewModelPropertyChanged;
        }
        _subscribed = ViewModel;
        if (_subscribed != null)
        {
            _subscribed.PropertyChanged += HandleViewModelPropertyChanged;
        }
    }

    private TokensTabViewModel? _subscribed;

    // Open typography values belong to the file shown; another file (or project) starts with them closed.
    private void HandleViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(TokensTabViewModel.SelectedFile) && _subscribed?.SelectedFile is { } file && file.FullPath != _expandedFile)
        {
            _expandedTypography.Clear();
            _expandedFile = file.FullPath;
        }
    }

    private Control CreateTable()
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

        // + Token: the type first, then the name, into the type's group (proposal-v3).
        Button addToken = new Button { Content = "+ Token", Padding = new Thickness(8, 1), Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        ContextMenu addMenu = new ContextMenu
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            PlacementTarget = addToken,
            ItemsSource = TokensTabViewModel.AddableTypes.Select(item =>
            {
                MenuItem menuItem = new MenuItem { Header = item.Header, Icon = Icon(item.IconKey) };
                menuItem.Click += (_, _) => ViewModel?.AddToken(item.Type);
                return menuItem;
            }).ToList(),
        };
        addToken.ContextMenu = addMenu;
        addToken.Click += (_, _) => addMenu.Open(addToken);
        DockPanel.SetDock(addToken, Dock.Left);
        toolbar.Children.Add(addToken);
        toolbar.Children.Add(CreateFilterBox());

        Button openInEditor = new Button { Content = "Open in Editor", Padding = new Thickness(8, 1), VerticalAlignment = VerticalAlignment.Center };
        openInEditor.Bind(Button.CommandProperty, new Binding(nameof(TokensTabViewModel.OpenInEditorCommand)));
        DockPanel.SetDock(openInEditor, Dock.Right);
        toolbar.Children.Add(openInEditor);
        Button addFile = new Button { Content = "Add existing file", Padding = new Thickness(8, 1), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
        addFile.Bind(Button.CommandProperty, new Binding(nameof(TokensTabViewModel.AddExistingTokenFileCommand)));
        DockPanel.SetDock(addFile, Dock.Right);
        toolbar.Children.Add(addFile);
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
        header.Children.Add(HeaderCell("Used by", 2));
        header.Children.Add(HeaderCell("Description", 3));
        DockPanel.SetDock(header, Dock.Top);
        table.Children.Add(header);

        ListBox rows = new ListBox { Background = Brushes.Transparent };
        // The item container draws no fill: each row draws its selection on its own line (RowSelection in CreateRow).
        foreach (string[] states in new[] { new string[0], [":pointerover"], [":pressed"], [":selected"],
            [":selected", ":pointerover"], [":selected", ":pressed"], [":selected", ":focus"] })
        {
            rows.Styles.Add(new Style(selector => states.Aggregate(selector!.OfType<ListBoxItem>(), (item, state) => item.Class(state))
                .Template().OfType<ContentPresenter>())
            {
                Setters = { new Setter(ContentPresenter.BackgroundProperty, Brushes.Transparent) },
            });
        }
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
    private Control CreateRow(DesignTokenTableRow row)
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

        // Transparent, so a right-click anywhere on the row opens its menu.
        Grid cells = new Grid { ColumnDefinitions = new ColumnDefinitions(Columns), Background = Brushes.Transparent };
        // The selection wash covers the token's own line only, so an open typography editor sits on the plain background.
        Border selection = new Border { Name = "RowSelection", IsHitTestVisible = false }
            .WithThemeResource(Border.BackgroundProperty, "Frb.Brushes.Primary.Transparent");
        selection.Bind(IsVisibleProperty, new Binding(nameof(ListBoxItem.IsSelected))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(ListBoxItem) },
        });
        Grid.SetColumnSpan(selection, Columns.Split(',').Length);
        cells.Children.Add(selection);
        cells.Children.Add(new TextBlock { Text = row.Name, Margin = new Thickness(16, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center });

        DockPanel value = new DockPanel { Margin = new Thickness(4, 0) };
        Control? swatch = row.IsEditable && row.Type == "color" ? CreateColorPickerButton(row) : DesignTokenChip.CreateSwatch(row.SwatchColor);
        if (swatch != null)
        {
            swatch.Margin = new Thickness(0, 0, 6, 0);
            DockPanel.SetDock(swatch, Dock.Left);
            value.Children.Add(swatch);
        }
        value.Children.Add(CreateValueEditor(row));
        Grid.SetColumn(value, 1);
        cells.Children.Add(value);

        TextBlock usedBy = new TextBlock { Name = "UsedBy", Text = row.UsedBy.ToString(), Margin = new Thickness(4, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = row.UsedBy == 0 ? 0.5 : 1 };
        Grid.SetColumn(usedBy, 2);
        cells.Children.Add(usedBy);
        cells.ContextMenu = CreateRowMenu(row);

        TextBox description = CreateTextEditor(row.Description ?? string.Empty, text => ViewModel?.TrySetDescription(row, text));
        description.PlaceholderText = "Add a description";
        description.Opacity = 0.85;
        description.Margin = new Thickness(4, 0);
        Grid.SetColumn(description, 3);
        cells.Children.Add(description);

        cells.RowDefinitions = new RowDefinitions("Auto,Auto,Auto");
        // A refused typography value opens the editor, so the kept text shows beside its reason.
        if (row.IsTypographyEditor && (_expandedTypography.Contains(row.Path) || row.RefusedField != null))
        {
            Control fields = CreateTypographyFields(row);
            Grid.SetRow(fields, 1);
            Grid.SetColumn(fields, 1);
            Grid.SetColumnSpan(fields, 3);
            cells.Children.Add(fields);
        }
        if (row.HasError && !(row.IsTypographyEditor && row.RefusedField != null))
        {
            TextBlock error = CreateRowError(row.Error!);
            Grid.SetRow(error, 2);
            Grid.SetColumn(error, 1);
            Grid.SetColumnSpan(error, 3);
            cells.Children.Add(error);
        }
        return cells;
    }

    private static TextBlock CreateRowError(string message) =>
        new TextBlock { Name = "RowError", Text = message, Margin = new Thickness(4, 2, 4, 0), FontSize = 11, TextWrapping = TextWrapping.Wrap }
            .WithThemeResource(TextBlock.ForegroundProperty, "Frb.Brushes.Error");

    // The typography tokens whose values are open. Rows are rebuilt on every refresh, so the view keeps this, not the row.
    private readonly System.Collections.Generic.HashSet<string> _expandedTypography = new();
    private string? _expandedFile;

    // The values Gum applies to a Text, one labeled box each; Bold is a check box. Each commit writes only its value.
    private Control CreateTypographyFields(DesignTokenTableRow row)
    {
        DesignTokenTypographyFields values = row.Typography!;
        Grid fields = new Grid { ColumnDefinitions = new ColumnDefinitions("120,220"), Margin = new Thickness(18, 2, 4, 2), HorizontalAlignment = HorizontalAlignment.Left };
        (DesignTokenTypographyField Field, string? Text)[] items =
        {
            (DesignTokenTypographyField.Font, values.Font),
            (DesignTokenTypographyField.Size, values.Size),
            (DesignTokenTypographyField.Bold, null),
            (DesignTokenTypographyField.LetterSpacing, values.LetterSpacing),
            (DesignTokenTypographyField.LineHeight, values.LineHeight),
        };
        int gridRow = 0;
        for (int i = 0; i < items.Length; i++)
        {
            (DesignTokenTypographyField field, string? text) = items[i];
            fields.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            string unit = field is DesignTokenTypographyField.Size or DesignTokenTypographyField.LetterSpacing ? " (px)" : string.Empty;
            TextBlock label = new TextBlock { Text = TokensTabViewModel.FieldLabel(field) + unit, Opacity = 0.7, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(label, gridRow);
            fields.Children.Add(label);
            Control editor;
            if (field == DesignTokenTypographyField.Bold)
            {
                CheckBox check = new CheckBox { IsChecked = values.IsBold, MinHeight = 0, VerticalAlignment = VerticalAlignment.Center };
                check.IsCheckedChanged += (_, _) => ViewModel?.TrySetTypography(row, field, check.IsChecked == true ? "true" : "false");
                editor = check;
            }
            else
            {
                string? refused = row.RefusedField == field ? row.RefusedText : null;
                editor = CreateTextEditor(text ?? string.Empty, typed => ViewModel?.TrySetTypography(row, field, typed), refused);
            }
            editor.Margin = new Thickness(0, 1);
            Grid.SetRow(editor, gridRow);
            Grid.SetColumn(editor, 1);
            fields.Children.Add(editor);
            gridRow++;
            // A refused value's reason sits under its own box.
            if (row.HasError && row.RefusedField == field)
            {
                fields.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                TextBlock error = CreateRowError(row.Error!);
                Grid.SetRow(error, gridRow);
                Grid.SetColumn(error, 1);
                fields.Children.Add(error);
                gridRow++;
            }
        }
        return fields;
    }

    // Set alias lists the file's other tokens of the row's type, read when the menu opens; an alias row adds Use a value
    // instead, which writes the value the alias gives now.
    // As the Variables tab's filter box (VariablesTabView): a search icon, then the box with a clear button in one cell;
    // Escape clears it.
    private Control CreateFilterBox()
    {
        TextBox box = new TextBox { PlaceholderText = "Filter tokens", Width = 200, Padding = new Thickness(4, 2, 24, 2), VerticalAlignment = VerticalAlignment.Center };
        box.Bind(TextBox.TextProperty, new Binding(nameof(TokensTabViewModel.FilterText)) { Mode = BindingMode.TwoWay });
        ToolTip.SetTip(box, "Show only tokens whose group or name contains this text. Escape clears it.");
        box.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape && !string.IsNullOrEmpty(box.Text))
            {
                box.Text = string.Empty;
                e.Handled = true;
            }
        }, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Button clear = new Button
        {
            Content = GumFluentIcons.Create(FluentIcons.Common.Icon.Dismiss, 12),
            Padding = new Thickness(4, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Classes = { GumChromeStyles.IconButtonClass },
        };
        ToolTip.SetTip(clear, "Clear filter");
        clear.Bind(IsVisibleProperty, new Binding(nameof(TokensTabViewModel.FilterText)) { Converter = StringConverters.IsNotNullOrEmpty });
        clear.Click += (_, _) =>
        {
            box.Text = string.Empty;
            box.Focus();
        };
        Grid cell = new Grid();
        cell.Children.Add(box);
        cell.Children.Add(clear);
        StackPanel filter = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        FluentIcons.Avalonia.FluentIcon icon = GumFluentIcons.Create(FluentIcons.Common.Icon.Search, 16);
        icon.Margin = new Thickness(0, 0, 4, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        filter.Children.Add(icon);
        filter.Children.Add(cell);
        DockPanel.SetDock(filter, Dock.Left);
        return filter;
    }

    private static Control? Icon(string key) => AvaloniaContextMenus.CreateIcon(key, AvaloniaContextMenus.DefaultIconSize);

    private ContextMenu CreateRowMenu(DesignTokenTableRow row)
    {
        MenuItem setAlias = new MenuItem { Header = "Set alias", Icon = Icon(ContextMenuIconKeys.SetAlias) };
        MenuItem useValue = new MenuItem { Header = "Use a value instead", IsVisible = row.IsAlias, Icon = Icon(ContextMenuIconKeys.RemoveAlias) };
        useValue.Click += (_, _) => ViewModel?.ClearAlias(row);
        MenuItem rename = new MenuItem { Header = "Rename", Icon = Icon(ContextMenuIconKeys.Rename) };
        rename.Click += (_, _) => ViewModel?.RenameToken(row);
        MenuItem duplicate = new MenuItem { Header = "Duplicate", Icon = Icon(ContextMenuIconKeys.Duplicate) };
        duplicate.Click += (_, _) => ViewModel?.DuplicateToken(row);
        MenuItem move = new MenuItem { Header = "Move to group", Icon = Icon(ContextMenuIconKeys.MoveToGroup) };
        MenuItem usages = new MenuItem { Header = "Show usages", Icon = Icon(ContextMenuIconKeys.ShowUsages) };
        MenuItem delete = new MenuItem { Header = "Delete", Icon = Icon(ContextMenuIconKeys.Delete) };
        delete.Click += (_, _) => ViewModel?.DeleteToken(row);
        ContextMenu menu = new ContextMenu
        {
            ItemsSource = row.IsAlias ? new[] { setAlias, useValue, rename, duplicate, move, usages, delete } : new[] { setAlias, rename, duplicate, move, usages, delete },
        };
        // Opened, not Opening: a menu opened from code raises no Opening.
        menu.Opened += (_, _) =>
        {
            System.Collections.Generic.List<MenuItem> groups = (ViewModel?.MoveTargets(row) ?? Array.Empty<string>())
                .Select(path =>
                {
                    MenuItem group = new MenuItem { Header = path, Icon = Icon(ContextMenuIconKeys.MoveToGroup) };
                    group.Click += (_, _) => ViewModel?.TryMove(row, path);
                    return group;
                })
                .ToList();
            move.ItemsSource = groups;
            move.IsEnabled = groups.Count > 0;
            System.Collections.Generic.List<MenuItem> targets = (ViewModel?.AliasCandidates(row) ?? Array.Empty<string>())
                .Select(path =>
                {
                    MenuItem target = new MenuItem { Header = path, Icon = DesignTokenChip.CreateSwatch(ViewModel!.SwatchColorOf(path)) };
                    target.Click += (_, _) => ViewModel?.SetAlias(row, path);
                    return target;
                })
                .ToList();
            setAlias.ItemsSource = targets;
            setAlias.IsEnabled = targets.Count > 0;
            // Each row that reads the token; clicking one selects it and focuses its Variables row, as a Set by link does.
            System.Collections.Generic.List<MenuItem> rowsUsing = (ViewModel?.Usages(row) ?? Array.Empty<Gum.ProjectServices.DesignTokenUsage>())
                .Select(usage =>
                {
                    MenuItem item = new MenuItem { Header = usage.Describe() };
                    item.Click += (_, _) => ViewModel?.ShowUsage(usage);
                    return item;
                })
                .ToList();
            usages.ItemsSource = rowsUsing;
            usages.IsEnabled = rowsUsing.Count > 0;
        };
        return menu;
    }

    // The color row's swatch opens the Variables tab's compact picker. As in the Variables tab's ColorDisplay, each drag step
    // is an intermediate write, so the canvas previews it, and a full commit follows; here it is when the picker closes,
    // so a whole pick is one step of the file's history. The token's alpha is kept, as the picker edits red, green and blue.
    private Button CreateColorPickerButton(DesignTokenTableRow row)
    {
        Color original = ParseTokenColor(row.Value);
        Border swatch = new Border
        {
            Width = 16,
            Height = 14,
            CornerRadius = new CornerRadius(2),
            BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(original),
        }.WithThemeResource(Border.BorderBrushProperty, "Frb.Brushes.Contrast.Subtle");
        CompactColorPicker picker = new CompactColorPicker { Color = Color.FromRgb(original.R, original.G, original.B) };
        string alpha = original.A == 255 ? string.Empty : original.A.ToString("X2");
        string Hex(Color color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}{alpha}";
        picker.ColorChanged += (_, color) =>
        {
            swatch.Background = new SolidColorBrush(Color.FromArgb(original.A, color.R, color.G, color.B));
            ViewModel?.TrySetValue(row, Hex(color), WpfDataUi.DataTypes.SetPropertyCommitType.Intermediate);
        };
        Flyout flyout = new Flyout { Content = picker };
        flyout.Opening += (_, _) => picker.OriginalColor = picker.Color;
        flyout.Closed += (_, _) => ViewModel?.CommitPreview(row, Hex(picker.Color));
        Button button = new Button { Content = swatch, Padding = new Thickness(1), VerticalAlignment = VerticalAlignment.Center, Flyout = flyout };
        ToolTip.SetTip(button, "Pick a color");
        return button;
    }

    // A row's #RRGGBB or #RRGGBBAA value.
    private static Color ParseTokenColor(string? value)
    {
        string hex = value?.TrimStart('#') ?? string.Empty;
        if ((hex.Length != 6 && hex.Length != 8) || !uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out uint packed))
        {
            return Colors.Black;
        }
        uint rgba = hex.Length == 6 ? (packed << 8) | 0xFF : packed;
        return Color.FromArgb((byte)(rgba & 0xFF), (byte)(rgba >> 24), (byte)((rgba >> 16) & 0xFF), (byte)((rgba >> 8) & 0xFF));
    }

    // A color (hex), number or string is a text box, a boolean a check box; an alias or another type shows its value.
    private Control CreateValueEditor(DesignTokenTableRow row)
    {
        if (row.IsBooleanEditor)
        {
            CheckBox check = new CheckBox { IsChecked = row.Value == "true", VerticalAlignment = VerticalAlignment.Center, MinHeight = 0 };
            check.IsCheckedChanged += (_, _) => ViewModel?.TrySetValue(row, check.IsChecked == true ? "true" : "false");
            return check;
        }
        if (row.IsTextEditor)
        {
            return CreateTextEditor(row.Value ?? string.Empty, text => ViewModel?.TrySetValue(row, text), row.RefusedField == null ? row.RefusedText : null);
        }
        if (row.IsAlias)
        {
            return new TextBlock { Text = "→ " + row.AliasTarget, VerticalAlignment = VerticalAlignment.Center }
                .WithThemeResource(TextBlock.ForegroundProperty, "Frb.Brushes.Primary");
        }
        if (row.IsTypographyEditor)
        {
            DockPanel summary = new DockPanel();
            // A Button, not a ToggleButton: the flat style is for Button, and a checked toggle draws the Primary fill.
            Button expander = new Button
            {
                Name = "TypographyExpander",
                Content = _expandedTypography.Contains(row.Path) ? "▾" : "▸",
                Padding = new Thickness(4, 0),
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            expander.Classes.Add(GumChromeStyles.FlatButtonClass);
            expander.Click += (_, _) =>
            {
                if (!_expandedTypography.Remove(row.Path))
                {
                    _expandedTypography.Add(row.Path);
                }
                ViewModel?.Refresh();
            };
            DockPanel.SetDock(expander, Dock.Left);
            summary.Children.Add(expander);
            summary.Children.Add(new TextBlock { Text = row.Value ?? string.Empty, VerticalAlignment = VerticalAlignment.Center });
            return summary;
        }
        return new TextBlock { Text = row.Value ?? string.Empty, VerticalAlignment = VerticalAlignment.Center };
    }

    // Commits on Enter or when focus leaves, only when the text changed; Escape puts the shown text back. While the text
    // differs from the shown value, Ctrl+Z and Ctrl+Y are the box's own, so they revert typing, not a file step.
    // A refused edit's text starts in the box (#9018), so it can be fixed in place; Escape puts the file's value back.
    private static TextBox CreateTextEditor(string text, Action<string> commit, string? refusedText = null)
    {
        TextBox box = new TextBox
        {
            Text = refusedText ?? text,
            MinHeight = 0,
            Padding = new Thickness(4, 1),
            VerticalAlignment = VerticalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        string start = box.Text ?? string.Empty;
        UndoScope.SetHasUncommittedText(box, start != text);
        bool isCommitted = false;
        void Commit()
        {
            if (isCommitted || (box.Text ?? string.Empty) == start)
            {
                return;
            }
            // The commit refills the table, which drops this box; it must not commit again when it loses focus.
            isCommitted = true;
            UndoScope.SetHasUncommittedText(box, false);
            commit(box.Text ?? string.Empty);
        }
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Commit();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                box.Text = text;
                e.Handled = true;
            }
        };
        box.TextChanged += (_, _) => UndoScope.SetHasUncommittedText(box, (box.Text ?? string.Empty) != text);
        box.LostFocus += (_, _) => Commit();
        return box;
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

        Button addExisting = new Button { Content = "Add existing file", HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(10, 2) };
        addExisting.Bind(Button.CommandProperty, new Binding(nameof(TokensTabViewModel.AddExistingTokenFileCommand)));
        addExisting.Bind(IsVisibleProperty, new Binding(nameof(TokensTabViewModel.CanCreateTokenFile)));
        empty.Children.Add(addExisting);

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
