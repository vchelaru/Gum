using Gum.GueDeriving;
using Gum.Renderables;
using Microsoft.Xna.Framework;
using RenderingLibrary.Graphics;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// What a freshly constructed Apos shape runtime holds: the dropshadow defaults on the slot that
/// owns the shadow (the stroke, since IsFilled starts false), an empty Children list, and the stroke
/// staying first in the fill's draw list when children are added.
/// </summary>
public class ShapeRuntimeConstructorStateTests : RegistrationIsolatedTest
{
    public ShapeRuntimeConstructorStateTests()
    {
        AposShapeRuntime.RegisterRuntimeTypes();
        ShapeRenderer.Self.SetIsInitializedForTesting(true);
    }

    [Fact]
    public void Circle_Constructor_PushesDropshadowDefaultsToStrokeOnly()
    {
        CircleRuntime sut = new();

        Circle fill = (Circle)sut.RenderableComponent;
        Circle stroke = (Circle)fill.Children[0];
        AssertDropshadowDefaults(stroke);
        AssertUntouchedDropshadow(fill, new Circle());
        sut.DropshadowColor.ShouldBe(new Color(0, 0, 0, 255));
        sut.DropshadowOffsetY.ShouldBe(3);
        sut.DropshadowBlur.ShouldBe(3);
    }

    [Fact]
    public void Rectangle_Constructor_PushesDropshadowDefaultsToStrokeOnly()
    {
        RectangleRuntime sut = new();

        RoundedRectangle fill = (RoundedRectangle)sut.RenderableComponent;
        RoundedRectangle stroke = (RoundedRectangle)fill.Children[0];
        AssertDropshadowDefaults(stroke);
        AssertUntouchedDropshadow(fill, new RoundedRectangle());
        sut.DropshadowColor.ShouldBe(new Color(0, 0, 0, 255));
        sut.DropshadowOffsetY.ShouldBe(3);
        sut.DropshadowBlur.ShouldBe(3);
    }

    [Fact]
    public void Circle_AddChild_AfterConstruction_DrawsAfterStroke()
    {
        CircleRuntime sut = new();
        ContainerRuntime child = new();

        sut.AddChild(child);

        IRenderableIpso fill = (IRenderableIpso)sut.RenderableComponent;
        fill.Children.Count.ShouldBe(2);
        fill.Children[0].ShouldBeOfType<Circle>();
        fill.Children[1].ShouldBeSameAs(child);
        sut.Children.ShouldBe(new[] { child });
    }

    [Fact]
    public void Rectangle_AddChild_AfterConstruction_DrawsAfterStroke()
    {
        RectangleRuntime sut = new();
        ContainerRuntime child = new();

        sut.AddChild(child);

        IRenderableIpso fill = (IRenderableIpso)sut.RenderableComponent;
        fill.Children.Count.ShouldBe(2);
        fill.Children[0].ShouldBeOfType<RoundedRectangle>();
        fill.Children[1].ShouldBeSameAs(child);
        sut.Children.ShouldBe(new[] { child });
    }

    [Fact]
    public void Constructor_LeavesChildrenEmpty()
    {
        new CircleRuntime().Children.ShouldBeEmpty();
        new RectangleRuntime().Children.ShouldBeEmpty();
    }

    private static void AssertDropshadowDefaults(RenderableShapeBase slot)
    {
        slot.DropshadowColor.A.ShouldBe((byte)255);
        slot.DropshadowOffsetY.ShouldBe(3);
        slot.DropshadowBlurX.ShouldBe(3);
        slot.DropshadowBlurY.ShouldBe(3);
    }

    private static void AssertUntouchedDropshadow(RenderableShapeBase slot, RenderableShapeBase fresh)
    {
        slot.DropshadowColor.ShouldBe(fresh.DropshadowColor);
        slot.DropshadowOffsetY.ShouldBe(fresh.DropshadowOffsetY);
        slot.DropshadowBlurX.ShouldBe(fresh.DropshadowBlurX);
        slot.DropshadowBlurY.ShouldBe(fresh.DropshadowBlurY);
    }
}
