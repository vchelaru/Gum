using Gum.DataTypes;
using Gum.Managers;
using Gum.Tests.Shared;
using Gum.Wireframe;
using GumRuntime;
using Shouldly;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace SkiaGum.Tests.Runtimes;

/// <summary>
/// #8615: on Skia, building with the cut standard default state gives the same tree as applying the whole state.
/// </summary>
public class StandardDefaultDeltaEquivalenceTests : BaseTestClass
{
    private readonly GumProjectSave? _previousProject = ObjectFinder.Self.GumProjectSave;

    public StandardDefaultDeltaEquivalenceTests()
    {
        // The stock Text default names a font file the test output does not ship; the base class restores this.
        GraphicalUiElement.AssignedMissingFileBehavior = MissingFileBehavior.ConsumeSilently;
        StandardDefaultDelta.Invalidate();
    }

    public override void Dispose()
    {
        StandardDefaultDelta.IsEnabled = true;
        StandardDefaultDelta.Invalidate();
        ObjectFinder.Self.GumProjectSave = _previousProject;
        base.Dispose();
    }

    [Fact]
    public void RandomComponents_StockAndEditedStandards_MatchWholeStateApply()
    {
        (List<string> differences, int deltaApplies) = StandardDefaultDeltaEquivalence.RandomComponents();

        deltaApplies.ShouldBeGreaterThan(0);
        differences.ShouldBeEmpty(string.Join("\n", differences.Take(20)));
    }
    // #8615: FullyInCode code skips these values on standard children, trusting the constructor to hold them.
    [Fact]
    public void ConstructorBaseline_EveryNameIsAValueTheConstructorProduces()
    {
        List<string> violations = StandardDefaultDeltaEquivalence.ConstructorBaselineViolations();

        violations.ShouldBeEmpty(string.Join("\n", violations));
    }
}
