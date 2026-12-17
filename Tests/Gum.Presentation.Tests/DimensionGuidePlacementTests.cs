using Gum.DataTypes;
using Gum.Managers;
using Gum.Plugins.InternalPlugins.EditorTab.Services;
using Gum.ToolStates;
using Gum.Wireframe;
using Gum.Wireframe.Editors;
using Gum.Wireframe.Editors.Handlers;
using Gum.Wireframe.Editors.Visuals;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math.Geometry;
using Shouldly;
using System.Linq;

namespace Gum.Presentation.Tests;

/// <summary>
/// Where a Width or Height guide sits relative to its object and the camera (#9306). The guide is
/// 26 units out from the object with 12-unit end caps, its text 4 units further out; the camera's
/// top and left keep a 12-unit ruler padding. The test text has no font, so it measures 0 x 0.
/// </summary>
public class DimensionGuidePlacementTests : BaseTestClass
{
    private const float BoxX = 300;
    private const float BoxY = 300;
    private const float BoxWidth = 200;
    private const float BoxHeight = 80;

    private readonly SystemManagers? _previousDefault;
    private readonly VariableHighlightState _highlightState = new VariableHighlightState();
    private readonly EditorContext _context;
    private readonly Camera _camera;
    private readonly DimensionDisplayVisual _widthDisplay;
    private readonly DimensionDisplayVisual _heightDisplay;
    private readonly GraphicalUiElement _element;

    public DimensionGuidePlacementTests()
    {
        _previousDefault = SystemManagers.Default;
        SystemManagers.Default = new SystemManagers
        {
            Renderer = new Renderer(),
            ShapeManager = new ShapeManager(),
            TextManager = new TextManager()
        };
        _camera = SystemManagers.Default.Renderer.Camera;
        _camera.CameraCenterOnScreen = CameraCenterOnScreen.TopLeft;
        _camera.ClientWidth = 800;
        _camera.ClientHeight = 600;
        _camera.Zoom = 1;
        _context = EditorContextTestHelper.Create(camera: _camera);
        ResizeInputHandler resizeInputHandler = new ResizeInputHandler(_context, Mock.Of<IResizeHandlesVisual>());
        VariableHighlightMatcher matcher = new VariableHighlightMatcher(_highlightState);
        _widthDisplay = new DimensionDisplayVisual(_context, WidthOrHeight.Width, resizeInputHandler, Mock.Of<IToolFontService>(), matcher);
        _heightDisplay = new DimensionDisplayVisual(_context, WidthOrHeight.Height, resizeInputHandler, Mock.Of<IToolFontService>(), matcher);

        InstanceSave box = new InstanceSave { Name = "Box" };
        _element = new GraphicalUiElement(new InvisibleRenderable())
        {
            Tag = box, X = BoxX, Y = BoxY, Width = BoxWidth, Height = BoxHeight
        };
        _context.SelectedObjects.Add(_element);
        _highlightState.SetFocused("row", new[] { new HighlightedVariable(box, "Width"), new HighlightedVariable(box, "Height") });
    }

    public override void Dispose()
    {
        SystemManagers.Default = _previousDefault!;
        base.Dispose();
    }

    private sealed record Guide(Line Line, Line Cap1, Line Cap2, Text Text);

    private Guide ShowGuide(WidthOrHeight dimension, float cameraLeft, float cameraTop)
    {
        _camera.X = cameraLeft;
        _camera.Y = cameraTop;
        DimensionDisplayVisual display = dimension == WidthOrHeight.Width ? _widthDisplay : _heightDisplay;
        display.Update();

        // Each display owns one guide; the width display's parts were added first.
        var parts = _context.OverlayLayer.Renderables.ToList();
        int skip = dimension == WidthOrHeight.Width ? 0 : 1;
        return new Guide(
            parts.OfType<Line>().Where(line => line.Name == "MiddleLine").ElementAt(skip),
            parts.OfType<Line>().Where(line => line.Name == "EndCap 1").ElementAt(skip),
            parts.OfType<Line>().Where(line => line.Name == "EndCap 2").ElementAt(skip),
            parts.OfType<Text>().Where(text => text.Name == "Dimension display text").ElementAt(skip));
    }

