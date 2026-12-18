using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Gum.Avalonia.Plugins.TreeView;
using Gum.Avalonia.Shell;
using Gum.ViewModels;
using Avalonia.Media;
using Avalonia.VisualTree;
using AvaloniaDataUi;
using Gum.Avalonia.Controls;
using Gum.Avalonia.Themes;
using FluentIcons.Avalonia;
using Gum.Avalonia.Converters;
using Gum.Managers;
using Gum.Plugins.Behaviors;
using Gum.Plugins.Errors;
using Gum.Plugins.InternalPlugins.AlignmentButtons.ViewModels;
using Gum.Plugins.InternalPlugins.Undos;
using Gum.Plugins.Undos;

namespace Gum.Avalonia.Panels;

/// <summary>
/// The Errors tab: one row per error with its code (a help link when there is one), message, and an
/// optional fix-it button; Ctrl+C / Ctrl+Shift+C and the context menu copy. Twin of the WPF
/// <c>ErrorDisplay</c> and <c>ErrorListEntry</c>.
/// </summary>
public sealed class ErrorsView : ListBox
{
    // A ListBox subclass gets no theme (styles match the exact type) and so draws nothing.
    protected override Type StyleKeyOverride => typeof(ListBox);

    /// <summary>Builds the view.</summary>
    public ErrorsView()
    {
        ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
        this.Bind(ItemsSourceProperty, new Binding(nameof(AllErrorsViewModel.Errors)));
        this.Bind(SelectedItemProperty, new Binding(nameof(AllErrorsViewModel.SelectedItem)) { Mode = BindingMode.TwoWay });
        ItemTemplate = new FuncDataTemplate<ErrorViewModel>((_, _) => CreateRow());

        MenuItem copy = new MenuItem { Header = "_Copy", InputGesture = new KeyGesture(Key.C, PlatformKeyModifiers.Command), Icon = AvaloniaContextMenus.CreateIcon(ContextMenuIconKeys.Copy, AvaloniaContextMenus.DefaultIconSize) };
        copy.Bind(MenuItem.CommandProperty, new Binding(nameof(AllErrorsViewModel.CopySelectedErrorCommand)));
        MenuItem copyAll = new MenuItem { Header = "Copy _All Errors", InputGesture = new KeyGesture(Key.C, PlatformKeyModifiers.Command | KeyModifiers.Shift), Icon = AvaloniaContextMenus.CreateIcon(ContextMenuIconKeys.CopyAll, AvaloniaContextMenus.DefaultIconSize) };
        copyAll.Bind(MenuItem.CommandProperty, new Binding(nameof(AllErrorsViewModel.CopyAllErrorsCommand)));
        ContextMenu menu = new ContextMenu();
        menu.Items.Add(copy);
        menu.Items.Add(copyAll);
        ContextMenu = menu;

        KeyDown += HandleKeyDown;
    }

