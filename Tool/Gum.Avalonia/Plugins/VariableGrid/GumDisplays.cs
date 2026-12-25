using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Gum.Avalonia.Plugins.TreeView;
using AvaloniaDataUi.Controls;
using Gum.Avalonia.Themes;
using Gum.Controls.DataUi;
using Gum.Plugins.InternalPlugins.VariableGrid;
using Gum.Services;
using WpfDataUi;
using WpfDataUi.Controls;
using WpfDataUi.DataTypes;
using DrawingColor = System.Drawing.Color;
using Avalonia.Data;
using Avalonia.Data.Converters;

namespace Gum.Avalonia.Plugins.VariableGrid;

/// <summary>
/// A toggle-button editor over one of the shared <see cref="VariableGridToggleOptions"/> sets, with
/// the tool's icons. Subclasses pick the set.
/// </summary>
public abstract class GumToggleOptionDisplay : ToggleButtonOptionDisplay
{
    /// <summary>Builds the editor over the subclass's options.</summary>
    protected GumToggleOptionDisplay()
    {
        OptionContentFactory = CreateOptionContent;
        SetOptions(GetToggleOptions());
    }

    /// <summary>The shared option sets.</summary>
    protected static VariableGridToggleOptions ToggleOptions => Locator.GetRequiredService<VariableGridToggleOptions>();

    /// <summary>Whether the options depend on the selection and are re-read on every refresh.</summary>
    protected virtual bool RefreshOptionsOnRefresh => false;

    /// <summary>The options to show.</summary>
    protected abstract ToggleButtonOption[] GetToggleOptions();

    /// <inheritdoc/>
    public override void Refresh(bool forceRefreshEvenIfFocused = false)
    {
        if (RefreshOptionsOnRefresh)
        {
            SetOptions(GetToggleOptions());
        }
        base.Refresh(forceRefreshEvenIfFocused);
    }

    /// <inheritdoc/>
    public override ApplyValueResult TrySetValueOnUi(object? value) =>
        base.TrySetValueOnUi(VariableGridToggleOptions.GetShownValue(GetToggleOptions(), value));

    // The WPF ToggleDisplayIcon size: 2.333 times the base font, 28px at the default 12.
    private static readonly IValueConverter OptionIconSize = GumChromeStyles.ScaleFontSize(7.0 / 3.0);

    private static Binding OptionIconSizeBinding() => new Binding(nameof(Window.FontSize))
    {
        RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(Window) },
        Converter = OptionIconSize,
    };

    private static Control SizeAsOptionIcon(Control icon)
    {
        Binding size = OptionIconSizeBinding();
        icon.Bind(Layoutable.WidthProperty, size);
        icon.Bind(Layoutable.HeightProperty, size);
        return icon;
    }

    // Gum icon, then Fluent icon (the WPF head's ToggleButtonOptionDisplayOptionContentTemplate), then
    // the legacy PNG; the first two follow the theme foreground, the PNG does not.
    private static Control? CreateOptionContent(ToggleButtonOption option)
    {
        if (option.GumIconName != null)
        {
            Control? icon = GumIcon.Create(option.GumIconName);
            if (icon != null)
            {
                return SizeAsOptionIcon(icon);
            }
        }

        // FluentIcons 2 spells the text box glyphs TextBox..., the shared option table (also read by the
        // WPF head on FluentIcons 1) still says Textbox....
        if (option.IconName != null && Enum.TryParse(option.IconName.Replace("Textbox", "TextBox"), out FluentIcons.Common.Icon fluentIcon))
        {
            return GumFluentIcons.Create(fluentIcon, OptionIconSizeBinding());
        }

        if (option.ImagePath != null)
        {
            string path = System.IO.Path.Combine(AppContext.BaseDirectory, option.ImagePath);
            if (File.Exists(path))
            {
                return SizeAsOptionIcon(new Image { Source = new Bitmap(path) });
            }
        }

        return null;
    }
}

/// <summary>X units toggles.</summary>
public class XUnitsDisplay : GumToggleOptionDisplay { protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.XUnits; }

/// <summary>Gradient inner/outer radius units toggles.</summary>
public class GradientRadiusUnitsDisplay : GumToggleOptionDisplay { protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.GradientRadiusUnits; }

/// <summary>Gradient X units toggles.</summary>
public class GradientXUnitsDisplay : GumToggleOptionDisplay { protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.GradientXUnits; }

/// <summary>Gradient Y units toggles, without baseline.</summary>
public class GradientYUnitsDisplay : GumToggleOptionDisplay { protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.GradientYUnits; }

/// <summary>Y units toggles.</summary>
public class YUnitsDisplay : GumToggleOptionDisplay { protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.YUnits; }

/// <summary>X origin toggles.</summary>
public class XOriginDisplay : GumToggleOptionDisplay { protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.XOrigin; }

/// <summary>Y origin toggles, minus the origins the selected standard element excludes.</summary>
public class YOriginDisplay : GumToggleOptionDisplay { protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.GetYOrigins(); }

/// <summary>Width units toggles, re-read per selection since standard elements exclude some.</summary>
public class WidthUnitsDisplay : GumToggleOptionDisplay
{
    /// <inheritdoc/>
    protected override bool RefreshOptionsOnRefresh => true;

    /// <inheritdoc/>
    protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.GetWidthUnits();
}

/// <summary>Height units toggles, re-read per selection since standard elements exclude some.</summary>
public class HeightUnitsDisplay : GumToggleOptionDisplay
{
    /// <inheritdoc/>
    protected override bool RefreshOptionsOnRefresh => true;

    /// <inheritdoc/>
    protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.GetHeightUnits();
}

/// <summary>Text horizontal alignment toggles.</summary>
public class TextHorizontalAlignmentDisplay : GumToggleOptionDisplay { protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.TextHorizontalAlignment; }

/// <summary>Text vertical alignment toggles.</summary>
public class TextVerticalAlignmentDisplay : GumToggleOptionDisplay { protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.TextVerticalAlignment; }

/// <summary>Children layout toggles.</summary>
public class ChildrenLayoutDisplay : GumToggleOptionDisplay { protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.ChildrenLayout; }

