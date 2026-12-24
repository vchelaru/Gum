using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Services;
using Gum.Undo;
using Gum.Avalonia.Shell.MacOS;
using Gum.Avalonia.Themes;
using Gum.Input;
using Gum.Managers;
using Gum.Menus;
using Gum.Services;
using Gum.Settings;
using Gum.ViewModels;
using AvaloniaBinding = Avalonia.Data.Binding;
using Avalonia.Data.Converters;
using Avalonia.Styling;
using AvaloniaDataUi;
using Gum.Dialogs;
using Gum.SelectionHistory;
using Gum.Services.Dialogs;

namespace Gum.Avalonia.Shell;

/// <summary>
/// The tool's main window: menu on top (in the macOS menu bar), the five-region panel filling the rest, with a progress
/// badge overlaid in the bottom-right corner. Routes window-wide key presses into the hotkey manager and
/// restores/persists placement.
/// </summary>
public sealed class MainWindow : Window, IRecipient<CloseMainWindowMessage>
{
    private readonly ShellViewModel _shell;
    private readonly IFileSystemRevealService _fileSystemRevealService;
    private readonly IClipboardService _clipboardService;
    private readonly TextBlock _statusText;
    private global::Avalonia.Controls.Image _logo = null!;

    // The WPF head's caption height (its caption buttons are 48 by 32) and the logo's height, both
    // at the default base font size; they grow with it so the menu text is never clipped.
    private const double TitleBarHeight = 32;
    private const double LogoHeight = 16;
    private const string FontSizeKey = "ControlContentThemeFontSize";
    private const double DefaultFontSize = 12;

    // A window drawn into its title bar gets its resize border inside the client area, where it
    // covers a scroll bar at the right edge; the panel stops short of it (#4694). A maximized window
    // has no resize border.
    private const double ResizeBorderThickness = 8;

    /// <summary>True where the window draws into its title bar (Windows, macOS); tests set it to cover Linux.</summary>
    internal bool DrawsInTitleBar
    {
        get => _drawsInTitleBar;
        set
        {
            _drawsInTitleBar = value;
            ApplyResizeBorderMargin();
        }
    }
    private bool _drawsInTitleBar;

    // The five-region panel, null until the constructor builds it.
    private Control? _panel;

    /// <summary>True after <see cref="ShowInBackground"/>; the window then never takes focus.</summary>
    public bool IsInBackground { get; private set; }

    /// <summary>Starts the system's window move from a press; tests replace it to record the call.</summary>
    internal Action<PointerPressedEventArgs> BeginWindowMove { get; set; }

    /// <summary>Builds the window; nothing here touches the project until the startup sequence runs.</summary>
    public MainWindow(
        ShellViewModel shell,
        AvaloniaTabManager tabs,
        StandardMenuModelBuilder menuBuilder,
        IHotkeyManager hotkeyManager,
        AvaloniaModifierKeyState modifierKeyState,
        IMessenger messenger,
        IWritableOptions<LayoutSettings> layoutSettings,
        IAppScaleProvider appScaleProvider,
        IFileSystemRevealService fileSystemRevealService,
        IClipboardService clipboardService,
        ICanvasRedrawScheduler canvasRedrawScheduler,
        ISelectionHistory selectionHistory,
        IProjectFileDropLogic projectFileDropLogic,
        IDialogService dialogService,
        IUndoContext undoContext,
        Gum.Commands.IFileCommands fileCommands)
    {
        _shell = shell;
        BeginWindowMove = BeginMoveDrag;
        _ = new WindowPlacementTracker(this, shell, layoutSettings, () => IsInBackground);
        _fileSystemRevealService = fileSystemRevealService;
        _clipboardService = clipboardService;
        DataContext = shell;
        messenger.RegisterAll(this);
        AppWideWindowGestures.RouteSelectionHistoryButtons(this, selectionHistory);
        AppWideWindowGestures.OpenDroppedProjects(this, projectFileDropLogic, dialogService);
        UnsavedChangesClosePrompt.Attach(this, fileCommands);

        Title = shell.Title;
        Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://Gum/GumIcon.ico")));
        Width = WindowSettings.DefaultWidth;
        Height = WindowSettings.DefaultHeight;
        MinWidth = 640;
        MinHeight = 400;
        // The window lives as long as the app, so it never stops following the font size.
        AppWideWindowInput.FollowBaseFontSize(this, appScaleProvider);
        this.WithThemeResource(BackgroundProperty, "Frb.Brushes.Background");
        this.WithThemeResource(ForegroundProperty, "Frb.Brushes.Foreground");
        this.Bind(TitleProperty, new AvaloniaBinding(nameof(ShellViewModel.Title)));

        MenuModel menuModel = menuBuilder.Build();
        // macOS puts an app's menus in the system menu bar; elsewhere they sit in the title row.
        Menu? menu = null;
        if (OperatingSystem.IsMacOS())
        {
            // The menu-bar key equivalents are live only while this window is active, so a dialog keeps its own Cmd+Z.
            // Actions wait for AppKit's menu tracking to end so a dialog they open comes to the front (#4982).
            // A menu-bar click or key equivalent never reaches Avalonia's input, so it asks for its own redraw.
            NativeMenu.SetMenu(this, AvaloniaNativeMenuBuilder.Build(menuModel, PlatformKeyModifiers.Command,
#pragma warning disable CA1416 // only called from inside the OperatingSystem.IsMacOS() branch above; the analyzer does not follow into the lambda
                this.GetObservable(IsActiveProperty), action => MenuTrackingScheduler.InvokeAfterTracking(() =>
#pragma warning restore CA1416
                {
                    modifierKeyState.NotifyCommandStarting();
                    action();
                    canvasRedrawScheduler.RequestRedraw();
                })));
        }
        else
        {
            menu = AvaloniaMenuBuilder.Build(menuModel);
        }
        Control titleRow = CreateTitleRow(menu);
        DockPanel.SetDock(titleRow, Dock.Top);

        _statusText = new TextBlock { Margin = new Thickness(10, 4), VerticalAlignment = VerticalAlignment.Center };
        _statusText.Bind(TextBlock.TextProperty, new AvaloniaBinding(nameof(ShellViewModel.ProgressText)));
        Border statusOverlay = new Border
        {
            Child = _statusText,
            CornerRadius = new CornerRadius(4),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 12, 12),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsHitTestVisible = false,
        }.WithThemeResource(Border.BackgroundProperty, "Frb.Brushes.Background")
         .WithThemeResource(Border.BorderBrushProperty, "Frb.Brushes.Border");
        // Overlaid on top of the panel rather than docked, so showing/hiding it never resizes or
        // shifts the rest of the layout.
        statusOverlay.Bind(IsVisibleProperty, new AvaloniaBinding(nameof(ShellViewModel.ProgressText)) { Converter = StringConverters.IsNotNullOrEmpty });