    private void HandleKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not AllErrorsViewModel viewModel || e.Key != Key.C || !e.KeyModifiers.HasCommand())
        {
            return;
        }
        System.Windows.Input.ICommand command = e.KeyModifiers.HasFlag(KeyModifiers.Shift)
            ? viewModel.CopyAllErrorsCommand
            : viewModel.CopySelectedErrorCommand;
        if (command.CanExecute(null))
        {
            command.Execute(null);
            e.Handled = true;
        }
    }

    private static Control CreateRow()
    {
        Grid row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };

        TextBlock code = new TextBlock { Margin = new Thickness(4, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.6, FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,monospace") };
        code.Bind(TextBlock.TextProperty, new Binding(nameof(ErrorViewModel.Code)));
        code.Bind(IsVisibleProperty, new Binding(nameof(ErrorViewModel.HasCodeWithoutHelpUrl)));
        row.Children.Add(code);

        HyperlinkButton link = new HyperlinkButton { Margin = new Thickness(4, 0), Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Cascadia Mono,Consolas,Menlo,monospace") };
        link.Bind(ContentControl.ContentProperty, new Binding(nameof(ErrorViewModel.Code)));
        link.Bind(IsVisibleProperty, new Binding(nameof(ErrorViewModel.HasHelpUrl)));
        link.Bind(Button.CommandProperty, new Binding("DataContext." + nameof(AllErrorsViewModel.OpenHelpCommand))
        {
            RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(ListBox) },
        });
        link.Bind(Button.CommandParameterProperty, new Binding("."));
        ToolTip.SetTip(link, null);
        link.Bind(ToolTip.TipProperty, new Binding(nameof(ErrorViewModel.HelpUrl)));
        row.Children.Add(link);

        TextBlock message = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        message.Bind(TextBlock.TextProperty, new Binding(nameof(ErrorViewModel.Message)));
        Grid.SetColumn(message, 1);
        row.Children.Add(message);

        Button action = new Button { Margin = new Thickness(4, 0), Padding = new Thickness(6, 1), VerticalAlignment = VerticalAlignment.Center };
        action.Bind(ContentControl.ContentProperty, new Binding(nameof(ErrorViewModel.ActionName)));
        // A label can run to two lines (Set Width to 120 / (match reference)); centre them under each other.
        action.ContentTemplate = new FuncDataTemplate<string>((text, _) => new TextBlock { Text = text, TextAlignment = TextAlignment.Center });
        action.HorizontalContentAlignment = HorizontalAlignment.Center;
        action.Bind(Button.CommandProperty, new Binding(nameof(ErrorViewModel.ActionCommand)));
        action.Bind(ToolTip.TipProperty, new Binding(nameof(ErrorViewModel.ActionToolTip)));
        action.Bind(IsVisibleProperty, new Binding(nameof(ErrorViewModel.HasAction)));
        Grid.SetColumn(action, 2);
        row.Children.Add(action);

        return row;
    }
}

/// <summary>The Errors tab header: a green or red dot and the error count. Twin of the WPF <c>ErrorTabHeader</c>.</summary>
public sealed class ErrorTabHeaderView : StackPanel
{
    /// <summary>Builds the header.</summary>
    public ErrorTabHeaderView()
    {
        Orientation = Orientation.Horizontal;
        Spacing = 4;

        global::Avalonia.Controls.Shapes.Ellipse dot = new global::Avalonia.Controls.Shapes.Ellipse { VerticalAlignment = VerticalAlignment.Center };
        AvaloniaTreeIcons.FollowBaseFontSize(dot, 10);
        dot.Bind(global::Avalonia.Controls.Shapes.Shape.FillProperty, new Binding(nameof(AllErrorsViewModel.Errors) + ".Count") { Converter = ViewConverters.ErrorCountBrush });
        Children.Add(dot);

        TextBlock count = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        count.Bind(TextBlock.TextProperty, new Binding(nameof(AllErrorsViewModel.CountDescription)));
        Children.Add(count);
    }
}

/// <summary>
/// The History tab: the project's undo history, or, while the Tokens tab is in use, a line naming the token file whose
/// history is listed (#9018), over <see cref="UndosView"/>.
/// </summary>
public sealed class HistoryTabView : DockPanel
{
    /// <summary>Builds the view.</summary>
    public HistoryTabView()
    {
        // Clicking the History tab shows the history in use; it must not switch which one that is (#9018).
        Gum.Avalonia.Services.UndoScope.SetKeepsTarget(this, true);
        TextBlock source = new TextBlock { Name = "HistorySource", Margin = new Thickness(4, 2), Opacity = 0.7 };
        source.Bind(TextBlock.TextProperty, new Binding(nameof(UndosViewModel.HistorySource)) { StringFormat = "History of {0}" });
        source.Bind(IsVisibleProperty, new Binding(nameof(UndosViewModel.HistorySource)) { Converter = ObjectConverters.IsNotNull });
        SetDock(source, Dock.Top);
        Children.Add(source);
        History = new UndosView();
        Children.Add(History);
    }

    /// <summary>The list of steps.</summary>
    public UndosView History { get; }
}

