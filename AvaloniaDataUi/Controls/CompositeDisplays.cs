using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using WpfDataUi;
using WpfDataUi.Controls;
using WpfDataUi.DataTypes;

namespace AvaloniaDataUi.Controls;

/// <summary>
/// An angle shown in degrees: a dial to drag (Shift snaps to 15 degrees) plus a text field that
/// takes numbers and arithmetic. Writes degrees or radians per <see cref="TypeToPushToInstance"/>.
/// </summary>
public class AngleSelectorDisplay : DataUiDisplayBase
{
    private const double DialSize = 40;
    private const double NeedleLength = 22;

    private readonly AngleSelectorLogic _angleLogic;
    private readonly TextBoxDisplayLogic _textLogic;
    private readonly TextBlock _label;
    private readonly Canvas _dial;
    private readonly Line _needle;
    private readonly EditTrackingTextBox _textBox;
    private readonly TextBlock _hint;
    private decimal? _angle;
    private bool _isDragging;
    private bool _needsFullCommitOnRelease;

    /// <summary>Builds the displayer.</summary>
    public AngleSelectorDisplay()
    {
        _angleLogic = new AngleSelectorLogic();
        TypeToPushToInstance = AngleType.Radians;
        SnappingInterval = 1;

        _label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0), MinWidth = 96 };

        Ellipse face = new Ellipse
        {
            Width = DialSize,
            Height = DialSize,
            Stroke = Brushes.Gray,
            Fill = new LinearGradientBrush
            {
                StartPoint = new RelativePoint(0.5, 0, RelativeUnit.Relative),
                EndPoint = new RelativePoint(0.5, 1, RelativeUnit.Relative),
                GradientStops = { new GradientStop(Colors.White, 0), new GradientStop(Colors.LightGray, 1) },
            },
        };
        _needle = new Line
        {
            StartPoint = new Point(DialSize / 2, DialSize / 2),
            EndPoint = new Point(DialSize / 2 + NeedleLength, DialSize / 2),
            Stroke = Brushes.Black,
            StrokeThickness = 3,
            IsHitTestVisible = false,
        };
        Ellipse center = new Ellipse { Width = 4, Height = 4, Fill = Brushes.Gray, IsHitTestVisible = false };
        Canvas.SetLeft(center, DialSize / 2 - 2);
        Canvas.SetTop(center, DialSize / 2 - 2);
        _dial = new Canvas { Width = DialSize, Height = DialSize, Margin = new Thickness(6), Background = Brushes.Transparent };
        _dial.Children.Add(face);
        _dial.Children.Add(_needle);
        _dial.Children.Add(center);
        CapturedPointerDrag.Attach(_dial, TryBeginDialPointerDrag, HandleDialPointerMoved, EndDialDrag);

        _textBox = new EditTrackingTextBox { MinWidth = 40, VerticalAlignment = VerticalAlignment.Center };
        _textBox.EditCommitRequested += (_, _) => ApplyTextBoxText();
        _textLogic = AvaloniaDataUiTextBox.CreateLogic(this, _textBox);
        _hint = CreateHintTextBlock();

        StackPanel field = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        // The typed angle must be parsed before the text logic's own Enter handler commits the
        // displayed angle. A tunnel handler on the parent runs before any on the text box itself;
        // a second handler on the text box would run after the logic's, whatever the order they
        // were added in, and the logic would commit the old angle.
        field.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && e.Source == _textBox)
            {
                ApplyTextBoxText();
            }
        }, RoutingStrategies.Tunnel);
        field.Children.Add(_textBox);
        field.Children.Add(new TextBlock { Text = "º", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2, 0) });

        Grid grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
        };
        Grid.SetColumn(_dial, 1);
        Grid.SetColumn(field, 2);
        Grid.SetRow(_hint, 1);
        Grid.SetColumnSpan(_hint, 3);
        grid.Children.Add(_label);
        grid.Children.Add(_dial);
        grid.Children.Add(field);
        grid.Children.Add(_hint);
        Content = grid;

    }

    /// <summary>The unit written to the member; the display is always degrees.</summary>
    public AngleType TypeToPushToInstance { get; set; }

    /// <summary>The degrees a dial drag snaps to; null does not snap.</summary>
    public decimal? SnappingInterval { get; set; }

    /// <summary>The shown angle in degrees; setting it commits to the member.</summary>
    public float? Angle
    {
        get => _angle == null ? null : (float)_angle.Value;
        set
        {
            _angle = value == null ? null : (decimal)value.Value;
            ReactToAngleSet(SetPropertyCommitType.Full);
        }
    }

    /// <summary>The text field, for tests.</summary>
    internal TextBox TextBox => _textBox;

    /// <summary>The needle, for tests.</summary>
    internal Line Needle => _needle;

    /// <summary>The dial, for tests.</summary>
    internal Control Dial => _dial;

    /// <inheritdoc/>
    protected override void OnInstanceMemberChanged()
    {
        _textLogic.InstanceMember = InstanceMember;
        _textBox.ClearValue(TemplatedControl.BackgroundProperty);
    }

    /// <inheritdoc/>
    public override void Refresh(bool forceRefreshEvenIfFocused = false)
    {
        if (InstanceMember == null)
        {
            return;
        }

        SuppressSettingProperty = true;
        if (this.TryGetValueOnInstance(out object? valueOnInstance) && valueOnInstance != null)
        {
            TrySetValueOnUi(valueOnInstance);
        }
        _label.Text = InstanceMember.DisplayName;
        RefreshHint(_hint);
        RefreshIsEnabled();
        _textLogic.RefreshBackgroundColor();
        SuppressSettingProperty = false;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TryGetValueOnUi(out object? result)
    {
        result = _angleLogic.ToInstanceValue(_angle, TypeToPushToInstance);
        return ApplyValueResult.Success;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TrySetValueOnUi(object? value)
    {
        if (value is null)
        {
            Angle = null;
            _textBox.Text = null;
            RefreshPlaceholderText();
            return ApplyValueResult.Success;
        }

        if (!_angleLogic.TryGetDisplayedDegrees(value, TypeToPushToInstance, out float? degrees))
        {
            return ApplyValueResult.NotSupported;
        }

        // Don't fight the user's drag with the value it is producing.
        if (!_isDragging)
        {
            Angle = degrees;
        }
        RefreshPlaceholderText();
        return ApplyValueResult.Success;
    }

    /// <summary>Parses the typed text into the angle and commits it, as Enter does.</summary>
    internal void ApplyTypedText() => ApplyTextBoxText();

    /// <summary>Drags the dial to a point relative to its center, as a pointer move does.</summary>
    internal void DragDialTo(double x, double y, bool isShiftDown)
    {
        if (_angleLogic.TryDragTo(x, y, isShiftDown, SnappingInterval, out decimal newAngle) && _angle != newAngle)
        {
            // Keep the decimal so the text shows 1 rather than 1.00001.
            _angle = newAngle;
            ReactToAngleSet(SetPropertyCommitType.Intermediate);
            _needsFullCommitOnRelease = true;
        }
    }

    /// <summary>Starts a dial drag, as pressing on the dial does.</summary>
    internal void BeginDialDrag()
    {
        _isDragging = true;
        _angleLogic.BeginDialDrag(_angle);
    }

    /// <summary>Ends a dial drag, committing the angle, as releasing the pointer does.</summary>
    internal void EndDialDrag()
    {
        _isDragging = false;
        if (_needsFullCommitOnRelease)
        {
            _needsFullCommitOnRelease = false;
        }
        ReactToAngleSet(SetPropertyCommitType.Full);
    }

    private void ReactToAngleSet(SetPropertyCommitType commitType)
    {
        _textBox.Text = _angle?.ToString();
        RefreshNeedle();
        RefreshPlaceholderText();

        if (TryGetValueOnUi(out object? valueOnUi) == ApplyValueResult.Success)
        {
            this.TrySetValueOnInstance(valueOnUi, commitType);
        }
    }

    private void ApplyTextBoxText()
    {
        if (InstanceMember != null && _angleLogic.TryParseAngleText(_textBox.Text, InstanceMember.PropertyType, out float? parsed))
        {
            Angle = parsed;
        }
        // Also records the text in the text logic so Escape restores correctly.
        _textLogic.TryApplyToInstance();
    }

    private void RefreshNeedle()
    {
        double radians = (double)(_angle ?? 0) * Math.PI / 180;
        _needle.EndPoint = new Point(
            DialSize / 2 + NeedleLength * Math.Cos(radians),
            DialSize / 2 - NeedleLength * Math.Sin(radians));
    }

    private void RefreshPlaceholderText()
    {
        // An indeterminate multi-selection leaves the field blank; "<NULL>" would imply unset.
        _textBox.Watermark = InstanceMember?.IsIndeterminate != true && _angle == null ? "<NULL>" : null;
    }

    private bool TryBeginDialPointerDrag(PointerPressedEventArgs e)
    {
        BeginDialDrag();
        DragToPointer(e);
        return true;
    }

    private void HandleDialPointerMoved(PointerEventArgs e)
    {
        if (e.GetCurrentPoint(_dial).Properties.IsLeftButtonPressed)
        {
            DragToPointer(e);
        }
    }

    private void DragToPointer(PointerEventArgs e)
    {
        Point position = e.GetPosition(_dial);
        DragDialTo(position.X - DialSize / 2, position.Y - DialSize / 2, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
    }
}

/// <summary>
/// One toggle button per option, exactly one pressed; clicking the pressed one keeps it pressed.
/// Buttons show <see cref="OptionContentFactory"/>'s content (an icon) or the option's name.
/// </summary>
public class ToggleButtonOptionDisplay : DataUiDisplayBase
{
    /// <summary>The class on the border around the buttons, for a theme to style.</summary>
    public const string OptionGroupClass = "dataUiOptionGroup";

    /// <summary>The class on each option button, for a theme to style.</summary>
    public const string OptionClass = "dataUiOption";

    private readonly List<ToggleButton> _buttons;
    private readonly Grid _grid;
    private readonly TextBlock _label;
    private readonly WrapPanel _buttonPanel;
    private readonly LabelThenStripPanel _labelAndStrip;
    private readonly TextBlock _hint;
    private ToggleButtonOption[] _options;

    /// <summary>Builds a displayer with no options yet.</summary>
    public ToggleButtonOptionDisplay() : this(Array.Empty<ToggleButtonOption>())
    {
    }

    /// <summary>Builds a displayer over <paramref name="options"/>.</summary>
    public ToggleButtonOptionDisplay(ToggleButtonOption[] options)
    {
        _buttons = new List<ToggleButton>();
        _options = Array.Empty<ToggleButtonOption>();
        _label = new TextBlock { Padding = new Thickness(4), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        _buttonPanel = new WrapPanel { Orientation = Orientation.Horizontal };
        _hint = CreateHintTextBlock();

        _grid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            Margin = new Thickness(0, 4),
        };
        Border buttonGroup = new Border
        {
            Child = _buttonPanel,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        buttonGroup.Classes.Add(OptionGroupClass);
        _labelAndStrip = new LabelThenStripPanel(_label, buttonGroup, 100);
        Grid.SetRow(_hint, 1);
        _grid.Children.Add(_labelAndStrip);
        _grid.Children.Add(_hint);
        Content = _grid;

        SetOptions(options);
    }

    /// <summary>Creates a button's content for an option; null or no factory shows the option's name.</summary>
    public Func<ToggleButtonOption, Control?>? OptionContentFactory { get; set; }

    /// <summary>The buttons, for tests.</summary>
    internal IReadOnlyList<ToggleButton> Buttons => _buttons;

    /// <summary>Replaces the buttons when <paramref name="options"/> differs from the current set.</summary>
    public void SetOptions(ToggleButtonOption[] options)
    {
        if (options.SequenceEqual(_options))
        {
            return;
        }

        _options = options;
        _buttonPanel.Children.Clear();
        _buttons.Clear();
        foreach (ToggleButtonOption option in options)
        {
            ToggleButton button = new ToggleButton
            {
                Tag = option,
                Content = (object?)OptionContentFactory?.Invoke(option) ?? option.Name,
                // The WPF option button: 2px padding and a 1px border around the icon, no margin.
                MinWidth = 30,
                MinHeight = 30,
                Padding = new Thickness(2),
                // Pressing takes focus from a text field, whose commit runs on that press; applying
                // the option on the same press keeps the canvas from drawing the in-between state.
                ClickMode = ClickMode.Press,
            };
            ToolTip.SetTip(button, option.Name);
            button.Classes.Add(OptionClass);
            button.Click += HandleToggleClick;
            _buttons.Add(button);
            _buttonPanel.Children.Add(button);
        }
    }

    /// <inheritdoc/>
    protected override void OnInstanceMemberChanged()
    {
        _labelAndStrip.MaxLabelWidth = InstanceMember?.FirstGridLength ?? 100;
    }

    /// <inheritdoc/>
    public override void Refresh(bool forceRefreshEvenIfFocused = false)
    {
        if (InstanceMember == null)
        {
            return;
        }

        SuppressSettingProperty = true;
        _label.Text = DataUiText.InsertSpacesInCamelCase(InstanceMember.DisplayName);
        TrySetValueOnUi(InstanceMember.Value);
        RefreshHint(_hint);
        RefreshButtonAppearance();
        RefreshIsEnabled();
        SuppressSettingProperty = false;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TryGetValueOnUi(out object? result)
    {
        ToggleButton? pressed = _buttons.FirstOrDefault(button => button.IsChecked == true);
        result = (pressed?.Tag as ToggleButtonOption)?.Value;
        return pressed != null ? ApplyValueResult.Success : ApplyValueResult.UnknownError;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TrySetValueOnUi(object? value)
    {
        foreach (ToggleButton button in _buttons)
        {
            button.IsChecked = ((ToggleButtonOption)button.Tag!).Value.Equals(value);
        }
        return ApplyValueResult.Success;
    }

    /// <summary>Presses the button for <paramref name="option"/> and commits it, as a click does.</summary>
    internal void Press(ToggleButtonOption option)
    {
        ToggleButton button = _buttons.First(item => item.Tag == option);
        button.IsChecked = true;
        HandleToggleClick(button, new RoutedEventArgs());
    }

    private void HandleToggleClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton clicked)
        {
            return;
        }

        if (clicked.IsChecked == true)
        {
            foreach (ToggleButton other in _buttons.Where(button => button != clicked))
            {
                other.IsChecked = false;
            }
        }
        else
        {
            // Unpressing the current option is not allowed.
            clicked.IsChecked = true;
        }

        this.TrySetValueOnInstance();
        RefreshButtonAppearance();
    }

    private void RefreshButtonAppearance()
    {
        DataUiValueState state = InstanceMember?.ValueState ?? DataUiValueState.Custom;
        foreach (ToggleButton button in _buttons)
        {
            DataUiValueStateBrushes.ApplyBackground(button, state == DataUiValueState.Custom || button.IsChecked != true ? DataUiValueState.Custom : state);
        }
    }
}

/// <summary>
/// A list of strings edited as multi-line text, one entry per line, with the apply behavior of
/// <see cref="MultiLineTextBoxDisplay"/>.
/// </summary>
public class StringListTextBoxDisplay : MultiLineTextBoxDisplay
{
    private readonly StringListLogic _listLogic;

    /// <summary>Builds the displayer.</summary>
    public StringListTextBoxDisplay()
    {
        _listLogic = new StringListLogic();
        // Its old fixed 150 px; grows from there like the base editor.
        EditorTextBox.MinHeight = 150;
        // A wrapped line would read as two entries.
        EditorTextBox.TextWrapping = TextWrapping.NoWrap;
    }

    /// <summary>The text of the line under the caret.</summary>
    public string GetCurrentLineText() => _listLogic.GetLineAt(EditorTextBox.Text, EditorTextBox.CaretIndex);

    /// <inheritdoc/>
    protected override bool CanEdit(Type? propertyType) => propertyType == typeof(List<string>);

    /// <inheritdoc/>
    protected override string ConvertToText(object? value) =>
        value is List<string> lines ? _listLogic.JoinLines(lines) : string.Empty;

    /// <inheritdoc/>
    protected override object? ConvertFromText(string text) => _listLogic.ParseLines(text);
}

/// <summary>
/// An editable list (strings, ints, floats, or Vector2s): "+" adds an entry, double-click edits one,
/// Delete removes the selection, and Ctrl+C / Ctrl+V copy and paste entries.
/// </summary>
public class ListBoxDisplay : DataUiDisplayBase
{
    private readonly ListBoxDisplayLogic _listLogic;
    private readonly TextBlock _label;
    private readonly ListBox _listBox;
    private readonly Button _addButton;
    private readonly Grid _newEntryGrid;
    private readonly TextBox _newEntryTextBox;
    private readonly TextBlock _errorText;
    private readonly TextBlock _hint;
    private IList? _items;
    private int? _indexEditing;

    /// <summary>Builds the displayer.</summary>
    public ListBoxDisplay()
    {
        _listLogic = new ListBoxDisplayLogic();
        _label = new TextBlock { MinWidth = 100, Padding = new Thickness(4, 4, 4, 0), TextWrapping = TextWrapping.Wrap };
        _listBox = new ListBox { MinHeight = 40, MaxHeight = 200 };
        _listBox.KeyDown += HandleListBoxKeyDown;
        _listBox.DoubleTapped += (_, _) => BeginEditSelected();
        _addButton = new Button { Content = "+", MinWidth = 24, HorizontalContentAlignment = HorizontalAlignment.Center };
        _addButton.Click += (_, _) => ShowNewEntry();
        _newEntryTextBox = new TextBox();
        _newEntryTextBox.KeyDown += HandleNewEntryKeyDown;
        Button ok = new Button { Content = "OK" };
        ok.Click += (_, _) => AddOrReplace(_newEntryTextBox.Text ?? string.Empty);
        Button cancel = new Button { Content = "Cancel" };
        cancel.Click += (_, _) => CancelEntry();
        _newEntryGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), IsVisible = false };
        Grid.SetColumn(ok, 1);
        Grid.SetColumn(cancel, 2);
        _newEntryGrid.Children.Add(_newEntryTextBox);
        _newEntryGrid.Children.Add(ok);
        _newEntryGrid.Children.Add(cancel);
        _errorText = new TextBlock { Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        _hint = CreateHintTextBlock();

        StackPanel panel = new StackPanel();
        panel.Children.Add(_label);
        panel.Children.Add(_listBox);
        panel.Children.Add(_addButton);
        panel.Children.Add(_newEntryGrid);
        panel.Children.Add(_errorText);
        panel.Children.Add(_hint);
        Content = panel;

    }

    /// <summary>The entries shown, for tests.</summary>
    internal IList? Items => _items;

    /// <summary>The list, for tests.</summary>
    internal ListBox ListBox => _listBox;

    /// <summary>The index an in-progress edit replaces, or null when adding.</summary>
    internal int? IndexEditing => _indexEditing;

    /// <inheritdoc/>
    protected override void OnInstanceMemberChanged()
    {
        // A re-bound control must not keep editing a position the new list may not have (#4664).
        _newEntryGrid.IsVisible = false;
        _addButton.IsVisible = true;
        _errorText.IsVisible = false;
        _indexEditing = null;
        _listBox.ClearValue(TemplatedControl.BackgroundProperty);
    }

    /// <inheritdoc/>
    public override void Refresh(bool forceRefreshEvenIfFocused = false)
    {
        if (InstanceMember == null)
        {
            return;
        }

        SuppressSettingProperty = true;
        _label.Text = InstanceMember.DisplayName;
        DataUiValueStateBrushes.ApplyBackground(_listBox,
            InstanceMember.IsDefault ? DataUiValueState.Default : DataUiValueState.Custom);
        RefreshHint(_hint);
        TrySetValueOnUi(InstanceMember.Value);
        RefreshIsEnabled();
        SuppressSettingProperty = false;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TryGetValueOnUi(out object? result)
    {
        if (_items != null && _listLogic.TryReadList(_items, InstanceMember?.PropertyType, out object? list))
        {
            result = list;
            return ApplyValueResult.Success;
        }

        result = null;
        return ApplyValueResult.NotSupported;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TrySetValueOnUi(object? value)
    {
        // Edit a copy so nothing reaches the member until it is committed.
        _items = _listLogic.CreateEditableCopy(value, InstanceMember?.PropertyType);
        RebindItems();
        return ApplyValueResult.Success;
    }

    /// <summary>Adds <paramref name="text"/> (or replaces the entry being edited) and commits, as OK does.</summary>
    internal void AddOrReplace(string text)
    {
        if (_items != null)
        {
            string? error = _listLogic.AddOrReplace(_items, _indexEditing, text);
            _errorText.Text = error;
            _errorText.IsVisible = error != null;
        }

        _newEntryTextBox.Text = null;
        _newEntryGrid.IsVisible = false;
        _addButton.IsVisible = true;
        this.TrySetValueOnInstance();
        if (_indexEditing != null)
        {
            _indexEditing = null;
            Refresh();
        }
        RebindItems();
    }

    /// <summary>Starts editing the selected entry, as a double-click does.</summary>
    internal void BeginEditSelected()
    {
        if (InstanceMember?.IsReadOnly == true || _listBox.SelectedIndex < 0)
        {
            return;
        }

        _indexEditing = _listBox.SelectedIndex;
        ShowNewEntry();
        _newEntryTextBox.Text = ListBoxDisplayLogic.StripAngleBrackets(_listBox.SelectedItem?.ToString());
    }

    /// <summary>Removes the selected entry and commits, as Delete does.</summary>
    internal void RemoveSelected()
    {
        int index = _listBox.SelectedIndex;
        if (_items != null && index > -1 && index < _items.Count)
        {
            _items.RemoveAt(index);
        }
        this.TrySetValueOnInstance();
        RebindItems();
    }

    private void RebindItems()
    {
        _listBox.ItemsSource = null;
        _listBox.ItemsSource = _items;
    }

    private void ShowNewEntry()
    {
        _newEntryGrid.IsVisible = true;
        _addButton.IsVisible = false;
        _newEntryTextBox.Focus();
    }

    private void CancelEntry()
    {
        _newEntryTextBox.Text = null;
        _newEntryGrid.IsVisible = false;
        _addButton.IsVisible = true;
        _indexEditing = null;
    }

    private void HandleNewEntryKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            AddOrReplace(_newEntryTextBox.Text ?? string.Empty);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;
            CancelEntry();
        }
    }

    private async void HandleListBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (InstanceMember?.IsReadOnly == true)
        {
            return;
        }

        bool isCtrlDown = e.KeyModifiers.HasCommand();
        global::Avalonia.Input.Platform.IClipboard? clipboard = TopLevel.GetTopLevel(this)?.Clipboard;

        if (e.Key.IsDelete())
        {
            RemoveSelected();
        }
        else if (e.Key == Key.C && isCtrlDown && clipboard != null)
        {
            if (_listBox.SelectedItem is string selected && !string.IsNullOrEmpty(selected))
            {
                await clipboard.SetTextAsync(selected);
            }
        }
        else if (e.Key == Key.V && isCtrlDown && clipboard != null)
        {
            string? text = await global::Avalonia.Input.Platform.ClipboardExtensions.TryGetTextAsync(clipboard);
            if (!string.IsNullOrEmpty(text))
            {
                AddOrReplace(text);
            }
        }
    }
}

/// <summary>
/// A file path field with a picker button and a button that reveals the file. With
/// <see cref="FileChoices"/> set, the field is an editable drop-down of those files instead: a path
/// or URL can be typed (committed on Enter or focus loss, empty clears) or picked from the list.
/// The text box stays as the row's value holder and is out of the layout.
/// </summary>
public class FileSelectionDisplay : DataUiDisplayBase
{
    private readonly TextBoxDisplayLogic _textLogic;
    private readonly FilePickingLogic _filePickingLogic;
    private readonly Grid _grid;
    private readonly TextBlock _label;
    private readonly EditTrackingTextBox _textBox;
    private readonly ComboBox _choiceBox;
    private readonly Button _revealButton;
    private readonly TextBlock _hint;
    private Func<string?, IReadOnlyList<string>>? _fileChoices;
    private bool _isLoadingChoices;
    private string _shownChoiceText = string.Empty;

    /// <summary>Builds the displayer.</summary>
    public FileSelectionDisplay()
    {
        _filePickingLogic = new FilePickingLogic();
        _label = new TextBlock { Padding = new Thickness(4), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        _textBox = new EditTrackingTextBox { VerticalAlignment = VerticalAlignment.Stretch };
        _textBox.EditCommitRequested += HandleEditCommitRequested;
        _choiceBox = new FileChoiceComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            PlaceholderText = "(none)",
            IsEditable = true,
            ItemTemplate = new FuncDataTemplate<object>((choice, _) => new TextBlock
            {
                Text = choice?.ToString(),
                TextTrimming = TextTrimming.CharacterEllipsis,
                FontWeight = choice is FileChoiceHeader ? FontWeight.SemiBold : FontWeight.Normal,
            }),
        };
        _choiceBox.SelectionChanged += HandleChoiceSelected;
        _choiceBox.LostFocus += (_, _) => CommitTypedText();
        _choiceBox.AddHandler(KeyDownEvent, HandleChoiceKeyDown, RoutingStrategies.Tunnel);
        // The list is built as it opens, so a file the project started referencing since the row
        // was last refreshed is there, without walking the project on every refresh.
        _choiceBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == ComboBox.IsDropDownOpenProperty && e.NewValue is true)
            {
                LoadChoices();
            }
        };
        // The field and its buttons fill one Auto row, so the buttons match the field at any zoom.
        Button pickButton = new Button { Content = "...", MinWidth = 24, Margin = new Thickness(2, 0, 0, 0), VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };
        pickButton.Click += (_, _) => PickFile();
        _revealButton = new Button { Content = "↗", MinWidth = 24, Margin = new Thickness(1, 0, 0, 0), VerticalAlignment = VerticalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(_revealButton, "View file in the file manager");
        _revealButton.Click += (_, _) => Reveal();
        _hint = CreateHintTextBlock();

        _grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("100,*,Auto,Auto"),
            // A label that wraps spans the two star rows around the field's row, which split its
            // extra height, so the field and buttons keep their height and stay centered.
            RowDefinitions = new RowDefinitions("*,Auto,*,Auto"),
        };
        DataUiRowLayout.ConfigureLabelColumn(_grid.ColumnDefinitions[0], 100);
        DataUiRowLayout.ConfigureValueColumn(_grid.ColumnDefinitions[1], 44);
        Grid.SetRowSpan(_label, 3);
        Grid.SetColumn(_textBox, 1);
        Grid.SetColumn(_choiceBox, 1);
        Grid.SetColumn(pickButton, 2);
        Grid.SetColumn(_revealButton, 3);
        Grid.SetRow(_textBox, 1);
        Grid.SetRow(_choiceBox, 1);
        Grid.SetRow(pickButton, 1);
        Grid.SetRow(_revealButton, 1);
        Grid.SetRow(_hint, 3);
        Grid.SetColumnSpan(_hint, 4);
        _grid.Children.Add(_label);
        _grid.Children.Add(_textBox);
        _grid.Children.Add(pickButton);
        _grid.Children.Add(_revealButton);
        _grid.Children.Add(_hint);
        Content = _grid;

        _textLogic = AvaloniaDataUiTextBox.CreateLogic(this, _textBox);
    }

    /// <summary>The picker's filter, e.g. "Bitmap Font Generator Font|*.fnt".</summary>
    public string Filter
    {
        get => _filePickingLogic.Filter;
        set => _filePickingLogic.Filter = value;
    }

    /// <summary>When true, the picker button shows a folder-browse dialog instead of an open-file dialog.</summary>
    public bool IsFolderDialog
    {
        get => _filePickingLogic.IsFolderDialog;
        set => _filePickingLogic.IsFolderDialog = value;
    }

    /// <summary>
    /// The folder a relative path is revealed from, read on each reveal. Unset or null falls back to
    /// the process-wide <see cref="FilePickingLogic.FolderRelativeTo"/>.
    /// </summary>
    public Func<string?>? RevealRelativeTo
    {
        get => _filePickingLogic.RelativeToProvider;
        set => _filePickingLogic.RelativeToProvider = value;
    }

    /// <summary>
    /// The files the drop-down offers, given the row's current path. Called each time the list
    /// opens. Null leaves the row a text box.
    /// </summary>
    public Func<string?, IReadOnlyList<string>>? FileChoices
    {
        get => _fileChoices;
        set
        {
            _fileChoices = value;
            // Only one of the two fields is in the row, so the row has a single text field.
            _grid.Children.Remove(value != null ? _textBox : _choiceBox);
            if (!_grid.Children.Contains(value != null ? _choiceBox : _textBox))
            {
                _grid.Children.Add(value != null ? _choiceBox : _textBox);
            }
        }
    }

    /// <summary>
    /// The files that ship with the tool, listed under their own header after the project's files.
    /// Given the project files the list shows, it returns the names to offer. Called each time the
    /// list opens. Needs <see cref="FileChoices"/> and <see cref="ImportBuiltIn"/>.
    /// </summary>
    public Func<IReadOnlyList<string>, IReadOnlyList<string>>? BuiltInChoices { get; set; }

    /// <summary>
    /// Copies a built-in file, picked by name, into the project and returns the path to store, or
    /// null when it cannot be copied.
    /// </summary>
    public Func<string, string?>? ImportBuiltIn { get; set; }

    /// <summary>The drop-down of <see cref="FileChoices"/>, for tests.</summary>
    internal ComboBox ChoiceBox => _choiceBox;

    /// <summary>The path field, for tests.</summary>
    internal TextBox TextBox => _textBox;

    /// <summary>Shows the current path in the file manager, as the reveal button does.</summary>
    internal void Reveal() => _filePickingLogic.ShowInExplorer(_textBox.Text ?? string.Empty);

    /// <inheritdoc/>
    protected override void OnInstanceMemberChanged()
    {
        _textLogic.InstanceMember = InstanceMember;
        DataUiRowLayout.ConfigureLabelColumn(_grid.ColumnDefinitions[0], InstanceMember?.FirstGridLength ?? 100);
    }

    /// <inheritdoc/>
    public override void Refresh(bool forceRefreshEvenIfFocused = false)
    {
        if (InstanceMember == null)
        {
            return;
        }

        SuppressSettingProperty = true;
        _textLogic.RefreshDisplay(out _);
        RefreshHint(_hint);
        _label.Text = InstanceMember.DisplayName;
        RefreshRevealButton();
        RefreshIsEnabled();
        RefreshChoiceBox(forceRefreshEvenIfFocused);
        SuppressSettingProperty = false;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TrySetValueOnUi(object? valueOnInstance)
    {
        _textBox.Text = valueOnInstance?.ToString();
        return ApplyValueResult.Success;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TryGetValueOnUi(out object? value) => _textLogic.TryGetValueOnUi(out value);

    /// <summary>Shows the picker and commits the chosen path, as the "..." button does.</summary>
    internal void PickFile()
    {
        string? selected = _filePickingLogic.ShowOpenDialog();
        if (selected != null)
        {
            _textBox.Text = selected;
            _textLogic.TryApplyToInstance();
            RefreshRevealButton();
        }
    }

    private void HandleEditCommitRequested(object? sender, System.EventArgs e)
    {
        if (_textLogic.TryApplyToInstance() == ApplyValueResult.NotSupported)
        {
            SetIsEditable(false);
        }
        RefreshRevealButton();
    }

    // Commits a pick from the open list the way the picker button commits a picked file. Typed text
    // that happens to match an item waits for Enter or focus loss.
    private void HandleChoiceSelected(object? sender, SelectionChangedEventArgs e)
    {
        if (_isLoadingChoices || SuppressSettingProperty || !_choiceBox.IsDropDownOpen)
        {
            return;
        }

        if (_choiceBox.SelectedItem is string choice)
        {
            Commit(choice);
        }
        else if (_choiceBox.SelectedItem is BuiltInFileChoice builtIn)
        {
            // The import can open a prompt (a differing copy), which a still-open popup's light-dismiss
            // would swallow the first click into, so it runs once the pick has finished routing.
            Dispatcher.UIThread.Post(() => ImportAndCommit(builtIn.Name));
        }
    }

    // The copy's path becomes the value; a copy that cannot be made leaves the row as it was.
    private void ImportAndCommit(string name)
    {
        string? copiedPath = ImportBuiltIn?.Invoke(name);
        if (copiedPath != null)
        {
            Commit(copiedPath);
        }
        else
        {
            ShowValue();
        }
    }

    private void HandleChoiceKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !_choiceBox.IsDropDownOpen)
        {
            CommitTypedText();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && !_choiceBox.IsDropDownOpen)
        {
            ShowValue();
        }
        else if (e.Key == Key.Z && e.KeyModifiers.HasCommand())
        {
            // The tool's undo owns Ctrl+Z (Cmd+Z on macOS), not the text field's own.
            e.Handled = true;
        }
    }

    private void CommitTypedText()
    {
        // Replacing the items makes the ComboBox move focus and clear its text mid-load; that lost-focus
        // is not the user finishing an edit, so it must not commit the cleared text as an empty path.
        if (_isLoadingChoices)
        {
            return;
        }

        string typed = _choiceBox.Text ?? string.Empty;
        if (_fileChoices != null && typed != _shownChoiceText)
        {
            Commit(typed);
        }
    }

    // Applies the path as the picker button does, then shows what the row holds: a rejected path
    // (an unsupported extension) is put back by the commit and must not stay in the field.
    private void Commit(string path)
    {
        _textBox.Text = path;
        _textLogic.TryApplyToInstance();
        RefreshRevealButton();
        ShowValue();
    }

    private void ShowValue()
    {
        string? current = InstanceMember?.Value as string;
        ShowChoices(string.IsNullOrEmpty(current) ? Array.Empty<string>() : new[] { current }, string.IsNullOrEmpty(current) ? null : current);
    }

    /// <summary>Fills the drop-down from <see cref="FileChoices"/>, as opening it does.</summary>
    internal void LoadChoices()
    {
        if (_fileChoices == null)
        {
            return;
        }

        string? current = string.IsNullOrEmpty(_textBox.Text) ? null : _textBox.Text;
        IReadOnlyList<string> projectFiles = _fileChoices(current);
        IReadOnlyList<string> builtIn = BuiltInChoices?.Invoke(projectFiles) ?? Array.Empty<string>();
        if (builtIn.Count == 0)
        {
            ShowChoices(projectFiles, current);
            return;
        }

        // Two sections, so a shipped file reads as separate from the project's own copy of it.
        List<object> choices = new List<object>();
        if (projectFiles.Count > 0)
        {
            choices.Add(new FileChoiceHeader("Project"));
            choices.AddRange(projectFiles);
        }
        choices.Add(new FileChoiceHeader("Built-in"));
        choices.AddRange(builtIn.Select(name => new BuiltInFileChoice(name)));
        ShowChoices(choices, current);
    }

    // Between refreshes the drop-down holds only the row's own value; the list is loaded as it opens.
    // A field the user is typing in keeps its text unless the refresh is forced.
    private void RefreshChoiceBox(bool force)
    {
        if (_fileChoices == null || _choiceBox.IsDropDownOpen || (!force && _choiceBox.IsKeyboardFocusWithin))
        {
            return;
        }

        string? current = string.IsNullOrEmpty(_textBox.Text) ? null : _textBox.Text;
        ShowChoices(current == null ? Array.Empty<string>() : new[] { current }, current);
        // Only the default state is tinted, as the other drop-downs do.
        DataUiValueStateBrushes.ApplyBackground(_choiceBox,
            InstanceMember?.IsDefault == true ? DataUiValueState.Default : DataUiValueState.Custom);
    }

    private void ShowChoices(IReadOnlyList<object> choices, string? current)
    {
        _isLoadingChoices = true;
        _choiceBox.ItemsSource = choices;
        _choiceBox.SelectedItem = current;
        _choiceBox.Text = current ?? string.Empty;
        _shownChoiceText = current ?? string.Empty;
        _isLoadingChoices = false;
    }

    private void RefreshRevealButton()
    {
        _revealButton.IsEnabled = !string.IsNullOrEmpty(InstanceMember?.Value as string);
    }
}

