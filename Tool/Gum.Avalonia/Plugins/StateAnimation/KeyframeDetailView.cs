using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Reactive;
using Avalonia.Styling;
using AvaloniaDataUi.Controls;
using FlatRedBall.Glue.StateInterpolation;
using Gum.Avalonia.Plugins.TreeView;
using Gum.Avalonia.Themes;
using StateAnimationPlugin.ViewModels;

namespace Gum.Avalonia.Plugins.StateAnimation;

/// <summary>
/// The selected keyframe's details as label/value rows laid out like the Variables tab: for a state
/// keyframe its State, Time, the keyframe its easing runs toward, and the Easing (interpolation type
/// and direction); for a named event or sub-animation its Time. Twin of the WPF <c>StateView</c>.
/// </summary>
public sealed class KeyframeDetailView : ScrollViewer
{
    // A ScrollViewer subclass gets no theme (styles match the exact type) and so draws nothing.
    protected override Type StyleKeyOverride => typeof(ScrollViewer);

    /// <summary>The name of the State picker.</summary>
    public const string StatePickerName = "StatePicker";

    /// <summary>The name of the Easing row's interpolation type picker.</summary>
    public const string InterpolationPickerName = "InterpolationPicker";

    /// <summary>The name of the Easing row's toggle for <paramref name="easing"/>.</summary>
    public static string DirectionButtonName(Easing easing) => "Direction" + easing;

    /// <summary>The name of the Transition to link.</summary>
    public const string TransitionLinkName = "TransitionToLink";

    /// <summary>The name of the text shown when there is nothing to transition to.</summary>
    public const string TransitionNoneName = "TransitionToNone";

    /// <summary>The class of every row label.</summary>
    public const string LabelClass = "keyframeLabel";

    // The Variables tab's label column (InstanceMember.FirstGridLength) at 100% zoom; every keyframe kind uses it,
    // so values do not move when another kind of keyframe is selected.
    private const double LabelColumnWidth = 100;
    private const double CurveIconSize = 16;

    private readonly Action<AnimatedKeyframeViewModel> _selectKeyframe;
    private readonly ComboBox _statePicker;
    private readonly Grid _grid;
    private readonly Dictionary<Easing, ToggleButton> _directionButtons = new Dictionary<Easing, ToggleButton>();
    private AnimatedKeyframeViewModel? _keyframe;
    private INotifyCollectionChanged? _availableStates;
    private bool _isSyncingStatePicker;

    /// <summary>
    /// Builds the view; its DataContext is an <see cref="AnimatedKeyframeViewModel"/>.
    /// <paramref name="selectKeyframe"/> selects a keyframe in the tab (the Transition to link).
    /// </summary>
    public KeyframeDetailView(Action<AnimatedKeyframeViewModel> selectKeyframe)
    {
        _selectKeyframe = selectKeyframe;
        Padding = new Thickness(4);
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;

        Grid grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions($"{LabelColumnWidth},*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto"),
        };