/// <summary>Horizontal text overflow toggles.</summary>
public class TextOverflowHorizontalModeDisplay : GumToggleOptionDisplay { protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.TextOverflowHorizontalMode; }

/// <summary>Vertical text overflow toggles.</summary>
public class TextOverflowVerticalModeDisplay : GumToggleOptionDisplay { protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.TextOverflowVerticalMode; }

/// <summary>Sprite and NineSlice color operation toggles.</summary>
public class ColorOperationDisplay : GumToggleOptionDisplay { protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.ColorOperation; }

/// <summary>Container clip mode toggles.</summary>
public class ClipModeDisplay : GumToggleOptionDisplay { protected override ToggleButtonOption[] GetToggleOptions() => ToggleOptions.ClipMode; }

/// <summary>
/// The color composite's editor: a swatch that opens a color picker (a spectrum, red, green and
/// blue sliders and fields; intermediate writes while it changes, a full write on release or when
/// it closes), and a hex field (RRGGBB or RRGGBBAA; alpha is ignored and kept).
/// </summary>
public class ColorDisplay : DataUiDisplayBase
{
    private static readonly IBrush InvalidHexBorder = Brushes.Red;

    private readonly TextBlock _label;
    private readonly Border _swatch;
    private readonly EditTrackingTextBox _hexTextBox;
    private readonly CompactColorPicker _colorPicker;
    private readonly Grid _grid;
    private Button? _resetButton;
    private readonly Button _swatchButton;
    private bool _isSwatchSized;
    private readonly TextBlock _hint;
    private DrawingColor _current;
    private Type? _propertyType;
    private bool _isSetting;
    private bool _isSyncing;
    private bool _needsFullCommit;

    // Several objects with different colors: the swatch is crossed out and the hex field is blank.
    private bool _isShowingDifferentColors;
    private readonly Border _differentColorsMark;

    // Which of R, G and B the pending edit changed.
    private readonly bool[] _editedChannels = new bool[3];

    /// <summary>Builds the editor.</summary>
    public ColorDisplay()
    {
        _label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        _swatch = new Border { Height = 18, CornerRadius = new CornerRadius(2), BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1) };
        AvaloniaTreeIcons.FollowBaseFontSize(_swatch, Layoutable.HeightProperty, 18);
        _differentColorsMark = CreateDifferentColorsMark();
        _swatch.Child = _differentColorsMark;

        _colorPicker = new CompactColorPicker();
        _colorPicker.ColorChanged += (_, color) => HandleColorPicked(color, _colorPicker.EditedChannel);
        _colorPicker.AddHandler(PointerReleasedEvent, (_, _) => CommitPendingFull(), RoutingStrategies.Bubble, handledEventsToo: true);
        // A drag that loses the pointer never releases it; the cascade waits for the full commit.
        // Avalonia raises the capture loss on the capturing control and each of its ancestors.
        _colorPicker.AddHandler(PointerCaptureLostEvent, (_, _) => CommitPendingFull(), RoutingStrategies.Direct, handledEventsToo: true);
        Flyout flyout = new Flyout { Content = _colorPicker };
        flyout.Opening += (_, _) => _colorPicker.OriginalColor = _colorPicker.Color;
        flyout.Closed += (_, _) => CommitPendingFull();

        _swatchButton = new Button
        {
            Content = _swatch,
            Padding = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Flyout = flyout,
        };
        // The swatch is the value, so it keeps its exact color when a reference drives the variable
        // and the row is disabled.
        _swatchButton.Classes.Add(GumChromeStyles.ValuePreviewButtonClass);

        _hexTextBox = new EditTrackingTextBox { VerticalAlignment = VerticalAlignment.Center };
        AvaloniaTreeIcons.FollowBaseFontSize(_hexTextBox, Layoutable.WidthProperty, 68);
        FitHexFieldToSixCharacters(_hexTextBox);
        ToolTip.SetTip(_hexTextBox, "Type or paste a hex color (RRGGBB or RRGGBBAA). Alpha is ignored.");
        _hexTextBox.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                CommitHexText();
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        _hexTextBox.EditCommitRequested += (_, _) => CommitHexText();
        _hexTextBox.TextChanged += (_, _) => RefreshHexValidation();

