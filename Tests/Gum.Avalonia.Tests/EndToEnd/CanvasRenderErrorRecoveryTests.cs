using Gum.DataTypes;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>
/// A canvas frame that throws shows the error over the canvas, and the canvas recovers on the next
/// frame once the cause is gone: it draws again and clicks select again (#9312).
/// </summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class CanvasRenderErrorRecoveryTests
{
    // Stands in for any renderable whose draw throws on a bad value, mid-batch.
    private sealed class ThrowingRenderable : InvisibleRenderable
    {
        public bool IsThrowing { get; set; } = true;

        public override void Render(ISystemManagers managers)
        {
            if (IsThrowing)
            {
                throw new ArgumentException("Invalid Width: ∞");
            }
        }
    }

    [Fact]
    public void RenderError_ShowsUntilTheCauseIsGone_ThenTheCanvasDrawsAndSelectsAgain()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            using CanvasHarness canvas = new CanvasHarness();
            ComponentSave button = canvas.Project.AddComponent("Button");
            InstanceSave box = canvas.AddInstance(button, "Box", "Rectangle", x: 20, y: 20, width: 60, height: 40);
            canvas.Tree.Click(canvas.Tree.NodeFor(button));

            ThrowingRenderable throwing = new ThrowingRenderable { X = 300, Y = 300, Width = 50, Height = 50 };
            Renderer.Self.MainLayer.Add(throwing);
            try
            {
                canvas.FrameAllowingErrors().Count.ShouldBe(1);
                canvas.Canvas.ShownErrorMessage.ShouldNotBeNull();

                // While the cause stays, the error stays on the canvas but is not reported again.
                canvas.FrameAllowingErrors().ShouldBeEmpty();
                canvas.Canvas.ShownErrorMessage.ShouldNotBeNull();

                throwing.IsThrowing = false;

                canvas.FrameAllowingErrors().ShouldBeEmpty();
                canvas.Canvas.ShownErrorMessage.ShouldBeNull();
                canvas.Click(canvas.WindowPointOf(50, 40));
                canvas.Project.SelectedState.SelectedInstance.ShouldBeSameAs(box, canvas.Describe());
            }
            finally
            {
                Renderer.Self.MainLayer.Remove(throwing);
            }

            canvas.AssertOracles();
        });
    }
}
