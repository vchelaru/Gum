using System.Reflection;
using Avalonia.Controls;
using Gum.Avalonia.Shell;
using Microsoft.Extensions.DependencyInjection;
using Xunit.v3;

[assembly: Gum.Avalonia.Tests.Harness.LeakedWindowGuard]

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// Fails the test that leaves a window it opened still open (a harness created without
/// <c>using</c>, a window not closed after a failure), then detaches its content and closes it. Tab
/// views are singletons, so an open window keeps one parented and breaks whichever later test hosts
/// that view, far from the test that leaked it.
/// </summary>
/// <remarks>
/// Never touches <c>Dispatcher.UIThread</c>: reading it off the headless UI thread (from a plain
/// [Fact], or before the session starts) binds the dispatcher to the wrong thread and breaks every
/// later test. A test only answers for windows opened on its own thread, so a plain [Fact] running
/// beside a headless test never sees that test's windows.
/// </remarks>
public sealed class LeakedWindowGuardAttribute : BeforeAfterTestAttribute
{
    private static readonly object Lock = new object();

    /// <summary>Each open window and the managed thread it was opened on.</summary>
    private static readonly Dictionary<Window, int> OpenWindows = new Dictionary<Window, int>();

    static LeakedWindowGuardAttribute()
    {
        Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) =>
        {
            lock (Lock)
            {
                OpenWindows[window] = Environment.CurrentManagedThreadId;
            }
        }, handledEventsToo: true);
        Window.WindowClosedEvent.AddClassHandler<Window>((window, _) =>
        {
            lock (Lock)
            {
                OpenWindows.Remove(window);
            }
        }, handledEventsToo: true);
    }

    private readonly HashSet<Window> _openBefore = new HashSet<Window>();

    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        lock (Lock)
        {
            _openBefore.Clear();
            _openBefore.UnionWith(OpenWindows.Keys);
        }
    }

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        int thread = Environment.CurrentManagedThreadId;
        List<Window> leaked;
        lock (Lock)
        {
            leaked = OpenWindows
                .Where(pair => pair.Value == thread && !_openBefore.Contains(pair.Key))
                .Select(pair => pair.Key)
                .ToList();
        }
        if (leaked.Count == 0)
        {
            return;
        }
        if (leaked.Any(window => window is MainWindow))
        {
            // The container's own main window stays open on purpose: a closed window ignores a
            // WindowState change, which the tests that maximize it rely on. Harnesses detach the
            // tab views it holds before hosting them.
            MainWindow shared = TestAppBuilder.Services.GetRequiredService<MainWindow>();
            leaked.Remove(shared);
            if (leaked.Count == 0)
            {
                return;
            }
        }
        List<string> names = new List<string>();
        foreach (Window window in leaked)
        {
            names.Add($"{window.GetType().Name} hosting {window.Content?.GetType().Name ?? "nothing"}");
            // Closing alone keeps the content parented to the window.
            window.Content = null;
            window.Close();
            lock (Lock)
            {
                OpenWindows.Remove(window);
            }
        }
        throw new InvalidOperationException(
            $"{methodUnderTest.Name} left a window open ({string.Join(", ", names)}); dispose its harness with using, or close it in a finally.");
    }
}