        StackPanel hex = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 0) };
        hex.Children.Add(new TextBlock { Text = "#", VerticalAlignment = VerticalAlignment.Center });
        hex.Children.Add(_hexTextBox);

        _hint = CreateHintTextBlock();


        _grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Margin = new Thickness(0, 3) };
        Grid grid = _grid;
        // The label's 100px plus its 4px margins, as before; the swatch keeps a floor of its own. The
        // floor leaves slack at the narrowest width because the hex column's "#" glyph is wider in
        // some platforms' fonts.
        DataUiRowLayout.ConfigureLabelColumn(grid.ColumnDefinitions[0], 108);
        DataUiRowLayout.ConfigureValueColumn(grid.ColumnDefinitions[1], 32);
        Grid.SetColumn(_swatchButton, 1);
        Grid.SetColumn(hex, 2);
        grid.Children.Add(_label);
        grid.Children.Add(_swatchButton);
        grid.Children.Add(hex);

        StackPanel panel = new StackPanel();
        panel.Children.Add(grid);
        panel.Children.Add(_hint);
        Content = panel;
    }

    // An empty swatch with a diagonal line. Its background is opaque, so the button behind it does not look like a color.
    private static Border CreateDifferentColorsMark() => new Border
    {
        IsVisible = false,
        ClipToBounds = true,
        Child = new global::Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("M 0 1 L 1 0"),
            Stretch = Stretch.Fill,
            StrokeThickness = 1,
        }.WithThemeResource(global::Avalonia.Controls.Shapes.Shape.StrokeProperty, "Frb.Brushes.Foreground.Muted"),
    }.WithThemeResource(Border.BackgroundProperty, "Frb.Surface01");

    // The field's padding and border are fixed pixels while the text follows the zoom, so the zoom-scaled
    // Width alone drops below six hex characters at small zooms. Glyph widths differ per platform font,
    // so the minimum width is the measured width of six of the widest hex digit plus the field's own padding.
    private static void FitHexFieldToSixCharacters(TextBox hexTextBox)
    {
        void Fit()
        {
            double widestSixDigits = 0;
            foreach (char digit in "0123456789ABCDEF")
            {
                FormattedText text = new FormattedText(new string(digit, 6), System.Globalization.CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, new Typeface(hexTextBox.FontFamily, hexTextBox.FontStyle, hexTextBox.FontWeight),
                    hexTextBox.FontSize, null);
                widestSixDigits = Math.Max(widestSixDigits, text.Width);
            }
            hexTextBox.MinWidth = Math.Ceiling(widestSixDigits) + 2
                + hexTextBox.Padding.Left + hexTextBox.Padding.Right
                + hexTextBox.BorderThickness.Left + hexTextBox.BorderThickness.Right;
        }
        Fit();
        hexTextBox.PropertyChanged += (_, e) =>
        {
            if (e.Property == TemplatedControl.FontSizeProperty || e.Property == TemplatedControl.FontFamilyProperty
                || e.Property == TemplatedControl.FontWeightProperty || e.Property == TemplatedControl.PaddingProperty
                || e.Property == TemplatedControl.BorderThicknessProperty)
            {
                Fit();
            }
        };
    }

    /// <summary>The hex field, for tests.</summary>
    internal TextBox HexTextBox => _hexTextBox;

    /// <summary>The color swatch, for tests.</summary>
    internal Border Swatch => _swatch;

    /// <summary>What covers the swatch while the selected objects have different colors, for tests.</summary>
    internal Border DifferentColorsMark => _differentColorsMark;

    /// <summary>The picker in the swatch's flyout, for tests.</summary>
    internal CompactColorPicker ColorPicker => _colorPicker;

    /// <inheritdoc/>
    public override void Refresh(bool forceRefreshEvenIfFocused = false)
    {
        // A multi-select write refreshes this control mid-write; that must not reset the UI.
        if (_isSetting || InstanceMember == null)
        {
            return;
        }

        SuppressSettingProperty = true;
        if (this.HasEnoughInformationToWork())
        {
            _propertyType = this.GetPropertyType();
        }
        if (this.TryGetValueOnInstance(out object? valueOnInstance))
        {
            bool updateHex = forceRefreshEvenIfFocused || !_hexTextBox.IsFocused;
            if (valueOnInstance is DrawingColor color)
            {
                _current = color;
                SyncUiFromCurrent(updateHex);
            }
            // The full commit still needs the color of a pending edit.
            else if (InstanceMember.IsIndeterminate && !_needsFullCommit)
            {
                ShowNoColor(updateHex);
            }
        }
        RefreshIsEnabled();
        _label.Text = InstanceMember.DisplayName;
        RefreshResetButton();
        RefreshHint(_hint);
        SuppressSettingProperty = false;
    }

    // The reset button exists only for a row that has a reset, so the Variables tab's color rows carry no extra button.
    private void RefreshResetButton()
    {
        if (_resetButton == null)
        {
            if (InstanceMember?.ResetAction == null)
            {
                return;
            }
            _resetButton = new Button { Classes = { GumChromeStyles.FlatButtonClass }, Content = "↺", VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
            ToolTip.SetTip(_resetButton, "Reset to Default");
            _resetButton.Click += (_, _) => HandleResetClicked();
            Grid.SetColumn(_resetButton, 3);
            _grid.Children.Add(_resetButton);
            // The row style is applied once, so a button added later gets the spacious button look here.
            _resetButton.MinWidth = 28;
            _resetButton.MinHeight = 26;
            _resetButton.HorizontalContentAlignment = HorizontalAlignment.Center;
            _resetButton.Margin = new Thickness(4, 0, 0, 0);
        }
        _resetButton.IsVisible = InstanceMember?.CanReset == true;
    }


    /// <inheritdoc/>
    protected override void OnInstanceMemberChanged()
    {
        // The Variables tab keeps its own width; a Settings row sizes its label column from the member.
        bool isSpacious = InstanceMember?.IsSpaciousRow == true;
        DataUiRowLayout.ConfigureLabelColumn(_grid.ColumnDefinitions[0], isSpacious ? InstanceMember!.FirstGridLength : 108);
        // A Settings row is a compact swatch beside its hex field, not a bar across the page.
        _swatchButton.Classes.Set(GumChromeStyles.FlatButtonClass, isSpacious);
        _swatchButton.HorizontalAlignment = isSpacious ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        if (isSpacious)
        {
            _grid.ColumnDefinitions[1].Width = GridLength.Auto;
            _grid.ColumnDefinitions[1].MinWidth = 0;
        }
        if (isSpacious && !_isSwatchSized)
        {
            _isSwatchSized = true;
            // The row style centers a button's content, which would shrink a stretching swatch to nothing.
            AvaloniaTreeIcons.FollowBaseFontSize(_swatch, Layoutable.WidthProperty, 64);
        }
    }

    private void HandleResetClicked()
    {
        if (InstanceMember?.ResetAction is { } reset)
        {
            reset();
            InstanceMember.SimulateValueChanged();
        }
    }
    /// <inheritdoc/>
    public override ApplyValueResult TrySetValueOnUi(object? valueOnInstance)
    {
        if (valueOnInstance is not DrawingColor color)
        {
            return ApplyValueResult.NotSupported;
        }

        _current = color;
        SyncUiFromCurrent(updateHex: !_hexTextBox.IsFocused);
        return ApplyValueResult.Success;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TryGetValueOnUi(out object? value)
    {
        value = null;
        if (!this.HasEnoughInformationToWork() || _propertyType == null)
        {
            return ApplyValueResult.NotEnoughInformation;
        }
        if (_propertyType != typeof(DrawingColor))
        {
            return ApplyValueResult.NotSupported;
        }

        value = _current;
        return ApplyValueResult.Success;
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        // A row rebuilt mid-drag never sees the release.
        CommitPendingFull();
    }

    /// <inheritdoc/>
    protected override void OnInstanceMemberChanging()
    {
        base.OnInstanceMemberChanging();
        // A row pointed at another member mid-drag never sees the release.
        CommitPendingFull();
    }

    /// <summary>Takes the picker's color, keeping alpha, as an intermediate write, as dragging does.</summary>
    /// <param name="picked">The picker's color.</param>
    /// <param name="channel">The channel (0 to 2) that was edited, or null for the whole color.</param>
    internal void HandleColorPicked(Color picked, int? channel = null)
    {
        // Only a change is a write, or the value would be written and an undo recorded for nothing.
        bool isChannelOfDifferentColors = channel != null && _isShowingDifferentColors;
        if (!_isShowingDifferentColors && picked.R == _current.R && picked.G == _current.G && picked.B == _current.B)
        {
            return;
        }
        for (int i = 0; i < _editedChannels.Length; i++)
        {
            _editedChannels[i] |= channel == null || channel == i;
        }
        if (isChannelOfDifferentColors)
        {
            _current = DrawingColor.FromArgb(_current.A,
                channel == 0 ? picked.R : _current.R,
                channel == 1 ? picked.G : _current.G,
                channel == 2 ? picked.B : _current.B);
        }
        else
        {
            _current = DrawingColor.FromArgb(_current.A, picked.R, picked.G, picked.B);
            SyncUiFromCurrent(updateHex: true, updatePicker: false);
        }
        CommitEditedChannels(SetPropertyCommitType.Intermediate);
        _needsFullCommit = true;
    }

    /// <summary>Writes the pending slider change as a full commit (one undo), as releasing does.</summary>
    internal void CommitPendingFull()
    {
        if (_needsFullCommit)
        {
            _needsFullCommit = false;
            CommitEditedChannels(SetPropertyCommitType.Full);
            Array.Clear(_editedChannels);
        }
    }

    // Selected objects keep their own value of a channel that was not edited.
    private void CommitEditedChannels(SetPropertyCommitType commitType)
    {
        if (InstanceMember is MultiSelectInstanceMember && _editedChannels.Contains(false))
        {
            Commit(commitType, new MemberValueEdit(WithEditedChannels));
        }
        else
        {
            Commit(commitType);
        }
    }

    private object? WithEditedChannels(object? current) => current is DrawingColor own
        ? DrawingColor.FromArgb(own.A,
            _editedChannels[0] ? _current.R : own.R,
            _editedChannels[1] ? _current.G : own.G,
            _editedChannels[2] ? _current.B : own.B)
        : _current;

    /// <summary>Applies the hex field, keeping alpha, as Enter does; invalid text reverts.</summary>
    internal void CommitHexText()
    {
        if (HexColorParser.TryParse(_hexTextBox.Text, out byte r, out byte g, out byte b))
        {
            DrawingColor newColor = DrawingColor.FromArgb(_current.A, r, g, b);
            if (newColor != _current || _isShowingDifferentColors)
            {
                _current = newColor;
                SyncUiFromCurrent(updateHex: false);
                Commit(SetPropertyCommitType.Full);
            }
        }

        SetHexText(_isShowingDifferentColors ? string.Empty : HexColorParser.ToHexRgb(_current.R, _current.G, _current.B));
    }

    private void Commit(SetPropertyCommitType commitType, MemberValueEdit? edit = null)
    {
        if (SuppressSettingProperty)
        {
            return;
        }

        _isSetting = true;
        if (TryGetValueOnUi(out object? value) == ApplyValueResult.Success &&
            this.TrySetValueOnInstance(edit ?? value, commitType) == ApplyValueResult.NotSupported)
        {
            SetIsEditable(false);
        }
        _isSetting = false;
        ShowWhetherColorsDiffer(commitType);
    }

    // An edit can make the colors of the selected objects equal, and Refresh ignores what changes during a write.
    private void ShowWhetherColorsDiffer(SetPropertyCommitType commitType)
    {
        if (!this.TryGetValueOnInstance(out object? value))
        {
            return;
        }
        if (value is DrawingColor color)
        {
            if (_isShowingDifferentColors)
            {
                _current = color;
                SyncUiFromCurrent(updateHex: !_hexTextBox.IsFocused);
            }
        }
        // As in Refresh, a pending edit keeps its color until the full commit.
        else if (commitType == SetPropertyCommitType.Full && InstanceMember!.IsIndeterminate)
        {
            ShowNoColor(updateHex: !_hexTextBox.IsFocused);
        }
    }

    private void SyncUiFromCurrent(bool updateHex, bool updatePicker = true)
    {
        _isShowingDifferentColors = false;
        _differentColorsMark.IsVisible = false;
        _swatch.Background = new SolidColorBrush(Color.FromRgb(_current.R, _current.G, _current.B));
        if (updatePicker)
        {
            _colorPicker.Color = Color.FromRgb(_current.R, _current.G, _current.B);
        }
        if (updateHex)
        {
            SetHexText(HexColorParser.ToHexRgb(_current.R, _current.G, _current.B));
        }
    }

    // Several objects with different colors: no color in the swatch or hex field. The picker shows the channels they share.
    private void ShowNoColor(bool updateHex)
    {
        _isShowingDifferentColors = true;
        _current = default;
        _swatch.Background = null;
        _differentColorsMark.IsVisible = true;
        _colorPicker.ShowDifferentColors(GetSharedChannels());
        if (updateHex)
        {
            SetHexText(string.Empty);
        }
    }

    private byte?[] GetSharedChannels()
    {
        List<DrawingColor> colors = (InstanceMember as MultiSelectInstanceMember)?.InstanceMembers
            .Select(member => member.Value).OfType<DrawingColor>().ToList() ?? new List<DrawingColor>();
        return new[] { Shared(color => color.R), Shared(color => color.G), Shared(color => color.B) };

        byte? Shared(Func<DrawingColor, byte> channel) =>
            colors.Select(channel).Distinct().Count() == 1 ? channel(colors[0]) : null;
    }

    private void SetHexText(string text)
    {
        _isSyncing = true;
        _hexTextBox.Text = text;
        _isSyncing = false;
        RefreshHexValidation();
    }

    private void RefreshHexValidation()
    {
        if (_isSyncing)
        {
            return;
        }

        // Empty is neutral so clearing the field to retype is not flagged.
        bool isNeutral = string.IsNullOrWhiteSpace(_hexTextBox.Text) || HexColorParser.TryParse(_hexTextBox.Text, out _, out _, out _);
        if (isNeutral)
        {
            _hexTextBox.ClearValue(BorderBrushProperty);
        }
        else
        {
            _hexTextBox.BorderBrush = InvalidHexBorder;
        }
    }
}

/// <summary>
/// The editor of a composite made of one uniform value and four optional overrides: one uniform field
/// while linked, four fields once unlinked with the chain button. Dragging a field's label scrubs it
/// (floor of 0). The corner-radius, border-scale and source-cut composites differ only in their labels, scrub step
/// and how the fields compose into a value, which the subclasses supply.
/// </summary>
public abstract class LinkedOverridesDisplay : DataUiDisplayBase
{
    private readonly UniformWithOverridesDisplayLogic _logic;
    private readonly string _linkedTip;
    private readonly string _unlinkedTip;
    private readonly decimal _scrubMultiplier;
    private readonly decimal _scrubRounding;
    private readonly LabelDragScrubLogic _scrubLogic;
    private readonly TextBlock _label;
    private readonly TextBox _uniformTextBox;
    private readonly Grid _cornersGrid;
    private readonly TextBox[] _cornerTextBoxes;
    private readonly Button _linkButton;
    private readonly TextBlock[] _fieldLabels = new TextBlock[4];
    private readonly TextBlock _hint;
    private readonly Dictionary<Control, TextBox> _dragTargets;
    private float? _currentUniform;
    private bool _isLinked;
    private bool _isSyncing;
    private TextBox? _draggingTextBox;
    private Point? _dragLastPosition;
    private bool _hasScrubbed;

    /// <summary>Builds the editor.</summary>
    /// <param name="logic">Formats and parses the fields.</param>
    /// <param name="fieldNames">The short label of each override field, in field order.</param>
    /// <param name="fieldTips">The tooltip of each override field, in field order.</param>
    /// <param name="linkedTip">The chain button's tooltip while linked.</param>
    /// <param name="unlinkedTip">The chain button's tooltip while unlinked.</param>
    /// <param name="scrubMultiplier">Units per pixel of label drag.</param>
    /// <param name="scrubRounding">What a scrubbed value rounds to.</param>
    /// <param name="diamondLayout">When true the fields are laid out as top / left right / bottom, in field order left, top, right, bottom; otherwise as a 2x2 grid.</param>
    protected LinkedOverridesDisplay(UniformWithOverridesDisplayLogic logic, string[] fieldNames, string[] fieldTips,
        string linkedTip, string unlinkedTip, decimal scrubMultiplier, decimal scrubRounding, bool diamondLayout = false)
    {
        _logic = logic;
        _linkedTip = linkedTip;
        _unlinkedTip = unlinkedTip;
        _scrubMultiplier = scrubMultiplier;
        _scrubRounding = scrubRounding;
        _scrubLogic = new LabelDragScrubLogic();
        _isLinked = true;
        _dragTargets = new Dictionary<Control, TextBox>();

        _label = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0), Cursor = new Cursor(StandardCursorType.SizeWestEast) };
        _uniformTextBox = CreateField();
        AddDragTarget(_label, _uniformTextBox);

        _cornerTextBoxes = new TextBox[4];
        _cornersGrid = new Grid
        {
            ColumnDefinitions = diamondLayout ? new ColumnDefinitions("*,*") : new ColumnDefinitions("Auto,*,Auto,*"),
            RowDefinitions = diamondLayout ? new RowDefinitions("Auto,Auto,Auto") : new RowDefinitions("Auto,Auto"),
            IsVisible = false,
            Margin = new Thickness(0, 2),
        };
        for (int i = 0; i < 4; i++)
        {
            TextBlock cornerLabel = new TextBlock
            {
                Text = fieldNames[i],
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 2, 0),
                Cursor = new Cursor(StandardCursorType.SizeWestEast),
            };
            ToolTip.SetTip(cornerLabel, fieldTips[i]);
            _fieldLabels[i] = cornerLabel;
            // 10 at the default base font of 12, following the zoom.
            cornerLabel.Bind(TextBlock.FontSizeProperty, FollowBaseFontSize(10.0 / 12));
            TextBox field = CreateField();
            _cornerTextBoxes[i] = field;
            AddDragTarget(cornerLabel, field);

            if (diamondLayout)
            {
                // Field order is left, top, right, bottom; each side sits where it is on the nine-slice.
                field.Margin = new Thickness(0, 0, 0, 2);
                Grid cell = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
                Grid.SetColumn(field, 1);
                cell.Children.Add(cornerLabel);
                cell.Children.Add(field);
                if (i == 1 || i == 3)
                {
                    cell.HorizontalAlignment = HorizontalAlignment.Center;
                    // 90 at the default base font of 12.
                    cell.Bind(Layoutable.WidthProperty, FollowBaseFontSize(7.5));
                    Grid.SetColumnSpan(cell, 2);
                }
                else
                {
                    cell.Margin = new Thickness(i == 0 ? 0 : 6, 0, i == 0 ? 6 : 0, 0);
                }
                Grid.SetRow(cell, i == 1 ? 0 : i == 3 ? 2 : 1);
                Grid.SetColumn(cell, i == 2 ? 1 : 0);
                _cornersGrid.Children.Add(cell);
                continue;
            }

            field.Margin = new Thickness(0, 0, i % 2 == 0 ? 6 : 0, i < 2 ? 2 : 0);

            Grid.SetRow(cornerLabel, i / 2);
            Grid.SetColumn(cornerLabel, (i % 2) * 2);
            Grid.SetRow(field, i / 2);
            Grid.SetColumn(field, (i % 2) * 2 + 1);
            _cornersGrid.Children.Add(cornerLabel);
            _cornersGrid.Children.Add(field);
        }

        _linkButton = new Button { Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        _linkButton.Click += (_, _) => ToggleLinked();
        _hint = CreateHintTextBlock();

        Grid grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        // The label column wraps a long name and gives way when the panel is narrow, like a text row's.
        DataUiRowLayout.ConfigureLabelColumn(grid.ColumnDefinitions[0], 100);
        Grid.SetColumn(_uniformTextBox, 1);
        Grid.SetColumn(_cornersGrid, 1);
        Grid.SetColumn(_linkButton, 2);
        grid.Children.Add(_label);
        grid.Children.Add(_uniformTextBox);
        grid.Children.Add(_cornersGrid);
        grid.Children.Add(_linkButton);

        StackPanel panel = new StackPanel();
        panel.Children.Add(grid);
        panel.Children.Add(_hint);
        Content = panel;
        SetLinkedState(true);
    }

    /// <summary>The uniform field, for tests.</summary>
    internal TextBox UniformTextBox => _uniformTextBox;

    /// <summary>The label that scrubs the uniform radius, for tests.</summary>
    internal Control UniformLabel => _label;

    /// <summary>The four override fields, in field order, for tests.</summary>
    internal IReadOnlyList<TextBox> CornerTextBoxes => _cornerTextBoxes;

    /// <summary>The chain button, for tests.</summary>
    internal Button LinkButton => _linkButton;

    /// <summary>The short labels of the four override fields, in field order, for tests.</summary>
    internal IReadOnlyList<TextBlock> FieldLabels => _fieldLabels;

    /// <summary>Whether all corners share the uniform radius.</summary>
    internal bool IsLinked => _isLinked;

    /// <inheritdoc/>
    public override void Refresh(bool forceRefreshEvenIfFocused = false)
    {
        if (InstanceMember == null)
        {
            return;
        }

        if (this.TryGetValueOnInstance(out object? valueOnInstance))
        {
            if (valueOnInstance != null)
            {
                TrySetValueOnUi(valueOnInstance);
            }
            else
            {
                ShowDifferentValues(forceRefreshEvenIfFocused);
            }
        }
        _label.Text = InstanceMember.DisplayName;
        SetIsEditable(!InstanceMember.IsReadOnly);
        RefreshHint(_hint);
        RefreshBackgrounds();
    }

    // Several objects with different values: a corner they all set to the same value shows it, and the other fields are
    // blank, whether the row is linked or not. A field someone types in or drags the label of keeps its text.
    private void ShowDifferentValues(bool includeFocused)
    {
        float?[] shared = GetSharedOverrides();
        _isSyncing = true;
        _currentUniform = null;
        Show(_uniformTextBox, null);
        for (int i = 0; i < 4; i++)
        {
            Show(_cornerTextBoxes[i], shared[i]);
        }
        _isSyncing = false;

        void Show(TextBox field, float? value)
        {
            if (field != _draggingTextBox && (includeFocused || !field.IsFocused))
            {
                field.Text = _logic.FormatNullableFloat(value);
            }
        }
    }

    // The overrides that are the same on every selected object; null for the others.
    private float?[] GetSharedOverrides()
    {
        float?[]? shared = null;
        foreach (InstanceMember member in (InstanceMember as MultiSelectInstanceMember)?.InstanceMembers ?? Array.Empty<InstanceMember>())
        {
            TryReadComposite(member.Value, out _, out float?[] overrides, out _);
            shared ??= overrides;
            for (int i = 0; i < 4; i++)
            {
                if (shared[i] != overrides[i])
                {
                    shared[i] = null;
                }
            }
        }
        return shared ?? new float?[4];
    }

    /// <summary>Reads the composite a value holds into the uniform value, the four overrides and whether it is linked.</summary>
    protected abstract bool TryReadComposite(object? value, out float? uniform, out float?[] overrides, out bool isLinked);

    /// <summary>Composes the fields' text into the composite value.</summary>
    protected abstract object ComposeValue(bool isLinked, string? uniformText, string?[] overrideTexts, float? currentUniform);

    /// <summary>The composite value holding the uniform value and the four overrides; the reverse of <see cref="TryReadComposite"/>.</summary>
    protected abstract object CreateComposite(float? uniform, float?[] overrides);

    /// <inheritdoc/>
    public override ApplyValueResult TrySetValueOnUi(object? valueOnInstance)
    {
        if (!TryReadComposite(valueOnInstance, out float? uniform, out float?[] overrides, out bool isLinked))
        {
            return ApplyValueResult.NotSupported;
        }

        _isSyncing = true;
        try
        {
            _currentUniform = uniform;
            _uniformTextBox.Text = _logic.FormatNullableFloat(uniform);
            for (int i = 0; i < 4; i++)
            {
                _cornerTextBoxes[i].Text = _logic.FormatNullableFloat(overrides[i]);
            }
            SetLinkedState(isLinked);
        }
        finally
        {
            _isSyncing = false;
        }

        return ApplyValueResult.Success;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TryGetValueOnUi(out object? value)
    {
        string?[] overrideTexts = new string?[4];
        for (int i = 0; i < 4; i++)
        {
            overrideTexts[i] = _cornerTextBoxes[i].Text;
        }
        value = ComposeValue(_isLinked, _uniformTextBox.Text, overrideTexts, _currentUniform);
        return ApplyValueResult.Success;
    }

    /// <summary>Toggles linked and commits; unlinking seeds the corners with the uniform radius.</summary>
    internal void ToggleLinked()
    {
        bool wasLinked = _isLinked;
        SetLinkedState(!wasLinked);

        if (!wasLinked)
        {
            // Each object keeps its own uniform value.
            CommitEdit((uniform, _) => (uniform, new float?[4]), SetPropertyCommitType.Full);
            return;
        }

        if (string.IsNullOrEmpty(_uniformTextBox.Text))
        {
            // The fields already show what the objects share. Seeding them with a blank uniform reads back as linked once
            // committed, so stay unlinked without committing until a field is typed.
            return;
        }

        // Seeding keeps the visual radius until a corner is edited.
        foreach (TextBox corner in _cornerTextBoxes)
        {
            corner.Text = _uniformTextBox.Text;
        }

        Commit(SetPropertyCommitType.Full);
    }

    /// <summary>Commits one field, as Enter or focus loss does; every selected object keeps its other values.</summary>
    private void CommitField(TextBox field, SetPropertyCommitType commitType = SetPropertyCommitType.Full)
    {
        if (InstanceMember is MultiSelectInstanceMember && !string.IsNullOrEmpty(field.Text) && _logic.ParseFloat(field.Text) == null)
        {
            // Text that is no number would remove a value only some of the objects have.
            Refresh(forceRefreshEvenIfFocused: true);
            return;
        }

        int corner = Array.IndexOf(_cornerTextBoxes, field);
        CommitEdit((uniform, overrides) =>
        {
            if (corner < 0)
            {
                return (_logic.ParseUniform(field.Text, uniform), overrides);
            }
            overrides[corner] = _logic.ParseFloat(field.Text);
            return (uniform, overrides);
        }, commitType);
    }

    private void CommitEdit(Func<float?, float?[], (float? Uniform, float?[] Overrides)> edit, SetPropertyCommitType commitType)
    {
        if (_isSyncing || InstanceMember == null)
        {
            return;
        }

        object? value = InstanceMember is MultiSelectInstanceMember
            ? new MemberValueEdit(Apply)
            : Apply(InstanceMember.Value);
        this.TrySetValueOnInstance(value, commitType);

        object? Apply(object? current)
        {
            if (!TryReadComposite(current, out float? uniform, out float?[] overrides, out _))
            {
                return current;
            }
            (uniform, overrides) = edit(uniform, overrides);
            return CreateComposite(uniform, overrides);
        }
    }

    /// <summary>Commits all the fields together.</summary>
    internal void Commit(SetPropertyCommitType commitType = SetPropertyCommitType.Full)
    {
        if (_isSyncing)
        {
            return;
        }

        if (TryGetValueOnUi(out object? value) == ApplyValueResult.Success && value != null)
        {
            this.TrySetValueOnInstance(value, commitType);
        }
    }

    private TextBox CreateField()
    {
        EditTrackingTextBox field = new EditTrackingTextBox { VerticalAlignment = VerticalAlignment.Center };
        field.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                CommitField(field);
                e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        field.EditCommitRequested += (_, _) => CommitField(field);
        return field;
    }

    // A size that is the window's base font size times <paramref name="factor"/>, so it follows the tool's zoom.
    private static Binding FollowBaseFontSize(double factor) => new Binding(nameof(Window.FontSize))
    {
        RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor) { AncestorType = typeof(Window) },
        Converter = GumChromeStyles.ScaleFontSize(factor),
    };

    private void SetLinkedState(bool isLinked)
    {
        _isLinked = isLinked;
        _uniformTextBox.IsVisible = isLinked;
        _cornersGrid.IsVisible = !isLinked;
        string iconName = isLinked ? "ChainLinked" : "ChainUnlinked";
        GumIcon? icon = GumIcon.Create(iconName, 16);
        if (icon != null)
        {
            // 16 at the default base font of 12, following the zoom.
            Binding size = FollowBaseFontSize(16.0 / 12);
            icon.Bind(Layoutable.WidthProperty, size);
            icon.Bind(Layoutable.HeightProperty, size);
        }
        _linkButton.Content = icon ?? (object)(isLinked ? "Linked" : "Unlinked");
        ToolTip.SetTip(_linkButton, isLinked ? _linkedTip : _unlinkedTip);
    }

    private void RefreshBackgrounds()
    {
        if (InstanceMember is CompositeInstanceMember composite && composite.ChannelMembers.Count == 5)
        {
            DataUiValueStateBrushes.ApplyBackground(_uniformTextBox, composite.ChannelMembers[0].ValueState);
            for (int i = 0; i < 4; i++)
            {
                DataUiValueStateBrushes.ApplyBackground(_cornerTextBoxes[i], composite.ChannelMembers[i + 1].ValueState);
            }
        }
        else if (InstanceMember != null)
        {
            // A multi-select wrapper only has the aggregate state.
            DataUiValueStateBrushes.ApplyBackground(_uniformTextBox, InstanceMember.ValueState);
            foreach (TextBox corner in _cornerTextBoxes)
            {
                DataUiValueStateBrushes.ApplyBackground(corner, InstanceMember.ValueState);
            }
        }
    }

    private void AddDragTarget(Control label, TextBox target)
    {
        _dragTargets[label] = target;
        CapturedPointerDrag.Attach(label,
            e =>
            {
                _draggingTextBox = target;
                _dragLastPosition = e.GetPosition(this);
                _hasScrubbed = false;
                _scrubLogic.Begin(_logic.ParseFloat(target.Text) ?? _currentUniform ?? 0);
                return true;
            },
            e =>
            {
                if (_dragLastPosition == null || _draggingTextBox == null)
                {
                    return;
                }
                Point position = e.GetPosition(this);
                double difference = position.X - _dragLastPosition.Value.X;
                _dragLastPosition = position;
                if (difference != 0)
                {
                    ScrubDraggedField(difference);
                    _hasScrubbed = true;
                }
            },
            () =>
            {
                if (_hasScrubbed)
                {
                    CommitField(target);
                }
                _draggingTextBox = null;
                _dragLastPosition = null;
                _hasScrubbed = false;
            });
    }

    private void ScrubDraggedField(double difference)
    {
        // Sticks at the 0 floor while scrubbing rather than showing a negative value that only snaps
        // back once the commit round-trips through Decompose's clamp.
        double rounded = _scrubLogic.ApplyDelta(difference, changeMultiplier: _scrubMultiplier, rounding: _scrubRounding, min: 0m, max: null);
        _draggingTextBox!.Text = _logic.FormatFloat((float)rounded);
        CommitField(_draggingTextBox, SetPropertyCommitType.Intermediate);
    }
}

