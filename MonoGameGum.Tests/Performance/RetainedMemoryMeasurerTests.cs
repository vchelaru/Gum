using MonoGameGum.TestsCommon;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Performance;

public class RetainedMemoryMeasurerTests
{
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
