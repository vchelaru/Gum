using Gum.Wireframe;
using Shouldly;
using System.Linq;
using Xunit;

namespace Gum.Tests.Shared;

/// <summary>
/// What <see cref="ICursor.ScrollWheelChange"/> reports for a mouse state's running wheel total, 120 per notch.
/// </summary>
public abstract class CursorScrollTestsBase
{
    /// <summary>Runs one frame of the host's cursor with this wheel total, and returns the cursor.</summary>
    protected abstract ICursor RunFrame(int wheelTotal);

    private int[] ChangesFor(params int[] wheelTotals) =>
        wheelTotals.Select(total => RunFrame(total).ScrollWheelChange).ToArray();

    [Fact]
    public void WholeNotches_AreReportedInTheirFrame() =>
        ChangesFor(600, 600, 720, 720, 1080, 960, 360, 360, -240).ShouldBe(new[] { 5, 0, 1, 0, 3, -1, -5, 0, -5 });

    [Fact]
    public void PartsOfANotch_AddUpOverFrames() =>
        ChangesFor(0, 50, 100, 150, 200, 250).ShouldBe(new[] { 0, 0, 0, 1, 0, 1 });

    // A trackpad can leave part of a notch behind before a wheel is used.
    [Fact]
    public void WholeNotches_AfterPartOfANotch_AreAllReported() =>
        ChangesFor(0, 50, -70, 50, 170, -70).ShouldBe(new[] { 0, 0, -1, 1, 1, -2 });
}
