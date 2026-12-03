using Avalonia.Controls;
using Avalonia.Styling;
using Gum.Avalonia.Diagnostics.CrashReporting;
using Gum.Avalonia.Tests.EndToEnd;
using Gum.Avalonia.Tests.Harness;
using Gum.Dialogs;
using Gum.Services.Dialogs;
using Gum.SettingsWindow;
using Gum.ToolStates;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The Application > Crash reporting page of the Settings window (#8824) in the real window and theme, one
/// contact sheet per theme (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter CrashReportingSettingsScreenshotTests</c>).
/// The test host has no crash-reporting DSN, so the page is registered on a registry of its own.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class CrashReportingSettingsScreenshotTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CrashReportingPage(bool dark) => PrScreenshot.Run(() =>
    {
        IServiceProvider services = TestAppBuilder.Services;
        MemoryWritableOptions<CrashReportingSettings> settings = new MemoryWritableOptions<CrashReportingSettings>();
        settings.CurrentValue.SendCrashReports = true;
        SettingsPageRegistry registry = new SettingsPageRegistry();
        foreach (SettingsPage page in services.GetRequiredService<ISettingsPageRegistry>().Pages)
        {
            registry.Register(page);
        }
        new CrashReportingConsent(settings, Mock.Of<IDialogService>()).AddSettingsPage(registry);

        SettingsDialogViewModel viewModel = new SettingsDialogViewModel(
            registry,
            services.GetRequiredService<IProjectState>(),
            services.GetRequiredService<GeneralSettingsViewModel>(),
            services.GetRequiredService<ThemingDialogViewModel>(),
            services.GetRequiredService<PluginsDialogViewModel>());
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, dark ? ThemeVariant.Dark : ThemeVariant.Light);
        viewModel.SelectPage(CrashReportingConsent.SettingsPageId);
        window.Window.SizeToContent = SizeToContent.Manual;
        window.Window.MaxHeight = double.PositiveInfinity;
        window.Window.Height = 1100;
        PrScreenshot.SaveContactSheet(window.Window, $"8824-settings-crash-reporting-{(dark ? "dark" : "light")}");
    });
}
