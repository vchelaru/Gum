using System.Collections.Generic;
using System.Runtime;
using MonoGameGum.TestsCommon;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Performance;

public class RetainedMemoryMeasurerTests
{
    [Fact]
    public void Measure_ShouldIgnoreBatches_WhenOtherMemoryIsFreedWhileTheyAreBuilt()
    {
        // Stands in for a background thread releasing memory mid-batch: the first two batches each see a different
        // buffer freed while they are built, so two of the first three batches read low.
        const int count = 2000;
        List<byte[]> heldElsewhere = new();
        int calls = 0;

        RetainedMemoryResult result = RetainedMemoryMeasurer.Measure(() =>
        {
            calls++;
            // Allocated inside the factory, not the test method, so no stack temporary of a Debug build keeps the
            // buffers alive after they are removed.
            if (calls == 1)
            {
                heldElsewhere.Add(new byte[20_000]);
                heldElsewhere.Add(new byte[60_000]);
            }
            else if (calls == 1 + count / 2 || calls == 1 + count + count / 2)
            {
                heldElsewhere.RemoveAt(0);
            }
            return new byte[1000];
        }, count);

        // The disturbed batches read 994 and 1014 bytes, outside the tolerance. Two undisturbed batches can both read
        // 8 bytes off (seen on macOS arm64), which is 0.004 bytes per instance.
        result.BytesPerInstance.ShouldBeInRange(1022, 1026, result.ToString());
    }

    [Fact]
    public void Measure_ShouldChargeEachInstanceItsOwnSize_AndNotTheArrayRootingTheBatch()
    {
        // A byte[1000] is 1,024 bytes on a 64-bit heap (header, length, data, padding). The holder's own
        // 8-byte slot per instance would show if the holder were allocated after the baseline reading. The heap
        // reading is process-wide, so the batches are large enough that a few stray kilobytes stay under the
        // tolerance.
        const double expectedBytes = 1024;

        RetainedMemoryResult result = RetainedMemoryMeasurer.Measure(() => new byte[1000], 2000, 8000);

        result.Samples.Count.ShouldBe(2);
        foreach (RetainedMemorySample sample in result.Samples)
        {
            sample.BytesPerInstance.ShouldBeInRange(expectedBytes - 2, expectedBytes + 2, result.ToString());
        }
    }

    [Fact]
    public void Measure_ShouldReadTheInstancesOnly_WhenOtherMemoryIsFreedDuringEveryBatch()
    {
        const int count = 2000;
        const int blocksHeldElsewhere = 100;
        List<byte[]> heldElsewhere = new();
        int calls = 0;

        RetainedMemoryResult result = RetainedMemoryMeasurer.Measure(() =>
        {
            calls++;
            // Allocated inside the factory for the same reason as above. Every block has its own size, so no two
            // batches see the same amount freed.
            if (calls == 1)
            {
                for (int i = 0; i < blocksHeldElsewhere; i++)
                {
                    heldElsewhere.Add(new byte[20_000 + i * 600]);
                }
            }
            else if (calls % count == count / 2)
            {
                heldElsewhere.RemoveAt(0);
            }
            return new byte[1000];
        }, count);

        result.BytesPerInstance.ShouldBeInRange(1022, 1026, result.ToString());
    }

    [Fact]
    public void Measure_ShouldReadTheInstancesOnly_WhenOtherMemoryIsAllocatedDuringSomeBatches()
    {
        const int count = 2000;
        List<byte[]> heldElsewhere = new();
        int calls = 0;

        RetainedMemoryResult result = RetainedMemoryMeasurer.Measure(() =>
        {
            calls++;
            // Lands in the first three batches, a different amount in each.
            if (calls == count / 2 || calls == count + count / 2 || calls == 2 * count + count / 2)
            {
                heldElsewhere.Add(new byte[20_000 + calls * 5]);
            }
            return new byte[1000];
        }, count);

        result.BytesPerInstance.ShouldBeInRange(1022, 1026, result.ToString());
    }

    [Fact]
    public void Measure_ShouldReadTheWholeBatch_WhenItOutgrowsTheInitialAllocationBudget()
    {
        // About 20 MB, more than twice the initial budget.
        RetainedMemoryResult result = RetainedMemoryMeasurer.Measure(() => new byte[1000], 20_000);

        result.BytesPerInstance.ShouldBeInRange(1022, 1026, result.ToString());
    }

    [Fact]
    public void Measure_ShouldLeaveTheNoGCRegion_WhenTheFactoryThrows()
    {
        int calls = 0;

        Should.Throw<ApplicationException>(() => RetainedMemoryMeasurer.Measure(() =>
        {
            calls++;
            // The first call is the warm-up outside the batch, so this one is inside it.
            if (calls == 5)
            {
                throw new ApplicationException();
            }
            return new byte[1000];
        }, 2000));

        GCSettings.LatencyMode.ShouldNotBe(GCLatencyMode.NoGCRegion);
        RetainedMemoryResult next = RetainedMemoryMeasurer.Measure(() => new byte[1000], 2000);
        next.BytesPerInstance.ShouldBeInRange(1022, 1026, next.ToString());
    }
}
