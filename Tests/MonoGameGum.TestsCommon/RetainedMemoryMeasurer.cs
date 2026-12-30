using System.Collections.Generic;
using System.Linq;
using System.Runtime;
using System.Runtime.CompilerServices;

namespace MonoGameGum.TestsCommon;

/// <summary>
/// Estimates the heap bytes one instance keeps alive, by building a rooted batch of instances and reading how many of
/// the bytes allocated meanwhile are still alive. The array that roots the batch is allocated before that, so its own
/// size is not charged to the instances. The figure is an approximate rooted-batch estimate (it includes whatever the
/// instances share or cache lazily on first use, spread across the batch), not an exact object graph.
/// </summary>
/// <remarks>
/// <para>
/// Only memory allocated while the batch is built is counted, so whatever the rest of the process releases does not
/// matter. Another thread's allocations in that window can only add to a reading, so each batch is repeated and the
/// lowest reading is used.
/// </para>
/// <para>
/// Not counted: objects of 85,000 bytes or more, which are allocated on the large object heap. Counted although
/// temporary: objects with a finalizer that the factory creates and drops.
/// </para>
/// <para>
/// Run it with more than one count: the per-instance figures agree when nothing is shared, and drift with the count
/// when the instances share something allocated once.
/// </para>
/// </remarks>
public static class RetainedMemoryMeasurer
{
    /// <summary>
    /// Builds batches of <paramref name="create"/>'s instances for each count in <paramref name="counts"/>, each batch
    /// rooted together, until the lowest reading of that count comes up twice, and returns that reading per instance
    /// for each count (the lowest of all batches if it never repeats).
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
        long allocationBudget = InitialAllocationBudgetBytes;
        foreach (int count in counts)
        {
            List<RetainedMemoryRun> batchRuns = MeasureUntilLowestRepeats(create, count, ref allocationBudget);
            runs.AddRange(batchRuns);
            samples.Add(new RetainedMemorySample(count, batchRuns.Min(run => run.BytesPerInstance)));
        }

        return new RetainedMemoryResult(samples, runs);
    }

    private const int MaxBatchesPerCount = 9;
    private const long InitialAllocationBudgetBytes = 8 * 1024 * 1024;

    private static List<RetainedMemoryRun> MeasureUntilLowestRepeats(
        Func<object> create, int count, ref long allocationBudget)
    {
        List<RetainedMemoryRun> batchRuns = new();
        while (batchRuns.Count < MaxBatchesPerCount)
        {
            RetainedMemoryRun? run = TryMeasureBatch(create, count, allocationBudget);
            if (run == null)
            {
                allocationBudget *= 2;
                continue;
            }

            batchRuns.Add(run.Value);
            long lowest = batchRuns.Min(other => other.RetainedBytes);
            if (batchRuns.Count(other => other.RetainedBytes == lowest) >= 2)
            {
                break;
            }
        }
        return batchRuns;
    }

    // Null when the batch allocated more than the budget, so a collection ran while it was built and moved part of it
    // out of generation 0.
    // Its own frame, so a Debug build's extended local lifetimes cannot keep the previous batch alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static RetainedMemoryRun? TryMeasureBatch(Func<object> create, int count, long allocationBudget)
    {
        object[] holder = new object[count];

        // Moves everything allocated so far, the holder included, out of generation 0.
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);

        if (!GC.TryStartNoGCRegion(allocationBudget))
        {
            throw new InvalidOperationException($"The runtime could not set aside {allocationBudget} bytes.");
        }

        bool isBuilt = false;
        try
        {
            for (int i = 0; i < count; i++)
            {
                holder[i] = create();
            }
            isBuilt = true;
        }
        finally
        {
            if (!isBuilt && IsInNoGCRegion())
            {
                GC.EndNoGCRegion();
            }
        }
        // The runtime leaves the region by itself when the budget is exceeded.
        if (!IsInNoGCRegion())
        {
            return null;
        }

        // Generation 0 holds only what was allocated since the region started, so the bytes that survive its
        // collection are the batch. Collecting also ends the region; ending it first would let another thread's
        // allocation collect generation 0 before this does, and the reading would miss the batch.
        GC.Collect(0, GCCollectionMode.Forced, blocking: true, compacting: true);
        long retainedBytes = GC.GetGCMemoryInfo(GCKind.Any).PromotedBytes;
        GC.KeepAlive(holder);
        return new RetainedMemoryRun(count, retainedBytes);
    }

    private static bool IsInNoGCRegion() => GCSettings.LatencyMode == GCLatencyMode.NoGCRegion;
}

/// <summary>The estimated bytes per instance for one batch size.</summary>
/// <param name="Count">Instances in the batch.</param>
/// <param name="BytesPerInstance">Bytes the batch keeps alive, divided by <paramref name="Count"/>.</param>
public readonly record struct RetainedMemorySample(int Count, double BytesPerInstance);

/// <summary>The raw reading of one measured batch.</summary>
/// <param name="Count">Instances in the batch.</param>
/// <param name="RetainedBytes">Bytes allocated while the batch was built that were still alive afterwards.</param>
public readonly record struct RetainedMemoryRun(int Count, long RetainedBytes)
{
    /// <summary><see cref="RetainedBytes"/> divided by <see cref="Count"/>.</summary>
    public double BytesPerInstance => (double)RetainedBytes / Count;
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

    /// <summary>One sample per batch size (the lowest reading of its batches), in the order measured.</summary>
    public IReadOnlyList<RetainedMemorySample> Samples { get; }

    /// <summary>Every measured batch with its raw reading, in the order measured.</summary>
    public IReadOnlyList<RetainedMemoryRun> Runs { get; }

    /// <summary>The largest batch's figure, which spreads anything shared most thinly.</summary>
    public double BytesPerInstance => Samples.OrderBy(sample => sample.Count).Last().BytesPerInstance;

    /// <summary>The largest per-instance figure minus the smallest, across the batch sizes.</summary>
    public double Spread => Samples.Max(sample => sample.BytesPerInstance) - Samples.Min(sample => sample.BytesPerInstance);

    /// <inheritdoc/>
    public override string ToString() =>
        "approx. rooted-batch bytes/instance: " +
        string.Join(", ", Samples.Select(sample => $"N={sample.Count}: {sample.BytesPerInstance:0.0} B")) +
        "; runs (N: retained bytes = per instance): " +
        string.Join(", ", Runs.Select(run =>
            $"{run.Count}: {run.RetainedBytes} = {run.BytesPerInstance:0.0} B"));
}
