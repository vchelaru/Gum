using Gum.GueDeriving;
using Shouldly;
using Xunit.Abstractions;

namespace Gum.Layout.Benchmarks;

/// <summary>
/// Per-frame costs of the work a game's debug UI does: values changing every frame, the cursor hovering controls,
/// rows attached and removed, and the panel built whole. Each test prints a table with the work counters per run
/// (and writes it next to the test binary as <c>layout-benchmark-*.txt</c>). The headless font is synthetic, so
/// glyph widths here are not a real font's (a width-changing value changes its length, not its glyphs); only the
/// assertions about what a scenario did are checked.
/// </summary>
public class DebugUiBenchmarks : LayoutBenchmarkTestBase
{
    private static readonly int[] StackSizes = { 100, 200, 400, 800, 1600 };
    private static readonly int[] PanelRows = { 25, 50, 100, 200 };

    private readonly LayoutBenchmarkRunner _runner;

    public DebugUiBenchmarks(ITestOutputHelper output)
    {
        _runner = new LayoutBenchmarkRunner(output);
    }

    [Theory]
    [InlineData(CrossAxisDistribution.Equal)]
    [InlineData(CrossAxisDistribution.Ascending)]
    [InlineData(CrossAxisDistribution.Descending)]
    [InlineData(CrossAxisDistribution.Random)]
    public void VaryingWidthStack_LeafHeightEdit(CrossAxisDistribution distribution)
    {
        List<BenchmarkSample> samples = _runner.RunSeries($"VaryingWidthStack-{distribution}", StackSizes,
            size => LayoutTreeShapes.VaryingWidthStack(distribution, size),
            "LeafHeightEdit",
            (tree, run) => tree.Leaf.Height = run % 2 == 0 ? 21 : 20,
            LayoutTreeShapes.DescribeChildWidths);

        AssertLaidOut(samples);
        samples.Where(s => s.StateBefore != null).ShouldAllBe(s => s.StateBefore == s.StateAfter);
    }

    [Fact]
    public void Stack_SuspendedWidthAssignments()
    {
        const string mutation = "50 suspended width sets";
        List<BenchmarkSample> samples = _runner.RunSeries("Stack-SuspendedWidthSets", new[] { 1, 100, 1000 },
            size => LayoutTreeShapes.VaryingWidthStack(CrossAxisDistribution.Equal, size), mutation,
            (tree, _) =>
            {
                tree.Root.SuspendLayout();
                for (int i = 0; i < 50; i++)
                {
                    tree.Root.Width = 400 + i % 2;
                }
            });
        samples.Where(sample => sample.Scenario == mutation)
            .ShouldAllBe(sample => !sample.Abandoned && sample.CallsPerRun == 0);
    }

    [Fact]
    public void MixedDebugPanel_SameSizeValues()
    {
        AssertWrapsText(_runner.RunSeries("MixedDebugPanel-SameSizeValues", PanelRows, LayoutTreeShapes.MixedDebugPanel,
            "SameSizeValues", SetEveryValue("Val 1000", "Val 0100"), DescribeSize));
    }

    [Fact]
    public void MixedDebugPanel_WidthChangingValues()
    {
        AssertLaidOut(_runner.RunSeries("MixedDebugPanel-WidthChangingValues", PanelRows, LayoutTreeShapes.MixedDebugPanel,
            "WidthChanging", SetEveryValue("Val 1000", "Val 10000"), DescribeSize));
    }

    [Fact]
    public void MixedDebugPanel_MultilineValues()
    {
        AssertWrapsText(_runner.RunSeries("MixedDebugPanel-MultilineValues", PanelRows, LayoutTreeShapes.MixedDebugPanel,
            "MultilineValues", SetEveryValue("Val\n1000", "Val\n0100"), DescribeSize));
    }

    [Fact]
    public void MixedDebugPanelFixedWidthValues_WidthChangingValues()
    {
        AssertLaidOut(_runner.RunSeries("MixedDebugPanelFixedWidthValues", PanelRows,
            LayoutTreeShapes.MixedDebugPanelFixedWidthValues,
            "WidthChanging", SetEveryValue("Val 1000", "Val 10000"), DescribeSize));
    }

    [Fact]
    public void MixedDebugPanelClipped_WidthChangingValues()
    {
        AssertLaidOut(_runner.RunSeries("MixedDebugPanelClipped", PanelRows, LayoutTreeShapes.MixedDebugPanelClipped,
            "WidthChanging", SetEveryValue("Val 1000", "Val 10000"), DescribeSize));
    }

    [Fact]
    public void MixedDebugPanel_HoverRollOnRollOff()
    {
        List<BenchmarkSample> samples = _runner.RunSeries("MixedDebugPanel-Hover", PanelRows, LayoutTreeShapes.MixedDebugPanel,
            "RollOnRollOff",
            (tree, run) =>
            {
                HoverTarget target = tree.HoverTargets[run / 2 % tree.HoverTargets.Count];
                target.Visual.ApplyState(run % 2 == 0 ? target.RollOn : target.RollOff);
            },
            DescribeSize);

        samples.ShouldNotBeEmpty();
        samples.Where(s => s.StateBefore != null).ShouldAllBe(s => s.StateBefore == s.StateAfter);
    }

    [Fact]
    public void StackWithDetachedRow_AppendOrRemove()
    {
        // Each run attaches the built row or removes it again, so neither is timed with the row's construction.
        AssertLaidOut(_runner.RunSeries("StackWithDetachedRow-AppendOrRemove", StackSizes, LayoutTreeShapes.StackWithDetachedRow,
            "AppendOrRemove",
            (tree, run) =>
            {
                if (run % 2 == 0)
                {
                    tree.Root.AddChild(tree.DetachedRow!);
                }
                else
                {
                    tree.Root.RemoveChild(tree.DetachedRow!);
                }
            }));
    }

    [Fact]
    public void StackWithDetachedRow_AppendAndRemove()
    {
        AssertLaidOut(_runner.RunSeries("StackWithDetachedRow-AppendAndRemove", StackSizes, LayoutTreeShapes.StackWithDetachedRow,
            "AppendAndRemove",
            (tree, _) =>
            {
                tree.Root.AddChild(tree.DetachedRow!);
                tree.Root.RemoveChild(tree.DetachedRow!);
            }));
    }

    [Fact]
    public void MixedDebugPanel_WholeBuild()
    {
        AssertLaidOut(_runner.RunBuildSeries("MixedDebugPanel-WholeBuild", PanelRows, LayoutTreeShapes.MixedDebugPanel));
    }

    private static Action<TreeUnderTest, int> SetEveryValue(string first, string second)
    {
        return (tree, run) =>
        {
            string text = run % 2 == 0 ? second : first;
            foreach (TextRuntime valueText in tree.ValueTexts)
            {
                valueText.Text = text;
            }
        };
    }

    private static string DescribeSize(TreeUnderTest tree)
    {
        return $"{tree.Root.AbsoluteWidth}x{tree.Root.AbsoluteHeight}";
    }

    // A value that keeps its size wraps its text again but lays nothing out.
    private static void AssertWrapsText(List<BenchmarkSample> samples)
    {
        samples.ShouldNotBeEmpty();
        samples.Where(s => !s.Abandoned && s.Scenario != "FullLayout").ShouldAllBe(s => s.PerRun(w => w.WrapPasses) > 0);
    }

    private static void AssertLaidOut(List<BenchmarkSample> samples)
    {
        samples.ShouldNotBeEmpty();
        samples.Where(s => !s.Abandoned).ShouldAllBe(s => s.CallsPerRun > 0);
    }
}
