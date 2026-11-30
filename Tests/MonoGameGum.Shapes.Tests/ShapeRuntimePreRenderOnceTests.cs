using Gum.GueDeriving;
using Gum.Renderables;
using RenderingLibrary.Graphics;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// A two-slot shape runtime (fill + stroke) resolves its properties once per frame. The renderer's
/// PreRender walk reaches both slots; only the slot that is the runtime's contained object
/// forwards to the runtime, so the stroke slot does not run it a second time.
/// </summary>
public class ShapeRuntimePreRenderOnceTests : RegistrationIsolatedTest
{
    public ShapeRuntimePreRenderOnceTests()
    {
        AposShapeRuntime.RegisterRuntimeTypes();
        ShapeRenderer.Self.SetIsInitializedForTesting(true);
    }

    private class CountingCircleRuntime : CircleRuntime
    {
        public int PreRenderCount;
        public override void PreRender()
        {
            PreRenderCount++;
            base.PreRender();
        }
    }

    private class CountingRectangleRuntime : RectangleRuntime
    {
        public int PreRenderCount;
        public override void PreRender()
        {
            PreRenderCount++;
            base.PreRender();
        }
    }

    [Fact]
    public void PreRender_BothCircleSlotsWalked_RunsTheRuntimeOnce()
    {
        CountingCircleRuntime sut = new() { Width = 20, Height = 20, StrokeWidth = 2 };
        IRenderableIpso fill = (IRenderableIpso)sut.RenderableComponent!;
        IRenderableIpso stroke = fill.Children[0];

        ((IRenderable)fill).PreRender();
        ((IRenderable)stroke).PreRender();

        sut.PreRenderCount.ShouldBe(1);
    }

    [Fact]
    public void PreRender_BothRectangleSlotsWalked_RunsTheRuntimeOnce()
    {
        CountingRectangleRuntime sut = new() { Width = 20, Height = 20, StrokeWidth = 2 };
        IRenderableIpso fill = (IRenderableIpso)sut.RenderableComponent!;
        IRenderableIpso stroke = fill.Children[0];

        ((IRenderable)fill).PreRender();
        ((IRenderable)stroke).PreRender();

        sut.PreRenderCount.ShouldBe(1);
    }

    [Fact]
    public void PreRender_ClonedCircleSlotsWalked_DoesNotRunTheSourceRuntime()
    {
        CountingCircleRuntime source = new() { Width = 20, Height = 20, StrokeWidth = 2 };
        CountingCircleRuntime clone = (CountingCircleRuntime)source.Clone();
        IRenderableIpso fill = (IRenderableIpso)clone.RenderableComponent!;

        ((IRenderable)fill).PreRender();
        ((IRenderable)fill.Children[0]).PreRender();

        source.PreRenderCount.ShouldBe(0);
    }

    [Fact]
    public void PreRender_ClonedRectangleSlotsWalked_DoesNotRunTheSourceRuntime()
    {
        CountingRectangleRuntime source = new() { Width = 20, Height = 20, StrokeWidth = 2 };
        CountingRectangleRuntime clone = (CountingRectangleRuntime)source.Clone();
        IRenderableIpso fill = (IRenderableIpso)clone.RenderableComponent!;

        ((IRenderable)fill).PreRender();
        ((IRenderable)fill.Children[0]).PreRender();

        source.PreRenderCount.ShouldBe(0);
    }
}
