using Gum.Avalonia.Diagnostics.CrashReporting;
using Gum.Diagnostics;
using Moq;
using Shouldly;

namespace Gum.Avalonia.Tests.CrashReporting;

public class SentryCrashReporterTests
{
    private readonly Mock<ICrashReporter> _inner = new();
    private readonly Mock<ICrashReportSender> _sender = new();
    private readonly InvalidOperationException _exception = new InvalidOperationException("boom");
    private bool _isSendingAllowed;
    private bool _askEachTime;

    private SentryCrashReporter Create() => new SentryCrashReporter(_inner.Object, _sender.Object,
        () => _askEachTime ? CrashReportingChoice.AskEachTime : _isSendingAllowed ? CrashReportingChoice.Send : CrashReportingChoice.DontSend);

    [Fact]
    public void EveryCall_IsForwardedToTheInnerReporter()
    {
        _inner.SetupGet(x => x.DirectoryPath).Returns("logs");
        _inner.Setup(x => x.ReportRecoverable(_exception, "ui", AutomaticReport.NotSent)).Returns("r.txt");
        _inner.Setup(x => x.LogRecoverable(_exception, "dbus")).Returns("l.txt");
        _inner.Setup(x => x.ReportFatal(_exception, "domain")).Returns("f.txt");
        SentryCrashReporter reporter = Create();

        reporter.DirectoryPath.ShouldBe("logs");
        reporter.ReportRecoverable(_exception, "ui").ShouldBe("r.txt");
        reporter.LogRecoverable(_exception, "dbus").ShouldBe("l.txt");
        reporter.ReportFatal(_exception, "domain").ShouldBe("f.txt");
        reporter.PromptForPreviousCrash();

        _inner.Verify(x => x.PromptForPreviousCrash(), Times.Once);
    }

    [Fact]
    public void Reports_AreSentOnlyWhenTheUserOptedIn()
    {
        SentryCrashReporter reporter = Create();

        reporter.ReportRecoverable(_exception, "ui");
        reporter.ReportFatal(_exception, "domain");
        _sender.VerifyNoOtherCalls();

        _isSendingAllowed = true;
        reporter.ReportRecoverable(_exception, "ui");
        reporter.ReportFatal(_exception, "domain");

        _sender.Verify(x => x.Send(_exception, "ui", false), Times.Once);
        _sender.Verify(x => x.Send(_exception, "domain", true), Times.Once);
    }

    [Theory]
    [InlineData(false, false, AutomaticReport.NotSent)]
    [InlineData(true, false, AutomaticReport.Sent)]
    [InlineData(true, true, AutomaticReport.Failed)]
    public void ReportRecoverable_TellsTheInnerReporterWhatHappenedToTheReport(bool isSendingAllowed, bool sendThrows, AutomaticReport expected)
    {
        _isSendingAllowed = isSendingAllowed;
        if (sendThrows)
        {
            _sender.Setup(x => x.Send(It.IsAny<Exception>(), It.IsAny<string>(), It.IsAny<bool>())).Throws<HttpRequestException>();
        }

        Create().ReportRecoverable(_exception, "ui");

        _inner.Verify(x => x.ReportRecoverable(_exception, "ui", expected), Times.Once);
    }

    [Theory]
    [InlineData(false, false, AutomaticReport.NotSent)]
    [InlineData(true, false, AutomaticReport.Sent)]
    [InlineData(true, true, AutomaticReport.Failed)]
    public void ReportFatal_RecordsWhatHappenedToTheReportNextToTheLog(bool isSendingAllowed, bool sendThrows, AutomaticReport expected)
    {
        _isSendingAllowed = isSendingAllowed;
        _inner.Setup(x => x.ReportFatal(_exception, "domain")).Returns("f.txt");
        if (sendThrows)
        {
            _sender.Setup(x => x.Send(It.IsAny<Exception>(), It.IsAny<string>(), It.IsAny<bool>())).Throws<HttpRequestException>();
        }

        Create().ReportFatal(_exception, "domain");

        _inner.Verify(x => x.RecordFatalAutomaticReport("f.txt", expected), Times.Once);
    }

