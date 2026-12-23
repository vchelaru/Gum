using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Wireframe;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

// The per-node oracle: long seeded edit sequences, each step compared node by node against a fresh build of the
// same spec and against the engine with repeated child layouts not skipped. Geometry is compared across
// strategies; SizeChanged/PositionChanged order and LayoutResumed counts only between the optimized and the
// unoptimized run of the same strategy, because construction, batching and live edits legitimately raise
// different events.
public partial class LayoutRandomTreeSweepTests
{
    private const int OracleSeedCount = 200;
    private const int OracleMutationsPerSeed = 25;
    private const int OracleBatchSize = 5;
    private const int OracleFirstSeed = 5000;

    private static int s_nextNodeId;
    private static StringBuilder? s_eventLog;

    private enum OracleEdit
    {
        Resize,
        ToggleVisible,
        Spacing,
        AddChild,
        RemoveChild,
        Move,
        Text,
        Rotate,
        FontScaledWidth,
        ToggleSnap,
        GlobalFontScale,
        Canvas,
        ToggleReverses,
        ApplyState
    }

    // The later edits are left out of the default ones so the existing seeds keep their edit streams.
    private static readonly OracleEdit[] OracleEdits =
        ((OracleEdit[])Enum.GetValues(typeof(OracleEdit))).Where(e => e < OracleEdit.ToggleReverses).ToArray();
    private static readonly OracleEdit[] OracleEditsWithReverses = OracleEdits.Append(OracleEdit.ToggleReverses).ToArray();
    // About half apply a state, so the others lay out a tree a state was just applied to. GlobalFontScale is left out:
    // it is not a layout trigger, which is most of what the known divergent seeds below are about.
    private static readonly OracleEdit[] OracleEditsWithStates = OracleEdits.Where(e => e != OracleEdit.GlobalFontScale)
        .SelectMany(e => new[] { e, OracleEdit.ApplyState }).ToArray();

    private sealed record OracleStep(string Label, string All, string Visible, string Events, int LayoutResumed, string? Fresh);

    /// <summary>
    /// Every node's layout output and the inputs it was laid out from, one line per node in depth-first order. With
    /// <paramref name="includeHidden"/>, also each wrapping stack's line sizes, which a fresh build need not reproduce.
    /// Only a wrapping stack reads them, so a stack that does not wrap leaves them out: a climb from one child
    /// rescans only the line up to that child, so they hold history that no layout reads.
    /// </summary>
    private static string NodeSnapshot(Node root, bool includeHidden)
    {
        StringBuilder builder = new();
        void WalkNode(Node node, string path, bool visibleSoFar)
        {
            bool visible = visibleSoFar && node.Visible;
            if (visible || includeHidden)
            {
                GraphicalUiElement r = node.Runtime;
                builder.Append(path).Append(" #").Append(node.Id)
                    .Append(r.Visible ? " v " : " h ")
                    .Append(Format(r.X)).Append(',').Append(Format(r.Y)).Append(' ')
                    .Append(Format(r.Width)).Append('x').Append(Format(r.Height)).Append(" abs ")
                    .Append(Format(r.AbsoluteLeft)).Append(',').Append(Format(r.AbsoluteTop)).Append(' ')
                    .Append(Format(r.AbsoluteWidth)).Append('x').Append(Format(r.AbsoluteHeight))
                    .Append(" row ").Append(r.StackedRowOrColumnIndex.ToString(CultureInfo.InvariantCulture));
                if (includeHidden && r.WrapsChildren && r.StackedRowOrColumnDimensions != null)
                {
                    builder.Append(" lines");
                    foreach (float dimension in r.StackedRowOrColumnDimensions)
                    {
                        builder.Append(' ').Append(Format(dimension));
                    }
                }
                builder.AppendLine();
            }
            for (int i = 0; i < node.Children.Count; i++)
            {
                WalkNode(node.Children[i], path + "." + i, visible);
            }
        }
        WalkNode(root, "r", true);
        return builder.ToString();
    }

