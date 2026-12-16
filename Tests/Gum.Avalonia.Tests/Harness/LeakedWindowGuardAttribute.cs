using System.Reflection;
using Avalonia.Threading;
using Xunit.v3;

[assembly: Gum.Avalonia.Tests.Harness.LeakedWindowGuard]

namespace Gum.Avalonia.Tests.Harness;

/// <summary>
/// Fails the test that leaves a <see cref="HeadlessWindowDriver"/> open (a harness created without
/// <c>using</c>), and closes it. Tab views are singletons, so an open window keeps one parented and
/// breaks whichever later test hosts that view, far from the test that leaked it.
/// </summary>
public sealed class LeakedWindowGuardAttribute : BeforeAfterTestAttribute
{
    public override void After(MethodInfo methodUnderTest, IXunitTest test)
    {
        // Drivers are only made on the headless UI thread. A plain [Fact] runs elsewhere, where
        // dispatching to that thread blocks forever, and it cannot have opened one.
        if (!Dispatcher.UIThread.CheckAccess())
        {
            return;
        }
        List<string> leaked = HeadlessWindowDriver.DisposeOpenDrivers();
        if (leaked.Count > 0)
        {
            throw new InvalidOperationException(
                $"{methodUnderTest.Name} left a headless window open hosting {string.Join(", ", leaked)}; dispose its harness with using.");
        }
    }
}
