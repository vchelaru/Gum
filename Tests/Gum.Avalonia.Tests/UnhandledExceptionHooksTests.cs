using System.Runtime.CompilerServices;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Gum.Avalonia.Diagnostics;
using Gum.Avalonia.Shell;
using Gum.Diagnostics;
using Moq;
using Shouldly;
using Tmds.DBus.Protocol;

namespace Gum.Avalonia.Tests;

/// <summary>Exceptions on the UI thread reach the crash reporter and do not end the app.</summary>
public class UnhandledExceptionHooksTests
{
    [AvaloniaFact]
    public void DispatcherException_IsReportedAsRecoverable_AndHandled()
    {
        Mock<ICrashReporter> reporter = new Mock<ICrashReporter>();
        InvalidOperationException thrown = new InvalidOperationException("from a posted job");
        using IDisposable hooks = UnhandledExceptionHooks.InstallDispatcherHook(reporter.Object);

        Dispatcher.UIThread.Post(() => throw thrown);
        Dispatcher.UIThread.RunJobs();

        reporter.Verify(x => x.ReportRecoverable(thrown, It.IsAny<string>()), Times.Once);
    }

    // An async void handler rethrows on the synchronization context it started on, which on the
    // UI thread is the dispatcher, so the same hook covers every async void event handler.
    [AvaloniaFact]
    public void AsyncVoidHandlerException_IsReportedAsRecoverable()
    {
        Mock<ICrashReporter> reporter = new Mock<ICrashReporter>();
        InvalidOperationException thrown = new InvalidOperationException("from async void");
        using IDisposable hooks = UnhandledExceptionHooks.InstallDispatcherHook(reporter.Object);

        bool reported = false;
        reporter.Setup(x => x.ReportRecoverable(thrown, It.IsAny<string>())).Callback(() => reported = true);

        // The real UI thread runs on Avalonia's context; the headless test runner installs xunit's.
        SynchronizationContext? testContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        try
        {
            ThrowAfterAwait(thrown);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(testContext);
        }
        DateTime deadline = DateTime.UtcNow.AddSeconds(5);
        while (!reported && DateTime.UtcNow < deadline)
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }

