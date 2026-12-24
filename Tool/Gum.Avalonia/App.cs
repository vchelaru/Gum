using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Messaging;
using Gum.SettingsWindow;
using Gum.Avalonia.Accessibility;
using Gum.Avalonia.Canvas;
using Gum.Avalonia.Diagnostics;
using Gum.Avalonia.Diagnostics.CrashReporting;
using Gum.Avalonia.Services;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Shell.MacOS;
using Gum.Avalonia.Themes;
using Gum.CommandLine;
using Gum.DataTypes;
using Gum.Dialogs;
using Gum.Diagnostics;
using Gum.Managers;
using Gum.Menus;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.Services;
using Gum.Services.Dialogs;
using Gum.Startup;
using Gum.Startup.SingleInstance;
using Gum.ToolStates;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Gum.Avalonia;

/// <summary>
/// The Avalonia application: shows the main window, then runs the shared
/// <see cref="GumStartupSequence"/> with this head's <see cref="AvaloniaHeadStartup"/> steps.
/// </summary>
public sealed class App : Application
{
    private readonly IServiceProvider _services;
    private readonly HeadOptions _options;
    private readonly IFreezeDiagnosticsInbox _freezeDiagnostics;
    private bool _previousSessionEndedDirty;
    private readonly TaskCompletionSource _awaitedOpenRequestsHandled = new TaskCompletionSource();
    private int _handledOpenRequests;

    /// <summary>Creates the app over the built service host.</summary>
    public App(IServiceProvider services, HeadOptions options)
    {
        _services = services;
        _options = options;
        _freezeDiagnostics = new FreezeDiagnosticsInbox(Path.Combine(Program.GetAppDataDirectory(), "FreezeDiagnostics"));
        // macOS names the app menu (its title, "Hide ...") from this, not from the bundle.
        Name = "Gum";
    }

    /// <inheritdoc/>
    public override void Initialize()
    {
        Name = "Gum";
        // macOS sends a Finder-opened document as an activation, not a command-line argument.
        // Subscribe before the main loop starts so one sent at launch isn't missed (#5130).
        if (this.TryGetFeature<IActivatableLifetime>() is { } activatableLifetime)
        {
            FileActivationHandler fileActivationHandler = new FileActivationHandler(
                _services.GetRequiredService<Lazy<IProjectOpenRequestRouter>>());
            activatableLifetime.Activated += fileActivationHandler.HandleActivated;
        }
        if (OperatingSystem.IsMacOS())
        {
            // The app menu must exist before Avalonia's post-setup exporter reads it, or it
            // supplies its own "About Avalonia" menu instead. The About action resolves on click
            // so no tool service is built this early.
            NativeMenu.SetMenu(this, AvaloniaNativeMenuBuilder.BuildAppMenu(
                () => _services.GetRequiredService<StandardMenuModelBuilder>().ShowAbout(),
                MenuTrackingScheduler.InvokeAfterTracking));
        }
        // Compact density: the WPF head's fields and rows are tighter than Fluent's defaults.
        Styles.Add(new FluentTheme { DensityStyle = DensityStyle.Compact });
        FrbThemeResources.Install(Resources);
        // ColorPicker ships its templates separately from the Fluent theme.
        Styles.Add(new StyleInclude(new Uri("avares://Gum/"))
        {
            Source = new Uri("avares://Avalonia.Controls.ColorPicker/Themes/Fluent/Fluent.xaml"),
        });
        Styles.Add(GumChromeStyles.Create());
        AutomationNames.Install();
        if (OperatingSystem.IsMacOS())
        {
            Styles.Add(GumChromeStyles.CreateMacOS());
        }
    }

