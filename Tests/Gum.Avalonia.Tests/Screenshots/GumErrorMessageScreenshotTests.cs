using Avalonia.Styling;
using Gum.Avalonia.Tests.Harness;
using Gum.Diagnostics;
using Gum.Services.Dialogs;

namespace Gum.Avalonia.Tests.Screenshots;

/// <summary>The "Gum Error" message shown for the first error Gum survives in a session, for each automatic-report outcome (#8829).</summary>
[Trait("Category", PrScreenshot.Category)]
public class GumErrorMessageScreenshotTests
{
    private const string ShownLogPath = @"C:\Gum\CrashLogs\error-20261203-101500-000.txt";

    [Fact]
    public void GumErrorMessage() => PrScreenshot.Run(() =>
    {
        foreach (AutomaticReport automaticReport in Enum.GetValues<AutomaticReport>())
        {
            MessageDialogViewModel viewModel = new MessageDialogViewModel { Title = "Gum Error", Message = CreateMessage(automaticReport) };
            using ScreenshotWindow window = PrScreenshot.ShowDialog(viewModel, ThemeVariant.Dark);
            window.Save("8829-gum-error-" + automaticReport.ToString().ToLowerInvariant());
        }
    });

    // The real reporter writes the log, so it gets a temp folder; the window shows a made-up path
    // because a screenshot must not show the user's profile folder.
    private static string CreateMessage(AutomaticReport automaticReport)
    {
        string directory = Path.Combine(Path.GetTempPath(), "8829_" + Guid.NewGuid().ToString("N"));
        try
        {
            string? shown = null;
            CrashReporter reporter = new CrashReporter(directory, "1.0", message => shown = message);
            string logPath = reporter.ReportRecoverable(new InvalidOperationException("boom"), "UI thread", automaticReport)!;
            return shown!.Replace(logPath, ShownLogPath);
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