/// <summary>A section title in a file drop-down. It is shown but cannot be picked.</summary>
internal sealed class FileChoiceHeader
{
    private readonly string _text;

    public FileChoiceHeader(string text)
    {
        _text = text;
    }

    public override string ToString() => _text;
}

/// <summary>A file that ships with the tool, listed in a file drop-down by name.</summary>
internal sealed class BuiltInFileChoice
{
    public BuiltInFileChoice(string name)
    {
        Name = name;
    }

    public string Name { get; }

    public override string ToString() => Name;
}

/// <summary>The file drop-down's list: section headers are disabled so only files can be picked.</summary>
internal sealed class FileChoiceComboBox : WheelIgnoringComboBox
{
    protected override Type StyleKeyOverride => typeof(ComboBox);

    protected override void PrepareContainerForItemOverride(Control container, object? item, int index)
    {
        base.PrepareContainerForItemOverride(container, item, index);
        container.IsEnabled = item is not FileChoiceHeader;
    }
}

/// <summary>
/// An ordered list of file paths with Add (through the picker), Remove, Up, and Down. Order is
/// meaningful, e.g. localization files merge last-write-wins.
/// </summary>
public class MultiFileDisplay : DataUiDisplayBase
{
    private readonly MultiFileDisplayLogic _fileListLogic;
    private readonly FilePickingLogic _filePickingLogic;
    private readonly TextBlock _label;
    private readonly ListBox _listBox;
    private readonly Button _removeButton;
    private readonly Button _upButton;
    private readonly Button _downButton;
    private readonly TextBlock _hint;