    /// <summary>Applies one seeded oracle edit to the spec and its live runtime. Global edits relayout the root explicitly.</summary>
    private static string ApplyOracleEdit(Node root, Rng rng, OracleEdit edit)
    {
        List<Node> all = Walk(root).ToList();
        List<Node> nonRoot = all.Skip(1).ToList();
        switch (edit)
        {
            case OracleEdit.Resize:
                return ApplyEdit(root, rng, Edit.Resize);
            case OracleEdit.ToggleVisible:
                return ApplyEdit(root, rng, Edit.ToggleVisible);
            case OracleEdit.Spacing:
                return ApplyEdit(root, rng, Edit.Spacing);
            case OracleEdit.AddChild:
                return ApplyEdit(root, rng, Edit.AddChild);
            case OracleEdit.RemoveChild:
                return ApplyEdit(root, rng, Edit.RemoveChild);
            case OracleEdit.Move when nonRoot.Count > 0:
            {
                Node target = nonRoot[rng.Int(0, nonRoot.Count)];
                target.X = rng.Int(-20, 40);
                target.Y = rng.Int(-20, 40);
                target.Runtime.X = target.X;
                target.Runtime.Y = target.Y;
                return $"move #{target.Id}";
            }
            case OracleEdit.Text:
            {
                List<Node> texts = all.Where(n => n.IsText).ToList();
                if (texts.Count == 0)
                {
                    return "none";
                }
                Node target = texts[rng.Int(0, texts.Count)];
                target.Text = rng.Pick("A", "Val 1000", "Val 1011", "Two\nlines", "", "A longer label that may wrap");
                ((TextRuntime)target.Runtime).Text = target.Text;
                return $"text #{target.Id}";
            }
            case OracleEdit.Rotate when nonRoot.Count > 0:
            {
                Node target = nonRoot[rng.Int(0, nonRoot.Count)];
                target.Rotation = rng.Pick(0f, 90f, 30f);
                target.Runtime.Rotation = target.Rotation;
                return $"rotate #{target.Id} to {target.Rotation}";
            }
            case OracleEdit.FontScaledWidth when nonRoot.Count > 0:
            {
                Node target = nonRoot[rng.Int(0, nonRoot.Count)];
                target.WidthUnits = DimensionUnitType.AbsoluteMultipliedByFontScale;
                target.Width = rng.Int(5, 40);
                target.Runtime.WidthUnits = target.WidthUnits;
                target.Runtime.Width = target.Width;
                return $"font-scaled width #{target.Id}";
            }
            case OracleEdit.ToggleSnap:
            {
                List<Node> containers = all.Where(n => !n.IsText).ToList();
                Node target = containers[rng.Int(0, containers.Count)];
                target.SnapsToWholePixels = !target.SnapsToWholePixels;
                target.Runtime.SnapLayoutToWholePixels = target.SnapsToWholePixels ? true : null;
                return $"toggle snap #{target.Id}";
            }
            case OracleEdit.GlobalFontScale:
            {
                GraphicalUiElement.GlobalFontScale = rng.Pick(1f, 1.25f, 0.75f);
                root.Runtime.UpdateLayout();
                return "global font scale";
            }
            case OracleEdit.Canvas:
            {
                GraphicalUiElement.CanvasWidth = rng.Pick(800f, 640f, 1024f);
                GraphicalUiElement.CanvasHeight = rng.Pick(600f, 480f, 720f);
                root.Runtime.UpdateLayout();
                return "canvas";
            }
            case OracleEdit.ToggleReverses:
            {
                List<Node> arranged = all.Where(n => !n.IsText && n.Layout != ChildrenLayout.Regular).ToList();
                if (arranged.Count == 0)
                {
                    return "none";
                }
                Node target = arranged[rng.Int(0, arranged.Count)];
                target.Reverses = !target.Reverses;
                target.Runtime.ReversesChildren = target.Reverses;
                return $"toggle reverses #{target.Id}";
            }
            case OracleEdit.ApplyState:
                return ApplyRandomState(all, rng);
            default:
                return "none";
        }
    }

    // Applies a state to an element, setting one to three variables on it or on elements under it. Some set the
    // value already there or only a color, which leaves every layout as it is.
    private static string ApplyRandomState(List<Node> all, Rng rng)
    {
        Node owner = all[rng.Int(0, all.Count)];
        List<Node> targets = Walk(owner).ToList();
        StateSave state = new();
        List<string> labels = new();
        int count = rng.Int(1, 4);
        for (int i = 0; i < count; i++)
        {
            Node target = targets[rng.Int(0, targets.Count)];
            target.Runtime.Name = "Node" + target.Id.ToString(CultureInfo.InvariantCulture);
            (string variable, object value) = PickStateVariable(target, rng);
            string prefix = target == owner ? "" : target.Runtime.Name + ".";
            state.Variables.RemoveAll(v => v.Name == prefix + variable);
            state.Variables.Add(new VariableSave { Name = prefix + variable, Value = value, SetsValue = true });
            labels.Add($"#{target.Id}.{variable}={value}");
        }
        owner.Runtime.ApplyState(state);
        return $"state on #{owner.Id} ({string.Join(" ", labels)})";
    }

