using System.Collections.Generic;
using System.Linq;
using Gum.Converters;
using Gum.DataTypes;
using Gum.GueDeriving;
using Gum.Managers;
using Gum.Renderables;
using Gum.ToolStates;
using Gum.Wireframe;
using Gum.Wireframe.Editors;
using Gum.Wireframe.Editors.Visuals;
using Moq;
using RenderingLibrary;
using RenderingLibrary.Graphics;
using RenderingLibrary.Math.Geometry;
using Shouldly;

namespace Gum.Presentation.Tests;

/// <summary>Canvas gradient guides for the gradient field hovered or focused in the Variables tab.</summary>
public class GradientGuideVisualTests : BaseTestClass
{
    private readonly SystemManagers? _previousDefault;
    private readonly VariableHighlightState _highlightState = new VariableHighlightState();
    private readonly EditorContext _context;
    private readonly GradientGuideVisual _visual;

    public GradientGuideVisualTests()
    {
        _previousDefault = SystemManagers.Default;
        SystemManagers.Default = new SystemManagers
        {
            Renderer = new Renderer(),
            ShapeManager = new ShapeManager(),
            TextManager = new TextManager()
        };
        _context = EditorContextTestHelper.Create();
        _visual = new GradientGuideVisual(_context, Mock.Of<IToolFontService>(), new VariableHighlightMatcher(_highlightState));
    }

    public override void Dispose()
    {
        _visual.Destroy();
        RenderableRegistry.ClearFactory<IFilledRectangleRenderable>();
        RenderableRegistry.ClearFactory<IStrokedRectangleRenderable>();
        SystemManagers.Default = _previousDefault!;
        base.Dispose();
    }

    private GraphicalUiElement SelectGradientRectangle(InstanceSave tag, bool useGradient)
    {
#pragma warning disable CS0618 // the guide reads the RenderableShapeBase; the single-slot runtime gives it directly
        RoundedRectangleRuntime rectangle = new RoundedRectangleRuntime
        {
            Tag = tag,
            Width = 540,
            Height = 330,
            IsFilled = true,
            UseGradient = useGradient,
            GradientType = GradientType.Linear,
            GradientX1 = 90,
            GradientX1Units = GeneralUnitType.PixelsFromSmall,
            GradientY1 = 60,
            GradientX2 = -90,
            GradientX2Units = GeneralUnitType.PixelsFromLarge,
            GradientY2 = -60,
            GradientY2Units = GeneralUnitType.PixelsFromLarge,
        };
#pragma warning restore CS0618
        _context.SelectedObjects.Add(rectangle);
        return rectangle;
    }

    private List<string> ShownTexts()
    {
        _visual.Update();
        return _context.OverlayLayer.Renderables.OfType<Text>()
            .Where(text => text.Visible)
            .Select(text => text.RawText ?? "")
            .OrderBy(text => text)
            .ToList();
    }


    [Fact]
    public void FocusedX1_ShowsPointLabelsAndOffset_ClearingHidesThem()
    {
        InstanceSave box = new InstanceSave { Name = "Box" };
        SelectGradientRectangle(box, useGradient: true);
        ShownTexts().ShouldBeEmpty();

        _highlightState.SetFocused("x1 row", new[] { new HighlightedVariable(box, "GradientX1") });

        ShownTexts().ShouldBe(new[] { "1", "2", "90 px from left" });
        _visual.Visible.ShouldBeTrue();

        _highlightState.ClearFocused("x1 row");
        ShownTexts().ShouldBeEmpty();
        _visual.Visible.ShouldBeFalse();
    }

    [Theory]
    [InlineData("GradientX1", 255, 0, 0)]
    [InlineData("GradientY1", 0, 128, 0)]
    public void FocusedPosition_DrawsOffsetLineLikeTheOriginDisplay(string field, int red, int green, int blue)
    {
        InstanceSave box = new InstanceSave { Name = "Box" };
        SelectGradientRectangle(box, useGradient: true);

        _highlightState.SetFocused("row", new[] { new HighlightedVariable(box, field) });
        _visual.Update();

        Line offsetLine = _context.OverlayLayer.Renderables.OfType<Line>().Single(line => line.Visible);
        offsetLine.Color.ToArgb().ShouldBe(System.Drawing.Color.FromArgb(255, red, green, blue).ToArgb());
        offsetLine.IsDotted.ShouldBeFalse();
    }

