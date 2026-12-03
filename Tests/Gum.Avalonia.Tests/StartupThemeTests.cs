using Avalonia;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.Messaging;
using Gum.Avalonia.Diagnostics.CrashReporting;
using Gum.Avalonia.Services;
using Gum.Avalonia.Tests.Harness;
using Gum.Dialogs;
using Gum.Settings;
using Shouldly;

namespace Gum.Avalonia.Tests;

/// <summary>
/// The saved theme is applied before the head shows any window or dialog, so none of them opens in
/// the OS theme first (#8821).
/// </summary>
public class StartupThemeTests
{
    [AvaloniaFact]
    public void ApplyThemeBeforeFirstWindow_SavedDark_ConsentPromptOpensDark()
    {
        MemoryWritableOptions<ThemeSettings> themeSettings = new MemoryWritableOptions<ThemeSettings>();
        themeSettings.CurrentValue.Mode = ThemeMode.Dark;
        // Its own messenger: the shared one would reach recipients other tests left behind.
        AvaloniaThemingService theming = new AvaloniaThemingService(new WeakReferenceMessenger(), themeSettings);
        ThemeVariant? toolVariant = Application.Current!.RequestedThemeVariant;
        using HeadDialogScript dialogs = new HeadDialogScript();
        ThemeVariant? promptVariant = null;
        try
        {
            // What the app starts with before the startup sequence runs.
            Application.Current.RequestedThemeVariant = ThemeVariant.Light;

            App.ApplyThemeBeforeFirstWindow(theming, themeOverride: null);

            Application.Current.RequestedThemeVariant.ShouldBe(ThemeVariant.Dark);
            dialogs.When(1, prompt =>
            {
                promptVariant = prompt.Window.ActualThemeVariant;
                prompt.ClickButton(CrashReportingConsent.DontSendText);
            });
            new CrashReportingConsent(new MemoryWritableOptions<CrashReportingSettings>(), dialogs.Service).PromptIfUnset(isUnattended: false);
            dialogs.AssertFinished();
            promptVariant.ShouldBe(ThemeVariant.Dark);
        }
        finally
        {
            Application.Current.RequestedThemeVariant = toolVariant;
        }
    }

    [AvaloniaFact]
    public void ApplyThemeBeforeFirstWindow_ThemeOverride_WinsOverTheSavedTheme()
    {
        MemoryWritableOptions<ThemeSettings> themeSettings = new MemoryWritableOptions<ThemeSettings>();
        themeSettings.CurrentValue.Mode = ThemeMode.Dark;
        AvaloniaThemingService theming = new AvaloniaThemingService(new WeakReferenceMessenger(), themeSettings);
        ThemeVariant? toolVariant = Application.Current!.RequestedThemeVariant;
        try
        {
            App.ApplyThemeBeforeFirstWindow(theming, themeOverride: "light");

            Application.Current.RequestedThemeVariant.ShouldBe(ThemeVariant.Light);
        }
        finally
        {
            Application.Current.RequestedThemeVariant = toolVariant;
        }
    }
}
