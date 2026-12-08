using System.Collections.Generic;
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

        result.BytesPerInstance.ShouldBe(1024, result.ToString());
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
}
