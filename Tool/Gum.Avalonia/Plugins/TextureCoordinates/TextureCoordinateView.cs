using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using FlatRedBall.SpecializedXnaControls;
using TextureCoordinateSelectionPlugin.RegionSelection;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Services;
using Gum.Input;
using TextureCoordinateSelectionPlugin.Models;
using TextureCoordinateSelectionPlugin.ViewModels;
using TextureCoordinateSelectionPlugin.Views;
using Gum.Avalonia.Themes;

namespace Gum.Avalonia.Plugins.TextureCoordinates;

/// <summary>
/// The Avalonia texture-coordinates tab: a code-built toolbar over the shared
/// <see cref="MainControlViewModel"/>, the region-selection canvas, and its scroll bars.
/// </summary>
public sealed class TextureCoordinateView : DockPanel, ITextureCoordinateView
{
    private readonly ImageRegionCanvasControl _canvasControl;
    private readonly Button _minusButton;
    private readonly Button _plusButton;

    /// <summary>
    /// Builds the view; its canvas draws when <paramref name="redrawScheduler"/> asks, and handles its
    /// waiting presses before a key that <paramref name="modifierKeyState"/> announces.
    /// </summary>
    public TextureCoordinateView(ICanvasRedrawScheduler redrawScheduler, AvaloniaModifierKeyState? modifierKeyState = null)
    {
        _canvasControl = new ImageRegionCanvasControl(redrawScheduler, modifierKeyState);
        _canvasControl.AddHandler(KeyDownEvent, HandleCanvasKeyDown, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _canvasControl.AddHandler(KeyUpEvent, HandleCanvasKeyUp, global::Avalonia.Interactivity.RoutingStrategies.Tunnel);
        _canvasControl.KeyboardInputLost += () => KeyboardFocusLost?.Invoke();
        _canvasControl.PointerPressed += (_, e) =>
            MouseDown?.Invoke(e.ToGumMouseEventArgs(_canvasControl, e.GetCurrentPoint(_canvasControl).Properties.PointerUpdateKind));
        _canvasControl.PointerMoved += (_, e) =>
            MouseMove?.Invoke(e.ToGumMouseEventArgs(_canvasControl, PointerUpdateKind.Other));
        _canvasControl.PointerReleased += (_, e) =>
            MouseUp?.Invoke(e.ToGumMouseEventArgs(_canvasControl, e.GetCurrentPoint(_canvasControl).Properties.PointerUpdateKind));
        _canvasControl.PointerCaptureLost += (_, _) => MouseCaptureLost?.Invoke();
        _canvasControl.PointerWheelChanged += HandleCanvasPointerWheelChanged;
        _canvasControl.AttachedToVisualTree += (_, _) => AvaloniaMouseMapping.EnableTouchpadDetection(_canvasControl);
        _canvasControl.AddHandler(InputElement.PointerTouchPadGestureMagnifyEvent, HandleCanvasPinch);

        VerticalScrollBarControl = new ScrollBar { Orientation = Orientation.Vertical, AllowAutoHide = false };
        HorizontalScrollBarControl = new ScrollBar { Orientation = Orientation.Horizontal, AllowAutoHide = false };
        VerticalScrollBar = new AvaloniaCameraScrollBar(VerticalScrollBarControl);
        HorizontalScrollBar = new AvaloniaCameraScrollBar(HorizontalScrollBarControl);
        NoTextureMessage = new TextBlock
        {
            Text = "No texture. Set a Source File to edit texture coordinates.",
            TextWrapping = global::Avalonia.Media.TextWrapping.Wrap,
            TextAlignment = global::Avalonia.Media.TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16),
            Opacity = 0.7,
        };
        _canvasControl.Core.CurrentTextureChanged += RefreshNoTextureState;
        RefreshNoTextureState();

        _minusButton = ToolButton("-");
        _minusButton.Click += (_, _) => (DataContext as MainControlViewModel)?.ZoomOut();
        _plusButton = ToolButton("+");
        _plusButton.Click += (_, _) => (DataContext as MainControlViewModel)?.ZoomIn();

        StackPanel toolbar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(4, 2) };
        toolbar.Children.Add(_minusButton);
        toolbar.Children.Add(new ComboBox
        {
            MinWidth = 70,
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(MainControlViewModel.AvailableZoomLevels)),
            [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(MainControlViewModel.SelectedZoomLevel)) { Mode = BindingMode.TwoWay },
        });
        toolbar.Children.Add(_plusButton);
        toolbar.Children.Add(new CheckBox
        {
            Content = "Snap to grid",
            Margin = new Thickness(16, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            [!ToggleButton.IsCheckedProperty] = new Binding(nameof(MainControlViewModel.IsSnapToGridChecked)) { Mode = BindingMode.TwoWay },
        });
        toolbar.Children.Add(new ComboBox
        {
            Width = 100,
            Margin = new Thickness(10, 0, 0, 0),
            [!InputElement.IsEnabledProperty] = new Binding(nameof(MainControlViewModel.IsSnapToGridComboBoxEnabled)),
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(MainControlViewModel.AvailableSnapToGridValues)),
            [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(MainControlViewModel.SelectedSnapToGridValue)) { Mode = BindingMode.TwoWay },
        });
        toolbar.Children.Add(new ComboBox
        {
            MinWidth = 80,
            Margin = new Thickness(16, 0, 0, 0),
            DisplayMemberBinding = new Binding(nameof(ExposedTextureCoordinateSet.SourceObjectName)),
            [!Visual.IsVisibleProperty] = new Binding(nameof(MainControlViewModel.IsExposedSourceDropdownVisible)),
            [!ItemsControl.ItemsSourceProperty] = new Binding(nameof(MainControlViewModel.AvailableExposedSources)),
            [!SelectingItemsControl.SelectedItemProperty] = new Binding(nameof(MainControlViewModel.SelectedExposedSource)) { Mode = BindingMode.TwoWay },
        });

        Grid canvasGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            RowDefinitions = new RowDefinitions("*,Auto"),
        };
        canvasGrid.Children.Add(_canvasControl);
        canvasGrid.Children.Add(NoTextureMessage);
        Grid.SetColumn(VerticalScrollBarControl, 1);
        canvasGrid.Children.Add(VerticalScrollBarControl);
        Grid.SetRow(HorizontalScrollBarControl, 1);
        canvasGrid.Children.Add(HorizontalScrollBarControl);

        SetDock(toolbar, global::Avalonia.Controls.Dock.Top);
        Children.Add(toolbar);
        Children.Add(canvasGrid);
    }

    /// <inheritdoc/>
    public ImageRegionSelectionCore Canvas => _canvasControl.Core;

    /// <inheritdoc/>
    public object View => this;

    /// <inheritdoc/>
    public ICameraScrollBar VerticalScrollBar { get; }

    /// <inheritdoc/>
    public ICameraScrollBar HorizontalScrollBar { get; }

    /// <summary>Shown over the canvas, in place of its scroll bars, while there is no texture to show.</summary>
    internal TextBlock NoTextureMessage { get; }

    internal ScrollBar VerticalScrollBarControl { get; }

    internal ScrollBar HorizontalScrollBarControl { get; }

    /// <inheritdoc/>
    public new event Action<GumKeyEventArgs>? KeyDown;

    /// <inheritdoc/>
    public new event Action<GumKeyEventArgs>? KeyUp;

    /// <inheritdoc/>
    public event Action? KeyboardFocusLost;

    /// <inheritdoc/>
    public event Action? MouseCaptureLost;

    /// <summary>Raised when a canvas frame throws; the canvas also shows the error.</summary>
    public event Action<Exception>? CanvasErrorOccurred
    {
        add => _canvasControl.ErrorOccurred += value;
        remove => _canvasControl.ErrorOccurred -= value;
    }

    /// <inheritdoc/>
    public event Action<GumMouseEventArgs>? MouseDown;

    /// <inheritdoc/>
    public event Action<GumMouseEventArgs>? MouseMove;

    /// <inheritdoc/>
    public event Action<GumMouseEventArgs>? MouseUp;

    /// <inheritdoc/>
    public event Action<GumMouseEventArgs>? MouseWheel;

    /// <inheritdoc/>
    public void InvokeWhenLoaded(Action action) => Dispatcher.UIThread.Post(action, DispatcherPriority.Loaded);

    /// <inheritdoc/>
    public void UpdateButtonSizes(double baseFontSize)
    {
        const double defaultBaseFontSize = 12.0;
        const double defaultMinWidth = 24.0;
        double minWidth = defaultMinWidth * baseFontSize / defaultBaseFontSize;
        _minusButton.MinWidth = minWidth;
        _minusButton.FontSize = baseFontSize;
        _plusButton.MinWidth = minWidth;
        _plusButton.FontSize = baseFontSize;
    }

    private void RefreshNoTextureState()
    {
        bool hasTexture = _canvasControl.Core.CurrentTexture != null;
        NoTextureMessage.IsVisible = !hasTexture;
        VerticalScrollBarControl.IsVisible = hasTexture;
        HorizontalScrollBarControl.IsVisible = hasTexture;
    }

    private void HandleCanvasKeyDown(object? sender, KeyEventArgs e)
    {
        GumKeyEventArgs keyArgs = e.ToGumKeyEventArgs();
        KeyDown?.Invoke(keyArgs);
        e.Handled = keyArgs.Handled;
    }

    private void HandleCanvasKeyUp(object? sender, KeyEventArgs e) => KeyUp?.Invoke(e.ToGumKeyEventArgs());

    private void HandleCanvasPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        GumMouseEventArgs args = e.ToGumWheelEventArgs(_canvasControl);
        MouseWheel?.Invoke(args);
        e.Handled = args.Handled;
    }

    // Avalonia raises the trackpad pinch only on macOS; Windows sends it as Ctrl+wheel.
    private void HandleCanvasPinch(object? sender, PointerDeltaEventArgs e)
    {
        GumMouseEventArgs args = e.ToGumMouseEventArgs(_canvasControl, PointerUpdateKind.Other);
        args.Delta = AvaloniaMouseMapping.PinchToWheelDelta(e.Delta.X);
        MouseWheel?.Invoke(args);
        e.Handled = args.Handled;
    }

    // The WPF control's +/- use MaterialDesignToolForegroundButton, a flat text button.
    private static Button ToolButton(string content) => new Button
    {
        Classes = { GumChromeStyles.FlatButtonClass },
        Content = content,
        MinWidth = 24,
        Padding = new Thickness(0),
        HorizontalContentAlignment = HorizontalAlignment.Center,
    };
}

