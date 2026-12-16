using Gum;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.V3;

/// <summary>
/// The policy state every runtime's window fit shares: when the fit is applied, which size is the zoom
/// reference, and how switching or resetting the policy behaves. The host supplies the window size.
/// </summary>
public class WindowFitControllerTests
{
    private (int width, int height) _windowSize = (800, 480);
    private readonly List<(float zoom, float width, float height)> _applied = new();

    private WindowFitController CreateController() =>
        new WindowFitController(() => _windowSize, (zoom, width, height) => _applied.Add((zoom, width, height)));

    [Fact]
    public void EnableZoomToWindow_AppliesImmediatelyAtZoomOne()
    {
        WindowFitController controller = CreateController();

        controller.EnableZoomToWindow();

        _applied.ShouldBe(new[] { (1f, 800f, 480f) });
        controller.IsActive.ShouldBeTrue();
    }

    [Fact]
    public void PollAndApplyFit_WindowUnchanged_DoesNotReapply()
    {
        WindowFitController controller = CreateController();
        controller.EnableZoomToWindow();

        controller.PollAndApplyFit();
        controller.PollAndApplyFit();

        _applied.Count.ShouldBe(1);
    }

    [Fact]
    public void PollAndApplyFit_OnlyOneAxisChanged_Reapplies()
    {
        WindowFitController controller = CreateController();
        controller.EnableZoomToWindow();

        _windowSize = (1600, 480);
        controller.PollAndApplyFit();

        _applied.Count.ShouldBe(2);
        _applied[^1].ShouldBe((1f, 1600f, 480f));
    }

    [Fact]
    public void PollAndApplyFit_NoPolicy_AppliesNothing()
    {
        WindowFitController controller = CreateController();

        _windowSize = (1600, 960);
        controller.PollAndApplyFit();
        controller.ReapplyFit();

        _applied.ShouldBeEmpty();
        controller.IsActive.ShouldBeFalse();
    }

    [Fact]
    public void EnableZoomToWindow_CalledAgainAfterResize_KeepsTheFirstReference()
    {
        WindowFitController controller = CreateController();
        controller.EnableZoomToWindow();
        _windowSize = (1600, 960);

        controller.EnableZoomToWindow(WindowZoomMode.WidthDominant);

        _applied[^1].ShouldBe((2f, 800f, 480f));
    }

    [Fact]
    public void EnableZoomToWindow_AfterExpand_CapturesTheReferenceAtTheZoomCall()
    {
        WindowFitController controller = CreateController();
        controller.EnableExpandToWindow();
        _windowSize = (1200, 720);
        controller.EnableZoomToWindow();

        _windowSize = (2400, 1440);
        controller.PollAndApplyFit();

        _applied[^1].ShouldBe((2f, 1200f, 720f));
    }

    [Fact]
    public void EnableExpandToWindow_AfterZoom_ReplacesTheZoomPolicy()
    {
        WindowFitController controller = CreateController();
        controller.EnableZoomToWindow();
        _windowSize = (1600, 960);

        controller.EnableExpandToWindow();

        _applied[^1].ShouldBe((1f, 1600f, 960f));
    }

    [Fact]
    public void Reset_ClearsThePolicyAndTheReference()
    {
        WindowFitController controller = CreateController();
        controller.EnableZoomToWindow();
        controller.Reset();
        _windowSize = (1600, 960);

        controller.PollAndApplyFit();
        int appliedAfterReset = _applied.Count;
        controller.EnableZoomToWindow();

        appliedAfterReset.ShouldBe(1);
        controller.IsActive.ShouldBeTrue();
        _applied[^1].ShouldBe((1f, 1600f, 960f));
    }
}
