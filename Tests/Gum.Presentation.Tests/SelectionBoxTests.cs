using System.Numerics;
using Gum.Wireframe;
using RenderingLibrary.Graphics;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>The box the resize handles are drawn around (#9757).</summary>
public class SelectionBoxTests : BaseTestClass
{
    [Fact]
    public void ObjectsWithTheSameRotation_GetABoxTurnedWithThem()
    {
        // Turned by 90 counterclockwise, 50x20 at 100,200 covers 100..120 and 150..200 on the canvas.
        SelectionBox box = SelectionBox.Of(new[] { Create(100, 200, 90), Create(130, 190, 90) });

        // 100..150 and 140..200 together.
        box.Rotation.ShouldBe(90);
        Vector2.Distance(box.TopLeft, new Vector2(100, 200)).ShouldBeLessThan(.001f);
        box.Width.ShouldBe(60, .001f);
        box.Height.ShouldBe(50, .001f);
    }

    [Fact]
    public void ObjectsWithDifferentRotations_GetAnUprightBoxAroundThemAsDrawn()
    {
        SelectionBox box = SelectionBox.Of(new[] { Create(100, 200, 90), Create(130, 190, 0) });

        box.Rotation.ShouldBe(0);
        Vector2.Distance(box.TopLeft, new Vector2(100, 150)).ShouldBeLessThan(.001f);
        box.Width.ShouldBe(80, .001f);
        box.Height.ShouldBe(60, .001f);
    }

    [Theory]
    [InlineData(180, -180)]
    [InlineData(30, 390)]
    [InlineData(-90, 270)]
    [InlineData(30, 30.0001f)]
    [InlineData(0, 720)]
    public void ObjectsAWholeTurnApart_GetABoxTurnedWithThem(float first, float second)
    {
        SelectionBox expected = SelectionBox.Of(new[] { Create(100, 200, first), Create(130, 190, first) });

        SelectionBox box = SelectionBox.Of(new[] { Create(100, 200, first), Create(130, 190, second) });

        box.Rotation.ShouldBe(first);
        Vector2.Distance(box.TopLeft, expected.TopLeft).ShouldBeLessThan(.01f);
        box.Width.ShouldBe(expected.Width, .01f);
        box.Height.ShouldBe(expected.Height, .01f);
    }

    private static GraphicalUiElement Create(float x, float y, float rotation) =>
        new GraphicalUiElement(new InvisibleRenderable()) { X = x, Y = y, Width = 50, Height = 20, Rotation = rotation };
}
