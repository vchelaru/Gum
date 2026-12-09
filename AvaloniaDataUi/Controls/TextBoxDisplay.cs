using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using WpfDataUi;
using WpfDataUi.Controls;
using WpfDataUi.DataTypes;

namespace AvaloniaDataUi.Controls;

/// <summary>
/// A labeled text field for any type the text logic can parse, with an optional "Is Null" check
/// box for nullable types and click-and-drag over the label to scrub numbers. The drag uses pointer
/// capture and relative movement; the cursor is never moved.
/// </summary>
public class TextBoxDisplay : DataUiDisplayBase, ISetDefaultable
{
    private const double FieldMinWidth = 44;

    private readonly TextBoxDisplayLogic _logic;
    private readonly LabelDragScrubLogic _scrubLogic;
    private readonly Grid _grid;
    private readonly TextBlock _label;
    // Fills the label column with a hit-testable background so a scrub starts anywhere left of the field.
    private readonly Border _labelHost;
    private readonly EditTrackingTextBox _textBox;
    private readonly CheckBox _nullableCheckBox;
    private readonly TextBlock _hint;
    private ApplyValueResult? _lastApplyValueResult;
    private bool _isInSet;
    private Point? _dragLastPosition;
    private bool _hasScrubbed;

    /// <summary>Builds the displayer.</summary>
    public TextBoxDisplay()
    {
        _label = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
        };
        _labelHost = new Border
        {
            Background = global::Avalonia.Media.Brushes.Transparent,
            Child = _label,
        };
        CapturedPointerDrag.Attach(_labelHost, TryBeginLabelScrub, HandleLabelScrubMoved, EndLabelScrub);