    [Theory]
    [InlineData(1, 0.5f)]
    [InlineData(2, 0f)]
    [InlineData(3, 0.5f)]
    public void SnapToPixels_CentersStrokeSoItCoversWholePixels(int widthInPixels, float expectedFraction)
    {
        // A 1-pixel stroke centered on a pixel edge is drawn at half strength across two pixels (blurry).
        Camera camera = _context.Camera;
        camera.Zoom = 1.5f;
        camera.X = 3.3f;

        System.Numerics.Vector2 snapped = GradientGuideVisual.SnapToPixels(camera, new System.Numerics.Vector2(10.3f, 20.7f), widthInPixels);

        camera.WorldToScreen(snapped.X, snapped.Y, out float screenX, out float screenY);
        (screenX - System.MathF.Floor(screenX)).ShouldBe(expectedFraction, 0.001f);
        (screenY - System.MathF.Floor(screenY)).ShouldBe(expectedFraction, 0.001f);
    }

    [Fact]
    public void UnfilledTwoSlotRectangle_ShowsGuidesFromItsStrokeSlot()
    {
        // The tool's Rectangle: fill and stroke slots as AposShapeRuntime.RegisterRuntimeTypes makes them.
        // Unfilled, the gradient paints the stroke slot, a child of the fill slot.
        RenderableRegistry.RegisterFactory<IFilledRectangleRenderable>(() => new RoundedRectangle { IsFilled = true });
        RenderableRegistry.RegisterFactory<IStrokedRectangleRenderable>(() => new RoundedRectangle { IsFilled = false });
        InstanceSave box = new InstanceSave { Name = "Box" };
        RectangleRuntime rectangle = new RectangleRuntime
        {
            Tag = box,
            Width = 540,
            Height = 330,
            IsFilled = false,
            UseGradient = true,
            GradientX1 = 90,
        };
        _context.SelectedObjects.Add(rectangle);

        _highlightState.SetFocused("x1 row", new[] { new HighlightedVariable(box, "GradientX1") });

        ShownTexts().ShouldBe(new[] { "1", "2", "90 px from left" });
    }

    [Theory]
    // X1 = 90 from the left at Y1 = 60: its label follows the line (0,60)-(90,60). With the view's left
    // edge at 50, the visible part is 50..90.
    [InlineData("GradientX1", 50f, 0f, 70f, null)]
    // Y1 = 60 from the top at X1 = 90: its label follows (90,0)-(90,60). With the view's top at 40, the
    // visible part is 40..60.
    [InlineData("GradientY1", 0f, 40f, null, 50f)]
    public void OffsetLinePartlyOffScreen_LabelCentersOnTheVisiblePart(string field, float viewLeft, float viewTop, float? expectedX, float? expectedY)
    {
        InstanceSave box = new InstanceSave { Name = "Box" };
        SelectGradientRectangle(box, useGradient: true);
        Camera camera = _context.Camera;
        camera.ClientWidth = 400;
        camera.ClientHeight = 400;
        camera.Zoom = 1;
        camera.X += viewLeft - camera.AbsoluteLeft;
        camera.Y += viewTop - camera.AbsoluteTop;

        _highlightState.SetFocused("row", new[] { new HighlightedVariable(box, field) });
        _visual.Update();

        // The mocked tool font has no glyphs, so the label has no size and sits on its anchor.
        Text label = _context.OverlayLayer.Renderables.OfType<Text>().Single(text => text.Visible && text.RawText!.Contains("px from"));
        if (expectedX is float x)
        {
            label.X.ShouldBe(x, 0.01f);
        }
        if (expectedY is float y)
        {
            label.Y.ShouldBe(y, 0.01f);
        }
    }

    [Fact]
    public void HoveredGradientType_ShowsOnlyTheBaseLayer()
    {
        InstanceSave box = new InstanceSave { Name = "Box" };
        SelectGradientRectangle(box, useGradient: true);

        _highlightState.SetHovered("type row", new[] { new HighlightedVariable(box, "GradientType") });

        ShownTexts().ShouldBe(new[] { "1", "2" });
    }

    [Theory]
    [InlineData("Width", true)]
    [InlineData("GradientX1", false)]
    public void NonGradientFieldOrGradientOff_ShowsNothing(string field, bool useGradient)
    {
        InstanceSave box = new InstanceSave { Name = "Box" };
        SelectGradientRectangle(box, useGradient);

        _highlightState.SetFocused("row", new[] { new HighlightedVariable(box, field) });

        ShownTexts().ShouldBeEmpty();
        _visual.Visible.ShouldBeFalse();
    }
}
