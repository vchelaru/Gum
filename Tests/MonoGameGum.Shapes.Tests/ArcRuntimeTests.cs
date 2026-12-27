using Gum.GueDeriving;
using Gum.Renderables;
using RenderingLibrary.Graphics;
using Shouldly;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MonoGameGum.Shapes.Tests;

public class ArcRuntimeTests : RegistrationIsolatedTest
{
    public ArcRuntimeTests()
    {
        AposShapeRuntime.RegisterRuntimeTypes();
        // Arc takes the Apos renderable only once the shape renderer is initialized.
        ShapeRenderer.Self.SetIsInitializedForTesting(true);
    }

    [Fact]
    public void Alpha_ShouldAssign_ThroughSetProperty()
    {
        ArcRuntime sut = new ArcRuntime();
        sut.SetProperty("Alpha", 128);
        sut.Alpha.ShouldBe(128);
    }

    // Issue #2937 — the Blend variable (.gumx pushes it via SetProperty) must land on the Apos
    // renderable. Before the fix the dispatcher had no non-SKIA Blend case, so the value fell to
    // reflection, found no "Blend" property on the renderable, and silently vanished.
    [Fact]
    public void Blend_ShouldRouteToRenderable_ThroughSetProperty()
    {
        ArcRuntime sut = new ArcRuntime();

        sut.SetProperty("Blend", Gum.RenderingLibrary.Blend.Additive);

        RenderableShapeBase shape = (RenderableShapeBase)sut.RenderableComponent;
        shape.Blend.ShouldBe(Gum.RenderingLibrary.Blend.Additive);
        shape.GetEffectiveXnaBlendState().ShouldBe(Microsoft.Xna.Framework.Graphics.BlendState.Additive);
    }

    // #7522 - code users set Blend on the runtime, like CircleRuntime.Blend.
    [Fact]
    public void Blend_ShouldDefaultToNormal()
    {
        ArcRuntime sut = new ArcRuntime();

        sut.Blend.ShouldBe(Gum.RenderingLibrary.Blend.Normal);
    }

    [Fact]
    public void Blend_ShouldForwardToRenderable()
    {
        ArcRuntime sut = new ArcRuntime();

        sut.Blend = Gum.RenderingLibrary.Blend.MinAlpha;

        sut.Blend.ShouldBe(Gum.RenderingLibrary.Blend.MinAlpha);
        ((RenderableShapeBase)sut.RenderableComponent).Blend.ShouldBe(Gum.RenderingLibrary.Blend.MinAlpha);
    }

    // #2949: ArcRuntime exposes a single isotropic DropshadowBlur (mirroring CSS box-shadow /
    // Figma / Photoshop). Setting the scalar fans the value out to both axes; asserted on the
    // rendered shadow halo (GetShadowAntiAliasSize, the X axis) and the renderable's Y blur,
    // not the deprecated per-axis runtime members. On Apos the runtime forwards straight to the
    // renderable, so no PreRender is needed.
    [Fact]
    public void DropshadowBlur_ShouldSetBothAxesOnRenderable()
    {
        ArcRuntime sut = new ArcRuntime();

        sut.DropshadowBlur = 5;

        RenderableShapeBase shape = (RenderableShapeBase)sut.RenderableComponent;
        // #7292: the halo is 2 * blur wide (was blur: 5).
        shape.GetShadowAntiAliasSize(cameraZoom: 1f).ShouldBe(10);
        shape.DropshadowBlurY.ShouldBe(5f);
        sut.DropshadowBlur.ShouldBe(5);
    }

    // #2949: the single DropshadowBlur variable .gumx persists must route through
    // CustomSetPropertyOnRenderable to both per-axis blur properties on the renderable. On Apos
    // the runtime forwards straight to the renderable, so no PreRender is needed.
    [Fact]
    public void DropshadowBlur_ShouldRouteToRenderable_ThroughSetProperty()
    {
        ArcRuntime sut = new ArcRuntime();

        sut.SetProperty("DropshadowBlur", 3f);

        RenderableShapeBase shape = (RenderableShapeBase)sut.RenderableComponent;
        shape.DropshadowBlurX.ShouldBe(3f);
        shape.DropshadowBlurY.ShouldBe(3f);
    }