/// <summary>
/// The History tab: the undo history with entries that would be redone dimmed. The selection follows
/// the undo position, so clicks only scroll. Twin of the WPF <c>UndoDisplay</c>.
/// </summary>
public sealed class UndosView : ListBox
{
    // A ListBox subclass gets no theme (styles match the exact type) and so draws nothing.
    protected override Type StyleKeyOverride => typeof(ListBox);

    private UndosViewModel? _subscribed;

    /// <summary>Builds the view.</summary>
    public UndosView()
    {
        this.Bind(ItemsSourceProperty, new Binding(nameof(UndosViewModel.HistoryItems)));
        this.Bind(SelectedIndexProperty, new Binding(nameof(UndosViewModel.UndoIndex)) { Mode = BindingMode.OneWay });
        ItemTemplate = new FuncDataTemplate<UndoItemViewModel>((_, _) =>
        {
            TextBlock text = new TextBlock();
            text.Bind(TextBlock.TextProperty, new Binding(nameof(UndoItemViewModel.Text)));
            text.Bind(OpacityProperty, new Binding(nameof(UndoItemViewModel.UndoOrRedo)) { Converter = ViewConverters.RedoOpacity });
            return text;
        });

        // History is read-only: a click must not move the selection (it marks the undo position),
        // but the scroll bar still has to work.
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.Source is Visual source && source.FindAncestorOfType<ScrollBar>(includeSelf: true) == null)
            {
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);

        SelectionChanged += (_, _) =>
        {
            if (SelectedItem != null)
            {
                ScrollIntoView(SelectedItem);
            }
        };
        DataContextChanged += (_, _) => Subscribe(DataContext as UndosViewModel);
    }

    private void Subscribe(UndosViewModel? viewModel)
    {
        if (_subscribed != null)
        {
            _subscribed.FocusCurrentItemRequested -= FocusCurrentItem;
        }
        _subscribed = viewModel;
        if (_subscribed != null)
        {
            _subscribed.FocusCurrentItemRequested += FocusCurrentItem;
        }
    }

    // The tab got focus: select the current history entry and scroll it into view.
    private void FocusCurrentItem()
    {
        if (_subscribed?.CurrentItem is { } current)
        {
            SelectedItem = current;
            ScrollIntoView(current);
        }
    }
}

/// <summary>
/// The Alignment tab: the state banner, a margin, the anchor buttons, and the dock buttons, each
/// forwarding to <see cref="AlignmentViewModel"/>, drawn with the WPF head's <see cref="GumIcon"/>s
/// on its <c>AlignmentIconButton</c> tiles. Twin of the WPF <c>AlignmentPluginControl</c>,
/// <c>AnchorControl</c> and <c>DockControl</c>.
/// </summary>
public sealed class AlignmentView : Grid
{
    /// <summary>Builds the view.</summary>
    public AlignmentView()
    {
        ColumnDefinitions = new ColumnDefinitions("Auto,Auto");
        RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto");

        StateEditingIndicatorBar banner = new StateEditingIndicatorBar();
        SetColumnSpan(banner, 2);
        Children.Add(banner);

        AddLabel("Margin", 1);
        TextBox margin = new TextBox { Margin = new Thickness(4), MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Left };
        margin.Bind(TextBox.TextProperty, new Binding(nameof(AlignmentViewModel.DockMarginText)) { Mode = BindingMode.TwoWay });
        Place(margin, 1);

        AddLabel("Anchor", 2, "position only");
        Place(CreateAnchorButtons(), 2);
        Place(CreateMarginNote(), 3);

        AddLabel("Dock", 4, "position and size");
        Place(CreateDockButtons(), 4);
        Place(CreateMarginNote(), 5);
    }

    private AlignmentViewModel? ViewModel => DataContext as AlignmentViewModel;

