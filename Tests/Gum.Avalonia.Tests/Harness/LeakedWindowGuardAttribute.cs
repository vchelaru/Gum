using System.Reflection;
using Avalonia.Controls;
using Avalonia.Threading;
using Xunit.v3;

[assembly: Gum.Avalonia.Tests.Harness.LeakedWindowGuard]

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// Fails the test that leaves a window it opened still open (a harness created without
/// <c>using</c>, a window not closed after a failure), then detaches its content and closes it. Tab
/// views are singletons, so an open window keeps one parented and breaks whichever later test hosts
/// that view, far from the test that leaked it.
/// </summary>
public sealed class LeakedWindowGuardAttribute : BeforeAfterTestAttribute
{
    private static readonly HashSet<Window> OpenWindows = new HashSet<Window>();

    static LeakedWindowGuardAttribute()
    {
        Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => OpenWindows.Add(window), handledEventsToo: true);
        Window.WindowClosedEvent.AddClassHandler<Window>((window, _) => OpenWindows.Remove(window), handledEventsToo: true);
    }

    private readonly HashSet<Window> _openBefore = new HashSet<Window>();

    public override void Before(MethodInfo methodUnderTest, IXunitTest test)
    {
        _openBefore.Clear();
        _openBefore.UnionWith(OpenWindows);
    }

    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        // Windows are only shown on the headless UI thread. A plain [Fact] runs elsewhere, where
        // dispatching to that thread blocks forever, and it cannot have opened one.
        if (!Dispatcher.UIThread.CheckAccess())
        {
            return;
        }
        List<Window> leaked = OpenWindows.Where(window => !_openBefore.Contains(window)).ToList();
        if (leaked.Count == 0)
        {
            return;
        }
        List<string> names = new List<string>();
        foreach (Window window in leaked)
        {
            names.Add($"{window.GetType().Name} hosting {window.Content?.GetType().Name ?? "nothing"}");
            // Closing alone keeps the content parented to the window.
            window.Content = null;
            window.Close();
            OpenWindows.Remove(window);
        }
        throw new InvalidOperationException(
            $"{methodUnderTest.Name} left a window open ({string.Join(", ", names)}); dispose its harness with using, or close it in a finally.");
    }
}