    /// <inheritdoc/>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            ApplyThemeBeforeFirstWindow(_services.GetRequiredService<AvaloniaThemingService>(), _options.Theme);
            IMessenger messenger = _services.GetRequiredService<IMessenger>();
            IDisposable inputHooks = AppInputHooks.Install(_services.GetRequiredService<ICanvasRedrawScheduler>(),
                _services.GetRequiredService<IOperatingSystemInfo>());
            MainWindow window = _services.GetRequiredService<MainWindow>();
            if (_services.GetService<ICrashReportingConsent>() is { } crashReportingConsent)
            {
                crashReportingConsent.AddHelpMenuItem(_services.GetRequiredService<MenuModel>());
                crashReportingConsent.AddSettingsPage(_services.GetRequiredService<ISettingsPageRegistry>());
            }
            // Agents and CI run this hundreds of times; don't take the user's focus.
            if (_options.ExitAfterSeconds != null)
            {
                window.ShowInBackground();
                if (OperatingSystem.IsMacOS())
                {
                    BackgroundActivationPolicy.Apply();
                }
            }
            desktop.MainWindow = window;
            StartupTiming.Mark("MainWindow resolved");
            _previousSessionEndedDirty = _freezeDiagnostics.BeginSession();
            IDisposable hostStopShutdown = HostStopShutdown.Install(
                _services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping, desktop);

            desktop.Exit += (_, _) =>
            {
                hostStopShutdown.Dispose();
                new ApplicationTeardown(messenger).Run();
                inputHooks.Dispose();
                _freezeDiagnostics.EndSessionCleanly();
            };

