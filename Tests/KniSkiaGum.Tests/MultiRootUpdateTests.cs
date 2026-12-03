using System;
using System.Runtime.CompilerServices;
using Gum;
using Gum.Forms;
using Gum.Wireframe;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using XnaGameTime = Microsoft.Xna.Framework.GameTime;

namespace KniSkiaGum.Tests;

/// <summary>
/// The multi-root Update overloads. The cases live in <see cref="SkiaHostTests.MultiRootUpdateTestsBase"/>;
/// this supplies the host's concrete service and covers the GameTime overload only this host has.
/// </summary>
public class MultiRootUpdateTests : SkiaHostTests.MultiRootUpdateTestsBase
{
    protected override IGumService ConcreteService => GumService.Default;

    [Fact]
    public void UpdateWithGameTimeAndSingleRoot_DoesNotKeepTheRootAlive()
    {
        FormsUtilities.SetCursor(new Mock<ICursor>().Object);

        WeakReference rootReference = UpdateWithGameTimeAndSingleRootThenDropIt();
        // A later frame over other roots replaces FormsUtilities.LastEventRoots, the only other holder.
        GumService.Default.Update(new XnaGameTime(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1)), Array.Empty<GraphicalUiElement>());

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        rootReference.IsAlive.ShouldBeFalse();
    }

    // Not inlined, so no local in the test method keeps the root reachable.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference UpdateWithGameTimeAndSingleRootThenDropIt()
    {
        InteractiveGue root = new InteractiveGue(new InvisibleRenderable());
        GumService.Default.Update(new XnaGameTime(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1)), (GraphicalUiElement)root);
        return new WeakReference(root);
    }
}
