using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System.Runtime.CompilerServices;

namespace RaylibGum.Tests;

public class GumServiceSingleRootUpdateTests : BaseTestClass
{
    [Fact]
    public void UpdateWithSingleRoot_DoesNotKeepTheRootAlive()
    {
        WeakReference rootReference = UpdateWithSingleRootThenDropIt();
        // A later frame over other roots replaces FormsUtilities.LastEventRoots, the only other holder.
        Gum.GumService.Default.Update(2.0, Array.Empty<GraphicalUiElement>());

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        rootReference.IsAlive.ShouldBeFalse();
    }

    // Not inlined, so no local in the test method keeps the root reachable.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference UpdateWithSingleRootThenDropIt()
    {
        InteractiveGue root = new InteractiveGue(new InvisibleRenderable());
        Gum.GumService.Default.Update(1.0, (GraphicalUiElement)root);
        return new WeakReference(root);
    }
}