        reporter.Verify(x => x.ReportRecoverable(thrown, It.IsAny<string>()), Times.Once);
    }

    // Avalonia's Linux desktop integration (global menu, file portal, IME) makes fire-and-forget
    // DBus calls that fault when the desktop lacks the service, e.g. no AppMenu registrar on Cinnamon.
    [Fact]
    public void UnobservedTask_DBusFault_IsLoggedWithoutTellingTheUser()
    {
        Mock<ICrashReporter> reporter = new Mock<ICrashReporter>();
        AggregateException fault = new AggregateException(new DBusErrorReplyException(
            "org.freedesktop.DBus.Error.ServiceUnknown",
            "The name com.canonical.AppMenu.Registrar was not provided by any .service files"));

        UnhandledExceptionHooks.ReportUnobservedTask(reporter.Object, fault);

        reporter.Verify(x => x.LogRecoverable(fault, It.IsAny<string>()), Times.Once);
        reporter.Verify(x => x.ReportRecoverable(It.IsAny<Exception>(), It.IsAny<string>()), Times.Never);
    }

    // A file another process has open (config reload, antivirus, sync client) clears on its own and
    // is nothing the user can act on.
    [Fact]
    public void UnobservedTask_FileInUse_IsLoggedWithoutTellingTheUser()
    {
        Mock<ICrashReporter> reporter = new Mock<ICrashReporter>();
        AggregateException fault = new AggregateException(new AggregateException(
            new IOException("The process cannot access the file 'appsettings.json' because it is being used by another process.")));

        UnhandledExceptionHooks.ReportUnobservedTask(reporter.Object, fault);

        reporter.Verify(x => x.LogRecoverable(fault, It.IsAny<string>()), Times.Once);
        reporter.Verify(x => x.ReportRecoverable(It.IsAny<Exception>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public void UnobservedTask_FaultNotAllDBus_IsReported()
    {
        Mock<ICrashReporter> reporter = new Mock<ICrashReporter>();
        AggregateException fault = new AggregateException(
            new DBusErrorReplyException("org.freedesktop.DBus.Error.ServiceUnknown", "missing"),
            new InvalidOperationException("from Gum"));

        UnhandledExceptionHooks.ReportUnobservedTask(reporter.Object, fault);

        reporter.Verify(x => x.ReportRecoverable(fault, It.IsAny<string>()), Times.Once);
        reporter.Verify(x => x.LogRecoverable(It.IsAny<Exception>(), It.IsAny<string>()), Times.Never);
    }

    // Avalonia faults a Task for every posted job that throws, and nothing observes it, so the
    // finalizer raises the same exception again as an unobserved task.
    [AvaloniaFact]
    public void PostedJobException_IsReportedOnce_WhenItsTaskIsFinalized()
    {
        // Holding the exception does not keep its Task alive; the Task references the exception.
        PostedJobTestException thrown = new PostedJobTestException();
        List<string> reports = new List<string>();
        Mock<ICrashReporter> reporter = new Mock<ICrashReporter>();
        reporter.Setup(x => x.ReportRecoverable(It.IsAny<Exception>(), It.IsAny<string>()))
            .Callback<Exception, string>((exception, source) =>
            {
                // Other tests' posted jobs fault Tasks too, and the finalizer may run them here.
                if (exception == thrown
                    || (exception is AggregateException aggregate && aggregate.Flatten().InnerExceptions.Contains(thrown)))
                {
                    lock (reports)
                    {
                        reports.Add(source + ": " + exception.GetType().Name);
                    }
                }
            });
        using IDisposable processHooks = UnhandledExceptionHooks.InstallProcessHooks(reporter.Object);
        using IDisposable dispatcherHook = UnhandledExceptionHooks.InstallDispatcherHook(reporter.Object);

        PostThrowingMenuAction(thrown);
        Dispatcher.UIThread.RunJobs();
        for (int i = 0; i < 3; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        reports.Count.ShouldBe(1, "Reports: " + string.Join(" | ", reports));
    }

    [AvaloniaFact]
    public void UnobservedTask_WrappingOnlyExceptionsTheDispatcherReported_IsNotReportedAgain()
    {
        Mock<ICrashReporter> reporter = new Mock<ICrashReporter>();
        PostedJobTestException thrown = new PostedJobTestException();
        using IDisposable hooks = UnhandledExceptionHooks.InstallDispatcherHook(reporter.Object);
        Dispatcher.UIThread.Post(() => throw thrown);
        Dispatcher.UIThread.RunJobs();

        UnhandledExceptionHooks.ReportUnobservedTask(reporter.Object, new AggregateException(thrown));

        reporter.Verify(x => x.ReportRecoverable(It.IsAny<Exception>(), It.IsAny<string>()), Times.Once);
        reporter.Verify(x => x.LogRecoverable(It.IsAny<Exception>(), It.IsAny<string>()), Times.Never);
    }

    // A job that calls task.Wait() throws an AggregateException; its Task's fault flattens to the
    // aggregate's inner exceptions.
    [AvaloniaFact]
    public void UnobservedTask_WrappingAnAggregateTheDispatcherReported_IsNotReportedAgain()
    {
        Mock<ICrashReporter> reporter = new Mock<ICrashReporter>();
        AggregateException thrown = new AggregateException(new PostedJobTestException());
        using IDisposable hooks = UnhandledExceptionHooks.InstallDispatcherHook(reporter.Object);
        Dispatcher.UIThread.Post(() => throw thrown);
        Dispatcher.UIThread.RunJobs();

        UnhandledExceptionHooks.ReportUnobservedTask(reporter.Object, new AggregateException(thrown));

        reporter.Verify(x => x.ReportRecoverable(It.IsAny<Exception>(), It.IsAny<string>()), Times.Once);
    }

    [AvaloniaFact]
    public void UnobservedTask_WrappingAReportedAndANewException_IsReported()
    {
        Mock<ICrashReporter> reporter = new Mock<ICrashReporter>();
        PostedJobTestException thrown = new PostedJobTestException();
        using IDisposable hooks = UnhandledExceptionHooks.InstallDispatcherHook(reporter.Object);
        Dispatcher.UIThread.Post(() => throw thrown);
        Dispatcher.UIThread.RunJobs();
        AggregateException fault = new AggregateException(thrown, new InvalidOperationException("not reported yet"));

        UnhandledExceptionHooks.ReportUnobservedTask(reporter.Object, fault);

        reporter.Verify(x => x.ReportRecoverable(fault, It.IsAny<string>()), Times.Once);
    }

    private sealed class PostedJobTestException : Exception
    {
        public PostedJobTestException() : base("thrown from a posted job") { }
    }

    // Not inlined, so no local in the test method keeps the posted job's Task alive through the GC.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void PostThrowingMenuAction(Exception thrown) =>
        MenuItemActions.InvokeAfterClose(() => throw thrown);

    private static async void ThrowAfterAwait(Exception exception)
    {
        await Task.Delay(10).ConfigureAwait(false);
        throw exception;
    }
}
