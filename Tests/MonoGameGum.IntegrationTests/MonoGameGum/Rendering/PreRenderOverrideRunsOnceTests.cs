using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using Xunit;

namespace MonoGameGum.IntegrationTests.MonoGameGum.Rendering;

/// <summary>
/// A runtime subclass that overrides <see cref="GraphicalUiElement.PreRender()"/> has that override run
/// once per frame, whether the renderer reaches it through GumBatch or through GumService.Draw (#9402:
/// renderers now call PreRender(ISystemManagers), which must still reach the override).
/// </summary>
[Collection(SharedGame.CollectionName)]
public class PreRenderOverrideRunsOnceTests : BaseTestClass
{
    public enum DrawPath { GumBatch, GumServiceDraw }


    private sealed class CountingCircleRuntime : CircleRuntime
    {
        public int PreRenderCount { get; private set; }

        public override void PreRender()
        {
            PreRenderCount++;
            base.PreRender();
        }
    }

    private sealed class CountingTextRuntime : TextRuntime
    {
        public int PreRenderCount { get; private set; }

        public override void PreRender()
        {
            PreRenderCount++;
            base.PreRender();
        }
    }

    [Theory]
    [InlineData(DrawPath.GumBatch)]
    [InlineData(DrawPath.GumServiceDraw)]
    public void CircleRuntimeSubclass_PreRenderOverride_RunsOncePerFrame(DrawPath path)
    {
        using ShapeGameLease game = new();
        CountingCircleRuntime circle = new() { Width = 20, Height = 20, StrokeWidth = 2 };

        DrawOneFrame(circle, path);

        circle.PreRenderCount.ShouldBe(1);
    }

    [Fact]
    public void TextRuntimeSubclass_PreRenderOverride_RunsOncePerGumBatchFrame()
    {
        using ShapeGameLease game = new();
        CountingTextRuntime text = new() { Text = "Hello" };

        DrawOneFrame(text, DrawPath.GumBatch);

        text.PreRenderCount.ShouldBe(1);
    }

    private static void DrawOneFrame(GraphicalUiElement element, DrawPath path)
    {
        if (path == DrawPath.GumBatch)
        {
            GumBatch batch = new(SystemManagers.Default);
            batch.Begin();
            batch.Draw(element);
            batch.End();
            return;
        }

        Gum.GumService.Default.Root.AddChild(element);
        try
        {
            Gum.GumService.Default.Draw();
        }
        finally
        {
            Gum.GumService.Default.Root.Children.Remove(element);
        }
    }
}
