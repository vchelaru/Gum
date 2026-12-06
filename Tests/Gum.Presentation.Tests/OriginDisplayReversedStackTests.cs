using Gum.Managers;
using Gum.Services;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.Plugins.InternalPlugins.EditorTab.Views;
using Gum.Wireframe;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math.Geometry;
using Shouldly;
using System.Linq;

namespace Gum.Presentation.Tests;

/// <summary>
/// The offset lines of a child of a reversed stack run from the mirrored spot its offset is measured from.
/// </summary>
public class OriginDisplayReversedStackTests : BaseTestClass
{
    private readonly SystemManagers? _previousDefault;

    public OriginDisplayReversedStackTests()
    {
        _previousDefault = SystemManagers.Default;
        SystemManagers.Default = new SystemManagers
        {
            Renderer = new Renderer(),
            ShapeManager = new ShapeManager(),
            TextManager = new TextManager()
        };
    }

    public override void Dispose()
    {
        SystemManagers.Default = _previousDefault!;
        base.Dispose();
    }

    [Fact]
    public void UpdateTo_ChildOfReversedTopToBottomStack_LinesSpanTheOffsetFromTheMirroredSpot()
    {
        GraphicalUiElement parent = new GraphicalUiElement(new InvisibleRenderable())
        {
            Width = 100,
            Height = 200,
            ChildrenLayout = ChildrenLayout.TopToBottomStack,
            ReversesChildren = true
        };
        GraphicalUiElement first = new GraphicalUiElement(new InvisibleRenderable()) { Width = 100, Height = 50 };
        GraphicalUiElement second = new GraphicalUiElement(new InvisibleRenderable()) { Width = 100, Height = 50, Y = 10 };
        parent.Children.Add(first);
        parent.Children.Add(second);
        // Canonical slot 60..110 mirrors to 90..140; the first child occupies 150..200, so the 10 pixel offset
        // runs from the first child's top (150) up to the second child's bottom (140).
        second.AbsoluteY.ShouldBe(90);

        Layer layer = new Layer();
        OriginDisplay originDisplay = new OriginDisplay(layer, new CanvasDisplayScale { DisplayScale = 1 });
        originDisplay.UpdateTo(second);

        layer.Renderables.OfType<Line>().ShouldContain(line =>
            line.Y == 150 && line.RelativePoint.X == 0 && line.RelativePoint.Y == -10);
    }
}