    private static (string Variable, object Value) PickStateVariable(Node target, Rng rng)
    {
        switch (rng.Int(0, 9))
        {
            case 0:
                target.Width = rng.Int(1, 70);
                return ("Width", target.Width);
            case 1:
                target.Height = rng.Int(1, 70);
                return ("Height", target.Height);
            case 2:
                target.X = rng.Int(-20, 40);
                return ("X", target.X);
            case 3:
                target.Y = rng.Int(-20, 40);
                return ("Y", target.Y);
            case 4:
                target.Visible = !target.Visible;
                return ("Visible", target.Visible);
            case 5:
                target.Rotation = rng.Pick(0f, 90f, 30f);
                return ("Rotation", target.Rotation);
            case 6 when target.IsText:
                target.Text = rng.Pick("A", "Val 1000", "Two\nlines", "", "A longer label that may wrap");
                return ("Text", target.Text);
            case 6:
                target.Spacing = rng.Int(0, 12);
                return ("StackSpacing", target.Spacing);
            case 7 when target.IsText:
                return ("Red", rng.Int(0, 256));
            default:
                return ("Width", target.Width);
        }
    }

    private static string FreshSnapshot(Node root)
    {
        StringBuilder? log = s_eventLog;
        s_eventLog = null;
        try
        {
            Node fresh = CloneSpec(root);
            BuildSuspended(fresh);
            return NodeSnapshot(fresh, includeHidden: false);
        }
        finally
        {
            s_eventLog = log;
        }
    }

    /// <summary>
    /// Runs one seed's edits, one at a time (<paramref name="batched"/> false) or in suspended batches alternating
    /// between <see cref="GraphicalUiElement.SuspendLayout"/> and the deferred-layout scope, and records every step.
    /// With <paramref name="reverses"/>, about half the stacks and grids start reversed and edits can toggle that.
    /// With <paramref name="states"/>, about half the edits apply a state.
    /// </summary>
    private static List<OracleStep> RunOracle(int seed, bool wellFormed, bool batched, bool skipRepeated, bool withFresh,
        bool reverses = false, bool states = false)
    {
        float fontScale = GraphicalUiElement.GlobalFontScale;
        float canvasWidth = GraphicalUiElement.CanvasWidth;
        float canvasHeight = GraphicalUiElement.CanvasHeight;
        bool skip = GraphicalUiElement.SkipRepeatedChildLayouts;
        bool usePrefixPass = GraphicalUiElement.UseRowColumnPrefixPass;
        bool cacheRatioTotals = GraphicalUiElement.CacheRatioSiblingTotals;
        GraphicalUiElement.SkipRepeatedChildLayouts = skipRepeated;
        GraphicalUiElement.UseRowColumnPrefixPass = skipRepeated;
        GraphicalUiElement.CacheRatioSiblingTotals = skipRepeated;
        s_nextNodeId = 0;
        StringBuilder log = new();
        List<OracleStep> steps = new();
        try
        {
            Node root = GenerateTree(seed, wellFormed);
            if (reverses)
            {
                Rng reverseRng = new Rng(seed + 300000);
                foreach (Node node in Walk(root).Where(n => !n.IsText && n.Layout != ChildrenLayout.Regular))
                {
                    node.Reverses = reverseRng.Chance(50);
                }
            }
            OracleEdit[] edits = states ? OracleEditsWithStates : reverses ? OracleEditsWithReverses : OracleEdits;
            BuildSuspended(root);
            s_eventLog = log;
            Rng rng = new Rng(seed + 200000);
            int stepSize = batched ? OracleBatchSize : 1;
            for (int start = 0; start < OracleMutationsPerSeed; start += stepSize)
            {
                List<string> labels = new();
                int resumedBefore = GraphicalUiElement.LayoutResumedRaiseCount;
                void ApplyStep()
                {
                    for (int i = start; i < System.Math.Min(start + stepSize, OracleMutationsPerSeed); i++)
                    {
                        labels.Add(ApplyOracleEdit(root, rng, edits[rng.Int(0, edits.Length)]));
                    }
                }

                try
                {
                    if (!batched)
                    {
                        ApplyStep();
                    }
                    else if ((start / stepSize) % 2 == 0)
                    {
                        root.Runtime.SuspendLayout(recursive: true);
                        ApplyStep();
                        root.Runtime.ResumeLayout(recursive: true);
                    }
                    else
                    {
                        GraphicalUiElement.RunWithAllLayoutSuspended(ApplyStep, flushRoot: root.Runtime);
                    }
                }
                catch (Exception exception)
                {
                    GraphicalUiElement.IsAllLayoutSuspended = false;
                    labels.Add($"EXCEPTION {exception.GetType().Name}");
                    steps.Add(new OracleStep(string.Join(",", labels), "", "", log.ToString(), 0, null));
                    break;
                }

                string events = log.ToString();
                log.Clear();
                steps.Add(new OracleStep(
                    string.Join(",", labels),
                    NodeSnapshot(root, includeHidden: true),
                    NodeSnapshot(root, includeHidden: false),
                    events,
                    GraphicalUiElement.LayoutResumedRaiseCount - resumedBefore,
                    withFresh ? FreshSnapshot(root) : null));
            }
        }
        finally
        {
            s_eventLog = null;
            GraphicalUiElement.IsAllLayoutSuspended = false;
            GraphicalUiElement.SkipRepeatedChildLayouts = skip;
            GraphicalUiElement.UseRowColumnPrefixPass = usePrefixPass;
            GraphicalUiElement.CacheRatioSiblingTotals = cacheRatioTotals;
            GraphicalUiElement.GlobalFontScale = fontScale;
            GraphicalUiElement.CanvasWidth = canvasWidth;
            GraphicalUiElement.CanvasHeight = canvasHeight;
        }
        return steps;
    }

