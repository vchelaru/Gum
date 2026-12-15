using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Shouldly;

namespace Gum.Presentation.Tests;

public class ZoomAnimatorTests
{
    private sealed class ManualTimeProvider : TimeProvider
    {
        public long Ticks { get; private set; }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => Ticks;

        public void Advance(TimeSpan time) => Ticks += time.Ticks;
    }

    private sealed class Host
    {
        public float Zoom { get; set; } = 1f;
        public List<(float X, float Y, float Zoom)> Applied { get; } = new List<(float X, float Y, float Zoom)>();

        public void ApplyZoomAt(float x, float y, float zoom)
        {
            Zoom = zoom;
            Applied.Add((x, y, zoom));
        }
    }

    private static (ZoomAnimator Animator, Host Host, ManualTimeProvider Time) CreateSut()
    {
        Host host = new Host();
        ManualTimeProvider time = new ManualTimeProvider();
        ZoomAnimator animator = new ZoomAnimator(() => host.Zoom, host.ApplyZoomAt, time);
        return (animator, host, time);
    }

    [Fact]
    public void Step_EasesTowardTheTargetWithoutOvershooting_AndEndsExactlyOnIt()
    {
        (ZoomAnimator animator, Host host, _) = CreateSut();
        animator.Retarget(2f, 300, 200);

        float previous = host.Zoom;
        int frames = 0;
        while (animator.Step(1f / 60f))
        {
            host.Zoom.ShouldBeGreaterThan(previous);
            host.Zoom.ShouldBeLessThan(2f);
            previous = host.Zoom;
            frames++;
            frames.ShouldBeLessThan(100);
        }

        host.Zoom.ShouldBe(2f);
        animator.IsAnimating.ShouldBeFalse();
        frames.ShouldBeGreaterThan(3, "a wheel zoom takes several frames, so it reads as motion");
        host.Applied.ShouldAllBe(applied => applied.X == 300 && applied.Y == 200);
    }

    [Fact]
    public void Step_OneLongFrame_LandsWhereSeveralShortFramesOfTheSameTimeDo()
    {
        (ZoomAnimator longFrame, Host longHost, _) = CreateSut();
        (ZoomAnimator shortFrames, Host shortHost, _) = CreateSut();
        longFrame.Retarget(2f, 0, 0);
        shortFrames.Retarget(2f, 0, 0);

        longFrame.Step(0.05f);
        for (int i = 0; i < 5; i++)
        {
            shortFrames.Step(0.01f);
        }

        shortHost.Zoom.ShouldBe(longHost.Zoom, tolerance: 0.0001);
    }

    [Fact]
    public void Tick_MeasuresTimeFromTheRetarget_NotFromBeforeIt_AndRetargetingMidwayKeepsTheClock()
    {
        (ZoomAnimator animator, Host host, ManualTimeProvider time) = CreateSut();
        time.Advance(TimeSpan.FromSeconds(10));
        animator.Retarget(2f, 0, 0);

        time.Advance(TimeSpan.FromMilliseconds(16));
        animator.Tick().ShouldBeTrue("ten idle seconds before the wheel must not count toward the animation");
        float afterOneFrame = host.Zoom;
        afterOneFrame.ShouldBeGreaterThan(1f);

        animator.Retarget(4f, 0, 0);
        time.Advance(TimeSpan.FromMilliseconds(16));
        animator.Tick().ShouldBeTrue();
        host.Zoom.ShouldBeGreaterThan(afterOneFrame);
        animator.Target.ShouldBe(4f);
    }

    [Fact]
    public void Finish_JumpsToTheTargetAboutThePivot_AndCancelAppliesNothing()
    {
        (ZoomAnimator animator, Host host, _) = CreateSut();
        animator.Retarget(2f, 10, 20);
        animator.Finish();
        host.Applied.ShouldBe(new[] { (10f, 20f, 2f) });
        animator.IsAnimating.ShouldBeFalse();

        animator.Retarget(4f, 10, 20);
        animator.Cancel();
        animator.Step(1f).ShouldBeFalse();
        host.Applied.Count.ShouldBe(1);
        host.Zoom.ShouldBe(2f);
    }

    [Fact]
    public void MovePivot_MovesTheHeldPointOnlyWhileAnimating()
    {
        (ZoomAnimator animator, _, _) = CreateSut();
        animator.MovePivot(5, 6);
        animator.PivotX.ShouldBe(0);

        animator.Retarget(2f, 10, 20);
        animator.MovePivot(30, 40);

        animator.PivotX.ShouldBe(30);
        animator.PivotY.ShouldBe(40);
    }
}