        MainPanelView panel = new MainPanelView(tabs);
        _panel = panel;
        DockPanel content = new DockPanel();
        content.Children.Add(titleRow);
        content.Children.Add(panel);

        Panel root = new Panel();
        root.Children.Add(content);
        root.Children.Add(statusOverlay);
        Content = root;
        ApplyResizeBorderMargin();

        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
            {
                ApplyResizeBorderMargin();
            }
            else if (e.Property == OffScreenMarginProperty)
            {
                // A maximized window's frame hangs past the screen edges; with the content drawn into
                // the title bar, keep it inside the visible area.
                root.Margin = OffScreenMargin;
            }
        };

        AppWideWindowInput.RouteHotkeys(this, hotkeyManager, modifierKeyState);
        UndoScope.Track(this, undoContext);
    }

    private void ApplyResizeBorderMargin()
    {
        bool hasInnerResizeBorder = DrawsInTitleBar && WindowState == WindowState.Normal;
        if (_panel == null)
        {
            return;
        }
        _panel.Margin = hasInnerResizeBorder ? new Thickness(0, 0, ResizeBorderThickness, 0) : new Thickness(0);
    }

    // With the client area extended, Avalonia 12 draws the caption buttons itself, plus the window's
    // title text and (where the platform allows it) a full-screen button. The title row above already
    // shows the project name, so the drawn title is hidden and the full-screen button dropped, which
    // leaves the minimize, maximize and close buttons the earlier system chrome had.
    private static ControlTheme? CreateCaptionButtonsOnlyTheme()
    {
        if (global::Avalonia.Application.Current is not { } application
            || !application.TryGetResource(typeof(global::Avalonia.Controls.Chrome.WindowDrawnDecorations), application.ActualThemeVariant, out object? found)
            || found is not ControlTheme baseTheme)
        {
            return null;
        }

        ControlTheme theme = new ControlTheme(typeof(global::Avalonia.Controls.Chrome.WindowDrawnDecorations)) { BasedOn = baseTheme };
        Style hideTitle = new Style(x => x.Nesting().Template().OfType<Panel>().Name("PART_TitleTextPanel").Descendant().OfType<TextBlock>());
        hideTitle.Setters.Add(new Setter(OpacityProperty, 0.0));
        theme.Children.Add(hideTitle);
        Style hideFullScreen = new Style(x => x.Nesting().Template().OfType<Button>().Name("PART_FullScreenButton"));
        hideFullScreen.Setters.Add(new Setter(IsVisibleProperty, false));
        theme.Children.Add(hideFullScreen);
        return theme;
    }

    // As the WPF head's window chrome: the Gum logo, the menu, and the project file's name share the
    // title bar, beside the system's caption buttons. Where the platform cannot draw into the title
    // bar (Linux), the system title bar stays and this row sits under it. On macOS the menu is in
    // the system menu bar instead, so the row has no menu column.
    private Control CreateTitleRow(Menu? menu)
    {
        bool drawsInTitleBar = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();
        DrawsInTitleBar = drawsInTitleBar;
        if (drawsInTitleBar)
        {
            ExtendClientAreaToDecorationsHint = true;
            WindowDecorations = WindowDecorations.Full;
            WindowDecorationsTheme = CreateCaptionButtonsOnlyTheme();
            this.Bind(ExtendClientAreaTitleBarHeightHintProperty, ScaledWithFont(TitleBarHeight));
        }

        _logo = new global::Avalonia.Controls.Image
        {
            Margin = new Thickness(8, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Stretch = global::Avalonia.Media.Stretch.Uniform,
        };
        _logo.Bind(HeightProperty, ScaledWithFont(LogoHeight));
        RefreshLogo();
        ActualThemeVariantChanged += (_, _) => RefreshLogo();

        if (menu != null)
        {
            menu.VerticalAlignment = VerticalAlignment.Center;
            menu.Background = global::Avalonia.Media.Brushes.Transparent;
            Grid.SetColumn(menu, 1);
        }

        TextBlock fileName = new TextBlock
        {
            Margin = new Thickness(6, 4),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = global::Avalonia.Media.TextTrimming.CharacterEllipsis,
        };
        fileName.Bind(TextBlock.TextProperty, new AvaloniaBinding(nameof(ShellViewModel.Title)));
        fileName.Bind(ToolTip.TipProperty, new AvaloniaBinding(nameof(ShellViewModel.ProjectFilePath)));
        fileName.ContextMenu = AvaloniaContextMenus.CreateRebuildingMenu(
            () => ProjectTitleContextMenuBuilder.Build(_shell.ProjectFilePath, _fileSystemRevealService, _clipboardService));
        // The name hit-tests as client area (a caption role would swallow its right-click menu), so
        // a left drag and double-click on it are routed to the window as the empty title space does.
        fileName.PointerPressed += (_, e) => OnProjectNamePressed(e);
        Grid.SetColumn(fileName, 2);

        Grid row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"),
            // Room for the caption buttons: on the right on Windows, the traffic lights on the left on macOS.
            Margin = !drawsInTitleBar ? new Thickness(0)
                : OperatingSystem.IsMacOS() ? new Thickness(72, 0, 0, 0)
                : new Thickness(0, 0, 140, 0),
        };
        if (drawsInTitleBar)
        {
            row.Bind(HeightProperty, ScaledWithFont(TitleBarHeight));
        }
        row.Children.Add(_logo);
        if (menu != null)
        {
            row.Children.Add(menu);
        }
        row.Children.Add(fileName);
        return row;
    }

    private void OnProjectNamePressed(PointerPressedEventArgs e)
    {
        // Under a system title bar (Linux) the name is ordinary client area, as before.
        if (!DrawsInTitleBar || !e.Properties.IsLeftButtonPressed)
        {
            return;
        }
        if (e.ClickCount == 2)
        {
            e.Handled = true;
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }
        BeginWindowMove(e);
    }

    // A size in pixels at the default base font size, grown or shrunk with the base font size (the zoom).
    private IObservable<object?> ScaledWithFont(double sizeAtDefault) =>
        this.GetResourceObservable(FontSizeKey, size =>
            (object)Math.Round(sizeAtDefault * (size is double baseSize ? baseSize : DefaultFontSize) / DefaultFontSize));

    // The shared light/dark logo choice (MainWindowIconLogic), loaded from this head's resources.
    private void RefreshLogo()
    {
        ThemeMode mode = ActualThemeVariant == ThemeVariant.Light ? ThemeMode.Light : ThemeMode.Dark;
        string logoFile = MainWindowIconLogic.GetIconSource(mode).Split('/')[^1];
        _logo.Source = new global::Avalonia.Media.Imaging.Bitmap(AssetLoader.Open(new Uri("avares://Gum/" + logoFile)));
    }

    void IRecipient<CloseMainWindowMessage>.Receive(CloseMainWindowMessage message) => Close();

    /// <summary>
    /// For unattended runs (<c>--exit-after</c>), called before the window is shown: it opens without
    /// activating, off-screen at its default size and not minimized (a minimized window stops
    /// rendering), and leaves the saved placement alone.
    /// </summary>
    public void ShowInBackground()
    {
        IsInBackground = true;
        BackgroundWindowPlacement.Apply(this, placeBeforeShowing: !OperatingSystem.IsMacOS());
    }
}