/// <summary>
/// The corner-radius composite's editor: one uniform field while linked, four per-corner fields once
/// unlinked with the chain button. Dragging a field's label scrubs it (whole numbers, floor of 0).
/// </summary>
public class CornerRadiusDisplay : LinkedOverridesDisplay
{
    private static readonly CornerRadiusDisplayLogic Logic = new CornerRadiusDisplayLogic();

    /// <summary>Builds the editor.</summary>
    public CornerRadiusDisplay()
        : base(
            Logic,
            new[] { "TL", "TR", "BL", "BR" },
            new[] { "Top-left corner radius", "Top-right corner radius", "Bottom-left corner radius", "Bottom-right corner radius" },
            "Linked - all corners share Corner Radius. Click to set corners independently.",
            "Unlinked - click to use one Corner Radius for all corners again.",
            scrubMultiplier: 1m,
            scrubRounding: 1m)
    {
    }

    /// <inheritdoc/>
    protected override bool TryReadComposite(object? value, out float? uniform, out float?[] overrides, out bool isLinked)
    {
        if (value is not CornerRadiusComposite composite)
        {
            uniform = 0;
            overrides = new float?[4];
            isLinked = true;
            return false;
        }

        uniform = composite.Uniform;
        overrides = new[] { composite.TopLeft, composite.TopRight, composite.BottomLeft, composite.BottomRight };
        isLinked = composite.IsLinked;
        return true;
    }

