using Gum.Diagnostics;
using Moq;
using Shouldly;

namespace Gum.Presentation.Tests;

public class CanvasRenderErrorReporterTests
{
    private readonly Mock<ICrashReporter> _crashReporter = new();

    [Fact]
    public void Report_SameErrorEveryFrame_IsReportedOnce()
    {
        CanvasRenderErrorReporter reporter = new CanvasRenderErrorReporter(_crashReporter.Object);

        for (int frame = 0; frame < 3; frame++)
        {
            reporter.Report(CatchFromScale());
        }

        _crashReporter.Verify(x => x.ReportRecoverableSilently(It.IsAny<ArgumentException>(), CanvasRenderErrorReporter.Source), Times.Once);
    }

    [Fact]
    public void Report_TwoDifferentErrors_AreEachReported()
    {
        CanvasRenderErrorReporter reporter = new CanvasRenderErrorReporter(_crashReporter.Object);

        reporter.Report(CatchFromScale());
        reporter.Report(CatchFromWidth());
        reporter.Report(CatchFromScale());

        _crashReporter.Verify(x => x.ReportRecoverableSilently(It.IsAny<Exception>(), CanvasRenderErrorReporter.Source), Times.Exactly(2));
    }

    // Same message, different frame: stands in for two render errors from different renderables.
    private static ArgumentException CatchFromScale() => Catch(() => throw new ArgumentException("not finite"));

    private static ArgumentException CatchFromWidth() => Catch(ThrowFromWidth);

    private static void ThrowFromWidth() => throw new ArgumentException("not finite");

    private static ArgumentException Catch(Action throwing)
    {
        try
        {
            throwing();
        }
        catch (ArgumentException exception)
        {
            return exception;
        }

        throw new InvalidOperationException("Expected a throw.");
    }

    [Fact]
    public void Report_TwoErrorsThrownThroughTheSameFrameworkHelper_AreEachReported()
    {
        CanvasRenderErrorReporter reporter = new CanvasRenderErrorReporter(_crashReporter.Object);

        reporter.Report(CatchNull(ThrowNullFromScale));
        reporter.Report(CatchNull(ThrowNullFromWidth));

        _crashReporter.Verify(x => x.ReportRecoverableSilently(It.IsAny<ArgumentNullException>(), CanvasRenderErrorReporter.Source), Times.Exactly(2));
    }

    private static void ThrowNullFromScale() => ArgumentNullException.ThrowIfNull((object?)null, "scale");

    private static void ThrowNullFromWidth() => ArgumentNullException.ThrowIfNull((object?)null, "width");

    private static ArgumentNullException CatchNull(Action throwing)
    {
        try
        {
            throwing();
        }
        catch (ArgumentNullException exception)
        {
            return exception;
        }

        throw new InvalidOperationException("Expected a throw.");
    }
}
