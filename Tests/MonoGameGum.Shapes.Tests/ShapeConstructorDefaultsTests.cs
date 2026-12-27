using Gum.GueDeriving;
using Gum.Renderables;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// The dropshadow and size a freshly constructed Circle/Rectangle holds, on the runtime and on both Apos
/// slots. The constructor seeds these without going through the public setters (#8615), so this pins
/// that the result is the same as the setters produced: the stroke slot (the shadow target while
/// IsFilled is false) gets the seeded values, the fill slot keeps its own defaults.
/// </summary>
public class ShapeConstructorDefaultsTests : RegistrationIsolatedTest
{
    public ShapeConstructorDefaultsTests()
    {
        AposShapeRuntime.RegisterRuntimeTypes();
        ShapeRenderer.Self.SetIsInitializedForTesting(true);
    }

    [Fact]
    public void Circle_Constructor_SeedsDropshadowAndSize()
    {
        CircleRuntime sut = new();

        AssertRuntimeDropshadow(sut.DropshadowColor, sut.DropshadowAlpha, sut.DropshadowOffsetX, sut.DropshadowOffsetY, sut.DropshadowBlur, sut.HasDropshadow);
        sut.Width.ShouldBe(32);
        sut.Height.ShouldBe(32);

        Circle fill = (Circle)sut.RenderableComponent;
        Circle stroke = (Circle)fill.Children[0];
        AssertSlots(fill, stroke, new Circle());
        stroke.Width.ShouldBe(fill.Width);
        stroke.Height.ShouldBe(fill.Height);
    }

    [Fact]
    public void Rectangle_Constructor_SeedsDropshadowAndSize()
    {
        RectangleRuntime sut = new();

        AssertRuntimeDropshadow(sut.DropshadowColor, sut.DropshadowAlpha, sut.DropshadowOffsetX, sut.DropshadowOffsetY, sut.DropshadowBlur, sut.HasDropshadow);
        sut.Width.ShouldBe(50);
        sut.Height.ShouldBe(50);

        RoundedRectangle fill = (RoundedRectangle)sut.RenderableComponent;
        RoundedRectangle stroke = (RoundedRectangle)fill.Children[0];
        AssertSlots(fill, stroke, new RoundedRectangle());
        stroke.Width.ShouldBe(fill.Width);
        stroke.Height.ShouldBe(fill.Height);
    }

    [Fact]
    public void Circle_Constructor_IsFilledTrue_MovesSeededShadowToFill()
    {
        CircleRuntime sut = new();

        sut.IsFilled = true;

        Circle fill = (Circle)sut.RenderableComponent;
        AssertSeeded(fill);
    }

    // A setter pushes every value PreRender resolves, so a slot still holding its own default would change
    // when an unrelated value is set (StandardDefaultDelta then keeps a variable the constructor already holds).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Circle_NewOrCloned_HoldsWhatPreRenderPushes(bool isClone)
    {
        CircleRuntime sut = new();
        if (isClone)
        {
            sut.StrokeWidth = 6;
            sut.StrokeDashLength = 5;
            sut.StrokeGapLength = 4;
            sut.IsAntialiased = false;
            sut = (CircleRuntime)sut.Clone();
        }
        Circle fill = (Circle)sut.RenderableComponent!;
        Circle stroke = (Circle)fill.Children[0];
        string before = Describe(fill) + fill.FillRadiusInset + Describe(stroke);

        sut.PreRender();

        before.ShouldBe(Describe(fill) + fill.FillRadiusInset + Describe(stroke));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Rectangle_NewOrCloned_HoldsWhatPreRenderPushes(bool isClone)
    {
        RectangleRuntime sut = new();
        if (isClone)
        {
            sut.StrokeWidth = 6;
            sut.StrokeDashLength = 5;
            sut.StrokeGapLength = 4;
            sut.IsAntialiased = false;
            sut.CornerRadius = 7;
            sut.CustomRadiusTopLeft = 9;
            sut = (RectangleRuntime)sut.Clone();
        }
        RoundedRectangle fill = (RoundedRectangle)sut.RenderableComponent!;
        RoundedRectangle stroke = (RoundedRectangle)fill.Children[0];
        string before = Describe(fill) + DescribeCorners(fill) + Describe(stroke) + DescribeCorners(stroke);

        sut.PreRender();

        before.ShouldBe(Describe(fill) + DescribeCorners(fill) + Describe(stroke) + DescribeCorners(stroke));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OlderShapes_NewOrCloned_HoldWhatPreRenderPushes(bool isClone)
    {
#pragma warning disable CS0618 // The older shapes are obsolete, and games still use them.
        CoreShapeRuntime[] shapes = { new RoundedRectangleRuntime(), new ColoredCircleRuntime(), new ArcRuntime() };
#pragma warning restore CS0618
        foreach (CoreShapeRuntime shape in shapes)
        {
            CoreShapeRuntime sut = shape;
            if (isClone)
            {
                sut.StrokeWidth = 6;
                sut.StrokeDashLength = 5;
                sut.StrokeGapLength = 4;
                sut.IsAntialiased = false;
                sut = (CoreShapeRuntime)sut.Clone();
            }
            RenderableShapeBase renderable = (RenderableShapeBase)sut.RenderableComponent;
            string before = Describe(renderable);

            sut.PreRender();

            before.ShouldBe(Describe(renderable), sut.GetType().Name);
        }
    }

    static string Describe(RenderableShapeBase slot) =>
        $"[{slot.Width}x{slot.Height} stroke {slot.StrokeWidth} dash {slot.StrokeDashLength}/{slot.StrokeGapLength} " +
        $"aa {slot.IsAntialiased} alpha {slot.StrokeAlphaScale}]";

    static string DescribeCorners(RoundedRectangle slot) =>
        $"[corners {slot.CornerRadius} {slot.CustomRadiusTopLeft} {slot.CustomRadiusTopRight} " +
        $"{slot.CustomRadiusBottomLeft} {slot.CustomRadiusBottomRight} inset {slot.FillInset}]";

    static void AssertRuntimeDropshadow(Color color, int alpha, float offsetX, float offsetY, float blur, bool hasDropshadow)
    {
        color.ShouldBe(new Color(0, 0, 0, 255));
        alpha.ShouldBe(255);
        offsetX.ShouldBe(0);
        offsetY.ShouldBe(3);
        blur.ShouldBe(3);
        hasDropshadow.ShouldBeFalse();
    }

    static void AssertSlots(IDropshadowRenderable fill, IDropshadowRenderable stroke, IDropshadowRenderable untouched)
    {
        AssertSeeded(stroke);

        fill.HasDropshadow.ShouldBe(untouched.HasDropshadow);
        fill.DropshadowColor.ShouldBe(untouched.DropshadowColor);
        fill.DropshadowOffsetX.ShouldBe(untouched.DropshadowOffsetX);
        fill.DropshadowOffsetY.ShouldBe(untouched.DropshadowOffsetY);
        fill.DropshadowBlurX.ShouldBe(untouched.DropshadowBlurX);
        fill.DropshadowBlurY.ShouldBe(untouched.DropshadowBlurY);
    }

    static void AssertSeeded(IDropshadowRenderable target)
    {
        target.HasDropshadow.ShouldBeFalse();
        target.DropshadowColor.ShouldBe(new Color(0, 0, 0, 255));
        target.DropshadowOffsetX.ShouldBe(0);
        target.DropshadowOffsetY.ShouldBe(3);
        target.DropshadowBlurX.ShouldBe(3);
        target.DropshadowBlurY.ShouldBe(3);
    }
}