    [Fact]
    public void ReportRecoverable_AskEachTime_SendsOnlyWhenTheUserAgrees()
    {
        _askEachTime = true;
        Action? send = null;
        _inner.Setup(x => x.ReportRecoverableAskingToSend(_exception, "ui", It.IsAny<Action>()))
            .Callback<Exception, string, Action>((_, _, action) => send = action)
            .Returns("r.txt");

        Create().ReportRecoverable(_exception, "ui").ShouldBe("r.txt");

        _sender.VerifyNoOtherCalls();
        send.ShouldNotBeNull();
        send();
        _sender.Verify(x => x.Send(_exception, "ui", false), Times.Once);
    }

    [Fact]
    public void ReportRecoverable_AskEachTime_AnAgreedSendThatThrows_IsSwallowed()
    {
        _askEachTime = true;
        Action? send = null;
        _inner.Setup(x => x.ReportRecoverableAskingToSend(_exception, "ui", It.IsAny<Action>()))
            .Callback<Exception, string, Action>((_, _, action) => send = action);
        _sender.Setup(x => x.Send(It.IsAny<Exception>(), It.IsAny<string>(), It.IsAny<bool>())).Throws<HttpRequestException>();

        Create().ReportRecoverable(_exception, "ui");

        send.ShouldNotBeNull();
        Should.NotThrow(send);
    }

    [Fact]
    public void ReportFatal_AskEachTime_SendsNothing_AndRecordsThatTheUserIsAskedNextLaunch()
    {
        _askEachTime = true;
        _inner.Setup(x => x.ReportFatal(_exception, "domain")).Returns("f.txt");

        Create().ReportFatal(_exception, "domain");

        _sender.VerifyNoOtherCalls();
        _inner.Verify(x => x.RecordFatalAutomaticReport("f.txt", AutomaticReport.AskUser), Times.Once);
    }

    [Fact]
    public void ReportFatal_NoLogWritten_RecordsNothing()
    {
        _isSendingAllowed = true;

        Create().ReportFatal(_exception, "domain");

        _inner.Verify(x => x.RecordFatalAutomaticReport(It.IsAny<string>(), It.IsAny<AutomaticReport>()), Times.Never);
    }

    [Fact]
    public void LogRecoverable_IsNeverSent()
    {
        _isSendingAllowed = true;

        Create().LogRecoverable(_exception, "dbus");

        _sender.VerifyNoOtherCalls();
    }

    [Fact]
    public void FailuresInTheInnerReporterOrTheSender_AreSwallowed()
    {
        _isSendingAllowed = true;
        _inner.Setup(x => x.ReportRecoverable(It.IsAny<Exception>(), It.IsAny<string>(), It.IsAny<AutomaticReport>())).Throws<IOException>();
        _inner.Setup(x => x.ReportFatal(It.IsAny<Exception>(), It.IsAny<string>())).Throws<IOException>();
        _inner.Setup(x => x.LogRecoverable(It.IsAny<Exception>(), It.IsAny<string>())).Throws<IOException>();
        _inner.Setup(x => x.PromptForPreviousCrash()).Throws<IOException>();
        _sender.Setup(x => x.Send(It.IsAny<Exception>(), It.IsAny<string>(), It.IsAny<bool>())).Throws<HttpRequestException>();
        SentryCrashReporter reporter = Create();

        Should.NotThrow(() =>
        {
            reporter.ReportRecoverable(_exception, "ui").ShouldBeNull();
            reporter.ReportFatal(_exception, "domain").ShouldBeNull();
            reporter.LogRecoverable(_exception, "dbus").ShouldBeNull();
            reporter.PromptForPreviousCrash();
        });
        // The fatal report is still attempted after the local log failed.
        _sender.Verify(x => x.Send(_exception, "domain", true), Times.Once);
    }