    private static void ShouldMeasureWidthAt(Guide guide, float lineY, float textX, float textY, float capLength = 12)
    {
        guide.Line.X.ShouldBe(BoxX, 0.01f);
        guide.Line.Y.ShouldBe(lineY, 0.01f);
        guide.Line.RelativePoint.X.ShouldBe(BoxWidth, 0.01f);
        guide.Line.RelativePoint.Y.ShouldBe(0, 0.01f);
        // The caps cross the line at the object's left and right edges.
        guide.Cap1.X.ShouldBe(BoxX, 0.01f);
        guide.Cap2.X.ShouldBe(BoxX + BoxWidth, 0.01f);
        (guide.Cap1.Y + guide.Cap1.RelativePoint.Y / 2).ShouldBe(lineY, 0.01f);
        (guide.Cap2.Y + guide.Cap2.RelativePoint.Y / 2).ShouldBe(lineY, 0.01f);
        System.Math.Abs(guide.Cap1.RelativePoint.Y).ShouldBe(capLength, 0.01f);
        guide.Text.X.ShouldBe(textX, 0.01f);
        guide.Text.Y.ShouldBe(textY, 0.01f);
    }

    private static void ShouldMeasureHeightAt(Guide guide, float lineX, float textX, float textY)
    {
        guide.Line.X.ShouldBe(lineX, 0.01f);
        guide.Line.Y.ShouldBe(BoxY, 0.01f);
        guide.Line.RelativePoint.X.ShouldBe(0, 0.01f);
        guide.Line.RelativePoint.Y.ShouldBe(BoxHeight, 0.01f);
        guide.Cap1.Y.ShouldBe(BoxY, 0.01f);
        guide.Cap2.Y.ShouldBe(BoxY + BoxHeight, 0.01f);
        (guide.Cap1.X + guide.Cap1.RelativePoint.X / 2).ShouldBe(lineX, 0.01f);
        (guide.Cap2.X + guide.Cap2.RelativePoint.X / 2).ShouldBe(lineX, 0.01f);
        System.Math.Abs(guide.Cap1.RelativePoint.X).ShouldBe(12, 0.01f);
        guide.Text.X.ShouldBe(textX, 0.01f);
        guide.Text.Y.ShouldBe(textY, 0.01f);
    }

    [Fact]
    public void ObjectOnScreen_GuideSitsOnTheDefaultSide()
    {
        // Width above the object, height to its left.
        ShouldMeasureWidthAt(ShowGuide(WidthOrHeight.Width, 0, 0), lineY: BoxY - 26, textX: BoxX + BoxWidth / 2, textY: BoxY - 30);
        ShouldMeasureHeightAt(ShowGuide(WidthOrHeight.Height, 0, 0), lineX: BoxX - 26, textX: BoxX - 30, textY: BoxY + BoxHeight / 2);
    }

    [Theory]
    // Camera left past the text: the text stops at the left ruler padding.
    [InlineData(450f, 462f)]
    // Camera right edge (left + 800) at 350: the text stops at the right edge.
    [InlineData(-450f, 350f)]
    public void WidthGuidePartlyOffAlongX_OnlyTheTextSlides(float cameraLeft, float expectedTextX)
    {
        ShouldMeasureWidthAt(ShowGuide(WidthOrHeight.Width, cameraLeft, 0), lineY: BoxY - 26, textX: expectedTextX, textY: BoxY - 30);
    }

    [Theory]
    // Camera top past the text: the text stops at the top ruler padding.
    [InlineData(360f, 372f)]
    // Camera bottom edge (top + 600) at 320: the text stops at the bottom edge.
    [InlineData(-280f, 320f)]
    public void HeightGuidePartlyOffAlongY_OnlyTheTextSlides(float cameraTop, float expectedTextY)
    {
        ShouldMeasureHeightAt(ShowGuide(WidthOrHeight.Height, 0, cameraTop), lineX: BoxX - 26, textX: BoxX - 30, expectedTextY);
    }

    [Theory]
    // Camera bottom at 200, object below it: the whole guide slides up, still above the object, its
    // end caps' bottom at the camera's bottom edge.
    [InlineData(-400f, 194f, 190f)]
    // Camera top at 260: above the object the text would pass the ruler padding, so the guide flips
    // below the object.
    [InlineData(260f, 406f, 410f)]
    // Camera top at 500, object above it: below the object, sliding down so the caps' top is at the
    // ruler padding.
    [InlineData(500f, 518f, 522f)]
    public void WidthGuideOffAlongY_TheWholeGuideMovesToTheSideThatAvoidsTheObject(float cameraTop, float expectedLineY, float expectedTextY)
    {
        ShouldMeasureWidthAt(ShowGuide(WidthOrHeight.Width, 0, cameraTop), expectedLineY, textX: BoxX + BoxWidth / 2, expectedTextY);
    }