    // Locked in unification (issue #2728): both backends default IsEndRounded to false
    // (matches Skia's prior behavior and graphics-convention flat caps). Existing Apos
    // consumers who relied on rounded caps must now set IsEndRounded = true explicitly.
    // See docs/gum-tool/upgrading/migrating-to-2026-may.md.
    [Fact]
    public void IsEndRounded_DefaultShouldBeFalse()
    {
        ArcRuntime sut = new ArcRuntime();
        sut.IsEndRounded.ShouldBeFalse();
    }

    // Regression for #2629 unification: Thickness must be a true façade for StrokeWidth on the
    // runtime auto-property. If somebody (a) breaks the façade so Thickness gets its own backing
    // field again, or (b) does a careless rename like replace-all "Thickness" -> "StrokeWidth"
    // and produces a self-recursive property, this catches it: the build either fails outright
    // or the round-trip stops agreeing. StrokeWidth on ArcRuntime is [Obsolete] (prefer
    // Thickness) but the alias contract must still hold — that's exactly what this test pins.
    [Fact]
    public void Thickness_AndStrokeWidth_ShouldBeAliased_OnArcRuntime()
    {
        ArcRuntime sut = new ArcRuntime();

#pragma warning disable CS0618 // Pinning the StrokeWidth alias is the whole point of this test.
        sut.Thickness = 7;
        sut.StrokeWidth.ShouldBe(7);

        sut.StrokeWidth = 12;
        sut.Thickness.ShouldBe(12);
#pragma warning restore CS0618
    }

    // Regression for #2629 unification: the legacy default thickness of an Arc is 10. ArcRuntime
    // ctor must seed StrokeWidth=10 so PreRender doesn't push 0 to the renderable. This guards
    // anyone who refactors the ctor (or deletes the seed line) from silently making every default
    // Arc render invisible.
    [Fact]
    public void Default_ArcRuntime_ShouldRenderWithStrokeWidth10_AfterPreRender()
    {
        ArcRuntime sut = new ArcRuntime();
        sut.StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;

        sut.Thickness.ShouldBe(10);
#pragma warning disable CS0618 // Pinning the StrokeWidth alias is intentional here.
        sut.StrokeWidth.ShouldBe(10);
#pragma warning restore CS0618

        var renderable = (IRenderable)sut.RenderableComponent;
        var shape = (RenderableShapeBase)sut.RenderableComponent;

        renderable.PreRender();

        shape.StrokeWidth.ShouldBe(10);
    }

    // Regression for #2629 unification: setting Thickness via SetProperty (the path .gumx default
    // state uses to push the "Thickness" variable onto a loaded ArcRuntime) must survive PreRender.
    // Pre-unification, Thickness lived on its own field and PreRender ignored it - so this test
    // would have passed for the wrong reason. Post-unification, Thickness routes through the
    // runtime's StrokeWidth auto-property and PreRender is the thing that pushes it through.
    [Fact]
    public void Thickness_OnArc_ShouldSurvivePreRender_WhenSetThroughSetProperty()
    {
        ArcRuntime sut = new ArcRuntime();
        sut.SetProperty("Thickness", 6.0f);
        sut.StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;

        var renderable = (IRenderable)sut.RenderableComponent;
        var shape = (RenderableShapeBase)sut.RenderableComponent;

        renderable.PreRender();

        shape.StrokeWidth.ShouldBe(6);
    }

