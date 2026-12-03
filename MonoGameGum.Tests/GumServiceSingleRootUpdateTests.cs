using Gum.Wireframe;
using Microsoft.Xna.Framework;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Runtime.CompilerServices;
using Xunit;

namespace MonoGameGum.Tests;

public class GumServiceSingleRootUpdateTests : BaseTestClass
{
    [Fact]
    public void UpdateWithSingleRoot_DoesNotKeepTheRootAlive()
    {
        WeakReference rootReference = UpdateWithSingleRootThenDropIt();
        // A later frame over other roots replaces FormsUtilities.LastEventRoots, the only other holder.
        Gum.GumService.Default.Update(new GameTime(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1)), Array.Empty<GraphicalUiElement>());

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
        Gum.GumService.Default.Update(new GameTime(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)), (GraphicalUiElement)root);
        return new WeakReference(root);
    }
}
