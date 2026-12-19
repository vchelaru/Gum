using System;
using Gum.Diagnostics;
using Shouldly;
using Xunit;

namespace Gum.ProjectServices.Tests;

public class UiHeartbeatStallDetectorTests
{
    [Fact]
    public void HasNewlyStalled_FalseBeforeThresholdElapses()
    {
        DateTimeOffset start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        UiHeartbeatStallDetector detector = new UiHeartbeatStallDetector(TimeSpan.FromSeconds(5), start);

        detector.HasNewlyStalled(start + TimeSpan.FromSeconds(4)).ShouldBeFalse();
    }

    [Fact]
    public void HasNewlyStalled_TrueOnceThresholdElapsesSinceLastHeartbeat()
    {
        DateTimeOffset start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        UiHeartbeatStallDetector detector = new UiHeartbeatStallDetector(TimeSpan.FromSeconds(5), start);

        detector.HasNewlyStalled(start + TimeSpan.FromSeconds(6)).ShouldBeTrue();
    }

    [Fact]
    public void HasNewlyStalled_FiresOnlyOnceUntilTheNextHeartbeat()
    {
        DateTimeOffset start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        UiHeartbeatStallDetector detector = new UiHeartbeatStallDetector(TimeSpan.FromSeconds(5), start);

        detector.HasNewlyStalled(start + TimeSpan.FromSeconds(6)).ShouldBeTrue();
        detector.HasNewlyStalled(start + TimeSpan.FromSeconds(7)).ShouldBeFalse();
    }

    [Fact]
    public void Heartbeat_ResetsTheStallWindow()
    {
        DateTimeOffset start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        UiHeartbeatStallDetector detector = new UiHeartbeatStallDetector(TimeSpan.FromSeconds(5), start);

        detector.Heartbeat(start + TimeSpan.FromSeconds(3));

        detector.HasNewlyStalled(start + TimeSpan.FromSeconds(7)).ShouldBeFalse();
        detector.HasNewlyStalled(start + TimeSpan.FromSeconds(9)).ShouldBeTrue();
    }

    [Fact]
    public void Heartbeat_AfterAFiredStall_AllowsItToFireAgain()
    {
        DateTimeOffset start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        UiHeartbeatStallDetector detector = new UiHeartbeatStallDetector(TimeSpan.FromSeconds(5), start);

        detector.HasNewlyStalled(start + TimeSpan.FromSeconds(6)).ShouldBeTrue();
        detector.Heartbeat(start + TimeSpan.FromSeconds(7));

        detector.HasNewlyStalled(start + TimeSpan.FromSeconds(10)).ShouldBeFalse();
        detector.HasNewlyStalled(start + TimeSpan.FromSeconds(13)).ShouldBeTrue();
    }

    [Fact]
    public void HasNewlyStalled_FalseWhileSuspended_EvenPastThreshold()
    {
        DateTimeOffset start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        UiHeartbeatStallDetector detector = new UiHeartbeatStallDetector(TimeSpan.FromSeconds(5), start);

        detector.Suspend(start);

        detector.HasNewlyStalled(start + TimeSpan.FromSeconds(30)).ShouldBeFalse();
    }

    [Fact]
    public void Resume_ResetsBaseline_SoElapsedSuspendedTimeDoesNotImmediatelyStall()
    {
        DateTimeOffset start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        UiHeartbeatStallDetector detector = new UiHeartbeatStallDetector(TimeSpan.FromSeconds(5), start);

        detector.Suspend(start);
        DateTimeOffset resumedAt = start + TimeSpan.FromSeconds(30);
        detector.Resume(resumedAt);

        detector.HasNewlyStalled(resumedAt + TimeSpan.FromSeconds(4)).ShouldBeFalse();
    }

    [Fact]
    public void HasNewlyStalled_TrueAfterResume_OnceThresholdElapsesAgain()
    {
        DateTimeOffset start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        UiHeartbeatStallDetector detector = new UiHeartbeatStallDetector(TimeSpan.FromSeconds(5), start);

        detector.Suspend(start);
        DateTimeOffset resumedAt = start + TimeSpan.FromSeconds(30);
        detector.Resume(resumedAt);

        detector.HasNewlyStalled(resumedAt + TimeSpan.FromSeconds(6)).ShouldBeTrue();
    }

    [Fact]
    public void HasNewlyStalled_FalseWhenThePollItselfWasPausedPastTheThreshold()
    {
        // System sleep or a debugger break pauses every thread, the poller included, so a missed
        // heartbeat across that gap says nothing about the UI thread.
        DateTimeOffset start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        UiHeartbeatStallDetector detector = new UiHeartbeatStallDetector(TimeSpan.FromSeconds(5), start);
        detector.HasNewlyStalled(start + TimeSpan.FromSeconds(1)).ShouldBeFalse();

        detector.HasNewlyStalled(start + TimeSpan.FromHours(1)).ShouldBeFalse();
        detector.HasNewlyStalled(start + TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1)).ShouldBeFalse();
    }

    [Fact]
    public void HasNewlyStalled_TrueAfterAPausedPoll_OnceThresholdElapsesWithRegularPolls()
    {
        DateTimeOffset start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        UiHeartbeatStallDetector detector = new UiHeartbeatStallDetector(TimeSpan.FromSeconds(5), start);
        DateTimeOffset afterPause = start + TimeSpan.FromHours(1);
        detector.HasNewlyStalled(start + TimeSpan.FromSeconds(1)).ShouldBeFalse();
        detector.HasNewlyStalled(afterPause).ShouldBeFalse();

        for (int second = 1; second <= 3; second++)
        {
            detector.HasNewlyStalled(afterPause + TimeSpan.FromSeconds(second)).ShouldBeFalse();
        }

        // The second seen before the pause still counts toward the threshold.
        detector.HasNewlyStalled(afterPause + TimeSpan.FromSeconds(4)).ShouldBeTrue();
    }

    [Fact]
    public void HasNewlyStalled_CountsStallTimeObservedBeforeAPausedPoll()
    {
        DateTimeOffset start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        UiHeartbeatStallDetector detector = new UiHeartbeatStallDetector(TimeSpan.FromSeconds(5), start);
        bool reported = false;
        foreach (int second in new[] { 1, 2, 3, 4, 10, 11, 12, 13 })
        {
            reported |= detector.HasNewlyStalled(start + TimeSpan.FromSeconds(second));
        }
        reported.ShouldBeTrue();
    }

    [Fact]
    public void HasNewlyStalled_ReportedStallDoesNotFireAgainAfterAPausedPoll()
    {
        DateTimeOffset start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        UiHeartbeatStallDetector detector = new UiHeartbeatStallDetector(TimeSpan.FromSeconds(5), start);
        int reportCount = 0;
        for (int second = 1; second <= 6; second++)
        {
            reportCount += detector.HasNewlyStalled(start + TimeSpan.FromSeconds(second)) ? 1 : 0;
        }

        DateTimeOffset afterPause = start + TimeSpan.FromHours(1);
        for (int second = 0; second <= 10; second++)
        {
            reportCount += detector.HasNewlyStalled(afterPause + TimeSpan.FromSeconds(second)) ? 1 : 0;
        }

        reportCount.ShouldBe(1);
    }
}
