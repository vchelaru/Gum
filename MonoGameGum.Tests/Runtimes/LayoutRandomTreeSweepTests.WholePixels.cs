using Gum.Wireframe;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

public partial class LayoutRandomTreeSweepTests
{
    /// <summary>When set, every generated tree sets <see cref="GraphicalUiElement.SnapLayoutToWholePixels"/> on its root.</summary>
    private static bool s_snapToWholePixels;

    private static List<CaseResult> RunSnappedCases(int firstSeed, int lastSeed)
    {
        s_snapToWholePixels = true;
        try
        {
            List<CaseResult> results = new();
            for (int seed = firstSeed; seed < lastSeed; seed++)
            {
                results.Add(RunCase(seed, wellFormed: true));
            }
            return results;
        }
        finally
        {
            s_snapToWholePixels = false;
        }
    }

    [Fact]
    public void Sweep_SnappedToWholePixels_ShouldLandOnWholePixelsAndHoldEveryLayoutInvariant()
    {
        List<string> failures = new();
        foreach (CaseResult r in RunSnappedCases(0, Seeds))
        {
            if (r.Initial.StartsWith("EXCEPTION"))
            {
                failures.Add($"seed {r.Seed} threw: {r.Initial}");
                continue;
            }
            // The snapshot rounds to two decimals, so a fraction shows as a decimal point.
            string? fractional = r.Initial.Split('\n').FirstOrDefault(line => line.Contains('.') && !line.Contains("(hidden)") &&
                line.Split(' ').Skip(1).Any(part => part.Contains('.')));
            if (fractional != null)
            {
                failures.Add($"seed {r.Seed} fractional: {fractional}");
            }
            if (r.Initial != r.AfterSecondLayout)
            {
                failures.Add($"seed {r.Seed} second layout: {FirstDifference(r.Initial, r.AfterSecondLayout)}");
            }
            if (StripHidden(r.Initial) != r.BuiltLive)
            {
                failures.Add($"seed {r.Seed} built live: {FirstDifference(StripHidden(r.Initial), r.BuiltLive)}");
            }
            if (r.SuspendedEdits != r.SuspendedFresh)
            {
                failures.Add($"seed {r.Seed} suspended edits: {FirstDifference(r.SuspendedEdits, r.SuspendedFresh)}");
            }
            for (int i = 0; i < r.Edits.Count; i++)
            {
                string incrementalVisible = r.Edits[i].incremental.Split("ALL\n")[0];
                if (incrementalVisible != r.Edits[i].fresh)
                {
                    failures.Add($"seed {r.Seed} edit{i} {r.Edits[i].label}: {FirstDifference(incrementalVisible, r.Edits[i].fresh)}");
                }
            }
        }

        failures.Count.ShouldBe(0, string.Join("\n", failures.Take(10)));
    }

    [Fact]
    public void Seed722_SnappedRatioChildShrinkingWithinTheSameWholePixel_ShouldMoveTheSiblingsAfterItWhetherOrNotRepeatedLayoutsAreSkipped()
    {
        // Resizing r.2.0.0.1 shrinks its Ratio sibling r.2.0.0.0 from 0.33 to 0 pixels, which rounds to 0 both times.
        // The stack continues from the unrounded size, so the siblings after it move; a skipped relayout must see that.
        GraphicalUiElement.SkipRepeatedChildLayouts = false;
        CaseResult everyTime;
        try
        {
            everyTime = RunSnappedCases(722, 723)[0];
        }
        finally
        {
            GraphicalUiElement.SkipRepeatedChildLayouts = true;
        }
        CaseResult skipping = RunSnappedCases(722, 723)[0];

        string.Join("|", skipping.Events).ShouldBe(string.Join("|", everyTime.Events));
        Fingerprint(skipping).ShouldBe(Fingerprint(everyTime));
    }

    [Fact]
    public void Sweep_SnappedToWholePixels_SkippingRepeatedChildLayouts_ShouldMatchLayingEveryChildOutEveryTime()
    {
        const int firstSeed = SeedCount;
        int lastSeed = SeedCount + SweepScale.Cases(500);
        List<string> differences = new();
        for (int seed = firstSeed; seed < lastSeed; seed++)
        {
            GraphicalUiElement.SkipRepeatedChildLayouts = false;
            CaseResult everyTime;
            try
            {
                everyTime = RunSnappedCases(seed, seed + 1)[0];
            }
            finally
            {
                GraphicalUiElement.SkipRepeatedChildLayouts = true;
            }
            CaseResult skipping = RunSnappedCases(seed, seed + 1)[0];

            if (Fingerprint(everyTime) != Fingerprint(skipping))
            {
                differences.Add($"seed {seed}: {FirstDifference(Fingerprint(everyTime), Fingerprint(skipping))}");
            }
        }

        differences.Count.ShouldBe(0, string.Join("\n", differences.Take(5)));
    }
}
