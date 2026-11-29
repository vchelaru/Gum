using System.Collections.Generic;
using System.Numerics;
using Gum.GueDeriving;
using Gum.Services;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math.Geometry;
using Shouldly;
using XnaColor = Microsoft.Xna.Framework.Color;

namespace Gum.Presentation.Tests;

// #8598: with the shapes package a PolygonRuntime contains its fill, not its LinePolygon. The polygon
// editors and the precise hit tester must still find the outline that holds the points.
public class PolygonOutlineTests : BaseTestClass
{
    private readonly SystemManagers? _previousDefault;

    public PolygonOutlineTests()
    {
        _previousDefault = SystemManagers.Default;
        SystemManagers.Default = new SystemManagers
        {
            Renderer = new Renderer(),
            ShapeManager = new ShapeManager(),
            TextManager = new TextManager()
        };
        RenderableRegistry.RegisterFactory<IFilledPolygonRenderable>(() => new FakeFill());
    }

    public override void Dispose()
    {
        RenderableRegistry.ClearFactory<IFilledPolygonRenderable>();
        SystemManagers.Default = _previousDefault!;
        base.Dispose();
    }

    private sealed class FakeFill : InvisibleRenderable, IFilledPolygonRenderable
    {
        public XnaColor Color { get; set; }
        public void SetPoints(IReadOnlyList<Vector2> points) { }
    }

    [Fact]
    public void FilledPolygonRuntime_OutlineIsFound_AndHitTestingUsesItsShape()
    {
        PolygonRuntime polygon = new();
        polygon.SetPoints(new[]
        {
            new Vector2(0, 0), new Vector2(100, 0), new Vector2(100, 20),
            new Vector2(20, 20), new Vector2(20, 100), new Vector2(0, 100),
        });
        polygon.RenderableComponent.ShouldBeOfType<FakeFill>();

        polygon.GetOutlinePolygon().ShouldBeSameAs(polygon.OutlinePolygon);
        PreciseHitTester sut = new();
        sut.HasCursorOver(polygon, 10, 50).ShouldBeTrue();
        sut.HasCursorOver(polygon, 60, 60).ShouldBeFalse();
    }

    [Fact]
    public void FilledPolygonRuntime_Highlight_DrawsNoRectangle()
    {
        PolygonRuntime polygon = new();
        polygon.RenderableComponent.ShouldBeOfType<FakeFill>();
        Layer layer = new();
        GraphicalOutline sut = new(layer, new CanvasDisplayScale());

        sut.HighlightedIpso = polygon;

        layer.Renderables.ShouldBeEmpty();
    }

    [Fact]
    public void FilledPolygonRuntime_SelectionBounds_UseThePoints()
    {
        PolygonRuntime polygon = new();
        polygon.Width = 10;
        polygon.Height = 10;
        polygon.SetPoints(new[]
        {
            new Vector2(0, 0), new Vector2(100, 0), new Vector2(100, 20),
            new Vector2(20, 20), new Vector2(20, 100), new Vector2(0, 100),
        });
        polygon.RenderableComponent.ShouldBeOfType<FakeFill>();
        Layer layer = new();
        GraphicalOutline sut = new(layer, new CanvasDisplayScale()) { SelectionBorder = 0 };
        sut.HighlightedIpso = polygon;

        sut.UpdateHighlightElements();

        LineRectangle rectangle = layer.Renderables.ShouldHaveSingleItem().ShouldBeOfType<LineRectangle>();
        rectangle.Width.ShouldBe(100);
        rectangle.Height.ShouldBe(100);
    }

    [Fact]
    public void GetOutlinePolygon_ReturnsContainedLinePolygon_OrNullForOtherElements()
    {
        LinePolygon line = new();

        new GraphicalUiElement(line).GetOutlinePolygon().ShouldBeSameAs(line);
        new GraphicalUiElement(new InvisibleRenderable()).GetOutlinePolygon().ShouldBeNull();
        ((GraphicalUiElement?)null).GetOutlinePolygon().ShouldBeNull();
    }
}