    /// <summary>Builds the displayer.</summary>
    public MultiFileDisplay()
    {
        _fileListLogic = new MultiFileDisplayLogic();
        _filePickingLogic = new FilePickingLogic();
        _label = new TextBlock { MinWidth = 100, Padding = new Thickness(4, 4, 4, 0), TextWrapping = TextWrapping.Wrap };
        _listBox = new ListBox { MinHeight = 40, MaxHeight = 200 };
        _listBox.SelectionChanged += (_, _) => RefreshButtonVisibility();
        _listBox.KeyDown += (_, e) =>
        {
            if (e.Key.IsDelete() && InstanceMember?.IsReadOnly != true)
            {
                RemoveSelected();
                e.Handled = true;
            }
        };
        Button addButton = new Button { Content = "Add..." };
        addButton.Click += (_, _) => AddFile();
        _removeButton = new Button { Content = "Remove", IsVisible = false };
        _removeButton.Click += (_, _) => RemoveSelected();
        _upButton = new Button { Content = "Up", IsVisible = false };
        _upButton.Click += (_, _) => MoveSelected(-1);
        _downButton = new Button { Content = "Down", IsVisible = false };
        _downButton.Click += (_, _) => MoveSelected(1);
        _hint = CreateHintTextBlock();

        StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(0, 2) };
        buttons.Children.Add(addButton);
        buttons.Children.Add(_removeButton);
        buttons.Children.Add(_upButton);
        buttons.Children.Add(_downButton);