    private List<string> CompareOracleRuns(bool wellFormed, bool batched, IReadOnlyCollection<int> knownFreshDivergentSeeds,
        bool reverses = false, bool states = false)
    {
        List<string> failures = new();
        List<string> divergences = new();
        int seeds = SweepScale.Cases(OracleSeedCount);
        int mutations = 0;
        for (int seed = OracleFirstSeed; seed < OracleFirstSeed + seeds; seed++)
        {
            List<OracleStep> optimized = RunOracle(seed, wellFormed, batched, skipRepeated: true, withFresh: wellFormed, reverses, states);
            List<OracleStep> unoptimized = RunOracle(seed, wellFormed, batched, skipRepeated: false, withFresh: wellFormed, reverses, states);
            mutations += OracleMutationsPerSeed;

            if (optimized.Count != unoptimized.Count)
            {
                failures.Add($"seed {seed}: {optimized.Count} steps vs {unoptimized.Count}");
                continue;
            }
            bool divergedFromFresh = false;
            for (int i = 0; i < optimized.Count; i++)
            {
                OracleStep a = optimized[i];
                OracleStep b = unoptimized[i];
                string where = $"seed {seed} step {i} ({a.Label})";
                if (wellFormed && a.Label.Contains("EXCEPTION"))
                {
                    failures.Add($"{where} threw");
                    break;
                }
                if (a.All != b.All)
                {
                    failures.Add($"{where} optimized vs unoptimized geometry: {FirstDifference(b.All, a.All)}");
                    break;
                }
                if (a.Fresh != b.Fresh)
                {
                    failures.Add($"{where} fresh build optimized vs unoptimized: {FirstDifference(b.Fresh ?? "", a.Fresh ?? "")}");
                    break;
                }
                if (a.Events != b.Events)
                {
                    failures.Add($"{where} optimized vs unoptimized events: '{b.Events}' -> '{a.Events}'");
                    break;
                }
                if (a.LayoutResumed != b.LayoutResumed)
                {
                    failures.Add($"{where} optimized vs unoptimized LayoutResumed: {b.LayoutResumed} -> {a.LayoutResumed}");
                    break;
                }
                // Both engines agree from here, so a difference from the fresh build is the engine's, not the
                // shortcut's. Once a seed diverges, later steps build on the divergence; only the engines are compared.
                if (!divergedFromFresh && a.Fresh != null && a.Visible != a.Fresh)
                {
                    divergedFromFresh = true;
                    divergences.Add($"{where}: {FirstDifference(a.Fresh, a.Visible).Split('\n')[0]}");
                    if (!knownFreshDivergentSeeds.Contains(seed))
                    {
                        failures.Add($"{where} incremental vs fresh, in both engines: {FirstDifference(a.Fresh, a.Visible)}");
                    }
                }
            }
        }

        _output.WriteLine($"{mutations} seeded mutations over {seeds} seeds ({(batched ? "batched" : "one at a time")}, " +
            $"wellFormed={wellFormed}); per node: X, Y, Width, Height, AbsoluteLeft, AbsoluteTop, AbsoluteWidth, " +
            "AbsoluteHeight, Visible, StackedRowOrColumnIndex, and each stack's line sizes against the unoptimized " +
            "engine; events: SizeChanged/PositionChanged order, LayoutResumed count.");
        _output.WriteLine($"{divergences.Count} seeds where the engine diverges from a fresh build:");
        foreach (string divergence in divergences)
        {
            _output.WriteLine("  " + divergence);
        }
        return failures;
    }

