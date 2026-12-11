using GumPreview;
using Shouldly;

namespace Gum.Presentation.Tests.GumPreview;

public class PreviewFramePacerTests
{
    [Fact]
    public void MillisecondsToSleep_FirstFrame_IsZero()
    {
        PreviewFramePacer pacer = new PreviewFramePacer(frameMilliseconds: 16);

        pacer.MillisecondsToSleep(nowMilliseconds: 100).ShouldBe(0);
    }

    [Fact]
    public void MillisecondsToSleep_FastFrame_SleepsToTheNextTick()
    {
        PreviewFramePacer pacer = new PreviewFramePacer(frameMilliseconds: 16);
        pacer.MillisecondsToSleep(nowMilliseconds: 100);

        pacer.MillisecondsToSleep(nowMilliseconds: 104).ShouldBe(12);
    }

    [Fact]
    public void MillisecondsToSleep_AfterALongStall_RestartsFromNow()
    {
        PreviewFramePacer pacer = new PreviewFramePacer(frameMilliseconds: 16);
        pacer.MillisecondsToSleep(nowMilliseconds: 100);

        pacer.MillisecondsToSleep(nowMilliseconds: 500).ShouldBe(0);
        pacer.MillisecondsToSleep(nowMilliseconds: 501).ShouldBe(15);
    }
}
