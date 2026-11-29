using Gum.GueDeriving;
using Gum.Renderables;
using Gum.Wireframe;
using Microsoft.Xna.Framework;
using Shouldly;

namespace MonoGameGum.Shapes.Tests;

/// <summary>
/// Issue #6611 / #8615: on Apos.Shapes, the obsolete single-color channels of CircleRuntime/RectangleRuntime set
/// through SetProperty (how a loaded project applies them) color the outline and leave the fill alone, as on Skia.
/// </summary>
public class ShapeRuntimeObsoleteColorTests : RegistrationIsolatedTest
{
    public ShapeRuntimeObsoleteColorTests()
    {
        AposShapeRuntime.RegisterRuntimeTypes();
        ShapeRenderer.Self.SetIsInitializedForTesting(true);
    }

    [Theory]
    [InlineData("Circle")]
    [InlineData("Rectangle")]
    public void ObsoleteChannels_WriteStrokeNotFill(string shape)
    {
        GraphicalUiElement sut = shape == "Circle" ? new CircleRuntime() : new RectangleRuntime();
        Color fill = new Color(1, 2, 3, 4);
        if (sut is CircleRuntime circle) { circle.IsFilled = true; circle.FillColor = fill; circle.StrokeColor = Color.White; }
        else { RectangleRuntime rectangle = (RectangleRuntime)sut; rectangle.IsFilled = true; rectangle.FillColor = fill; rectangle.StrokeColor = Color.White; }

        sut.SetProperty("Red", 10);
        sut.SetProperty("Green", 20);
        sut.SetProperty("Blue", 30);
        sut.SetProperty("Alpha", 40);

#pragma warning disable CS0618 // the obsolete getters read the stroke renderable's color
        int[] stroke = sut is CircleRuntime c
            ? new[] { c.Red, c.Green, c.Blue, c.Alpha }
            : new[] { ((RectangleRuntime)sut).Red, ((RectangleRuntime)sut).Green, ((RectangleRuntime)sut).Blue, ((RectangleRuntime)sut).Alpha };
#pragma warning restore CS0618
        Color fillAfter = sut is CircleRuntime c2 ? c2.FillColor : ((RectangleRuntime)sut).FillColor;
        stroke.ShouldBe(new[] { 10, 20, 30, 40 });
        fillAfter.ShouldBe(fill);
        sut.RenderableComponent.ShouldBeAssignableTo<RenderableShapeBase>();
    }
}
