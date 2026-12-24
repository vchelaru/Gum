using Gum.Avalonia.Plugins.EditorTab;
using Shouldly;

namespace Gum.Avalonia.Tests.EndToEnd;

/// <summary>The harness reports a canvas that an earlier test left unusable, instead of running the scenario on it.</summary>
[Trait("Category", "EndToEnd")]
[NeedsDisplay]
public class CanvasHarnessTests
{
    [Fact]
    public void CanvasLeftHidden_FailsTheNextHarness_WithTheCanvasState()
    {
        Assert.SkipUnless(CanvasHarness.CanRun, CanvasHarness.SkipReason);
        CanvasHarness.OnUiThread(() =>
        {
            WireframeCanvasControl shared;
            using (CanvasHarness first = new CanvasHarness())
            {
                shared = first.Canvas;
            }
            shared.IsVisible = false;
            try
            {
                InvalidOperationException error = Should.Throw<InvalidOperationException>(() => new CanvasHarness());

                error.Message.ShouldContain("it is hidden");
                error.Message.ShouldContain("isVisible=False");
                error.Message.ShouldContain("device Normal");
            }
            finally
            {
                shared.IsVisible = true;
            }
        });
    }
}