    /// <inheritdoc/>
    protected override object ComposeValue(bool isLinked, string? uniformText, string?[] overrideTexts, float? currentUniform) =>
        Logic.Compose(isLinked, uniformText, overrideTexts[0], overrideTexts[1], overrideTexts[2], overrideTexts[3],
            new CornerRadiusComposite(currentUniform ?? 0, null, null, null, null));

    /// <inheritdoc/>
    protected override object CreateComposite(float? uniform, float?[] overrides) =>
        new CornerRadiusComposite(uniform ?? 0, overrides[0], overrides[1], overrides[2], overrides[3]);
}

/// <summary>
/// The editor of a NineSlice composite made of a shared value and four per-side overrides: one shared
/// field while linked, four per-side fields (left, top, right, bottom) laid out where each side sits once
/// unlinked with the chain button. Border scale and source cut differ only in their tooltips, scrub step
/// and whether the shared value may be blank.
/// </summary>
public abstract class NineSliceSidesDisplay : LinkedOverridesDisplay
{
    private readonly NineSliceSidesDisplayLogic _sidesLogic;

    /// <summary>Builds the editor.</summary>
    protected NineSliceSidesDisplay(NineSliceSidesDisplayLogic logic, string[] fieldTips, string linkedTip, string unlinkedTip,
        decimal scrubMultiplier, decimal scrubRounding)
        : base(logic, new[] { "L", "T", "R", "B" }, fieldTips, linkedTip, unlinkedTip, scrubMultiplier, scrubRounding, diamondLayout: true)
    {
        _sidesLogic = logic;
    }