        StackPanel panel = new StackPanel();
        panel.Children.Add(_label);
        panel.Children.Add(_listBox);
        panel.Children.Add(buttons);
        panel.Children.Add(_hint);
        Content = panel;
    }

    /// <summary>The picker's filter.</summary>
    public string Filter
    {
        get => _filePickingLogic.Filter;
        set => _filePickingLogic.Filter = value;
    }

    /// <summary>The list, for tests.</summary>
    internal ListBox ListBox => _listBox;

    /// <inheritdoc/>
    public override void Refresh(bool forceRefreshEvenIfFocused = false)
    {
        if (InstanceMember == null)
        {
            return;
        }

        SuppressSettingProperty = true;
        _label.Text = InstanceMember.DisplayName;
        RefreshHint(_hint);
        TrySetValueOnUi(InstanceMember.Value);
        RefreshIsEnabled();
        DataUiValueStateBrushes.ApplyBackground(_listBox,
            InstanceMember.IsDefault ? DataUiValueState.Default : DataUiValueState.Custom);
        SuppressSettingProperty = false;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TrySetValueOnUi(object? value)
    {
        _fileListLogic.SetEntries(value);
        Rebind(selectIndex: null);
        return ApplyValueResult.Success;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TryGetValueOnUi(out object? result)
    {
        result = _fileListLogic.GetValue();
        return ApplyValueResult.Success;
    }

    /// <summary>Adds a picked file and commits, as Add does.</summary>
    internal void AddFile()
    {
        string? selected = _filePickingLogic.ShowOpenDialog();
        if (!string.IsNullOrEmpty(selected))
        {
            _fileListLogic.Entries.Add(selected);
            Commit(selectIndex: null);
        }
    }

    /// <summary>Moves the selection by <paramref name="direction"/> and commits, keeping it selected.</summary>
    internal void MoveSelected(int direction)
    {
        if (_fileListLogic.Move(_listBox.SelectedIndex, direction, out int newIndex))
        {
            Commit(newIndex);
        }
    }

    private void RemoveSelected()
    {
        if (_fileListLogic.RemoveAt(_listBox.SelectedIndex))
        {
            Commit(selectIndex: null);
        }
    }

    private void Commit(int? selectIndex)
    {
        this.TrySetValueOnInstance();
        Rebind(selectIndex);
    }

    private void Rebind(int? selectIndex)
    {
        _listBox.ItemsSource = null;
        _listBox.ItemsSource = _fileListLogic.Entries.ToList();
        if (selectIndex is int index && index >= 0 && index < _fileListLogic.Entries.Count)
        {
            _listBox.SelectedIndex = index;
        }
        RefreshButtonVisibility();
    }

    private void RefreshButtonVisibility()
    {
        int selectedIndex = _listBox.SelectedIndex;
        _removeButton.IsVisible = _fileListLogic.IsRemoveVisible(selectedIndex);
        _upButton.IsVisible = _fileListLogic.IsMoveVisible(selectedIndex);
        _downButton.IsVisible = _fileListLogic.IsMoveVisible(selectedIndex);
    }
}