        _textBox = new EditTrackingTextBox { VerticalAlignment = VerticalAlignment.Center };
        _textBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TemplatedControl.PaddingProperty)
            {
                MatchLabelPaddingToField();
            }
        };
        MatchLabelPaddingToField();
        _textBox.GotFocus += (_, _) => RefreshPlaceholderText();
        _textBox.EditCommitRequested += HandleEditCommitRequested;
        _textBox.LostFocus += HandleTextBoxLostFocus;

        _nullableCheckBox = new CheckBox
        {
            Content = "Is Null",
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(4, 0, 0, 0),
            IsVisible = false,
        };
        _nullableCheckBox.IsCheckedChanged += HandleNullableCheckBoxChanged;

        _hint = CreateHintTextBlock();

        _grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("100,*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto"),
        };
        DataUiRowLayout.ConfigureLabelColumn(_grid.ColumnDefinitions[0], 100);
        DataUiRowLayout.ConfigureValueColumn(_grid.ColumnDefinitions[1], FieldMinWidth);
        Grid.SetColumn(_textBox, 1);
        Grid.SetColumn(_nullableCheckBox, 2);
        Grid.SetRow(_hint, 2);
        Grid.SetColumnSpan(_hint, 3);
        _grid.Children.Add(_labelHost);
        _grid.Children.Add(_textBox);
        _grid.Children.Add(_nullableCheckBox);
        _grid.Children.Add(_hint);
        Content = _grid;

        _logic = AvaloniaDataUiTextBox.CreateLogic(this, _textBox);
        _scrubLogic = new LabelDragScrubLogic();
        LabelDragValueRounding = 1;
        LabelDragChangeMultiplier = 1;
        EnableLabelDragValueChange = true;

    }

    /// <summary>The resolution a label drag snaps to; null does not snap.</summary>
    public decimal? LabelDragValueRounding { get; set; }

    /// <summary>How far one unit of pointer movement changes the value.</summary>
    public decimal LabelDragChangeMultiplier { get; set; }

    /// <summary>Whether dragging over the label scrubs a numeric value.</summary>
    public bool EnableLabelDragValueChange { get; set; }

    /// <summary>Optional inclusive lower bound, applied on every write.</summary>
    public double? MinValue
    {
        get => _logic.MinValue.HasValue ? (double)_logic.MinValue.Value : null;
        set => _logic.MinValue = value.HasValue ? (decimal)value.Value : null;
    }

    /// <summary>Optional inclusive upper bound, applied on every write.</summary>
    public double? MaxValue
    {
        get => _logic.MaxValue.HasValue ? (double)_logic.MaxValue.Value : null;
        set => _logic.MaxValue = value.HasValue ? (decimal)value.Value : null;
    }

    /// <summary>The text of the "Is Null" check box shown for nullable types.</summary>
    public string NullCheckboxText
    {
        get => _nullableCheckBox.Content?.ToString() ?? string.Empty;
        set => _nullableCheckBox.Content = value;
    }

    /// <summary>Puts the text field on its own row under the label.</summary>
    public bool IsAboveBelowLayout
    {
        get => Grid.GetRow(_textBox) == 1;
        set
        {
            Grid.SetRow(_textBox, value ? 1 : 0);
            Grid.SetColumn(_textBox, value ? 0 : 1);
            Grid.SetColumnSpan(_textBox, value ? 3 : 1);
        }
    }

    /// <inheritdoc/>
    public override double CompactMinimumWidth
    {
        get
        {
            // The label unwrapped, plus the narrowest the field is allowed to get.
            _label.Measure(Size.Infinity);
            return _label.DesiredSize.Width + FieldMinWidth;
        }
    }

    /// <summary>The text field, for tests and subclasses.</summary>
    protected internal TextBox TextBox => _textBox;

    /// <summary>The label area a numeric scrub starts from, for tests.</summary>
    internal Control LabelHost => _labelHost;

    /// <inheritdoc/>
    protected override void OnInstanceMemberChanged()
    {
        _logic.InstanceMember = InstanceMember;
        _lastApplyValueResult = null;
        ConfigureLabelColumn();
        _textBox.ClearValue(TemplatedControl.BackgroundProperty);
    }

    /// <inheritdoc/>
    protected override void OnIsCompactChanged() => ConfigureLabelColumn();

    private void ConfigureLabelColumn()
    {
        if (IsCompact)
        {
            DataUiRowLayout.ConfigureCompactLabelColumn(_grid.ColumnDefinitions[0]);
        }
        else
        {
            DataUiRowLayout.ConfigureLabelColumn(_grid.ColumnDefinitions[0], InstanceMember?.FirstGridLength ?? 100);
        }
    }

    /// <inheritdoc/>
    public override void Refresh(bool forceRefreshEvenIfFocused = false)
    {
        if (InstanceMember == null)
        {
            return;
        }

        // Don't replace the text under the caret while the user is editing, unless the value is default.
        bool canRefresh = !_textBox.IsFocused || forceRefreshEvenIfFocused || InstanceMember.IsDefault;
        canRefresh = canRefresh && !_isInSet;

        if (!canRefresh)
        {
            return;
        }

        SuppressSettingProperty = true;

        _logic.RefreshDisplay(out object? valueOnInstance);

        _label.Text = InstanceMember.DisplayName;
        RefreshHint(_hint);
        RefreshIsEnabled(valueOnInstance, forceNullableEnable: false);

        SuppressSettingProperty = false;

        _labelHost.Cursor = _logic.IsNumeric ? new Cursor(StandardCursorType.SizeWestEast) : null;
        _nullableCheckBox.IsVisible = IsDisplayedTypeNullable();
    }

    /// <inheritdoc/>
    public override ApplyValueResult TrySetValueOnUi(object? valueOnInstance)
    {
        if (!_logic.IsInApplicationToInstance)
        {
            _nullableCheckBox.IsChecked = valueOnInstance == null;
        }
        _textBox.Text = _logic.ConvertNumberToString(valueOnInstance);

        RefreshPlaceholderText();
        _nullableCheckBox.IsVisible = IsDisplayedTypeNullable();

        return ApplyValueResult.Success;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TryGetValueOnUi(out object? value)
    {
        if (_nullableCheckBox.IsVisible && _nullableCheckBox.IsChecked == true)
        {
            value = null;
            return ApplyValueResult.Success;
        }

        return _logic.TryGetValueOnUi(out value);
    }

    /// <inheritdoc/>
    public void SetToDefault()
    {
        // So focus loss doesn't write the old text back.
        _logic.HasUserChangedAnything = false;
        _logic.TextAtStartOfEditing = _textBox.Text ?? string.Empty;
        _textBox.AcceptText();
    }

    // The label takes the field's vertical padding, so both texts center on the same line whatever the
    // theme pads the field by.
    private void MatchLabelPaddingToField()
    {
        _label.Padding = new Thickness(4, _textBox.Padding.Top, 4, _textBox.Padding.Bottom);
    }

    private bool IsDisplayedTypeNullable()
    {
        Type? type = InstanceMember?.PropertyType;
        return type != null && Nullable.GetUnderlyingType(type) != null;
    }

    private void RefreshPlaceholderText()
    {
        if (_textBox.IsFocused || InstanceMember?.IsIndeterminate == true)
        {
            // An indeterminate multi-selection shows a blank field; "<NULL>" would imply unset.
            _textBox.Watermark = null;
            return;
        }

        TryGetValueOnUi(out object? value);
        _textBox.Watermark = value == null ? "<NULL>" : null;
    }

    private void RefreshIsEnabled(object? valueOnInstance, bool forceNullableEnable)
    {
        if (_lastApplyValueResult == ApplyValueResult.NotSupported || InstanceMember?.IsReadOnly == true)
        {
            SetIsEditable(false);
            return;
        }

        // A null nullable value keeps the field disabled until "Is Null" is cleared.
        _textBox.IsEnabled = !IsDisplayedTypeNullable() || forceNullableEnable || valueOnInstance != null;
        SetIsEditable(true);
    }

    private void HandleEditCommitRequested(object? sender, EventArgs e)
    {
        // Clamp on tab-away as Enter does.
        _logic.ClampTextBoxValuesToMinMax();
        _lastApplyValueResult = _logic.TryApplyToInstance();
    }

    private void HandleTextBoxLostFocus(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        RefreshPlaceholderText();
        TryGetValueOnUi(out object? valueOnInstance);
        RefreshIsEnabled(valueOnInstance, forceNullableEnable: false);
    }

    private void HandleNullableCheckBoxChanged(object? sender, global::Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (SuppressSettingProperty || InstanceMember == null)
        {
            return;
        }

        if (_nullableCheckBox.IsChecked == false)
        {
            Type? propertyType = this.GetPropertyType();
            Type? underlyingType = propertyType == null ? null : Nullable.GetUnderlyingType(propertyType);
            if (underlyingType != null)
            {
                TrySetValueOnUi(Activator.CreateInstance(underlyingType));
            }
        }

        _isInSet = true;
        _lastApplyValueResult = _logic.TryApplyToInstance();
        TryGetValueOnUi(out object? newValue);
        RefreshIsEnabled(newValue, forceNullableEnable: _nullableCheckBox.IsChecked == false);
        _isInSet = false;
    }

    #region Label scrubbing

    private bool TryBeginLabelScrub(PointerPressedEventArgs e)
    {
        if (!_logic.IsNumeric || !EnableLabelDragValueChange)
        {
            return false;
        }

        if (TryGetValueOnUi(out object? value) != ApplyValueResult.Success || _logic.InstancePropertyType is not Type propertyType)
        {
            return false;
        }

        _scrubLogic.Begin(value, propertyType);
        _dragLastPosition = e.GetPosition(this);
        _hasScrubbed = false;
        _labelHost.Background = ScrubHighlightBrush;
        return true;
    }

    private static readonly global::Avalonia.Media.IBrush ScrubHighlightBrush =
        new global::Avalonia.Media.SolidColorBrush(global::Avalonia.Media.Color.Parse("#40808080")).ToImmutable();

    private void HandleLabelScrubMoved(PointerEventArgs e)
    {
        if (_dragLastPosition == null)
        {
            return;
        }

        Point position = e.GetPosition(this);
        double difference = position.X - _dragLastPosition.Value.X;
        _dragLastPosition = position;

        if (difference == 0)
        {
            return;
        }

        ApplyScrub(difference);
        _hasScrubbed = true;
    }

    /// <summary>Applies one horizontal scrub step of <paramref name="difference"/> units as an intermediate edit.</summary>
    internal void ApplyScrub(double difference)
    {
        double rounded = _scrubLogic.ApplyDelta(difference, LabelDragChangeMultiplier,
            LabelDragValueRounding, _logic.MinValue, _logic.MaxValue);

        if (TryGetValueOnUi(out _) == ApplyValueResult.Success)
        {
            // Scrubbing from null clears "Is Null"; its handler would commit that as a separate full edit.
            SuppressSettingProperty = true;
            TrySetValueOnUi(rounded);
            SuppressSettingProperty = false;
            // A scrub is a user edit; the text box does not report programmatic text as one.
            _logic.HasUserChangedAnything = true;
            _lastApplyValueResult = _logic.TryApplyToInstance(SetPropertyCommitType.Intermediate);
        }
    }

    private void EndLabelScrub()
    {
        _dragLastPosition = null;
        _labelHost.Background = global::Avalonia.Media.Brushes.Transparent;
        if (_hasScrubbed)
        {
            _hasScrubbed = false;
            _lastApplyValueResult = _logic.TryApplyToInstance(SetPropertyCommitType.Full);
        }
    }

    /// <summary>Starts a scrub at the field's current value, for tests.</summary>
    internal void BeginScrub()
    {
        TryGetValueOnUi(out object? value);
        if (_logic.InstancePropertyType is Type propertyType)
        {
            _scrubLogic.Begin(value, propertyType);
        }
    }

    /// <summary>Commits a scrub as a full edit, for tests.</summary>
    internal void EndScrub()
    {
        _lastApplyValueResult = _logic.TryApplyToInstance(SetPropertyCommitType.Full);
    }

    #endregion
}
