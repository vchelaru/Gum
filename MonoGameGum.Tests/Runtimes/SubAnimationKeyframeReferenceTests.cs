using Gum.DataTypes;
using Gum.DataTypes.Variables;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.StateAnimation.Runtime;
using Gum.Wireframe;
using GumRuntime;
using MonoGameGum.TestsCommon;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// An animation played by another animation evaluates its keyframe references the same way as when it is
/// played directly (#9716).
/// </summary>
public class SubAnimationKeyframeReferenceTests : BaseTestClass
{
    public SubAnimationKeyframeReferenceTests()
    {
        StandardElementsManager.Self.Initialize();
        ElementSaveExtensions.CustomEvaluateExpression = null;
        ElementSaveExtensions.CustomEvaluateExpressionAllBranches = null;
    }

    public override void Dispose()
    {
        ObjectFinder.Self.GumProjectSave = null;
        base.Dispose();
    }

    [Theory]
    [InlineData(0.0, 1, false)]
    [InlineData(0.5, 1, false)]
    [InlineData(1.0, 1, false)]
    [InlineData(2.0, 1, false)]
    [InlineData(0.25, 2, false)]
    [InlineData(1.25, 1, true)]
    [InlineData(1.25, 2, true)]
    public void ApplyAtTimeTo_ReferencesInASubAnimation_MatchPlayingItDirectly(double time, int depth, bool loops)
    {
        ComponentSave element = KeyframeReferenceHelper.CreateElement();
        AnimationRuntime inner = CreateSlide(element);
        inner.Loops = loops;
        AnimationRuntime outer = inner;
        for (int i = 0; i < depth; i++)
        {
            outer = Containing("Outer" + i, 0.5f, outer.Name!, outer);
        }
        GraphicalUiElement direct = element.ToGraphicalUiElement();
        GraphicalUiElement nested = element.ToGraphicalUiElement();
        foreach (GraphicalUiElement visual in new[] { direct, nested })
        {
            visual.SetProperty("OffsetX", 10f);
            visual.SetProperty("OffsetEnd", 110f);
        }

        inner.ApplyAtTimeTo(time, direct);
        outer.ApplyAtTimeTo(time + 0.5 * depth, nested);

        double innerTime = loops ? time % 1 : System.Math.Min(time, 1);
        direct.X.ShouldBe(10f + 100f * (float)innerTime, 0.001f);
        nested.X.ShouldBe(direct.X, 0.001f);
    }

    [Fact]
    public void ApplyAtTimeTo_SubAnimationOfAnInstance_ReadsThatInstance()
    {
        ComponentSave wave = KeyframeReferenceHelper.CreateElement();
        AnimationRuntime slide = CreateSlide(wave);
        ComponentSave panel = CreatePanel(wave);
        AnimationRuntime middle = Containing("Middle", 0, "Slide", slide);
        AnimationRuntime outer = Containing("Outer", 0, "Second.Middle", middle);
        GraphicalUiElement gue = panel.ToGraphicalUiElement();
        GraphicalUiElement first = gue.GetGraphicalUiElementByName("First")!;
        GraphicalUiElement second = gue.GetGraphicalUiElementByName("Second")!;
        first.SetProperty("OffsetX", 1000f);
        second.SetProperty("OffsetX", 10f);
        second.SetProperty("OffsetEnd", 110f);

        outer.ApplyAtTimeTo(0.5, gue);

        second.X.ShouldBe(60f);
        first.X.ShouldBe(0f);
        gue.X.ShouldBe(0f);
    }

    [Fact]
    public void ApplyAtTimeTo_SubAnimationRowReadsASiblingInstance_UsesItsLiveValue()
    {
        ComponentSave wave = KeyframeReferenceHelper.CreateElement();
        ComponentSave panel = CreatePanel(wave);
        AnimationRuntime move = KeyframeReferenceHelper.CreateAnimation(panel,
            startRow: "X = First.OffsetX", startStoredX: 0f, endRow: "X = First.OffsetEnd", endStoredX: 200f);
        move.Name = "Move";
        AnimationRuntime outer = Containing("Outer", 0, "Move", move);
        GraphicalUiElement gue = panel.ToGraphicalUiElement();
        GraphicalUiElement first = gue.GetGraphicalUiElementByName("First")!;
        first.SetProperty("OffsetX", 10f);
        first.SetProperty("OffsetEnd", 110f);

        outer.ApplyAtTimeTo(0.5, gue);

        gue.X.ShouldBe(60f);
    }

    [Fact]
    public void ApplyAtTimeTo_SubAnimationRowReadsAnotherElement_UsesItsCurrentValue()
    {
        ComponentSave wave = KeyframeReferenceHelper.CreateElement();
        AnimationRuntime slide = CreateSlide(wave, startRow: "X = Components/Styles.OffsetX", endRow: null);
        ComponentSave styles = new ComponentSave { Name = "Styles", BaseType = "Container" };
        StateSave state = new StateSave { Name = "Default", ParentContainer = styles };
        VariableSave offset = new VariableSave { Name = "OffsetX", Type = "float", Value = 10f, SetsValue = true, IsCustomVariable = true };
        state.Variables.Add(offset);
        styles.States.Add(state);
        ObjectFinder.Self.GumProjectSave!.Components.Add(styles);
        AnimationRuntime outer = Containing("Outer", 0, "Slide", slide);
        GraphicalUiElement gue = wave.ToGraphicalUiElement();

        offset.Value = 40f;
        outer.ApplyAtTimeTo(0, gue);

        gue.X.ShouldBe(40f);
    }