    // Regression for #2629: SetProperty("StrokeWidth", x) on ArcRuntime must survive PreRender.
    // The other shapes (RoundedRectangle, Line, ColoredCircle) special-case StrokeWidth in
    // CustomSetPropertyOnRenderable so the value lands on the runtime's auto-property; PreRender
    // then pushes the same value back to the renderable. Arc was missing that case, so SetProperty
    // wrote 8 directly to the renderable, the runtime's StrokeWidth stayed at 0, and PreRender
    // clobbered the renderable back to 0.
    [Fact]
    public void StrokeWidth_OnArc_ShouldSurvivePreRender_WhenSetThroughSetProperty()
    {
        ArcRuntime sut = new ArcRuntime();
        sut.SetProperty("StrokeWidth", 8.0f);
        sut.StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;

        var renderable = (IRenderable)sut.RenderableComponent;
        var shape = (RenderableShapeBase)sut.RenderableComponent;

        renderable.PreRender();

        shape.StrokeWidth.ShouldBe(8);
    }

    // Renderer adds the inner Apos.Shapes renderable to the layer (not the runtime/GUE wrapper),
    // so the renderer's PreRender walk only invokes PreRender on the renderable. The runtime's
    // override is reached only because RenderableShapeBase.PreRender now calls back into it via
    // the OnPreRender hook wired in SetContainedShape. This test guards that hook so the
    // unit-resolution logic in AposShapeRuntime.PreRender (e.g. ScreenPixel stroke scaling) does
    // not silently become dead code again.
    [Fact]
    public void StrokeWidth_ShouldPropagateToRenderable_WhenRenderablePreRenderCalled()
    {
        // ColoredCircleRuntime is the remaining AposShapeRuntime with a stroke, so it carries this hook test.
#pragma warning disable CS0618
        ColoredCircleRuntime sut = new ColoredCircleRuntime();
#pragma warning restore CS0618
        sut.SetProperty("StrokeWidth", 8.0f);
        sut.StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;

        var renderable = (IRenderable)sut.RenderableComponent;
        var shape = (RenderableShapeBase)sut.RenderableComponent;

        // Sanity: pristine renderable still has its hardcoded default of 2 - the runtime
        // value has not yet propagated.
        shape.StrokeWidth.ShouldBe(2);

        // Simulate the renderer's PreRender walk over layer.Renderables, which dispatches
        // on the renderable, not the GUE.
        renderable.PreRender();

        // #7309: Circle's Apos draw adds a 1 px anti-alias fringe, so the runtime pushes 8 - 1.
        shape.StrokeWidth.ShouldBe(7);
    }

    // Same propagation guard as StrokeWidth: dashed-stroke values live on the runtime so the
    // ScreenPixel scaling in AposShapeRuntime.PreRender stays in sync with StrokeWidth, then get
    // pushed to the renderable each frame. If this test starts seeing the dashed values arrive
    // pre-PreRender, somebody simplified the runtime to a passthrough and the screen-pixel
    // scaling will silently stop working at non-1.0 camera zoom.
    [Fact]
    public void StrokeDashAndGap_ShouldPropagateToRenderable_WhenRenderablePreRenderCalled()
    {
        // ColoredCircleRuntime is the remaining AposShapeRuntime with a stroke, so it carries this hook test.
#pragma warning disable CS0618
        ColoredCircleRuntime sut = new ColoredCircleRuntime();
#pragma warning restore CS0618
        sut.SetProperty("StrokeDashLength", 6.0f);
        sut.SetProperty("StrokeGapLength", 4.0f);
        sut.StrokeWidthUnits = Gum.DataTypes.DimensionUnitType.Absolute;

        var renderable = (IRenderable)sut.RenderableComponent;
        var shape = (RenderableShapeBase)sut.RenderableComponent;

        // Sanity: pristine renderable defaults are 0 - the runtime values have not yet propagated.
        shape.StrokeDashLength.ShouldBe(0);
        shape.StrokeGapLength.ShouldBe(0);

        renderable.PreRender();

        shape.StrokeDashLength.ShouldBe(6);
        shape.StrokeGapLength.ShouldBe(4);
    }
}