    private void AddLabel(string text, int row, string? subtext = null)
    {
        StackPanel cell = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4, 4, 8, 0) };
        cell.Children.Add(new TextBlock { Text = text });
        if (subtext != null)
        {
            // Secondary text, one step smaller than the label; follows the zoom through the base font size.
            TextBlock note = new TextBlock { Text = subtext };
            note.Bind(TextBlock.FontSizeProperty, note.GetResourceObservable("ControlContentThemeFontSize", size => (object)((size is double baseSize ? baseSize : 12d) * 0.85)));
            note.WithThemeResource(TextBlock.ForegroundProperty, "Frb.Brushes.Foreground.Muted");
            cell.Children.Add(note);
        }
        SetRow(cell, row);
        Children.Add(cell);
    }

    private void Place(Control control, int row)
    {
        SetRow(control, row);
        SetColumn(control, 1);
        Children.Add(control);
    }

    private static TextBlock CreateMarginNote()
    {
        TextBlock note = new TextBlock { Margin = new Thickness(4, 0, 4, 4), FontStyle = FontStyle.Italic, Opacity = 0.6 };
        note.Bind(TextBlock.TextProperty, new Binding(nameof(AlignmentViewModel.MarginText)));
        note.Bind(IsVisibleProperty, new Binding(nameof(AlignmentViewModel.IsMarginTextVisible)));
        return note;
    }

    private Control CreateAnchorButtons()
    {
        Grid grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto"), Margin = new Thickness(0, 0, 8, 0) };
        AddAt(grid, 0, 0, "AnchorTopLeft", "Anchor Top Left", vm => vm.TopLeftButton_Click());
        AddAt(grid, 0, 1, "AnchorTopCenter", "Anchor Top", vm => vm.TopButton_Click());
        AddAt(grid, 0, 2, "AnchorTopRight", "Anchor Top Right", vm => vm.TopRightButton_Click());
        AddAt(grid, 1, 0, "AnchorCenterLeft", "Anchor Left", vm => vm.MiddleLeftButton_Click());
        AddAt(grid, 1, 1, "AnchorCenter", "Anchor Center", vm => vm.MiddleMiddleButton_Click());
        AddAt(grid, 1, 2, "AnchorCenterRight", "Anchor Right", vm => vm.MiddleRightButton_Click());
        AddAt(grid, 2, 0, "AnchorBottomLeft", "Anchor Bottom Left", vm => vm.BottomLeftButton_Click());
        AddAt(grid, 2, 1, "AnchorBottomCenter", "Anchor Bottom", vm => vm.BottomMiddleButton_Click());
        AddAt(grid, 2, 2, "AnchorBottomRight", "Anchor Bottom Right", vm => vm.BottomRightButton_Click());

        StackPanel extra = new StackPanel();
        extra.Children.Add(CreateButton(Icon("AnchorCenterHorizontal"), "Anchor Center Horizontally", vm => vm.AnchorCenterHorizontally_Click()));
        extra.Children.Add(CreateButton(Icon("AnchorCenterVertical"), "Anchor Center Vertically", vm => vm.AnchorCenterVertically_Click()));

        return Row(grid, extra);
    }

    private Control CreateDockButtons()
    {
        // Five buttons in a plus shape; the corners stay empty.
        Grid grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,Auto"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto"), Margin = new Thickness(0, 0, 8, 0) };
        AddAt(grid, 1, 0, "DockLeft", "Dock Left", vm => vm.DockLeftButton_Click());
        AddAt(grid, 0, 1, "DockTop", "Dock Top", vm => vm.DockTopButton_Click());
        AddAt(grid, 1, 2, "DockRight", "Dock Right", vm => vm.DockRightButton_Click());
        AddAt(grid, 2, 1, "DockBottom", "Dock Bottom", vm => vm.DockBottomButton_Click());
        AddAt(grid, 1, 1, "DockFill", "Fill", vm => vm.DockFillButton_Click());

        StackPanel extra = new StackPanel();
        extra.Children.Add(CreateButton(Icon("DockLeftRight"), "Fill Horizontally", vm => vm.DockFillHorizontallyButton_Click()));
        extra.Children.Add(CreateButton(Icon("DockTopBottom"), "Fill Vertically", vm => vm.DockFillVerticallyButton_Click()));
        // The WPF DockControl's one Fluent icon.
        extra.Children.Add(CreateButton(GumFluentIcons.Create(FluentIcons.Common.Icon.ArrowMoveInward, IconSize), "Size to Children", vm => vm.SizeToChildren_Click()));

        return Row(grid, extra);
    }

    private static StackPanel Row(Control first, Control second)
    {
        StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4) };
        row.Children.Add(first);
        row.Children.Add(second);
        return row;
    }

    private const double IconSize = 20;

    private static Control Icon(string key) =>
        GumIcon.Create(key, IconSize) ?? throw new InvalidOperationException($"The chrome icon '{key}' is missing from GumIcons.xaml.");

    private void AddAt(Grid grid, int row, int column, string iconKey, string tip, Action<AlignmentViewModel> action)
    {
        Button button = CreateButton(Icon(iconKey), tip, action);
        SetRow(button, row);
        SetColumn(button, column);
        grid.Children.Add(button);
    }

    private Button CreateButton(Control icon, string tip, Action<AlignmentViewModel> action)
    {
        Button button = new Button { Content = icon, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        button.Classes.Add(GumChromeStyles.AlignmentButtonClass);
        ToolTip.SetTip(button, tip);
        button.Click += (_, _) =>
        {
            if (ViewModel is { } viewModel)
            {
                action(viewModel);
            }
        };
        return button;
    }
}

