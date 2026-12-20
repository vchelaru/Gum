using Gum;
using Gum.GueDeriving;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;
using SkiaSharp;

namespace SkiaGum.Tests.Renderer;

/// <summary>
/// A Skia shape runtime subclass that overrides <see cref="GraphicalUiElement.PreRender()"/> has that
/// override run once per frame on every draw path (#9404: the Skia renderer calls
/// PreRender(ISystemManagers), which must still reach the override exactly once).
/// </summary>
public class PreRenderOverrideRunsOnceTests
{
    public enum DrawPath { GumBatch, GumBatchNested, Root, AddToManagers }

    private sealed class CountingCircleRuntime : CircleRuntime
    {
        public int PreRenderCount { get; private set; }

        public override void PreRender()
        {
            PreRenderCount++;
            base.PreRender();
        }
    }

    public PreRenderOverrideRunsOnceTests()
    {
        GraphicalUiElement.SetPropertyOnRenderable = CustomSetPropertyOnRenderable.SetPropertyOnRenderable;
    }

    [Theory]
    [InlineData(DrawPath.GumBatch)]
    [InlineData(DrawPath.GumBatchNested)]
    [InlineData(DrawPath.Root)]
    [InlineData(DrawPath.AddToManagers)]
    public void CircleRuntimeSubclass_PreRenderOverride_RunsOncePerFrame(DrawPath path)
    {
        using SKSurface surface = SKSurface.Create(new SKImageInfo(32, 32));
        GumService.Default.Initialize(surface.Canvas, 32, 32);
        CountingCircleRuntime circle = new() { Width = 20, Height = 20, StrokeWidth = 2 };

        switch (path)
        {
            case DrawPath.GumBatch:
            case DrawPath.GumBatchNested:
                GraphicalUiElement root = circle;
                if (path == DrawPath.GumBatchNested)
                {
                    root = new ContainerRuntime();
                    root.AddChild(circle);
                }
                GumBatch gumBatch = new();
                gumBatch.Begin();
                gumBatch.Draw(root);
                gumBatch.End();
                break;
            case DrawPath.Root:
                GumService.Default.Root.AddChild(circle);
                try
                {
                    GumService.Default.Draw();
                }
                finally
                {
                    GumService.Default.Root.Children.Remove(circle);
                }
                break;
            default:
                circle.AddToManagers(SystemManagers.Default, null);
                try
                {
                    SystemManagers.Default.Renderer.Draw(SystemManagers.Default);
                }
                finally
                {
                    circle.RemoveFromManagers();
                }
                break;
        }

        circle.PreRenderCount.ShouldBe(1);
    }
}