    // Seeds where both engines, live, end up somewhere a fresh build of the same spec does not (full 200-seed run).
    // These are pre-existing engine gaps, not the repeated-visit shortcut: GlobalFontScale is not a layout trigger,
    // so text keeps its old line breaks, and a few live edits leave a node placed differently from a fresh build.
    // A seed missing from here fails the oracle; fixing one only shrinks the list.
    private static readonly HashSet<int> KnownFreshDivergentSeedsOneAtATime =
        new() { 5025, 5031, 5033, 5069, 5070, 5071, 5073, 5075, 5081, 5109, 5141, 5160, 5171, 5172, 5181, 5189 };
    private static readonly HashSet<int> KnownFreshDivergentSeedsBatched =
        new() { 5033, 5069, 5071, 5075, 5081, 5109, 5160, 5172, 5181 };

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PerNodeOracle_EditsOneAtATime_ShouldMatchAFreshBuildAndTheUnoptimizedEngine(bool wellFormed)
    {
        List<string> failures = CompareOracleRuns(wellFormed, batched: false, KnownFreshDivergentSeedsOneAtATime);

        failures.Count.ShouldBe(0, string.Join("\n", failures.Take(5)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PerNodeOracle_EditsInSuspendedBatches_ShouldMatchAFreshBuildAndTheUnoptimizedEngine(bool wellFormed)
    {
        List<string> failures = CompareOracleRuns(wellFormed, batched: true, KnownFreshDivergentSeedsBatched);

        failures.Count.ShouldBe(0, string.Join("\n", failures.Take(5)));
    }

    // Seeds where both engines diverge from a fresh build with reversed stacks and grids (full 200-seed run). The
    // same pre-existing gaps as above: mostly GlobalFontScale, plus a few live moves and resizes.
    private static readonly HashSet<int> KnownFreshDivergentSeedsReversedOneAtATime =
        new() { 5009, 5010, 5032, 5070, 5075, 5081, 5088, 5109, 5140, 5147, 5152, 5172, 5178, 5181 };
    private static readonly HashSet<int> KnownFreshDivergentSeedsReversedBatched =
        new() { 5070, 5075, 5109, 5140, 5152, 5172, 5181 };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PerNodeOracle_WithReversedStacksAndGrids_ShouldMatchAFreshBuildAndTheUnoptimizedEngine(bool batched)
    {
        List<string> failures = CompareOracleRuns(wellFormed: true, batched,
            batched ? KnownFreshDivergentSeedsReversedBatched : KnownFreshDivergentSeedsReversedOneAtATime, reverses: true);

        failures.Count.ShouldBe(0, string.Join("\n", failures.Take(5)));
    }

    // Seeds where both engines diverge from a fresh build with states among the edits (full 200-seed run), each on a
    // live move. None do in batches.
    private static readonly HashSet<int> KnownFreshDivergentSeedsStatesOneAtATime = new() { 5124, 5150 };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PerNodeOracle_WithStates_ShouldMatchAFreshBuildAndTheUnoptimizedEngine(bool batched)
    {
        List<string> failures = CompareOracleRuns(wellFormed: true, batched,
            batched ? Array.Empty<int>() : KnownFreshDivergentSeedsStatesOneAtATime, states: true);

        failures.Count.ShouldBe(0, string.Join("\n", failures.Take(5)));
    }
}