        TextBlock missing = new TextBlock { FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 0, 0, 2) };
        missing.WithThemeResource(TextBlock.ForegroundProperty, "Frb.Brushes.Error");
        missing.Bind(TextBlock.TextProperty, new Binding(nameof(AnimatedKeyframeViewModel.MissingReferenceMessage)) { FallbackValue = "Could not find state or animation" });
        missing.Bind(IsVisibleProperty, new Binding(nameof(AnimatedKeyframeViewModel.ShowInvalidStateWarning)) { FallbackValue = false });
        Place(grid, missing, 0, 0, span: 2);

        _statePicker = CreateStatePicker();
        AddRow(grid, 1, "State", _statePicker, nameof(AnimatedKeyframeViewModel.IsStateComboBoxVisible));

        AddRow(grid, 2, "Time", CreateTimeBox(), visibleWhen: null);

        AddRow(grid, 3, "Transition to", CreateTransition(), nameof(AnimatedKeyframeViewModel.IsStateComboBoxVisible));

        // The type picker takes the value column's width so every type name fits at any zoom; the
        // direction toggle sits under it as the second line of the same Easing row.
        AddRow(grid, 4, "Easing", CreateInterpolationPicker(), nameof(AnimatedKeyframeViewModel.HasTransition));
        AddRow(grid, 5, "", CreateDirectionToggle(), nameof(AnimatedKeyframeViewModel.HasTransition));

        _grid = grid;
        Content = grid;
        DataContextChanged += (_, _) => HandleKeyframeChanged();
        SizeChanged += (_, _) => ScaleLabelColumn();
        this.GetResourceObservable(FrbThemeResources.BaseFontSizeKey).Subscribe(new AnonymousObserver<object?>(_ => ScaleLabelColumn()));
    }

    // The label column follows the zoom like the Settings pages' rows, but takes no more than a third of a
    // narrow panel (and never less than the Variables tab's 100), so the values keep room.
    private void ScaleLabelColumn()
    {
        double width = Math.Round(LabelColumnWidth * AvaloniaTreeIcons.GetZoomScale(this));
        if (Bounds.Width > 0)
        {
            width = Math.Min(width, Math.Max(LabelColumnWidth, Math.Round(Bounds.Width * 0.34)));
        }
        _grid.ColumnDefinitions[0].Width = new GridLength(width);
    }


    private static void AddRow(Grid grid, int row, string label, Control value, string? visibleWhen)
    {
        TextBlock text = new TextBlock
        {
            Text = label,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(4, 0, 4, 0),
            Classes = { LabelClass },
        };
        value.Margin = new Thickness(0, 2);
        value.VerticalAlignment = VerticalAlignment.Center;
        if (visibleWhen != null)
        {
            text.Bind(IsVisibleProperty, new Binding(visibleWhen));
            value.Bind(IsVisibleProperty, new Binding(visibleWhen));
        }
        Place(grid, text, row, 0);
        Place(grid, value, row, 1);
    }

    private ComboBox CreateStatePicker()
    {
        ComboBox picker = new WheelIgnoringComboBox { Name = StatePickerName, HorizontalAlignment = HorizontalAlignment.Stretch };
        picker.ItemTemplate = new FuncDataTemplate<StatePickerRow>((row, _) =>
        {
            TextBlock text = new TextBlock { Text = row?.Text, VerticalAlignment = VerticalAlignment.Center };
            if (row is { IsHeader: true })
            {
                text.FontWeight = FontWeight.SemiBold;
            }
            else if (row?.StateName?.Contains('/') == true)
            {
                text.Margin = new Thickness(12, 0, 0, 0);
            }
            return text;
        });
        // The closed picker names the state and, muted, its category.
        picker.SelectionBoxItemTemplate = new FuncDataTemplate<StatePickerRow>((row, _) =>
        {
            TextBlock state = new TextBlock { Text = row?.Text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            int slash = row?.StateName?.IndexOf('/') ?? -1;
            if (slash < 0)
            {
                return state;
            }
            TextBlock category = new TextBlock { Text = $"in {row!.StateName!.Substring(0, slash)}", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
            category.WithThemeResource(TextBlock.ForegroundProperty, "Frb.Brushes.Foreground.Subtle");
            return new OptionalTrailerPanel { Children = { state, category } };
        });
        // A category header names a group; only the states under it can be picked.
        picker.Styles.Add(new Style(selector => selector.OfType<ComboBoxItem>())
        {
            Setters = { new Setter(InputElement.IsEnabledProperty, new Binding(nameof(StatePickerRow.IsPickable))) },
        });
        // The element's states can change while the keyframe is shown.
        picker.DropDownOpened += (_, _) => RebuildStateRows();
        picker.SelectionChanged += (_, _) =>
        {
            if (!_isSyncingStatePicker && _keyframe != null && picker.SelectedItem is StatePickerRow { StateName: { } stateName })
            {
                _keyframe.StateName = stateName;
            }
        };
        return picker;
    }

    private static TextBox CreateTimeBox()
    {
        TextBox time = new TextBox { HorizontalContentAlignment = HorizontalAlignment.Left };
        // The keyframe list's number format.
        time.Bind(TextBox.TextProperty, new Binding(nameof(AnimatedKeyframeViewModel.Time))
        {
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.Explicit,
            Converter = KeyframeTimeConverter.Instance,
        });
        // Enter applies the typed time without leaving the box; so does leaving it. Either way the box
        // then shows the stored time, so a refused or raised entry does not linger.
        void Apply()
        {
            BindingOperations.GetBindingExpressionBase(time, TextBox.TextProperty)?.UpdateSource();
            if (time.DataContext is AnimatedKeyframeViewModel keyframe)
            {
                time.Text = KeyframeTimeConverter.Format(keyframe.Time, null);
            }
        }
        time.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Apply();
                e.Handled = true;
            }
        };
        time.LostFocus += (_, _) => Apply();
        return time;
    }

    /// <summary>The Time box's text: the keyframe list's number format; typed text goes through <see cref="AnimatedKeyframeViewModel.TryParseTypedTime"/>.</summary>
    private sealed class KeyframeTimeConverter : global::Avalonia.Data.Converters.IValueConverter
    {
        public static readonly KeyframeTimeConverter Instance = new KeyframeTimeConverter();

        public static string Format(float time, System.Globalization.CultureInfo? culture) =>
            time.ToString("0.00", culture ?? System.Globalization.CultureInfo.CurrentCulture);

        public object? Convert(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            value is float time ? Format(time, culture) : null;

        public object? ConvertBack(object? value, Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
            AnimatedKeyframeViewModel.TryParseTypedTime(value as string, culture, out float time)
                ? time
                : BindingOperations.DoNothing;
    }

    private Control CreateTransition()
    {
        Panel transition = new Panel();
        HyperlinkButton link = new HyperlinkButton { Name = TransitionLinkName, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };
        link.Bind(ContentControl.ContentProperty, new Binding(nameof(AnimatedKeyframeViewModel.TransitionText)));
        link.Bind(IsVisibleProperty, new Binding(nameof(AnimatedKeyframeViewModel.HasTransition)));
        ToolTip.SetTip(link, "The keyframe this keyframe's easing runs toward: the next keyframe in the same category. Click to select it.");
        link.Click += (_, _) =>
        {
            if (_keyframe?.TransitionTarget is { } target)
            {
                _selectKeyframe(target);
            }
        };
        TextBlock none = new TextBlock { Name = TransitionNoneName, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        none.WithThemeResource(TextBlock.ForegroundProperty, "Frb.Brushes.Foreground.Subtle");
        none.Bind(TextBlock.TextProperty, new Binding(nameof(AnimatedKeyframeViewModel.TransitionText)));
        none.Bind(IsVisibleProperty, new Binding(nameof(AnimatedKeyframeViewModel.HasNoTransition)));
        transition.Children.Add(link);
        transition.Children.Add(none);
        return transition;
    }

    private ComboBox CreateInterpolationPicker()
    {
        ComboBox type = new WheelIgnoringComboBox
        {
            Name = InterpolationPickerName,
            ItemsSource = EasingOptions.InterpolationTypes,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        type.Bind(SelectingItemsControl.SelectedItemProperty, new Binding(nameof(AnimatedKeyframeViewModel.InterpolationType)) { Mode = BindingMode.TwoWay });
        type.ItemTemplate = new FuncDataTemplate<InterpolationType>((value, _) =>
        {
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            EasingCurveIcon icon = new EasingCurveIcon { InterpolationType = value, VerticalAlignment = VerticalAlignment.Center };
            AvaloniaTreeIcons.FollowBaseFontSize(icon, CurveIconSize);
            // Each type is drawn in the keyframe's current direction; the picker's items are its logical children.
            icon.Bind(EasingCurveIcon.EasingProperty, new Binding($"{nameof(DataContext)}.{nameof(AnimatedKeyframeViewModel.Easing)}")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(ComboBox), Tree = TreeType.Logical },
            });
            row.Children.Add(icon);
            row.Children.Add(new TextBlock { Text = value.ToString(), VerticalAlignment = VerticalAlignment.Center });
            return row;
        });
        return type;
    }

    private Control CreateDirectionToggle()
    {
        // The Variables tab's toggle strip look (ToggleButtonOptionDisplay).
        StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (Easing easing in EasingOptions.Directions)
        {
            ToggleButton button = new ToggleButton
            {
                Name = DirectionButtonName(easing),
                Content = EasingOptions.DirectionName(easing),
                Padding = new Thickness(6, 2),
                Classes = { ToggleButtonOptionDisplay.OptionClass },
            };
            ToolTip.SetTip(button, $"Ease {EasingOptions.DirectionName(easing)}");
            button.Bind(IsEnabledProperty, new Binding(nameof(AnimatedKeyframeViewModel.IsDirectionEnabled)));
            button.Click += (_, _) =>
            {
                if (_keyframe != null)
                {
                    _keyframe.Easing = easing;
                }
                // A click toggles the button itself; the keyframe's direction decides which is pressed.
                SyncDirectionButtons();
            };
            _directionButtons[easing] = button;
            buttons.Children.Add(button);
        }
        return new Border
        {
            Child = buttons,
            HorizontalAlignment = HorizontalAlignment.Left,
            Classes = { ToggleButtonOptionDisplay.OptionGroupClass },
        };
    }

    private void HandleKeyframeChanged()
    {
        if (_keyframe != null)
        {
            _keyframe.PropertyChanged -= HandleKeyframePropertyChanged;
        }
        SetAvailableStates(null);
        _keyframe = DataContext as AnimatedKeyframeViewModel;
        if (_keyframe != null)
        {
            _keyframe.PropertyChanged += HandleKeyframePropertyChanged;
        }
        SetAvailableStates(_keyframe?.AvailableStates);
        RebuildStateRows();
        SyncDirectionButtons();
    }

    // The tab's state list changes in place when a state is added, renamed or removed.
    private void SetAvailableStates(INotifyCollectionChanged? states)
    {
        if (_availableStates != null)
        {
            _availableStates.CollectionChanged -= HandleAvailableStatesChanged;
        }
        _availableStates = states;
        if (_availableStates != null)
        {
            _availableStates.CollectionChanged += HandleAvailableStatesChanged;
        }
    }

    private void HandleAvailableStatesChanged(object? sender, NotifyCollectionChangedEventArgs e) => RebuildStateRows();

    private void HandleKeyframePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AnimatedKeyframeViewModel.StateName))
        {
            SyncStatePickerSelection();
        }
        else if (e.PropertyName == nameof(AnimatedKeyframeViewModel.AvailableStates))
        {
            SetAvailableStates(_keyframe?.AvailableStates);
            RebuildStateRows();
        }
        else if (e.PropertyName == nameof(AnimatedKeyframeViewModel.Easing))
        {
            SyncDirectionButtons();
        }
    }

    private void RebuildStateRows()
    {
        List<string> names = (_keyframe?.AvailableStates ?? Enumerable.Empty<string>()).ToList();
        // A keyframe whose state is gone keeps it in the list, so the picker never clears it (#3392).
        if (_keyframe?.StateName is { Length: > 0 } current && !names.Contains(current))
        {
            names.Add(current);
        }
        _isSyncingStatePicker = true;
        try
        {
            _statePicker.ItemsSource = StatePickerRow.Build(names);
        }
        finally
        {
            _isSyncingStatePicker = false;
        }
        SyncStatePickerSelection();
    }

    private void SyncStatePickerSelection()
    {
        IEnumerable<StatePickerRow> rows = _statePicker.ItemsSource as IEnumerable<StatePickerRow> ?? Enumerable.Empty<StatePickerRow>();
        StatePickerRow? selected = rows.FirstOrDefault(row => row.StateName != null && row.StateName == _keyframe?.StateName);
        if (selected == null && !string.IsNullOrEmpty(_keyframe?.StateName))
        {
            // A name the list does not have yet (a rename): rebuild, which adds and selects it.
            RebuildStateRows();
            return;
        }
        _isSyncingStatePicker = true;
        try
        {
            _statePicker.SelectedItem = selected;
        }
        finally
        {
            _isSyncingStatePicker = false;
        }
    }

    private void SyncDirectionButtons()
    {
        foreach ((Easing easing, ToggleButton button) in _directionButtons)
        {
            button.IsChecked = _keyframe != null && _keyframe.Easing == easing;
        }
    }

    private static void Place(Grid grid, Control control, int row, int column, int span = 1)
    {
        Grid.SetRow(control, row);
        Grid.SetColumn(control, column);
        Grid.SetColumnSpan(control, span);
        grid.Children.Add(control);
    }

    /// <summary>
    /// Lays out its first child, then its second beside it only when the second fits whole: a narrow
    /// State picker shows just the state name rather than a trimmed category.
    /// </summary>
    private sealed class OptionalTrailerPanel : Panel
    {
        protected override Size MeasureOverride(Size availableSize)
        {
            Control lead = Children[0];
            Control trailer = Children[1];
            lead.Measure(availableSize);
            trailer.Measure(Size.Infinity);
            double width = lead.DesiredSize.Width + trailer.DesiredSize.Width;
            return width <= availableSize.Width
                ? new Size(width, Math.Max(lead.DesiredSize.Height, trailer.DesiredSize.Height))
                : lead.DesiredSize;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            Control lead = Children[0];
            Control trailer = Children[1];
            bool fits = lead.DesiredSize.Width + trailer.DesiredSize.Width <= finalSize.Width;
            double leadWidth = fits ? lead.DesiredSize.Width : finalSize.Width;
            lead.Arrange(new Rect(0, 0, leadWidth, finalSize.Height));
            trailer.Arrange(new Rect(leadWidth, 0, trailer.DesiredSize.Width, finalSize.Height));
            trailer.Opacity = fits ? 1 : 0;
            return finalSize;
        }
    }
}
