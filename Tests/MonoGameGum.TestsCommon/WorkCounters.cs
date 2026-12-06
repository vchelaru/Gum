using Gum.Wireframe;
using RenderingLibrary.Graphics;

namespace MonoGameGum.TestsCommon;

/// <summary>
/// A reading of Gum's deterministic work counters. Subtract two readings, or use <see cref="Measure"/>, to get the
/// work an operation did. Unlike timings, these are exact, so tests may assert on them.
/// </summary>
/// <param name="UpdateLayoutCalls">Layouts run, from <see cref="GraphicalUiElement.UpdateLayoutCallCount"/>.</param>
/// <param name="PlaceOnlyVisits">Children placed again instead of laid out, because their earlier layout changed nothing.</param>
/// <param name="RowColumnSiblingScans">Siblings a stack visited to find a row or column's size again.</param>
/// <param name="RatioSiblingVisits">Siblings a Ratio size visited to share out its parent's space.</param>
/// <param name="WrapPasses">Text wraps run.</param>
/// <param name="FontFileProbes">Disk checks made for a font file.</param>
/// <param name="DeferredLayoutsRecorded">Elements recorded as having work deferred by RunWithAllLayoutSuspended.</param>
/// <param name="DeferredLayoutFlushes">Times RunWithAllLayoutSuspended ran the work it deferred.</param>
/// <param name="LayoutResumedRaises">Resumes that reached the point where LayoutResumed is raised.</param>
/// <param name="DrawLineMeasures">Text draws that measured their lines for alignment or inline variables.</param>
/// <param name="SubtreeReuses">Children placed instead of laid out because nothing in them changed since their last layout.</param>
public readonly record struct WorkCounters(
    int UpdateLayoutCalls,
    int PlaceOnlyVisits,
    int RowColumnSiblingScans,
    int RatioSiblingVisits,
    int WrapPasses,
    int FontFileProbes,
    int DeferredLayoutsRecorded,
    int DeferredLayoutFlushes,
    int LayoutResumedRaises,
    int DrawLineMeasures,
    int SubtreeReuses)
{
    /// <summary>The counters' current totals.</summary>
    public static WorkCounters Read() => new(
        GraphicalUiElement.UpdateLayoutCallCount,
        GraphicalUiElement.PlaceOnlyVisitCount,
        GraphicalUiElement.RowColumnSiblingScanCount,
        GraphicalUiElement.RatioSiblingVisitCount,
        Text.UpdateWrappedTextCount,
        CustomSetPropertyOnRenderable.FontFileExistsProbeCount,
        GraphicalUiElement.DeferredLayoutRecordedCount,
        GraphicalUiElement.DeferredLayoutFlushCount,
        GraphicalUiElement.LayoutResumedRaiseCount,
        Text.DrawLineMeasureCount,
        GraphicalUiElement.SubtreeReuseCount);

    /// <summary>The work <paramref name="action"/> did.</summary>
    public static WorkCounters Measure(Action action)
    {
        WorkCounters before = Read();
        action();
        return Read() - before;
    }

    /// <summary>The work done between two readings.</summary>
    public static WorkCounters operator -(WorkCounters after, WorkCounters before) => new(
        after.UpdateLayoutCalls - before.UpdateLayoutCalls,
        after.PlaceOnlyVisits - before.PlaceOnlyVisits,
        after.RowColumnSiblingScans - before.RowColumnSiblingScans,
        after.RatioSiblingVisits - before.RatioSiblingVisits,
        after.WrapPasses - before.WrapPasses,
        after.FontFileProbes - before.FontFileProbes,
        after.DeferredLayoutsRecorded - before.DeferredLayoutsRecorded,
        after.DeferredLayoutFlushes - before.DeferredLayoutFlushes,
        after.LayoutResumedRaises - before.LayoutResumedRaises,
        after.DrawLineMeasures - before.DrawLineMeasures,
        after.SubtreeReuses - before.SubtreeReuses);
}