    [Theory]
    [InlineData(CrashReportingChoice.AskEachTime, true)]
    [InlineData(CrashReportingChoice.DontSend, false)]
    [InlineData(CrashReportingChoice.Send, false)]
    public void PromptForPreviousCrash_CrashSavedToAsk_AsksOnlyWhileTheChoiceIsStillAskEachTime(CrashReportingChoice choice, bool shouldAsk)
    {
        string directory = Path.Combine(Path.GetTempPath(), "SentryCrashReporterTests_" + Guid.NewGuid().ToString("N"));
        try
        {
            CrashReporter crashedSession = new CrashReporter(directory, "1.0", _ => { });
            string logPath = crashedSession.ReportFatal(_exception, "Unhandled exception")!;
            crashedSession.RecordFatalAutomaticReport(logPath, AutomaticReport.AskUser);
            List<Action> asks = new List<Action>();
            List<string> notifications = new List<string>();
            CrashReporter inner = new CrashReporter(directory, "1.0", notifications.Add, (_, send) => asks.Add(send));

            new SentryCrashReporter(inner, _sender.Object, () => choice).PromptForPreviousCrash();

            if (shouldAsk)
            {
                notifications.ShouldBeEmpty();
                asks.ShouldHaveSingleItem()();
                _sender.Verify(x => x.SendCrashLog(It.Is<string>(log => log.Contains("boom"))), Times.Once);
            }
            else
            {
                asks.ShouldBeEmpty();
                notifications.ShouldHaveSingleItem().ShouldContain("github.com/vchelaru/Gum/issues");
                _sender.VerifyNoOtherCalls();
            }
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [Fact]
    public void Wrap_EmptyDsn_ReturnsTheInnerReporterWithoutStartingSentry()
    {
        bool started = false;

        ICrashReporter result = SentryCrashReporter.Wrap(_inner.Object, "", () =>
        {
            started = true;
            return _sender.Object;
        }, () => CrashReportingChoice.Send);

        result.ShouldBeSameAs(_inner.Object);
        started.ShouldBeFalse();
    }

    [Fact]
    public void Wrap_StartFails_ReturnsTheInnerReporter()
    {
        ICrashReporter result = SentryCrashReporter.Wrap(_inner.Object, "https://key@example.invalid/1",
            () => throw new ArgumentException("bad dsn"), () => CrashReportingChoice.Send);

        result.ShouldBeSameAs(_inner.Object);
    }

    [Fact]
    public void Wrap_Dsn_WrapsTheInnerReporter()
    {
        ICrashReporter result = SentryCrashReporter.Wrap(_inner.Object, "https://key@example.invalid/1", () => _sender.Object, () => CrashReportingChoice.Send);

        result.ShouldBeOfType<SentryCrashReporter>();
    }

    [Theory]
    [InlineData(CrashReportingChoice.Send, 1)]
    [InlineData(CrashReportingChoice.AskEachTime, 0)]
    [InlineData(CrashReportingChoice.DontSend, 0)]
    public void ReportRecoverableSilently_SendsOnlyWhenOptedInAndNeverTellsTheUser(CrashReportingChoice choice, int expectedSends)
    {
        _inner.Setup(x => x.ReportRecoverableSilently(_exception, "canvas render")).Returns("r.txt");
        SentryCrashReporter reporter = new SentryCrashReporter(_inner.Object, _sender.Object, () => choice);

        reporter.ReportRecoverableSilently(_exception, "canvas render").ShouldBe("r.txt");

        _sender.Verify(x => x.Send(_exception, "canvas render", false), Times.Exactly(expectedSends));
        _inner.Verify(x => x.ReportRecoverable(It.IsAny<Exception>(), It.IsAny<string>()), Times.Never);
        _inner.Verify(x => x.ReportRecoverable(It.IsAny<Exception>(), It.IsAny<string>(), It.IsAny<AutomaticReport>()), Times.Never);
        _inner.Verify(x => x.ReportRecoverableAskingToSend(It.IsAny<Exception>(), It.IsAny<string>(), It.IsAny<Action>()), Times.Never);
    }

    [Theory]
    [InlineData(CrashReportingChoice.Send, false, AutomaticReport.Sent)]
    [InlineData(CrashReportingChoice.Send, true, AutomaticReport.Failed)]
    [InlineData(CrashReportingChoice.AskEachTime, false, AutomaticReport.NotSent)]
    [InlineData(CrashReportingChoice.DontSend, false, AutomaticReport.NotSent)]
    public void ReportFreeze_SendsTheFilesOnlyWhenOptedIn(CrashReportingChoice choice, bool sendThrows, AutomaticReport expected)
    {
        List<string> files = new List<string> { "freeze-a.dmp", "freeze-a.txt" };
        if (sendThrows)
        {
            _sender.Setup(x => x.SendFreeze(It.IsAny<IReadOnlyList<string>>())).Throws<HttpRequestException>();
        }
        SentryCrashReporter reporter = new SentryCrashReporter(_inner.Object, _sender.Object, () => choice);

        reporter.ReportFreeze(files).ShouldBe(expected);

        _sender.Verify(x => x.SendFreeze(files), Times.Exactly(choice == CrashReportingChoice.Send ? 1 : 0));
    }
}