            window.Opened += (_, _) =>
            {
                // Before startup runs: requests that arrived while the tool was starting are queued
                // in the inbox, and the router holds them until the startup load has finished.
                _services.GetService<IOpenRequestInbox>()?.Attach(request =>
                    Dispatcher.UIThread.InvokeAsync(() => HandleOpenRequestAsync(request, window)));
                messenger.Send<ApplicationStartupMessage>();
                TaskCompletionSource<UnattendedStartupOutcome> startup = new TaskCompletionSource<UnattendedStartupOutcome>();
                StartupFailureReporter failureReporter = new StartupFailureReporter(window, Console.Error);
                Dispatcher.UIThread.Post(() => _ = SignalStartupAsync(startup, desktop, failureReporter), DispatcherPriority.Background);
                if (_options.ExitAfterSeconds is double seconds)
                {
                    _ = RunUnattendedAsync(AwaitOpenRequestsAsync(startup.Task), seconds, window, desktop, messenger, failureReporter);
                }
                StartFreezeWatchdog();
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    // A request from a later launch: open or select it, then come forward (an unattended run stays put).
    private async Task HandleOpenRequestAsync(OpenRequest request, Window window)
    {
        await _services.GetRequiredService<IProjectOpenRequestRouter>().RequestOpenAsync(request);
        if (_options.ExitAfterSeconds == null)
        {
            BringToFront(window);
        }

        if (_options.AwaitOpenRequests is int awaited && ++_handledOpenRequests >= awaited)
        {
            _awaitedOpenRequestsHandled.TrySetResult();
        }
    }

    internal static void BringToFront(Window window)
    {
        if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
    }

    // The unattended run captures only after the requests it was told to expect have been applied.
    private async Task<UnattendedStartupOutcome> AwaitOpenRequestsAsync(Task<UnattendedStartupOutcome> startup)
    {
        UnattendedStartupOutcome outcome = await startup;
        if (outcome == UnattendedStartupOutcome.Ready && _options.AwaitOpenRequests != null)
        {
            await _awaitedOpenRequestsHandled.Task;
        }

        return outcome;
    }

    private async Task SignalStartupAsync(TaskCompletionSource<UnattendedStartupOutcome> startup,
        IClassicDesktopStyleApplicationLifetime desktop, StartupFailureReporter failureReporter) =>
        startup.SetResult(await RunStartupAsync(desktop, failureReporter));

    private async Task<UnattendedStartupOutcome> RunStartupAsync(IClassicDesktopStyleApplicationLifetime desktop,
        StartupFailureReporter failureReporter)
    {
        UnattendedStartupOutcome outcome = await new HeadStartupRun(failureReporter).RunAsync(() => RunStartupStepsAsync(desktop));

        // Nobody is there to answer in an unattended run, and the modal would hold up its exit.
        if (outcome == UnattendedStartupOutcome.Ready && _options.ExitAfterSeconds == null)
        {
            PromptForUnreportedFreezeDiagnostics();
            _services.GetService<ICrashReporter>()?.PromptForPreviousCrash();
        }
        return outcome;
    }

    private async Task<UnattendedStartupOutcome> RunStartupStepsAsync(IClassicDesktopStyleApplicationLifetime desktop)
    {
        // Before the startup sequence, which may open the New Project dialog, so the two never come back to back.
        _services.GetService<ICrashReportingConsent>()?.PromptIfUnset(isUnattended: _options.ExitAfterSeconds != null);
        await new GumStartupSequence(_services, _services.GetRequiredService<AvaloniaHeadStartup>()).RunAsync();
        StartupTiming.Mark("InitializeGum complete");
        if (!ApplyStartupSelection() && _options.ExitAfterSeconds != null)
        {
            // An unattended run that reports success would show the wrong picture.
            Console.Error.WriteLine("Element not found: " + _options.SelectPath + ". No screenshot was taken.");
            return UnattendedStartupOutcome.Failed;
        }

        ApplyThemeOverride();
        ICommandLineManager commandLine = _services.GetRequiredService<ICommandLineManager>();
        if (!commandLine.ShouldExitImmediately)
        {
            return UnattendedStartupOutcome.Ready;
        }

        // A script running a command-line option sees why it didn't run, and a failure code.
        if (commandLine.UsageError is { } usageError)
        {
            Console.Error.WriteLine(usageError);
            desktop.Shutdown(1);
        }
        else
        {
            desktop.Shutdown();
        }
        return UnattendedStartupOutcome.ExitRequested;
    }

    // --exit-after is the upper bound (#5170): the run captures and exits once startup has finished
    // and the canvas has drawn, and exits nonzero if that hasn't happened in time.
    private async Task RunUnattendedAsync(Task<UnattendedStartupOutcome> startup, double exitAfterSeconds,
        Window window, IClassicDesktopStyleApplicationLifetime desktop, IMessenger messenger,
        StartupFailureReporter failureReporter)
    {
        int? exitCode;
        try
        {
            exitCode = await UnattendedRun.RunAsync(
                startup,
                Task.Delay(TimeSpan.FromSeconds(exitAfterSeconds)),
                exitAfterSeconds,
                nextCanvasFrame: async () => await messenger.Send(new EditorCanvasFrameRequestMessage()),
                zoomToFit: _options.ZoomToFit ? () => messenger.Send(new ZoomCanvasToFitSelectionMessage()).Response?.ToString() : null,
                capture: _options.ScreenshotPath is { } path ? () => CaptureWindow(window, path) : null,
                Console.Out,
                Console.Error,
                describeCanvas: () => messenger.Send(new EditorCanvasStateRequestMessage()).Response,
                settle: () => UiSettle.SettleAsync(window),
                hasShownNotice: () => _services.GetService<UnattendedDialogService>()?.HasShownNotice == true,
                captureDelay: _options.CaptureDelaySeconds is double delay ? () => Task.Delay(TimeSpan.FromSeconds(delay)) : null);
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine("The unattended run failed: " + exception);
            exitCode = 1;
        }

        if (exitCode is int code)
        {
            await OpenAndCloseTransientWindowAsync();

            // A faulted task nobody awaited is reported only when the GC finalizes it, which a short
            // run may never do; collect now so its crash log is written before the run ends.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            failureReporter.OnUnattendedExitStarted();
            desktop.Shutdown(code);
        }
    }

    // A real session opens and closes popups and dialogs constantly, and platform integration can
    // fail on that path (Avalonia's Linux global menu did, #5475). An unattended run exercises it
    // once, closing in the same UI job the way a quickly dismissed popup does, then gives any
    // resulting async fault time to arrive.
    private static async Task OpenAndCloseTransientWindowAsync()
    {
        // Off-screen and unfocused, like the unattended main window.
        Window transient = new Window
        {
            Width = 200,
            Height = 100,
            ShowInTaskbar = false,
            ShowActivated = false,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Position = new PixelPoint(-10000, -10000),
        };
        transient.Show();
        transient.Close();
        await Task.Delay(500);
    }


    // An unattended run can start with an element, and optionally one of its instances, selected.
    private bool ApplyStartupSelection() =>
        _options.SelectPath is not { } path || SelectStartupPath(path, _services.GetRequiredService<ISelectedState>());

    /// <summary>
    /// Selects the element named before the <c>#</c> of <paramref name="path"/> and, when one
    /// follows it, that element's instance; an element that doesn't exist selects nothing.
    /// False when the element, or the named instance, is not found.
    /// </summary>
    internal static bool SelectStartupPath(string path, ISelectedState selectedState)
    {
        string[] parts = path.Split('#', 2);
        if (ObjectFinder.Self.GetElementSave(parts[0]) is not { } element)
        {
            return false;
        }

        InstanceSave? selectedInstance = parts.Length > 1
            ? element.Instances.Find(instance => instance.Name == parts[1])
            : null;
        selectedState.SelectElementAndInstance(element, selectedInstance);

        return parts.Length == 1 || selectedInstance != null;
    }

    // An unattended run can show the other theme variant without changing the saved setting.
    private void ApplyThemeOverride()
    {
        if (_options.Theme is not { } theme)
        {
            return;
        }

        RequestedThemeVariant = ThemeVariantFor(theme);
        _services.GetRequiredService<IMessenger>().Send(new ThemeChangedMessage(_services.GetRequiredService<IThemingService>().EffectiveSettings));
    }

    /// <summary>
    /// Applies the saved theme, or <c>--theme</c> when given, before the head creates any window or
    /// dialog, so none of them shows in the OS theme first (#8821). The startup sequence
    /// applies the saved theme again and tells the plugins.
    /// </summary>
    internal static void ApplyThemeBeforeFirstWindow(AvaloniaThemingService theming, string? themeOverride)
    {
        theming.ApplySavedTheme();
        if (themeOverride != null)
        {
            Current!.RequestedThemeVariant = ThemeVariantFor(themeOverride);
        }
    }

    /// <summary>The variant <c>--theme</c> names: "light" in any case is light, anything else dark.</summary>
    internal static ThemeVariant ThemeVariantFor(string theme) =>
        string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase) ? ThemeVariant.Light : ThemeVariant.Dark;