    [Fact]
    public void ApplyAtTimeTo_OuterAnimationChangesTheReadVariable_SameAsTwoTracksOfOneAnimation()
    {
        ComponentSave wave = KeyframeReferenceHelper.CreateElement();
        AnimationRuntime slide = CreateSlide(wave, startRow: "X = OffsetX", endRow: "X = OffsetX");
        StateSaveCategory offsets = new StateSaveCategory { Name = "Offsets" };
        StateSave far = new StateSave { Name = "Far", ParentContainer = wave };
        far.Variables.Add(new VariableSave { Name = "OffsetX", Type = "float", Value = 80f, SetsValue = true });
        offsets.States.Add(far);
        wave.Categories.Add(offsets);
        AnimationRuntime outer = Containing("Outer", 0, "Slide", slide);
        outer.Keyframes.Add(new KeyframeRuntime { StateName = "Offsets/Far", Time = 0 });
        AnimationRuntime tracks = new AnimationRuntime { Name = "Tracks" };
        tracks.Keyframes.AddRange(slide.Keyframes);
        tracks.Keyframes.Add(new KeyframeRuntime { StateName = "Offsets/Far", Time = 0 });
        GraphicalUiElement nested = wave.ToGraphicalUiElement();
        GraphicalUiElement direct = wave.ToGraphicalUiElement();

        // Rows read what the element holds when the tick starts, so a value set by the same tick shows on the next.
        foreach (float expected in new[] { 5f, 80f })
        {
            outer.ApplyAtTimeTo(0.5, nested);
            tracks.ApplyAtTimeTo(0.5, direct);
            direct.X.ShouldBe(expected);
            nested.X.ShouldBe(expected);
        }
    }

    [Fact]
    public void ApplyAtTimeTo_ParentBuiltInCode_EvaluatesTheReferencesOfALoadedChild()
    {
        ComponentSave wave = KeyframeReferenceHelper.CreateElement();
        AnimationRuntime slide = CreateSlide(wave);
        ContainerRuntime parent = new ContainerRuntime();
        GraphicalUiElement child = wave.ToGraphicalUiElement();
        child.Name = "Icon";
        parent.AddChild(child);
        child.SetProperty("OffsetX", 10f);
        child.SetProperty("OffsetEnd", 110f);
        AnimationRuntime outer = Containing("Outer", 0, "Icon.Slide", slide);

        StateSave state = outer.GetStateToSet(0.5, parent);
        outer.ApplyAtTimeTo(0.5, parent);

        // The public overload returns the stored values; only playing evaluates the references.
        state.GetValue("Icon.X").ShouldBe(100f);
        child.X.ShouldBe(60f);
    }

    [Fact]
    public void ApplyAtTimeTo_SubAnimationWithoutReferences_AllocatesTheSameWithALiveElement()
    {
        ComponentSave wave = KeyframeReferenceHelper.CreateElement();
        AnimationRuntime slide = CreateSlide(wave, startRow: null, endRow: null);
        ComponentSave panel = CreatePanel(wave);
        AnimationRuntime outer = Containing("Outer", 0, "First.Slide", slide);
        GraphicalUiElement gue = panel.ToGraphicalUiElement();

        double withoutLiveElement = AllocationMeasurer.Measure(
            () => outer.GetStateToSet(0.5, panel, null),
            warmupIterations: 50, measuredIterations: 200).BytesPerIteration;
        double withLiveElement = AllocationMeasurer.Measure(
            () => outer.GetStateToSet(0.5, panel, gue),
            warmupIterations: 50, measuredIterations: 200).BytesPerIteration;

        withLiveElement.ShouldBe(withoutLiveElement);
    }

    // X from OffsetX to OffsetEnd over a second, stored as 0 to 200.
    private static AnimationRuntime CreateSlide(ComponentSave element, string? startRow = "X = OffsetX", string? endRow = "X = OffsetEnd")
    {
        AnimationRuntime slide = KeyframeReferenceHelper.CreateAnimation(element,
            startRow, startStoredX: 0f, endRow, endStoredX: 200f);
        slide.Name = "Slide";
        return slide;
    }

    private static AnimationRuntime Containing(string name, float time, string subAnimationName, AnimationRuntime subAnimation)
    {
        AnimationRuntime animation = new AnimationRuntime { Name = name };
        animation.Keyframes.Add(new KeyframeRuntime { Time = time, AnimationName = subAnimationName, SubAnimation = subAnimation });
        return animation;
    }

    // A component holding two instances of the element, First and Second.
    private static ComponentSave CreatePanel(ComponentSave element)
    {
        ComponentSave panel = new ComponentSave { Name = "Panel", BaseType = "Container" };
        panel.States.Add(new StateSave { Name = "Default", ParentContainer = panel });
        foreach (string name in new[] { "First", "Second" })
        {
            panel.Instances.Add(new InstanceSave { Name = name, BaseType = element.Name, ParentContainer = panel });
        }
        ObjectFinder.Self.GumProjectSave!.Components.Add(panel);
        return panel;
    }
}