/// <summary>
/// The Behaviors tab: the component's behaviors (missing ones flagged), and an Edit checklist with
/// OK and Cancel, all bound to <see cref="BehaviorsViewModel"/>. Twin of the WPF <c>BehaviorsControl</c>.
/// </summary>
public sealed class BehaviorsView : Grid
{
    /// <summary>Builds the view.</summary>
    public BehaviorsView()
    {
        DockPanel added = new DockPanel();
        added.Bind(IsVisibleProperty, new Binding(nameof(BehaviorsViewModel.IsEditing)) { Converter = BoolConverters.Not });
        Button edit = new Button { Content = "Edit", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        edit.Bind(Button.CommandProperty, new Binding(nameof(BehaviorsViewModel.EditCommand)));
        DockPanel.SetDock(edit, Dock.Bottom);
        added.Children.Add(edit);
        ListBox addedList = new ListBox { ItemTemplate = new FuncDataTemplate<CheckListBehaviorItem>((_, _) => CreateName()) };
        addedList.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(BehaviorsViewModel.AddedBehaviors)));
        addedList.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(BehaviorsViewModel.SelectedBehavior)) { Mode = BindingMode.TwoWay });
        added.Children.Add(addedList);
        Children.Add(added);

        DockPanel editing = new DockPanel();
        editing.Bind(IsVisibleProperty, new Binding(nameof(BehaviorsViewModel.IsEditing)));
        Grid buttons = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        Button ok = new Button { Content = "OK", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        ok.Bind(Button.CommandProperty, new Binding(nameof(BehaviorsViewModel.ConfirmEditCommand)));
        buttons.Children.Add(ok);
        Button cancel = new Button { Content = "Cancel", HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        cancel.Bind(Button.CommandProperty, new Binding(nameof(BehaviorsViewModel.CancelEditCommand)));
        SetColumn(cancel, 1);
        buttons.Children.Add(cancel);
        DockPanel.SetDock(buttons, Dock.Bottom);
        editing.Children.Add(buttons);
        ListBox all = new ListBox
        {
            ItemTemplate = new FuncDataTemplate<CheckListBehaviorItem>((_, _) =>
            {
                CheckBox box = new CheckBox { Content = CreateName() };
                box.Bind(ToggleButton.IsCheckedProperty, new Binding(nameof(CheckListBehaviorItem.IsChecked)) { Mode = BindingMode.TwoWay });
                return box;
            }),
        };
        all.Bind(ItemsControl.ItemsSourceProperty, new Binding(nameof(BehaviorsViewModel.AllBehaviors)));
        editing.Children.Add(all);
        Children.Add(editing);
    }

    private static TextBlock CreateName()
    {
        TextBlock name = new TextBlock();
        name.Bind(TextBlock.TextProperty, new Binding(nameof(CheckListBehaviorItem.DisplayText)));
        ErrorText.Bind(name, nameof(CheckListBehaviorItem.IsOrphaned), italic: true);
        return name;
    }
}