    /// <inheritdoc/>
    protected override bool TryReadComposite(object? value, out float? uniform, out float?[] overrides, out bool isLinked)
    {
        if (value is not NineSliceSidesComposite composite)
        {
            uniform = 0;
            overrides = new float?[4];
            isLinked = true;
            return false;
        }

        uniform = composite.Uniform;
        overrides = new[] { composite.Left, composite.Top, composite.Right, composite.Bottom };
        isLinked = composite.IsLinked;
        return true;
    }

    /// <inheritdoc/>
    protected override object ComposeValue(bool isLinked, string? uniformText, string?[] overrideTexts, float? currentUniform) =>
        _sidesLogic.Compose(isLinked, uniformText, overrideTexts, new NineSliceSidesComposite(currentUniform, null, null, null, null));

    /// <inheritdoc/>
    protected override object CreateComposite(float? uniform, float?[] overrides) =>
        new NineSliceSidesComposite(uniform, overrides[0], overrides[1], overrides[2], overrides[3]);
}

/// <summary>
/// The NineSlice border-scale composite's editor. Dragging a field's label scrubs it in hundredths, floor of 0.
/// </summary>
public class BorderScaleDisplay : NineSliceSidesDisplay
{
    /// <summary>Builds the editor.</summary>
    public BorderScaleDisplay()
        : base(
            new NineSliceSidesDisplayLogic(isUniformNullable: false),
            new[] { "Left border scale", "Top border scale", "Right border scale", "Bottom border scale" },
            "Linked - all sides share Border Scale. Click to set sides independently.",
            "Unlinked - click to use one Border Scale for all sides again.",
            scrubMultiplier: .02m,
            scrubRounding: .01m)
    {
    }
}