    // See issue #4781: a permanent, debugger-independent freeze reported between giving a rename/add-state
    // command and its popup appearing. The heartbeat timer proves the UI thread is still pumping; the
    // watchdog itself decides (off the timer) whether a missed heartbeat means it has stalled.
    private void StartFreezeWatchdog()
    {
        UiFreezeWatchdog.Start(_freezeDiagnostics.DirectoryPath);
        DispatcherTimer heartbeat = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        heartbeat.Tick += (_, _) => UiFreezeWatchdog.Heartbeat();
        heartbeat.Start();
    }

    // See issue #4848: a frozen Gum gets killed, so the only moment to tell the user the watchdog
    // captured something is the next launch, once the main window can own the dialog.
    private void PromptForUnreportedFreezeDiagnostics()
    {
        new FreezeDiagnosticsPromptService(
                _freezeDiagnostics,
                _services.GetRequiredService<IDialogService>(),
                _services.GetRequiredService<IFileSystemRevealService>(),
                _services.GetService<ICrashReporter>())
            .PromptIfNeeded(_previousSessionEndedDirty);
    }

    private static void CaptureWindow(Window window, string path)
    {
        // Avalonia 12 draws the caption buttons in a layer of the window's host, above the window's own
        // visual, so a render of the host is the one that shows them.
        Visual root = window.GetVisualParent() ?? window;
        PixelSize pixelSize = new PixelSize(
            (int)Math.Round(root.Bounds.Width * window.RenderScaling),
            (int)Math.Round(root.Bounds.Height * window.RenderScaling));
        using RenderTargetBitmap bitmap = new RenderTargetBitmap(pixelSize, new Vector(96 * window.RenderScaling, 96 * window.RenderScaling));
        bitmap.Render(root);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        bitmap.Save(path);
    }
}
