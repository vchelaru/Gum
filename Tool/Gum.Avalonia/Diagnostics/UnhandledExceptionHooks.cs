using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Avalonia.Threading;
using Gum.Diagnostics;

namespace Gum.Avalonia.Diagnostics;

/// <summary>
/// Routes the process's unhandled-exception paths to an <see cref="ICrashReporter"/>: the UI
/// thread's dispatcher (which also receives <c>async void</c> handlers started on it), unobserved
/// faulted tasks, and the AppDomain's last-chance handler for everything else.
/// </summary>
/// <remarks>
/// Input handlers run from the dispatcher, so their exceptions are survivable. A handler Avalonia
/// runs straight from the Windows window procedure (<c>Window.Activated</c>, for one) bypasses the
/// dispatcher and ends the process; it is still logged, as fatal.
/// </remarks>
public static class UnhandledExceptionHooks
{
    // Avalonia completes a posted job's Task with the exception it throws before handing that
    // exception to the dispatcher hook, and Dispatcher.Post returns no Task to observe. Every
    // throwing job (posted actions, async void continuations, Avalonia's own posts) so reaches the
    // unobserved-task hook again once the finalizer collects that Task. Weak keys: an entry lives
    // only as long as the exception, which the faulted Task keeps alive until it is finalized.
    private static readonly ConditionalWeakTable<Exception, object> _reportedOnUiThread = new();
    private static readonly object _reportedMarker = new();

    /// <summary>
    /// Subscribes the process-wide hooks. Call first thing in <c>Main</c>. It must not touch
    /// <see cref="Dispatcher.UIThread"/>: reading it before Avalonia's platform is set up creates a
    /// dispatcher with no main loop. Dispose to unsubscribe.
    /// </summary>
    public static IDisposable InstallProcessHooks(ICrashReporter reporter)
    {
        EventHandler<UnobservedTaskExceptionEventArgs> onUnobservedTask = (_, e) =>
        {
            ReportUnobservedTask(reporter, e.Exception);
            e.SetObserved();
        };
        UnhandledExceptionEventHandler onAppDomain = (_, e) =>
        {
            Exception exception = e.ExceptionObject as Exception
                ?? new Exception("Non-exception object thrown: " + e.ExceptionObject);
            if (e.IsTerminating)
            {
                reporter.ReportFatal(exception, "Unhandled exception");
            }
            else
            {
                reporter.ReportRecoverable(exception, "Unhandled exception");
            }
        };

        TaskScheduler.UnobservedTaskException += onUnobservedTask;
        AppDomain.CurrentDomain.UnhandledException += onAppDomain;

        return new Subscription(() =>
        {
            TaskScheduler.UnobservedTaskException -= onUnobservedTask;
            AppDomain.CurrentDomain.UnhandledException -= onAppDomain;
        });
    }

    // Avalonia's Linux desktop integration (global menu, file portal, IME) makes fire-and-forget
    // DBus calls that fault when the desktop doesn't provide the service, such as Cinnamon having
    // no AppMenu registrar. Gum doesn't depend on them, so they are logged without a dialog.
    // Likewise a background file operation that hit a file another process had open: transient,
    // and nothing the user can act on.
    // A task that only carries exceptions the UI thread's hook already reported is dropped: see
    // _reportedOnUiThread.
    internal static void ReportUnobservedTask(ICrashReporter reporter, AggregateException exception)
    {
        IReadOnlyCollection<Exception> inners = exception.Flatten().InnerExceptions;
        if (inners.All(inner => _reportedOnUiThread.TryGetValue(inner, out _)))
        {
            return;
        }

        bool isOnlyIgnorable = inners.All(inner => inner.GetType().Namespace == "Tmds.DBus.Protocol" || inner is IOException);
        if (isOnlyIgnorable)
        {
            reporter.LogRecoverable(exception, "Unobserved task");
        }
        else
        {
            reporter.ReportRecoverable(exception, "Unobserved task");
        }
    }

    /// <summary>
    /// Subscribes the UI thread's hook, once Avalonia's platform is set up. Its exceptions are
    /// marked handled, so Gum keeps running. Dispose to unsubscribe.
    /// </summary>
    public static IDisposable InstallDispatcherHook(ICrashReporter reporter)
    {
        DispatcherUnhandledExceptionEventHandler onDispatcher = (_, e) =>
        {
            // Recorded flattened, the same form ReportUnobservedTask compares: a job that threw an
            // AggregateException (a task.Wait()) faults its Task with that aggregate's leaves.
            IEnumerable<Exception> leaves = e.Exception is AggregateException aggregate
                ? aggregate.Flatten().InnerExceptions
                : new[] { e.Exception };
            foreach (Exception leaf in leaves)
            {
                _reportedOnUiThread.AddOrUpdate(leaf, _reportedMarker);
            }
            reporter.ReportRecoverable(e.Exception, "UI thread");
            e.Handled = true;
        };

        Dispatcher.UIThread.UnhandledException += onDispatcher;

        return new Subscription(() => Dispatcher.UIThread.UnhandledException -= onDispatcher);
    }

    private sealed class Subscription : IDisposable
    {
        private Action? _unsubscribe;

        public Subscription(Action unsubscribe)
        {
            _unsubscribe = unsubscribe;
        }

        public void Dispose()
        {
            _unsubscribe?.Invoke();
            _unsubscribe = null;
        }
    }
}
