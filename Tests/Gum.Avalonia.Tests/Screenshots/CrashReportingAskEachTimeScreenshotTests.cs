using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.Threading;
using Gum.Avalonia.Diagnostics.CrashReporting;
using Gum.Avalonia.Dialogs;
using Gum.Avalonia.Shell;
using Gum.Avalonia.Tests.Harness;
using Gum.Menus;
using Gum.Services.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The crash-report consent prompt and the Help > Crash reporting menu (#8823), one contact sheet per
/// theme (<c>GUM_SCREENSHOT_DIR=&lt;folder&gt; dotnet test --filter CrashReportingAskEachTimeScreenshotTests</c>).
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class CrashReportingAskEachTimeScreenshotTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ConsentPrompt(bool dark) => PrScreenshot.Run(() =>
    {
        // The prompt the consent asks for, built the way the dialog service builds a message.
        MessageDialogViewModel? viewModel = null;
        Mock<IDialogService> dialogs = new Mock<IDialogService>();
        dialogs.Setup(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
            .Callback<string, string?, MessageDialogStyle?>((message, title, style) =>
                viewModel = AvaloniaDialogService.CreateMessageViewModel(message, title, style!))
            .Returns(MessageDialogResult.Canceled);
        new CrashReportingConsent(new MemoryWritableOptions<CrashReportingSettings>(), dialogs.Object).PromptIfUnset(isUnattended: false);

        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel!, dark ? ThemeVariant.Dark : ThemeVariant.Light);
        PrScreenshot.SaveContactSheet(window.Window, $"8823-consent-prompt-{(dark ? "dark" : "light")}");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HelpMenu(bool dark) => PrScreenshot.Run(() =>
    {
        MemoryWritableOptions<CrashReportingSettings> settings = new MemoryWritableOptions<CrashReportingSettings>();
        settings.CurrentValue.SendCrashReports = true;
        MenuModel model = TestAppBuilder.Services.GetRequiredService<StandardMenuModelBuilder>().Build();
        new CrashReportingConsent(settings, Mock.Of<IDialogService>()).AddHelpMenuItem(model);
        Menu menu = AvaloniaMenuBuilder.Build(model);
        menu.VerticalAlignment = global::Avalonia.Layout.VerticalAlignment.Top;
        using ScreenshotWindow window = PrScreenshot.Show(menu, 1100, 340, dark ? ThemeVariant.Dark : ThemeVariant.Light);
        MenuItem help = menu.Items.OfType<MenuItem>().Single(item => (string?)item.Header == "Help");

        PrScreenshot.SaveContactSheet(window.Window, $"8823-help-menu-{(dark ? "dark" : "light")}", prepare: _ =>
        {
            help.Open();
            Dispatcher.UIThread.RunJobs();
            MenuItem? crashReporting = help.Items.OfType<MenuItem>()
                .SingleOrDefault(item => (string?)item.Header == CrashReportingConsent.MenuHeader);
            if (crashReporting?.ItemCount > 0)
            {
                crashReporting.Open();
                Dispatcher.UIThread.RunJobs();
            }
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            ScreenshotWindow.Pump(window.Window);
        }, cleanup: () => help.Close());
    });
}
