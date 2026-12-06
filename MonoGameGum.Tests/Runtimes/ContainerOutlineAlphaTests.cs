using Gum.Wireframe;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math.Geometry;
using Shouldly;
using Xunit;

namespace MonoGameGum.Tests.Runtimes;

/// <summary>
/// The Gum editor draws a Container as a <see cref="LineRectangle"/> outline. Its Alpha fades the
/// Container's children, but the outline itself stays opaque so a Container at Alpha 0 can still be found.
/// </summary>
public class ContainerOutlineAlphaTests : BaseTestClass
{
    [Theory]
    [InlineData(0)]
    [InlineData(128)]
    public void SetAlpha_ContainerOutline_KeepsOutlineOpaqueAndFadesChildren(int alpha)
    {
        LineRectangle outline = new LineRectangle(null) { FadesChildren = true };
        GraphicalUiElement element = new GraphicalUiElement(outline);

        CustomSetPropertyOnRenderable.SetPropertyOnRenderable(outline, element, "Alpha", alpha);

        outline.Color.A.ShouldBe((byte)255);
        ((IRenderableIpso)outline).Alpha.ShouldBe(alpha);
        ContainerAlpha.ForChildren(outline, 1).ShouldBe(alpha / 255f, 0.0001f);
    }

    [Fact]
    public void SetAlpha_RectangleOutline_FadesTheOutline()
    {
        LineRectangle outline = new LineRectangle(null);
        GraphicalUiElement element = new GraphicalUiElement(outline);

        CustomSetPropertyOnRenderable.SetPropertyOnRenderable(outline, element, "Alpha", 128);

        outline.Color.A.ShouldBe((byte)128);
    }
}