/// <summary>
/// The Avalonia texture-coordinate canvas: an <see cref="AvaloniaGraphicsDeviceControl"/> that
/// hosts an <see cref="ImageRegionSelectionCore"/>. The owning <see cref="TextureCoordinateView"/>
/// forwards its mouse and key events.
/// </summary>
public sealed class ImageRegionCanvasControl : AvaloniaGraphicsDeviceControl
{
    /// <summary>The framework-neutral canvas this control renders.</summary>
    public ImageRegionSelectionCore Core { get; }

    /// <summary>Creates the control and its core.</summary>
    public ImageRegionCanvasControl(ICanvasRedrawScheduler redrawScheduler, AvaloniaModifierKeyState? modifierKeyState = null)
        : base(redrawScheduler, modifierKeyState)
    {
        // Ctrl+= / Ctrl+- zoom this canvas's camera, not the app-wide font size.
        CameraZoomScope.SetOwnsCameraZoom(this, true);
        Core = new ImageRegionSelectionCore(this);
    }

    /// <inheritdoc/>
    protected override void Draw() => Core.Draw();

    /// <inheritdoc/>
    protected override bool IsFrameOpaque => Core.DrawsOpaqueFrames;
}

/// <summary>Adapts an Avalonia <see cref="ScrollBar"/> to <see cref="ICameraScrollBar"/>.</summary>
public sealed class AvaloniaCameraScrollBar : ICameraScrollBar
{
    private readonly ScrollBar _scrollBar;

    /// <summary>Creates the adapter over <paramref name="scrollBar"/>.</summary>
    public AvaloniaCameraScrollBar(ScrollBar scrollBar)
    {
        _scrollBar = scrollBar ?? throw new ArgumentNullException(nameof(scrollBar));
        _scrollBar.ValueChanged += (_, _) => ValueChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    public double Minimum { get => _scrollBar.Minimum; set => _scrollBar.Minimum = value; }

    /// <inheritdoc/>
    public double Maximum { get => _scrollBar.Maximum; set => _scrollBar.Maximum = value; }

    /// <inheritdoc/>
    public double ViewportSize { get => _scrollBar.ViewportSize; set => _scrollBar.ViewportSize = value; }

    /// <inheritdoc/>
    public double Value { get => _scrollBar.Value; set => _scrollBar.Value = value; }

    /// <inheritdoc/>
    public event EventHandler? ValueChanged;
}
