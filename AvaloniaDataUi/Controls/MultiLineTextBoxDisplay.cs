using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using WpfDataUi;
using WpfDataUi.Controls;
using WpfDataUi.DataTypes;

namespace AvaloniaDataUi.Controls;

/// <summary>
/// A multi-line string editor. Enter inserts a line; edits apply on focus loss, Ctrl+Enter (Cmd+Enter
/// on macOS), or the Apply button, which shows only while edits are unapplied. Escape reverts
/// unapplied edits. A member with a <see cref="InstanceMember.ValuePreview"/> shows each unapplied
/// edit through it as it is typed.
/// Subclasses change how the member's value maps to and from the text.
/// </summary>
public class MultiLineTextBoxDisplay : DataUiDisplayBase
{
    private readonly Grid _grid;
    private readonly TextBlock _label;
    private readonly TextBox _textBox;
    private readonly TextBlock _hint;
    private string _appliedText;
    // True while the member's preview shows text that is not applied.
    private bool _isPreviewing;
    private bool _isShowingValue;
    private bool _isApplying;

    /// <summary>Builds the displayer.</summary>
    public MultiLineTextBoxDisplay()
    {
        _appliedText = string.Empty;
        _label = new TextBlock
        {
            Padding = new Thickness(4, 4, 4, 0),
            VerticalAlignment = VerticalAlignment.Top,
            TextWrapping = TextWrapping.Wrap,
        };
        _textBox = new TextBox
        {
            MinWidth = 60,
            // Grows with its text from its old fixed height to MaxVisibleLines, then scrolls. The
            // minimum is in pixels because line height differs per OS font.
            MinHeight = 65,
            MaxLines = MaxVisibleLines,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalContentAlignment = VerticalAlignment.Top,
        };
        _textBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty)
            {
                RefreshApplyButton();
                PreviewTypedText();
            }
        };
        _textBox.LostFocus += (_, _) => Apply();
        // Tunnel so the apply gesture is handled before the text box inserts a line.
        _textBox.AddHandler(KeyDownEvent, HandleTextBoxKeyDown, RoutingStrategies.Tunnel);

        // Not focusable, so clicking it leaves the caret in the text box and Tab skips it.
        ApplyButton = new Button
        {
            Content = "Apply",
            Focusable = false,
            IsTabStop = false,
            IsVisible = false,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0),
        };
        ToolTip.SetTip(ApplyButton, ApplyToolTip(PlatformKeyModifiers.Command));
        ApplyButton.Click += (_, _) => Apply();

        _hint = CreateHintTextBlock();

        // The editor takes its own full-width row under the label. The button sits on the label row,
        // so showing it neither covers the text or scroll bars nor pushes the rows below. The label
        // takes the whole row less the button, so it wraps only when that is too narrow for it.
        _grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto"),
        };
        Grid.SetRow(_textBox, 1);
        Grid.SetColumnSpan(_textBox, 2);
        Grid.SetColumn(ApplyButton, 1);
        Grid.SetRow(_hint, 2);
        Grid.SetColumnSpan(_hint, 2);
        _grid.Children.Add(_label);
        _grid.Children.Add(ApplyButton);
        _grid.Children.Add(_textBox);
        _grid.Children.Add(_hint);
        Content = _grid;
    }

    /// <summary>The most lines the editor grows to before it scrolls.</summary>
    public const int MaxVisibleLines = 15;

    /// <summary>Applies unapplied edits; visible only while there are some.</summary>
    public Button ApplyButton { get; }

    /// <summary>The text editor.</summary>
    public TextBox EditorTextBox => _textBox;

    /// <summary>The text shown for <paramref name="value"/>.</summary>
    protected virtual string ConvertToText(object? value) => value as string ?? string.Empty;

    /// <summary>Whether the member's type is one this editor can write.</summary>
    protected virtual bool CanEdit(System.Type? propertyType) => propertyType == typeof(string);

    /// <summary>The value written for <paramref name="text"/>.</summary>
    protected virtual object? ConvertFromText(string text) => text;

    /// <inheritdoc/>
    protected override void OnInstanceMemberChanging()
    {
        // The row moves to another member (or instance) with the edit unapplied: the edit belongs to
        // the old one, so it is dropped and the next refresh shows the new member's value.
        EndPreview();
        ShowText(_appliedText);
        RefreshApplyButton();
        base.OnInstanceMemberChanging();
    }

    /// <inheritdoc/>
    protected override void OnInstanceMemberChanged()
    {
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
        _label.Text = InstanceMember.DisplayName;
        DataUiValueStateBrushes.ApplyBackground(_textBox, InstanceMember.ValueState);
        RefreshHint(_hint);
        // A value refresh while the user is typing (a canvas move, another row's commit) keeps the
        // unapplied text and its preview; leaving the field applies it, Escape reverts it.
        bool isEditing = _textBox.IsFocused && !_isApplying && (_textBox.Text ?? string.Empty) != _appliedText;
        if (!isEditing || forceRefreshEvenIfFocused)
        {
            TrySetValueOnUi(InstanceMember.Value);
        }
        RefreshIsEnabled();
        SuppressSettingProperty = false;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TryGetValueOnUi(out object? result)
    {
        if (CanEdit(InstanceMember?.PropertyType))
        {
            result = ConvertFromText(_textBox.Text ?? string.Empty);
            return ApplyValueResult.Success;
        }

        result = null;
        return ApplyValueResult.NotSupported;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TrySetValueOnUi(object? value)
    {
        // Set the baseline first so the text change this raises doesn't read as an edit.
        // A new value replaces any unapplied edit, so the preview goes too.
        EndPreview();
        _appliedText = ConvertToText(value);
        ShowText(_appliedText);
        RefreshApplyButton();
        return ApplyValueResult.Success;
    }

    private void Apply()
    {
        // Compared against the applied text rather than tracked through TextChanged, so a
        // refresh's programmatic text never reads as a user edit (which would override an
        // inherited value).
        ApplyValueResult result = ApplyValueResult.Skipped;
        if ((_textBox.Text ?? string.Empty) != _appliedText)
        {
            // The commit's own refresh shows what was saved (a reference line expands), so it is not
            // held back as a refresh during typing is.
            _isApplying = true;
            try
            {
                result = this.TrySetValueOnInstance();
            }
            finally
            {
                _isApplying = false;
            }
            if (result is ApplyValueResult.Success or ApplyValueResult.Skipped)
            {
                // The commit may rewrite the text (reference expansion), which refreshes it.
                _appliedText = _textBox.Text ?? string.Empty;
            }
            else if (InstanceMember != null)
            {
                // Refused: the box, the Apply button and the preview all go back to what the data holds.
                TrySetValueOnUi(InstanceMember.Value);
            }
        }
        if (result == ApplyValueResult.Success)
        {
            // The commit itself put the value on the canvas.
            _isPreviewing = false;
        }
        else
        {
            EndPreview();
        }
        RefreshApplyButton();
    }

    private void PreviewTypedText()
    {
        if (_isShowingValue || SuppressSettingProperty || InstanceMember?.ValuePreview is not { } preview
            || !CanEdit(InstanceMember.PropertyType))
        {
            return;
        }
        _isPreviewing = true;
        preview.Show(ConvertFromText(_textBox.Text ?? string.Empty));
    }

    private void EndPreview()
    {
        if (_isPreviewing)
        {
            _isPreviewing = false;
            InstanceMember?.ValuePreview?.Revert();
        }
    }

    private void ShowText(string text)
    {
        _isShowingValue = true;
        try
        {
            _textBox.Text = text;
        }
        finally
        {
            _isShowingValue = false;
        }
    }

    private void HandleTextBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (IsApplyGesture(e.Key, e.KeyModifiers, PlatformKeyModifiers.Command))
        {
            Apply();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && (_textBox.Text ?? string.Empty) != _appliedText)
        {
            ShowText(_appliedText);
            RefreshApplyButton();
            EndPreview();
            e.Handled = true;
        }
    }

    /// <summary>Whether <paramref name="key"/> with <paramref name="modifiers"/> applies the edit: Enter with the command modifier.</summary>
    public static bool IsApplyGesture(Key key, KeyModifiers modifiers, KeyModifiers commandModifiers) =>
        key == Key.Enter && modifiers.HasFlag(commandModifiers);

    /// <summary>The Apply button's tooltip, naming the apply gesture for <paramref name="commandModifiers"/>.</summary>
    public static string ApplyToolTip(KeyModifiers commandModifiers) =>
        commandModifiers == KeyModifiers.Meta ? "Apply (⌘Enter)" : "Apply (Ctrl+Enter)";

    private void RefreshApplyButton()
    {
        ApplyButton.IsVisible = (_textBox.Text ?? string.Empty) != _appliedText;
    }
}