    [Fact]
    public void WidthGuide_WhenNeitherSideFits_StaysAboveAndPinsToTheTopPadding()
    {
        // At zoom 10 the view is 80 x 60 world units and every overlay size shrinks tenfold: the line is
        // 2.6 out, the caps 1.2 long, the text 3 out and the ruler padding 1.2. A view from Y 310 to
        // 370 sits inside the 80-tall object, so neither side fits.
        _camera.Zoom = 10;

        ShouldMeasureWidthAt(ShowGuide(WidthOrHeight.Width, 370, 310), lineY: 311.8f, textX: BoxX + BoxWidth / 2, textY: 311.4f, capLength: 1.2f);
    }

    [Theory]
    // Camera right at 200, object right of it: the guide slides left, still left of the object.
    [InlineData(-600f, 194f, 190f)]
    // Camera left at 260: the guide flips to the right of the object, past the rotation handle (24 out,
    // radius 8) plus half an end cap (6), so 38 out.
    [InlineData(260f, 538f, 542f)]
    // Camera left at 600, object left of it: right of the object, sliding to the ruler padding.
    [InlineData(600f, 618f, 622f)]
    public void HeightGuideOffAlongX_TheWholeGuideMovesToTheSideThatAvoidsTheObject(float cameraLeft, float expectedLineX, float expectedTextX)
    {
        ShouldMeasureHeightAt(ShowGuide(WidthOrHeight.Height, cameraLeft, 0), expectedLineX, expectedTextX, textY: BoxY + BoxHeight / 2);
    }

    [Theory]
    // Object fully left of the camera (left at 600) or fully right of it (right edge at -100): the
    // text stays at the middle of the line instead of floating alone at the edge.
    [InlineData(600f, 400f)]
    [InlineData(-900f, 400f)]
    // The line's right end on the camera's left edge still counts as on screen, so the text slides.
    [InlineData(500f, 512f)]
    public void WidthGuideFullyOffAlongX_TheTextStaysWithTheLine(float cameraLeft, float expectedTextX)
    {
        ShouldMeasureWidthAt(ShowGuide(WidthOrHeight.Width, cameraLeft, 0), lineY: BoxY - 26, textX: expectedTextX, textY: BoxY - 30);
    }

    [Theory]
    // Object fully above the camera (top at 500) or fully below it (bottom edge at -100).
    [InlineData(500f, 340f)]
    [InlineData(-700f, 340f)]
    // The line's bottom end on the camera's top edge still counts as on screen.
    [InlineData(380f, 392f)]
    public void HeightGuideFullyOffAlongY_TheTextStaysWithTheLine(float cameraTop, float expectedTextY)
    {
        ShouldMeasureHeightAt(ShowGuide(WidthOrHeight.Height, 0, cameraTop), lineX: BoxX - 26, textX: BoxX - 30, expectedTextY);
    }

    [Fact]
    public void RotatedObjectOnScreen_GuidesMatchTheUnrotatedLayoutTurnedWithTheObject()
    {
        // Rotated 90 degrees counterclockwise about its top-left corner: the object's "right" points
        // up the screen (0, -1) and its "up" points left (-1, 0).
        _element.Rotation = 90;

        Guide width = ShowGuide(WidthOrHeight.Width, 0, 0);
        width.Line.X.ShouldBe(274, 0.01f);
        width.Line.Y.ShouldBe(300, 0.01f);
        width.Line.RelativePoint.X.ShouldBe(0, 0.01f);
        width.Line.RelativePoint.Y.ShouldBe(-200, 0.01f);
        width.Cap1.X.ShouldBe(268, 0.01f);
        width.Cap1.Y.ShouldBe(300, 0.01f);
        width.Cap1.RelativePoint.X.ShouldBe(12, 0.01f);
        width.Cap2.X.ShouldBe(268, 0.01f);
        width.Cap2.Y.ShouldBe(100, 0.01f);
        width.Text.X.ShouldBe(270, 0.01f);
        width.Text.Y.ShouldBe(200, 0.01f);

        Guide height = ShowGuide(WidthOrHeight.Height, 0, 0);
        height.Line.X.ShouldBe(300, 0.01f);
        height.Line.Y.ShouldBe(326, 0.01f);
        height.Line.RelativePoint.X.ShouldBe(80, 0.01f);
        height.Line.RelativePoint.Y.ShouldBe(0, 0.01f);
        height.Cap1.X.ShouldBe(300, 0.01f);
        height.Cap1.Y.ShouldBe(332, 0.01f);
        height.Cap1.RelativePoint.Y.ShouldBe(-12, 0.01f);
        height.Cap2.X.ShouldBe(380, 0.01f);
        height.Cap2.Y.ShouldBe(332, 0.01f);
        height.Text.X.ShouldBe(340, 0.01f);
        height.Text.Y.ShouldBe(330, 0.01f);
    }
}
