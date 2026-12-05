using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;

namespace MonoGameGum.TestsCommon;

/// <summary>
/// Estimates the heap bytes one instance keeps alive, by building a rooted batch of instances and reading the heap
/// before and after. The array that roots the batch is allocated before the first reading, so its own size is not
/// charged to the instances. The figure is an approximate rooted-batch estimate (it includes whatever the instances
/// share or cache lazily on first use, spread across the batch), not an exact object graph.
/// </summary>
/// <remarks>
/// The heap reading covers the whole process, so this relies on the test assembly running its tests one at a time.
/// Run it with more than one count: the per-instance figures agree when nothing is shared, and drift with the count
/// when the instances share something allocated once.
/// </remarks>
public static class RetainedMemoryMeasurer
{
    /// <summary>
    /// Builds <paramref name="create"/>'s instances once per count in <paramref name="counts"/>, each batch rooted
    /// together, and returns the estimated bytes per instance for each count.
    /// </summary>
    public static RetainedMemoryResult Measure(Func<object> create, params int[] counts)
    {
        if (create == null)
        {
            throw new ArgumentNullException(nameof(create));
        }
        if (counts == null || counts.Length == 0 || counts.Any(count => count < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(counts), "Give at least one count, each at least 1.");
        }

        // One instance first, so type loading, statics and first-use caches are not charged to the batch.
        GC.KeepAlive(create());

        List<RetainedMemorySample> samples = new();
        foreach (int count in counts)
        {
            samples.Add(MeasureBatch(create, count));
        }

        return new RetainedMemoryResult(samples);
    }

    // Its own frame, so a Debug build's extended local lifetimes cannot keep the previous batch alive into the next
    // batch's first reading.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static RetainedMemorySample MeasureBatch(Func<object> create, int count)
    {
        object[] holder = new object[count];
        long before = ReadLiveHeapBytes();
        for (int i = 0; i < count; i++)
        {
            holder[i] = create();
        }
        long after = ReadLiveHeapBytes();
        GC.KeepAlive(holder);
        return new RetainedMemorySample(count, (double)(after - before) / count);
    }

    // GC.GetTotalMemory drifts by hundreds of bytes per instance once the heap spans several regions; the heap
    // size minus its free space right after a compacting full collection does not.
    private static long ReadLiveHeapBytes()
    {
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GCMemoryInfo info = GC.GetGCMemoryInfo(GCKind.FullBlocking);
        return info.HeapSizeBytes - info.FragmentedBytes;
    }
}

/// <summary>The estimated bytes per instance for one batch size.</summary>
/// <param name="Count">Instances in the batch.</param>
/// <param name="BytesPerInstance">Heap growth across the batch, divided by <paramref name="Count"/>.</param>
public readonly record struct RetainedMemorySample(int Count, double BytesPerInstance);

/// <summary>The outcome of a <see cref="RetainedMemoryMeasurer.Measure"/> call, one sample per batch size.</summary>
public sealed class RetainedMemoryResult
{
    /// <summary>Initializes a new <see cref="RetainedMemoryResult"/>.</summary>
    public RetainedMemoryResult(IReadOnlyList<RetainedMemorySample> samples)
    {
        Samples = samples;
    }

    /// <summary>One sample per batch size, in the order measured.</summary>
    public IReadOnlyList<RetainedMemorySample> Samples { get; }

    /// <summary>The largest batch's figure, which spreads anything shared most thinly.</summary>
    public double BytesPerInstance => Samples.OrderBy(sample => sample.Count).Last().BytesPerInstance;

    /// <summary>The largest per-instance figure minus the smallest, across the batch sizes.</summary>
    public double Spread => Samples.Max(sample => sample.BytesPerInstance) - Samples.Min(sample => sample.BytesPerInstance);

    /// <inheritdoc/>
    public override string ToString() =>
        "approx. rooted-batch bytes/instance: " +
        string.Join(", ", Samples.Select(sample => $"N={sample.Count}: {sample.BytesPerInstance:0.0} B"));
}
