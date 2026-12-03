using Avalonia.Styling;
using Gum.Avalonia.Diagnostics.CrashReporting;
using Gum.Avalonia.Dialogs;
using Gum.Avalonia.Tests.Harness;
using Gum.Diagnostics;
using Gum.Services.Dialogs;
using Moq;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>
/// The "Gum Error" window for a survived error and the next launch's "Gum closed unexpectedly"
/// window, both with crash reporting set to Ask each time (#8823), one contact sheet per theme.
/// </summary>
[Trait("Category", PrScreenshot.Category)]
public class CrashReportingAskEachTimeErrorScreenshotTests
{
    private const string ShownErrorLogPath = @"C:\Gum\CrashLogs\error-20261203-101500-000.txt";
    private const string ShownCrashLogPath = @"C:\Gum\CrashLogs\Reported\crash-20261203-101500-000.txt";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GumErrorWindow(bool dark) => PrScreenshot.Run(() =>
    {
        MessageDialogViewModel viewModel = WithTempFolder(directory =>
        {
            Capture capture = new Capture();
            CrashReporter inner = capture.CreateReporter(directory);
            string logPath = CreateAskingReporter(inner).ReportRecoverable(new InvalidOperationException("boom"), "UI thread")!;
            return capture.ViewModel!.Replace(logPath, ShownErrorLogPath);
        });
        Save(viewModel, dark, "8823-gum-error-ask");
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void GumClosedUnexpectedlyWindow(bool dark) => PrScreenshot.Run(() =>
    {
        MessageDialogViewModel viewModel = WithTempFolder(directory =>
        {
            string logPath = CreateAskingReporter(new CrashReporter(directory, "1.0", _ => { }))
                .ReportFatal(new InvalidOperationException("boom"), "Unhandled exception")!;
            Capture capture = new Capture();
            CreateAskingReporter(capture.CreateReporter(directory)).PromptForPreviousCrash();
            return capture.ViewModel!.Replace(Path.Combine(directory, "Reported", Path.GetFileName(logPath)), ShownCrashLogPath);
        });
        Save(viewModel, dark, "8823-gum-closed-unexpectedly-ask");
    });

    private static void Save(MessageDialogViewModel viewModel, bool dark, string name)
    {
        string theme = dark ? "dark" : "light";
        using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, dark ? ThemeVariant.Dark : ThemeVariant.Light);
        PrScreenshot.SaveContactSheet(window.Window, $"{name}-{theme}");
        PrScreenshot.SaveWindowAtZoomLevels(window.Window, $"{name}-{theme}");
    }

    private static SentryCrashReporter CreateAskingReporter(ICrashReporter inner)
    {
        MemoryWritableOptions<CrashReportingSettings> settings = new MemoryWritableOptions<CrashReportingSettings>();
        CrashReportingConsent consent = new CrashReportingConsent(settings, Mock.Of<IDialogService>());
        consent.SetChoice(CrashReportingChoice.AskEachTime);
        return new SentryCrashReporter(inner, Mock.Of<ICrashReportSender>(), () => consent.Choice);
    }

    // The real reporter writes the logs, so it gets a temp folder; the window shows a made-up path
    // because a screenshot must not show the user's profile folder.
    private static MessageDialogViewModel WithTempFolder(Func<string, MessageDialogViewModel> create)
    {
        string directory = Path.Combine(Path.GetTempPath(), "8823_" + Guid.NewGuid().ToString("N"));
        try
        {
            return create(directory);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    // Builds the window the head shows for a reporter message or question, the way Program shows them.
    private sealed class Capture
    {
        private readonly Mock<IDialogService> _dialogs = new Mock<IDialogService>();

        public Capture()
        {
            _dialogs.Setup(x => x.ShowMessage(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<MessageDialogStyle?>()))
                .Callback<string, string?, MessageDialogStyle?>((message, title, style) =>
                    ViewModel = AvaloniaDialogService.CreateMessageViewModel(message, title, style ?? MessageDialogStyle.Ok))
                .Returns(MessageDialogResult.Canceled);
        }

        public MessageDialogViewModel? ViewModel { get; private set; }

        public CrashReporter CreateReporter(string directory) =>
            new CrashReporter(directory, "1.0",
                message => _dialogs.Object.ShowMessage(message, CrashReportPrompt.Title),
                (message, send) => CrashReportPrompt.AskToSend(_dialogs.Object, message, send));
    }
}

internal static class MessageDialogViewModelExtensions
{
    public static MessageDialogViewModel Replace(this MessageDialogViewModel viewModel, string oldText, string newText)
    {
        viewModel.Message = viewModel.Message.Replace(oldText, newText);
        return viewModel;
    }
}
