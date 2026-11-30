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