/// <summary>
/// The NineSlice source-cut composite's editor (#8354): Custom Frame Texture Coordinate Width and the texels
/// each side takes from the texture. A blank width cuts a third of the texture. Dragging a label scrubs whole texels.
/// </summary>
public class FrameTextureCoordinateDisplay : NineSliceSidesDisplay
{
    /// <summary>Builds the editor.</summary>
    public FrameTextureCoordinateDisplay()
        : base(
            new NineSliceSidesDisplayLogic(isUniformNullable: true),
            new[] { "Left source cut", "Top source cut", "Right source cut", "Bottom source cut" },
            "Linked - all sides share Custom Frame Texture Coordinate Width. Click to set sides independently.",
            "Unlinked - click to use one Custom Frame Texture Coordinate Width for all sides again.",
            scrubMultiplier: 1m,
            scrubRounding: 1m)
    {
    }
}

/// <summary>A row with a button that removes its variable from the category; the member's setter does the removal.</summary>
public class VariableRemoveButton : DataUiDisplayBase
{
    private readonly TextBlock _name;

    /// <summary>Builds the row.</summary>
    public VariableRemoveButton()
    {
        Button remove = new Button
        {
            Content = GumFluentIcons.Create(FluentIcons.Common.Icon.Delete, 14),
            Margin = new Thickness(4, 0, 0, 0),
            Padding = new Thickness(4, 0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Classes = { GumChromeStyles.IconButtonClass },
        };
        ToolTip.SetTip(remove, "Remove");
        remove.Click += (_, _) => Remove();
        _name = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };

        StackPanel panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2) };
        panel.Children.Add(remove);
        panel.Children.Add(_name);
        Content = panel;
    }

    /// <inheritdoc/>
    public override void Refresh(bool forceRefreshEvenIfFocused = false)
    {
        _name.Text = InstanceMember?.Name;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TryGetValueOnUi(out object? result)
    {
        result = null;
        return ApplyValueResult.Success;
    }

    /// <inheritdoc/>
    public override ApplyValueResult TrySetValueOnUi(object? value) => ApplyValueResult.Success;

    /// <summary>Removes the variable, as clicking does.</summary>
    internal void Remove() => this.TrySetValueOnInstance();
}
