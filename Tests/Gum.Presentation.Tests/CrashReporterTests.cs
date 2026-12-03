using Gum.Diagnostics;
using Shouldly;

namespace Gum.Presentation.Tests;

public class CrashReporterTests : IDisposable
{
    private readonly string _directory;
    private readonly List<string> _notifications;

    public CrashReporterTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "CrashReporterTests_" + Guid.NewGuid().ToString("N"));
        _notifications = new List<string>();
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public void ReportRecoverable_WritesLogWithVersionAndStack_AndTellsTheUserWhereItIs()
    {
        CrashReporter reporter = new CrashReporter(_directory, "2026.9.1", _notifications.Add);
        Exception exception = CreateThrownException("something broke");

        string? logPath = reporter.ReportRecoverable(exception, "UI thread");

        logPath.ShouldNotBeNull();
        Path.GetDirectoryName(logPath).ShouldBe(_directory);
        string log = File.ReadAllText(logPath);
        log.ShouldContain("2026.9.1");
        log.ShouldContain("UI thread");
        log.ShouldContain("something broke");
        log.ShouldContain(nameof(CreateThrownException));
        _notifications.Count.ShouldBe(1);
        _notifications[0].ShouldContain(logPath);
    }

    [Fact]
    public void ReportRecoverable_NoAutomaticReport_SaysSo_AndAsksForAGitHubIssue()
    {
        new CrashReporter(_directory, "1.0", _notifications.Add).ReportRecoverable(new InvalidOperationException("x"), "UI thread");

        _notifications.Single().ShouldContain("No report was sent to the Gum developers automatically.");
        _notifications.Single().ShouldContain("github.com/vchelaru/Gum/issues");
    }

    [Fact]
    public void ReportRecoverable_AutomaticReportSent_SaysSo_WithoutAskingForAGitHubIssue()
    {
        new CrashReporter(_directory, "1.0", _notifications.Add)
            .ReportRecoverable(new InvalidOperationException("x"), "UI thread", AutomaticReport.Sent);

        _notifications.Single().ShouldContain("A report was sent to the Gum developers automatically.");
        _notifications.Single().ShouldNotContain("github.com");
    }

    [Fact]
    public void ReportRecoverable_AutomaticReportFailed_SaysSo_AndAsksForAGitHubIssue()
    {
        new CrashReporter(_directory, "1.0", _notifications.Add)
            .ReportRecoverable(new InvalidOperationException("x"), "UI thread", AutomaticReport.Failed);

        _notifications.Single().ShouldContain("The automatic report to the Gum developers could not be sent.");
        _notifications.Single().ShouldContain("github.com/vchelaru/Gum/issues");
    }

    [Fact]
    public void LogRecoverable_WritesLog_WithoutTellingTheUser()
    {
        CrashReporter reporter = new CrashReporter(_directory, "1.0", _notifications.Add);

        string? logPath = reporter.LogRecoverable(new InvalidOperationException("quiet"), "Unobserved task");

        logPath.ShouldNotBeNull();
        File.ReadAllText(logPath).ShouldContain("quiet");
        _notifications.ShouldBeEmpty();
    }

    [Fact]
    public void ReportRecoverable_SecondError_IsLoggedWithoutAnotherMessage()
    {
        CrashReporter reporter = new CrashReporter(_directory, "1.0", _notifications.Add);

        string? first = reporter.ReportRecoverable(new InvalidOperationException("first"), "UI thread");
        string? second = reporter.ReportRecoverable(new InvalidOperationException("second"), "UI thread");

        first.ShouldNotBeNull();
        second.ShouldNotBeNull();
        second.ShouldNotBe(first);
        File.ReadAllText(second).ShouldContain("second");
        _notifications.Count.ShouldBe(1);
    }

    [Fact]
    public void ReportRecoverable_PastTheSessionCap_StopsWritingFiles()
    {
        CrashReporter reporter = new CrashReporter(_directory, "1.0", _notifications.Add);

        for (int i = 0; i < CrashReporter.MaxLogFilesPerSession; i++)
        {
            reporter.ReportRecoverable(new InvalidOperationException("error " + i), "UI thread").ShouldNotBeNull();
        }
        string? pastCap = reporter.ReportRecoverable(new InvalidOperationException("one too many"), "UI thread");

        pastCap.ShouldBeNull();
        Directory.GetFiles(_directory).Length.ShouldBe(CrashReporter.MaxLogFilesPerSession);
        reporter.ReportFatal(new InvalidOperationException("the crash"), "Unhandled exception").ShouldNotBeNull();
    }

    [Fact]
    public void ReportRecoverable_UnwritableFolder_DoesNotThrow_AndStillTellsTheUser()
    {
        string blockingFile = Path.Combine(Path.GetTempPath(), "CrashReporterTests_file_" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(blockingFile, "");
        try
        {
            CrashReporter reporter = new CrashReporter(blockingFile, "1.0", _notifications.Add);

            string? logPath = reporter.ReportRecoverable(new InvalidOperationException("no disk"), "UI thread");

            logPath.ShouldBeNull();
            _notifications.Count.ShouldBe(1);
            _notifications[0].ShouldContain("no disk");
        }
        finally
        {
            File.Delete(blockingFile);
        }
    }

    [Fact]
    public void PromptForPreviousCrash_AfterAFatalCrash_TellsTheUserOnce()
    {
        CrashReporter crashedSession = new CrashReporter(_directory, "1.0", _notifications.Add);
        string? fatalLog = crashedSession.ReportFatal(new InvalidOperationException("fatal"), "Background thread");
        fatalLog.ShouldNotBeNull();
        _notifications.ShouldBeEmpty();

        CrashReporter nextSession = new CrashReporter(_directory, "1.0", _notifications.Add);
        nextSession.PromptForPreviousCrash();
        nextSession.PromptForPreviousCrash();

        _notifications.Count.ShouldBe(1);
        _notifications[0].ShouldContain(Path.GetFileName(fatalLog));
        new CrashReporter(_directory, "1.0", _notifications.Add).PromptForPreviousCrash();
        _notifications.Count.ShouldBe(1);
    }

    [Fact]
    public void PromptForPreviousCrash_AutomaticReportSent_SaysSo_WithoutAskingForAGitHubIssue()
    {
        CrashReporter crashedSession = new CrashReporter(_directory, "1.0", _ => { });
        string fatalLog = crashedSession.ReportFatal(new InvalidOperationException("fatal"), "Unhandled exception")!;
        crashedSession.RecordFatalAutomaticReport(fatalLog, AutomaticReport.Sent);

        new CrashReporter(_directory, "1.0", _notifications.Add).PromptForPreviousCrash();

        _notifications.Single().ShouldContain("A report was sent to the Gum developers automatically.");
        _notifications.Single().ShouldNotContain("github.com");
    }

    [Fact]
    public void PromptForPreviousCrash_AutomaticReportFailed_SaysSo_AndAsksForAGitHubIssue()
    {
        CrashReporter crashedSession = new CrashReporter(_directory, "1.0", _ => { });
        string fatalLog = crashedSession.ReportFatal(new InvalidOperationException("fatal"), "Unhandled exception")!;
        crashedSession.RecordFatalAutomaticReport(fatalLog, AutomaticReport.Failed);

        new CrashReporter(_directory, "1.0", _notifications.Add).PromptForPreviousCrash();

        _notifications.Single().ShouldContain("The automatic report to the Gum developers could not be sent.");
        _notifications.Single().ShouldContain("github.com/vchelaru/Gum/issues");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PromptForPreviousCrash_NotSentOrNoRecord_AsksForAGitHubIssue(bool recordNotSent)
    {
        CrashReporter crashedSession = new CrashReporter(_directory, "1.0", _ => { });
        string fatalLog = crashedSession.ReportFatal(new InvalidOperationException("fatal"), "Unhandled exception")!;
        if (recordNotSent)
        {
            crashedSession.RecordFatalAutomaticReport(fatalLog, AutomaticReport.NotSent);
        }

        new CrashReporter(_directory, "1.0", _notifications.Add).PromptForPreviousCrash();

        _notifications.Single().ShouldEndWith("Please attach them to a GitHub issue at github.com/vchelaru/Gum/issues.");
    }

    [Fact]
    public void PromptForPreviousCrash_NoRecordButExceptionMessageLooksLikeOne_AsksForAGitHubIssue()
    {
        new CrashReporter(_directory, "1.0", _ => { })
            .ReportFatal(CreateThrownException("bad state\nAutomatic report: Sent"), "Unhandled exception");

        new CrashReporter(_directory, "1.0", _notifications.Add).PromptForPreviousCrash();

        _notifications.Single().ShouldEndWith("Please attach them to a GitHub issue at github.com/vchelaru/Gum/issues.");
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void RecordFatalAutomaticReport_NoPath_DoesNotThrow(string? logPath)
    {
        Should.NotThrow(() => new CrashReporter(_directory, "1.0", _ => { }).RecordFatalAutomaticReport(logPath!, AutomaticReport.Sent));
    }

    [Fact]
    public void PromptForPreviousCrash_OneOfTwoCrashesNotSent_AsksForAGitHubIssue()
    {
        CrashReporter crashedSession = new CrashReporter(_directory, "1.0", _ => { });
        string sentLog = crashedSession.ReportFatal(new InvalidOperationException("first"), "Unhandled exception")!;
        crashedSession.RecordFatalAutomaticReport(sentLog, AutomaticReport.Sent);
        crashedSession.ReportFatal(new InvalidOperationException("second"), "Unhandled exception");

        new CrashReporter(_directory, "1.0", _notifications.Add).PromptForPreviousCrash();

        _notifications.Single().ShouldContain("github.com/vchelaru/Gum/issues");
    }

    [Fact]
    public void PromptForPreviousCrash_OnlyRecoverableErrorsLogged_SaysNothing()
    {
        CrashReporter previousSession = new CrashReporter(_directory, "1.0", _ => { });
        previousSession.ReportRecoverable(new InvalidOperationException("recovered"), "UI thread");

        new CrashReporter(_directory, "1.0", _notifications.Add).PromptForPreviousCrash();

        _notifications.ShouldBeEmpty();
    }

    [Fact]
    public void ReportRecoverableAskingToSend_FirstError_AsksOnce_AndSendsOnlyOnYes()
    {
        List<(string Message, Action Send)> asks = new List<(string, Action)>();
        int sends = 0;
        CrashReporter reporter = new CrashReporter(_directory, "1.0", _notifications.Add, (message, send) => asks.Add((message, send)));

        string? logPath = reporter.ReportRecoverableAskingToSend(new InvalidOperationException("first"), "UI thread", () => sends++);
        reporter.ReportRecoverableAskingToSend(new InvalidOperationException("second"), "UI thread", () => sends++);

        File.Exists(logPath).ShouldBeTrue();
        _notifications.ShouldBeEmpty();
        (string message, Action yes) = asks.ShouldHaveSingleItem();
        message.ShouldContain(logPath!);
        message.ShouldContain("Send a report of this error to the Gum developers?");
        sends.ShouldBe(0);
        yes();
        sends.ShouldBe(1);
    }

    [Fact]
    public void ReportRecoverableAskingToSend_NoWayToAsk_SaysNothingWasSent()
    {
        int sends = 0;

        new CrashReporter(_directory, "1.0", _notifications.Add)
            .ReportRecoverableAskingToSend(new InvalidOperationException("x"), "UI thread", () => sends++);

        _notifications.ShouldHaveSingleItem().ShouldContain("No report was sent");
        sends.ShouldBe(0);
    }

    [Fact]
    public void PromptForPreviousCrash_UserToBeAsked_AsksAndSendsTheLogOnlyOnYes()
    {
        CrashReporter crashedSession = new CrashReporter(_directory, "1.0", _ => { });
        string logPath = crashedSession.ReportFatal(new InvalidOperationException("boom"), "Unhandled exception")!;
        crashedSession.RecordFatalAutomaticReport(logPath, AutomaticReport.AskUser);
        List<(string Message, Action Send)> asks = new List<(string, Action)>();
        List<string> sentLogs = new List<string>();

        new CrashReporter(_directory, "1.0", _notifications.Add, (message, send) => asks.Add((message, send)))
            .PromptForPreviousCrashAskingToSend(sentLogs.Add);

        _notifications.ShouldBeEmpty();
        (string message, Action yes) = asks.ShouldHaveSingleItem();
        message.ShouldContain("Gum closed unexpectedly last time.");
        message.ShouldContain("Send a report of this crash to the Gum developers?");
        sentLogs.ShouldBeEmpty();
        yes();
        sentLogs.ShouldHaveSingleItem().ShouldContain("boom");
    }

    [Fact]
    public void PromptForPreviousCrash_UserToBeAsked_NoWayToAsk_AsksForAGitHubIssue()
    {
        CrashReporter crashedSession = new CrashReporter(_directory, "1.0", _ => { });
        string logPath = crashedSession.ReportFatal(new InvalidOperationException("boom"), "Unhandled exception")!;
        crashedSession.RecordFatalAutomaticReport(logPath, AutomaticReport.AskUser);

        new CrashReporter(_directory, "1.0", _notifications.Add).PromptForPreviousCrash();

        _notifications.ShouldHaveSingleItem().ShouldContain("github.com/vchelaru/Gum/issues");
    }

    [Fact]
    public void PromptForPreviousCrash_UserToBeAsked_NoWayToSend_DoesNotAsk_AndAsksForAGitHubIssue()
    {
        CrashReporter crashedSession = new CrashReporter(_directory, "1.0", _ => { });
        string logPath = crashedSession.ReportFatal(new InvalidOperationException("boom"), "Unhandled exception")!;
        crashedSession.RecordFatalAutomaticReport(logPath, AutomaticReport.AskUser);
        List<string> asks = new List<string>();

        new CrashReporter(_directory, "1.0", _notifications.Add, (message, _) => asks.Add(message)).PromptForPreviousCrash();

        asks.ShouldBeEmpty();
        _notifications.ShouldHaveSingleItem().ShouldContain("github.com/vchelaru/Gum/issues");
    }

    private static Exception CreateThrownException(string message)
    {
        try
        {
            throw new InvalidOperationException(message);
        }
        catch (InvalidOperationException exception)
        {
            return exception;
        }
    }
}
