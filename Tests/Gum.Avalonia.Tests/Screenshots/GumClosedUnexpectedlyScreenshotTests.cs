using Avalonia.Styling;
using Gum.Avalonia.Tests.Harness;
using Gum.Diagnostics;
using Gum.Services.Dialogs;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>The "Gum closed unexpectedly" message shown at the launch after a fatal crash, for each automatic-report outcome (#8835).</summary>
[Trait("Category", PrScreenshot.Category)]
public class GumClosedUnexpectedlyScreenshotTests
{
    private const string ShownLogPath = @"C:\Gum\CrashLogs\Reported\crash-20261203-101500-000.txt";

    [Fact]
    public void GumClosedUnexpectedlyMessage() => PrScreenshot.Run(() =>
    {
        foreach (AutomaticReport automaticReport in Enum.GetValues<AutomaticReport>())
        {
            MessageDialogViewModel viewModel = new MessageDialogViewModel { Title = "Gum Error", Message = CreateMessage(automaticReport) };
            using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Dark);
            window.Save("8835-gum-closed-unexpectedly-" + automaticReport.ToString().ToLowerInvariant());
        }
    });

    // The real reporter writes and moves the log, so it gets a temp folder; the window shows a
    // made-up path because a screenshot must not show the user's profile folder.
    private static string CreateMessage(AutomaticReport automaticReport)
    {
        string directory = Path.Combine(Path.GetTempPath(), "8835_" + Guid.NewGuid().ToString("N"));
        try
        {
            CrashReporter crashedSession = new CrashReporter(directory, "1.0", _ => { });
            string logPath = crashedSession.ReportFatal(new InvalidOperationException("boom"), "Unhandled exception")!;
            crashedSession.RecordFatalAutomaticReport(logPath, automaticReport);

            string? shown = null;
            new CrashReporter(directory, "1.0", message => shown = message).PromptForPreviousCrash();
            string reportedPath = Path.Combine(directory, "Reported", Path.GetFileName(logPath));
            return shown!.Replace(reportedPath, ShownLogPath);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }
}
