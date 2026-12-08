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
/// The heap reading covers the whole process, so this relies on the test assembly running its tests one at a time;
/// background threads are tolerated by repeating each batch until two readings agree.
/// Run it with more than one count: the per-instance figures agree when nothing is shared, and drift with the count
/// when the instances share something allocated once.
/// </remarks>
public static class RetainedMemoryMeasurer
{
    /// <summary>
    /// Builds batches of <paramref name="create"/>'s instances for each count in <paramref name="counts"/>, each batch
    /// rooted together, until two batches of that count grow the heap by the same bytes, and returns that growth per
    /// instance for each count (the median batch if no two agree).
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
        List<RetainedMemoryRun> runs = new();
        foreach (int count in counts)
        {
            List<RetainedMemoryRun> batchRuns = MeasureUntilTwoBatchesAgree(create, count);
            runs.AddRange(batchRuns);
            samples.Add(new RetainedMemorySample(count, PickBatch(batchRuns).BytesPerInstance));
        }

        return new RetainedMemoryResult(samples, runs);
    }

    private const int MaxBatchesPerCount = 9;

    // The heap reading is process-wide, so a background thread that allocates or frees while a batch is built
    // skews that batch by an arbitrary amount in either direction. Building the same batch is deterministic, so two
    // batches that grow the heap by exactly the same bytes are undisturbed, while disturbed batches almost never
    // match each other. Batches are built until two agree.
    private static List<RetainedMemoryRun> MeasureUntilTwoBatchesAgree(Func<object> create, int count)
    {
        List<RetainedMemoryRun> batchRuns = new();
        for (int attempt = 0; attempt < MaxBatchesPerCount; attempt++)
        {
            RetainedMemoryRun run = MeasureBatch(create, count);
            batchRuns.Add(run);
            if (batchRuns.Count(other => other.GrowthBytes == run.GrowthBytes) >= 2)
            {
                break;
            }
        }
        return batchRuns;
    }

    // The agreed batch when two agree; otherwise (noise in every batch, or a create that is not deterministic)
    // the median batch.
    private static RetainedMemoryRun PickBatch(List<RetainedMemoryRun> batchRuns)
    {
        RetainedMemoryRun last = batchRuns[batchRuns.Count - 1];
        if (batchRuns.Count(run => run.GrowthBytes == last.GrowthBytes) >= 2)
        {
            return last;
        }
        return batchRuns.OrderBy(run => run.GrowthBytes).ElementAt(batchRuns.Count / 2);
    }
    private const int MaxBaselineReadings = 10;

    // Its own frame, so a Debug build's extended local lifetimes cannot keep the previous batch alive into the next
    // batch's first reading.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static RetainedMemoryRun MeasureBatch(Func<object> create, int count)
    {
        object[] holder = new object[count];
        long before = ReadStableLiveHeapBytes();
        for (int i = 0; i < count; i++)
        {
            holder[i] = create();
        }
        long after = ReadLiveHeapBytes();
        GC.KeepAlive(holder);
        return new RetainedMemoryRun(count, before, after);
    }

    // Memory left by earlier work (finalizer chains, other threads) can still be released after one full
    // collection, so the baseline is read until two readings agree.
    private static long ReadStableLiveHeapBytes()
    {
        long previous = ReadLiveHeapBytes();
        for (int i = 1; i < MaxBaselineReadings; i++)
        {
            long current = ReadLiveHeapBytes();
            if (current == previous)
            {
                break;
            }
            previous = current;
        }
        return previous;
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

/// <summary>The raw heap readings of one measured batch.</summary>
/// <param name="Count">Instances in the batch.</param>
/// <param name="BaselineBytes">Live heap bytes before the batch was built.</param>
/// <param name="AfterBytes">Live heap bytes with the batch rooted.</param>
public readonly record struct RetainedMemoryRun(int Count, long BaselineBytes, long AfterBytes)
{
    /// <summary>Heap growth across the batch.</summary>
    public long GrowthBytes => AfterBytes - BaselineBytes;

    /// <summary>Heap growth across the batch, divided by <see cref="Count"/>.</summary>
    public double BytesPerInstance => (double)GrowthBytes / Count;
}

/// <summary>The outcome of a <see cref="RetainedMemoryMeasurer.Measure"/> call, one sample per batch size.</summary>
public sealed class RetainedMemoryResult
{
    /// <summary>Initializes a new <see cref="RetainedMemoryResult"/>.</summary>
    public RetainedMemoryResult(IReadOnlyList<RetainedMemorySample> samples, IReadOnlyList<RetainedMemoryRun> runs)
    {
        Samples = samples;
        Runs = runs;
    }

    /// <summary>One sample per batch size (the growth two of its batches agreed on), in the order measured.</summary>
    public IReadOnlyList<RetainedMemorySample> Samples { get; }

    /// <summary>Every measured batch with its raw heap readings, in the order measured.</summary>
    public IReadOnlyList<RetainedMemoryRun> Runs { get; }

    /// <summary>The largest batch's figure, which spreads anything shared most thinly.</summary>
    public double BytesPerInstance => Samples.OrderBy(sample => sample.Count).Last().BytesPerInstance;

    /// <summary>The largest per-instance figure minus the smallest, across the batch sizes.</summary>
    public double Spread => Samples.Max(sample => sample.BytesPerInstance) - Samples.Min(sample => sample.BytesPerInstance);

    /// <inheritdoc/>
    public override string ToString() =>
        "approx. rooted-batch bytes/instance: " +
        string.Join(", ", Samples.Select(sample => $"N={sample.Count}: {sample.BytesPerInstance:0.0} B")) +
        "; runs (N: baseline -> after = per instance): " +
        string.Join(", ", Runs.Select(run =>
            $"{run.Count}: {run.BaselineBytes} -> {run.AfterBytes} = {run.BytesPerInstance:0.0} B"));
}
